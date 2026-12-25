using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

namespace Tini
{
    sealed class Settings
    {
        // General
        public string Lang = ""; // empty = Windows language, tr, en
        public bool Visible = true, Drag = false;
        public string Monitor = "";                               // empty = the first display that isn't the main one
        public double X = 0.5, Y = 0.84;                          // center, relative to the monitor
        public double W = 960, H = 230, RingW = 420, RingH = 420; // DIPs
        // Appearance
        public string Style = "bars", Palette = "ember", ColorDir = "vertical";
        public string C1 = "#009E8E", C2 = "#7FD68B", C3 = "#FFF2B3", Solid = "#FF8A3D";
        public int WallPick = -1;  // for the wallpaper palette: -1 gradient, 0-5 only that color
        public int CoverPick = -1; // the same for the album cover palette
        public double Opacity = 1, Glow = 0.45, Thickness = 0.55;
        public int Bars = 64;
        public bool Peaks = true, Symmetric = false, HueDrift = false, HideSilent = false;
        // Sound
        public string Source = ""; // empty = default output
        public string App = "";    // empty = all sound, otherwise only this app (Apps.KeyOf)
        public double Sensitivity = 0.5, Smooth = 0.45;
        public bool AutoGain = true;
        public int FreqLo = 35, FreqHi = 15000;
        // Performance
        public int Fps = 60; // 0 = the monitor's refresh rate
        public bool PauseCovered = true, PauseFullscreen = false, PauseSaver = true, PauseLocked = true;
        public double CoverLimit = 0.5;
        public string Battery = "slow"; // run | slow | pause

        public Settings Clone()
        {
            return (Settings)MemberwiseClone();
        }
        public bool IsRing { get { return Style == "ring"; } }
        public double CurW
        {
            get
            {
                return IsRing ? RingW : W;
            }
            set {
                if (IsRing)
                    RingW = value;
                else
                    W = value;
            }
        }
        public double CurH
        {
            get
            {
                return IsRing ? RingH : H;
            }
            set {
                if (IsRing)
                    RingH = value;
                else
                    H = value;
            }
        }
        public int BandCount { get { return (IsRing || Symmetric) ? (Bars + 1) / 2 : Bars; } }

        static double Cl(double v, double a, double b)
        {
            return double.IsNaN(v) ? a : Math.Max(a, Math.Min(b, v));
        }
        public void Sanitize()
        {
            if (!Array.Exists(Palettes.All, p => p.Id == Palette)) Palette = "ember";
            if (ColorDir != "horizontal") ColorDir = "vertical";
            X = Cl(X, 0, 1);
            Y = Cl(Y, 0, 1);
            W = Cl(W, 120, 8000);
            H = Cl(H, 60, 5000);
            RingW = Cl(RingW, 120, 8000);
            RingH = Cl(RingH, 120, 5000);
            Opacity = Cl(Opacity, 0.1, 1);
            Glow = Cl(Glow, 0, 1);
            Thickness = Cl(Thickness, 0.1, 1);
            Bars = (int)Cl(Bars, 12, 160);
            Sensitivity = Cl(Sensitivity, 0, 1);
            Smooth = Cl(Smooth, 0, 1);
            FreqLo = (int)Cl(FreqLo, 20, 400);
            FreqHi = (int)Cl(FreqHi, 2000, 20000);
            if (Fps != 0) Fps = (int)Cl(Fps, 10, 240);
            CoverLimit = Cl(CoverLimit, 0.05, 1);
        }
    }

    static class Store
    {
        public static volatile Settings Current = new Settings();
        static int version;
        public static int Version { get { return Thread.VolatileRead(ref version); } }
        public static event Action Changed;
        public static bool FirstRun;
        static readonly object gate = new object();
        static Timer saver;
        static string path;
        public static readonly string Dir = PickDir();

        // Portable if settings.ini sits next to the exe; otherwise settings live in %APPDATA%.
        static string PickDir()
        {
            string here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            try
            {
                string p = Path.Combine(here, "settings.ini");
                if (File.Exists(p))
                {
                    using (new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) {}
                    return here;
                }
            }
            catch { }
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tini");
            try
            {
                Directory.CreateDirectory(d);
            }
            catch { }
            return d;
        }

        public static void Load()
        {
            path = Path.Combine(Dir, "settings.ini");
            var s = new Settings();
            string[] lines = new string[0];
            try
            {
                lines = File.ReadAllLines(path, Encoding.UTF8);
            }
            catch { }
            FirstRun = lines.Length == 0;
            foreach (var line in lines)
            {
                int i = line.IndexOf('=');
                if (i < 1) continue;
                var f = typeof(Settings).GetField(line.Substring(0, i).Trim());
                if (f == null) continue;
                try
                {
                    f.SetValue(s, Convert.ChangeType(line.Substring(i + 1).Trim(), f.FieldType, CultureInfo.InvariantCulture));
                }
                catch { }
            }
            s.Drag = false;
            s.Sanitize();
            Current = s;
            Interlocked.Increment(ref version);
            saver = new Timer(delegate { Save(); }, null, Timeout.Infinite, Timeout.Infinite);
            if (FirstRun) Save();
        }

        public static void Update(Action<Settings> change)
        {
            lock (gate)
            {
                var s = Current.Clone();
                change(s);
                s.Sanitize();
                Current = s;
                Interlocked.Increment(ref version);
            }
            if (saver != null) saver.Change(600, Timeout.Infinite);
            var c = Changed;
            if (c != null) c();
        }

        public static void Touch()
        {
            // a color changed, not a setting: redraw without writing the file
            Interlocked.Increment(ref version);
            var c = Changed;
            if (c != null) c();
        }

