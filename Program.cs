// 視窗、系統游標、輸入、系統匣選單
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT Mon, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWDEV { public ushort Page, Usage; public int Flags; public IntPtr Hwnd; }
    [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public bool Icon; public int HotX, HotY; public IntPtr Mask, Color; }
    [StructLayout(LayoutKind.Sequential)] public struct BMI { public int Size, W, H; public short Planes, Bits; public int Comp, ImgSize, Xp, Yp, Used, Imp, Pal; }

    [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public PT Pos; }
    [DllImport("user32")] public static extern bool GetCursorInfo(ref CURSORINFO i);
    [DllImport("user32")] public static extern IntPtr LoadCursor(IntPtr h, int id);
    [DllImport("user32")] public static extern bool GetCursorPos(out PT p);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] public static extern IntPtr MonitorFromPoint(PT p, int f);
    [DllImport("user32")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(IntPtr m, int t, out int x, out int y);
    [DllImport("user32")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref PT size, IntPtr src, ref PT sp, int key, ref BLEND b, int flags);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int f);
    [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(IntPtr h, int a);
    [DllImport("user32")] public static extern bool RegisterRawInputDevices(RAWDEV[] d, int n, int size);
    [DllImport("user32")] public static extern int GetRawInputData(IntPtr h, int cmd, byte[] buf, ref int size, int hdr);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, int mod, int vk);
    [DllImport("user32")] public static extern IntPtr CreateIconIndirect(ref ICONINFO i);
    [DllImport("user32")] public static extern bool GetIconInfo(IntPtr h, out ICONINFO i);
    [DllImport("user32")] public static extern bool DestroyCursor(IntPtr c);
    [DllImport("user32")] public static extern bool SetSystemCursor(IntPtr c, int id);
    [DllImport("user32")] public static extern bool SystemParametersInfo(int a, int p, IntPtr v, int w);
    [DllImport("gdi32")] public static extern IntPtr CreateBitmap(int w, int h, int planes, int bits, IntPtr data);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BMI b, int u, out IntPtr bits, IntPtr s, int o);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr o);
    [DllImport("dwmapi")] public static extern int DwmFlush();

    public static float ScaleOf(IntPtr monitor)
    { int x, y; return GetDpiForMonitor(monitor, 0, out x, out y) == 0 ? x / 96f : 1; }
}

// 直接把「系統游標」換成圓點、腳印或毛線球，而不是藏起來自己畫：定位零延遲，開始選單上也看得到
static class Pointer
{
    public static void Restore() { Native.SystemParametersInfo(0x57, 0, IntPtr.Zero, 0); } // SPI_SETCURSORS：重新載入使用者原本的游標

    // 設定檔以編號儲存標記，新造型只往後加
    public const int Dot = 0, Paw = 1, Original = 2, Yarn = 3;
    public static readonly int[] Menu = { Dot, Paw, Yarn, Original };
    public static readonly string[] Names = { "圓點", "腳印", "保留原本的游標", "毛線球（線尾是點擊位置）" };

    public static void Apply(int marker, float scale)
    {
        Set(32512, marker, false, scale); Set(32650, marker, false, scale); Set(32649, marker, true, scale); // 一般、背景忙碌、連結
    }

    // 點擊位置在圖中的像素。圓點和腳印在正中央，毛線球在左上方的線尾。
    internal static int Hot(int marker, float k) { return marker == Yarn ? (int)Math.Ceiling(3 * k) : Pixels(k) / 2; }
    internal static int Pixels(float k) { return (int)Math.Ceiling(32 * k); }
    internal static Bitmap Draw(int marker, bool link, float k)
    {
        if (marker == Yarn) return MakeYarn(link ? Color.FromArgb(232, 146, 20) : Color.FromArgb(206, 52, 84), k);
        return Make(marker == Paw, link ? Color.FromArgb(224, 122, 40) : Color.FromArgb(36, 36, 43), k, Pixels(k));
    }

