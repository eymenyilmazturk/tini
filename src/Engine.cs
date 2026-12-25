using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tini
{
    enum State
    {
        Starting,
        NoMonitor,
        TargetMissing,
        Hidden,
        Editing,
        Covered,
        Fullscreen,
        Battery,
        Saver,
        Locked,
        AudioError,
        Silent,
        Running
    }

    // The desktop window, the pause rules and the draw loop. Everything lives on one background thread.
    sealed class Engine
    {
        public volatile bool Locked, PreviewWanted;
        public volatile State Status = State.Starting;
        public volatile MonitorItem Target;
        public readonly Frame Shared = new Frame();
        public event Action<POINT> MenuRequested;
        public double CpuMs; // average draw time of recent frames

        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Capture cap = new Capture();
        readonly Analyzer an = new Analyzer();
        readonly Renderer rd = new Renderer();
        readonly Frame shown = new Frame();
        readonly Thread thread;
        readonly WndProc proc;
        volatile bool quit, displayOff;
        IntPtr ctl, hwnd, parent, after;
        bool editWin;
        Surface sf;
        RECT rect;
        uint taskbarCreated;
        double refreshUntil;
        bool covered;

        public Engine()
        {
            proc = Proc;
            Store.Changed += delegate
            {
                wake.Set();
            };
            thread = new Thread(Run) { IsBackground = true, Name = "Render" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        public void Wake()
        {
            wake.Set();
        }
        public void Stop()
        {
            quit = true;
            wake.Set();
            thread.Join(1500);
            cap.Quit();
        }
        public string AudioError { get { return cap.Error; } }
        public bool AppMissing { get { return cap.AppMissing; } }

        static double Now { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }

        void Run()
        {
            while (!quit) try
                {
                    Loop();
                }
                catch (Exception ex)
                {
                    Program.Log(ex);
                    Kill();
                    if (!quit) Thread.Sleep(1000);
                }
        }

        void Loop()
        {
            if (ctl == IntPtr.Zero)
            {
                var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf(typeof(WNDCLASSEX)), proc = Marshal.GetFunctionPointerForDelegate(proc),
                    hInst = N.GetModuleHandle(null), name = "TiniWidget" };
                N.RegisterClassEx(ref wc);
                taskbarCreated = N.RegisterWindowMessage("TaskbarCreated");
                ctl = N.CreateWindowEx(0x80, "TiniWidget", "TiniControl", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInst, IntPtr.Zero);
                var g = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
                N.RegisterPowerSettingNotification(ctl, ref g, 0);
            }
            IntPtr timer = N.NewTimer();
            var handles = new[] { wake.SafeWaitHandle.DangerousGetHandle(), cap.Sound.SafeWaitHandle.DangerousGetHandle(), timer };
            double last = Now, gov = 0, next = last, silentSince = last, t0 = last;
            int drawnVer = -1, calm = 0;
            float gate = 1, alpha = 0;
            byte drawnAlpha = 0;
            State why = State.Running;
            RefreshMonitor();
            while (!quit)
            {
                MSG m;
                while (N.PeekMessage(out m, IntPtr.Zero, 0, 0, 1))
                {
                    N.TranslateMessage(ref m);
                    N.DispatchMessage(ref m);
                }
                // Mouse and settings changes wake the loop often; don't redraw before the next frame is due.
                double left = next - Now;
                if (left > .0006 && left < .2)
                {
                    N.Arm(timer, left * 1000);
                    N.MsgWaitForMultipleObjectsEx(3, handles, 100, 0x4FF, 4);
                    continue;
                }
                var s = Store.Current;
                double now = Now;
                float dt = (float)Math.Min(.1, Math.Max(.001, now - last));
                last = now;
                int ver = Store.Version;
                bool changed = ver != drawnVer;
                if (changed || now - gov > .25 || now < refreshUntil && now - gov > .1)
                {
                    gov = now;
                    if (s.Monitor != monitorWant || now < refreshUntil || N.GetSystemMetricsMonitors() != monitorCount) RefreshMonitor();
                    Attach(s);
                    why = Reason(s);
                }
                bool edit = s.Drag && hwnd != IntPtr.Zero, paused = !edit && why < State.Silent && why != State.AudioError, preview = PreviewWanted;
                gate = Math.Max(0, Math.Min(1, gate + (paused ? -dt : dt) / .25f));
                bool live = hwnd != IntPtr.Zero && !paused || preview;
                cap.SetActive(live);
                an.Update(cap, s, dt, !live);
                if (preview) lock (Shared) Shared.CopyFrom(an.Out);

                bool settled = an.Settled;
                if (!settled) silentSince = now;
                Status = edit ? State.Editing : paused ? why : cap.Error != null ? State.AudioError : settled && cap.Silent ? State.Silent : State.Running;

                bool still = settled || gate <= 0;
                if (hwnd != IntPtr.Zero)
                {
                    bool hide = !edit && s.HideSilent && (paused && still || now - silentSince > 1.5);
                    float at = hide ? 0 : 1;
                    alpha += Math.Sign(at - alpha) * Math.Min(Math.Abs(at - alpha), dt / (hide ? .6f : .18f));
                    byte ab = (byte)Math.Round(alpha * (edit ? 1 : s.Opacity) * 255);
                    calm = still ? calm + 1 : 0;
                    if (editWin && grip != 0 && (grab.L != rect.L || grab.T != rect.T || grab.R != rect.R || grab.B != rect.B))
                    {
                        rect = grab;
                        fresh = true;
                    }
                    if (changed || fresh || calm < 3 || ab != drawnAlpha)
                    {
                        shown.CopyFrom(an.Out);
                        if (gate < 1)
                        {
                            for (int i = 0; i < shown.Bands.Length; i++)
                            {
                                shown.Bands[i] *= gate;
                                shown.Peaks[i] *= gate;
                            }
                            for (int i = 0; i < 256; i++) shown.Wave[i] *= gate;
                            shown.Bass *= gate;
                        }
                        double d0 = Now;
                        Render(s, edit, now - t0, ab);
                        CpuMs += ((Now - d0) * 1000 - CpuMs) * .05;
                        drawnVer = ver;
                        drawnAlpha = ab;
                        fresh = false;
                    }
                }
                else
                {
                    drawnVer = ver;
                    alpha = 0;
                    calm = 0;
                }

                bool idle =
                    still && calm >= 3 && !(preview && !settled) && (hwnd == IntPtr.Zero || alpha == 0 || alpha == 1) || hwnd == IntPtr.Zero && !preview;
                uint ms;
                if (idle && Store.Version == drawnVer)
                {
                    ms = hwnd == IntPtr.Zero && !preview ? 1000u : 250u;
                    N.Arm(timer, 5000);
                    next = Now;
                }
                else
                {
                    int fps = s.Fps == 0 ? (Target != null ? Target.Hz : 60) : s.Fps;
                    if (s.Battery == "slow" && onBattery && !edit) fps = Math.Min(fps, 30);
                    next = Math.Max(next + 1.0 / fps, Now - .02);
                    double wait = (next - Now) * 1000;
                    N.Arm(timer, wait);
                    ms = 100;
                }
                if (edit && ms > 33 && idle) ms = 100;
                N.MsgWaitForMultipleObjectsEx(3, handles, ms, 0x4FF, 4);
            }
            Kill();
            N.CloseHandle(timer);
        }

        // ---- Monitor ----
        int monitorCount;
        string monitorWant;
        bool fresh, onBattery;
        void RefreshMonitor()
        {
            var all = MonitorItem.All();
            monitorCount = all.Count;
            string want = monitorWant = Store.Current.Monitor;
            MonitorItem t = null;
            if (all.Count > 1) // never shown when only one display is left
                foreach (var m in all)
                    if (want == "" ? !m.Primary : m.Id == want)
                    {
                        t = m;
                        break;
                    }
            Target = t;
        }

        RECT Want(Settings s, MonitorItem m)
        {
            int w = (int)Math.Min(m.Bounds.W, Math.Round(s.CurW * m.Scale)), h = (int)Math.Min(m.Bounds.H, Math.Round(s.CurH * m.Scale));
            int x = (int)Math.Round(m.Bounds.L + s.X * m.Bounds.W - w / 2.0), y = (int)Math.Round(m.Bounds.T + s.Y * m.Bounds.H - h / 2.0);
            x = Math.Max(m.Bounds.L, Math.Min(m.Bounds.R - w, x));
            y = Math.Max(m.Bounds.T, Math.Min(m.Bounds.B - h, y));
            return new RECT { L = x, T = y, R = x + w, B = y + h };
        }

        // Snaps to one of nine spots on the display (ax, ay: 0, .5, 1)
        public void Place(double ax, double ay)
        {
            var m = Target;
            if (m == null) return;
            Store.Update(s =>
            {
                double w = Math.Min(m.Bounds.W, s.CurW * m.Scale), h = Math.Min(m.Bounds.H, s.CurH * m.Scale), g = 16 * m.Scale;
                double x = m.Work.L + g + w / 2 + ax * (m.Work.W - 2 * g - w), y = m.Work.T + g + h / 2 + ay * (m.Work.H - 2 * g - h);
                s.X = (x - m.Bounds.L) / m.Bounds.W;
                s.Y = (y - m.Bounds.T) / m.Bounds.H;
            });
        }

        // ---- Window ----
        void Kill()
        {
            grip = 0;
            if (gpu != null)
            {
                gpu.Dispose();
                gpu = null;
            }
            if (hwnd != IntPtr.Zero)
            {
                var h = hwnd;
                hwnd = IntPtr.Zero;
                N.DestroyWindow(h);
            }
            if (sf != null)
            {
                sf.Dispose();
                sf = null;
            }
        }

        static bool FindDesktop(out IntPtr parent, out IntPtr after, out bool modern)
        {
            modern = false;
            parent = after = IntPtr.Zero;
            IntPtr pm = N.FindWindow("Progman", null);
            if (pm == IntPtr.Zero) return false;
            IntPtr dv = N.FindWindowEx(pm, IntPtr.Zero, "SHELLDLL_DefView", null);
            bool split = (N.GetWindowLong(pm, -20) & 0x200000) != 0;
            if (split && dv == IntPtr.Zero) return false; // Explorer is still starting, try again shortly
            if (split)
            {
                // Windows 11 24H2 and later: the wallpaper stays inside the icon layer until asked. 0x052C moves it to a separate WorkerW, and we slip in between.
                if (N.FindWindowEx(pm, IntPtr.Zero, "WorkerW", null) == IntPtr.Zero)
                {
                    IntPtr q;
                    N.SendMessageTimeout(pm, 0x052C, (IntPtr)0xD, (IntPtr)1, 0, 1000, out q);
                    for (int i = 0; i < 20 && N.FindWindowEx(pm, IntPtr.Zero, "WorkerW", null) == IntPtr.Zero; i++) Thread.Sleep(25);
                }
                parent = pm;
                after = dv;
                modern = true;
                return true;
            }
            IntPtr res;
            N.SendMessageTimeout(pm, 0x052C, (IntPtr)0xD, (IntPtr)1, 0, 1000, out res); // older layout: the WorkerW under the icons
            IntPtr worker = IntPtr.Zero;
            N.EnumWindows(
                (h, l) =>
                {
                    if (N.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    {
                        var w = N.FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                        if (w != IntPtr.Zero) worker = w;
                    }
                    return true;
                },
                IntPtr.Zero);
            parent = worker != IntPtr.Zero ? worker : pm;
            return true;
        }

        void Attach(Settings s)
        {
            var mon = Target;
            if (mon == null || !s.Visible && !s.Drag)
            {
                if (hwnd != IntPtr.Zero) Kill();
                return;
            }
            if (hwnd != IntPtr.Zero && (!N.IsWindow(hwnd) || editWin != s.Drag)) Kill(); // if Explorer restarted, our window went with it
            var r = editWin && grip != 0 ? rect : Want(s, mon);                          // while dragging, the mouse decides the position
            if (hwnd == IntPtr.Zero)
            {
                editWin = s.Drag;
                modern = false;
                IntPtr inst = N.GetModuleHandle(null);
                if (editWin)
                    hwnd = N.CreateWindowEx(0x08080088, "TiniWidget", "Tini", 0x80000000, r.L, r.T, r.W, r.H, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
                else
                {
                    if (!FindDesktop(out parent, out after, out modern)) return;
                    // A layer under the icons that ignores the mouse, so it behaves like part of the wallpaper.
                    var p = new POINT(r.L, r.T);
                    N.ScreenToClient(parent, ref p);
                    hwnd = N.CreateWindowEx(
                        modern ? 0x082000A0 : 0x080800A0, "TiniWidget", "Tini", 0x40000000, p.X, p.Y, r.W, r.H, parent, IntPtr.Zero, inst, IntPtr.Zero);
                }
                if (hwnd == IntPtr.Zero)
                {
                    Program.Log(new Exception("CreateWindowEx: " + Marshal.GetLastWin32Error()));
                    return;
                }
                rect = r;
                Position();
                fresh = true;
                firstShow = true;
            }
            else if (r.L != rect.L || r.T != rect.T || r.R != rect.R || r.B != rect.B)
            {
                rect = r;
                if (!editWin) Position();
                fresh = true;
            }
            else if (modern && N.FindWindowEx(parent, IntPtr.Zero, "WorkerW", null) == IntPtr.Zero)
            {
                // the wallpaper layer has merged back
                if (Now - splitAt > 5)
                {
                    splitAt = Now;
                    FindDesktop(out parent, out after, out modern);
                    Position();
                }
            }
            else if (!editWin && after != IntPtr.Zero && N.GetWindow(after, 2) != hwnd)
                Position(); // fix the layer order if it was disturbed
        }
        double splitAt;
        bool firstShow, modern;
        int lastErr;
        Presenter gpu;

        void Position()
        {
            var p = new POINT(rect.L, rect.T);
            if (!editWin) N.ScreenToClient(parent, ref p);
            N.SetWindowPos(hwnd, editWin ? (IntPtr)(-1) : after, p.X, p.Y, rect.W, rect.H, 0x0010);
        }

        void Render(Settings s, bool edit, double time, byte alpha)
        {
            if (sf == null || sf.W != rect.W || sf.H != rect.H)
            {
                if (sf != null) sf.Dispose();
                sf = new Surface(rect.W, rect.H);
            }
            var mon = Target;
            float sc = mon == null ? 1 : (float)mon.Scale;
            rd.Draw(sf, shown, s, sc, time, edit, edit && snapped);
            if (modern)
            {
                if (alpha < 255) sf.Fade(alpha);
                if (gpu != null && (gpu.W != sf.W || gpu.H != sf.H))
                {
                    gpu.Dispose();
                    gpu = null;
                }
                if (gpu == null) gpu = new Presenter(hwnd, sf.W, sf.H);
                if (!gpu.Show(sf))
                {
                    // the graphics card was reset; rebuilt from scratch on the next round
                    Kill();
                    return;
                }
                if (firstShow)
                {
                    firstShow = false;
                    N.ShowWindow(hwnd, 8);
                }
                return;
            }
            var size = new SIZE { W = sf.W, H = sf.H };
            var zero = new POINT(0, 0);
            var b = new BLEND { Alpha = alpha, Format = 1 };
            var at = new POINT(rect.L, rect.T);
            // For a top-level window, position, size and picture change in one step; otherwise resizing flickers.
            if (!(editWin ? N.UpdateLayeredWindowAt(hwnd, IntPtr.Zero, ref at, ref size, sf.Dc, ref zero, 0, ref b, 2)
                          : N.UpdateLayeredWindow(hwnd, IntPtr.Zero, IntPtr.Zero, ref size, sf.Dc, ref zero, 0, ref b, 2)))
            {
                int err = Marshal.GetLastWin32Error();
                if (!N.IsWindow(hwnd))
                {
                    Kill();
                    return;
                }
                if (err != lastErr)
                {
                    lastErr = err;
                    Program.Log(new Exception("UpdateLayeredWindow: " + err));
                }
            }
            if (firstShow)
            {
                firstShow = false;
                N.ShowWindow(hwnd, 8);
            }
        }

        // ---- Pause rules ----
        State Reason(Settings s)
        {
            POWERSTATUS ps;
            N.GetSystemPowerStatus(out ps);
            onBattery = ps.AC == 0;
            if (Target == null) return monitorCount > 1 && s.Monitor != "" ? State.TargetMissing : State.NoMonitor;
            if (!s.Visible && !s.Drag) return State.Hidden;
            if (displayOff || Locked && s.PauseLocked) return State.Locked;
            if (onBattery && s.Battery == "pause") return State.Battery;
            if (ps.Saver == 1 && s.PauseSaver) return State.Saver;
            if (s.PauseFullscreen && Fullscreen()) return State.Fullscreen;
            if (s.PauseCovered && !s.Drag)
            {
                double c = Coverage();
                covered = covered ? c > s.CoverLimit - .06 : c >= s.CoverLimit;
                if (covered) return State.Covered;
            }
            else
                covered = false;
            return State.Running;
        }

        static bool Shell(string c)
        {
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        static bool Fullscreen()
        {
            IntPtr h = N.GetForegroundWindow();
            RECT r;
            if (h == IntPtr.Zero || !N.GetWindowRect(h, out r) || (N.GetWindowLong(h, -16) & 0x00C00000) == 0x00C00000 || Shell(N.ClassOf(h))) return false;
            uint pid;
            N.GetWindowThreadProcessId(h, out pid);
            if (pid == Program.Pid) return false;
            int cl;
            if (N.DwmGetWindowAttribute(h, 14, out cl, 4) == 0 && cl != 0) return false;
            var mi = new MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (!N.GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi)) return false;
            return r.L <= mi.Monitor.L && r.T <= mi.Monitor.T && r.R >= mi.Monitor.R && r.B >= mi.Monitor.B;
        }

        const int Gx = 24, Gy = 10;
        readonly bool[] grid = new bool[Gx * Gy];
        double Coverage()
        {
            Array.Clear(grid, 0, grid.Length);
            int hit = 0;
            var w = rect;
            N.EnumWindows(
                (h, l) =>
                {
                    if (!N.IsWindowVisible(h) || N.IsIconic(h)) return true;
                    RECT r;
                    if (N.DwmGetWindowRect(h, 9, out r, 16) != 0 && !N.GetWindowRect(h, out r)) return true;
                    if (r.L >= w.R || r.R <= w.L || r.T >= w.B || r.B <= w.T || r.W < 40 || r.H < 40) return true;
                    int ex = N.GetWindowLong(h, -20);
                    if ((ex & 0x20) != 0) return true; // click-through screen overlays (in-game overlays and so on)
                    uint pid;
                    N.GetWindowThreadProcessId(h, out pid);
                    if (pid == Program.Pid) return true;
                    int cl;
                    if (N.DwmGetWindowAttribute(h, 14, out cl, 4) == 0 && cl != 0) return true; // another virtual desktop / suspended app
                    if ((ex & 0x80000) != 0)
                    {
                        uint k, fl;
                        byte a;
                        if (N.GetLayeredWindowAttributes(h, out k, out a, out fl) && (fl & 2) != 0 && a < 40) return true;
                    }
                    if (Shell(N.ClassOf(h))) return true;
                    for (int y = 0; y < Gy; y++)
                    {
                        int py = w.T + (int)((y + .5) * w.H / Gy);
                        if (py < r.T || py >= r.B) continue;
                        for (int x = 0; x < Gx; x++)
                        {
                            int px = w.L + (int)((x + .5) * w.W / Gx);
                            if (px >= r.L && px < r.R && !grid[y * Gx + x])
                            {
                                grid[y * Gx + x] = true;
                                hit++;
                            }
                        }
                    }
                    return hit < Gx * Gy;
                },
                IntPtr.Zero);
            return hit / (double)(Gx * Gy);
        }

        // ---- Mouse ----
        int grip;
        POINT from;
        RECT start, grab;
        bool snapped; // grip: 1 left, 2 right, 4 top, 8 bottom, 16 move
        int HitTest()
        {
            POINT p;
            N.GetCursorPos(out p);
            var m = Target;
            double sc = m == null ? 1 : m.Scale;
            int c = (int)(26 * sc), e = (int)(8 * sc);
            bool l = p.X < rect.L + c, r = p.X >= rect.R - c, t = p.Y < rect.T + c, b = p.Y >= rect.B - c;
            if ((l || r) && (t || b)) return (l ? 1 : 2) | (t ? 4 : 8);
            if (p.X < rect.L + e) return 1;
            if (p.X >= rect.R - e) return 2;
            if (p.Y < rect.T + e) return 4;
            if (p.Y >= rect.B - e) return 8;
            return 16;
        }
        static int CursorFor(int g)
        {
            switch (g)
            {
            case 1:
            case 2:
                return 32644;
            case 4:
            case 8:
                return 32645;
            case 5:
            case 10:
                return 32642;
            case 6:
            case 9:
                return 32643;
            default:
                return 32646;
            }
        }

        void Drag()
        {
            var m = Target;
            if (m == null) return;
            POINT p;
            N.GetCursorPos(out p);
            int dx = p.X - from.X, dy = p.Y - from.Y;
            var r = start;
            int sn = (int)(10 * m.Scale);
            snapped = false;
            if (grip == 16)
            {
                int w = r.W, h = r.H, x = Math.Max(m.Bounds.L, Math.Min(m.Bounds.R - w, r.L + dx)),
                    y = Math.Max(m.Bounds.T, Math.Min(m.Bounds.B - h, r.T + dy));
                int cx = m.Bounds.L + (m.Bounds.W - w) / 2, cy = m.Bounds.T + (m.Bounds.H - h) / 2;
                if (Math.Abs(x - cx) < sn)
                {
                    x = cx;
                    snapped = true;
                }
                if (Math.Abs(y - cy) < sn)
                {
                    y = cy;
                    snapped = true;
                }
                if (Math.Abs(y + h - m.Work.B) < sn) y = m.Work.B - h;
                r = new RECT { L = x, T = y, R = x + w, B = y + h };
            }
            else
            {
                int mw = (int)(120 * m.Scale), mh = (int)((Store.Current.IsRing ? 120 : 60) * m.Scale);
                if ((grip & 1) != 0) r.L = Math.Max(m.Bounds.L, Math.Min(r.R - mw, r.L + dx));
                if ((grip & 2) != 0) r.R = Math.Min(m.Bounds.R, Math.Max(r.L + mw, r.R + dx));
                if ((grip & 4) != 0) r.T = Math.Max(m.Bounds.T, Math.Min(r.B - mh, r.T + dy));
                if ((grip & 8) != 0) r.B = Math.Min(m.Bounds.B, Math.Max(r.T + mh, r.B + dy));
            }
            grab = r;
        }

        // Saved once, when the mouse is released.
        void Drop()
        {
            var m = Target;
            var r = grab;
            grip = 0;
            if (m == null) return;
            Store.Update(s =>
            {
                s.CurW = r.W / m.Scale;
                s.CurH = r.H / m.Scale;
                s.X = (r.L + r.W / 2.0 - m.Bounds.L) / m.Bounds.W;
                s.Y = (r.T + r.H / 2.0 - m.Bounds.T) / m.Bounds.H;
            });
        }

        IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (h == ctl && ctl != IntPtr.Zero)
            {
                if (m == 0x7E || m == 0x1A || m == 0x2E0 || m == taskbarCreated)
                {
                    // display/work area/DPI/Explorer changed
                    refreshUntil = Now + 3;
                    wake.Set();
                }
                else if (m == 0x218)
                {
                    refreshUntil = Now + 1;
                    if ((long)w == 0x8013 && l != IntPtr.Zero) displayOff = Marshal.ReadInt32(l, 20) == 0;
                    wake.Set();
                }
            }
            else if (editWin)
                switch (m)
                {
                case 0x20:
                    N.SetCursor(N.LoadCursor(IntPtr.Zero, (IntPtr)CursorFor(grip != 0 ? grip : HitTest())));
                    return (IntPtr)1;
                case 0x21:
                    return (IntPtr)3;
                case 0x201:
                    grip = HitTest();
                    start = grab = rect;
                    N.GetCursorPos(out from);
                    N.SetCapture(h);
                    return IntPtr.Zero;
                case 0x200:
                    if (grip != 0) Drag();
                    return IntPtr.Zero;
                case 0x202:
                case 0x215:
                    if (grip != 0)
                    {
                        Drop();
                        if (snapped)
                        {
                            snapped = false;
                            fresh = true;
                        }
                        if (m == 0x202) N.ReleaseCapture();
                    }
                    return IntPtr.Zero;
                case 0x205: {
                    POINT p;
                    N.GetCursorPos(out p);
                    var e = MenuRequested;
                    if (e != null) e(p);
                    return IntPtr.Zero;
                }
                }
            return N.DefWindowProc(h, m, w, l);
        }
    }
}
