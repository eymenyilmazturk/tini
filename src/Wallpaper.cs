using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tini
{
    // Picks vivid colors from the wallpaper of the display the visualizer is on, and refreshes when it changes.
    static class Wallpaper
    {
        [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
        class DesktopWallpaperCom
        {
        }
        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void _SetWallpaper();
            [PreserveSig]
            int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] out string path);
            [PreserveSig]
            int GetMonitorDevicePathAt(uint i, [MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig]
            int GetMonitorDevicePathCount(out uint n);
            [PreserveSig]
            int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string id, out RECT r);
        }

        public const int Count = 6;
        // Six colors, most dominant first. Neutral tones until the first read finishes.
        public static readonly Color[] Neutral = { Color.FromArgb(150, 158, 170), Color.FromArgb(196, 202, 210), Color.FromArgb(236, 239, 243),
            Color.FromArgb(170, 178, 190), Color.FromArgb(214, 218, 224), Color.FromArgb(250, 250, 250) };
        static volatile Color[] colors = Neutral;
        static string seen = "";
        static int busy, last = Environment.TickCount - 100000;
        public static Color[] Colors { get { return colors; } }

        public static Color[] Palette(int pick)
        {
            var c = colors;
            if (pick >= 0 && pick < c.Length) return new[] { c[pick], c[pick], c[pick] };
            return Sort(c);
        }
        public static Color[] Sort(Color[] c)
        {
            // dark to light, from bottom to top
            var t = new[] { c[0], c[1], c[2] };
            Array.Sort(t, (a, b) => Luma(a).CompareTo(Luma(b)));
            return t;
        }

        // Cheap check: does nothing if the file hasn't changed. Drawing and windows refresh by themselves when a result arrives.
        public static void Poll()
        {
            if (Environment.TickCount - last < 4000 || Interlocked.Exchange(ref busy, 1) == 1) return;
            last = Environment.TickCount;
            var m = Program.Engine == null ? null : Program.Engine.Target;
            ThreadPool.QueueUserWorkItem(
                _ =>
                {
                    try
                    {
                        string p = PathFor(m), k = p + "|" + (p != "" ? File.GetLastWriteTimeUtc(p).Ticks + "" : N.GetSysColor(1) + "");
                        if (k == seen) return;
                        Color[] c;
                        if (p != "")
                            c = Extract(p);
                        else
                        {
                            uint v = N.GetSysColor(1);
                            c = Pick(new List<double[]> { Lab(Color.FromArgb((int)(v & 255), (int)(v >> 8 & 255), (int)(v >> 16 & 255)), 1) });
                        }
                        seen = k;
                        colors = c;
                        Store.Touch();
                    }
                    catch (Exception e)
                    {
                        Program.Log(e);
                    }
                    finally
                    {
                        Interlocked.Exchange(ref busy, 0);
                    }
                });
        }

        static string PathFor(MonitorItem m)
        {
            string p = "";
            try
            {
                var d = (IDesktopWallpaper) new DesktopWallpaperCom();
                uint n;
                string id = null;
                d.GetMonitorDevicePathCount(out n);
                for (uint i = 0; m != null && i < n; i++)
                {
                    string q;
                    RECT r;
                    if (d.GetMonitorDevicePathAt(i, out q) == 0 && !string.IsNullOrEmpty(q) && d.GetMonitorRECT(q, out r) == 0 && r.L == m.Bounds.L &&
                        r.T == m.Bounds.T)
                        id = q;
                }
                if (d.GetWallpaper(id, out p) != 0) p = "";
                Marshal.ReleaseComObject(d);
            }
            catch { }
            if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            string t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
            return !string.IsNullOrEmpty(p) && File.Exists(t) ? t : "";
        }

        public static Color[] Extract(string path)
        {
            return Extract(File.ReadAllBytes(path));
        }
        public static unsafe Color[] Extract(byte[] file)
        {
            const int S = 72;
            var px = new List<double[]>(S * S);
            using (var f = new MemoryStream(file))
            using (var src = Image.FromStream(f, false, false))
            using (var b = new Bitmap(S, S, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(src, 0, 0, S, S);
                }
                var d = b.LockBits(new Rectangle(0, 0, S, S), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                for (int y = 0; y < S; y++)
                {
                    byte *q = (byte *)d.Scan0 + y * d.Stride;
                    for (int x = 0; x < S; x++, q += 4) px.Add(Lab(Color.FromArgb(q[2], q[1], q[0]), 1));
                }
                b.UnlockBits(d);
            }
            // Clustering in Lab space, seeded with the pixels farthest from each other.
            const int K = 14;
            var c = new List<double[]> { (double[])px[0].Clone() };
            var near = new double[px.Count];
            for (int i = 0; i < near.Length; i++) near[i] = double.MaxValue;
            while (c.Count < K)
            {
                var t = c[c.Count - 1];
                int far = 0;
                for (int i = 0; i < px.Count; i++)
                {
                    near[i] = Math.Min(near[i], Dist(px[i], t));
                    if (near[i] > near[far]) far = i;
                }
                c.Add((double[])px[far].Clone());
            }
            for (int pass = 0; pass < 10; pass++)
            {
                var sum = new double[K, 4];
                foreach (var p in px)
                {
                    int best = 0;
                    double bd = double.MaxValue;
                    for (int k = 0; k < K; k++)
                    {
                        double q = Dist(p, c[k]);
                        if (q < bd)
                        {
                            bd = q;
                            best = k;
                        }
                    }
                    for (int j = 0; j < 3; j++) sum[best, j] += p[j];
                    sum[best, 3]++;
                }
                for (int k = 0; k < K; k++)
                {
                    if (sum[k, 3] > 0)
                        for (int j = 0; j < 3; j++) c[k][j] = sum[k, j] / sum[k, 3];
                    c[k][3] = sum[k, 3] / px.Count;
                }
            }
            return Pick(c);
        }

        // Large and vivid clusters first; near-duplicates are dropped. Dark colors are lifted so they stand out on the desktop.
        static Color[] Pick(List<double[]> c)
        {
            c.RemoveAll(x => x[3] <= .002);
            c.Sort((a, b) => Score(b).CompareTo(Score(a)));
            var r = new List<Color>();
            for (double gap = 24; gap >= 6 && r.Count < Count; gap -= 6)
                foreach (var x in c)
                {
                    if (r.Count >= Count) break;
                    var v = Lift(x);
                    var l = Lab(v, 1);
                    if (!r.Exists(o => Math.Sqrt(Dist(Lab(o, 1), l)) < gap)) r.Add(v);
                }
            for (int i = 0; r.Count < Count; i++)
            {
                var b = r.Count == 0 ? Color.Silver : r[i % r.Count];
                r.Add(Palettes.Mix(b, i % 2 == 0 ? Color.White : Color.Black, .22f + .06f * i));
            }
            return r.ToArray(); // single-color wallpapers
        }
        static double Chroma(double[] x)
        {
            return Math.Sqrt(x[1] * x[1] + x[2] * x[2]);
        }
        static double Score(double[] x)
        {
            return Math.Pow(x[3], .45) * (.12 + Math.Min(1, Chroma(x) / 62)) * (x[0] < 9 ? .3 : 1);
        }
        static Color Lift(double[] x)
        {
            var c = Rgb(x);
            double h, s, v;
            Palettes.ToHsv(c, out h, out s, out v);
            double goal = Math.Max(v, .78);
            s = Chroma(x) < 5 ? s * .5 : Math.Min(.92, s * (v < .35 ? .9 : 1.08));
            return Palettes.FromHsv(h, s, goal);
        }
        static double Luma(Color c)
        {
            return .299 * c.R + .587 * c.G + .114 * c.B;
        }
        static double Dist(double[] a, double[] b)
        {
            double x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2];
            return x * x + y * y + z * z;
        }

        static double Lin(double v)
        {
            v /= 255;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        static double Cbrt(double t)
        {
            return t > .008856 ? Math.Pow(t, 1 / 3.0) : 7.787 * t + 16 / 116.0;
        }
        static double[] Lab(Color c, double w)
        {
            double r = Lin(c.R), g = Lin(c.G), b = Lin(c.B), x = Cbrt((.4124 * r + .3576 * g + .1805 * b) / .95047),
                   y = Cbrt(.2126 * r + .7152 * g + .0722 * b), z = Cbrt((.0193 * r + .1192 * g + .9505 * b) / 1.08883);
            return new[] { 116 * y - 16, 500 * (x - y), 200 * (y - z), w };
        }
        static Color Rgb(double[] q)
        {
            Func<double, double> inv = t => t * t * t > .008856 ? t * t * t : (t - 16 / 116.0) / 7.787;
            double fy = (q[0] + 16) / 116, x = inv(fy + q[1] / 500) * .95047, y = inv(fy), z = inv(fy - q[2] / 200) * 1.08883;
            Func<double, int> o = v => (int)Math.Round(255 * Math.Max(0, Math.Min(1, v <= .0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - .055)));
            return Color.FromArgb(o(3.2406 * x - 1.5372 * y - .4986 * z), o(-.9689 * x + 1.8758 * y + .0415 * z), o(.0557 * x - .204 * y + 1.057 * z));
        }
    }
}
