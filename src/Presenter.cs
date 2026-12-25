using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Tini
{
    // Presents frames with DirectComposition. Since Windows 11 24H2, UpdateLayeredWindow no longer reaches the
    // screen for child windows of Progman; this is the way to get per-pixel transparency that works.
    sealed class Presenter : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct DESC
        {
            public int W, H, Format, Stereo, Samples, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags;
        }
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(
            IntPtr a, int type, IntPtr sw, uint flags, IntPtr lv, int n, int sdk, out IntPtr dev, out int level, out IntPtr ctx);
        [DllImport("dcomp.dll")]
        static extern int DCompositionCreateDevice(IntPtr dxgi, ref Guid iid, out IntPtr dev);

        delegate int Get1(IntPtr t, out IntPtr o);
        delegate int GetParentFn(IntPtr t, ref Guid iid, out IntPtr o);
        delegate int MakeChain(IntPtr t, IntPtr dev, ref DESC d, IntPtr output, out IntPtr sc);
        delegate int PresentFn(IntPtr t, int sync, int flags);
        delegate int GetBufferFn(IntPtr t, int i, ref Guid iid, out IntPtr o);
        delegate void Upload(IntPtr t, IntPtr res, int sub, IntPtr box, IntPtr data, int row, int depth);
        delegate int MakeTarget(IntPtr t, IntPtr hwnd, int top, out IntPtr o);
        delegate int Set1(IntPtr t, IntPtr v);
        delegate int Plain(IntPtr t);

        static T Fn<T>(IntPtr o, int slot)
            where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size), typeof(T));
        }
        static void Ok(int hr, string what)
        {
            if (hr < 0) throw new Exception(what + ": 0x" + hr.ToString("X8"));
        }

        readonly List<IntPtr> owned = new List<IntPtr>();
        readonly IntPtr chain, ctx;
        readonly Upload upload;
        readonly PresentFn present;
        readonly GetBufferFn getBuffer;
        public readonly int W, H;

        IntPtr Own(IntPtr p)
        {
            owned.Add(p);
            return p;
        }

        public Presenter(IntPtr hwnd, int w, int h)
        {
            W = w;
            H = h;
            try
            {
                IntPtr dev, p;
                int lv;
                if (D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out lv, out ctx) < 0)
                    Ok(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out lv, out ctx), "D3D11");
                Own(dev);
                Own(ctx);
                var g = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                Ok(Marshal.QueryInterface(dev, ref g, out p), "DXGI");
                IntPtr dxgi = Own(p);
                Ok(Fn<Get1>(dxgi, 7)(dxgi, out p), "Adapter");
                IntPtr ad = Own(p);
                g = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
                Ok(Fn<GetParentFn>(ad, 6)(ad, ref g, out p), "Fabrika");
                IntPtr fac = Own(p);
                var d = new DESC { W = w, H = h, Format = 87, Samples = 1, Usage = 0x20, Buffers = 2, Effect = 3, Alpha = 1 };
                Ok(Fn<MakeChain>(fac, 24)(fac, dev, ref d, IntPtr.Zero, out p), "SwapChain");
                chain = Own(p);
                g = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3");
                Ok(DCompositionCreateDevice(dxgi, ref g, out p), "DComp");
                IntPtr dc = Own(p);
                Ok(Fn<MakeTarget>(dc, 6)(dc, hwnd, 1, out p), "Hedef");
                IntPtr target = Own(p);
                Ok(Fn<Get1>(dc, 7)(dc, out p), "Visual");
                IntPtr visual = Own(p);
                Ok(Fn<Set1>(visual, 15)(visual, chain), "Content");
                Ok(Fn<Set1>(target, 3)(target, visual), "Root");
                Ok(Fn<Plain>(dc, 3)(dc), "Commit");
                upload = Fn<Upload>(ctx, 48);
                present = Fn<PresentFn>(chain, 8);
                getBuffer = Fn<GetBufferFn>(chain, 9);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // false: the graphics card was reset, the presenter must be rebuilt
        public bool Show(Surface s)
        {
            var g = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            IntPtr tex;
            if (getBuffer(chain, 0, ref g, out tex) < 0) return false;
            upload(ctx, tex, 0, IntPtr.Zero, s.Bits, s.W * 4, 0);
            Marshal.Release(tex);
            return present(chain, 0, 0) >= 0;
        }

        public void Dispose()
        {
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != IntPtr.Zero) Marshal.Release(owned[i]);
            owned.Clear();
        }
    }
}
