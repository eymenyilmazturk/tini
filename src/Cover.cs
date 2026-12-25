using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Tini
{
    // Takes colors from the cover of the current song. They blend into the next ones within a second and stay when the music stops.
    static class Cover
    {
        const double Fade = 1.0;
        static volatile Color[] from = Wallpaper.Neutral, to = Wallpaper.Neutral;
        static DateTime at = DateTime.MinValue;
        static int busy, last = Environment.TickCount - 100000, rest;
        static string key = "";
        static DateTime keyAt;
        static byte[] art;
        static Timer done;
        static GlobalSystemMediaTransportControlsSessionManager mgr;
        public static volatile bool Found; // whether at least one cover has been read

        static Color[] Now()
        {
            double t = (DateTime.UtcNow - at).TotalSeconds / Fade;
            var a = from;
            var b = to;
            if (t >= 1) return b;
            float f = (float)Math.Max(0, t);
            f = f * f * (3 - 2 * f);
            var r = new Color[b.Length];
            for (int i = 0; i < r.Length; i++) r[i] = Palettes.Mix(a[i], b[i], f);
            return r;
        }
        public static Color[] Palette(int pick)
        {
            // The order follows the target colors, so they don't swap places and flicker during the transition.
            if (pick >= 0 && pick < Wallpaper.Count)
            {
                var c = Now()[pick];
                return new[] { c, c, c };
            }
            double t = (DateTime.UtcNow - at).TotalSeconds / Fade;
            var b = Wallpaper.Sort(to);
            if (t >= 1) return b;
            var a = Wallpaper.Sort(from);
            float f = (float)Math.Max(0, t);
            f = f * f * (3 - 2 * f);
            return new[] { Palettes.Mix(a[0], b[0], f), Palettes.Mix(a[1], b[1], f), Palettes.Mix(a[2], b[2], f) };
        }

        public static void Poll()
        {
            if (Environment.TickCount - last < 900 || Environment.TickCount - last < rest || Interlocked.Exchange(ref busy, 1) == 1) return;
            last = Environment.TickCount;
            Task.Run(async () =>
            {
                try
                {
                    await Read();
                    rest = 0;
                }
                catch (Exception e)
                {
                    mgr = null;
                    rest = 5000;
                    if (e.HResult != unchecked((int)0x8001010E)) Program.Log(e);
                }
                finally
                {
                    Interlocked.Exchange(ref busy, 0);
                }
            });
        }

        static Task<T> Go<T>(IAsyncOperation<T> op)
        {
            var t = new TaskCompletionSource<T>();
            op.Completed = (o, s) =>
            {
                try
                {
                    if (s == AsyncStatus.Completed)
                        t.TrySetResult(o.GetResults());
                    else if (s == AsyncStatus.Canceled)
                        t.TrySetCanceled();
                    else
                        t.TrySetException(o.ErrorCode ?? new Exception("WinRT"));
                }
                catch (Exception e)
                {
                    t.TrySetException(e);
                }
            };
            return t.Task;
        }
        static bool Playing(GlobalSystemMediaTransportControlsSession s)
        {
            try
            {
                return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
            catch
            {
                return false;
            }
        }

        // If an app is chosen on the Sound page, only that one; otherwise whatever is playing, music apps before browsers.
        static GlobalSystemMediaTransportControlsSession Pick()
        {
            string want = Store.Current.App;
            GlobalSystemMediaTransportControlsSession best = null;
            int bs = -1;
            foreach (var s in mgr.GetSessions())
            {
                string k = Apps.KeyOf(s.SourceAppUserModelId);
                if (want != "" && k != want) continue;
                int v = (Playing(s) ? 2 : 0) + (Apps.IsBrowser(k) ? 0 : 1);
                if (v > bs)
                {
                    bs = v;
                    best = s;
                }
            }
            return best;
        }

        static async Task Read()
        {
            if (mgr == null) mgr = await Go(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            var s = Pick();
            if (s == null) return;
            var p = await Go(s.TryGetMediaPropertiesAsync());
            string k = s.SourceAppUserModelId + "|" + p.Title + "|" + p.Artist + "|" + p.AlbumTitle;
            var now = DateTime.UtcNow;
            if (k != key)
            {
                key = k;
                keyAt = now;
            }
            else if ((now - keyAt).TotalSeconds > 8)
                return; // the cover can arrive after the title
            if (p.Thumbnail == null) return;
            byte[] d;
            using (var r = await Go(p.Thumbnail.OpenReadAsync()))
            {
                if (r.Size == 0 || r.Size > 20000000) return;
                using (var q = new DataReader(r))
                {
                    uint n = await Go(q.LoadAsync((uint)r.Size));
                    d = new byte[n];
                    q.ReadBytes(d);
                }
            }
            if (Same(d, art)) return;
            var c = Wallpaper.Extract(d);
            art = d;
            from = Now();
            to = c;
            at = DateTime.UtcNow;
            Found = true;
            Store.Touch();
            if (done == null)
                done = new Timer(
                    _ => Store.Touch(), null, Timeout.Infinite, Timeout.Infinite);
            done.Change((int)(Fade * 1000) + 60, Timeout.Infinite);
        }
        static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
    }
}