        public static void Save()
        {
            lock (gate)
            {
                var sb = new StringBuilder();
                foreach (var f in typeof(Settings).GetFields())
                    sb.AppendLine(f.Name + "=" + Convert.ToString(f.GetValue(Current), CultureInfo.InvariantCulture));
                try
                {
                    string t = path + ".tmp";
                    File.WriteAllText(t, sb.ToString(), Encoding.UTF8);
                    if (File.Exists(path))
                        File.Replace(t, path, null);
                    else
                        File.Move(t, path);
                }
                catch { }
            }
        }
    }

    sealed class PaletteDef
    {
        public string Id;
        public string[] C;
        readonly string tr, en;
        public string Name { get { return L.T(tr, en); } }
        public PaletteDef(string i, string t, string e, params string[] c)
        {
            Id = i;
            tr = t;
            en = e;
            C = c;
        }
    }

    static class Palettes
    {
        public static readonly PaletteDef[] All = {
            new PaletteDef("ember", "Kor", "Ember", "#FF3D2E", "#FF8A3D", "#FFD98A"),
            new PaletteDef("copper", "Bakır", "Copper", "#A85A2A", "#E3A05C", "#FFEBC8"),
            new PaletteDef("rose", "Gül", "Rose", "#E8336D", "#FF86A6", "#FFE0E0"),
            new PaletteDef("dusk", "Akşam", "Dusk", "#5B3BFF", "#F0508F", "#FFBE7A"),
            new PaletteDef("ice", "Buz", "Ice", "#2667FF", "#4FB4FF", "#DDF5FF"),
            new PaletteDef("aurora", "Kutup", "Aurora", "#0FC79A", "#35A8F5", "#A98BFF"),
            new PaletteDef("forest", "Orman", "Forest", "#0B8F63", "#59CE7B", "#E6F8A8"),
            new PaletteDef("snow", "Kar", "Snow", "#B9C0CA", "#E4E8ED", "#FFFFFF"),
            new PaletteDef("lemon", "Limon", "Lemon", "#E09A00", "#FFD93B", "#FFF6C2"),
            new PaletteDef("ocean", "Okyanus", "Ocean", "#0B6FA4", "#1CC0B4", "#CFF9E6"),
            new PaletteDef("lavender", "Lavanta", "Lavender", "#6C4BD8", "#B08CFF", "#F0E4FF"),
            new PaletteDef("wallpaper", "Duvar kâğıdı", "Wallpaper"),
            new PaletteDef("cover", "Albüm kapağı", "Album cover"),
            new PaletteDef("windows", "Windows", "Windows"),
            new PaletteDef("single", "Tek renk", "Single"),
            new PaletteDef("custom", "Özel", "Custom"),
        };

        public static Color Hex(string h, Color fallback)
        {
            int v;
            h = (h ?? "").Trim().TrimStart('#');
            return h.Length == 6 && int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)
                       ? Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255)
                       : fallback;
        }
        public static string ToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        static Color accent = Color.FromArgb(0, 120, 212);
        static int accentAt = -100000;
        static Color Accent()
        {
            if (Environment.TickCount - accentAt > 5000)
            {
                accentAt = Environment.TickCount;
                try
                {
                    object o = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
                    if (o != null)
                    {
                        int v = (int)o;
                        accent = Color.FromArgb(v & 255, (v >> 8) & 255, (v >> 16) & 255);
                    }
                }
                catch { }
            }
            return accent;
        }

        public static Color[] Get(Settings s)
        {
            return Get(s, s.Palette);
        }
        public static Color[] Get(Settings s, string id)
        {
            if (id == "single")
            {
                var o = Hex(s.Solid, Color.White);
                return new[] { o, o, o };
            }
            if (id == "wallpaper") return Wallpaper.Palette(s.WallPick);
            if (id == "cover") return Cover.Palette(s.CoverPick);
            if (id == "windows")
            {
                var a = Accent();
                return new[] { Mix(a, Color.Black, .15f), Mix(a, Color.White, .2f), Mix(a, Color.White, .65f) };
            }
            if (id != "custom")
                foreach (var p in All)
                    if (p.Id == id) return new[] { Hex(p.C[0], Color.White), Hex(p.C[1], Color.White), Hex(p.C[2], Color.White) };
            return new[] { Hex(s.C1, Color.White), Hex(s.C2, Color.White), Hex(s.C3, Color.White) };
        }
        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static Color At(Color[] c, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t < .5f ? Mix(c[0], c[1], t * 2) : Mix(c[1], c[2], t * 2 - 1);
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
            v = mx;
            s = mx <= 0 ? 0 : d / mx;
            h = 0;
            if (d > 0)
            {
                if (mx == r)
                    h = ((g - b) / d + 6) % 6;
                else if (mx == g)
                    h = (b - r) / d + 2;
                else
                    h = (r - g) / d + 4;
                h *= 60;
            }
        }
        public static Color FromHsv(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360 / 60;
            int i = (int)h;
            double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f)), r, g, b;
            switch (i)
            {
            case 0:
                r = v;
                g = t;
                b = p;
                break;
            case 1:
                r = q;
                g = v;
                b = p;
                break;
            case 2:
                r = p;
                g = v;
                b = t;
                break;
            case 3:
                r = p;
                g = q;
                b = v;
                break;
            case 4:
                r = t;
                g = p;
                b = v;
                break;
            default:
                r = v;
                g = p;
                b = q;
                break;
            }
            return Color.FromArgb((int)Math.Round(r * 255), (int)Math.Round(g * 255), (int)Math.Round(b * 255));
        }
        public static Color Shift(Color c, double deg)
        {
            double h, s, v;
            ToHsv(c, out h, out s, out v);
            return FromHsv(h + deg, s, v);
        }
    }
}
