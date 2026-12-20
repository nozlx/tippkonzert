// Gemeinsamer Baukasten: Design, Knöpfe, durchsichtige Fenster und selbstgebaute Sounds.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class UI
{
    public static float S = 1f;
    // Testmodus (--test): kein Ton, kein Tray-Hinweis.
    public static readonly bool Test = Array.IndexOf(Environment.GetCommandLineArgs(), "--test") > 0;
    public static readonly Color Bg = Color.FromArgb(20, 20, 28);
    public static readonly Color Card = Color.FromArgb(32, 32, 44);
    public static readonly Color Card2 = Color.FromArgb(46, 46, 62);
    public static readonly Color Text = Color.FromArgb(240, 240, 250);
    public static readonly Color Dim = Color.FromArgb(150, 150, 175);

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

    public static void Init()
    {
        try { SetProcessDPIAware(); } catch { }
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96f;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
    }

    public static int P(float v) { return (int)Math.Round(v * S); }

    public static Font F(float pt, bool bold) { return new Font("Segoe UI", pt, bold ? FontStyle.Bold : FontStyle.Regular); }

    public static void Dark(Form f)
    {
        try { int on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch { }
        try { int round = 2; DwmSetWindowAttribute(f.Handle, 33, ref round, 4); } catch { }
    }

    public static Icon AppIcon()
    {
        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { return SystemIcons.Application; }
    }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        GraphicsPath p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Hq(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    }

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static Color Hsv(float h, float s, float v)
    {
        h = ((h % 360) + 360) % 360;
        float c = v * s, x = c * (1 - Math.Abs((h / 60f) % 2 - 1)), m = v - c;
        float r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
        return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }

    public static void Centered(Graphics g, string s, Font f, Color c, RectangleF r)
    {
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
    }
}

// Runder Knopf mit Hover-Effekt.
class Btn : Control
{
    public Color Back = UI.Card2, Fore = UI.Text, Accent = Color.Empty;
    bool hover, down;

    public Btn(string text)
    {
        Text = text;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = UI.F(10.5f, true);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (down) r.Inflate(-UI.S, -UI.S);
        Color baseC = Accent.IsEmpty ? Back : Accent;
        Color c = down ? UI.Mix(baseC, Color.Black, 0.15f) : hover ? UI.Mix(baseC, Color.White, 0.12f) : baseC;
        using (GraphicsPath p = UI.Round(r, Height / 2.6f))
        {
            if (!Accent.IsEmpty)
                using (LinearGradientBrush lb = new LinearGradientBrush(r, UI.Mix(c, Color.White, 0.15f), c, 90f)) g.FillPath(lb, p);
            else using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }
        UI.Centered(g, Text, Font, Enabled ? Fore : UI.Dim, r);
    }
}

// Fenster mit echter Durchsichtigkeit pro Pixel (für Figuren, die frei auf dem Desktop stehen).
class LayeredForm : Form
{
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; public SZ(int w, int h) { W = w; H = h; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, int key, ref BLEND b, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    public bool ClickThrough { get; set; }

    public LayeredForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x80 | 0x08000000; // LAYERED | TOOLWINDOW | NOACTIVATE
            if (ClickThrough) cp.ExStyle |= 0x20;     // TRANSPARENT
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    // Schneller Weg für Animationen: ein fester Zeichenpuffer, der direkt ans Fenster geht.
    [StructLayout(LayoutKind.Sequential)]
    struct BMIH { public int Size, W, H; public short Planes, Bits; public int Compr, ImgSize, XPel, YPel, Used, Important; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BMIH bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    IntPtr dib, dibDC, dibOld;
    Bitmap dibBmp;
    public Bitmap FrameBitmap { get { return dibBmp; } }

    public Graphics BeginFrame(int w, int h)
    {
        if (dibBmp == null || dibBmp.Width != w || dibBmp.Height != h)
        {
            FreeFrame();
            BMIH bi = new BMIH { Size = 40, W = w, H = -h, Planes = 1, Bits = 32 };
            IntPtr bits;
            dib = CreateDIBSection(IntPtr.Zero, ref bi, 0, out bits, IntPtr.Zero, 0);
            dibDC = CreateCompatibleDC(IntPtr.Zero);
            dibOld = SelectObject(dibDC, dib);
            dibBmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
        }
        Graphics g = Graphics.FromImage(dibBmp);
        g.Clear(Color.Transparent);
        return g;
    }

    public void EndFrame(Graphics g, int x, int y)
    {
        g.Dispose();
        GdiFlush();
        PT pos = new PT(x, y), src = new PT(0, 0);
        SZ size = new SZ(dibBmp.Width, dibBmp.Height);
        BLEND b = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref size, dibDC, ref src, 0, ref b, 2);
    }

    void FreeFrame()
    {
        if (dibBmp != null) { dibBmp.Dispose(); dibBmp = null; }
        if (dibDC != IntPtr.Zero) { SelectObject(dibDC, dibOld); DeleteDC(dibDC); dibDC = IntPtr.Zero; }
        if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
    }

    protected override void Dispose(bool disposing) { FreeFrame(); base.Dispose(disposing); }

    public void Present(Bitmap bmp, int x, int y)
    {
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hb = bmp.GetHbitmap(Color.FromArgb(0));
            old = SelectObject(mem, hb);
            PT pos = new PT(x, y), src = new PT(0, 0);
            SZ size = new SZ(bmp.Width, bmp.Height);
            BLEND b = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref b, 2);
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(mem, old);
            if (hb != IntPtr.Zero) DeleteObject(hb);
            DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
    }
}

// Kleiner Synthesizer: baut Töne selbst, ganz ohne Sounddateien.
static class Synth
{
    public const int Rate = 22050;
    static readonly Random rnd = new Random();
    static SoundPlayer player;

    public static float[] Buf(double seconds) { return new float[(int)(seconds * Rate)]; }

    public static void Play(float[] s)
    {
        if (UI.Test) return;
        try
        {
            MemoryStream ms = Wav(s);
            if (player != null) player.Stop();
            player = new SoundPlayer(ms);
            player.Play();
        }
        catch { }
    }

    public static MemoryStream Wav(float[] s) { return Wav(s, 0.9f); }

    public static MemoryStream Wav(float[] s, float level)
    {
        MemoryStream ms = new MemoryStream();
        BinaryWriter w = new BinaryWriter(ms);
        int bytes = s.Length * 2;
        w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E' });
        w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
        float peak = 0.001f;
        foreach (float v in s) peak = Math.Max(peak, Math.Abs(v));
        float gain = level / peak;
        foreach (float v in s) w.Write((short)(Math.Max(-1f, Math.Min(1f, v * gain)) * 32000));
        w.Flush(); ms.Position = 0;
        return ms;
    }

    public static float Noise() { return (float)(rnd.NextDouble() * 2 - 1); }

    // Hüllkurve: schnell rein, weich raus.
    public static float Env(int i, int n, double attack, double release)
    {
        double t = (double)i / Rate, total = (double)n / Rate;
        double a = attack > 0 ? Math.Min(1, t / attack) : 1;
        double r = release > 0 ? Math.Min(1, (total - t) / release) : 1;
        return (float)Math.Max(0, a * r);
    }

    public static float[] Quack()
    {
        float[] s = Buf(0.32);
        double ph = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / s.Length;
            double f = 380 - 140 * t + 30 * Math.Sin(t * 40);
            ph += f / Rate;
            double saw = 2 * (ph - Math.Floor(ph + 0.5));
            double nasal = Math.Sin(ph * 2 * Math.PI * 3) * 0.6 + Math.Sin(ph * 2 * Math.PI * 5) * 0.35;
            s[i] = (float)((saw * 0.5 + nasal * 0.5) * Env(i, s.Length, 0.01, 0.12));
        }
        return s;
    }

    public static float[] Pop()
    {
        float[] s = Buf(0.09);
        double ph = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / s.Length;
            ph += (900 - 700 * t) / Rate;
            s[i] = (float)((Math.Sin(ph * 2 * Math.PI) * 0.8 + Noise() * 0.25 * (1 - t)) * Env(i, s.Length, 0.002, 0.05));
        }
        return s;
    }

    public static float[] Tones(double[] freqs, double each)
    {
        List<float> all = new List<float>();
        foreach (double f in freqs)
        {
            float[] s = Buf(each);
            for (int i = 0; i < s.Length; i++)
            {
                double t = (double)i / Rate;
                s[i] = (float)((Math.Sin(2 * Math.PI * f * t) + 0.3 * Math.Sin(4 * Math.PI * f * t)) * Env(i, s.Length, 0.01, each * 0.6));
            }
            all.AddRange(s);
        }
        return all.ToArray();
    }
}
