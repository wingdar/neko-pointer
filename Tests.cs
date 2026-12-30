// NekoPointer.exe --test <資料夾>：不碰真正的滑鼠，用模擬輸入檢查行為與滑順度，並輸出動作分格圖與展示影格
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Text;

static class Tests
{
    static readonly RectangleF Scr = new RectangleF(0, 0, 1920, 1080);
    static StringBuilder log; static int fails; [ThreadStatic] static float H; // 每個執行緒各自的步長

    static void Step(Cat c, float x, float y, bool down = false, int click = 0, int wheel = 0, bool vol = false, bool busy = false) { c.Update(H, x, y, down, click, wheel, vol, busy, Scr); }
    static Cat New(float scale = 1) { Cat c = new Cat { S = scale }; Still(c, .5f); return c; }
    static void Run(Cat c, float sec, float x0, float y0, float x1, float y1, bool down = false)
    { int n = Math.Max(1, (int)(sec * 60)); for (int i = 1; i <= n; i++) { float a = i / (float)n; Step(c, x0 + (x1 - x0) * a, y0 + (y1 - y0) * a, down); } }
    static void Still(Cat c, float sec) { Run(c, sec, 500, 500, 500, 500); }
    static void Shake(Cat c, float amp, int frames) { for (int i = 0; i < 90 && c.Now != Act.Dizzy && c.Now != Act.Purr; i++) Step(c, 500 + amp * (float)Math.Sin(i * Math.PI / frames), 500); }
    static void Check(string name, bool ok) { log.AppendLine((ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; }

    static void CheckClock()
    {
        FrameClock clock = new FrameClock();
        foreach (int hz in new int[] { 60, 120, 144, 165, 240 })
        {
            float period = 1f / hz;
            double drift = 0, peak = 0, jitter = 0;
            for (int i = 1; i <= 600; i++)
            {
                float dt = i % 10 == 0 ? 2 * period : period;
                drift += clock.Step(dt) - dt;
                peak = Math.Max(peak, Math.Abs(drift));
            }
            Check(hz + " Hz 每 10 次更新掉一幀，動畫時間沒有累積偏移", peak < .0021 && Math.Abs(drift) < .0001);
            for (int i = 0; i < 600; i++)
            {
                float dt = period + (i % 2 == 0 ? -.002f : .002f);
                float step = clock.Step(dt);
                drift += step - dt;
                if (i >= 120) jitter += (step - period) * (step - period);
            }
            double rms = Math.Sqrt(jitter / 480) * 1000;
            log.AppendFormat("{0} Hz：±2 ms 抖動平滑後 RMS {1:0.000} ms\r\n", hz, rms);
            Check(hz + " Hz 可平滑抖動且保留實際時間", rms < .25 && Math.Abs(drift) < .0021);
            Check(hz + " Hz 長暫停只推進 50 ms，恢復後首格使用實際間隔", clock.Step(2) == .05f && clock.Step(period) == period);
        }
        double elapsed = 0, simulated = 0, worst = 0;
        int[] intervals = { 16, 17, 18, 34, 32, 1, 8, 9, 8, 4, 5, 4, 15, 49 };
        for (int i = 0; i < 1000; i++)
        {
            float dt = intervals[i % intervals.Length] / 1000f, step = clock.Step(dt);
            elapsed += dt; simulated += step;
            worst = Math.Max(worst, Math.Abs(simulated - elapsed));
            if (step <= 0 || step > .05f) { worst = 1; break; }
        }
        Check("連續掉幀與更新率切換時，步長為正且累積偏差不超過 2 ms", worst < .0021);
    }

    // 連續兩格都著地才計算，量測腳掌在螢幕上的滑動，略過起步及轉向。
    static void CheckSlip(string name, float dx, float dy, float limit)
    {
        Cat c = new Cat();
        PointF[] last = new PointF[4];
        bool[] planted = new bool[4];
        double distance = 0; int samples = 0;
        for (int i = 0; i <= 300; i++)
        {
            Step(c, 500 + dx * i / 60, 500 + dy * i / 60);
            PointF[] pose = c.Probe();
            for (int j = 0; j < 4; j++)
            {
                PointF foot = new PointF(c.X + pose[j + 1].X, c.Y + pose[j + 1].Y);
                bool ground = c.FootHeight(j) < .2f;
                if (i > 120 && planted[j] && ground)
                {
                    distance += Dist(foot.X - last[j].X, foot.Y - last[j].Y);
                    samples++;
                }
                last[j] = foot; planted[j] = ground;
            }
        }
        double slip = 60 * distance / Math.Max(1, samples);
        Check(name + " 著地滑速 " + slip.ToString("0.0") + " px/s", samples > 100 && slip < limit);
    }

    static void CheckFollow()
    {
        Cat c = New();
        float start = c.X, yaw = c.Yaw, turn = 0;
        for (int i = 0; i < 60; i++)
        {
            Step(c, 508, 500);
            turn = Math.Max(turn, Math.Abs(c.Yaw - yaw));
        }
        Check("移動 8 px 能跟上，不會突然轉身", Math.Abs(c.X - start - 8) < .1f && turn < 5);
        bool still = true;
        for (int i = 0; i < 60; i++) { Step(c, 508 + i % 2, 500); still &= c.Now == Act.Idle; }
        Check("1 px 抖動不會原地踏步", still);

        float minLag = float.MaxValue, maxLag = 0;
        foreach (int hz in new int[] { 30, 60, 120, 144, 165, 240 })
        {
            c = New();
            float dt = 1f / hz, prev = c.X;
            bool smooth = true;
            for (int i = 0; i < hz; i++)
            {
                c.Update(dt, 600, 500, false, 0, 0, false, false, Scr);
                smooth &= c.X >= prev - .001f && c.X <= 562.01f;
                prev = c.X;
            }
            Check(hz + " Hz 換邊沒有折返", smooth && Math.Abs(c.X - 562) < .1f);
            for (int i = 1; i <= hz; i++)
                c.Update(dt, 600 + i * 1000f / hz, 500, false, 0, 0, false, false, Scr);
            float lag = 1562 - c.X;
            minLag = Math.Min(minLag, lag); maxLag = Math.Max(maxLag, lag);
            int settled = 0;
            for (int i = 1; i <= hz; i++)
            {
                c.Update(dt, 1600, 500, false, 0, 0, false, false, Scr);
                if (Math.Abs(c.X - 1562) > 2) settled = i;
            }
            log.AppendFormat("{0} Hz：1000 px/s 平移，落後定位點 {1:0.0} px，停下後 {2:0} ms 內穩定在 ±2 px\r\n", hz, lag, (settled + 1) * 1000f / hz);
            Check(hz + " Hz 追上並停穩", lag > 0 && lag < 150 && (settled + 1) * dt < .45f && c.Now == Act.Idle);
        }
        Check("各更新率追蹤差異小於 3 px", maxLag - minLag < 3);
        c = New();
        int elapsed = 0;
        int[] intervals = { 4, 8, 15, 33, 40 };
        for (int i = 0; i < 50; i++)
        {
            int ms = intervals[i % intervals.Length];
            elapsed += ms;
            c.Update(ms / 1000f, 500 + elapsed, 500, false, 0, 0, false, false, Scr);
        }
        Check("不規則影格間隔仍維持追蹤距離", Math.Abs((1462 - c.X) - minLag) < 3);
        c = new Cat(); c.S = 1.5f;
        c.Update(H, -1, 1, false, 0, 0, false, false, new RectangleF(-1920, 0, 1920, 1080));
        Check("負座標螢幕首次顯示就在邊界內", c.X <= -57 && c.Y >= 126);
    }

    static float HitError(Cat c, int button, float x, float y)
    {
        PointF[] points = c.Probe();
        PointF paw = points[button == 1 ? 2 : 1];
        if (button == 3) paw = new PointF((paw.X + points[2].X) / 2, (paw.Y + points[2].Y) / 2);
        return Dist(c.X + paw.X * c.S - x, c.Y + paw.Y * c.S - y);
    }

    // 移動的最後一格按下，接著停住。用大桌面隔離靠近邊界時的換邊行為。
    static float MovingClick(int hz, int button, float angle)
    {
        RectangleF desktop = new RectangleF(-2000, -2000, 4000, 4000);
        float x = 1000 * (float)Math.Cos(angle), y = 1000 * (float)Math.Sin(angle);
        Cat c = new Cat();
        int hits = 0; float miss = 0;
        for (int i = 0; i < hz * 2; i++)
        {
            float t = Math.Min(1, (float)i / hz);
            c.Update(1f / hz, x * t, y * t, i == hz && button == 1, i == hz ? button : 0, 0, false, false, desktop);
            Cue sound = CatAudio.Feedback(c, true, false);
            if (sound == Cue.None) continue;
            float delay = (i - hz + 1f) / hz;
            if (sound != (button == 3 ? Cue.Pats : Cue.Pat) || delay < .09f || delay >= .17f) return float.PositiveInfinity;
            miss = HitError(c, button, x, y);
            hits++;
        }
        return hits == 1 ? miss : float.PositiveInfinity;
    }

    static void CheckPaws()
    {
        foreach (int hz in new int[] { 30, 60, 120, 144, 165, 240 })
        {
            float worst = 0;
            for (int b = 1; b <= 3; b++)
                for (int i = 0; i < 8; i++)
                    worst = Math.Max(worst, MovingClick(hz, b, i * (float)Math.PI / 4));
            Check(hz + " Hz 八方向 1000 px/s 急停點擊，僅發聲一次，最大落掌誤差 " + worst.ToString("0.00") + " px", worst < 4);
        }
        Act[] paw = { Act.PawLeft, Act.PawRight, Act.PawBoth };
        for (int b = 1; b <= paw.Length; b++)
        {
            Cat c = New(); int hits = 0; float at = 0, miss = 0; Act? hit = null;
            bool correctSound = true;
            for (int i = 0; i < 60; i++)
            {
                Step(c, 500, 500, false, i == 0 ? b : 0);
                correctSound &= CatAudio.Feedback(c, false, true) == Cue.None;
                Cue cue = CatAudio.Feedback(c, true, false);
                if (cue == Cue.None) continue;
                correctSound &= cue == (b == 3 ? Cue.Pats : Cue.Pat);
                hits++; hit = c.PawHit; at = (i + 1) * H;
                miss = HitError(c, b, 500, 500);
            }
            Check("滑鼠鍵 " + b + " 落掌時僅發聲一次，落點誤差小於 4 px", correctSound && hits == 1 && hit == paw[b - 1] && at >= .09f && at < .17f && miss < 4);
        }
        Cat rapid = New(); int count = 0; bool ordered = true;
        for (int i = 0; i < 60; i++)
        {
            Step(rapid, 500, 500, false, i == 0 ? 1 : i == 3 ? 2 : 0);
            if (!rapid.PawHit.HasValue) continue;
            ordered &= count < 2 && rapid.PawHit == paw[count];
            count++;
        }
        Check("間隔 50 ms 快速連點，兩次拍擊依序發聲", ordered && count == 2);
        Cat held = New();
        Step(held, 500, 500, true, 1);
        Run(held, .4f, 500, 500, 425, 538, true);
        Run(held, .6f, 425, 538, 425, 538, true);
        PointF[] feet = held.Probe();
        float gripX = held.X + (feet[1].X + feet[2].X) / 2, gripY = held.Y + (feet[1].Y + feet[2].Y) / 2;
        Check("拖曳停穩後，雙掌中心對準游標", held.Now == Act.Hold && Dist(gripX - 425, gripY - 538) < 2);
        Check("持續按住不重播拍擊", CatAudio.Feedback(held, true, true) == Cue.None);
        Cat volume = New();
        Step(volume, 500, 500, false, 0, 0, true);
        Check("音量鍵只由喵聲設定控制", CatAudio.Feedback(volume, true, false) == Cue.None && CatAudio.Feedback(volume, false, true) == Cue.Meow);
        Cat paused = New();
        Step(paused, 500, 500, false, 1); Step(paused, 500, 500, false, 3); paused.CancelPaw();
        bool quiet = true;
        for (int i = 0; i < 60; i++) { Step(paused, 500, 500); quiet &= !paused.PawHit.HasValue; }
        Check("暫停會清除尚未落掌的聲音", quiet);
        Check("舊設定預設開啟拍擊聲，音量鍵開關互相獨立",
            Overlay.ClickSoundEnabled("0,100,0,0,0".Split(',')) && !Overlay.ClickSoundEnabled("0,100,0,1,0,0".Split(','))
            && Overlay.ClickSoundEnabled("0,100,0,0,1,1".Split(',')));
        using (SoundPlayer one = CatAudio.LoadPat(false))
        using (SoundPlayer two = CatAudio.LoadPat(true))
            Check("單掌、雙掌 WAV 分別內嵌且可預載", one.IsLoadCompleted && two.IsLoadCompleted && one.Stream.Length > 44 && two.Stream.Length > one.Stream.Length);
    }

    // 從建好的 Windows 游標讀回點擊位置，確認它就是毛線尖端，而且圖案沒有被切掉
    static void CheckPointer()
    {
        int[] menu = (int[])Pointer.Menu.Clone(); Array.Sort(menu);
        bool ids = menu.Length == Pointer.Names.Length;
        for (int i = 0; ids && i < menu.Length; i++) ids = menu[i] == i;
        Check("標記編號與舊設定檔相容，選單列出每一種", ids && Pointer.Dot == 0 && Pointer.Paw == 1 && Pointer.Original == 2);

        foreach (float k in new float[] { 1, 1.25f, 1.5f, 1.75f, 2, 2.5f, 3 })
        {
            bool tip = true, first = true, whole = true;
            for (int link = 0; link < 2; link++)
            {
                IntPtr cur = Pointer.Create(Pointer.Yarn, link == 1, k);
                Native.ICONINFO info; bool read = Native.GetIconInfo(cur, out info);
                Native.DeleteObject(info.Color); Native.DeleteObject(info.Mask); Native.DestroyCursor(cur);
                using (Bitmap b = Pointer.Draw(Pointer.Yarn, link == 1, k))
                {
                    tip &= read && !info.Icon && IsYarn(b.GetPixel(info.HotX, info.HotY));
                    for (int y = 0; y < b.Height; y++)
                        for (int x = 0; x < b.Width; x++)
                        {
                            Color c = b.GetPixel(x, y);
                            if (IsYarn(c)) first &= x >= info.HotX - k && x + y >= info.HotX + info.HotY - 1.5f * k;
                            if (x == 0 || y == 0 || x == b.Width - 1 || y == b.Height - 1) whole &= c.A == 0;
                        }
                }
            }
            Check("毛線球 " + (int)(k * 100) + "%：點擊位置就是線尾尖端，圖案完整", tip && first && whole);
        }
    }
    static bool IsYarn(Color c) { return c.A > 200 && c.B < 150; } // 排除白邊

    static void CheckCoats(string dir)
    {
        string[] names = { "黑貓", "橘虎斑", "灰虎斑", "白貓", "三花", "金瞳黑貓" };
        bool compatible = Coat.All.Length >= names.Length;
        for (int i = 0; compatible && i < names.Length; i++) compatible = Coat.All[i].Name == names[i];
        Check("原有花色索引不變，金瞳黑貓可由選單選取", compatible && Coat.All[5] == Coat.GoldenEyes);

        using (Bitmap icon = new Bitmap(160, 124))
        {
            Cat cat = New();
            cat.Coat = Coat.GoldenEyes;
            using (Graphics g = Graphics.FromImage(icon)) cat.Draw(g, 80, 100);
            int gold = 0, red = 0;
            for (int y = 0; y < icon.Height; y++)
                for (int x = 0; x < icon.Width; x++)
                {
                    Color p = icon.GetPixel(x, y);
                    if (p.R > 165 && p.G > 115 && p.B < 75) gold++;
                    if (p.R > 165 && p.G < 110 && p.B < 110) red++;
                }
            Check("100% 大小可見金色眼圈，沒有紅色項圈", gold > 12 && red == 0);
        }

        // 同一隻貓直接換造型，骨架及接觸點不可改變。
        bool same = true;
        using (Bitmap sheet = new Bitmap(1400, 660))
        using (Graphics g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.FromArgb(223, 226, 230));
            for (int i = 0; i < Cat.Names.Length; i++)
            {
                Act act = (Act)i;
                Cat c = Demo(act, 1.65f);
                Advance(c, act, Length(act) * .43f);
                PointF[] before = c.Probe();
                c.Coat = Coat.GoldenEyes;
                c.Draw(g, 100 + i % 7 * 200, 185 + i / 7 * 220);
                PointF[] after = c.Probe();
                for (int j = 0; j < before.Length; j++) same &= before[j] == after[j];
            }
            sheet.Save(Path.Combine(dir, "golden-eyes.png"));
        }
        Check("金瞳黑貓各動作均能繪製，切換時頭、腳和尾尖位置不變", same);
    }

    public static int Run(string dir)
    {
        log = new StringBuilder(); H = 1 / 60f; Directory.CreateDirectory(dir); File.Delete(Path.Combine(dir, "result.txt")); Cat c; // 先清掉舊結果，中途當掉才不會誤認為通過
        CheckClock();
        CheckFollow();
        CheckSlip("水平慢走", 45, 0, 8);
        CheckSlip("垂直慢走", 0, 45, 10);
        CheckSlip("垂直行走", 0, 100, 45);
        CheckSlip("斜向行走", 70.71f, 70.71f, 30);
        CheckPaws();
        CheckPointer();
        CheckCoats(dir);
        c = New(); Check("剛停下時站著", c.Now == Act.Idle); Still(c, 3); Check("停一下會坐下", c.Now == Act.Sit);
        c = New(); Run(c, 1.2f, 500, 500, 640, 500); Check("慢速走路", c.Now == Act.Walk);
        c = New(); Run(c, 1, 500, 500, 1500, 500); Check("快速奔跑", c.Now == Act.Run); Run(c, 2, 1500, 500, 1500, 500); Check("停下後追上游標", Math.Abs(c.X - 1500) < 60 && Math.Abs(c.Y - 497) < 20 && c.Now == Act.Idle);
        for (int b = 1; b <= 3; b++) { c = New(); Step(c, 500, 500, true, b); Still(c, .1f); Check("滑鼠鍵 " + b + " 揮掌", c.Now == (b == 1 ? Act.PawLeft : b == 2 ? Act.PawRight : Act.PawBoth)); Still(c, 1); Check("揮掌後恢復", c.Now == Act.Idle); }
        c = New(); Step(c, 500, 500, true, 1); Run(c, .6f, 500, 500, 560, 480, true); Check("拖曳時抓住", c.Now == Act.Hold); Run(c, 1, 560, 480, 560, 480); Check("放開後結束拖曳", c.Now != Act.Hold);
        c = New(); for (int i = 0; i < 24; i++) Step(c, 500, 500, false, 0, i % 5 == 0 ? -120 : 0); Check("滾輪翻滾", c.Now == Act.Roll); Still(c, 2); Check("翻滾後恢復", c.Now == Act.Idle);
        c = New(); Shake(c, 25, 8); Check("輕搖呼嚕", c.Now == Act.Purr); Still(c, 4); Check("呼嚕後恢復", c.Now == Act.Idle || c.Now == Act.Sit);
        c = New(); Shake(c, 90, 5); Check("猛搖轉暈", c.Now == Act.Dizzy); Still(c, 5); Check("暈完恢復", c.Now == Act.Idle || c.Now == Act.Sit);
        c = New(); for (int i = 0; i < 12; i++) Step(c, 500, 500, false, 0, 0, true); Check("音量鍵喵叫", c.Now == Act.Meow);
        c = New(); for (int i = 0; i < 30; i++) Step(c, 500, 500, false, 0, 0, false, true); Check("忙碌游標時等待", c.Now == Act.Loading);
        c = New(); int seen = 0; bool lie = false; for (int i = 0; i < 60 * 45 && c.Now != Act.Sleep; i++) { Step(c, 500, 500); if (c.Now >= Act.Groom || c.Now == Act.Stretch) seen |= 1 << (int)c.Now; lie |= c.Now == Act.LieDown; }
        Check("閒置時出現小動作", seen != 0); Check("先趴下再睡著", lie && c.Now == Act.Sleep); Still(c, 2); Run(c, .4f, 500, 500, 600, 500); Check("移動時先醒來", c.Now == Act.Wake); Run(c, 4, 600, 500, 600, 500); Check("醒來後跟上", Math.Abs(c.X - 600) < 60);
        foreach (PointF q in new PointF[] { new PointF(3, 3), new PointF(1917, 3), new PointF(3, 1077), new PointF(1917, 1077) })
        { c = New(); Run(c, 3, 500, 500, q.X, q.Y); Run(c, 2, q.X, q.Y, q.X, q.Y); Check("角落 " + q.X + "," + q.Y + " 留在畫面內", c.X > 20 && c.X < 1900 && c.Y > 78 && c.Y <= 1080); }

        // 滑順度：21x21 種動作切換，頭部每格位移的變化量（加速度）不得出現跳格
        float worst = 0, tail = 0; string at = "", tat = ""; object gate = new object();
        System.Threading.Tasks.Parallel.For(0, 21, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, delegate (int a)
        {
            float headMax = 0, tailMax = 0; int headTo = 0, tailTo = 0;
            for (int b = 0; b < 21; b++)
            {
                H = 1 / 60f; Cat q = New(); q.Play((Act)a); Still(q, .7f); H = 1 / 240f; Step(q, 500, 500); PointF[] p0 = q.Probe(); Step(q, 500, 500); PointF[] p1 = q.Probe(); q.Play((Act)b);
                for (int i = 0; i < 120; i++)
                {
                    Step(q, 500, 500); PointF[] p2 = q.Probe();
                    float h = Dist(p2[0].X - 2 * p1[0].X + p0[0].X, p2[0].Y - 2 * p1[0].Y + p0[0].Y), tl = Dist(p2[5].X - p1[5].X, p2[5].Y - p1[5].Y);
                    if (h > headMax) { headMax = h; headTo = b; }
                    if (tl > tailMax) { tailMax = tl; tailTo = b; }
                    p0 = p1; p1 = p2;
                }
                H = 1 / 60f;
            }
            lock (gate)
            {
                if (headMax > worst) { worst = headMax; at = (Act)a + "→" + (Act)headTo; }
                if (tailMax > tail) { tail = tailMax; tat = (Act)a + "→" + (Act)tailTo; }
            }
        });
        H = 1 / 60f;
        log.AppendLine("441 種切換（240 fps 細切）：頭部最大加速度 " + worst.ToString("0.00") + " 單位/格² (" + at + ")，尾尖最大位移 " + tail.ToString("0.0") + " 單位/格 (" + tat + ")");
        Check("動作切換沒有跳格", worst < .6f && tail < 5);

        // 8 方向
        using (Bitmap bmp = new Bitmap(1600, 200)) using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(205, 214, 220));
            for (int i = 0; i < 8; i++)
            { c = New(); float a = i * (float)Math.PI / 4, x = 960 + 250 * (float)Math.Cos(a), y = 540 + 250 * (float)Math.Sin(a); Run(c, 3, 960, 540, 960, 540); Run(c, 1, 960, 540, x, y); c.S = 1.8f; c.Coat = Coat.All[i % Coat.All.Length]; c.Draw(g, 100 + i * 200, 165); }
            bmp.Save(Path.Combine(dir, "directions.png"));
        }
        // 每個動作 10 格
        using (Bitmap bmp = new Bitmap(1700, 21 * 150)) using (Graphics g = Graphics.FromImage(bmp)) using (Font f = new Font("Microsoft JhengHei", 13))
        {
            g.Clear(Color.FromArgb(205, 214, 220));
            for (int a = 0; a < 21; a++)
            {
                c = Demo((Act)a); float len = Length((Act)a); g.DrawString(Cat.Names[a], f, Brushes.Black, 6, a * 150 + 70);
                for (int i = 0; i < 10; i++) { c.S = 1.35f; c.Draw(g, 180 + i * 158, a * 150 + 132); c.S = 1; Advance(c, (Act)a, len / 10); }
            }
            bmp.Save(Path.Combine(dir, "actions.png"));
        }
        // 展示影格（30 fps、4 秒）
        string fr = Path.Combine(dir, "frames"); Directory.CreateDirectory(fr); Cat[] all = new Cat[21]; Stopwatch sw = new Stopwatch(); int draws = 0;
        for (int a = 0; a < 21; a++) { all[a] = Demo((Act)a); all[a].Coat = Coat.All[a % Coat.All.Length]; }
        using (Bitmap bmp = new Bitmap(1050, 480)) using (Graphics g = Graphics.FromImage(bmp)) using (Font f = new Font("Microsoft JhengHei", 11)) using (StringFormat sf = new StringFormat())
        {
            sf.Alignment = StringAlignment.Center;
            for (int n = 0; n < 120; n++)
            {
                g.Clear(Color.FromArgb(205, 214, 220));
                for (int a = 0; a < 21; a++)
                {
                    float x = 75 + a % 7 * 150, y = 128 + a / 7 * 160; Cat k = all[a]; float len = Length((Act)a);
                    if (n > 0 && (int)(n / 30f / len) != (int)((n - 1) / 30f / len)) k.Play((Act)a);
                    g.DrawString(Cat.Names[a], f, Brushes.Black, x, y + 8, sf); sw.Start(); k.Draw(g, x, y); sw.Stop(); draws++; Advance(k, (Act)a, 1 / 30f);
                }
                bmp.Save(Path.Combine(fr, n.ToString("000") + ".png"));
            }
        }
        log.AppendLine("每次繪圖平均 " + (sw.Elapsed.TotalMilliseconds / draws).ToString("0.00") + " ms");
        log.AppendLine(fails == 0 ? "ALL PASS" : fails + " FAILED"); File.WriteAllText(Path.Combine(dir, "result.txt"), log.ToString(), Encoding.UTF8); return fails;
    }
    static float Dist(float x, float y) { return (float)Math.Sqrt(x * x + y * y); }
    static float Length(Act a) { return a == Act.Walk ? .8f : a == Act.Run ? .4f : a == Act.Roll ? 1 : Cat.Seconds(a); }
    static Cat Demo(Act a, float scale = 1) { Cat c = New(scale); if (a == Act.Wake) { c.Play(Act.Sleep); Still(c, 2); } c.Play(a); if (a == Act.Walk || a == Act.Run || a == Act.Sit || a == Act.Sleep || a == Act.Loading || a == Act.Hold) Still(c, 1.2f); return c; }
    static void Advance(Cat c, Act a, float sec) { int n = Math.Max(1, (int)Math.Round(sec * 60)); for (int i = 0; i < n; i++) { Step(c, 500, 500, false, 0, a == Act.Roll && i % 6 == 0 ? -40 : 0); if (a <= Act.Loading || a == Act.Sleep || a == Act.Hold || a == Act.Roll) c.KeepPlaying(); } }
}
