// 貓的行為：決定現在做什麼動作 (Update/Choose)，以及每個動作的目標姿勢 (BuildTarget)。
// 每個姿勢參數都由兩級臨界阻尼彈簧追向目標，位置、速度、加速度都連續：慢進、快走、慢停，任意動作互切也不會跳格。
using System;
using System.Collections.Generic;
using System.Drawing;

enum Act { Idle, Walk, Run, Sit, Loading, LieDown, Sleep, Wake, PawLeft, PawRight, PawBoth, Dizzy, Purr, Stretch, Meow, Roll, Hold, Groom, Scratch, Yawn, Look }

partial class Cat
{
    public static readonly string[] Names = { "站立", "走路", "奔跑", "坐下", "等待載入", "趴下", "睡覺", "醒來", "左掌", "右掌", "雙掌撲", "轉暈跌倒", "呼嚕轉圈", "伸懶腰", "喵叫", "翻滾", "抓住拖曳", "舔毛洗臉", "搔癢", "打哈欠", "東張西望" };
    //                                           Idle Walk Run Sit Load Lie  Slp Wake  L    R    Both  Dizzy Purr  Str   Meow  Roll Hold Groom Scr   Yawn  Look
    static readonly float[] Dur =              { 0,   0,   0,  0,  0,  1.8f, 0,  2.0f, .32f, .32f, .38f, 3.7f, 2.7f, 2.8f, 1.15f, 0,  0,   3.6f, 2.0f, 1.8f, 2.8f }; // 0 = 循環

    // 姿勢參數索引；腳各佔 x,y,z 三格
    const int HX = 0, HY = 1, HR = 2, CX = 3, CY = 4, CR = 5, DX = 6, DY = 7, HW = 8, HP = 9, HL = 10, F1 = 11, F2 = 14, B1 = 17, B2 = 20,
        TL = 23, TC = 24, TS = 25, TK = 26, TW = 27, EAR = 28, EYE = 29, HAP = 30, MTH = 31, N = 32;
    //                                 臀 x y r      胸 x y r      頭 x y  轉 俯 傾   右前腳      左前腳       右後腳       左後腳       尾 抬 捲 側 側捲 擺  耳 眼 笑 嘴
    static readonly float[] Stand = { -15,26,12.5f,  12,27,11.5f,  23,46,  0, 0, 0,  14,0,6,     14,0,-6,    -16,0,6.5f,  -16,0,-6.5f,  70, 35, 0, 0, 9,   0, 1, 0, 0 };
    static readonly float[] Sitting={  -8,15,15.5f,   3,31,11.5f,   8,53,  0, 0, 0,  12,0,5,     12,0,-5,      3,0,10,      3,0,-10,    -42, 45, 15,115, 7,  0, 1, 0, 0 };
    static readonly float[] Loaf =  { -10,13,14,      9,14,12,     17,33,  0, 0, 0,  17,0,5,     17,0,-5,     -3,0,10,     -3,0,-10,    -30, 30, 30,120, 3,  0, 1, 0, 0 };
    static readonly float[] Asleep_=P(Loaf, HY,12, CY,12, DX,20, DY,15, HP,-14, HL,8, TK,150, TW,1, EAR,.25f, EYE,0);
    static readonly float[] Bow =   { -16,27,12.5f,   9,12,11,     22,20,  0,-6, 0,  34,0,6.5f,  34,0,-6.5f,  -18,0,6.5f,  -18,0,-6.5f, 95, 30, 0, 0, 6,  .3f,0,.6f,0 };
    static readonly float[] Reach = P(Stand, HX,-9, HY,24, CX,16, CY,29, DX,30, DY,46, HP,12, B1,-34, TL,20, TC,30, EYE,.0f);
    static readonly float[] Crouch= P(Stand, HY,20, CY,18, DY,34, TL,30);
    static readonly float[] Rear =  {  -9,19,13.5f,   1,39,11.5f,   7,60,  0, 8, 0,  20,50,6,    20,50,-6,    -5,0,8,      -5,0,-8,     15, 30, 0, 0, 8,   0, 1, 0, 0 };
    static readonly float[] BallP = {  -3,17,16.5f,   3,17,16.5f,  10,20,  0,-35,0,  10,5,5,     10,5,-5,      1,3,8,       1,3,-8,     -70,-120, 0, 0, 0,  .9f,0, 0, 0 };
    static readonly float[] Back =  { -14,12,12.5f,  12,12,11.5f,  30,16,  0,-10,62, 17,34,6,    10,37,-6,    -9,33,7,    -18,36,-7,    4,  0, 0, 10,10,  .7f,1, 0,.35f };

