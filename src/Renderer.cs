using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Tini
{
    // 32-bit premultiplied DIB: drawn with both GDI+ and direct memory access.
    sealed unsafe class Surface : IDisposable
    {
        public readonly int W, H;
        public readonly IntPtr Dc, Bits;
        public readonly Graphics G;
        readonly IntPtr bmp, old;
        readonly Bitmap view;
        public Surface(int w, int h)
        {
            W = Math.Max(1, w);
            H = Math.Max(1, h);
            var bi = new BITMAPINFOHEADER { Size = 40, Width = W, Height = -H, Planes = 1, BitCount = 32 };
            Dc = N.CreateCompatibleDC(IntPtr.Zero);
            IntPtr b;
            bmp = N.CreateDIBSection(Dc, ref bi, 0, out b, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero)
            {
                N.DeleteDC(Dc);
                throw new OutOfMemoryException("Could not create drawing surface");
            }
            Bits = b;
            old = N.SelectObject(Dc, bmp);
            view = new Bitmap(W, H, W * 4, PixelFormat.Format32bppPArgb, Bits);
            G = Graphics.FromImage(view);
            G.SmoothingMode = SmoothingMode.AntiAlias;
            G.PixelOffsetMode = PixelOffsetMode.Half;
            G.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }
        public void Clear()
        {
            N.RtlZeroMemory(Bits, (IntPtr)((long)W * H * 4));
        }
        // Overall opacity: scales every premultiplied pixel by the same factor.
        public void Fade(byte a)
        {
            uint k = (uint)a + 1;
            uint *p = (uint *)Bits;
            for (int i = 0, n = W * H; i < n; i++)
            {
                uint c = p[i];
                if (c != 0) p[i] = ((c & 0xFF00FF) * k >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF00FF) * k & 0xFF00FF00);
            }
        }
        public void Dispose()
        {
            G.Dispose();
            view.Dispose();
            N.SelectObject(Dc, old);
            N.DeleteObject(bmp);
            N.DeleteDC(Dc);
        }
    }

    sealed unsafe class Renderer
    {
        uint[] small = new uint[0], blurA = new uint[0], row = new uint[0];
        uint[] lit, unlit;
        string dotKey = "", nextKey = "";
        int[] dotX, dotY;
        int dotSize;
        Color[] col;

        public void Draw(Surface sf, Frame f, Settings s, float scale, double time, bool edit, bool centered)
        {
            sf.Clear();
            if (f.Bands.Length == 0) return;
            col = Palettes.Get(s);
            if (s.HueDrift)
            {
                double deg = Math.Round(time * 9 / 2) * 2 % 360;
                for (int i = 0; i < 3; i++) col[i] = Palettes.Shift(col[i], deg);
            }
            float pad = Math.Min(14 * scale, Math.Min(sf.W, sf.H) * .12f);
            var r = new RectangleF(pad, pad, Math.Max(4, sf.W - 2 * pad), Math.Max(4, sf.H - 2 * pad));
            switch (s.Style)
            {
            case "mirror":
                Bars(sf, f, s, r, scale, true);
                break;
            case "wave":
                Wave(sf, f, s, r, scale);
                break;
            case "ring":
                Ring(sf.G, f, s, r, scale);
                break;
            case "dots":
                Dots(sf, f, s, r, scale, edit);
                break;
            case "scope":
                Scope(sf.G, f, s, r, scale);
                break;
            default:
                Bars(sf, f, s, r, scale, false);
                break;
            }
            sf.G.Flush(FlushIntention.Sync);
            if (s.Glow > .01) Glow(sf, (float)s.Glow, scale);
            if (edit) EditFrame(sf, scale, centered);
        }

        static int Idx(Settings s, int i, int n)
        {
            return s.Symmetric ? (int)Math.Abs(i - (n - 1) / 2.0) : i;
        }

        Brush Grad(RectangleF r, string dir, bool mirror, int alpha0, int alpha1)
        {
            r.Inflate(1, 1);
            Color a = Color.FromArgb(alpha0, col[0]), m = Color.FromArgb((alpha0 + alpha1) / 2, col[1]), z = Color.FromArgb(alpha1, col[2]);
            bool h = dir == "horizontal";
            var b = new LinearGradientBrush(r, a, z, h ? 0f : 90f) { WrapMode = WrapMode.TileFlipXY };
            b.InterpolationColors = mirror && !h ? new ColorBlend { Colors = new[] { z, m, a, m, z }, Positions = new[] { 0, .25f, .5f, .75f, 1 } }
                                    : h          ? new ColorBlend { Colors = new[] { a, m, z }, Positions = new[] { 0, .5f, 1 } }
                                                 : new ColorBlend { Colors = new[] { z, m, a }, Positions = new[] { 0, .5f, 1 } };
            return b;
        }

        // Bars are written straight to memory instead of using GDI+: edge coverage comes from the distance to the capsule, color from a table.
        uint[] ramp = new uint[0];
        void Ramp(RectangleF r, string dir, bool mirror)
        {
            bool h = dir == "horizontal";
            int n = (int)(h ? r.Right : r.Bottom) + 2;
            if (ramp.Length < n) ramp = new uint[n];
            for (int i = 0; i < n; i++)
            {
                float t = h ? (i + .5f - r.Left) / r.Width : 1 - (i + .5f - r.Top) / r.Height;
                if (mirror && !h) t = Math.Abs(t - .5f) * 2;
                ramp[i] = (uint)Palettes.At(col, t).ToArgb();
            }
        }

        static uint Over(uint d, uint c, uint a) // c is an opaque color, a is 0..256
        {
            uint s = ((c & 0xFF00FF) * a >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF00FF) * a & 0xFF00FF00);
            if (d == 0) return s;
            uint v = 256 - a;
            return s + (((d & 0xFF00FF) * v >> 8 & 0xFF00FF) | ((d >> 8 & 0xFF00FF) * v & 0xFF00FF00));
        }

        // the color table is used when solid == 0
        void Pill(Surface sf, float x, float y, float w, float h, bool horiz, uint solid, float op)
        {
            float r = Math.Min(w, h) / 2, cx0 = x + r, cx1 = x + w - r, cy0 = y + r, cy1 = y + h - r;
            int W = sf.W;
            int ax = Math.Max(0, (int)Math.Floor(x - .5f)), bx = Math.Min(W - 1, (int)Math.Ceiling(x + w + .5f)), ay = Math.Max(0, (int)Math.Floor(y - .5f)),
                by = Math.Min(sf.H - 1, (int)Math.Ceiling(y + h + .5f));
            uint *px = (uint *)sf.Bits;
            fixed(uint *rp = ramp) for (int i = ax; i <= bx; i++)
            {
                float fx = i + .5f, dx = fx < cx0 ? cx0 - fx : fx > cx1 ? fx - cx1 : 0, e = r + .5f - dx;
                if (e <= 0) continue;
                uint mid = (uint)(Math.Min(1, e) * op * 256);
                for (int j = ay; j <= by; j++)
                {
                    float fy = j + .5f, dy = fy < cy0 ? cy0 - fy : fy > cy1 ? fy - cy1 : 0;
                    uint a = mid;
                    if (dy > 0)
                    {
                        float c = r + .5f - (float)Math.Sqrt(dx * dx + dy * dy);
                        if (c <= 0) continue;
                        a = (uint)(Math.Min(1, c) * op * 256);
                    }
                    uint *d = px + j * W + i;
                    uint q = solid != 0 ? solid : rp[horiz ? i : j];
                    *d = a == 256 ? q : Over(*d, q, a);
                }
            }
        }

        void Bars(Surface sf, Frame f, Settings s, RectangleF r, float scale, bool mirror)
        {
            int n = s.Bars;
            float pitch = r.Width / n, bw = Math.Max(1, pitch * (float)s.Thickness), min = Math.Max(1.5f, Math.Min(bw, 9 * scale));
            float ch = Math.Max(1.5f, Math.Min(2.5f * scale, bw)), mid = r.Top + r.Height / 2;
            bool hz = s.ColorDir == "horizontal";
            uint cap = (uint)col[2].ToArgb();
            Ramp(r, s.ColorDir, mirror);
            for (int i = 0; i < n; i++)
            {
                int k = Idx(s, i, n);
                if (k >= f.Bands.Length) continue;
                float x = r.Left + pitch * i + (pitch - bw) / 2, room = r.Height - (s.Peaks && !mirror ? ch * 2.5f : 0), h = min + f.Bands[k] * (room - min);
                Pill(sf, x, mirror ? mid - h / 2 : r.Bottom - h, bw, h, hz, 0, 1);
                if (!s.Peaks || f.Peaks[k] <= .02f) continue;
                float ph = min + f.Peaks[k] * (room - min);
                if (!mirror)
                    Pill(sf, x, r.Bottom - ph - ch * 2.5f, bw, ch, hz, cap, .82f);
                else if (ph > h + ch * 2)
                {
                    Pill(sf, x, mid - ph / 2, bw, ch, hz, cap, .82f);
                    Pill(sf, x, mid + ph / 2 - ch, bw, ch, hz, cap, .82f);
                }
            }
        }

        void Wave(Surface sf, Frame f, Settings s, RectangleF r, float scale)
        {
            var g = sf.G;
            int n = s.Bars;
            float lw = (1.2f + 4f * (float)s.Thickness) * scale, top = r.Top + lw, ht = r.Height - lw * 1.5f;
            var a = new PointF[n + 2];
            var b = new PointF[n + 2];
            a[0] = b[0] = new PointF(r.Left, r.Bottom - lw / 2);
            a[n + 1] = b[n + 1] = new PointF(r.Right, r.Bottom - lw / 2);
            for (int i = 0; i < n; i++)
            {
                int k = Math.Min(f.Bands.Length - 1, Idx(s, i, n));
                float e = Math.Min(1, Math.Min(i + 1, n - i) / (n * .06f + 1));
                e = e * e * (3 - 2 * e);
                float x = r.Left + r.Width * (i + 1) / (n + 1);
                a[i + 1] = new PointF(x, top + ht * (1 - f.Bands[k] * e));
                b[i + 1] = new PointF(x, top + ht * (1 - f.Peaks[k] * e));
            }
            FillUnder(sf, a, r);
            if (s.Peaks) using (var p = new Pen(Color.FromArgb(110, col[2]), Math.Max(1, scale))) g.DrawCurve(p, b, .45f);
            using (var br = Grad(r, s.ColorDir, false, 255, 255)) using (
                var p = new Pen(br, lw) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawCurve(p, a, .45f);
        }

        // Fills the area under the curve column by column; color and alpha depend on the row and come from a table.
        uint[] under = new uint[0];
        void FillUnder(Surface sf, PointF[] a, RectangleF r)
        {
            int top = Math.Max(0, (int)r.Top), bot = Math.Min(sf.H, (int)r.Bottom), W = sf.W, n = a.Length;
            if (under.Length < sf.H) under = new uint[sf.H];
            for (int y = top; y < bot; y++)
            {
                float t = 1 - (y + .5f - r.Top) / r.Height;
                under[y] = Over(0, (uint)Palettes.At(col, t).ToArgb(), (uint)(18 + 172 * t));
            }
            uint *px = (uint *)sf.Bits;
            for (int i = 0; i < n - 1; i++)
            {
                PointF p = a[i], q = a[i + 1];
                float m0 = .45f * (q.Y - a[Math.Max(0, i - 1)].Y), m1 = .45f * (a[Math.Min(n - 1, i + 2)].Y - p.Y), w = q.X - p.X;
                if (w <= 0) continue;
                for (int x = Math.Max(0, (int)Math.Ceiling(p.X - .5f)), e = Math.Min(W, (int)Math.Ceiling(q.X - .5f)); x < e; x++)
                {
                    float t = (x + .5f - p.X) / w, t2 = t * t, t3 = t2 * t,
                          y = (2 * t3 - 3 * t2 + 1) * p.Y + (t3 - 2 * t2 + t) * m0 + (3 * t2 - 2 * t3) * q.Y + (t3 - t2) * m1;
                    int y0 = Math.Max(top, (int)y);
                    uint *d = px + y0 * W + x;
                    for (int j = y0; j < bot; j++, d += W) *d = under[j];
                }
            }
        }

        void Scope(Graphics g, Frame f, Settings s, RectangleF r, float scale)
        {
            int n = f.Wave.Length;
            var a = new PointF[n];
            float lw = (1.2f + 5f * (float)s.Thickness) * scale, mid = r.Top + r.Height / 2, amp = r.Height / 2 - lw;
            for (int i = 0; i < n; i++)
            {
                float t = i / (n - 1f), e = (float)Math.Pow(Math.Sin(Math.PI * t), .6);
                a[i] = new PointF(r.Left + r.Width * t, mid - f.Wave[i] * amp * e);
            }
            using (var br = Grad(r, s.ColorDir, true, 255, 255)) using (
                var p = new Pen(br, lw) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(p, a);
        }

        void Ring(Graphics g, Frame f, Settings s, RectangleF r, float scale)
        {
            int n = s.Bars, m = f.Bands.Length;
            float R = Math.Min(r.Width, r.Height) / 2, cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
            float r0 = R * (.54f + .05f * f.Bass), room = R - r0, bw = Math.Max(1.2f, (float)(2 * Math.PI * r0 / n * s.Thickness));
            room -= bw;
            using (var ring = new Pen(Color.FromArgb(120, col[0]), Math.Max(1, 1.5f * scale)))
            {
                float q = r0 - bw - 7 * scale;
                if (q > 2) g.DrawEllipse(ring, cx - q, cy - q, 2 * q, 2 * q);
            }
            using (var p = new Pen(col[0], bw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (
                var dot = new SolidBrush(Color.FromArgb(200, col[2]))) for (int i = 0; i < n; i++)
            {
                int k = Math.Min(m - 1, i < n / 2 ? i : n - 1 - i);
                double th = -Math.PI / 2 + 2 * Math.PI * (i + .5) / n;
                float ct = (float)Math.Cos(th), st = (float)Math.Sin(th), v = f.Bands[k];
                float l = r0 + Math.Max(.05f, v * room);
                p.Color = Palettes.At(col, s.ColorDir == "horizontal" ? k / (float)Math.Max(1, m - 1) : v * 1.25f);
                g.DrawLine(p, cx + ct * r0, cy + st * r0, cx + ct * l, cy + st * l);
                if (s.Peaks && f.Peaks[k] > v + .05f)
                {
                    float q = r0 + f.Peaks[k] * room, d = Math.Max(1.5f, Math.Min(bw, 2.5f * scale));
                    g.FillEllipse(dot, cx + ct * q - d / 2, cy + st * q - d / 2, d, d);
                }
            }
        }

        // The dot matrix is drawn twice (lit/unlit) and cached; each frame only copies cells.
        void Dots(Surface sf, Frame f, Settings s, RectangleF r, float scale, bool edit)
        {
            int n = s.Bars;
            float pitch = r.Width / n;
            int rows = Math.Max(3, (int)(r.Height / pitch));
            if (rows > 64) rows = 64;
            string key = sf.W + "," + sf.H + "," + n + "," + s.Thickness + "," + s.ColorDir + "," + col[0].ToArgb() + col[1].ToArgb() + col[2].ToArgb();
            if (key != dotKey && edit && key != nextKey)
            {
                // Still being resized: caching isn't worth it, draw the dots directly.
                nextKey = key;
                Ramp(r, s.ColorDir, false);
                float d = Math.Max(1.2f, pitch * (.25f + .65f * (float)s.Thickness)), ry = r.Height / rows;
                for (int i = 0; i < n; i++)
                {
                    int k = Idx(s, i, n);
                    if (k >= f.Bands.Length) continue;
                    float v = f.Bands[k] * rows;
                    for (int j = 0; j < rows; j++)
                        Pill(sf, r.Left + pitch * (i + .5f) - d / 2, r.Bottom - ry * (j + .5f) - d / 2, d, d, s.ColorDir == "horizontal", 0,
                            Math.Max(.12f, Math.Min(1, v - j)));
                }
                return;
            }
            if (key != dotKey)
            {
                dotKey = key;
                dotSize = (int)Math.Ceiling(pitch);
                float d = Math.Max(1.2f, pitch * (.25f + .65f * (float)s.Thickness)), ry = r.Height / rows;
                dotX = new int[n + 1];
                dotY = new int[rows + 1];
                for (int i = 0; i <= n; i++) dotX[i] = (int)Math.Round(r.Left + pitch * i);
                for (int j = 0; j <= rows; j++) dotY[j] = (int)Math.Round(r.Bottom - ry * j);
                for (int pass = 0; pass < 2; pass++)
                {
                    sf.Clear();
                    Ramp(r, s.ColorDir, false);
                    for (int i = 0; i < n; i++)
                        for (int j = 0; j < rows; j++)
                            Pill(sf, (dotX[i] + dotX[i + 1] - d) / 2, (dotY[j] + dotY[j + 1] - d) / 2, d, d, s.ColorDir == "horizontal", 0,
                                pass == 0 ? 1 : .12f);
                    var buf = new uint[sf.W * sf.H];
                    uint *src = (uint *)sf.Bits;
                    for (int i = 0; i < buf.Length; i++) buf[i] = src[i];
                    if (pass == 0)
                        lit = buf;
                    else
                        unlit = buf;
                }
                sf.Clear();
            }
            uint *px = (uint *)sf.Bits;
            int W = sf.W;
            rows = dotY.Length - 1;
            for (int i = 0; i < n; i++)
            {
                int k = Idx(s, i, n);
                if (k >= f.Bands.Length) continue;
                float v = f.Bands[k] * rows;
                int pk = s.Peaks && f.Peaks[k] > .03f ? Math.Min(rows - 1, (int)(f.Peaks[k] * rows)) : -1;
                for (int j = 0; j < rows; j++)
                {
                    float q = j == pk ? 1 : v - j;
                    uint t = q >= 1 ? 256u : q <= 0 ? 0u : (uint)(q * 256);
                    for (int y = dotY[j + 1]; y < dotY[j]; y++)
                        for (int o = y * W + dotX[i], e = y * W + dotX[i + 1]; o < e; o++)
                            px[o] = t == 256 ? lit[o] : t == 0 ? unlit[o] : Lerp(unlit[o], lit[o], t);
                }
            }
        }

        static uint Lerp(uint a, uint b, uint t)
        {
            uint u = 256 - t;
            return (((a & 0xFF00FF) * u + (b & 0xFF00FF) * t) >> 8 & 0xFF00FF) | (((a >> 8 & 0xFF00FF) * u + (b >> 8 & 0xFF00FF) * t) & 0xFF00FF00);
        }

        // Glow: the image blurred at quarter resolution and laid underneath.
        void Glow(Surface sf, float amount, float scale)
        {
            int W = sf.W, H = sf.H, w = (W + 3) / 4 + 1, h = (H + 3) / 4 + 1, sz = w * h;
            if (small.Length != sz)
            {
                small = new uint[sz];
                blurA = new uint[sz];
            }
            if (row.Length != w) row = new uint[w];
            uint *px = (uint *)sf.Bits;
            fixed(uint *sm = small, tb = blurA, rw = row)
            {
                for (int y = 0; y < h; y++)
                {
                    int y0 = Math.Min(H - 1, y * 4), y1 = Math.Min(H - 1, y * 4 + 2);
                    uint *a = px + y0 * W, b = px + y1 * W;
                    for (int x = 0; x < w; x++)
                    {
                        int x0 = Math.Min(W - 1, x * 4), x1 = Math.Min(W - 1, x * 4 + 2);
                        uint p = a[x0], q = a[x1], r = b[x0], t = b[x1];
                        sm[y * w + x] = ((p >> 2) & 0x3F3F3F3F) + ((q >> 2) & 0x3F3F3F3F) + ((r >> 2) & 0x3F3F3F3F) + ((t >> 2) & 0x3F3F3F3F);
                    }
                }
                int rad = Math.Max(1, (int)Math.Round(2.2f * scale));
                for (int pass = 0; pass < 2; pass++)
                {
                    Blur(sm, tb, w, h, rad);
                    Blur(tb, sm, h, w, rad);
                }
                uint k = (uint)(amount * 256 * 1.15f);
                if (k > 256) k = 256;
                for (int i = 0; i < sz; i++)
                {
                    uint c = sm[i];
                    if (c != 0) sm[i] = ((c & 0xFF00FF) * k >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF00FF) * k & 0xFF00FF00);
                }
                for (int y = 0; y < H; y++)
                {
                    int yy = y >> 2;
                    uint ty = (uint)(y & 3) * 64;
                    uint *a = sm + yy * w, b = sm + Math.Min(h - 1, yy + 1) * w;
                    uint any = 0;
                    for (int x = 0; x < w; x++)
                    {
                        uint c = ty == 0 ? a[x] : Lerp(a[x], b[x], ty);
                        rw[x] = c;
                        any |= c;
                    }
                    if (any == 0) continue;

                    uint *d = px + y * W;
                    for (int i = 0, x0 = 0; x0 < W; i++, x0 += 4)
                    {
                        uint l = rw[i], n = rw[i + 1 < w ? i + 1 : i];
                        if ((l | n) == 0) continue;
                        for (int j = 0, e = Math.Min(4, W - x0); j < e; j++)
                        {
                            uint s = d[x0 + j], sa = s >> 24;
                            if (sa == 255) continue;
                            uint g = j == 0 ? l : Lerp(l, n, (uint)j * 64);
                            if (sa != 0)
                            {
                                uint v = 255 - sa;
                                g = ((g & 0xFF00FF) * v >> 8 & 0xFF00FF) | ((g >> 8 & 0xFF00FF) * v & 0xFF00FF00);
                            }
                            d[x0 + j] = s + g;
                        }
                    }
                }
            }
        }

        // Box blur with transposed output: two calls complete the horizontal and vertical passes.
        static void Blur(uint *src, uint *dst, int w, int h, int r)
        {
            int div = 2 * r + 1;
            uint mul = (uint)(65536 / div);
            for (int y = 0; y < h; y++)
            {
                uint *s = src + y * w;
                uint a = 0, b = 0, c = 0, d = 0;
                for (int i = -r; i <= r; i++)
                    if (i >= 0 && i < w)
                    {
                        uint p = s[i];
                        a += p >> 24;
                        b += p >> 16 & 255;
                        c += p >> 8 & 255;
                        d += p & 255;
                    }
                for (int x = 0; x < w; x++)
                {
                    dst[x * h + y] = (a * mul >> 16) << 24 | (b * mul >> 16) << 16 | (c * mul >> 16) << 8 | (d * mul >> 16);
                    int o = x - r, n = x + r + 1;
                    if (o >= 0)
                    {
                        uint p = s[o];
                        a -= p >> 24;
                        b -= p >> 16 & 255;
                        c -= p >> 8 & 255;
                        d -= p & 255;
                    }
                    if (n < w)
                    {
                        uint p = s[n];
                        a += p >> 24;
                        b += p >> 16 & 255;
                        c += p >> 8 & 255;
                        d += p & 255;
                    }
                }
            }
        }

        static GraphicsPath Round(RectangleF r, float d)
        {
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        Bitmap label;
        string labelKey = "";
        Bitmap Label(string t, float scale)
        {
            string k = t + scale;
            if (k == labelKey) return label;
            labelKey = k;
            if (label != null) label.Dispose();
            using (var font = new Font("Segoe UI Semibold", 13 * scale, GraphicsUnit.Pixel))
            {
                SizeF m;
                using (var tmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(tmp)) m = g.MeasureString(t, font);
                label = new Bitmap((int)(m.Width + 26 * scale), (int)(m.Height + 12 * scale), PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(label))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    var b = new RectangleF(.5f, .5f, label.Width - 1.5f, label.Height - 1.5f);
                    using (var p = Round(b, b.Height)) using (var br = new SolidBrush(Color.FromArgb(235, 22, 23, 26))) g.FillPath(br, p);
                    g.DrawString(t, font, Brushes.White, 13 * scale, 6 * scale);
                }
            }
            return label;
        }

        void EditFrame(Surface sf, float scale, bool centered)
        {
            // Transparent areas get a dark fill so the mouse can grab the window anywhere.
            const uint back = 0x960A0A0A;
            uint *px = (uint *)sf.Bits;
            for (int i = 0, e = sf.W * sf.H; i < e; i++)
            {
                uint c = px[i];
                if (c == 0)
                {
                    px[i] = back;
                    continue;
                }
                uint v = 255 - (c >> 24);
                if (v != 0) px[i] = c + (((back & 0xFF00FF) * v >> 8 & 0xFF00FF) | ((back >> 8 & 0xFF00FF) * v & 0xFF00FF00));
            }
            float W = sf.W, H = sf.H, th = 1.5f * scale, o = 3 * scale, arm = 20 * scale, dash = centered ? 0 : 8 * scale, step = 14 * scale, tk = 3.5f * scale;
            uint white = 0xFFFFFFFF, line = centered ? (uint)col[1].ToArgb() : white;
            float op = centered ? 1 : .65f;
            if (centered)
            {
                Pill(sf, o, o, W - 2 * o, th, true, line, op);
                Pill(sf, o, H - o - th, W - 2 * o, th, true, line, op);
                Pill(sf, o, o, th, H - 2 * o, false, line, op);
                Pill(sf, W - o - th, o, th, H - 2 * o, false, line, op);
            }
            else
            {
                for (float x = o + arm + step / 2; x + dash < W - o - arm; x += step)
                {
                    Pill(sf, x, o, dash, th, true, line, op);
                    Pill(sf, x, H - o - th, dash, th, true, line, op);
                }
                for (float y = o + arm + step / 2; y + dash < H - o - arm; y += step)
                {
                    Pill(sf, o, y, th, dash, false, line, op);
                    Pill(sf, W - o - th, y, th, dash, false, line, op);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                bool l = (i & 1) == 0, t = i < 2;
                float x = l ? o - 1 : W - o + 1, y = t ? o - 1 : H - o + 1;
                Pill(sf, l ? x : x - arm, t ? y : y - tk, arm, tk, true, white, 1);
                Pill(sf, l ? x : x - tk, t ? y : y - arm, tk, arm, false, white, 1);
            }
            var b = Label(L.T("Taşımak için sürükle, boyut için köşeden çek", "Drag to move, pull a corner to resize"), scale);
            if (b.Width + 20 * scale > W) b = Label(L.T("Sürükle", "Drag"), scale);
            sf.G.DrawImageUnscaled(b, (int)(W - b.Width) / 2, (int)(14 * scale));
            sf.G.Flush(FlushIntention.Sync);
        }
    }
}