    static void Set(int id, int marker, bool link, float k)
    {
        IntPtr cur = Create(marker, link, k);
        if (cur != IntPtr.Zero) Native.SetSystemCursor(cur, id); // 系統會接管並釋放 cur
    }

    internal static IntPtr Create(int marker, bool link, float k)
    {
        int n = Pixels(k);
        using (Bitmap bmp = Draw(marker, link, k))
        using (Bitmap mask = new Bitmap(n, n, PixelFormat.Format1bppIndexed))
        {
            Native.ICONINFO ii = new Native.ICONINFO(); ii.HotX = ii.HotY = Hot(marker, k);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            ii.Color = Native.CreateBitmap(n, n, 1, 32, bd.Scan0); bmp.UnlockBits(bd); // 游標要未預乘的 alpha，GetHbitmap 會讓邊緣發黑
            ii.Mask = mask.GetHbitmap();
            IntPtr cur = Native.CreateIconIndirect(ref ii);
            Native.DeleteObject(ii.Color); Native.DeleteObject(ii.Mask);
            return cur;
        }
    }

    public static Bitmap Make(bool paw, Color c, float k, int n)
    {
        Bitmap bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp)) using (SolidBrush b = new SolidBrush(c)) using (Pen w = new Pen(Color.White, 3.6f))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(n / 2f, n / 2f); g.ScaleTransform(k, k);
            RectangleF[] r = paw
                ? new RectangleF[] { new RectangleF(-6, -1, 12, 9), new RectangleF(-10, -5, 5, 6.5f), new RectangleF(-5.2f, -9.5f, 4.8f, 7), new RectangleF(.4f, -9.5f, 4.8f, 7), new RectangleF(5, -5, 5, 6.5f) }
                : new RectangleF[] { new RectangleF(-4.5f, -4.5f, 9, 9) };
            foreach (RectangleF q in r) g.DrawEllipse(w, q);
            foreach (RectangleF q in r) g.FillEllipse(b, q);
        }
        return bmp;
    }

    // 原點就是點擊位置：線從這裡彎彎地往右下接到球上。球放在右下方，不遮住要點的東西，也不擋到貓。
    static Bitmap MakeYarn(Color c, float k)
    {
        int n = Pixels(k);
        RectangleF ball = new RectangleF(9.4f, 9.4f, 16, 16);
        Bitmap bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        using (SolidBrush yarn = new SolidBrush(c))
        using (Pen dark = new Pen(Mix(c, Color.Black, .38f), 1.1f), light = new Pen(Mix(c, Color.White, .5f), 1.1f))
        using (GraphicsPath clip = new GraphicsPath())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float at = Hot(Yarn, k) + .5f; // 像素中心
            g.TranslateTransform(at, at); g.ScaleTransform(k, k);
            g.FillEllipse(Brushes.White, RectangleF.Inflate(ball, 1.5f, 1.5f));
            using (GraphicsPath t = YarnTail(1.5f)) g.FillPath(Brushes.White, t);
            using (GraphicsPath t = YarnTail(0)) g.FillPath(yarn, t);
            g.FillEllipse(yarn, ball);

            // 兩個方向的線圈：先畫一組，再用一條同色的帶子蓋過去，畫上另一組
            clip.AddEllipse(ball); g.SetClip(clip);
            g.TranslateTransform(ball.X + ball.Width / 2, ball.Y + ball.Height / 2);
            g.RotateTransform(48);
            Wind(g, dark, -4.4f); Wind(g, dark, -1.2f); Wind(g, dark, 2); Wind(g, dark, 5.2f);
            g.RotateTransform(-88);
            using (Pen band = new Pen(c, 8.4f)) Wind(g, band, .6f);
            Wind(g, dark, -3.6f); Wind(g, light, -1.5f); Wind(g, dark, .6f); Wind(g, light, 2.7f); Wind(g, dark, 4.8f);
        }
        return bmp;
    }

    static void Wind(Graphics g, Pen pen, float y) { g.DrawBezier(pen, -9.5f, y + 2.6f, -3, y - .9f, 3, y - .9f, 9.5f, y + 2.6f); }

    // 線尾由球側往尖端漸細。grow 是白邊的寬度。
    static GraphicsPath YarnTail(float grow)
    {
        const int N = 20;
        PointF[] q = { new PointF(0, 0), new PointF(10.5f, 4.5f), new PointF(-5, 11.5f), new PointF(11, 17.5f) }, edge = new PointF[2 * N + 2];
        for (int i = 0; i <= N; i++)
        {
            float t = i / (float)N, s = 1 - t, a = s * s * s, b = 3 * s * s * t, c = 3 * s * t * t, d = t * t * t;
            float x = a * q[0].X + b * q[1].X + c * q[2].X + d * q[3].X, y = a * q[0].Y + b * q[1].Y + c * q[2].Y + d * q[3].Y;
            float dx = s * s * (q[1].X - q[0].X) + 2 * s * t * (q[2].X - q[1].X) + t * t * (q[3].X - q[2].X);
            float dy = s * s * (q[1].Y - q[0].Y) + 2 * s * t * (q[2].Y - q[1].Y) + t * t * (q[3].Y - q[2].Y);
            float half = (.7f + .5f * Math.Min(1, t * 3) + grow) / (float)Math.Sqrt(dx * dx + dy * dy);
            edge[i] = new PointF(x + dy * half, y - dx * half); edge[2 * N + 1 - i] = new PointF(x - dy * half, y + dx * half); // 和尖端的圓同為順時針，重疊處才不會變成洞
        }
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddPolygon(edge); p.AddEllipse(-.7f - grow, -.7f - grow, 1.4f + 2 * grow, 1.4f + 2 * grow);
        return p;
    }
    static Color Mix(Color a, Color b, float k) { return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k)); }
}

