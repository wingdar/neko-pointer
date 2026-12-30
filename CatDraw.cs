// 貓的外觀：把 3D 骨架投影到畫面，再用向量圖形上色。
// 身體座標：x 往前、y 往上、z 往貓的右側；yaw 0 朝畫面右、90 朝觀看者、180 朝左、270 朝內。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

class Coat
{
    public string Name; public Color Fur, Line, Light, Mark, Eye; public int Pattern; // 0 素色 1 虎斑 2 三花
    public bool Silhouette { get; private set; }
    public Coat(string n, int fur, int line, int light, int mark, int eye, int pattern)
    { Name = n; Fur = C(fur); Line = C(line); Light = C(light); Mark = C(mark); Eye = C(eye); Pattern = pattern; }
    static Color C(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }

    public static readonly Coat GoldenEyes = new Coat("金瞳黑貓", 0x090A0D, 0x1C1D22, 0x090A0D, 0x090A0D, 0xFFCA29, 0) { Silhouette = true };

    // 設定檔以索引儲存花色，新造型只往後加。
    public static readonly Coat[] All = {
        new Coat("黑貓",   0x24242B, 0x4B4B57, 0x3A3A44, 0x24242B, 0xF2C14B, 0),
        new Coat("橘虎斑", 0xF0A04B, 0xA85A1C, 0xFFF0DA, 0xC9701F, 0x8CC26B, 1),
        new Coat("灰虎斑", 0x9AA3AE, 0x59616C, 0xECEFF2, 0x6B7480, 0xE8C65A, 1),
        new Coat("白貓",   0xFAF7F2, 0x9C948A, 0xFFFFFF, 0xFAF7F2, 0x6FB3DD, 0),
        new Coat("三花",   0xFBF5EA, 0x8F7F70, 0xFFFFFF, 0xE8944A, 0x8CC26B, 2),
        GoldenEyes,
    };
}

