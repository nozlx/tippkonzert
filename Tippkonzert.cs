// Tippkonzert – jede Taste spielt einen Ton. Tippen wird Musik.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main()
    {
        UI.Init();
        string[] args = Environment.GetCommandLineArgs();
        int pk = Array.IndexOf(args, "--peaks");
        if (pk > 0)
        {
            // Selbsttest: wie laut ist jedes Instrument?
            List<string> lines = new List<string>();
            for (int i = 0; i < Instruments.Names.Length; i++)
                foreach (double f in new[] { 131.0, 262.0, 523.0, 1047.0 })
                {
                    float[] s = Instruments.Get(i, f);
                    float peak = 0; double rms = 0;
                    foreach (float v in s) { peak = Math.Max(peak, Math.Abs(v)); rms += v * v; }
                    lines.Add(Instruments.Names[i] + " " + f + " Hz: peak " + peak.ToString("F2") + " rms " + Math.Sqrt(rms / s.Length).ToString("F3") + (float.IsNaN(peak) ? " NaN!" : ""));
                }
            System.IO.File.WriteAllLines(args[pk + 1], lines.ToArray());
            return;
        }
        int mt = Array.IndexOf(args, "--mixertest");
        if (mt > 0)
        {
            // Selbsttest der Soundkarte mit reiner Stille (man hört nichts).
            using (Mixer m = new Mixer())
            {
                m.Play(new float[Synth.Rate], 1f);
                Thread.Sleep(1500);
                System.IO.File.WriteAllText(args[mt + 1], "buffers written: " + m.Written);
            }
            return;
        }
        Application.Run(new Concert());
    }
}