// 只把一小段時間留給下一格，實際經過時間 = 已推進時間 + 餘額。
sealed class FrameClock
{
    const float MaxStep = .05f, MaxCarry = .002f;
    float period, previousMiss, carry;

    public float Step(float dt)
    {
        if (dt <= 0) return 0;
        if (dt >= MaxStep) // 暫停或長時間阻塞後，不補跑整段動畫
        {
            period = previousMiss = carry = 0;
            return MaxStep;
        }

        float due = dt + carry, target = due;
        if (period == 0 || Math.Abs(dt - period) > Math.Max(.0025f, period * .3f))
        {
            // 單次掉幀照實推進。連續兩格都偏離，才重新估計螢幕週期。
            if (previousMiss == 0) previousMiss = dt;
            else { period = (previousMiss + dt) * .5f; previousMiss = 0; }
        }
        else
        {
            previousMiss = 0;
            period += (dt - period) * .03f;
            target = period + (due - period) * .08f;
        }
        float residual = Math.Max(-MaxCarry, Math.Min(MaxCarry, due - target));
        float step = Math.Max(dt * .25f, Math.Min(MaxStep, due - residual));
        carry = due - step;
        return step;
    }
}

class Overlay : Form
{
    const int UW = 210, UH = 175, OX = 105, OY = 145; // 畫布大小與貓腳底位置（單位）
    readonly Cat cat = new Cat();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly string ini = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly FrameClock frames = new FrameClock();
    int coat = 0, marker = 0; float size = 1; bool meowSound, clickSound = true, hideCapture; // marker: Pointer.Dot 等編號
    volatile bool on = true, busy, quit; bool down, swapped; int clicked, wheel; double last; long frame;
    IntPtr dc, dib, old; Bitmap surface; int bw, bh;
    readonly byte[] raw = new byte[128];
    readonly CatAudio audio = new CatAudio();