struct V
{
    public float X, Y, Z; public V(float x, float y, float z) { X = x; Y = y; Z = z; }
    public static V operator +(V a, V b) { return new V(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
    public static V operator -(V a, V b) { return new V(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
    public static V operator *(V a, float k) { return new V(a.X * k, a.Y * k, a.Z * k); }
    public float Len { get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); } }
    public V Unit { get { float l = Len; return l < 1e-5f ? new V(1, 0, 0) : this * (1 / l); } }
    public PointF P { get { return new PointF(X, Y); } }
}

partial class Cat
{
    static readonly Color Sticker = Color.FromArgb(250, 249, 245), Pink = Color.FromArgb(240, 150, 150), Red = Color.FromArgb(214, 69, 65),
        Ink = Color.FromArgb(28, 24, 28), Patch = Color.FromArgb(70, 62, 60), Gold = Color.FromArgb(247, 196, 64);
    const float Rad = .0174533f, Edge = 3.2f, Rim = .9f, PivotY = 18;
    static readonly float SinE = Sin(20 * Rad), CosE = Cos(20 * Rad); // 視角略為俯視

    Graphics g; int mode; float rimA, inkA = 1; // mode: 0 貼紙白邊 1 外輪廓線 2 上色；inkA 是整個部位的不透明度
    float cy_, sy_, cp_, sp_;         // 目前 yaw / 翻滾的三角函數

    static float Sin(float a) { return (float)Math.Sin(a); }
    static float Cos(float a) { return (float)Math.Cos(a); }
    static float Clamp(float v, float a, float b) { return v < a ? a : v > b ? b : v; }

    // 身體方向向量 → 畫面 (X 右, Y 下, Z 越大越靠近觀看者)
    V Dir(V v)
    {
        float x = v.X * cp_ - v.Y * sp_, y = v.X * sp_ + v.Y * cp_;
        float wx = x * cy_ - v.Z * sy_, wz = x * sy_ + v.Z * cy_;
        return new V(wx, wz * SinE - y * CosE, wz * CosE + y * SinE);
    }
    V Pos(float x, float y, float z) { V v = Dir(new V(x, y - PivotY, z)); v.Y -= PivotY * CosE; return v; }

    void SetView()
    {
        float yw = (yaw + extra) * Rad, pt = roll * Rad;
        cy_ = Cos(yw); sy_ = Sin(yw); cp_ = Cos(pt); sp_ = Sin(pt);
    }

    // 供測試量測：頭、四隻腳、尾巴尖的投影位置
    public PointF[] Probe()
    {
        SetView(); V[] t = TailPoints();
        return new PointF[] { Pos(p[DX], p[DY], 0).P, Pos(p[F1], p[F1 + 1], p[F1 + 2]).P, Pos(p[F2], p[F2 + 1], p[F2 + 2]).P, Pos(p[B1], p[B1 + 1], p[B1 + 2]).P, Pos(p[B2], p[B2 + 1], p[B2 + 2]).P, t[t.Length - 1].P };
    }

    public void Draw(Graphics gr, float ox, float oy)
    {
        g = gr; GraphicsState outer = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(ox, oy); g.ScaleTransform(S, S);
            SetView();
            SetHead();
            // 每幀只建一次雙耳輪廓，白邊、外框和前後兩層上色共用。
            using (leftEar = new GraphicsPath())
            using (rightEar = new GraphicsPath()) DrawLayers();
        }
        finally { g.Restore(outer); g = null; leftEar = rightEar = null; inkA = 1; }
    }

    void DrawLayers()
    {
        V h = Pos(p[HX], 0, 0), c = Pos(p[CX], 0, 0); float mid = (h.X + c.X) / 2 * Upright, half = 19 + Math.Abs(h.X - c.X) / 2;
        for (int i = 0; i < 5; i++) Blob(mid, 1, half + 4 - i * 2.4f, 7 - i * 1.1f, Color.FromArgb(13, 0, 0, 0));
        if (fx[FxImpact] > .004f && !strikeOnTop) Impact();

        // 腿和尾巴的前後深度。換層時兩層交叉淡化，轉身和甩尾才不會閃一下
        for (int i = 0; i < 4; i++)
        {
            int f = F1 + i * 3; float jx = i < 2 ? p[CX] : p[HX];
            depth[i] = ((jx - (p[CX] + p[HX]) / 2) * .4f + (p[f] - jx) * .2f) * sy_ + p[f + 2] * cy_; order[i] = i;
            SetLeg(i);
        }
        for (int i = 1; i < 4; i++) for (int j = i; j > 0 && depth[order[j]] < depth[order[j - 1]]; j--) { int q = order[j]; order[j] = order[j - 1]; order[j - 1] = q; }
        float td = SetTail();
        float hd = (Pos(p[DX], p[DY], 0) - Pos(p[CX], p[CY], 0)).Z + 1, tailFront = Ease(-2, 3, td);

        for (mode = 0; mode < 2; mode++) // 外框各部位同色，先後無關
        { rimA = inkA = 1; Tail(); for (int i = 0; i < 4; i++) Leg(i); Body(); Head(); }
        float headFront = Ease(-2.5f, 2.5f, hd);
        Under(tailFront, 4);
        foreach (int i in order) Under(LegFront(i), i);
        Under(headFront, 5);
        rimA = Clamp(-hd / 5, 0, 1); Body();
        foreach (int i in order) Layer(LegFront(i), depth[i], i);
        Layer(tailFront, td, 4);
        Layer(headFront, hd, 5);
        for (int i = 0; i < 2; i++) Layer(headFront * Ease(17, 29, p[F1 + i * 3 + 1]) * Ease(-.35f, .05f, sy_), 5, i); // 舉到臉前的前掌
        inkA = 1;
        Effects();
    }
    readonly int[] order = new int[4]; readonly float[] depth = new float[4];
    float LegFront(int i) { return Ease(-2, 2.5f, depth[i]); }
    // 部位移到前層時，後層先淡掉輪廓線，等前層幾乎不透明才退場：不會突然少一條線，也不會透出背景
    void Under(float front, int part) { Part(1 - Ease(.85f, 1, front), 1 - Ease(.5f, 1, front), part); }
    void Layer(float alpha, float dep, int part) { Part(alpha, Clamp(dep / 5, 0, 1), part); }
    void Part(float alpha, float rim, int part)
    {
        if (alpha < .004f) return;
        inkA = alpha; rimA = rim; if (part < 4) Leg(part); else if (part == 4) Tail(); else Head(); inkA = 1;
    }
    // 1 = 站正、0 = 正在翻滾。地板限制和影子依此漸變
    float Upright { get { return 1 - Ease(3, 35, Math.Abs(Wrap(roll))); } }

    // ---------------------------------------------------------------- 身體各部位
    void Body()
    {
        V h = Pos(p[HX], p[HY], 0), c = Pos(p[CX], p[CY], 0);
        float padding = Coat.Silhouette ? 1.6f : 0, r1 = p[HR] + padding, r2 = p[CR] + padding;
        Shape(delegate (float e) { return Capsule(h.X, h.Y, r1 + e, c.X, c.Y, r2 + e); }, Coat.Fur);
        V skull = Pos(p[DX] - 1, p[DY] - 1, 0); float keep = rimA; if (mode == 2) rimA = 0;
        Shape(delegate (float e) { return Web(skull.X, skull.Y, (Coat.Silhouette ? 14.5f : 12.5f) + e, c.X, c.Y, r2 + e); }, Coat.Fur); rimA = keep;
        if (mode < 2 || Coat.Silhouette) return;
        using (GraphicsPath body = Capsule(h.X, h.Y, r1, c.X, c.Y, r2))
        {
            V axis = new V(p[CX] - p[HX], p[CY] - p[HY], 0).Unit, up = new V(-axis.Y, axis.X, 0);
            if (Coat.Pattern > 0)
            {
                GraphicsState s = g.Save(); g.SetClip(body, CombineMode.Intersect);
                if (Coat.Pattern == 1) for (int i = 0; i < 4; i++) Stripe(axis, up, -.12f + i * .33f);
                else { Spot(axis, up, .02f, .75f, 11, Coat.Mark); Spot(axis, up, .1f, -.9f, 9, Patch); Spot(axis, up, .85f, -.45f, 8, Coat.Mark); }
                g.Restore(s);
            }
            // 項圈：繞脖子的圓環，只畫朝向觀看者的一半
            V neck = new V(p[DX] - p[CX], p[DY] - p[CY], 0).Unit, side = new V(0, 0, 1), fr = new V(neck.Y, -neck.X, 0);
            V o = new V(p[CX], p[CY], 0) + neck * 6; float ph = (float)Math.Atan2(Dir(side).Z, Dir(fr).Z) / Rad;
            for (int i = 0; i < ring.Length; i++) { float a = (ph - 80 + i * 20) * Rad; V q = o + (fr * Cos(a) + side * Sin(a)) * 9.6f; ring[i] = Pos(q.X, q.Y, q.Z).P; }
            using (Pen pen = Round(Red, 3.6f)) g.DrawCurve(pen, ring);
            V bell = o + fr * 10.5f; float vis = Ease(-.3f, .05f, Dir(fr).Z);
            if (vis > .01f) { V b = Pos(bell.X, bell.Y - 2.5f, 0); Blob(b.X, b.Y, 3, 3, Alpha(Color.FromArgb(170, 120, 20), vis)); Blob(b.X, b.Y, 2.3f, 2.3f, Alpha(Color.FromArgb(250, 204, 80), vis)); }
        }
    }

    readonly PointF[] ring = new PointF[9];
    V Surface(V axis, V up, float t, float th, out V n)
    {
        float r = p[HR] + (p[CR] - p[HR]) * Clamp(t, 0, 1); n = up * Cos(th) + new V(0, 0, 1) * Sin(th);
        V q = new V(p[HX] + (p[CX] - p[HX]) * t, p[HY] + (p[CY] - p[HY]) * t, 0) + n * r; return Pos(q.X, q.Y, q.Z);
    }
    void Stripe(V axis, V up, float t)
    {
        for (int sd = -1; sd <= 1; sd += 2)
        {
            PointF[] pts = new PointF[14]; int k = 0; V n, last = new V(); float was = 0;
            for (int i = 0; i < 7; i++)
            {
                V q = Surface(axis, up, t + i * .012f, sd * i * .19f, out n); float z = Dir(n).Z + .1f;
                if (i > 0 && z > 0 != was > 0) pts[k++] = (last + (q - last) * (was / (was - z))).P;
                if (z > 0) pts[k++] = q.P;
                last = q; was = z;
            }
            float len = 0; for (int i = 1; i < k; i++) len += (float)Math.Sqrt((pts[i].X - pts[i - 1].X) * (pts[i].X - pts[i - 1].X) + (pts[i].Y - pts[i - 1].Y) * (pts[i].Y - pts[i - 1].Y));
            float show = Ease(.4f, 4, len); if (k < 2 || show < .004f) continue; // 幾乎重疊的點會讓 GDI+ 丟例外
            Array.Resize(ref pts, k); using (Pen pen = Round(Alpha(Coat.Mark, show), 3)) g.DrawCurve(pen, pts);
        }
    }
    void Spot(V axis, V up, float t, float th, float r, Color c)
    {
        V n, q = Surface(axis, up, t, th, out n); float f = Dir(n).Z; if (f < .02f) return;
        V a = Dir(axis), b = Dir(up * -Sin(th) + new V(0, 0, 1) * Cos(th));
        Frame(q, a, b); Blob(0, 0, r, r * .85f, c); EndFrame();
    }

    // 四肢各自保留一次投影結果，各層只需改變外擴量。
    const int LegN = 9;
    sealed class LegShape
    {
        public readonly PointF[] Center = new PointF[LegN];
        public readonly float[] Radius = new float[LegN];
        readonly PointF[] outline = new PointF[2 * LegN];
        public PointF Toe;
        public Color Fur;
        public bool Plain;
        public readonly Func<float, GraphicsPath> Limb, Paw;

        public LegShape()
        {
            Limb = delegate (float e)
            {
                GraphicsPath leg = Tube(Center, Radius, outline, e);
                if (Plain) leg.AddEllipse(Toe.X - 5.1f - e, Toe.Y - 3.9f - e, 10.2f + 2 * e, 7.8f + 2 * e);
                return leg;
            };
            Paw = delegate (float e) { return Ellipse(Toe.X, Toe.Y, 5.1f + e, 3.9f + e); };
        }
    }
    readonly LegShape[] legs = { new LegShape(), new LegShape(), new LegShape(), new LegShape() };
    void SetLeg(int i)
    {
        int f = F1 + i * 3; bool front = i < 2; float sd = i % 2 == 0 ? 1 : -1;
        V j = front ? new V(p[CX], p[CY] - 2, sd * 4.5f) : new V(p[HX] + 2, p[HY] - 1, sd * 6), t = new V(p[f], p[f + 1] + 3.6f, p[f + 2]);
        float d = (t - j).Len, bend = (float)Math.Sqrt(Math.Max(0, 29 * 29 - d * d)) * .28f;
        V m = (j + t) * .5f; m.X += front ? -bend * .6f : bend; m.Z += sd * bend * .3f;
        V a = Pos(j.X, j.Y, j.Z), b = Pos(m.X, m.Y, m.Z), c = Pos(t.X, t.Y, t.Z);
        LegShape leg = legs[i];
        leg.Toe = (c + Dir(new V(1.6f, 0, 0))).P; leg.Plain = Coat.Pattern == 0;
        leg.Fur = Mix(Coat.Fur, Coat.Line, .2f * Clamp(-depth[i] / 5, 0, 1));
        float w = Coat.Silhouette ? 4.5f : 3.9f, flare = front ? .5f : .85f;
        for (int k = 0; k < LegN; k++)
        {
            float q = k / (LegN - 1f), e = 1 - q; V o = a * (e * e) + b * (2 * e * q) + c * (q * q);
            leg.Center[k] = o.P; leg.Radius[k] = w * (1 + flare * e * e * e);
        }
    }
    void Leg(int i)
    {
        LegShape leg = legs[i];
        Shape(leg.Limb, leg.Fur);
        if (!leg.Plain) Shape(leg.Paw, Coat.Light);
    }

    const int TailN = 14;
    readonly V[] tailPoints = new V[TailN + 1];
    V[] TailPoints()
    {
        V[] r = tailPoints; V q = new V(p[HX] - p[HR] * .72f, Math.Max(4, p[HY] + 2), 0);
        for (int i = 0; i <= TailN; i++)
        {
            r[i] = Pos(q.X, q.Y, q.Z);
            float l = tailL[i] * Rad, s = tailS[i] * Rad;
            q += new V(-Cos(l) * Cos(s), Sin(l), Cos(l) * Sin(s)) * (41f / TailN);
            const float soft = 1.4f; float high = q.X * sp_ + (q.Y - PivotY) * cp_ + PivotY - 3.4f; // 離地高度
            if (high < soft) { float push = (high < -soft ? 0 : (high + soft) * (high + soft) / (4 * soft)) - high; q.X += sp_ * push; q.Y += cp_ * push; }
        }
        return r;
    }
    float SetTail()
    {
        V[] t = TailPoints(); float depthSum = 0;
        for (int i = 0; i <= TailN; i++)
        {
            float e = 1 - i / (float)TailN;
            tailC[i] = t[i].P; tailR[i] = 2.3f + 1.5f * e + 2.2f * e * e * e * e;
            depthSum += t[i].Z;
        }
        return depthSum / t.Length - Pos(p[HX], p[HY], 0).Z;
    }
    void Tail()
    {
        Shape(delegate (float e) { return Tube(tailC, tailR, tailOutline, e); }, Coat.Fur);
        if (mode == 2 && Coat.Pattern > 0) { rimA = 0; Shape(delegate (float e) { return Tube(tailC, tailR, tipOutline, e); }, Coat.Mark); }
    }
    readonly PointF[] tailC = new PointF[TailN + 1]; readonly float[] tailR = new float[TailN + 1];
    readonly PointF[] tailOutline = new PointF[2 * (TailN + 1)], tipOutline = new PointF[2 * 5];

    // ---------------------------------------------------------------- 頭
    float RF { get { return Coat.Silhouette ? 17 : 15.5f; } }
    float RS { get { return Coat.Silhouette ? 20 : 18; } }
    float RU { get { return Coat.Silhouette ? 16 : 15; } }
    V hc, hf, hs, hu;
    GraphicsPath leftEar, rightEar;
    void SetHead()
    {
        // 頭的三軸：先側傾、再俯仰、再轉頭
        float a = p[HL] * Rad, b = p[HP] * Rad, c = p[HW] * Rad;
        V f = new V(Cos(b), Sin(b), 0), u0 = new V(-Sin(b), Cos(b), 0), s0 = new V(0, 0, 1);
        V u = u0 * Cos(a) + s0 * Sin(a), s = s0 * Cos(a) - u0 * Sin(a);
        hf = Dir(Turn(f, c)); hs = Dir(Turn(s, c)); hu = Dir(Turn(u, c)); hc = Pos(p[DX], p[DY], 0);
    }

    void Head()
    {
        if (Coat.Silhouette)
        {
            if (mode == 0) { SilhouetteEar(-1, leftEar); SilhouetteEar(1, rightEar); }
            Outline(leftEar, Coat.Fur); Outline(rightEar, Coat.Fur);
            rimA = 0; // 外框已在前兩層畫完，上色時讓額頭與耳根連成一片
        }
        else { Ear(-1, leftEar); Ear(1, rightEar); }
        Shape(Skull, Coat.Fur);
        if (mode < 2) return;
        if (Coat.Pattern > 0) using (GraphicsPath skull = Skull(0))
        {
                GraphicsState st = g.Save(); g.SetClip(skull, CombineMode.Intersect);
                if (Coat.Pattern == 1)
                {
                    for (int i = -1; i <= 1; i++) if (Face(0, 62 - Math.Abs(i) * 4, i * 4.4f, 0)) { using (Pen pen = Round(Alpha(Coat.Mark, seen * inkA), 2.4f)) g.DrawLine(pen, 0, -4, 0, 4); EndFrame(); }
                    for (int i = -1; i <= 1; i += 2) for (int k = 0; k < 2; k++) if (Face(i * 82, -4 - k * 18, 0, 0)) { using (Pen pen = Round(Alpha(Coat.Mark, seen * inkA), 2.2f)) g.DrawLine(pen, -4, 0, 4, 0); EndFrame(); }
                }
                else { if (Face(60, 48, 0, 0)) { Blob(0, 0, 11, 10, Coat.Mark); EndFrame(); } if (Face(-75, 40, 0, 0)) { Blob(0, 0, 9, 9, Patch); EndFrame(); } }
                g.Restore(st);
        }
        FaceParts();
    }

    // 橢球投影仍是橢圓：對 2x2 協方差矩陣開根號
    GraphicsPath Skull(float e)
    {
        V x = hf * (RF + e), y = hs * (RS + e), z = hu * (RU + e);
        float m11 = x.X * x.X + y.X * y.X + z.X * z.X, m22 = x.Y * x.Y + y.Y * y.Y + z.Y * z.Y, m12 = x.X * x.Y + y.X * y.Y + z.X * z.Y;
        float dt = (float)Math.Sqrt(Math.Max(1, m11 * m22 - m12 * m12)), tr = (float)Math.Sqrt(m11 + m22 + 2 * dt);
        GraphicsPath skull = Ellipse(0, 0, 1, 1);
        using (Matrix mx = new Matrix((m11 + dt) / tr, m12 / tr, m12 / tr, (m22 + dt) / tr, hc.X, hc.Y)) skull.Transform(mx);
        return skull;
    }

    void Ear(int i, GraphicsPath ear)
    {
        float e = p[EAR];
        V bs = hc + hs * (i * 9.6f) + hu * 7.5f - hf * 1, tip = hc + hs * (i * (13.5f + 7 * e)) + hu * (24.5f - 9 * e) - hf * (1 + 6 * e) + new V(earX, earY, 0);
        // 立體圓錐的外形：耳根圓盤加耳尖的凸包，耳尖正對觀看者時也不會翻面
        if (mode == 0)
        {
            for (int k = 0; k < 10; k++) { float an = k * .62832f; cone[k] = (bs + hs * (6.6f * Cos(an)) + hf * (4.6f * Sin(an))).P; }
            cone[10] = tip.P;
            Hull(ear, cone, hull);
        }
        Outline(ear, Coat.Pattern == 2 && i > 0 ? Coat.Mark : Coat.Fur);
        float open = hf.Z; // 正面才看得到耳內
        if (mode != 2 || open <= .05f) return;
        float dx = tip.X - bs.X, dy = tip.Y - bs.Y, l = (float)Math.Sqrt(dx * dx + dy * dy) + .01f; dx /= l; dy /= l;
        float iw = 3.9f * open; V ib = bs + hu * 1.5f; PointF it = new PointF(bs.X + (tip.X - bs.X) * .74f, bs.Y + (tip.Y - bs.Y) * .74f);
        using (GraphicsPath inner = Tri(ib.X - dy * iw, ib.Y + dx * iw, it.X, it.Y, ib.X + dy * iw, ib.Y - dx * iw)) using (SolidBrush br = new SolidBrush(Alpha(Mix(Pink, Coat.Fur, .35f), inkA * Ease(.05f, .2f, open)))) g.FillPath(br, inner);
    }

    readonly PointF[] cone = new PointF[11], hull = new PointF[22];
    static void Hull(GraphicsPath path, PointF[] q, PointF[] h)
    {
        int n = q.Length, k = 0;
        Array.Sort(q, delegate (PointF a, PointF b) { return a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y); });
        for (int i = 0; i < n; i++) { while (k >= 2 && Cross(h[k - 2], h[k - 1], q[i]) <= 0) k--; h[k++] = q[i]; }
        for (int i = n - 2, low = k + 1; i >= 0; i--) { while (k >= low && Cross(h[k - 2], h[k - 1], q[i]) <= 0) k--; h[k++] = q[i]; }
        Polygon(path, h, Math.Max(3, k - 1));
    }
    static float Cross(PointF o, PointF a, PointF b) { return (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X); }