// Spielt beliebig viele Töne gleichzeitig über die Soundkarte.
class Mixer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct WAVEFORMATEX { public short Tag, Channels; public int Rate, BytesPerSec; public short Align, Bits, Size; }
    [StructLayout(LayoutKind.Sequential)]
    struct WAVEHDR { public IntPtr lpData; public int dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public int dwFlags, dwLoops; public IntPtr lpNext, reserved; }
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int dev, ref WAVEFORMATEX f, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    class Voice { public float[] S; public int Pos; public float Gain; }

    const int Samples = 512, Count = 4;
    readonly List<Voice> voices = new List<Voice>();
    readonly IntPtr[] headers = new IntPtr[Count], data = new IntPtr[Count];
    readonly int hdrSize = Marshal.SizeOf(typeof(WAVEHDR)), flagsOff = (int)Marshal.OffsetOf(typeof(WAVEHDR), "dwFlags");
    IntPtr dev;
    Thread thread;
    volatile bool running;
    public volatile int Written;

    public Mixer()
    {
        if (UI.Test) return;
        WAVEFORMATEX f = new WAVEFORMATEX { Tag = 1, Channels = 1, Rate = Synth.Rate, BytesPerSec = Synth.Rate * 2, Align = 2, Bits = 16 };
        if (waveOutOpen(out dev, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) { dev = IntPtr.Zero; return; }
        for (int i = 0; i < Count; i++)
        {
            data[i] = Marshal.AllocHGlobal(Samples * 2);
            headers[i] = Marshal.AllocHGlobal(hdrSize);
            WAVEHDR h = new WAVEHDR { lpData = data[i], dwBufferLength = Samples * 2 };
            Marshal.StructureToPtr(h, headers[i], false);
            waveOutPrepareHeader(dev, headers[i], hdrSize);
            Marshal.WriteInt32(headers[i], flagsOff, Marshal.ReadInt32(headers[i], flagsOff) | 1); // als "fertig" markieren
        }
        running = true;
        thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    public void Play(float[] s, float gain)
    {
        lock (voices) { if (voices.Count > 40) voices.RemoveAt(0); voices.Add(new Voice { S = s, Gain = gain }); }
    }

    void Loop()
    {
        short[] buf = new short[Samples];
        float[] mix = new float[Samples];
        while (running)
        {
            bool wrote = false;
            for (int i = 0; i < Count && running; i++)
            {
                if ((Marshal.ReadInt32(headers[i], flagsOff) & 1) == 0) continue;
                Array.Clear(mix, 0, Samples);
                lock (voices)
                {
                    for (int v = voices.Count - 1; v >= 0; v--)
                    {
                        Voice vo = voices[v];
                        int n = Math.Min(Samples, vo.S.Length - vo.Pos);
                        for (int k = 0; k < n; k++) mix[k] += vo.S[vo.Pos + k] * vo.Gain;
                        vo.Pos += n;
                        if (vo.Pos >= vo.S.Length) voices.RemoveAt(v);
                    }
                }
                for (int k = 0; k < Samples; k++) buf[k] = (short)(Math.Tanh(mix[k]) * 30000);
                Marshal.Copy(buf, 0, data[i], Samples);
                Marshal.WriteInt32(headers[i], flagsOff, Marshal.ReadInt32(headers[i], flagsOff) & ~1);
                waveOutWrite(dev, headers[i], hdrSize);
                Written++;
                wrote = true;
            }
            if (!wrote) Thread.Sleep(2);
        }
    }

    public void Dispose()
    {
        if (dev == IntPtr.Zero) return;
        running = false;
        if (thread != null) thread.Join(500);
        waveOutReset(dev);
        for (int i = 0; i < Count; i++) { waveOutUnprepareHeader(dev, headers[i], hdrSize); Marshal.FreeHGlobal(headers[i]); Marshal.FreeHGlobal(data[i]); }
        waveOutClose(dev);
        dev = IntPtr.Zero;
    }
}

static class Instruments
{
    public static readonly string[] Names = { "Klavier", "Spieluhr", "8-Bit", "Miau", "Pups", "Wuff" };
    static readonly Dictionary<string, float[]> cache = new Dictionary<string, float[]>();
    const int Rate = Synth.Rate;

    public static float[] Get(int inst, double f)
    {
        string key = inst + ":" + f.ToString("F1");
        float[] s;
        if (cache.TryGetValue(key, out s)) return s;
        switch (inst)
        {
            case 0: s = Piano(f); break;
            case 1: s = MusicBox(f); break;
            case 2: s = Chip(f); break;
            case 3: s = Meow(f); break;
            case 4: s = Fart(f); break;
            default: s = Woof(f); break;
        }
        // Alle Instrumente gleich laut machen.
        double rms = 0; float peak = 0.0001f;
        foreach (float v in s) { rms += v * v; peak = Math.Max(peak, Math.Abs(v)); }
        rms = Math.Sqrt(rms / s.Length);
        float gain = (float)(0.1 / Math.Max(rms, 0.0001));
        if (peak * gain > 0.7f) gain = 0.7f / peak;
        for (int i = 0; i < s.Length; i++) s[i] *= gain;
        cache[key] = s;
        return s;
    }

    static float[] Piano(double f)
    {
        float[] s = Synth.Buf(1.4);
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            double v = Math.Sin(2 * Math.PI * f * t) * Math.Exp(-t * 3) + 0.5 * Math.Sin(4 * Math.PI * f * t) * Math.Exp(-t * 5)
                     + 0.25 * Math.Sin(6 * Math.PI * f * t) * Math.Exp(-t * 8) + 0.1 * Math.Sin(8 * Math.PI * f * t) * Math.Exp(-t * 12);
            s[i] = (float)(v * 0.35 * Math.Min(1, t * 400));
        }
        return s;
    }

    static float[] MusicBox(double f)
    {
        f *= 2;
        float[] s = Synth.Buf(1.8);
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            double v = Math.Sin(2 * Math.PI * f * t) * Math.Exp(-t * 2.2) + 0.35 * Math.Sin(2 * Math.PI * f * 2.76 * t) * Math.Exp(-t * 6) + 0.15 * Math.Sin(2 * Math.PI * f * 5.4 * t) * Math.Exp(-t * 10);
            s[i] = (float)(v * 0.32 * Math.Min(1, t * 800));
        }
        return s;
    }

    static float[] Chip(double f)
    {
        float[] s = Synth.Buf(0.22);
        double ph = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            ph += f * (t < 0.03 ? 2 : 1) / Rate;
            s[i] = (float)((ph % 1 < 0.25 ? 0.22 : -0.22) * Synth.Env(i, s.Length, 0.002, 0.08));
        }
        return s;
    }

    static float[] Meow(double f)
    {
        double len = 0.55;
        float[] s = Synth.Buf(len);
        double ph = 0;
        double y1 = 0, y2 = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate, k = t / len;
            double pitch = f * 1.5 * (1 + 0.35 * Math.Sin(Math.PI * Math.Min(1, k * 1.3)));
            ph += pitch / Rate;
            double saw = 2 * (ph - Math.Floor(ph + 0.5));
            // Formant wandert: m - i - a - u
            double form = k < 0.15 ? 500 : k < 0.45 ? 500 + (k - 0.15) / 0.3 * 1700 : 2200 - (k - 0.45) / 0.55 * 1600;
            double w = 2 * Math.PI * form / Rate, r = 0.97;
            double y = saw * (1 - r) * 4 + 2 * r * Math.Cos(w) * y1 - r * r * y2;
            y2 = y1; y1 = y;
            s[i] = (float)(y * 0.3 * Synth.Env(i, s.Length, 0.04, 0.18));
        }
        return s;
    }

    static float[] Fart(double f)
    {
        double len = 0.35;
        float[] s = Synth.Buf(len);
        double ph = 0;
        float lp = 0;
        Random r = new Random((int)f);
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            ph += f * 0.5 * (1 + 0.15 * Math.Sin(t * 60) + (r.NextDouble() - 0.5) * 0.2) / Rate;
            double pulse = ph % 1 < 0.16 ? 1 : -0.18;
            lp += (float)((pulse + Synth.Noise() * 0.15 - lp) * 0.2);
            s[i] = lp * 0.5f * Synth.Env(i, s.Length, 0.01, 0.12);
        }
        return s;
    }

    static float[] Woof(double f)
    {
        double len = 0.25;
        float[] s = Synth.Buf(len);
        double ph = 0, y1 = 0, y2 = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate, k = t / len;
            ph += f * 0.7 * (1.3 - 0.5 * k) / Rate;
            double src = (ph % 1 < 0.2 ? 1 : -0.25) + Synth.Noise() * 0.6;
            double w = 2 * Math.PI * (900 - 400 * k) / Rate, rr = 0.94;
            double y = src * (1 - rr) * 3 + 2 * rr * Math.Cos(w) * y1 - rr * rr * y2;
            y2 = y1; y1 = y;
            s[i] = (float)(y * 0.4 * Synth.Env(i, s.Length, 0.005, 0.12));
        }
        return s;
    }

    public static float[] Sad()
    {
        List<float> all = new List<float>();
        double[] notes = { 233, 220, 208 };
        foreach (double n in notes)
        {
            float[] s = Synth.Buf(0.16);
            double ph = 0;
            for (int i = 0; i < s.Length; i++) { ph += n / Rate; s[i] = (float)(2 * (ph - Math.Floor(ph + 0.5)) * 0.15 * Synth.Env(i, s.Length, 0.01, 0.05)); }
            all.AddRange(s);
        }
        return all.ToArray();
    }
}

