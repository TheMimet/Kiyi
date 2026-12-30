using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Kiyi;

public static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; public int W => R - L; public int H => B - T; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int Size; public IntPtr Hwnd; public uint Msg; public uint Edge; public RECT Rc; public IntPtr Param; }
    [StructLayout(LayoutKind.Sequential)] public struct MEMSTATUS { public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPpm, YPpm, ClrUsed, ClrImportant; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAP { public int Type, Width, Height, WidthBytes; public short Planes, BitsPixel; public IntPtr Bits; }
    [StructLayout(LayoutKind.Sequential)] public struct PROPERTYKEY { public Guid Fmt; public uint Pid; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] public struct PROPVARIANT { [FieldOffset(0)] public ushort Vt; [FieldOffset(8)] public IntPtr Ptr; }

    public delegate bool EnumProc(IntPtr h, IntPtr l);

    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint Size, Time; }
    [DllImport("user32")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    /// <summary>Son fare ya da klavye hareketinden beri geçen süre.</summary>
    public static TimeSpan IdleTime() { var i = new LASTINPUTINFO { Size = 8 }; return GetLastInputInfo(ref i) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - i.Time)) : TimeSpan.Zero; }
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc p, IntPtr l);
    public delegate bool MonitorProc(IntPtr mon, IntPtr dc, ref RECT r, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLong(IntPtr h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLong(IntPtr h, int i, IntPtr v);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int he, uint flags);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
    [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] public static extern bool RegisterShellHookWindow(IntPtr h);
    [DllImport("user32")] public static extern bool DeregisterShellHookWindow(IntPtr h);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")] public static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32")] public static extern bool RemoveClipboardFormatListener(IntPtr h);
    [DllImport("user32")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr res);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint ms, out IntPtr res);
    [DllImport("user32")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32", EntryPoint = "GetClassLongPtrW")] public static extern IntPtr GetClassLong(IntPtr h, int i);
    [DllImport("user32")] public static extern bool LockWorkStation();
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
    [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")] public static extern int DwmGetWindowRect(IntPtr h, int a, out RECT v, int size);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
    [StructLayout(LayoutKind.Sequential)] public struct THUMBPROPS { public uint Flags; public RECT Dest, Source; public byte Opacity; [MarshalAs(UnmanagedType.Bool)] public bool Visible, ClientOnly; }
    [DllImport("dwmapi")] public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr id);
    [DllImport("dwmapi")] public static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi")] public static extern int DwmQueryThumbnailSourceSize(IntPtr id, out SIZE s);
    [DllImport("dwmapi")] public static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMBPROPS p);
    [DllImport("shell32")] public static extern UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
    [DllImport("powrprof")] public static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
    [DllImport("kernel32")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint f, StringBuilder s, ref int n);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);
    [DllImport("psapi")] public static extern bool EmptyWorkingSet(IntPtr process);
    [DllImport("kernel32")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] public static extern bool GlobalMemoryStatusEx(ref MEMSTATUS m);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32")] public static extern int GetObject(IntPtr h, int n, out BITMAP b);
    [DllImport("gdi32")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
    [DllImport("user32")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = true)]
    public static extern int SHCreateItemFromParsingName(string path, IntPtr bc, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object? o);
    [DllImport("shell32")] public static extern int SHGetPropertyStoreForWindow(IntPtr h, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object? o);
    [DllImport("ole32")] public static extern int PropVariantClear(ref PROPVARIANT v);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm); }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
        [PreserveSig] int GetValue(in PROPERTYKEY k, out PROPVARIANT v);
        [PreserveSig] int SetValue(in PROPERTYKEY k, in PROPVARIANT v);
        [PreserveSig] int Commit();
    }

    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TOPMOST = 8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_ASYNC = 0x4000;
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    public static string Title(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
    public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    public static long ExStyle(IntPtr h) => GetWindowLong(h, GWL_EXSTYLE).ToInt64();
    public static void SetExStyle(IntPtr h, long add, long remove = 0) =>
        SetWindowLong(h, GWL_EXSTYLE, new IntPtr((ExStyle(h) | add) & ~remove));
    public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14, out var v, 4) == 0 && v != 0;

    public static MONITORINFO MonitorInfo(IntPtr m) { var i = new MONITORINFO { Size = sizeof(MONITORINFO) }; GetMonitorInfo(m, ref i); return i; }
    public static double Scale(IntPtr m) => GetDpiForMonitor(m, 0, out var x, out _) == 0 && x > 0 ? x / 96.0 : 1;
    public static IntPtr PrimaryMonitor() => MonitorFromPoint(default, 1);

    public static (string? Path, string? AppId) ProcessInfo(uint pid)
    {
        var h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return (null, null);
        try
        {
            int n = 1024; var s = new StringBuilder(n);
            string? path = QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null;
            int m = 256; var a = new StringBuilder(m);
            string? id = null;
            try { if (GetApplicationUserModelId(h, ref m, a) == 0) id = a.ToString(); } catch (EntryPointNotFoundException) { }
            return (path, id);
        }
        finally { CloseHandle(h); }
    }

    static readonly Guid IidStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
    static readonly PROPERTYKEY KeyAppId = new() { Fmt = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = 5 };
    public static string? WindowAppId(IntPtr h)
    {
        if (SHGetPropertyStoreForWindow(h, IidStore, out var o) != 0 || o is not IPropertyStore st) return null;
        try
        {
            if (st.GetValue(KeyAppId, out var v) != 0) return null;
            var r = v.Vt == 31 ? Marshal.PtrToStringUni(v.Ptr) : null;
            PropVariantClear(ref v);
            return string.IsNullOrEmpty(r) ? null : r;
        }
        finally { Marshal.ReleaseComObject(o); }
    }

    /// <summary>Pencereyi öne getirir; simge durumundaysa açar.</summary>
    public static void Activate(IntPtr h)
    {
        if (IsIconic(h)) ShowWindowAsync(h, 9);
        // Windows, son girdiyi almayan sürecin öne pencere getirmesini engeller; boş bir Alt dokunuşu bunu açar.
        if (!SetForegroundWindow(h)) { keybd_event(0x12, 0, 0, default); keybd_event(0x12, 0, 2, default); SetForegroundWindow(h); }
    }
    public static void Minimize(IntPtr h) => ShowWindowAsync(h, 6);
    public static void Close(IntPtr h) => PostMessage(h, 0x112, new IntPtr(0xF060), default);

    public static void Press(params byte[] keys)
    {
        foreach (var k in keys) keybd_event(k, 0, 0, default);
        for (int i = keys.Length - 1; i >= 0; i--) keybd_event(keys[i], 0, 2, default);
    }
}