    // 寬耳根和圓弧耳尖共用頭部座標，轉身、趴下和揮掌時一起旋轉。
    void SilhouetteEar(int side, GraphicsPath ear)
    {
        float fold = p[EAR];
        V root = hc + hs * (side * 10) + hu * 6 - hf * 2;
        V tip = hc + hs * (side * (15 + 6 * fold)) + hu * (31 - 12 * fold) - hf * (2 + 6 * fold) + new V(earX, earY, 0) * 1.2f;
        V axis = tip - root;
        V across = new V(-axis.Y, axis.X, 0).Unit * 9;
        V a = root + across, b = root - across;
        ear.AddBezier(a.P, (a + axis * .35f).P, (tip + across * .40f).P, tip.P);
        ear.AddBezier(tip.P, (tip - across * .40f).P, (b + axis * .35f).P, b.P);
        ear.CloseFigure();
    }

    void FaceParts()
    {
        bool dark = Coat.Fur.GetBrightness() < .35f; Color lid = dark ? Coat.Eye : Ink; float m = p[MTH];
        if (Coat.Silhouette && m > .01f && Face(0, -19, 0, 0))
        {
            float o = Ease(.01f, .2f, m); Blob(0, 0, 1.5f + 1.5f * m, 3.2f * m, Alpha(Color.FromArgb(150, 53, 70), o));
            Blob(0, 1.3f * m, 1.1f + m, 1.4f * m, Alpha(Pink, o));
            EndFrame();
        }
        if (!Coat.Silhouette && Face(0, -25, 0, 0))
        {
            Blob(0, 0, 7.2f, 5 + m, Coat.Light);
            if (m > .01f) { float o = Ease(.01f, .2f, m); Blob(0, 1.6f + m, 1.6f + 1.6f * m, 3.6f * m, Alpha(Color.FromArgb(140, 40, 50), o)); Blob(0, 2.4f + m * 2, 1.1f + m, 1.5f * m, Alpha(Pink, o)); }
            using (Pen pen = Round(Color.FromArgb((int)(255 * seen * inkA * Clamp(1 - m * 3, 0, 1)), dark ? Color.FromArgb(130, 130, 145) : Coat.Line), 1))
            { g.DrawArc(pen, -3.4f, -1.4f, 3.4f, 3.2f, 20, 150); g.DrawArc(pen, 0, -1.4f, 3.4f, 3.2f, 10, 150); }
            Blob(0, -1.8f, 1.9f, 1.3f, Pink); EndFrame();
        }
        for (int i = -1; i <= 1; i += 2)
        {
            if (!Coat.Silhouette && Face(i * 50, -20, 0, 0)) { Blob(0, 0, 2.8f, 1.7f, Alpha(Pink, .43f * seen)); EndFrame(); }
            if (!Face(i * 27, Coat.Silhouette ? 1 : 3, 0, 0)) continue;
            float o = Clamp(p[EYE], 0, 1.1f), h = 4.7f * o, open = Ease(.07f, .30f, o), shut = 1 - Ease(.10f, .34f, o), dz = Ease(.25f, .75f, fx[FxStars]);
            if (open > .01f)
            {
                if (Coat.Silhouette)
                {
                    // 瞳孔只偏移少許，縮小到桌面尺寸後仍能看見完整的金環。
                    Blob(0, 0, 4.7f, h, Alpha(Coat.Eye, open));
                    Blob(.36f * lookX, -.36f * lookY * o, 3.25f, 3.25f * o, Alpha(Coat.Fur, open * (1 - dz)));
                }
                else
                {
                    Blob(0, 0, 4.9f, h + .5f * open, Alpha(Ink, open)); Blob(0, 0, 4.2f, h, Alpha(Coat.Eye, open));
                    Blob(lookX * 1.2f, -lookY * o, 2.8f, h * .8f, Alpha(Ink, open * (1 - dz))); Blob(lookX + 1, -lookY * o - 1.6f * o, 1, h * .22f, Alpha(Color.White, open * (1 - dz)));
                }
                if (dz > .01f) using (Pen pen = Round(Alpha(Ink, open * dz * inkA), 1.1f)) // 暈眩漩渦眼
                {
                    PointF[] sp = new PointF[16]; for (int k = 0; k < 16; k++) { float an = k * .8f - time * 9; sp[k] = new PointF(Cos(an) * k * .25f, Sin(an) * k * .25f * o); }
                    g.DrawCurve(pen, sp);
                }
            }
            if (shut > .01f)
            {   // 閉眼：happy 由下彎連續變成上彎
                float b = (2.6f - 5.2f * p[HAP]) * Clamp(1 - o * 2, 0, 1);
                using (Pen pen = Round(Alpha(lid, shut * seen * inkA), 1.6f)) g.DrawCurve(pen, new PointF[] { new PointF(-3.6f, -b / 2), new PointF(0, b / 2), new PointF(3.6f, -b / 2) });
            }
            EndFrame();
        }
    }

