using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Tini
{
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        void _0();
        void _1();
        [PreserveSig]
        int GetSessionEnumerator(out IAudioSessionEnumerator e);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig]
        int GetCount(out int n);
        [PreserveSig]
        int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s);
    }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig]
        int GetState(out int s);
        void _1();
        void _2();
        void _3();
        void _4();
        void _5();
        void _6();
        void _7();
        void _8();
        void _9();
        void _10();
        [PreserveSig]
        int GetProcessId(out uint pid);
    }

    sealed class AppInfo
    {
        public string Key, Name;
        public bool Running;
    }

    // Identifies apps with a short key that doesn't depend on version or install type ("spotify", "applemusic", "chrome").
    static class Apps
    {
        sealed class Known
        {
            public string Key, Name;
            public string[] Match, Launch;
        }
        static readonly Known[] known = {
            new Known { Key = "spotify", Name = "Spotify", Match = new[] { "spotify" },
                Launch = new[] { "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify.exe", "Spotify" } },
            new Known { Key = "applemusic", Name = "Apple Music", Match = new[] { "applemusic" },
                Launch = new[] { "AppleInc.AppleMusicWin_nzyj5cx40ttqa!App" } },
            new Known { Key = "itunes", Name = "iTunes", Match = new[] { "itunes" },
                Launch = new[] { "AppleInc.iTunes_nzyj5cx40ttqa!iTunes", "Apple.iTunes" } },
            new Known { Key = "tidal", Name = "TIDAL", Match = new[] { "tidal" },
                Launch = new[] { "com.squirrel.TIDAL.TIDAL", "WiMPMusic.27241E05630EA_kn85bz84x7te4!TIDAL" } },
            new Known { Key = "deezer", Name = "Deezer", Match = new[] { "deezer" },
                Launch = new[] { "Deezer.62021768415AF_q7m17pa7q8kj0!Deezer.Music", "com.deezer.deezer-desktop" } },
            new Known { Key = "amazonmusic", Name = "Amazon Music", Match = new[] { "amazonmusic", "amazon music", "amazonmobilellc.amazonmusic" },
                Launch = new[] { "AmazonMobileLLC.AmazonMusic_kc6t79cpj4tp0!AmazonMobileLLC.AmazonMusic" } },
            new Known { Key = "youtubemusic", Name = "YouTube Music", Match = new[] { "youtube-music", "youtube music", "youtubemusic" },
                Launch = new[] { "com.github.th-ch.youtube-music" } },
            new Known { Key = "mediaplayer", Name = "Media Player", Match = new[] { "zunemusic", "microsoft.media.player" },
                Launch = new[] { "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic" } },
            new Known { Key = "vlc", Name = "VLC", Match = new[] { "vlc" }, Launch = new[] { "VideoLAN.VLC" } },
            new Known { Key = "foobar2000", Name = "foobar2000", Match = new[] { "foobar2000" }, Launch = new[] { "foobar2000.exe" } },
        };
        static readonly string[,] browsers = { { "chrome", "Google Chrome" }, { "msedge", "Microsoft Edge" }, { "firefox", "Firefox" }, { "opera", "Opera" },
            { "brave", "Brave" }, { "vivaldi", "Vivaldi" }, { "arc", "Arc" }, { "zen", "Zen" }, { "chromium", "Chromium" }, { "yandex", "Yandex Browser" } };

        // Accepts both a media session id (AUMID) and an exe path.
        public static string KeyOf(string id)
        {
            string s = (id ?? "").ToLowerInvariant();
            if (s == "") return "";
            int slash = s.LastIndexOf('\\');
            if (slash >= 0) s = s.Substring(slash + 1);
            if (s.EndsWith(".exe")) s = s.Substring(0, s.Length - 4);
            foreach (var k in known)
                foreach (var m in k.Match)
                    if (s.Contains(m)) return k.Key;
            if (s.Contains("308046b0af4a39cb") || s.Contains("mozilla")) return "firefox"; // Firefox's fixed install id
            if (s.Contains("microsoftedge")) return "msedge";
            for (int i = 0; i < browsers.GetLength(0); i++)
            {
                string b = browsers[i, 0];
                if (s == b || s.StartsWith(b + ".") || s.StartsWith(b + "_") || s.Contains(b + "._crx_")) return b;
            }
            return s;
        }
        public static bool IsBrowser(string key)
        {
            if (key == "msedgewebview2") return true;
            for (int i = 0; i < browsers.GetLength(0); i++)
                if (browsers[i, 0] == key) return true;
            return false;
        }
        static Known Find(string key)
        {
            foreach (var k in known)
                if (k.Key == key) return k;
            return null;
        }

        public static string NameOf(string key)
        {
            var k = Find(key);
            if (k != null) return k.Name;
            for (int i = 0; i < browsers.GetLength(0); i++)
                if (browsers[i, 0] == key) return browsers[i, 1];
            string s = key;
            int bang = s.IndexOf('!');
            if (bang > 0) s = s.Substring(0, bang);
            int us = s.IndexOf('_');
            if (us > 0) s = s.Substring(0, us);
            int dot = s.LastIndexOf('.');
            if (dot > 0 && dot < s.Length - 2) s = s.Substring(dot + 1);
            return s.Length == 0 ? key : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        // ---- Installed apps ----
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string n, IntPtr ctx, out IntPtr pidl, uint a, out uint b);
        public static string LaunchId(string key)
        {
            var k = Find(key);
            if (k == null) return null;
            foreach (var l in k.Launch)
            {
                IntPtr p;
                uint a;
                if (SHParseDisplayName("shell:AppsFolder\\" + l, IntPtr.Zero, out p, 0, out a) == 0)
                {
                    Marshal.FreeCoTaskMem(p);
                    return l;
                }
            }
            return null;
        }
        public static List<AppInfo> Installed()
        {
            var r = new List<AppInfo>();
            foreach (var k in known)
                if (LaunchId(k.Key) != null) r.Add(new AppInfo { Key = k.Key, Name = k.Name });
            return r;
        }
        // ---- Running processes ----
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr h, uint f, StringBuilder s, ref int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetPackageFullName(IntPtr h, ref int n, StringBuilder s);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateToolhelp32Snapshot(uint f, uint pid);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PE
        {
            public int Size, Usage, Pid;
            public IntPtr Heap;
            public int Mod, Threads, Parent, Pri, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string Exe;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool Process32First(IntPtr h, ref PE e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool Process32Next(IntPtr h, ref PE e);

        public static string KeyOfProcess(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                string path = QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : "", key = KeyOf(path);
                if (Find(key) != null) return key;
                n = 0;
                GetPackageFullName(h, ref n, null);
                if (n > 0)
                {
                    // helper processes (e.g. Apple Music's audio process) are recognized by their package
                    var p = new StringBuilder(n);
                    if (GetPackageFullName(h, ref n, p) == 0)
                    {
                        string pk = KeyOf(p.ToString());
                        if (Find(pk) != null) return pk;
                    }
                }
                return key;
            }
            finally
            {
                N.CloseHandle(h);
            }
        }

        static List<PE> Snapshot()
        {
            var r = new List<PE>();
            IntPtr h = CreateToolhelp32Snapshot(2, 0);
            if (h == (IntPtr)(-1)) return r;
            var e = new PE { Size = Marshal.SizeOf(typeof(PE)) };
            if (Process32First(h, ref e)) do
                    r.Add(e);
                while (Process32Next(h, ref e));
            N.CloseHandle(h);
            return r;
        }

        // Processes that have an audio session.
        static void Sessions(Action<uint, object> each)
        {
            try
            {
                var en = (IMMDeviceEnumerator) new MMDeviceEnumeratorCom();
                IMMDeviceCollection c;
                int n;
                if (en.EnumAudioEndpoints(0, 1, out c) != 0) return;
                c.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d;
                    object o;
                    if (c.Item(i, out d) != 0) continue;
                    var iid = typeof(IAudioSessionManager2).GUID;
                    if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) continue;
                    IAudioSessionEnumerator se;
                    int m;
                    if (((IAudioSessionManager2)o).GetSessionEnumerator(out se) != 0) continue;
                    se.GetCount(out m);
                    for (int j = 0; j < m; j++)
                    {
                        object s;
                        uint pid;
                        int st;
                        if (se.GetSession(j, out s) != 0) continue;
                        var sc = s as IAudioSessionControl2;
                        if (sc != null && sc.GetProcessId(out pid) >= 0 && pid != 0 && sc.GetState(out st) == 0 && st != 2) each(pid, s);
                    }
                }
            }
            catch { }
        }

        public static List<AppInfo> WithSound()
        {
            var r = new List<AppInfo>();
            Sessions((pid, s) =>
            {
                string k = KeyOfProcess(pid);
                if (k == "" || k == "tini" || k == "rima" || r.Exists(a => a.Key == k)) return;
                r.Add(new AppInfo { Key = k, Name = NameOf(k), Running = true });
            });
            return r;
        }

        // The app's root process, captured together with its children. 0 if it isn't running.
        public static uint ProcessFor(string key)
        {
            uint hit = 0;
            Sessions((pid, s) =>
            {
                if (hit == 0 && KeyOfProcess(pid) == key) hit = pid;
            });
            var all = Snapshot();
            var memo = new Dictionary<uint, string>();
            Func<uint, string> of = p =>
            {
                string k;
                if (!memo.TryGetValue(p, out k)) memo[p] = k = KeyOfProcess(p);
                return k;
            };
            if (hit == 0)
                foreach (var e in all)
                    if (e.Pid > 4 && of((uint)e.Pid) == key)
                    {
                        hit = (uint)e.Pid;
                        break;
                    }
            for (int guard = 0; hit != 0 && guard < 16; guard++)
            {
                uint up = 0;
                foreach (var e in all)
                    if (e.Pid == hit) up = (uint)e.Parent;
                if (up == 0 || !all.Exists(e => e.Pid == up) || of(up) != key) break;
                hit = up;
            }
            return hit;
        }
    }

    // ---- Capturing the sound of a single app (Windows 10 2004 and later) ----
    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateDone
    {
        void ActivateCompleted(IActivateOp op);
    }
    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateOp
    {
        void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgile
    {
    }

    sealed class ProcessAudio : IActivateDone, IAgile
    {
        [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode)]
        static extern int ActivateAudioInterfaceAsync(string path, ref Guid iid, IntPtr prm, IActivateDone done, out IActivateOp op);
        readonly ManualResetEvent ev = new ManualResetEvent(false);
        int hr = -1;
        object got;
        void IActivateDone.ActivateCompleted(IActivateOp op)
        {
            try
            {
                op.GetActivateResult(out hr, out got);
            }
            catch (Exception e)
            {
                hr = Marshal.GetHRForException(e);
            }
            ev.Set();
        }

        public static unsafe IAudioClient Open(uint pid)
        {
            int *prm = stackalloc int[3];
            prm[0] = 1;
            prm[1] = (int)pid;
            prm[2] = 0; // PROCESS_LOOPBACK, including the process tree
            byte *pv = stackalloc byte[24];
            for (int i = 0; i < 24; i++) pv[i] = 0;
            *(short *)pv = 65;
            *(int *)(pv + 8) = 12;
            *(IntPtr *)(pv + 16) = (IntPtr)prm; // VT_BLOB
            var h = new ProcessAudio();
            var iid = typeof(IAudioClient).GUID;
            IActivateOp op;
            int r = ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", ref iid, (IntPtr)pv, h, out op);
            if (r < 0) Marshal.ThrowExceptionForHR(r);
            if (!h.ev.WaitOne(3000)) throw new TimeoutException("Process loopback");
            GC.KeepAlive(op);
            if (h.hr < 0) Marshal.ThrowExceptionForHR(h.hr);
            return (IAudioClient)h.got;
        }
    }
}