    public Overlay()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "NekoPointer";
        ReadSettings(); cat.Coat = Coat.All[coat];
        using (Bitmap b = Pointer.Make(true, Color.FromArgb(224, 122, 40), 1.4f, 32)) tray.Icon = Icon.FromHandle(b.GetHicon());
        tray.Text = "NekoPointer（Ctrl+Alt+C 開關）"; tray.ContextMenuStrip = new ContextMenuStrip(); BuildMenu(); tray.Visible = true;
        tray.DoubleClick += delegate { Toggle(); };
        SystemEvents.DisplaySettingsChanged += OnDisplay;
    }

    protected override CreateParams CreateParams
    {   // LAYERED | TRANSPARENT（點擊穿透）| TOPMOST | TOOLWINDOW | NOACTIVATE
        get { CreateParams c = base.CreateParams; c.ExStyle |= 0x80000 | 0x20 | 0x8 | 0x80 | 0x8000000; return c; }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Native.RAWDEV d = new Native.RAWDEV(); d.Page = 1; d.Usage = 2; d.Flags = 0x100; d.Hwnd = Handle; // 只收滑鼠，不碰鍵盤
        Native.RegisterRawInputDevices(new Native.RAWDEV[] { d }, 1, Marshal.SizeOf(typeof(Native.RAWDEV)));
        Native.RegisterHotKey(Handle, 1, 0x4000 | 1 | 2, 'C');
        ApplyCapture(); ApplyPointer();
        Thread th = new Thread(Loop); th.IsBackground = true; th.Start();
    }

    void Loop() // 跟著螢幕更新率走
    {
        while (!quit)
        {
            if (!on) { Thread.Sleep(100); continue; }
            if (Native.DwmFlush() != 0) Thread.Sleep(16);
            if (busy) continue;
            busy = true;
            try { BeginInvoke((MethodInvoker)Tick); } catch (InvalidOperationException) { return; }
        }
    }

    void Tick()
    {
        try
        {
            double now = clock.Elapsed.TotalSeconds; float dt = (float)(now - last);
            if (!on || dt <= 0) return; // DwmFlush 已經同步螢幕，240 Hz 每格只有 4.17 ms
            Native.PT c; if (!Native.GetCursorPos(out c)) return;
            last = now; dt = frames.Step(dt);
            IntPtr mon = Native.MonitorFromPoint(c, 2);
            Native.MONITORINFO mi = new Native.MONITORINFO(); mi.Size = Marshal.SizeOf(typeof(Native.MONITORINFO)); Native.GetMonitorInfo(mon, ref mi);
            cat.S = size * Native.ScaleOf(mon);
            bool vol = Native.GetAsyncKeyState(0xAE) < 0 || Native.GetAsyncKeyState(0xAF) < 0;
            cat.Update(dt, c.X, c.Y, down, clicked, wheel, vol, CursorBusy(), RectangleF.FromLTRB(mi.Mon.L, mi.Mon.T, mi.Mon.R, mi.Mon.B));
            clicked = 0; wheel = 0;
            Cue cue = CatAudio.Feedback(cat, clickSound, meowSound);
            if (cue != Cue.None) audio.Play(cue);
            frame++;
            if (frame % 120 == 0) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); // 維持最上層
            if (cat.Asleep && frame % 3 != 0) return; // 睡覺時降低更新率省電
            Render();
        }
        finally { busy = false; }
    }

    void Render()
    {
        float fx = cat.X - OX * cat.S, fy = cat.Y - OY * cat.S; int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy);
        int w = (int)(UW * cat.S), h = (int)(UH * cat.S);
        if (w != bw || h != bh)
        {
            FreeSurface();
            Native.BMI b = new Native.BMI(); b.Size = 40; b.W = w; b.H = -h; b.Planes = 1; b.Bits = 32;
            IntPtr bits; dc = Native.CreateCompatibleDC(IntPtr.Zero); dib = Native.CreateDIBSection(dc, ref b, 0, out bits, IntPtr.Zero, 0);
            old = Native.SelectObject(dc, dib); surface = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits); bw = w; bh = h;
        }
        using (Graphics g = Graphics.FromImage(surface)) { g.Clear(Color.Transparent); cat.Draw(g, OX * cat.S + fx - ix, OY * cat.S + fy - iy); } // 小數位移畫進圖裡，慢速移動才不會一格一格跳
        Native.PT pos = new Native.PT(ix, iy), sz = new Native.PT(w, h), zero = new Native.PT();
        Native.BLEND bl = new Native.BLEND(); bl.Alpha = 255; bl.Format = 1;
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref sz, dc, ref zero, 0, ref bl, 2);
    }
    static readonly IntPtr WaitCur = Native.LoadCursor(IntPtr.Zero, 32514), BusyCur = Native.LoadCursor(IntPtr.Zero, 32650);
    static bool CursorBusy()
    {
        Native.CURSORINFO ci = new Native.CURSORINFO(); ci.Size = Marshal.SizeOf(typeof(Native.CURSORINFO));
        return Native.GetCursorInfo(ref ci) && (ci.Cursor == WaitCur || ci.Cursor == BusyCur);
    }
    void FreeSurface()
    {
        if (surface == null) return;
        surface.Dispose(); surface = null; Native.SelectObject(dc, old); Native.DeleteObject(dib); Native.DeleteDC(dc);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF && on) // WM_INPUT
        {
            int hdr = 8 + IntPtr.Size * 2, n = raw.Length;
            if (Native.GetRawInputData(m.LParam, 0x10000003, raw, ref n, hdr) > 0)
            {
                int f = BitConverter.ToUInt16(raw, hdr + 4);
                if ((f & 0x15) != 0) clicked = (f & 1) != 0 ? 1 : (f & 4) != 0 ? 2 : 3; // 左、右、中鍵按下
                if ((f & 1) != 0) down = true; if ((f & 2) != 0) down = false;
                if ((f & 0x400) != 0) wheel += BitConverter.ToInt16(raw, hdr + 6);
            }
        }
        else if (m.Msg == 0x312) Toggle();
        else if (m.Msg == 0x16 && m.WParam != IntPtr.Zero) Pointer.Restore(); // 登出、關機
        base.WndProc(ref m);
    }

    void Toggle()
    {
        on = !on; down = false; clicked = wheel = 0; Visible = on; ApplyPointer();
        if (!on) { cat.CancelPaw(); audio.Play(Cue.Stop); }
        BeginInvoke((MethodInvoker)BuildMenu);
    }
    void ApplyPointer()
    {
        if (swapped) Pointer.Restore();
        swapped = on && marker != Pointer.Original;
        if (swapped) Pointer.Apply(marker, Native.ScaleOf(Native.MonitorFromPoint(new Native.PT(), 1)));
    }
    void OnDisplay(object s, EventArgs e) { ApplyPointer(); }
    void ApplyCapture()
    {
        if (!Native.SetWindowDisplayAffinity(Handle, hideCapture ? 0x11 : 0) && hideCapture)
        { hideCapture = false; tray.ShowBalloonTip(3000, "NekoPointer", "這個 Windows 版本不支援從截圖隱藏", ToolTipIcon.Info); }
    }

    // ---------------------------------------------------------------- 選單與設定
    void BuildMenu()
    {
        ToolStripItemCollection it = tray.ContextMenuStrip.Items; it.Clear();
        Add(it, "啟用（Ctrl+Alt+C）", on, Toggle);
        it.Add(new ToolStripSeparator());
        ToolStripMenuItem m = new ToolStripMenuItem("花色"); it.Add(m);
        for (int i = 0; i < Coat.All.Length; i++) { int k = i; Add(m.DropDownItems, Coat.All[i].Name, coat == i, delegate { coat = k; cat.Coat = Coat.All[k]; }); }
        m = new ToolStripMenuItem("播放動作"); it.Add(m);
        for (int i = 0; i < Cat.Names.Length; i++) { Act k = (Act)i; Add(m.DropDownItems, Cat.Names[i], false, delegate { cat.Play(k); }); }
        m = new ToolStripMenuItem("大小"); it.Add(m);
        foreach (float z in new float[] { .6f, .8f, 1, 1.3f, 1.7f }) { float k = z; Add(m.DropDownItems, (int)Math.Round(z * 100) + "%", Math.Abs(size - z) < .01, delegate { size = k; }); }
        m = new ToolStripMenuItem("點擊標記"); it.Add(m);
        foreach (int i in Pointer.Menu) { int k = i; Add(m.DropDownItems, Pointer.Names[i], marker == i, delegate { marker = k; ApplyPointer(); }); }
        Add(it, "點擊音效（貓掌拍擊）", clickSound, delegate { clickSound = !clickSound; audio.Play(clickSound && on ? Cue.Pat : Cue.Stop); });
        Add(it, "按音量鍵時發出喵聲", meowSound, delegate { meowSound = !meowSound; audio.Play(meowSound && on ? Cue.Meow : Cue.Stop); });
        Add(it, "不出現在截圖中", hideCapture, delegate { hideCapture = !hideCapture; ApplyCapture(); });
        Add(it, "開機時啟動", AutoStart(null), delegate { AutoStart(!AutoStart(null)); });
        it.Add(new ToolStripSeparator());
        Add(it, "結束", false, Close);
    }
    void Add(ToolStripItemCollection to, string text, bool check, Action act)
    {
        ToolStripMenuItem i = new ToolStripMenuItem(text); i.Checked = check; to.Add(i);
        i.Click += delegate { act(); if (quit) return; WriteSettings(); BeginInvoke((MethodInvoker)BuildMenu); };
    }
    static bool AutoStart(bool? set)
    {
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(run, set.HasValue))
        {
            if (k == null) return false;
            if (set == true) k.SetValue("NekoPointer", "\"" + Application.ExecutablePath + "\"");
            if (set == false) k.DeleteValue("NekoPointer", false);
            return k.GetValue("NekoPointer") != null;
        }
    }
    void ReadSettings()
    {
        try
        {
            string[] v = File.ReadAllText(ini).Split(',');
            coat = Math.Max(0, Math.Min(Coat.All.Length - 1, int.Parse(v[0]))); size = Math.Max(.4f, Math.Min(3, int.Parse(v[1]) / 100f));
            marker = Math.Max(0, Math.Min(Pointer.Names.Length - 1, int.Parse(v[2]))); meowSound = v[3] == "1"; hideCapture = v[4].Trim() == "1";
            clickSound = ClickSoundEnabled(v);
        }
        catch (Exception) { } // 沒有設定檔或格式不對就用預設值
    }
    internal static bool ClickSoundEnabled(string[] v) { return v.Length < 6 || v[5].Trim() != "0"; }
    void WriteSettings()
    {
        try { File.WriteAllText(ini, string.Join(",", new string[] { coat.ToString(), ((int)Math.Round(size * 100)).ToString(), marker.ToString(), meowSound ? "1" : "0", hideCapture ? "1" : "0", clickSound ? "1" : "0" })); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        quit = true; on = false; Pointer.Restore(); tray.Visible = false;
        audio.Play(Cue.Quit); FreeSurface();
        SystemEvents.DisplaySettingsChanged -= OnDisplay; base.OnFormClosed(e);
    }
}