    static V Turn(V v, float a) { return new V(v.X * Cos(a) - v.Z * Sin(a), v.Y, v.X * Sin(a) + v.Z * Cos(a)); }
    GraphicsState frame; float seen; // seen：表面朝向觀看者的程度，用來淡化快轉到背面的花紋
    // 在頭表面 (方位角, 仰角) 的切平面上作畫，透視縮短由矩陣自動處理；背面回傳 false
    bool Face(float az, float el, float ox, float oy)
    {
        float ca = Cos(az * Rad), sa = Sin(az * Rad), ce = Cos(el * Rad), se = Sin(el * Rad);
        V n = hf * (ce * ca / RF) + hs * (ce * sa / RS) + hu * (se / RU); seen = Ease(.03f, .2f, n.Unit.Z); if (seen < .01f) return false;
        V u = (hs * (ca * RS) - hf * (sa * RF)).Unit, v = (hu * (ce * RU) - hf * (se * ca * RF) - hs * (se * sa * RS)).Unit;
        Frame(hc + hf * (ce * ca * RF) + hs * (ce * sa * RS) + hu * (se * RU) + u * ox + v * oy, u, v * -1); return true;
    }
    void Frame(V o, V x, V y) { frame = g.Save(); using (Matrix m = new Matrix(x.X, x.Y, y.X, y.Y, o.X, o.Y)) g.MultiplyTransform(m); }
    void EndFrame() { g.Restore(frame); }

