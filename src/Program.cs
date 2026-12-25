using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Tini")]
[assembly: AssemblyProduct("Tini")]
[assembly: AssemblyDescription("Desktop audio visualizer for your second monitor")]
[assembly: AssemblyCompany("Tini")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Tini
{
    static class Program
    {
        public static readonly uint Pid = (uint)Process.GetCurrentProcess().Id;
        public static Engine Engine;
        public static Application App;
        static Tray tray;
        static MenuWindow menu;
        static SettingsWindow win;
        public const string Url = "https://github.com/eymenyilmazturk/tini";
        public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
        static readonly string Exe = Assembly.GetExecutingAssembly().Location;

        static string lastLog;
        public static void Log(Exception ex)
        {
            if (ex.Message == lastLog) return;
            lastLog = ex.Message;
            try
            {
                File.AppendAllText(Path.Combine(Store.Dir, "error.log"), DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (o, e) => Log(e.ExceptionObject as Exception ?? new Exception("?"));
            bool first;
            var mutex = new Mutex(true, "Tini.SingleInstance", out first);
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Tini.ShowSettings");
            var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "Tini.Quit");
            if (Array.IndexOf(args, "--quit") >= 0)
            {
                // used by the installer
                if (!first)
                {
                    quit.Set();
                    try
                    {
                        mutex.WaitOne(8000);
                    }
                    catch (AbandonedMutexException) { }
                }
                return;
            }
            if (!first)
            {
                // already running: show the settings of the running one
                show.Set();
                return;
            }

            Store.Load();
            App = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            App.DispatcherUnhandledException += (o, e) =>
            {
                Log(e.Exception);
                e.Handled = true;
            };
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                App.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
            ApplyAccent();
            ApplyLanguage();
            Store.Changed += () => App.Dispatcher.BeginInvoke((Action)(() =>
            {
                ApplyAccent();
                ApplyLanguage();
            }));

            Engine = new Engine();
            tray = new Tray();
            Engine.MenuRequested += p => App.Dispatcher.BeginInvoke((Action)(() => ShowMenu(p)));
            SystemEvents.SessionSwitch += (o, e) =>
            {
                if (e.Reason == SessionSwitchReason.SessionLock)
                    Engine.Locked = true;
                else if (e.Reason == SessionSwitchReason.SessionUnlock)
                    Engine.Locked = false;
                Engine.Wake();
            };
            SystemEvents.PowerModeChanged += (o, e) => Engine.Wake();
            ThreadPool.RegisterWaitForSingleObject(show, (o, t) => App.Dispatcher.BeginInvoke((Action)ShowSettings), null, -1, false);
            ThreadPool.RegisterWaitForSingleObject(quit, (o, t) => App.Dispatcher.BeginInvoke((Action)Exit), null, -1, false);
            if (Startup) Startup = true; // if the exe has moved, update the registered path
            if (Store.FirstRun || Array.IndexOf(args, "--settings") >= 0) ShowSettings();
            App.Run();
            mutex.ReleaseMutex();
        }

        static void ApplyAccent()
        {
            var s = Store.Current;
            var c = Palettes.Get(s)[1];
            double h, sa, v;
            Palettes.ToHsv(c, out h, out sa, out v);
            if (v < .75) c = Palettes.FromHsv(h, sa, .75);
            var b = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B));
            b.Freeze();
            App.Resources["Accent"] = b;
        }

        public static void ShowMenu(POINT p)
        {
            if (menu == null) menu = new MenuWindow();
            menu.Open(p);
        }
        static string lang;
        // When the language changes, open windows are rebuilt in the same place and on the same page.
        static void ApplyLanguage()
        {
            string now = L.Culture.Name;
            if (now == lang) return;
            bool started = lang != null;
            lang = now;
            Thread.CurrentThread.CurrentCulture = L.Culture;
            if (!started) return;
            if (menu != null)
            {
                menu.Close();
                menu = null;
            }
            if (win == null) return;
            var old = win;
            var state = old.WindowState;
            RECT r;
            if (state != WindowState.Normal) old.WindowState = WindowState.Normal;
            N.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(old).Handle, out r);
            win = NewSettings(old.PageIndex, r);
            win.Show();
            win.WindowState = state;
            old.Close();
            win.Live();
            win.Activate();
        }
        static SettingsWindow NewSettings(int page, RECT? at)
        {
            var w = new SettingsWindow(page, at);
            w.Closed += (o, e) =>
            {
                if (win == w) win = null;
            };
            return w;
        }
        public static void ShowSettings()
        {
            if (win == null) win = NewSettings(0, null);
            win.Show();
            if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
            win.Activate();
        }
        public static void Exit()
        {
            tray.Dispose();
            Engine.Stop();
            Store.Save();
            App.Shutdown();
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool Startup
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Tini") != null;
            }
            set {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value)
                        k.SetValue("Tini", "\"" + Exe + "\"");
                    else
                        k.DeleteValue("Tini", false);
                }
            }
        }

        public static string StatusText()
        {
            var m = Engine.Target;
            string on = m == null ? "" : L.T("Ekran ", "Display ") + m.Number;
            switch (Engine.Status)
            {
            case State.NoMonitor:
                return L.T("İkinci ekran bekleniyor", "Waiting for a second display");
            case State.TargetMissing:
                return L.T("Seçili ekran bağlı değil", "Selected display not connected");
            case State.Hidden:
                return L.T("Gizli", "Hidden");
            case State.Editing:
                return L.T("Konum ayarlanıyor", "Adjusting position");
            case State.Covered:
                return L.T("Duraklatıldı, üstü kapalı", "Paused, covered");
            case State.Fullscreen:
                return L.T("Duraklatıldı, tam ekran", "Paused, full screen");
            case State.Battery:
                return L.T("Duraklatıldı, pilde", "Paused, on battery");
            case State.Saver:
                return L.T("Duraklatıldı, pil tasarrufu", "Paused, battery saver");
            case State.Locked:
                return L.T("Duraklatıldı, ekran kapalı", "Paused, display off");
            case State.AudioError:
                return L.T("Ses aygıtı açılamadı", "Could not open audio device");
            case State.Silent:
                if (Store.Current.App != "")
                    return on + ", " + Apps.NameOf(Store.Current.App) + (Engine.AppMissing ? L.T(" kapalı", " is closed") : L.T(" bekleniyor", " is quiet"));
                return on + L.T(", ses bekleniyor", ", waiting for sound");
            case State.Running:
                return on + L.T(", çalışıyor", ", running");
            default:
                return L.T("Başlıyor", "Starting");
            }
        }
    }

    // Three bars, with a peak dot about to fall on the last one.
    // A lowercase "t" whose crossbar is a sound wave.
    static class Logo
    {
        public static void Draw(Graphics g, float size, Color stem, Color wave)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float u = size / 44, w = 6.8f * u;
            using (var p = new Pen(stem, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) using (
                var path = new GraphicsPath())
            {
                path.AddLine(16 * u, 4 * u, 16 * u, 33 * u);
                path.AddBezier(16 * u, 33 * u, 16 * u, 37.7f * u, 18.3f * u, 40 * u, 23 * u, 40 * u);
                path.AddLine(23 * u, 40 * u, 25.5f * u, 40 * u);
                g.DrawPath(p, path);
            }
            using (var p = new Pen(wave, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(p, 4.5f * u, 15.5f * u, 4.5f * u, 19.5f * u);
                g.DrawLine(p, 27.5f * u, 12 * u, 27.5f * u, 23 * u);
                g.DrawLine(p, 39 * u, 16.5f * u, 39 * u, 18.5f * u);
            }
        }
        public static Bitmap Render(int px, Color bars, Color dot)
        {
            var b = new Bitmap(px, px);
            using (var g = Graphics.FromImage(b)) Draw(g, px, bars, dot);
            return b;
        }
    }

    sealed class Tray : IDisposable
    {
        readonly WF.NotifyIcon ni = new WF.NotifyIcon();
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        IntPtr handle;
        string key = "";
        public Tray()
        {
            Refresh();
            ni.Visible = true;
            ni.MouseUp += (o, e) =>
            {
                if (e.Button == WF.MouseButtons.Right)
                {
                    POINT p;
                    N.GetCursorPos(out p);
                    Program.ShowMenu(p);
                }
            };
            ni.MouseDoubleClick += (o, e) =>
            {
                if (e.Button == WF.MouseButtons.Left) Program.ShowSettings();
            };
            tick.Tick += (o, e) => Refresh();
            tick.Start();
            Store.Changed += () => Program.App.Dispatcher.BeginInvoke((Action)Refresh);
        }
        void Refresh()
        {
            if (Store.Current.Palette == "wallpaper")
                Wallpaper.Poll();
            else if (Store.Current.Palette == "cover")
                Cover.Poll();
            if (Program.Engine != null)
            {
                string t = "Tini: " + Program.StatusText();
                if (ni.Text != t) ni.Text = t;
            }
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            bool light = v is int && (int)v == 1;
            var dot = Palettes.Get(Store.Current)[1];
            int px = Math.Max(16, WF.SystemInformation.SmallIconSize.Width);
            string k = light + "|" + dot.ToArgb() + "|" + px;
            if (k == key) return;
            key = k;
            using (var b = Logo.Render(px, light ? Color.FromArgb(32, 33, 36) : Color.White, dot))
            {
                IntPtr h = b.GetHicon(), old = handle;
                ni.Icon = Icon.FromHandle(h);
                handle = h;
                if (old != IntPtr.Zero) N.DestroyIcon(old);
            }
        }
        public void Dispose()
        {
            tick.Stop();
            ni.Visible = false;
            ni.Dispose();
            if (handle != IntPtr.Zero) N.DestroyIcon(handle);
        }
    }
}