enum Cue { None, Pat, Pats, Meow, Stop, Quit }

// SoundPlayer.Play 首次呼叫仍可能阻塞。播音和預熱都留在背景，畫面不等音效裝置。
sealed class CatAudio
{
    readonly object gate = new object();
    Cue pending;

    public CatAudio()
    {
        new Thread(Loop) { IsBackground = true, Name = "NekoPointer audio" }.Start();
    }

    internal static Cue Feedback(Cat cat, bool clickSound, bool meowSound)
    {
        if (clickSound && cat.PawHit.HasValue) return cat.PawHit == Act.PawBoth ? Cue.Pats : Cue.Pat;
        return meowSound && cat.JustMeowed ? Cue.Meow : Cue.None;
    }

    public void Play(Cue cue)
    {
        lock (gate)
        {
            pending = cue; // 只收最新指令，不在裝置恢復後補播一串舊聲音
            Monitor.Pulse(gate);
        }
    }

    Cue Next()
    {
        lock (gate)
        {
            while (pending == Cue.None) Monitor.Wait(gate);
            Cue cue = pending;
            pending = Cue.None;
            return cue;
        }
    }

    internal static SoundPlayer LoadPat(bool both)
    {
        Stream wave = typeof(CatAudio).Assembly.GetManifestResourceStream(both ? "pats.wav" : "pat.wav");
        SoundPlayer clip = new SoundPlayer(wave);
        clip.Load();
        return clip;
    }

