using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tini
{
    sealed class AudioDevice
    {
        public string Id, Name;
        public bool Input;
    }

    static class AudioDevices
    {
        static string NameOf(IMMDevice d)
        {
            IPropertyStore ps;
            if (d.OpenPropertyStore(0, out ps) != 0) return L.T("Bilinmeyen aygıt", "Unknown device");
            var k = new PROPKEY { F = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), P = 14 };
            PROPVARIANT v;
            if (ps.GetValue(ref k, out v) != 0 || v.vt != 31) return L.T("Bilinmeyen aygıt", "Unknown device");
            string n = Marshal.PtrToStringUni(v.p);
            Marshal.FreeCoTaskMem(v.p);
            return n;
        }
        public static List<AudioDevice> List()
        {
            var r = new List<AudioDevice>();
            try
            {
                var e = (IMMDeviceEnumerator) new MMDeviceEnumeratorCom();
                for (int flow = 0; flow < 2; flow++)
                {
                    IMMDeviceCollection c;
                    if (e.EnumAudioEndpoints(flow, 1, out c) != 0) continue;
                    int n;
                    c.GetCount(out n);
                    for (int i = 0; i < n; i++)
                    {
                        IMMDevice d;
                        if (c.Item(i, out d) != 0) continue;
                        string id;
                        d.GetId(out id);
                        r.Add(new AudioDevice { Id = id, Name = NameOf(d), Input = flow == 1 });
                    }
                }
            }
            catch { }
            return r;
        }
    }

    // WASAPI capture. Listens to output devices through loopback and to microphones directly. Runs only while active.
    sealed class Capture
    {
        const int Size = 16384;
        readonly float[] ring = new float[Size];
        int head;
        readonly object gate = new object();
        public volatile int Rate = 48000;
        public volatile string Error;
        public volatile bool AppMissing;
        volatile bool active, quit;
        long lastLoud;
        readonly AutoResetEvent kick = new AutoResetEvent(false);
        public readonly AutoResetEvent Sound = new AutoResetEvent(false); // wakes the draw loop on the first sound after silence
        public bool Silent { get { return DateTime.UtcNow.Ticks - Interlocked.Read(ref lastLoud) > 3000000; } }

        public Capture()
        {
            var t = new Thread(Run) { IsBackground = true, Name = "Audio", Priority = ThreadPriority.AboveNormal };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }
        public void SetActive(bool on)
        {
            if (on == active) return;
            active = on;
            kick.Set();
        }
        public void Quit()
        {
            quit = true;
            kick.Set();
        }

        public void Latest(float[] dst)
        {
            lock (gate)
            {
                int n = dst.Length, s = (head - n + Size) % Size, a = Math.Min(n, Size - s);
                Array.Copy(ring, s, dst, 0, a);
                if (a < n) Array.Copy(ring, 0, dst, a, n - a);
            }
        }

        void Run()
        {
            while (!quit)
            {
                if (!active)
                {
                    kick.WaitOne();
                    continue;
                }
                try
                {
                    Session();
                }
                catch (Exception ex)
                {
                    Error = ex.Message;
                }
                lock (gate) Array.Clear(ring, 0, Size);
                if (active && !quit && Error != null) kick.WaitOne(700); // device unplugged or busy; try again a little later
            }
        }

        static void Check(int hr, string what)
        {
            if (hr < 0) throw new Exception(what + " (0x" + hr.ToString("X8") + ")");
        }

        unsafe void Session()
        {
            string app = Store.Current.App;
            AppMissing = false;
            if (app != "")
            {
                uint pid = Apps.ProcessFor(app);
                if (pid == 0)
                {
                    // the app is closed; wait for it to open
                    AppMissing = true;
                    Error = null;
                    kick.WaitOne(1500);
                    return;
                }
                AppSession(app, pid);
                return;
            }
            string want = Store.Current.Source, openId;
            var en = (IMMDeviceEnumerator) new MMDeviceEnumeratorCom();
            IMMDevice dev = null;
            bool input = false;
            if (want != "")
                foreach (var d in AudioDevices.List())
                    if (d.Id == want)
                    {
                        input = d.Input;
                        en.GetDevice(want, out dev);
                    }
            bool follow = dev == null; // fall back to the default if the chosen device isn't connected
            if (follow) Check(en.GetDefaultAudioEndpoint(0, 1, out dev), "No audio output");
            dev.GetId(out openId);
            Guid iid = typeof(IAudioClient).GUID;
            object o;
            Check(dev.Activate(ref iid, 23, IntPtr.Zero, out o), "Could not open audio device");
            var ac = (IAudioClient)o;
            IntPtr pf = IntPtr.Zero, timer = N.NewTimer();
            try
            {
                Check(ac.GetMixFormat(out pf), "Could not read audio format");
                byte *f = (byte *)pf;
                int tag = *(ushort *)f, ch = *(ushort *)(f + 2), rate = *(int *)(f + 4), align = *(ushort *)(f + 12), bits = *(ushort *)(f + 14);
                if (tag == 0xFFFE) tag = *(ushort *)(f + 24);
                Check(ac.Initialize(0, input ? 0u : 0x00020000u, 2000000, 0, pf, IntPtr.Zero), "Could not start audio stream");
                iid = typeof(IAudioCaptureClient).GUID;
                Check(ac.GetService(ref iid, out o), "Could not capture audio");
                var cc = (IAudioCaptureClient)o;
                Check(ac.Start(), "Could not start audio stream");
                Rate = rate;
                Error = null;
                long freq = Stopwatch.Frequency, last = Stopwatch.GetTimestamp(), check = last;
                while (active && !quit)
                {
                    int frames;
                    Check(cc.GetNextPacketSize(out frames), "Audio device removed");
                    long now = Stopwatch.GetTimestamp();
                    // Loopback sends no packets while nothing plays; silence is written so the picture doesn't freeze.
                    if (frames == 0)
                    {
                        int gap = (int)((now - last) * rate / freq);
                        if (gap > rate / 16)
                        {
                            Push(null, gap, ch, tag, bits, align);
                            last = now;
                        }
                    }
                    while (frames > 0)
                    {
                        IntPtr data;
                        int flags;
                        Check(cc.GetBuffer(out data, out frames, out flags, IntPtr.Zero, IntPtr.Zero), "Could not read audio");
                        Push((flags & 2) != 0 ? null : (byte *)data, frames, ch, tag, bits, align);
                        cc.ReleaseBuffer(frames);
                        last = now;
                        Check(cc.GetNextPacketSize(out frames), "Audio device removed");
                    }
                    if (now - check > freq / 2)
                    {
                        check = now;
                        if (Store.Current.Source != want || Store.Current.App != "") return;
                        if (follow)
                        {
                            IMMDevice d;
                            string id;
                            if (en.GetDefaultAudioEndpoint(0, 1, out d) == 0)
                            {
                                d.GetId(out id);
                                Marshal.ReleaseComObject(d);
                                if (id != openId) return;
                            }
                        }
                    }
                    N.Arm(timer, Silent ? 25 : 8);
                    N.WaitForSingleObject(timer, 100);
                }
            }
            finally
            {
                try
                {
                    ac.Stop();
                }
                catch { }
                if (pf != IntPtr.Zero) Marshal.FreeCoTaskMem(pf);
                Marshal.FinalReleaseComObject(ac);
                N.CloseHandle(timer);
            }
        }

        // Listens only to the chosen app, whichever speaker it plays through.
        unsafe void AppSession(string app, uint pid)
        {
            const int rate = 48000, align = 8;
            IntPtr timer = N.NewTimer(), pf = Marshal.AllocCoTaskMem(18);
            IAudioClient ac = null;
            System.Diagnostics.Process proc = null;
            try
            {
                proc = System.Diagnostics.Process.GetProcessById((int)pid);
                ac = ProcessAudio.Open(pid);
                byte *f = (byte *)pf;
                *(ushort *)f = 3;
                *(ushort *)(f + 2) = 2;
                *(int *)(f + 4) = rate;
                *(int *)(f + 8) = rate * align;
                *(ushort *)(f + 12) = align;
                *(ushort *)(f + 14) = 32;
                *(ushort *)(f + 16) = 0;
                Check(ac.Initialize(0, 0x88020000u, 2000000, 0, pf, IntPtr.Zero), "Could not capture app audio");
                Guid iid = typeof(IAudioCaptureClient).GUID;
                object o;
                Check(ac.GetService(ref iid, out o), "Could not capture app audio");
                var cc = (IAudioCaptureClient)o;
                Check(ac.Start(), "Could not capture app audio");
                Rate = rate;
                Error = null;
                long freq = Stopwatch.Frequency, last = Stopwatch.GetTimestamp(), check = last, look = last;
                while (active && !quit)
                {
                    int frames;
                    Check(cc.GetNextPacketSize(out frames), "App audio stopped");
                    long now = Stopwatch.GetTimestamp();
                    if (frames == 0)
                    {
                        int gap = (int)((now - last) * rate / freq);
                        if (gap > rate / 16)
                        {
                            Push(null, gap, 2, 3, 32, align);
                            last = now;
                        }
                    }
                    while (frames > 0)
                    {
                        IntPtr data;
                        int flags;
                        Check(cc.GetBuffer(out data, out frames, out flags, IntPtr.Zero, IntPtr.Zero), "App audio stopped");
                        Push((flags & 2) != 0 ? null : (byte *)data, frames, 2, 3, 32, align);
                        cc.ReleaseBuffer(frames);
                        last = now;
                        Check(cc.GetNextPacketSize(out frames), "App audio stopped");
                    }
                    if (now - check > freq / 2)
                    {
                        check = now;
                        if (Store.Current.App != app || proc.HasExited) return;
                    }
                    // After a long silence the app's sound may have moved to another process (e.g. a helper process restarted).
                    if (!Silent)
                        look = now;
                    else if (now - look > freq * 5)
                    {
                        look = now;
                        uint p = Apps.ProcessFor(app);
                        if (p != pid) return;
                    }
                    N.Arm(timer, Silent ? 25 : 8);
                    N.WaitForSingleObject(timer, 100);
                }
            }
            finally
            {
                if (ac != null)
                {
                    try
                    {
                        ac.Stop();
                    }
                    catch { }
                    Marshal.FinalReleaseComObject(ac);
                }
                if (proc != null) proc.Dispose();
                Marshal.FreeCoTaskMem(pf);
                N.CloseHandle(timer);
            }
        }

        unsafe void Push(byte *d, int frames, int ch, int tag, int bits, int align)
        {
            float pk = 0;
            int use = Math.Min(ch, 2), by = bits / 8;
            lock (gate)
            {
                for (int i = Math.Max(0, frames - Size); i < frames; i++)
                {
                    float v = 0;
                    if (d != null)
                    {
                        byte *p = d + (long)i * align;
                        for (int c = 0; c < use; c++, p += by)
                        {
                            if (tag == 3)
                                v += *(float *)p;
                            else if (by == 2)
                                v += *(short *)p / 32768f;
                            else if (by == 3)
                                v += ((p[0] << 8 | p[1] << 16 | p[2] << 24) >> 8) / 8388608f;
                            else
                                v += *(int *)p / 2147483648f;
                        }
                        v /= use;
                        if (float.IsNaN(v) || float.IsInfinity(v)) v = 0;
                        float a = v < 0 ? -v : v;
                        if (a > pk) pk = a;
                    }
                    ring[head] = v;
                    head = (head + 1) & (Size - 1);
                }
            }
            if (pk > 0.0002f)
            {
                bool was = Silent;
                Interlocked.Exchange(ref lastLoud, DateTime.UtcNow.Ticks);
                if (was) Sound.Set();
            }
        }
    }

    sealed class Frame
    {
        public float[] Bands = new float[0], Peaks = new float[0], Wave = new float[256];
        public float Level, Bass;
        public void CopyFrom(Frame o)
        {
            if (Bands.Length != o.Bands.Length)
            {
                Bands = new float[o.Bands.Length];
                Peaks = new float[o.Bands.Length];
            }
            Array.Copy(o.Bands, Bands, Bands.Length);
            Array.Copy(o.Peaks, Peaks, Peaks.Length);
            Array.Copy(o.Wave, Wave, Wave.Length);
            Level = o.Level;
            Bass = o.Bass;
        }
    }

    // FFT -> logarithmic bands -> smoothing over time and neighbors.
    sealed class Analyzer
    {
        const int Nf = 4096;
        readonly float[] buf = new float[Nf], win = new float[Nf], re = new float[Nf], im = new float[Nf], mag = new float[Nf / 2], cs = new float[Nf / 2],
                         sn = new float[Nf / 2];
        readonly int[] rev = new int[Nf];
        float[] raw = new float[0], tmp = new float[0], vel = new float[0], hold = new float[0];
        float agc = 0.8f;
        public readonly Frame Out = new Frame();

        public Analyzer()
        {
            for (int i = 0; i < Nf; i++)
            {
                win[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Nf));
                int r = 0;
                for (int b = 0; b < 12; b++)
                    if ((i >> b & 1) != 0) r |= 1 << (11 - b);
                rev[i] = r;
            }
            for (int i = 0; i < Nf / 2; i++)
            {
                cs[i] = (float)Math.Cos(-2 * Math.PI * i / Nf);
                sn[i] = (float)Math.Sin(-2 * Math.PI * i / Nf);
            }
        }

        public bool Settled
        {
            get
            {
                for (int i = 0; i < Out.Bands.Length; i++)
                    if (Out.Bands[i] > .002f || Out.Peaks[i] > .002f) return false;
                for (int i = 0; i < 256; i += 3)
                    if (Math.Abs(Out.Wave[i]) > .003f) return false;
                return true;
            }
        }

        void Fft()
        {
            for (int i = 0; i < Nf; i++)
            {
                int r = rev[i];
                re[r] = buf[i] * win[i];
                im[r] = 0;
            }
            for (int len = 2; len <= Nf; len <<= 1)
            {
                int half = len >> 1, step = Nf / len;
                for (int i = 0; i < Nf; i += len)
                    for (int j = 0, k = 0; j < half; j++, k += step)
                    {
                        int a = i + j, b = a + half;
                        float tr = re[b] * cs[k] - im[b] * sn[k], ti = re[b] * sn[k] + im[b] * cs[k];
                        re[b] = re[a] - tr;
                        im[b] = im[a] - ti;
                        re[a] += tr;
                        im[a] += ti;
                    }
            }
            for (int i = 0; i < Nf / 2; i++) mag[i] = (float)Math.Sqrt(re[i] * re[i] + im[i] * im[i]) * (4f / Nf);
        }

        public void Update(Capture cap, Settings s, float dt, bool silence)
        {
            int n = Math.Max(1, s.BandCount);
            if (raw.Length != n)
            {
                raw = new float[n];
                tmp = new float[n];
                vel = new float[n];
                hold = new float[n];
                Out.Bands = new float[n];
                Out.Peaks = new float[n];
            }
            bool quiet = silence || cap.Silent;
            if (!quiet)
            {
                cap.Latest(buf);
                Fft();
            }

            float sens = (float)(s.Sensitivity - .5) * 44, top = 0;
            double lo = s.FreqLo, hi = Math.Min(s.FreqHi, cap.Rate * .48), ratio = Math.Pow(hi / lo, 1.0 / n), binHz = (double)cap.Rate / Nf, f = lo;
            for (int i = 0; i < n; i++, f *= ratio)
            {
                if (quiet)
                {
                    raw[i] = 0;
                    continue;
                }
                double a = f / binHz, b = f * ratio / binHz;
                float m = 0;
                if (b - a < 1.5)
                    m = Interp((a + b) * .5); // smooth steps between bins in the narrow bass range
                else
                {
                    int x1 = Math.Min(Nf / 2 - 1, (int)Math.Ceiling(b));
                    for (int x = (int)a; x < x1; x++)
                        if (mag[x] > m) m = mag[x];
                }
                double db = 20 * Math.Log10(m + 1e-9) + 3.4 * Math.Log(f / 1000, 2);
                float v = (float)((db + sens + 66) / 52);
                raw[i] = v < 0 ? 0 : v;
                if (raw[i] > top) top = raw[i];
            }
            if (s.AutoGain)
            {
                if (top > agc)
                    agc += (top - agc) * (1 - (float)Math.Exp(-dt / .08f));
                else if (top > .12f)
                    agc += (top - agc) * (1 - (float)Math.Exp(-dt / 5f));
                agc = Math.Max(.35f, Math.Min(2.2f, agc));
            }
            else
                agc = 1;
            // With automatic gain, sensitivity also sets the peak height to aim for.
            float target = s.AutoGain ? (.62f + .6f * (float)s.Sensitivity) / agc : 1;
            for (int i = 0; i < n; i++)
            {
                float v = (float)Math.Pow(raw[i] * target, 1.75);
                raw[i] = v > 1 ? 1 : v;
            }
            float sp = .10f + .22f * (float)s.Smooth;
            for (int i = 0; i < n; i++) tmp[i] = raw[i] * (1 - 2 * sp) + sp * (raw[Math.Max(0, i - 1)] + raw[Math.Min(n - 1, i + 1)]);

            float up = 1 - (float)Math.Exp(-dt / (.008 + .055 * s.Smooth)), down = 1 - (float)Math.Exp(-dt / (.045 + .26 * s.Smooth)), sum = 0, bass = 0;
            int bn = Math.Max(1, n / 8);
            for (int i = 0; i < n; i++)
            {
                float c = Out.Bands[i], t = tmp[i];
                c += (t - c) * (t > c ? up : down);
                if (c < .0008f) c = 0;
                Out.Bands[i] = c;
                sum += c;
                if (i < bn) bass += c;
                if (c >= Out.Peaks[i])
                {
                    Out.Peaks[i] = c;
                    vel[i] = 0;
                    hold[i] = .28f;
                }
                else if (hold[i] > 0)
                    hold[i] -= dt;
                else
                {
                    vel[i] += 2.1f * dt;
                    Out.Peaks[i] = Math.Max(c, Out.Peaks[i] - vel[i] * dt);
                }
            }
            Out.Level = sum / n;
            Out.Bass = bass / bn;

            if (quiet)
            {
                float k = (float)Math.Exp(-dt / .08);
                for (int i = 0; i < 256; i++)
                {
                    Out.Wave[i] *= k;
                    if (Math.Abs(Out.Wave[i]) < .001f) Out.Wave[i] = 0;
                }
            }
            else
            {
                // Oscilloscope wave locked to the zero crossing
                int st = Nf - 1792 - 1, best = st;
                for (int i = st; i > st - 900; i--)
                    if (buf[i] <= 0 && buf[i + 1] > 0)
                    {
                        best = i;
                        break;
                    }
                float g = s.AutoGain ? 1.4f / agc * (.4f + 1.2f * (float)s.Sensitivity) : .4f + 2.4f * (float)s.Sensitivity,
                      k = 1 - (float)Math.Exp(-dt / (.006 + .05 * s.Smooth));
                for (int i = 0; i < 256; i++)
                {
                    int p = best + i * 7;
                    float v = 0;
                    for (int j = 0; j < 7; j++) v += buf[Math.Min(Nf - 1, p + j)];
                    v = (float)Math.Tanh(v / 7 * g);
                    Out.Wave[i] += (v - Out.Wave[i]) * k;
                }
            }
        }

        float Interp(double x)
        {
            int i = (int)x;
            float t = (float)(x - i);
            if (i < 1) return mag[1];
            if (i > Nf / 2 - 3) return 0;
            float a = mag[i - 1], b = mag[i], c = mag[i + 1], d = mag[i + 2];
            return Math.Max(0, b + .5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a))));
        }
    }
}