    public float X, Y, S = 1; public Act Now = Act.Idle; public Coat Coat = Coat.All[0]; public bool JustMeowed;
    public Act? PawHit { get; private set; }
    public bool Asleep { get { return Now == Act.Sleep && u > 2; } }
    public float Yaw { get { return yaw + extra; } }
    internal float FootHeight(int foot) { return p[F1 + 3 * foot + 1]; }

    readonly float[] p = (float[])Stand.Clone(), v = new float[N], t = new float[N];
    readonly float[] goal = (float[])Stand.Clone(), goalV = new float[N]; // 第一級彈簧：先把階梯狀的目標磨成曲線
    float yaw = 150, yawV, yawT = 150, yawG = 150, yawGV, extra, roll, rollV, rollT, rollG, rollGV, tailDrag, tailV, lookX, lookY, stiff = 16, stiffNow = 13, near = -1;
    float u, time, idle, rolling, blink = 3, vx, vy, side = 1, gait, runMix, fidget = 6, demo;
    float mx, my, downX, downY; bool placed, walking, dragging, seated, struck; Act demoAct; int lastFidget, pendingPaw;
    readonly float[] fx = new float[6], want = new float[6]; const int FxZzz = 0, FxStars = 1, FxHearts = 2, FxLoad = 3, FxMeow = 4, FxImpact = 5;
    PointF strike; float strikeAng, impact; bool strikeOnTop;
    readonly float[] tailL = new float[TailN + 1], tailLV = new float[TailN + 1], tailS = new float[TailN + 1], tailSV = new float[TailN + 1]; // 尾巴每一節的仰角與側角
    float stepX = 1, stepZ, earX, earY, earVX, earVY, headX, headY; bool settled;
    struct Turned { public float Time, Travel; }
    float extremeX, travel, extraV; int dir = 1; readonly Queue<Turned> turns = new Queue<Turned>(); readonly Random rnd = new Random();