    void Loop()
    {
        using (SoundPlayer pat = LoadPat(false))
        using (SoundPlayer pats = LoadPat(true))
        using (SoundPlayer meow = new SoundPlayer(Meow()))
        {
            using (SoundPlayer silence = new SoundPlayer(Wave(new short[220]))) silence.PlaySync();
            for (Cue cue = Next(); cue != Cue.Quit; cue = Next())
            {
                if (cue == Cue.Stop) pat.Stop();
                else (cue == Cue.Pats ? pats : cue == Cue.Pat ? pat : meow).Play();
            }
            pat.Stop();
        }
    }

    const int sr = 22050;
    static Stream Wave(short[] samples)
    {
        int n = samples.Length;
        MemoryStream ms = new MemoryStream(); BinaryWriter w = new BinaryWriter(ms);
        w.Write(0x46464952); w.Write(36 + n * 2); w.Write(0x45564157); w.Write(0x20746D66); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(sr); w.Write(sr * 2); w.Write((short)2); w.Write((short)16); w.Write(0x61746164); w.Write(n * 2);
        foreach (short sample in samples) w.Write(sample);
        ms.Position = 0; return ms;
    }

    // 合成喵聲：鋸齒波加上會移動的共振峰
    static Stream Meow()
    {
        int n = (int)(sr * .55); short[] samples = new short[n];
        double ph = 0, y1 = 0, y2 = 0;
        for (int i = 0; i < n; i++)
        {
            double a = i / (double)n, f0 = 520 + 260 * Math.Sin(Math.PI * Math.Pow(a, .7)) - 90 * a, form = 700 + 1100 * Math.Sin(Math.PI * a);
            ph += f0 / sr; ph -= Math.Floor(ph);
            double r = .965, x = (ph * 2 - 1) * .12, y = x + 2 * r * Math.Cos(2 * Math.PI * form / sr) * y1 - r * r * y2; y2 = y1; y1 = y;
            double env = Math.Min(1, a * 12) * Math.Pow(1 - a, .8);
            samples[i] = (short)(Math.Max(-1, Math.Min(1, (y * .35 + x) * env)) * 14000);
        }
        return Wave(samples);
    }
}

static class Program
{
    [STAThread]
    static int Main(string[] a)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        if (a.Length == 1 && a[0] == "--restore") { Pointer.Restore(); return 0; }
        if (a.Length == 2 && a[0] == "--guard")
        {   // 守護程序：主程式不論怎麼結束，都把游標還原
            try { using (Process p = Process.GetProcessById(int.Parse(a[1]))) p.WaitForExit(); } catch (ArgumentException) { }
            Pointer.Restore(); return 0;
        }
        if (a.Length == 2 && a[0] == "--test") return Tests.Run(a[1]);
        bool first;
        using (Mutex m = new Mutex(true, "NekoPointer.single", out first))
        {
            if (!first) return 0;
            ProcessStartInfo si = new ProcessStartInfo(Application.ExecutablePath, "--guard " + Process.GetCurrentProcess().Id); si.UseShellExecute = false;
            using (Process.Start(si)) { }
            Application.EnableVisualStyles(); Application.Run(new Overlay());
        }
        return 0;
    }
}