static class KeyHook
{
    delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint tid);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);

    static IntPtr hook;
    static Proc keep;
    static readonly HashSet<int> down = new HashSet<int>();
    public static event Action<Keys> Pressed;

    public static void Start() { if (hook != IntPtr.Zero) return; keep = Callback; hook = SetWindowsHookEx(13, keep, GetModuleHandle(null), 0); }
    public static void Stop() { if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = IntPtr.Zero; down.Clear(); }

    // Liest nur, welche Taste gedrückt wurde, um den passenden Ton zu spielen. Nichts wird gespeichert.
    static IntPtr Callback(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0)
        {
            int msg = w.ToInt32(), vk = Marshal.ReadInt32(l);
            if (msg == 0x100 || msg == 0x104) { if (down.Add(vk) && Pressed != null) Pressed((Keys)vk); }
            else if (msg == 0x101 || msg == 0x105) down.Remove(vk);
        }
        return CallNextHookEx(hook, code, w, l);
    }
}

class Concert : Form
{
    class Note { public float X, Y, VY, Life; public Color C; public string Label; }

    static readonly string[] Rows = { "1234567890", "QWERTZUIOP", "ASDFGHJKL", "YXCVBNM" };
    static readonly int[] Penta = { 0, 2, 4, 7, 9 };
    readonly Mixer mixer = new Mixer();
    readonly Btn[] inst = new Btn[6];
    readonly Btn everywhere = new Btn("");
    readonly List<Note> notes = new List<Note>();
    readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 16 };
    readonly Random R = new Random();
    int instrument, played;
    bool global;

    public Concert()
    {
        Text = "Tippkonzert";
        Icon = UI.AppIcon();
        BackColor = UI.Bg;
        ClientSize = new Size(UI.P(640), UI.P(520));
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        KeyPreview = true;

        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            Btn b = new Btn(Instruments.Names[i]) { Size = new Size(UI.P(92), UI.P(40)), Font = UI.F(10, true) };
            b.Location = new Point(UI.P(24) + i * UI.P(100), UI.P(96));
            b.Click += delegate { instrument = idx; UpdateUi(); Play(Keys.G); };
            inst[i] = b; Controls.Add(b);
        }
        everywhere.Size = new Size(UI.P(592), UI.P(44));
        everywhere.Location = new Point(UI.P(24), UI.P(452));
        everywhere.Click += delegate { global = !global; if (global) KeyHook.Start(); else KeyHook.Stop(); UpdateUi(); };
        Controls.Add(everywhere);
        KeyHook.Pressed += k => BeginInvoke((Action)(() => Play(k)));
        anim.Tick += delegate { Animate(); };
        anim.Start();
        UpdateUi();
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--demo") > 0)
        {
            // Für Screenshots: spielt kurz "HALLO WELT".
            string demo = "HALLO WELT";
            int idx = 0;
            System.Windows.Forms.Timer d = new System.Windows.Forms.Timer { Interval = 90 };
            d.Tick += delegate { if (idx >= demo.Length) { d.Stop(); return; } Play(demo[idx] == ' ' ? Keys.Space : (Keys)demo[idx]); idx++; };
            d.Start();
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UI.Dark(this); }

    readonly HashSet<Keys> localDown = new HashSet<Keys>();
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Keys k = keyData & Keys.KeyCode;
        if (k == Keys.Escape) { Close(); return true; }
        if (!global && (msg.Msg == 0x100 || msg.Msg == 0x104) && localDown.Add(k)) Play(k);
        return k == Keys.Space || k == Keys.Enter || base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyUp(KeyEventArgs e) { localDown.Remove(e.KeyCode); base.OnKeyUp(e); }

    void UpdateUi()
    {
        for (int i = 0; i < 6; i++) inst[i].Accent = i == instrument ? Color.FromArgb(0, 184, 148) : Color.Empty;
        everywhere.Text = global ? "Spielt überall – auch beim Tippen in anderen Programmen (klick zum Ausschalten)" : "Nur in diesem Fenster  –  klick, damit es überall spielt";
        everywhere.Accent = global ? Color.FromArgb(232, 67, 147) : Color.Empty;
        Invalidate(true);
    }

    void Play(Keys k)
    {
        string name = k.ToString();
        if (k >= Keys.D0 && k <= Keys.D9) name = name.Substring(1);
        if (k >= Keys.NumPad0 && k <= Keys.NumPad9) name = name.Substring(6);
        double f;
        string label = name.Length == 1 ? name : "";
        if (k == Keys.Back || k == Keys.Delete) { mixer.Play(Instruments.Sad(), 1f); AddNote(Color.FromArgb(120, 140, 170), "wah"); return; }
        if (k == Keys.Space)
        {
            // Leertaste: Akkord
            double root = 196 * Math.Pow(2, R.Next(3) * 2 / 12.0);
            foreach (int st in new[] { 0, 4, 7 }) mixer.Play(Instruments.Get(instrument, root * Math.Pow(2, st / 12.0)), 0.6f);
            AddNote(Color.FromArgb(255, 210, 80), "");
            return;
        }
        int row = -1, col = 0;
        for (int r = 0; r < Rows.Length && row < 0; r++) { int c = Rows[r].IndexOf(name.ToUpperInvariant()); if (name.Length == 1 && c >= 0) { row = r; col = c; } }
        if (row < 0)
        {
            // Alle anderen Tasten bekommen trotzdem einen Ton aus der Tonleiter.
            row = 2; col = ((int)k * 7) % 9; label = "";
        }
        int octave = 3 - row, degree = col % 5, extra = col / 5;
        int semis = Penta[degree] + 12 * (octave + extra - 1);
        f = 130.81 * Math.Pow(2, semis / 12.0); // ab C3
        mixer.Play(Instruments.Get(instrument, f), instrument == 4 || instrument == 5 ? 0.9f : 0.7f);
        AddNote(UI.Hsv(semis * 14, 0.65f, 1f), label);
    }

    void AddNote(Color c, string label)
    {
        played++;
        float u = UI.S;
        notes.Add(new Note { X = R.Next(UI.P(60), ClientSize.Width - UI.P(60)), Y = UI.P(420), VY = -(2.2f + (float)R.NextDouble() * 1.5f) * u, C = c, Label = label });
        if (notes.Count > 80) notes.RemoveAt(0);
    }

    void Animate()
    {
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            Note n = notes[i];
            n.Life += 0.016f; n.Y += n.VY; n.X += (float)Math.Sin(n.Life * 6 + i) * 0.6f * UI.S;
            if (n.Life > 2.4f) notes.RemoveAt(i);
        }
        Invalidate(new Rectangle(0, UI.P(140), ClientSize.Width, UI.P(310)));
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        KeyHook.Stop();
        mixer.Dispose();
        base.OnFormClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        float u = UI.S;
        int w = ClientSize.Width;
        using (LinearGradientBrush bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(18, 40, 46), UI.Bg, 90f)) g.FillRectangle(bg, ClientRectangle);
        using (Font f = UI.F(20, true)) using (SolidBrush b = new SolidBrush(UI.Text)) g.DrawString("Tippkonzert", f, b, 20 * u, 18 * u);
        using (Font f = UI.F(10.5f, false)) using (SolidBrush b = new SolidBrush(UI.Dim))
            g.DrawString("Tipp einfach los. Jede Taste ist ein Ton, und alles klingt irgendwie schön.", f, b, 23 * u, 60 * u);

        // Bühne
        RectangleF stage = new RectangleF(24 * u, 152 * u, w - 48 * u, 284 * u);
        using (GraphicsPath p = UI.Round(stage, 18 * u)) using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillPath(b, p);
        g.SetClip(stage);
        foreach (Note n in notes)
        {
            int a = (int)(255 * Math.Max(0, Math.Min(1, (2.4f - n.Life) / 0.8f)));
            float s = 16 * u * (1 + Math.Min(0.4f, n.Life));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(a, n.C)))
            {
                // Notenkopf mit Hals
                g.FillEllipse(b, n.X - s * 0.6f, n.Y - s * 0.4f, s * 1.2f, s * 0.85f);
                using (Pen stem = new Pen(Color.FromArgb(a, n.C), 2.4f * u)) g.DrawLine(stem, n.X + s * 0.52f, n.Y, n.X + s * 0.52f, n.Y - s * 1.6f);
            }
            if (n.Label.Length > 0)
                using (Font f = UI.F(9, true)) UI.Centered(g, n.Label, f, Color.FromArgb(a, 20, 20, 30), new RectangleF(n.X - s * 0.6f, n.Y - s * 0.4f, s * 1.2f, s * 0.85f));
        }
        g.ResetClip();
        if (notes.Count == 0)
            using (Font f = UI.F(13, false)) UI.Centered(g, "Drück ein paar Tasten ...", f, Color.FromArgb(110, 140, 150), stage);
        using (Font f = UI.F(9, false)) using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 150, 160)))
            g.DrawString("Leertaste = Akkord   Rücktaste = traurig   " + played + " Töne gespielt", f, b, 34 * u, 410 * u);
    }
}
