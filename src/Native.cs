using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Tini
{
    [StructLayout(LayoutKind.Sequential)]
    struct POINT
    {
        public int X, Y;
        public POINT(int x, int y)
        {
            X = x;
            Y = y;
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct SIZE
    {
        public int W, H;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int L, T, R, B;
        public int W { get { return R - L; } }
        public int H { get { return B - T; } }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr w, l;
        public uint time;
        public POINT pt;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BLEND
    {
        public byte Op, Flags, Alpha, Format;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant, Pad;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public IntPtr proc;
        public int cbCls, cbWnd;
        public IntPtr hInst, hIcon, hCursor, hbr;
        public string menu, name;
        public IntPtr hIconSm;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public RECT Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Desc;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Key;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct POWERSTATUS
    {
        public byte AC, Flag, Percent, Saver;
        public int Life, Full;
    }

    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    delegate bool MonProc(IntPtr mon, IntPtr dc, ref RECT r, IntPtr l);

    static class N
    {
        const string U = "user32.dll", G = "gdi32.dll", K = "kernel32.dll";
        [DllImport(U, CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern ushort RegisterClassEx(ref WNDCLASSEX c);
        [DllImport(U, CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWindowEx(
            int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport(U)]
        public static extern bool DestroyWindow(IntPtr h);
        [DllImport(U)]
        public static extern bool IsWindow(IntPtr h);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint r);
        [DllImport(U)]
        public static extern bool TranslateMessage(ref MSG m);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport(U)]
        public static extern uint MsgWaitForMultipleObjectsEx(int n, IntPtr[] h, uint ms, uint mask, uint flags);
        [DllImport(U)]
        public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport(U, SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport(U, SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dc, IntPtr dst, ref SIZE s, IntPtr src, ref POINT sp, uint key, ref BLEND b, uint f);
        [DllImport(U, EntryPoint = "UpdateLayeredWindow", SetLastError = true)]
        public static extern bool UpdateLayeredWindowAt(
            IntPtr h, IntPtr dc, ref POINT dst, ref SIZE s, IntPtr src, ref POINT sp, uint key, ref BLEND b, uint f);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string c, string n);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
        [DllImport(U)]
        public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
        [DllImport(U)]
        public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport(U)]
        public static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport(U)]
        public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport(U)]
        public static extern bool IsWindowVisible(IntPtr h);
        [DllImport(U)]
        public static extern bool IsIconic(IntPtr h);
        [DllImport(U)]
        public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport(U)]
        public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport(U)]
        public static extern IntPtr GetForegroundWindow();
        [DllImport(U)]
        public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport(U)]
        public static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint f);
        [DllImport(U)]
        public static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport(U)]
        public static extern bool GetCursorPos(out POINT p);
        [DllImport(U)]
        public static extern IntPtr SetCapture(IntPtr h);
        [DllImport(U)]
        public static extern bool ReleaseCapture();
        [DllImport(U)]
        public static extern IntPtr LoadCursor(IntPtr i, IntPtr n);
        [DllImport(U)]
        public static extern IntPtr SetCursor(IntPtr c);
        [DllImport(U)]
        public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr r, MonProc p, IntPtr l);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFOEX i);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplayDevices(string d, int n, ref DISPLAY_DEVICE dd, int f);
        [DllImport(U)]
        public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport(U)]
        public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport(U)]
        public static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int f);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string s);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern bool SystemParametersInfo(int a, int n, StringBuilder s, int f);
        [DllImport(U)]
        public static extern uint GetSysColor(int i);
        [DllImport(U)]
        public static extern bool DestroyIcon(IntPtr h);
        [DllImport("shcore.dll")]
        public static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);
        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int cb);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
        public static extern int DwmGetWindowRect(IntPtr h, int a, out RECT v, int cb);
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int cb);
        [DllImport(G)]
        public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport(G)]
        public static extern bool DeleteDC(IntPtr dc);
        [DllImport(G)]
        public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport(G)]
        public static extern bool DeleteObject(IntPtr o);
        [DllImport(G)]
        public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint u, out IntPtr bits, IntPtr s, uint o);
        [DllImport(G, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateDC(string d, string n, string o, IntPtr p);
        [DllImport(G)]
        public static extern int GetDeviceCaps(IntPtr dc, int i);
        [DllImport(K)]
        public static extern bool GetSystemPowerStatus(out POWERSTATUS s);
        [DllImport(K, CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string s);
        [DllImport(K)]
        public static extern IntPtr CreateWaitableTimerEx(IntPtr a, IntPtr n, uint f, uint acc);
        [DllImport(K)]
        public static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr c, IntPtr a, bool r);
        [DllImport(K)]
        public static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport(K)]
        public static extern bool CloseHandle(IntPtr h);
        [DllImport(K)]
        public static extern void RtlZeroMemory(IntPtr p, IntPtr n);

        [DllImport(U)]
        static extern int GetSystemMetrics(int i);
        public static int GetSystemMetricsMonitors()
        {
            return GetSystemMetrics(80);
        }

        public static string ClassOf(IntPtr h)
        {
            var s = new StringBuilder(128);
            GetClassName(h, s, 128);
            return s.ToString();
        }

        // High-resolution timer: even frame pacing without a system-wide timeBeginPeriod.
        public static IntPtr NewTimer()
        {
            IntPtr t = CreateWaitableTimerEx(IntPtr.Zero, IntPtr.Zero, 2, 0x1F0003);
            return t != IntPtr.Zero ? t : CreateWaitableTimerEx(IntPtr.Zero, IntPtr.Zero, 0, 0x1F0003);
        }
        public static void Arm(IntPtr t, double ms)
        {
            long due = -(long)(Math.Max(0.5, ms) * 10000);
            SetWaitableTimer(t, ref due, 0, IntPtr.Zero, IntPtr.Zero, false);
        }
    }

    sealed class MonitorItem
    {
        public string Id, Device;
        public RECT Bounds, Work;
        public bool Primary;
        public double Scale;
        public int Hz, Number;
        public string Label { get { return L.T("Ekran ", "Display ") + Number + ", " + Bounds.W + "×" + Bounds.H + (Primary ? L.T(" (ana ekran)", " (main)") : ""); } }

        public static List<MonitorItem> All()
        {
            var list = new List<MonitorItem>();
            N.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref RECT r, IntPtr l) {
                var mi = new MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                if (!N.GetMonitorInfo(m, ref mi)) return true;
                var it = new MonitorItem { Device = mi.Device, Bounds = mi.Monitor, Work = mi.Work, Primary = (mi.Flags & 1) != 0, Id = mi.Device };
                var dd = new DISPLAY_DEVICE();
                dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                if (N.EnumDisplayDevices(mi.Device, 0, ref dd, 1) && !string.IsNullOrEmpty(dd.Id)) it.Id = dd.Id;
                uint dx, dy;
                it.Scale = N.GetDpiForMonitor(m, 0, out dx, out dy) == 0 ? dx / 96.0 : 1;
                IntPtr d = N.CreateDC(mi.Device, null, null, IntPtr.Zero);
                it.Hz = d != IntPtr.Zero ? N.GetDeviceCaps(d, 116) : 60;
                if (d != IntPtr.Zero) N.DeleteDC(d);
                if (it.Hz < 24) it.Hz = 60;
                int num;
                it.Number = int.TryParse(mi.Device.Replace(@"\\.\DISPLAY", ""), out num) ? num : list.Count + 1;
                list.Add(it);
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }
}
