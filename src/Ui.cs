using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using DColor = System.Drawing.Color;

namespace Tini
{
    static class Ui
    {
        public static object Res(string k)
        {
            return Application.Current.FindResource(k);
        }
        public static Brush Br(string k)
        {
            return (Brush)Res(k);
        }
        public static Style St(string k)
        {
            return (Style)Res(k);
        }
        public static Color M(DColor c)
        {
            return Color.FromRgb(c.R, c.G, c.B);
        }
        public static TextBlock Txt(string t, double size, string brush, bool semi = false)
        {
            return new TextBlock { Text = t, FontSize = size, Foreground = Br(brush), FontWeight = semi ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap };
        }
        public static CheckBox Switch(string name, Func<Settings, bool> get, Action<Settings, bool> set, List<Action> sync)
        {
            var c = new CheckBox { Style = St("Switch"), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(c, name);
            RoutedEventHandler h = (o, e) =>
            {
                bool v = c.IsChecked == true;
                if (get(Store.Current) != v) Store.Update(s => set(s, v));
            };
            c.Checked += h;
            c.Unchecked += h;
            sync.Add(() =>
            {
                bool v = get(Store.Current);
                if (c.IsChecked != v) c.IsChecked = v;
            });
            return c;
        }
        public static BitmapSource Logo(int px)
        {
            using (var b = Tini.Logo.Render(px, DColor.White, Palettes.Get(Store.Current)[1]))
            {
                var d = b.LockBits(new System.Drawing.Rectangle(0, 0, px, px), System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                var r = BitmapSource.Create(px, px, 96, 96, PixelFormats.Pbgra32, null, d.Scan0, d.Stride * px, d.Stride);
                b.UnlockBits(d);
                r.Freeze();
                return r;
            }
        }
    }

    // Menu shown when right-clicking the tray icon (or the visualizer itself in drag mode).
    sealed class MenuWindow : Window
    {
        readonly List<Action> sync = new List<Action>();
        readonly TextBlock status;
        readonly Image logo;
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };

        public MenuWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Title = "Tini";
            SizeToContent = SizeToContent.Height;
            Width = 292;
            FontFamily = (FontFamily)Ui.Res("Font");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = -10000;
            var p = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 8, 10, 10) };
            logo = new Image { Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0) };
            head.Children.Add(logo);
            var names = new StackPanel();
            names.Children.Add(Ui.Txt("Tini", 14, "Text", true));
            status = Ui.Txt("", 12, "Sub");
            names.Children.Add(status);
            head.Children.Add(names);
            p.Children.Add(head);
            p.Children.Add(Line());
            p.Children.Add(Toggle(L.T("Sürükleme modu", "Drag mode"), s => s.Drag,
                (s, v) =>
                {
                    s.Drag = v;
                    if (v) s.Visible = true;
                }));
            p.Children.Add(Toggle(L.T("Görselleştiriciyi göster", "Show visualizer"), s => s.Visible,
                (s, v) =>
                {
                    s.Visible = v;
                    if (!v) s.Drag = false;
                }));
            p.Children.Add(Line());
            p.Children.Add(Item(L.T("Ayarlar", "Settings"), "\uE713", () => Program.ShowSettings()));
            p.Children.Add(Item(L.T("Çıkış", "Quit"), "\uE7E8", () => Program.Exit()));
            Content =
                new Border { Margin = new Thickness(14), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(0x24, 0x25, 0x29)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x3C, 0x3E, 0x44)), BorderThickness = new Thickness(1), Padding = new Thickness(5),
                    Child = p, Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = .45, Direction = 270 } };
            Deactivated += (o, e) => Dismiss();
            KeyDown += (o, e) =>
            {
                if (e.Key == Key.Escape) Dismiss();
            };
            tick.Tick += (o, e) => status.Text = Program.StatusText();
            Store.Changed += () => Dispatcher.BeginInvoke((Action)Sync);
        }
        static UIElement Line()
        {
            return new Border { Height = 1, Background = new SolidColorBrush(Color.FromRgb(0x38, 0x3A, 0x3F)), Margin = new Thickness(6, 4, 6, 4) };
        }
        void Sync()
        {
            foreach (var a in sync) a();
        }
        void Dismiss()
        {
            tick.Stop();
            Hide();
        }

        UIElement Toggle(string text, Func<Settings, bool> get, Action<Settings, bool> set)
        {
            var sw = Ui.Switch(text, get, set, sync);
            sw.IsHitTestVisible = false;
            sw.Focusable = false;
            var g = new DockPanel();
            DockPanel.SetDock(sw, Dock.Right);
            g.Children.Add(sw);
            g.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Style = Ui.St("MenuItem"), Content = g };
            AutomationProperties.SetName(b, text);
            b.Click += (o, e) =>
            {
                bool v = !get(Store.Current);
                Store.Update(s => set(s, v));
            };
            return b;
        }
        UIElement Item(string text, string icon, Action run)
        {
            var g = new StackPanel { Orientation = Orientation.Horizontal };
            g.Children.Add(new TextBlock { Text = icon, FontFamily = (FontFamily)Ui.Res("Icons"), FontSize = 15, Width = 26,
                VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Br("Sub") });
            g.Children.Add(new TextBlock { Text = text });
            var b = new Button { Style = Ui.St("MenuItem"), Content = g };
            AutomationProperties.SetName(b, text);
            b.Click += (o, e) =>
            {
                Dismiss();
                run();
            };
            return b;
        }

        public void Open(POINT p)
        {
            Sync();
            status.Text = Program.StatusText();
            logo.Source = Ui.Logo(44);
            tick.Start();
            var h = new WindowInteropHelper(this).EnsureHandle();
            N.SetWindowPos(h, IntPtr.Zero, p.X - 50, p.Y - 50, 0, 0, 0x15);
            Show();
            UpdateLayout(); // move to the right display first so the DPI settles
            var mi = new MONITORINFOEX();
            mi.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFOEX));
            N.GetMonitorInfo(N.MonitorFromPoint(p, 2), ref mi);
            RECT r;
            N.GetWindowRect(h, out r);
            int m = r.W * 14 / 292, x = p.X - r.W / 2, y = p.Y - r.H + m - 6;
            if (y < mi.Work.T - m) y = p.Y - m + 6;
            x = Math.Max(mi.Work.L - m + 6, Math.Min(mi.Work.R - r.W + m - 6, x));
            y = Math.Max(mi.Work.T - m, Math.Min(mi.Work.B - r.H + m - 6, y));
            N.SetWindowPos(h, (IntPtr)(-1), x, y, 0, 0, 0x11);
            N.SetForegroundWindow(h);
            Activate();
        }
    }

    sealed class SettingsWindow : Window
    {
        readonly List<Action> sync = new List<Action>();
        readonly Dictionary<string, StackPanel> pages = new Dictionary<string, StackPanel>();
        readonly ScrollViewer scroll;
        readonly TextBlock title, status, demoNote, cost, noteText;
        readonly Border note;
        readonly Ellipse dot;
        readonly Image view, wall, logo;
        readonly Grid stage;
        readonly DispatcherTimer frames = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) },
                                 slow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        readonly Renderer rd = new Renderer();
        readonly Frame live = new Frame(), demo = new Frame();
        Surface sf;
        WriteableBitmap wb;
        double demoMix, t;
        DateTime lastSound = DateTime.UtcNow;
        readonly DateTime start = DateTime.UtcNow;
        readonly List<KeyValuePair<string, Image>> tiles = new List<KeyValuePair<string, Image>>();
        string tileKey = "";
        Popup picker;
        StackPanel cur;
        readonly Action onChange;

        readonly StackPanel nav0;
        public int PageIndex
        {
            get
            {
                for (int i = 0; i < nav0.Children.Count; i++)
                    if (((RadioButton)nav0.Children[i]).IsChecked == true) return i;
                return 0;
            }
        }

        public SettingsWindow(int page, RECT? at)
        {
            Title = L.T("Tini Ayarları", "Tini Settings");
            Width = 900;
            Height = 720;
            MinWidth = 760;
            MinHeight = 560;
            Background = Ui.Br("Bg");
            FontFamily = (FontFamily)Ui.Res("Font");
            FontSize = 14;
            Foreground = Ui.Br("Text");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            Icon = Ui.Logo(64);
            SourceInitialized += (o, e) =>
            {
                int on = 1, c = 0x001F1C1B;
                var h = new WindowInteropHelper(this).Handle;
                N.DwmSetWindowAttribute(h, 20, ref on, 4);
                N.DwmSetWindowAttribute(h, 35, ref c, 4);
                if (at.HasValue)
                    N.SetWindowPos(h, IntPtr.Zero, at.Value.L, at.Value.T, at.Value.W, at.Value.H, 0x14);
                else
                    Center(h);
            };

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) });
            root.ColumnDefinitions.Add(new ColumnDefinition());
            Content = root;
            var nav = new DockPanel { Background = Ui.Br("Nav"), LastChildFill = false };
            root.Children.Add(nav);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 22, 12, 22) };
            logo = new Image { Width = 26, Height = 26, Margin = new Thickness(0, 0, 11, 0) };
            brand.Children.Add(logo);
            brand.Children.Add(new TextBlock { Text = "Tini", FontSize = 21, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)Ui.Res("Display"),
                VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(brand, Dock.Top);
            nav.Children.Add(brand);
            var items = new StackPanel { Margin = new Thickness(10, 0, 10, 0) };
            DockPanel.SetDock(items, Dock.Top);
            nav.Children.Add(items);
            var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 0, 10, 20) };
            dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 6, 9, 0), VerticalAlignment = VerticalAlignment.Top };
            status = Ui.Txt("", 12.5, "Sub");
            status.MaxWidth = 160;
            foot.Children.Add(dot);
            foot.Children.Add(status);
            DockPanel.SetDock(foot, Dock.Bottom);
            nav.Children.Add(foot);

            var right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(190) });
            right.RowDefinitions.Add(new RowDefinition());
            Grid.SetColumn(right, 1);
            root.Children.Add(right);
            stage =
                new Grid { ClipToBounds = true, Background = new LinearGradientBrush(Color.FromRgb(0x2B, 0x2E, 0x35), Color.FromRgb(0x10, 0x11, 0x13), 65) };
            right.Children.Add(stage);
            wall =
                new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stage.Children.Add(wall);
            view = new Image { Stretch = Stretch.Fill };
            AutomationProperties.SetName(view, L.T("Canlı önizleme", "Live preview"));
            stage.Children.Add(view);
            demoNote = Ui.Txt(L.T("Ses yok, örnek gösteriliyor", "No sound, showing a sample"), 11.5, "Text");
            demoNote.Margin = new Thickness(0);
            var nb = new Border { Child = demoNote, Background = new SolidColorBrush(Color.FromArgb(190, 20, 21, 23)), CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 3, 9, 4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(12), Opacity = 0 };
            demoNote.Tag = nb;
            stage.Children.Add(nb);
            // If a power rule paused it, say so and offer to resume with one click.
            noteText = Ui.Txt("", 13, "Text");
            noteText.VerticalAlignment = VerticalAlignment.Center;
            noteText.Margin = new Thickness(4, 0, 14, 0);
            var go = new Button { Style = Ui.St("Plain"), Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x4D, 0x54)),
                Content = L.T("Çalıştır", "Keep running") };
            AutomationProperties.SetName(go, L.T("Çalıştır", "Keep running"));
            go.Click += (o, e) =>
            {
                var st = Program.Engine.Status;
                Store.Update(s =>
                {
                    if (st == State.Battery)
                        s.Battery = "slow";
                    else
                        s.PauseSaver = false;
                });
            };
            var np = new StackPanel { Orientation = Orientation.Horizontal };
            np.Children.Add(noteText);
            np.Children.Add(go);
            note = new Border { Child = np, Background = new SolidColorBrush(Color.FromArgb(235, 27, 28, 31)), CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 7, 7, 7), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(14), Visibility = Visibility.Collapsed };
            stage.Children.Add(note);

            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false };
            Grid.SetRow(scroll, 1);
            right.Children.Add(scroll);
            var body = new StackPanel { Margin = new Thickness(32, 22, 32, 28), MaxWidth = 760 };
            scroll.Content = body;
            title = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)Ui.Res("Display"),
                Margin = new Thickness(0, 0, 0, 10) };
            body.Children.Add(title);

            Page(items, body, L.T("Görünüm", "Appearance"), "\uE790");
            Look();
            Page(items, body, L.T("Konum", "Position"), "\uE7F4");
            Placement();
            Page(items, body, L.T("Ses", "Sound"), "\uE767");
            Sound();
            Page(items, body, L.T("Performans", "Performance"), "\uE9D9");
            cost = Perf();
            Page(items, body, L.T("Genel", "General"), "\uE713");
            General();
            nav0 = items;
            ((RadioButton)items.Children[page]).IsChecked = true;

            onChange = () => Dispatcher.BeginInvoke((Action)Sync);
            Store.Changed += onChange;
            Sync();
            LoadWallpaper();
            frames.Tick += (o, e) => DrawPreview();
            slow.Tick += (o, e) => Slow();
            slow.Start();
            Slow();
            IsVisibleChanged += (o, e) => Live();
            StateChanged += (o, e) => Live();
            Closed += (o, e) =>
            {
                Store.Changed -= onChange;
                frames.Stop();
                slow.Stop();
                Program.Engine.PreviewWanted = false;
                if (sf != null) sf.Dispose();
            };
        }

        // Centers on the main display at a size that fits the work area. (WPF's own centering is wrong across displays with different scaling.)
        static void Center(IntPtr h)
        {
            foreach (var m in MonitorItem.All())
                if (m.Primary)
                {
                    N.SetWindowPos(h, IntPtr.Zero, m.Work.L + 10, m.Work.T + 10, 0, 0, 0x15);
                    int w = (int)Math.Min(m.Work.W * .94, 900 * m.Scale), q = (int)Math.Min(m.Work.H * .94, 740 * m.Scale);
                    N.SetWindowPos(h, IntPtr.Zero, m.Work.L + (m.Work.W - w) / 2, m.Work.T + (m.Work.H - q) / 2, w, q, 0x14);
                }
        }

        public void Live()
        {
            bool on = IsVisible && WindowState != WindowState.Minimized;
            Program.Engine.PreviewWanted = on;
            Program.Engine.Wake();
            if (on)
                frames.Start();
            else
                frames.Stop();
        }
        void Sync()
        {
            foreach (var a in sync) a();
            DrawTiles();
            var lc = Palettes.Get(Store.Current)[1];
            if (lc != logoColor)
            {
                logoColor = lc;
                logo.Source = Ui.Logo(52);
            }
        }
        DColor logoColor;
        void Slow()
        {
            Wallpaper.Poll();
            Cover.Poll();
            status.Text = Program.StatusText();
            var st = Program.Engine.Status;
            dot.Fill = st == State.Running || st == State.Silent || st == State.Editing ? Ui.Br("Accent") : Ui.Br("Edge");
            bool power = st == State.Battery || st == State.Saver;
            note.Visibility = power ? Visibility.Visible : Visibility.Collapsed;
            if (power)
                noteText.Text = st == State.Battery ? L.T("Bilgisayar pilde, masaüstünde duraklatıldı", "On battery, paused on the desktop")
                                                    : L.T("Pil tasarrufu açık, masaüstünde duraklatıldı", "Battery saver is on, paused on the desktop");
            cost.Text = string.Format(L.T("Bir kareyi çizmek şu an ortalama {0} ms sürüyor. Ses yokken çizim kendiliğinden durur.",
                                          "Drawing one frame currently takes {0} ms on average. Drawing stops by itself when there is no sound."),
                Program.Engine.CpuMs.ToString("0.0"));
        }

        void LoadWallpaper()
        {
            var sb = new StringBuilder(520);
            N.SystemParametersInfo(0x73, 520, sb, 0);
            string p = sb.ToString();
            try
            {
                if (p != "" && File.Exists(p))
                {
                    var b = new BitmapImage();
                    b.BeginInit();
                    b.UriSource = new Uri(p);
                    b.DecodePixelWidth = 1100;
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    b.EndInit();
                    b.Freeze();
                    wall.Source = b;
                }
            }
            catch { }
        }

        // ---- Preview ----
        void DrawPreview()
        {
            var src = PresentationSource.FromVisual(this);
            if (src == null || stage.ActualWidth < 10) return;
            double d = src.CompositionTarget.TransformToDevice.M11;
            var s = Store.Current;
            int w = (int)((stage.ActualWidth - 48) * d), h = (int)((stage.ActualHeight - 24) * d);
            if (w < 20) return;
            if (sf == null || sf.W != w || sf.H != h)
            {
                if (sf != null) sf.Dispose();
                sf = new Surface(w, h);
                wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
                view.Source = wb;
                view.Width = w / d;
                view.Height = h / d;
            }
            lock (Program.Engine.Shared) live.CopyFrom(Program.Engine.Shared);
            var now = DateTime.UtcNow;
            t = (now - start).TotalSeconds;
            if (live.Level > .004f) lastSound = now;
            double goal = (now - lastSound).TotalSeconds > 1.2 ? 1 : 0;
            demoMix += (goal - demoMix) * (goal > 0 ? .06 : .3);
            if (demoMix < .01) demoMix = 0;
            ((Border)demoNote.Tag).Opacity = demoMix;
            if (live.Bands.Length != s.BandCount) live.Bands = live.Peaks = new float[0];
            if (live.Bands.Length == 0)
            {
                live.Bands = new float[s.BandCount];
                live.Peaks = new float[s.BandCount];
            }
            if (demoMix > 0)
            {
                Sample(demo, s.BandCount, t);
                float m = (float)demoMix;
                for (int i = 0; i < live.Bands.Length; i++)
                {
                    live.Bands[i] = Math.Max(live.Bands[i], demo.Bands[i] * m);
                    live.Peaks[i] = Math.Max(live.Peaks[i], demo.Peaks[i] * m);
                }
                for (int i = 0; i < 256; i++) live.Wave[i] += demo.Wave[i] * m;
                live.Bass = Math.Max(live.Bass, demo.Bass * m);
            }
            rd.Draw(sf, live, s, (float)d * .85f, t, false, false);
            wb.WritePixels(new Int32Rect(0, 0, w, h), sf.Bits, w * h * 4, w * 4);
            view.Opacity = s.Opacity;
        }

        static void Sample(Frame f, int n, double t)
        {
            if (f.Bands.Length != n)
            {
                f.Bands = new float[n];
                f.Peaks = new float[n];
            }
            for (int i = 0; i < n; i++)
            {
                double x = i / (double)n, v = .34 + .24 * Math.Sin(x * 9 + t * 1.1) + .16 * Math.Sin(x * 23 - t * 1.7) + .12 * Math.Sin(x * 51 + t * 2.3);
                v *= 1 - .45 * x;
                f.Bands[i] = (float)Math.Max(.03, v);
                f.Peaks[i] = (float)Math.Min(1, Math.Max(.05, v + .07 + .04 * Math.Sin(x * 17 + t)));
            }
            for (int i = 0; i < 256; i++)
            {
                double x = i / 255.0;
                f.Wave[i] = (float)(.5 * Math.Sin(x * 19 + t * 2.2) * (.6 + .4 * Math.Sin(x * 5 - t)) + .2 * Math.Sin(x * 47 - t * 3));
            }
            f.Bass = .4f;
            f.Level = .3f;
        }

        void DrawTiles()
        {
            var s = Store.Current;
            string k = s.Palette + s.Solid + s.C1 + s.C2 + s.C3 + s.ColorDir + s.WallPick;
            foreach (var pc in Palettes.Get(s)) k += pc.ToArgb();
            if (k == tileKey) return;
            tileKey = k;
            foreach (var p in tiles)
            {
                var c = s.Clone();
                c.Style = p.Key;
                c.Bars = p.Key == "ring" ? 40 : p.Key == "dots" ? 18 : 20;
                c.Glow = 0;
                c.Symmetric = false;
                c.HueDrift = false;
                c.Thickness = p.Key == "wave" || p.Key == "scope" ? .35 : .6;
                c.Peaks = p.Key == "bars";
                var f = new Frame();
                Sample(f, c.BandCount, 4.2);
                if (p.Key == "ring")
                    for (int i = 0; i < f.Bands.Length; i++) f.Bands[i] = Math.Min(1, f.Bands[i] * 1.7f);
                const int W = 204, H = 108;
                using (var q = new Surface(W, H))
                {
                    new Renderer().Draw(q, f, c, 1.8f, 0, false, false);
                    var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, q.Bits, W * H * 4, W * 4);
                    b.Freeze();
                    p.Value.Source = b;
                }
            }
        }

        // ---- Page builders ----
        void Page(Panel nav, Panel body, string name, string icon)
        {
            var p = new StackPanel { Visibility = Visibility.Collapsed };
            pages[name] = p;
            body.Children.Add(p);
            cur = p;
            var r = new RadioButton { Style = Ui.St("NavItem"), Content = name, Tag = icon, GroupName = "nav" };
            r.Checked += (o, e) =>
            {
                foreach (var q in pages) q.Value.Visibility = q.Key == name ? Visibility.Visible : Visibility.Collapsed;
                title.Text = name;
                scroll.ScrollToTop();
            };
            nav.Children.Add(r);
        }
        void Head(string t)
        {
            var h = Ui.Txt(t, 14.5, "Text", true);
            h.Margin = new Thickness(0, cur.Children.Count == 0 ? 6 : 24, 0, 8);
            cur.Children.Add(h);
        }

        FrameworkElement Row(string name, string desc, FrameworkElement control)
        {
            var g = new Grid { MinHeight = 52 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 9, 24, 9) };
            s.Children.Add(Ui.Txt(name, 14, "Text"));
            if (desc != null)
            {
                var d = Ui.Txt(desc, 12.5, "Sub");
                d.Margin = new Thickness(0, 2, 0, 0);
                s.Children.Add(d);
            }
            g.Children.Add(s);
            Grid.SetColumn(control, 1);
            control.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(control);
            AutomationProperties.SetName(control, name);
            var b = new Border { Child = g, BorderBrush = Ui.Br("Line"), BorderThickness = new Thickness(0, 0, 0, 1) };
            cur.Children.Add(b);
            return b;
        }
        FrameworkElement Toggle(string name, string desc, Func<Settings, bool> get, Action<Settings, bool> set)
        {
            return Row(name, desc, Ui.Switch(name, get, set, sync));
        }

        FrameworkElement Range(string name, string desc, double min, double max, double step, Func<Settings, double> get, Action<Settings, double> set,
            Func<double, string> fmt, bool log = false)
        {
            Func<double, double> to = v => log ? Math.Log(v) : v, from = v => log ? Math.Exp(v) : v;
            var sl = new Slider { Minimum = to(min), Maximum = to(max), Width = 220, SmallChange = (to(max) - to(min)) / 50,
                LargeChange = (to(max) - to(min)) / 10, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(sl, name);
            var v0 = new TextBlock { Width = 68, TextAlignment = TextAlignment.Right, Foreground = Ui.Br("Sub"), FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center };
            bool mute = false;
            sl.ValueChanged += (o, e) =>
            {
                double v = Math.Max(min, Math.Min(max, Math.Round(from(sl.Value) / step) * step));
                v0.Text = fmt(v);
                if (!mute) Store.Update(s => set(s, v));
            };
            sync.Add(() =>
            {
                double v = get(Store.Current);
                v0.Text = fmt(v);
                if (!sl.IsMouseCaptureWithin && Math.Abs(Math.Round(from(sl.Value) / step) * step - v) > step * .5)
                {
                    mute = true;
                    sl.Value = to(v);
                    mute = false;
                }
                v0.Text = fmt(v);
            });
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(sl);
            p.Children.Add(v0);
            return Row(name, desc, p);
        }
        static string Pct(double v)
        {
            return L.Pct(v);
        }

        FrameworkElement Seg(string name, string desc, string[] labels, string[] vals, Func<Settings, string> get, Action<Settings, string> set)
        {
            var g = new UniformGrid { Rows = 1 };
            string grp = "g" + name;
            for (int i = 0; i < vals.Length; i++)
            {
                string v = vals[i];
                var r = new RadioButton { Style = Ui.St("Seg"), Content = labels[i], GroupName = grp };
                r.Checked += (o, e) =>
                {
                    if (get(Store.Current) != v) Store.Update(s => set(s, v));
                };
                sync.Add(() => r.IsChecked = get(Store.Current) == v);
                g.Children.Add(r);
            }
            return Row(name, desc, new Border { Background = Ui.Br("Nav"), CornerRadius = new CornerRadius(8), Padding = new Thickness(3), Child = g });
        }

        ComboBox Combo(string name, string desc, Func<List<KeyValuePair<string, string>>> fill, Func<Settings, string> get, Action<Settings, string> set)
        {
            var c = new ComboBox { Width = 320 };
            bool mute = false;
            Action load = () =>
            {
                mute = true;
                c.Items.Clear();
                foreach (var k in fill())
                {
                    var it = new ComboBoxItem { Content = new TextBlock { Text = k.Value, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420 },
                        Tag = k.Key };
                    AutomationProperties.SetName(it, k.Value);
                    c.Items.Add(it);
                    if (k.Key == get(Store.Current)) c.SelectedItem = it;
                }
                if (c.SelectedItem == null && c.Items.Count > 0) c.SelectedIndex = 0;
                mute = false;
            };
            c.DropDownOpened += (o, e) => load();
            load();
            c.SelectionChanged += (o, e) =>
            {
                var it = c.SelectedItem as ComboBoxItem;
                if (!mute && it != null) Store.Update(s => set(s, (string)it.Tag));
            };
            sync.Add(() =>
            {
                var it = c.SelectedItem as ComboBoxItem;
                if (!c.IsDropDownOpen && it != null && (string)it.Tag != get(Store.Current)) load();
            });
            c.Tag = Row(name, desc, c);
            return c;
        }

        // ---- Appearance ----
        void Look()
        {
            Head(L.T("Stil", "Style"));
            var g = new UniformGrid { Columns = 6, Margin = new Thickness(-4, 0, -4, 0) };
            cur.Children.Add(g);
            foreach (var p in new[] { "bars|" + L.T("Çubuk", "Bars"), "mirror|" + L.T("Ayna", "Mirror"), "wave|" + L.T("Dalga", "Wave"),
                         "ring|" + L.T("Halka", "Ring"), "dots|" + L.T("Nokta", "Dots"), "scope|" + L.T("Osiloskop", "Scope") })
            {
                string id = p.Split('|')[0], nm = p.Split('|')[1];
                var im = new Image { Height = 46, Stretch = Stretch.Uniform };
                tiles.Add(new KeyValuePair<string, Image>(id, im));
                var s = new StackPanel();
                s.Children.Add(im);
                s.Children.Add(new TextBlock { Text = nm, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 1) });
                var r =
                    new RadioButton { Style = Ui.St("Tile"), Content = s, GroupName = "style", Padding = new Thickness(4, 8, 4, 6), Margin = new Thickness(4) };
                AutomationProperties.SetName(r, nm);
                r.Checked += (o, e) =>
                {
                    if (Store.Current.Style != id) Store.Update(q => q.Style = id);
                };
                sync.Add(() => r.IsChecked = Store.Current.Style == id);
                g.Children.Add(r);
            }
            Head(L.T("Renk", "Color"));
            var w = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 0, -4, 8) };
            cur.Children.Add(w);
            foreach (var p in Palettes.All)
            {
                string id = p.Id;
                var bar = new Border { Height = 22, CornerRadius = new CornerRadius(6) };
                var s = new StackPanel();
                s.Children.Add(bar);
                s.Children.Add(new TextBlock { Text = p.Name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
                var r =
                    new RadioButton { Style = Ui.St("Tile"), Content = s, GroupName = "pal", Padding = new Thickness(7, 7, 7, 6), Margin = new Thickness(4) };
                AutomationProperties.SetName(r, p.Name);
                r.Checked += (o, e) =>
                {
                    if (Store.Current.Palette != id) Store.Update(q => q.Palette = id);
                };
                sync.Add(() =>
                {
                    r.IsChecked = Store.Current.Palette == id;
                    var c = Palettes.Get(Store.Current, id);
                    string key = c[0].Name + c[1].Name + c[2].Name;
                    if ((string)bar.Tag != key)
                    {
                        bar.Tag = key;
                        bar.Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Ui.M(c[0]), 0),
                            new GradientStop(Ui.M(c[1]), .5), new GradientStop(Ui.M(c[2]), 1) },
                            0);
                    }
                });
                w.Children.Add(r);
            }
            // Colors taken from the wallpaper or the cover: a gradient of all of them, or just one
            Chips("wallpaper", L.T("Duvar kâğıdı renkleri", "Wallpaper colors"),
                L.T("Duvar kâğıdı değişince renkler de yenilenir.", "Colors update when the wallpaper changes."), Wallpaper.Palette, s => s.WallPick,
                (s, v) => s.WallPick = v);
            Chips("cover", L.T("Kapak renkleri", "Cover colors"),
                L.T("Her şarkıda o an çalanın kapağına göre değişir.", "Change with the cover of whatever is playing."), Cover.Palette, s => s.CoverPick,
                (s, v) => s.CoverPick = v);
            var wells = new StackPanel { Orientation = Orientation.Horizontal };
            wells.Children.Add(Well(L.T("Alt renk", "Bottom color"), s => s.C1, (s, v) => s.C1 = v));
            wells.Children.Add(Well(L.T("Orta renk", "Middle color"), s => s.C2, (s, v) => s.C2 = v));
            wells.Children.Add(Well(L.T("Üst renk", "Top color"), s => s.C3, (s, v) => s.C3 = v));
            var custom = Row(L.T("Özel renkler", "Custom colors"), L.T("Alttan üste doğru üç renk.", "Three colors, from bottom to top."), wells);
            sync.Add(() => custom.Visibility = Store.Current.Palette == "custom" ? Visibility.Visible : Visibility.Collapsed);
            var one = new StackPanel { Orientation = Orientation.Horizontal };
            one.Children.Add(Well(L.T("Tek renk", "Single color"), s => s.Solid, (s, v) => s.Solid = v));
            var solid = Row(L.T("Tek renk", "Single color"), L.T("Görselin tamamı bu renkte çizilir.", "The whole visualizer uses this color."), one);
            sync.Add(() => solid.Visibility = Store.Current.Palette == "single" ? Visibility.Visible : Visibility.Collapsed);
            var dir = Seg(L.T("Renk geçişi", "Gradient"), null, new[] { L.T("Yüksekliğe göre", "By height"), L.T("Soldan sağa", "Left to right") },
                new[] { "vertical", "horizontal" }, s => s.ColorDir, (s, v) => s.ColorDir = v);
            sync.Add(() => dir.Visibility = Store.Current.Palette == "single" || Store.Current.Palette == "wallpaper" && Store.Current.WallPick >= 0 ||
                                                    Store.Current.Palette == "cover" && Store.Current.CoverPick >= 0
                                                ? Visibility.Collapsed
                                                : Visibility.Visible);
            Toggle(L.T("Renk akışı", "Color drift"), L.T("Renkler zamanla yavaşça döner.", "Colors slowly shift over time."), s => s.HueDrift,
                (s, v) => s.HueDrift = v);
            Head(L.T("Biçim", "Shape"));
            Range(L.T("Çubuk sayısı", "Number of bars"), null, 12, 160, 2, s => s.Bars, (s, v) => s.Bars = (int)v, v => v.ToString("0"));
            Range(L.T("Kalınlık", "Thickness"), null, .1, 1, .01, s => s.Thickness, (s, v) => s.Thickness = v, Pct);
            Range(L.T("Parıltı", "Glow"), null, 0, 1, .01, s => s.Glow, (s, v) => s.Glow = v, Pct);
            Range(L.T("Opaklık", "Opacity"), null, .1, 1, .01, s => s.Opacity, (s, v) => s.Opacity = v, Pct);
            Toggle(L.T("Tepe noktaları", "Peak markers"), L.T("Her çubuğun ulaştığı son zirveyi gösterir.", "Marks the last high point of each bar."),
                s => s.Peaks, (s, v) => s.Peaks = v);
            Toggle(L.T("Simetrik", "Symmetric"), L.T("Baslar ortada, tizler iki kenarda.", "Bass in the center, treble at both edges."), s => s.Symmetric,
                (s, v) => s.Symmetric = v);
            Toggle(L.T("Ses yokken gizle", "Hide when silent"),
                L.T("Müzik durunca duvar kâğıdı boş kalır.", "Leaves the wallpaper clear when the music stops."), s => s.HideSilent,
                (s, v) => s.HideSilent = v);
        }

        void Chips(string id, string name, string desc, Func<int, DColor[]> colors, Func<Settings, int> get, Action<Settings, int> set)
        {
            var chips = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = -1; i < Wallpaper.Count; i++)
            {
                int k = i;
                string nm = k < 0 ? L.T("Geçiş", "Gradient") : L.T("Renk ", "Color ") + (k + 1);
                var sw = new Border { Width = k < 0 ? 46 : 26, Height = 26, CornerRadius = new CornerRadius(7) };
                var r = new RadioButton { Style = Ui.St("Tile"), Content = sw, GroupName = "chip" + id, Padding = new Thickness(2),
                    Margin = new Thickness(3, 0, 0, 0), ToolTip = nm };
                AutomationProperties.SetName(r, nm);
                r.Checked += (o, e) =>
                {
                    if (get(Store.Current) != k) Store.Update(q => set(q, k));
                };
                sync.Add(() =>
                {
                    r.IsChecked = get(Store.Current) == k;
                    var c = colors(k);
                    sw.Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Ui.M(c[0]), 0),
                        new GradientStop(Ui.M(c[1]), .5), new GradientStop(Ui.M(c[2]), 1) },
                        0);
                });
                chips.Children.Add(r);
            }
            var row = Row(name, desc, chips);
            sync.Add(() => row.Visibility = Store.Current.Palette == id ? Visibility.Visible : Visibility.Collapsed);
        }

        UIElement Well(string name, Func<Settings, string> get, Action<Settings, string> set)
        {
            var b = new Button { Style = Ui.St("Well"), Margin = new Thickness(8, 0, 0, 0), ToolTip = name };
            AutomationProperties.SetName(b, name);
            sync.Add(() => b.Background = new SolidColorBrush(Ui.M(Palettes.Hex(get(Store.Current), DColor.White))));
            b.Click += (o, e) =>
            {
                if (picker != null) picker.IsOpen = false;
                picker = new Popup { PlacementTarget = b, Placement = PlacementMode.Bottom, VerticalOffset = 6, HorizontalOffset = -150, StaysOpen = false,
                    AllowsTransparency = true,
                    Child = new ColorPicker(Palettes.Hex(get(Store.Current), DColor.White), c => Store.Update(s => set(s, Palettes.ToHex(c)))) };
                picker.IsOpen = true;
            };
            return b;
        }

        // ---- Position ----
        void Placement()
        {
            Toggle(L.T("Görselleştiriciyi göster", "Show visualizer"), null, s => s.Visible,
                (s, v) =>
                {
                    s.Visible = v;
                    if (!v) s.Drag = false;
                });
            Toggle(L.T("Sürükleme modu", "Drag mode"),
                L.T("Açıkken farenle taşıyıp boyutlandırırsın. Kapatınca yerine sabitlenir ve duvar kâğıdının parçası olur.",
                    "While on, move and resize it with the mouse. Turn it off to lock it in place as part of the wallpaper."),
                s => s.Drag,
                (s, v) =>
                {
                    s.Drag = v;
                    if (v) s.Visible = true;
                });
            Combo(L.T("Ekran", "Display"),
                L.T("Tek ekran kaldığında görselleştirici gizlenir, ekran geri gelince aynı yerde açılır.",
                    "Hides when only one display is connected and returns to the same spot when the display is back."),
                () =>
                {
                    var l = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(
                        "", L.T("Otomatik (ana ekran dışındaki)", "Automatic (not the main display)")) };
                    bool found = Store.Current.Monitor == "";
                    foreach (var m in MonitorItem.All())
                    {
                        if (m.Primary && m.Id != Store.Current.Monitor) continue;
                        l.Add(new KeyValuePair<string, string>(m.Id, m.Label));
                        if (m.Id == Store.Current.Monitor) found = true;
                    }
                    if (!found)
                        l.Add(new KeyValuePair<string, string>(Store.Current.Monitor, L.T("Seçili ekran (bağlı değil)", "Selected display (not connected)")));
                    return l;
                },
                s => s.Monitor, (s, v) => s.Monitor = v);
            var grid = new UniformGrid { Rows = 3, Columns = 3, Width = 96, Height = 60 };
            string[] nm = { L.T("Sol üst", "Top left"), L.T("Üst orta", "Top center"), L.T("Sağ üst", "Top right"), L.T("Sol orta", "Middle left"),
                L.T("Tam orta", "Center"), L.T("Sağ orta", "Middle right"), L.T("Sol alt", "Bottom left"), L.T("Alt orta", "Bottom center"),
                L.T("Sağ alt", "Bottom right") };
            for (int i = 0; i < 9; i++)
            {
                double ax = (i % 3) / 2.0, ay = (i / 3) / 2.0;
                var b = new Button { Style = Ui.St("Cell"), ToolTip = nm[i] };
                AutomationProperties.SetName(b, nm[i]);
                b.Click += (o, e) => Program.Engine.Place(ax, ay);
                grid.Children.Add(b);
            }
            Row(L.T("Hızlı yerleştir", "Quick placement"),
                L.T("Ekranın bir köşesine, kenarına ya da ortasına taşır.", "Moves it to a corner, an edge or the center."),
                new Border { Background = Ui.Br("Nav"), CornerRadius = new CornerRadius(8), Padding = new Thickness(5), Child = grid });
            Range(L.T("Genişlik", "Width"), null, 120, 2600, 10, s => s.CurW, (s, v) => s.CurW = v, v => v.ToString("0") + " px");
            Range(L.T("Yükseklik", "Height"), null, 60, 1400, 10, s => s.CurH, (s, v) => s.CurH = v, v => v.ToString("0") + " px");
        }

        // ---- Sound ----
        void Sound()
        {
            Combo(L.T("Dinlenecek uygulama", "App to listen to"),
                L.T("Bir uygulama seçersen görselleştirici yalnızca onun sesine tepki verir, örneğin tarayıcıdaki videolara vermez.",
                    "Pick an app and the visualizer reacts only to its sound, not to videos in your browser, for example."),
                () =>
                {
                    var l = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", L.T("Tüm sesler", "All sound")) };
                    string sel = Store.Current.App;
                    foreach (var a in Apps.Installed()) l.Add(new KeyValuePair<string, string>(a.Key, a.Name));
                    foreach (var a in Apps.WithSound())
                        if (!l.Exists(x => x.Key == a.Key)) l.Add(new KeyValuePair<string, string>(a.Key, a.Name));
                    if (!l.Exists(x => x.Key == sel)) l.Add(new KeyValuePair<string, string>(sel, Apps.NameOf(sel)));
                    return l;
                },
                s => s.App, (s, v) => s.App = v);
            var dev = Combo(L.T("Ses aygıtı", "Audio device"),
                L.T("Otomatik seçenek, hoparlör ve kulaklık arasında geçtiğinde seni izler.",
                    "Automatic follows you when you switch between speakers and headphones."),
                () =>
                {
                    var l = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(
                        "", L.T("Varsayılan çıkış (otomatik)", "Default output (automatic)")) };
                    bool found = Store.Current.Source == "";
                    foreach (var d in AudioDevices.List())
                    {
                        l.Add(new KeyValuePair<string, string>(d.Id, (d.Input ? L.T("Giriş: ", "Input: ") : L.T("Çıkış: ", "Output: ")) + d.Name));
                        if (d.Id == Store.Current.Source) found = true;
                    }
                    if (!found)
                        l.Add(new KeyValuePair<string, string>(Store.Current.Source, L.T("Seçili aygıt (bağlı değil)", "Selected device (not connected)")));
                    return l;
                },
                s => s.Source, (s, v) => s.Source = v);
            sync.Add(() => ((FrameworkElement)dev.Tag).Visibility = Store.Current.App == "" ? Visibility.Visible : Visibility.Collapsed);
            Range(L.T("Hassasiyet", "Sensitivity"), L.T("Çubukların sese ne kadar güçlü tepki vereceği.", "How strongly the bars react to sound."), 0, 1, .01,
                s => s.Sensitivity, (s, v) => s.Sensitivity = v, Pct);
            Toggle(L.T("Otomatik seviye", "Automatic level"),
                L.T("Kısık ve yüksek şarkılarda hareketi dengeler.", "Evens out movement between quiet and loud songs."), s => s.AutoGain,
                (s, v) => s.AutoGain = v);
            Range(L.T("Yumuşaklık", "Smoothness"), L.T("Düşükte keskin ve hızlı, yüksekte akıcı.", "Low is sharp and fast, high is fluid."), 0, 1, .01,
                s => s.Smooth, (s, v) => s.Smooth = v, Pct);
            Head(L.T("Frekans aralığı", "Frequency range"));
            Range(L.T("En pes", "Lowest"), null, 20, 400, 5, s => s.FreqLo, (s, v) => s.FreqLo = (int)v, v => v.ToString("0") + " Hz", true);
            Range(L.T("En tiz", "Highest"), null, 2000, 20000, 100, s => s.FreqHi, (s, v) => s.FreqHi = (int)v, v => (v / 1000).ToString("0.0") + " kHz", true);
            ResetSound();
        }

        // Restores the sound settings without touching the source; the same button undoes an accidental click.
        static string SoundKey(Settings s)
        {
            return s.Sensitivity.ToString("0.00") + s.Smooth.ToString("0.00") + s.AutoGain + s.FreqLo + "," + s.FreqHi;
        }
        static void CopySound(Settings from, Settings to)
        {
            to.Sensitivity = from.Sensitivity;
            to.Smooth = from.Smooth;
            to.AutoGain = from.AutoGain;
            to.FreqLo = from.FreqLo;
            to.FreqHi = from.FreqHi;
        }
        void ResetSound()
        {
            Settings before = null;
            var def = new Settings();
            var b = new Button { Style = Ui.St("Plain"), MinWidth = 110 };
            b.Click += (o, e) =>
            {
                if (before != null)
                {
                    var p = before;
                    before = null;
                    Store.Update(s => CopySound(p, s));
                }
                else
                {
                    before = Store.Current;
                    Store.Update(s => CopySound(def, s));
                }
            };
            sync.Add(() =>
            {
                bool isDef = SoundKey(Store.Current) == SoundKey(def);
                if (!isDef) before = null;
                b.Content = before != null ? L.T("Geri al", "Undo") : L.T("Sıfırla", "Reset");
                b.IsEnabled = !isDef || before != null;
                AutomationProperties.SetName(b, before != null ? L.T("Geri al", "Undo") : L.T("Ses ayarlarını sıfırla", "Reset sound settings"));
            });
            Row(L.T("Ses ayarlarını sıfırla", "Reset sound settings"),
                L.T("Hassasiyet, otomatik seviye, yumuşaklık ve frekans aralığı varsayılana döner. Ses kaynağı değişmez.",
                    "Restores sensitivity, automatic level, smoothness and frequency range. The audio source stays the same."),
                b);
        }

        // ---- General ----
        void General()
        {
            Seg(L.T("Dil", "Language"), null, new[] { L.T("Otomatik", "Automatic"), "Türkçe", "English" }, new[] { "", "tr", "en" }, s => s.Lang,
                (s, v) => s.Lang = v);
            var st = new CheckBox { Style = Ui.St("Switch"), IsChecked = Program.Startup };
            RoutedEventHandler sh = (o, e) =>
            {
                try
                {
                    if (Program.Startup != (st.IsChecked == true)) Program.Startup = st.IsChecked == true;
                }
                catch (Exception ex)
                {
                    Program.Log(ex);
                }
            };
            st.Checked += sh;
            st.Unchecked += sh;
            Row(L.T("Windows ile başlat", "Start with Windows"), null, st);
            var gh = new Button { Style = Ui.St("Plain"), Content = "GitHub" };
            AutomationProperties.SetName(gh, "GitHub");
            gh.Click += (o, e) =>
            {
                try
                {
                    System.Diagnostics.Process.Start(Program.Url);
                }
                catch (Exception ex)
                {
                    Program.Log(ex);
                }
            };
            Row(L.T("Sürüm ", "Version ") + Program.Version, L.T("Açık kaynaklı, MIT lisanslı.", "Open source under the MIT license."), gh);
        }

        // ---- Performance ----
        TextBlock Perf()
        {
            var m = Program.Engine.Target;
            Seg(L.T("Kare hızı", "Frame rate"), null,
                new[] { "30", "60", m == null ? L.T("Ekran hızı", "Display rate") : L.T("Ekran hızı (", "Display rate (") + m.Hz + ")" },
                new[] { "30", "60", "0" }, s => s.Fps.ToString(), (s, v) => s.Fps = int.Parse(v));
            Head(L.T("Şu durumlarda duraklat", "Pause when"));
            Toggle(L.T("Üstüne pencere açılınca", "Covered by a window"),
                L.T("Görselleştiricinin önü kapandığında ses dinleme ve çizim durur.", "Stops listening and drawing while something is in front of it."),
                s => s.PauseCovered, (s, v) => s.PauseCovered = v);
            var lim = Range(L.T("Ne kadarı kapanınca", "How much is covered"), null, .05, 1, .05, s => s.CoverLimit, (s, v) => s.CoverLimit = v, Pct);
            sync.Add(() => lim.Visibility = Store.Current.PauseCovered ? Visibility.Visible : Visibility.Collapsed);
            Toggle(L.T("Tam ekran uygulama ya da oyun", "Full-screen app or game"), L.T("Hangi ekranda açıldığı fark etmez.", "On any display."),
                s => s.PauseFullscreen, (s, v) => s.PauseFullscreen = v);
            Toggle(L.T("Oturum kilitliyken", "Session is locked"),
                L.T("Ekran kapandığında her zaman duraklar.", "It always pauses when the display turns off."), s => s.PauseLocked, (s, v) => s.PauseLocked = v);
            Head(L.T("Pil", "Battery"));
            Seg(L.T("Pilde çalışırken", "On battery power"), null, new[] { "Normal", L.T("30 kare", "30 fps"), L.T("Duraklat", "Pause") },
                new[] { "run", "slow", "pause" }, s => s.Battery, (s, v) => s.Battery = v);
            Toggle(L.T("Pil tasarrufunda duraklat", "Pause in battery saver"), null, s => s.PauseSaver, (s, v) => s.PauseSaver = v);
            var c = Ui.Txt("", 12.5, "Sub");
            c.Margin = new Thickness(0, 18, 0, 0);
            cur.Children.Add(c);
            return c;
        }
    }

    sealed class ColorPicker : Border
    {
        double h, s, v;
        readonly Action<DColor> changed;
        readonly Border sv, hue, svDot, hueDot;
        readonly Canvas svC, hueC;
        readonly TextBox hex;
        const double W = 220, H = 140;
        bool mute;
        public ColorPicker(DColor c, Action<DColor> onChange)
        {
            changed = onChange;
            Palettes.ToHsv(c, out h, out s, out v);
            Background = Ui.Br("Raised");
            CornerRadius = new CornerRadius(12);
            Padding = new Thickness(12);
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x43, 0x46, 0x4C));
            BorderThickness = new Thickness(1);
            var p = new StackPanel { Width = W };
            Child = p;
            TextElement.SetFontFamily(this, (FontFamily)Ui.Res("Font"));
            sv = new Border { Width = W, Height = H, CornerRadius = new CornerRadius(8) };
            var white =
                new Border { CornerRadius = new CornerRadius(8), Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) };
            var black = new Border { CornerRadius = new CornerRadius(8), Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) };
            svDot = Dot();
            svC = new Canvas { Background = Brushes.Transparent, Cursor = Cursors.Cross };
            svC.Children.Add(svDot);
            var g = new Grid { Width = W, Height = H };
            g.Children.Add(sv);
            g.Children.Add(white);
            g.Children.Add(black);
            g.Children.Add(svC);
            p.Children.Add(g);
            var stops = new GradientStopCollection();
            for (int i = 0; i <= 6; i++) stops.Add(new GradientStop(Ui.M(Palettes.FromHsv(i * 60, 1, 1)), i / 6.0));
            hue = new Border { Height = 14, CornerRadius = new CornerRadius(7), Background = new LinearGradientBrush(stops, 0) };
            hueDot = Dot();
            hueC = new Canvas { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            hueC.Children.Add(hueDot);
            var g2 = new Grid { Width = W, Height = 14, Margin = new Thickness(0, 12, 0, 12) };
            g2.Children.Add(hue);
            g2.Children.Add(hueC);
            p.Children.Add(g2);
            hex = new TextBox();
            AutomationProperties.SetName(hex, L.T("Renk kodu", "Color code"));
            p.Children.Add(hex);
            // Ready-made colors from the wallpaper
            var row = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 10, -3, 0) };
            Wallpaper.Poll();
            foreach (var wc in Wallpaper.Colors)
            {
                var pick = wc;
                var b = new Button { Style = Ui.St("Well"), Width = double.NaN, Height = 24, Margin = new Thickness(3, 0, 3, 0),
                    Background = new SolidColorBrush(Ui.M(wc)), ToolTip = L.T("Duvar kâğıdından", "From wallpaper") };
                AutomationProperties.SetName(b, L.T("Duvar kâğıdından ", "From wallpaper ") + Palettes.ToHex(wc));
                b.Click += (o, e) =>
                {
                    Palettes.ToHsv(pick, out h, out s, out v);
                    Place(true);
                    changed(pick);
                };
                row.Children.Add(b);
            }
            p.Children.Add(row);

            hex.TextChanged += (o, e) =>
            {
                if (mute) return;
                var t = hex.Text.Trim().TrimStart('#');
                if (t.Length != 6) return;
                var a = Palettes.Hex(t, DColor.Empty);
                if (a.IsEmpty) return;
                Palettes.ToHsv(a, out h, out s, out v);
                Place(false);
                changed(a);
            };
            Drag(svC, q =>
            {
                s = Cl(q.X / W);
                v = 1 - Cl(q.Y / H);
            });
            Drag(hueC, q => h = Cl(q.X / W) * 359.9);
            Place(true);
        }
        static double Cl(double x)
        {
            return Math.Max(0, Math.Min(1, x));
        }
        static Border Dot()
        {
            return new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderBrush = Brushes.White, BorderThickness = new Thickness(2.5),
                IsHitTestVisible = false, Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = .6 } };
        }
        void Drag(Canvas c, Action<Point> set)
        {
            Action<MouseEventArgs> go = e =>
            {
                set(e.GetPosition(c));
                Place(true);
                changed(Palettes.FromHsv(h, s, v));
            };
            c.MouseLeftButtonDown += (o, e) =>
            {
                c.CaptureMouse();
                go(e);
                e.Handled = true;
            };
            c.MouseMove += (o, e) =>
            {
                if (c.IsMouseCaptured) go(e);
            };
            c.MouseLeftButtonUp += (o, e) => c.ReleaseMouseCapture();
        }
        void Place(bool text)
        {
            sv.Background = new SolidColorBrush(Ui.M(Palettes.FromHsv(h, 1, 1)));
            var c = Palettes.FromHsv(h, s, v);
            svDot.Background = new SolidColorBrush(Ui.M(c));
            hueDot.Background = sv.Background;
            Canvas.SetLeft(svDot, s * W - 8);
            Canvas.SetTop(svDot, (1 - v) * H - 8);
            Canvas.SetLeft(hueDot, h / 360 * W - 8);
            Canvas.SetTop(hueDot, -1);
            if (text)
            {
                mute = true;
                hex.Text = Palettes.ToHex(c);
                mute = false;
            }
        }
    }
}