    // ---------------------------------------------------------------- 特效（全部依 fx[] 淡入淡出）
    void Effects()
    {
        V h = Pos(p[DX], p[DY], 0); float hx = h.X, top = h.Y - (Coat.Silhouette ? 30 : 24);
        float a = fx[FxZzz];
        if (a > .004f) for (int i = 0; i < 3; i++)
            { float t = (time * .36f + i / 3f) % 1; Text("z", hx + 10 + t * 15 + Sin(t * 6) * 2, top + 2 - t * 30, 8 + t * 8, a * Sin(t * 3.14f)); }
        a = fx[FxStars];
        if (a > .004f) for (int i = 0; i < 4; i++)
            { float an = time * 4 + i * 1.571f; Star(hx + Cos(an) * 20, top + 2 + Sin(an) * 5, 4.4f, a); }
        a = fx[FxHearts];
        if (a > .004f)
        {
            for (int i = 0; i < 4; i++) { float t = (time * .55f + i / 4f) % 1; Heart(((i * 37) % 60 - 28) + Sin(t * 5 + i) * 3, top + 12 - t * 28, 3 + t * 2.4f, a * Sin(t * 3.14f)); }
            for (int i = -1; i <= 1; i += 2) for (int k = 0; k < 2; k++) using (Pen pen = Round(Color.FromArgb((int)(130 * a), Ink), 1.2f))
                    { float r = 8 + k * 4, w = 34 + k * 3 + Sin(time * 40) * .8f; g.DrawArc(pen, i * w - r / 2, -34, r, 22, i > 0 ? -50 : 130, 100); }
        }
        a = fx[FxLoad];
        if (a > .004f) for (int i = 0; i < 8; i++)
            { float an = i * .785f, k = ((time * 1.3f - i / 8f) % 1 + 1) % 1; Blob(hx + Cos(an) * 8, top - 10 + Sin(an) * 8, 2.4f, 2.4f, Color.FromArgb((int)(230 * a), Sticker)); Blob(hx + Cos(an) * 8, top - 10 + Sin(an) * 8, 1.6f, 1.6f, Alpha(Ink, a * (.15f + .85f * (1 - k) * Ease(0, .16f, k)))); }
        a = fx[FxMeow];
        if (a > .004f)
        {
            GraphicsState s = g.Save(); g.TranslateTransform(hx, top - 15); float z = .5f + .5f * a; g.ScaleTransform(z, z); int al = (int)(255 * Clamp(a * 1.5f, 0, 1));
            using (GraphicsPath b = Ellipse(0, 0, 18, 10.5f)) using (SolidBrush br = new SolidBrush(Color.FromArgb(al, Sticker))) using (Pen pen = Round(Color.FromArgb(al, Ink), 1.4f)) { g.FillPath(br, b); g.DrawPath(pen, b); }
            Text("喵！", 1, 0, 11, al / 255f); g.Restore(s);
        }
        if (fx[FxImpact] > .004f && strikeOnTop) Impact();
    }
    void Impact()
    {
        float a = fx[FxImpact], r = 7 + (1 - a) * 6;
        float x = (strike.X - X) / S, y = (strike.Y - Y) / S;
        using (Pen w = Round(Color.FromArgb((int)(255 * a), Sticker), 4)) using (Pen k = Round(Color.FromArgb((int)(255 * a), Ink), 1.7f))
            foreach (Pen pen in new Pen[] { w, k }) for (int i = 0; i < 5; i++)
                { float an = strikeAng + (i - 2) * .55f; g.DrawLine(pen, x + Cos(an) * r, y + Sin(an) * r * .8f, x + Cos(an) * (r + 5), y + Sin(an) * (r + 5) * .8f); }
    }
    void Star(float x, float y, float r, float a)
    {
        PointF[] s = new PointF[10]; for (int j = 0; j < 10; j++) { float b = j * .6283f - 1.571f, q = j % 2 == 0 ? r : r * .45f; s[j] = new PointF(x + Cos(b) * q, y + Sin(b) * q); }
        using (Pen pen = Round(Color.FromArgb((int)(255 * a), Sticker), 3)) g.DrawPolygon(pen, s); using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Gold))) g.FillPolygon(b, s);
    }
    void Heart(float x, float y, float r, float a)
    {
        a = Clamp(a, 0, 1);
        using (GraphicsPath h = new GraphicsPath())
        {
            h.AddBezier(x, y + r, x - r * 2.1f, y - r * .4f, x - r * .9f, y - r * 1.7f, x, y - r * .5f); h.AddBezier(x, y - r * .5f, x + r * .9f, y - r * 1.7f, x + r * 2.1f, y - r * .4f, x, y + r); h.CloseFigure();
            using (Pen pen = Round(Color.FromArgb((int)(255 * a), Sticker), 2.6f)) g.DrawPath(pen, h); using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), 232, 92, 110))) g.FillPath(b, h);
        }
    }
    static readonly FontFamily Font = new FontFamily("Microsoft JhengHei");
    void Text(string s, float x, float y, float size, float a)
    {
        int al = (int)(255 * Clamp(a, 0, 1));
        using (GraphicsPath gp = new GraphicsPath()) using (StringFormat f = new StringFormat())
        {
            f.Alignment = f.LineAlignment = StringAlignment.Center; gp.AddString(s, Font, (int)FontStyle.Bold, size, new PointF(x, y), f);
            using (Pen pen = Round(Color.FromArgb(al, Sticker), 2.6f)) g.DrawPath(pen, gp); using (SolidBrush b = new SolidBrush(Color.FromArgb(al, Ink))) g.FillPath(b, gp);
        }
    }

    // ---------------------------------------------------------------- 基本圖形
    // 外框層畫外擴一圈的同形輪廓，上色層先墊內輪廓再填色
    void Shape(Func<float, GraphicsPath> form, Color c)
    {
        if (mode < 2) { Fill(form(mode == 0 ? Edge : Rim), mode == 0 ? Sticker : Coat.Line); return; }
        if (rimA * inkA > .004f) Fill(form(Rim), Alpha(Coat.Line, rimA * inkA));
        Fill(form(0), Alpha(c, inkA));
    }
    void Fill(GraphicsPath gp, Color c) { if (gp == null) return; using (gp) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, gp); }
    void Outline(GraphicsPath gp, Color c) // 有尖角的形狀（耳朵）仍用圓角筆描邊
    {
        if (mode < 2)
        {
            Color edge = mode == 0 ? Sticker : Coat.Line;
            using (Pen pen = Round(edge, (mode == 0 ? Edge : Rim) * 2)) g.DrawPath(pen, gp); using (SolidBrush b = new SolidBrush(edge)) g.FillPath(b, gp); return;
        }
        if (rimA * inkA > .004f) using (Pen pen = Round(Alpha(Coat.Line, rimA * inkA), Rim * 2)) g.DrawPath(pen, gp);
        using (SolidBrush b = new SolidBrush(Alpha(c, inkA))) g.FillPath(b, gp);
    }
    static Color Alpha(Color c, float a) { return Color.FromArgb((int)(255 * Clamp(a, 0, 1)), c); }

    // AddLine 會自動接上前一段，逐對加入可避開 .NET Framework AddPolygon 逐點裝箱。
    static void Polygon(GraphicsPath path, PointF[] points, int count)
    {
        for (int i = 1; i < count; i += 2) path.AddLine(points[i - 1], points[i]);
        if (count % 2 != 0) path.AddLine(points[count - 2], points[count - 1]);
        path.CloseFigure();
    }

    // 輪廓左右各 n 點，取中心線最後 n 點（尾尖只取末五點）。
    static GraphicsPath Tube(PointF[] c, float[] r, PointF[] o, float pad)
    {
        int n = o.Length / 2, from = c.Length - n, to = c.Length - 1;
        for (int i = 0; i < n; i++)
        {
            PointF a = c[Math.Max(from, from + i - 1)], b = c[Math.Min(to, from + i + 1)], m = c[from + i];
            float dx = b.X - a.X, dy = b.Y - a.Y, l = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-4f, q = (r[from + i] + pad) / l;
            o[i] = new PointF(m.X + dy * q, m.Y - dx * q); o[n * 2 - 1 - i] = new PointF(m.X - dy * q, m.Y + dx * q);
        }
        GraphicsPath p = new GraphicsPath(FillMode.Winding); Polygon(p, o, o.Length);
        for (int i = from; i <= to; i++)
            if (i == from || i == to || (i - from) % 2 == 0) { float e = r[i] + pad; p.AddEllipse(c[i].X - e, c[i].Y - e, e * 2, e * 2); }
        return p;
    }

    // 兩圓之間的內凹連接（metaball 外形），讓頭、頸、胸像同一塊柔軟的身體
    static GraphicsPath Web(float x1, float y1, float r1, float x2, float y2, float r2)
    {
        const float v = .5f; double dx = x2 - x1, dy = y2 - y1, d = Math.Sqrt(dx * dx + dy * dy); if (d <= Math.Abs(r1 - r2) + .5) return null;
        double u1 = 0, u2 = 0, pi = Math.PI;
        if (d < r1 + r2) { u1 = Math.Acos((r1 * r1 + d * d - r2 * r2) / (2 * r1 * d)); u2 = Math.Acos((r2 * r2 + d * d - r1 * r1) / (2 * r2 * d)); }
        double at = Math.Atan2(dy, dx), sp = Math.Acos((r1 - r2) / d), A = u1 + (sp - u1) * v, B = pi - u2 - (pi - u2 - sp) * v;
        PointF a1 = On(x1, y1, r1, at + A), a2 = On(x1, y1, r1, at - A), b1 = On(x2, y2, r2, at + B), b2 = On(x2, y2, r2, at - B);
        double gap = Math.Sqrt((a1.X - b1.X) * (a1.X - b1.X) + (a1.Y - b1.Y) * (a1.Y - b1.Y)), hl = Math.Min(v * 2.4, gap / (r1 + r2)) * Math.Min(1, d * 2 / (r1 + r2));
        float h1 = (float)(r1 * hl), h2 = (float)(r2 * hl);
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddBezier(a1, On(a1.X, a1.Y, h1, at + A - pi / 2), On(b1.X, b1.Y, h2, at + B + pi / 2), b1);
        p.AddBezier(b2, On(b2.X, b2.Y, h2, at - B - pi / 2), On(a2.X, a2.Y, h1, at - A + pi / 2), a2);
        p.CloseFigure(); return p;
    }
    static PointF On(double x, double y, double r, double a) { return new PointF((float)(x + Math.Cos(a) * r), (float)(y + Math.Sin(a) * r)); }

    void Blob(float x, float y, float rx, float ry, Color c) { using (SolidBrush b = new SolidBrush(Alpha(c, c.A / 255f * inkA))) g.FillEllipse(b, x - rx, y - ry, rx * 2, ry * 2); }
    static PointF Lerp(V a, V b, float k) { return new PointF(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k); }
    static Pen Round(Color c, float w) { Pen p = new Pen(c, w); p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round; return p; }
    static GraphicsPath Ellipse(float x, float y, float rx, float ry) { GraphicsPath p = new GraphicsPath(); p.AddEllipse(x - rx, y - ry, rx * 2, ry * 2); return p; }
    static GraphicsPath Tri(float a, float b, float c, float d, float e, float f) { GraphicsPath p = new GraphicsPath(); p.AddPolygon(new PointF[] { new PointF(a, b), new PointF(c, d), new PointF(e, f) }); return p; }
    static Color Mix(Color a, Color b, float k) { return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k)); }
    static GraphicsPath Capsule(float x1, float y1, float r1, float x2, float y2, float r2)
    {
        float dx = x2 - x1, dy = y2 - y1, d = (float)Math.Sqrt(dx * dx + dy * dy);
        if (d <= Math.Abs(r1 - r2) + .01f) return r1 > r2 ? Ellipse(x1, y1, r1, r1) : Ellipse(x2, y2, r2, r2);
        float a = (float)(Math.Atan2(dy, dx) * 57.29578), b = (float)(Math.Acos((r1 - r2) / d) * 57.29578);
        GraphicsPath p = new GraphicsPath();
        p.AddArc(x1 - r1, y1 - r1, r1 * 2, r1 * 2, a + b, 360 - 2 * b); p.AddArc(x2 - r2, y2 - r2, r2 * 2, r2 * 2, a - b, 2 * b);
        p.CloseFigure(); return p;
    }
}