    static float[] P(float[] b, params float[] kv) { float[] r = (float[])b.Clone(); for (int i = 0; i < kv.Length; i += 2) r[(int)kv[i]] = kv[i + 1]; return r; }
    static float Ease(float a, float b, float x) { x = Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    static float Wrap(float d) { d = (d + 180) % 360; return d < 0 ? d + 180 : d - 180; }
    // 臨界阻尼彈簧的解析解：任何更新率都穩定
    static void Spring(ref float x, ref float vel, float goal, float w, float dt)
    { float d = x - goal, k = (vel + w * d) * dt, e = (float)Math.Exp(-w * dt); x = goal + (d + k) * e; vel = (vel - w * k) * e; }
    // 兩級串接、頻率各加倍：總延遲和單級相同，但起步從零加速度開始
    static void Glide(ref float x, ref float vel, ref float g, ref float gv, float target, float w, float dt)
    { Spring(ref g, ref gv, target, w * 2, dt); Spring(ref x, ref vel, g, w * 2, dt); }
    void Blend(float[] a, float[] b, float k) { for (int i = 0; i < N; i++) t[i] = a[i] + (b[i] - a[i]) * k; }

    void Start(Act a) { yaw += extra; yawG += extra; yawV += extraV; yawGV += extraV; extra = extraV = 0; Now = a; u = 0; struck = false; near = Cos(yaw * Rad) >= 0 ? 1 : -1; } // near：靠觀看者那一側
    /// 從選單播放指定動作；循環動作播 4 秒
    public void Play(Act a) { pendingPaw = 0; demo = Seconds(a); demoAct = a; Start(a); }

    public static float Seconds(Act a) { return Dur[(int)a] > 0 ? Dur[(int)a] : 4; }
    public void KeepPlaying() { demo = 4; }
    public void CancelPaw()
    {
        pendingPaw = 0; PawHit = null;
        if (Swatting) { demo = 0; Start(Act.Idle); }
    }

    /// click: 0 無 1 左 2 右 3 中
    public void Update(float dt, float cx, float cy, bool down, int click, int wheel, bool volumeKey, bool busy, RectangleF scr)
    {
        JustMeowed = false; PawHit = null;
        if (dt <= 0) return;
        float oldSide = side;
        if (cx + 95 * S > scr.Right) side = -1;
        else if (cx - 95 * S < scr.Left) side = 1;
        else if (placed && Math.Abs(cx - X) > 42 * S) side = X > cx ? 1 : -1;
        if (!placed)
        {
            placed = true; mx = extremeX = cx; my = cy;
            oldSide = side;
            X = cx + side * 38 * S; Y = Clamp(cy - 3 * S, scr.Top + 84 * S, scr.Bottom - 6 * S);
        }
        if (click == 1) { downX = cx; downY = cy; }
        if (!down) dragging = false; else if (Math.Abs(cx - downX) + Math.Abs(cy - downY) > 10 * S) dragging = true;

        // 較長的影格分段積分。滑鼠位置內插，按鍵與滾輪事件只消費一次。
        int steps = Math.Max(1, (int)Math.Ceiling(dt * 120 - .0001f));
        float x0 = mx, y0 = my;
        for (int i = 1; i <= steps; i++)
        {
            float a = i / (float)steps;
            float x = x0 + (cx - x0) * a, y = y0 + (cy - y0) * a;
            float grip = Now == Act.Hold ? Ease(0, .10f, u) : 0;
            float tx = x + (oldSide + (side - oldSide) * a) * (38 - 16 * grip) * S;
            float ty = Clamp(y + (9 * grip - 3) * S, scr.Top + 84 * S, scr.Bottom - 6 * S);
            Follow(dt / steps, tx, ty, grip);
            Step(dt / steps, x, y, down, click, wheel, volumeKey, busy);
            click = wheel = 0;
        }
    }

    void Step(float dt, float cx, float cy, bool down, int click, int wheel, bool volumeKey, bool busy)
    {
        time += dt; u += dt; demo -= dt;
        float moved = Math.Abs(cx - mx) + Math.Abs(cy - my); travel += moved; mx = cx; my = cy;
        int shake = Shake(cx);
        idle = moved > 0 || down || click > 0 || wheel != 0 || volumeKey || busy ? 0 : idle + dt;
        rolling -= dt; if (wheel != 0) { rolling = .5f; rollT += (wheel > 0 ? 1 : -1) * Math.Min(360, Math.Abs(wheel) * .9f) * (Cos(yaw * Rad) > 0 ? 1 : -1); }

        float speed = (float)Math.Sqrt(vx * vx + vy * vy) / S;
        walking = speed > (walking ? 6 : 16);
        Choose(shake, click, volumeKey, busy, speed);
        Turn_(dt, cx, cy, speed);
        BuildTarget(dt, cx, cy, speed);
        Animate(dt);
    }

    // 抬掌時收緊跟隨與轉向的彈簧，讓貓在落掌前追上游標，收掌時再放鬆。
    float PounceBoost
    {
        get { return Swatting && demo <= 0 ? 40 * Ease(0, .02f, u) * (1 - Ease(.14f, .26f, u)) : 0; }
    }

    // 持續追蹤微小位移，只有步態需要起步門檻。特殊動作期間讓速度自然衰減。
    void Follow(float dt, float tx, float ty, float grip)
    {
        if (demo > 0 || Now == Act.Dizzy || Now == Act.Purr || Now == Act.Sleep || (Now == Act.Wake && u < .3f))
        {
            float decay = (float)Math.Exp(-14 * dt);
            X += vx * (1 - decay) / 14; Y += vy * (1 - decay) / 14;
            vx *= decay; vy *= decay;
            return;
        }
        float dist = Math.Max(Math.Abs(tx - X), Math.Abs(ty - Y)) / S;
        float w = 14 + 6 * Ease(60, 360, dist) + 30 * grip + PounceBoost;
        Spring(ref X, ref vx, tx, w, dt); Spring(ref Y, ref vy, ty, w, dt);
    }

    // 1.1 秒內來回 5 次：0 沒有、1 輕搖、2 用力搖
    int Shake(float cx)
    {
        float min = 14 * S; int d = dir;
        if (dir >= 0) { if (cx > extremeX) extremeX = cx; else if (extremeX - cx > min) d = -1; }
        if (dir <= 0) { if (cx < extremeX) extremeX = cx; else if (cx - extremeX > min) d = 1; }
        if (d == dir) return 0;
        dir = d; extremeX = cx; Turned n; n.Time = time; n.Travel = travel; turns.Enqueue(n);
        while (time - turns.Peek().Time > 1.1f) turns.Dequeue();
        if (turns.Count < 5) return 0;
        Turned f = turns.Peek(); float sp = (travel - f.Travel) / S / Math.Max(.05f, time - f.Time); turns.Clear();
        return sp > 750 ? 2 : 1;
    }

    bool Swatting { get { return Now == Act.PawLeft || Now == Act.PawRight || Now == Act.PawBoth; } }
    void Choose(int shake, int click, bool volumeKey, bool busy, float speed)
    {
        bool once = Dur[(int)Now] > 0, running = once && u < Dur[(int)Now];
        // 連點只能打斷收掌。先讓這一掌拍下去，下一掌才不會不停重播抬手。
        if (click > 0) { demo = 0; pendingPaw = click; }
        if (Swatting && !struck) return;
        if (pendingPaw != 0)
        {
            Start(pendingPaw == 1 ? Act.PawLeft : pendingPaw == 2 ? Act.PawRight : Act.PawBoth);
            pendingPaw = 0;
            return;
        }
        if (shake == 2 && Now != Act.Dizzy) { demo = 0; seated = false; Start(Act.Dizzy); return; }
        if (Now == Act.Dizzy && running) return;
        if (shake == 1 && Now != Act.Purr) { demo = 0; seated = false; Start(Act.Purr); return; }
        if (volumeKey && Now != Act.Meow) { JustMeowed = true; Start(Act.Meow); return; }
        if (demo > 0) { if (Now != demoAct) Start(demoAct); return; }
        if (dragging) { if (Now != Act.Hold) { seated = false; Start(Act.Hold); } return; }
        if (rolling > 0) { if (Now != Act.Roll) Start(Act.Roll); return; }

        // 閒著時的小動作遇到滑鼠移動就中斷，其他一次性動作播完
        bool fidgeting = Now == Act.Stretch || Now == Act.Groom || Now == Act.Scratch || Now == Act.Yawn || Now == Act.Look || Now == Act.LieDown;
        if (Now == Act.Wake && u > .45f && walking) running = false;
        if (running && !(fidgeting && (walking || busy || idle == 0))) return;
        if (Now == Act.Sleep && idle > 0) return;
        if (Now == Act.Sleep) { seated = false; Start(Act.Wake); return; }

        Act next;
        if (walking) { seated = false; next = speed > (Now == Act.Run ? 270 : 330) ? Act.Run : Act.Walk; }
        else if (busy) next = Act.Loading;
        else if (Now == Act.LieDown && idle > 0) next = Act.Sleep;
        else if (idle > 24) next = Act.LieDown;
        else if (seated || idle > 2.2f) { if (!seated) fidget = 3 + (float)rnd.NextDouble() * 2; seated = true; next = Act.Sit; }
        else next = Act.Idle;
        if (next == Act.Sit && Now == Act.Sit && u > fidget && idle > 2)
        {
            Act[] f = { Act.Groom, Act.Look, Act.Yawn, Act.Scratch, Act.Stretch };
            lastFidget = (lastFidget + 1 + rnd.Next(f.Length - 1)) % f.Length; next = f[lastFidget]; fidget = 2.5f + (float)rnd.NextDouble() * 3;
        }
        if (next != Now) Start(next);
    }

    // 身體朝向走 3D yaw，永遠沿最短方向轉；左右移動時微微側向觀看者
    void Turn_(float dt, float cx, float cy, float speed)
    {
        float dx = cx - X, dy = cy - Y;
        bool keep = Now == Act.Dizzy || Now == Act.Purr || Now == Act.Sleep || Now == Act.LieDown || Now == Act.Wake
                 || Now == Act.Stretch || Now == Act.Roll || Now == Act.Groom || Now == Act.Scratch;
        float len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (!keep && len > 6 * S) yawT = (float)Math.Atan2(dy + .6f * len, dx) / Rad;
        if ((Now == Act.Walk || Now == Act.Run) && demo <= 0)
        {
            // 微調游標時仍看著它，速度上來才轉向行進方向。
            float heading = (float)Math.Atan2(vy * 1.4f + .3f * speed * S, vx) / Rad;
            yawT += Wrap(heading - yawT) * Ease(40, 145, speed);
        }
        if (Now == Act.Dizzy && u > 1.2f) yawT = Cos(yawT * Rad) >= 0 ? 24 : 156;
        if (Now == Act.Roll) yawT = Cos(yawT * Rad) >= 0 ? 12 : 168;
        float turn = 12 + 4 * Ease(80, 420, speed) + PounceBoost;
        Glide(ref yaw, ref yawV, ref yawG, ref yawGV, yawG + Wrap(yawT - yawG), turn, dt);
        float was = extra;
        extra = Now == Act.Dizzy ? 720 * Ease(0, 1.55f, u) : Now == Act.Purr ? 360 * Ease(.25f, 2.35f, u) : 0; extraV = (extra - was) / dt; // 被打斷時把旋轉速度交還給 yaw

        if (rolling <= 0) rollT = (float)Math.Round(rollT / 360) * 360;
        Glide(ref roll, ref rollV, ref rollG, ref rollGV, rollT, 13, dt);
        if (Math.Abs(roll - rollT) < .05f && Math.Abs(rollV) < .5f && rolling <= 0) roll = rollT = rollV = rollG = rollGV = 0;
    }

    // 游標在貓身體座標系的地面位置
    V CursorLocal(float cx, float cy)
    { float wx = (cx - X) / S, wz = (cy - Y) / S / SinE, a = (yaw + extra) * Rad; return new V(wx * Cos(a) + wz * Sin(a), 0, wz * Cos(a) - wx * Sin(a)); }

    void BuildTarget(float dt, float cx, float cy, float speed)
    {
        float d = Dur[(int)Now], k; stiff = 13; bool watch = false; float[] rest = seated ? Sitting : Stand;
        Array.Clear(want, 0, want.Length);
        Array.Copy(rest, t, N);
        switch (Now)
        {
            case Act.Idle: Copy(Stand); watch = true; t[TL] = 62; t[TC] = 62 + 12 * Sin(time * 1.9f); break;
            case Act.Sit: Copy(Sitting); watch = true; stiff = 10; break;
            case Act.Loading: Copy(Sitting); want[FxLoad] = 1; t[HP] = 22; t[HL] = 10 * Sin(time * 2.6f); t[HW] = near * 20 + 10 * Sin(time * 1.3f); break;
            case Act.Walk: case Act.Run: Gait(dt, demo > 0 ? (Now == Act.Run ? 420 : 110) : speed); break;

            case Act.LieDown: // 站 → 坐 → 趴，眼皮越來越重
                if (u < .7f) Copy(Sitting); else Copy(Loaf);
                stiff = 8; t[EYE] = 1 - .75f * Ease(.8f, 1.7f, u); break;
            case Act.Sleep: Copy(Asleep_); want[FxZzz] = Ease(.8f, 1.6f, u); stiff = 7; break;
            case Act.Wake: // 睜眼抬頭 → 前伸懶腰 → 後腿伸展 → 站好
                if (u < .35f) { Copy(Loaf); t[EYE] = Ease(.05f, .3f, u); t[DY] += 4; } else if (u < 1.15f) Copy(Bow); else if (u < 1.6f) Copy(Reach); else Copy(Stand);
                stiff = 12; break;
            case Act.Stretch:
                if (u < .25f) Copy(Crouch); else if (u < 1.45f) { Copy(Bow); t[DX] += 1.5f * Sin(u * 5); } else if (u < 2.35f) Copy(Reach); else Copy(Stand);
                stiff = 9; break;

            case Act.PawLeft: case Act.PawRight: case Act.PawBoth: Paw(cx, cy, d); watch = true; break;
            case Act.Hold:
            {
                // 雙掌抬離地面時，抵消俯視投影的高度差，讓拖曳點仍夾在掌心。
                Copy(Rear);
                const float height = 8;
                V c = CursorLocal(cx, cy + height * CosE * S);
                float x = Clamp(c.X, 10, 38), z = Clamp(c.Z, -15, 15), rock = Sin(time * 9);
                t[CX] = 6; t[CY] = 29 + rock; t[DX] = 14; t[DY] = 48 + rock; t[HP] = -5;
                Foot(F1, x, height + rock, z + 4); Foot(F2, x, height - rock, z - 4);
                t[EAR] = .25f; t[TW] = 16; stiff = 22; watch = true; break;
            }
            case Act.Dizzy:
                if (u < 1.55f) { Copy(Crouch); t[TL] = 15; t[TK] = -70; t[HL] = 14 * Sin(u * 12); t[HP] = 8; Trot(u * 22, 5); stiff = 18; }
                else if (u < 3.05f)
                {
                    Copy(Back); stiff = 14;
                    for (int i = 0; i < 4; i++) { t[F1 + i * 3] += 3.5f * Sin(time * 8 + i * 1.7f); t[F1 + i * 3 + 1] += 2 * Sin(time * 6.3f + i * 2.1f); }
                    t[HL] += 6 * Sin(time * 5);
                }
                else { Copy(u < 3.3f ? Crouch : Stand); t[HL] = 12 * Sin(u * 16) * (1 - Ease(3.1f, 3.7f, u)); stiff = 12; } // 搖搖晃晃站起來
                want[FxStars] = u > .5f && u < 3.3f ? 1 : 0; break;
            case Act.Purr:
                Copy(Stand); k = Ease(0, .3f, u) * (1 - Ease(2.3f, 2.7f, u)); Trot(u * 15, 4 * k);
                t[EYE] = 1 - k; t[HAP] = k; t[HL] = 9 * k * Sin(u * 5); t[HP] = 6 * k; t[TL] = 88; t[TW] = 14; t[HY] += .5f * Sin(time * 60) * k; want[FxHearts] = k; break;
            case Act.Meow:
                k = Ease(0, .22f, u) * (1 - Ease(.8f, d, u)); watch = true;
                t[MTH] = k * (.85f + .15f * Sin(u * 30)); t[HP] = 24 * k; t[DY] += 2 * k; t[EYE] = 1 - .95f * k; t[HAP] = 1; t[EAR] = .3f * k; t[TL] += 12 * k; want[FxMeow] = u > .1f && u < .85f ? 1 : 0; stiff = 22; break;
            case Act.Roll: Copy(BallP); stiff = 20; break;

            case Act.Groom: int np = near > 0 ? F1 : F2; // 舔右掌 → 拿來洗耳朵
                Copy(Sitting); t[EYE] = 0; t[HAP] = .7f;
                if (u < 1.7f) { k = Sin(u * 13); Foot(np, 19, 39 + 1.5f * k, near * 6); t[HP] = -18 + 6 * k; t[MTH] = .2f + .15f * k; t[HW] = near * 30; }
                else if (u < 3.2f) { k = Sin((u - 1.7f) * 8); Foot(np, 14 + 2 * k, 57 + 8 * k, near * 15); t[HP] = -14 - 5 * k; t[HL] = near * (14 + 4 * k); t[HW] = near * 30; t[EAR] = .25f + .2f * k; }
                stiff = 15; break;
            case Act.Scratch: // 右後腳抓脖子
                Copy(Sitting); k = Ease(0, .3f, u) * (1 - Ease(1.6f, d, u));
                t[HL] = near * 24 * k; t[HW] = near * 32; t[EYE] = 1 - k; t[HAP] = 1; t[EAR] = .4f * k; t[CX] -= 2 * k;
                if (k > .3f) Foot(near > 0 ? B1 : B2, 9 + 3 * Sin(u * 42), 37 + 5 * Sin(u * 42), near * 17); stiff = 17; break;
            case Act.Yawn:
                k = Ease(.1f, .7f, u) * (1 - Ease(1.2f, 1.65f, u)); Copy(Sitting);
                t[MTH] = 1.25f * k; t[HP] = 26 * k; t[EYE] = 1 - k; t[EAR] = .55f * k; t[DY] += 2 * k; t[HW] = near * 38; break;
            case Act.Look:
                Copy(Sitting); t[HW] = near * (u < .9f ? 75 : u < 1.9f ? -15 : 35); t[HP] = u < 1.9f ? 8 : 0; t[HL] = u < .9f ? 6 : u < 1.9f ? -6 : 0; stiff = 9; break;
        }

        // 呼吸
        k = Sin(time * (Now == Act.Sleep ? 1.7f : 2.5f)) * (Now == Act.Walk || Now == Act.Run ? 0 : 1);
        t[CR] += .45f * k; t[HR] += .45f * k; t[DY] += .5f * k;

        // 尾巴往靠觀看者那側捲；沒有盯著游標的動作，臉也微微側向觀看者
        t[TS] *= near; t[TK] *= near;
        if (!watch && t[HW] == 0 && Now != Act.Roll) t[HW] = 28 * Cos(yaw * Rad);

        // 視線跟著游標，先動眼睛、再轉頭
        float sx = cx - X, sy = cy - Y, hw = Wrap((float)Math.Atan2(sy + 1.45f * Math.Abs(sx), sx) / Rad - yaw - extra), up = Clamp((Y - p[DY] * S - cy) / S * .35f, -22, 25);
        if (watch) { t[HW] = Clamp(hw, -55, 55); t[HP] += up * .42f; }
        float q = 1 - (float)Math.Exp(-dt * 16);
        lookX += (Clamp((hw - p[HW]) / 40, -1, 1) * (watch ? 1 : 0) - lookX) * q; lookY += (Clamp(up / 20, -1, 1) * (watch ? 1 : 0) - lookY) * q;

        blink -= dt; if (blink < 0) blink = 1.8f + (float)rnd.NextDouble() * 4;
        if (blink < .11f) t[EYE] = Math.Min(t[EYE], 0);
        for (int i = 0; i < 6; i++) if (i != FxImpact) fx[i] += (want[i] - fx[i]) * (1 - (float)Math.Exp(-dt * (i == FxMeow ? 16 : 8)));
        impact *= (float)Math.Exp(-dt * 14); fx[FxImpact] += (impact - fx[FxImpact]) * (1 - (float)Math.Exp(-dt * 75));
    }

    void Copy(float[] s) { Array.Copy(s, t, N); }
    void Foot(int i, float x, float y, float z) { t[i] = x; t[i + 1] = y; t[i + 2] = z; }
    void Trot(float ph, float amp) // 原地小碎步
    { for (int i = 0; i < 4; i++) { float a = ph + (i == 0 || i == 3 ? 0 : 3.1416f); t[F1 + i * 3 + 1] += Math.Max(0, Sin(a)) * amp; } }

    // 走路四拍、奔跑前後成對：後腳蹬出時身體伸長，四腳收攏時縮短。
    void Gait(float dt, float speed)
    {
        Copy(Stand);
        // 反投影回地面，再轉進身體座標。保留側向步幅 70% 的上限，等比例縮短兩軸以保住方向。
        float wx = demo > 0 ? speed : vx / S, wz = demo > 0 ? 0 : vy / (SinE * S);
        float ang = demo > 0 ? 0 : (yaw + extra) * Rad, cs = Cos(ang), sn = Sin(ang);
        float forward = wx * cs + wz * sn, lateral = wz * cs - wx * sn;
        float ground = Math.Max(.001f, (float)Math.Sqrt(wx * wx + wz * wz));
        float strideSpeed = Math.Max(ground, Math.Abs(lateral) / .7f);
        float q = 1 - (float)Math.Exp(-dt * 12);
        stepX += (forward / strideSpeed - stepX) * q; stepZ += (lateral / strideSpeed - stepZ) * q;

        runMix += (Ease(220, 520, ground) - runMix) * (1 - (float)Math.Exp(-dt * 7));
        float r = runMix, a = Math.Min(13 + 4 * r, 1.25f * (float)Math.Sqrt(ground)), duty = .62f - .2f * r, lift = Ease(4, 70, speed);
        float frequency = Clamp(strideSpeed * duty / (2 * a), .8f, 3.1f - .3f * r);
        // 步頻到頂後縮短著地時間，減少腳掌滑動，步幅仍在腿長限制內。
        duty = Clamp(2 * a * frequency / strideSpeed, .42f, duty);
        gait += dt * frequency; gait -= (float)Math.Floor(gait);
        footPhase[0] = .25f + .2f * r; footPhase[1] = .75f - .18f * r; footPhase[3] = .5f - .38f * r;
        for (int i = 0; i < 4; i++)
        {
            float ph = (gait + footPhase[i]) % 1, x, y = 0;
            if (ph < duty) x = 1 - 2 * ph / duty;
            else
            {   // 擺盪期兩端的速度和著地期相接，落地前微微回收
                float s = (ph - duty) / (1 - duty), m = -2 * (1 - duty) / duty, s2 = s * s, s3 = s2 * s;
                x = -(2 * s3 - 3 * s2 + 1) + (s3 - 2 * s2 + s) * m + (3 * s2 - 2 * s3) + (s3 - s2) * m;
                y = .5f - .5f * Cos(s * 6.2832f);
            }
            t[F1 + i * 3] += x * a * stepX; t[F1 + i * 3 + 1] = y * lift * (5 + 5 * r);
            t[F1 + i * 3 + 2] = t[F1 + i * 3 + 2] * (1 - .2f * lift) + x * a * stepZ;
        }
        float w = gait * 6.2832f, b = (1 - r) * lift, reach = -r * Cos(w + .19f); // reach：+1 完全伸展、-1 收攏
        float chest = b * 1.1f * Sin(w * 2) + r * 3.4f * Cos(w - 1.26f), hip = b * 1.1f * Sin(w * 2 + 1.6f) + r * 3.4f * Cos(w - 4.4f);
        float hop = r * 1.3f * Cos(w * 2 - 5.3f);
        t[CX] += 4.2f * reach; t[HX] -= 3.6f * reach; t[CY] += chest + hop - r; t[HY] += hip + hop - r;
        t[DX] += r * 4 + 3 * reach; t[DY] += .55f * chest + hop + b * .5f * Sin(w * 2 - .8f) - r * 3; t[HP] += r * (3 * Cos(w - 1.7f) - 2);
        t[TL] = 64 - 42 * r + 7 * r * Cos(w - 4.4f); t[TC] = 55 - 35 * r; t[TW] = 9 + 4 * r; t[EAR] = .45f * r; stiff = 26;
    }

    readonly float[] footPhase = new float[4]; // 第一隻後腳是步態基準，相位固定為零

    // 抬掌、伸展、收掌沿弧線相接。接觸點只發一次事件，特效和聲音共用。
    void Paw(float cx, float cy, float d)
    {
        bool both = Now == Act.PawBoth;
        float k = u / d, lift = Ease(0, .09f, k) * (1 - Ease(.1f, .22f, k));
        float reach = Ease(.08f, .22f, k) * (1 - Ease(.47f, .88f, k));
        float retract = Ease(.47f, .64f, k) * (1 - Ease(.64f, .90f, k));
        V c = CursorLocal(cx, cy);
        float dx = Clamp(c.X, 14, 41), dz = Clamp(c.Z, -16, 16);
        stiff = 26;
        if (both) Blend(seated ? Sitting : Stand, Rear, lift * .55f);
        t[CX] += 5 * reach - 2 * lift; t[CY] -= (both ? 9 : 5) * reach;
        t[DX] += 6 * reach - 2 * lift; t[DY] += 2 * lift - (both ? 13 : 7) * reach;
        t[HP] -= 5 * reach; t[EAR] = .18f * reach; t[TL] += 12 * reach;
        for (int f = F1; f <= F2; f += 3)
        {
            if (!both && f != (Now == Act.PawRight ? F1 : F2)) continue;
            float sideZ = f == F1 ? 1 : -1;
            float x = t[f] + 5 * lift + (dx - t[f]) * reach;
            float z = dz + (both ? 5 * sideZ : 0);
            Foot(f, x, 33 * lift + 7 * retract, t[f + 2] + (z - t[f + 2]) * reach + sideZ * lift * 3);
        }
        if (struck || k < .36f) return;
        struck = true; PawHit = Now; impact = 1.15f;
        SetView();
        PointF hit = Pos(dx, 0, dz).P;
        strike = new PointF(X + hit.X * S, Y + hit.Y * S);
        strikeAng = (float)Math.Atan2(hit.Y, hit.X); strikeOnTop = hit.Y > -4;
    }

    void Animate(float dt)
    {
        stiffNow += (stiff - stiffNow) * (1 - (float)Math.Exp(-dt * 18)); // 力道也漸變，慢動作接快動作才不會猛然彈出
        for (int i = 0; i < N; i++)
        {
            float w = stiffNow;
            if ((Swatting || Now == Act.Hold) && i >= F1 && i < B1) w = 64;
            else if (i >= F1 && i < TL) w = Now == Act.Walk || Now == Act.Run ? 48 : stiffNow * 1.35f; // 腳要跟得緊
            else if (i == EYE) w = 45; else if (i == MTH) w = Math.Max(stiffNow, 24); else if (i >= TL && i <= TW) w = Math.Min(stiffNow, 15);
            else if (i == HW) w = Math.Min(stiffNow, 12);
            else if (i <= HR) w *= 1.12f; else if (i >= DX && i <= HL) w *= .9f; // 臀部先動、頭部稍晚，身體像波浪一樣傳遞
            Glide(ref p[i], ref v[i], ref goal[i], ref goalV[i], t[i], w, dt);
        }
        float yv = yawV + (Now == Act.Dizzy && u < 1.55f ? 400 : Now == Act.Purr ? 110 : 0);
        Spring(ref tailDrag, ref tailV, Clamp(yv * .16f, -70, 70), 9, dt); // 轉身時尾巴被甩在後面

        // 尾巴逐節傳遞：越靠近尾尖跟得越慢，甩動時自然成鞭狀
        for (int i = 0; i <= TailN; i++)
        {
            float k = i / (float)TailN, w = 34 - 22 * k;
            float l = p[TL] + p[TC] * k + p[TW] * k * Sin(time * 2.1f - k * 3);
            float s = p[TS] + p[TK] * k + p[TW] * 1.6f * k * Sin(time * 1.6f - k * 2.6f) + tailDrag * (.35f + .8f * k);
            if (!settled) { tailL[i] = l; tailS[i] = s; }
            Spring(ref tailL[i], ref tailLV[i], l, w, dt); Spring(ref tailS[i], ref tailSV[i], s, w, dt);
        }

        // 耳尖是輕微欠阻尼的彈簧，被頭的移動帶著晃
        SetView(); V h = Pos(p[DX], p[DY], 0); float hx = h.X + X / S, hy = h.Y + Y / S;
        if (!settled) { settled = true; headX = hx; headY = hy; }
        float gx = Clamp((headX - hx) / dt * .014f, -3.2f, 3.2f), gy = Clamp((headY - hy) / dt * .014f, -2.4f, 2.4f); headX = hx; headY = hy;
        const float ew = 30, ed = .5f;
        earVX += ((gx - earX) * ew * ew - 2 * ed * ew * earVX) * dt; earX += earVX * dt;
        earVY += ((gy - earY) * ew * ew - 2 * ed * ew * earVY) * dt; earY += earVY * dt;
    }
}
