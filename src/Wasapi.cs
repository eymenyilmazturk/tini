using System;
using System.Runtime.InteropServices;

namespace Tini
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom
    {
    }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out int n);
        [PreserveSig]
        int Item(int i, out IMMDevice d);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig]
        int OpenPropertyStore(int mode, out IPropertyStore s);
        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig]
        int GetState(out int s);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PROPKEY
    {
        public Guid F;
        public int P;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PROPVARIANT
    {
        public short vt, a, b, c;
        public IntPtr p, q;
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out int n);
        [PreserveSig]
        int GetAt(int i, out PROPKEY k);
        [PreserveSig]
        int GetValue(ref PROPKEY k, out PROPVARIANT v);
    }
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig]
        int Initialize(int mode, uint flags, long buf, long per, IntPtr fmt, IntPtr session);
        [PreserveSig]
        int GetBufferSize(out int n);
        [PreserveSig]
        int GetStreamLatency(out long l);
        [PreserveSig]
        int GetCurrentPadding(out int n);
        [PreserveSig]
        int IsFormatSupported(int mode, IntPtr f, out IntPtr c);
        [PreserveSig]
        int GetMixFormat(out IntPtr f);
        [PreserveSig]
        int GetDevicePeriod(out long a, out long b);
        [PreserveSig]
        int Start();
        [PreserveSig]
        int Stop();
        [PreserveSig]
        int Reset();
        [PreserveSig]
        int SetEventHandle(IntPtr h);
        [PreserveSig]
        int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig]
        int GetBuffer(out IntPtr data, out int frames, out int flags, IntPtr pos, IntPtr qpc);
        [PreserveSig]
        int ReleaseBuffer(int frames);
        [PreserveSig]
        int GetNextPacketSize(out int frames);
    }
}
