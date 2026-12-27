using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

using Kiyi.UI;

namespace Kiyi;

/// <summary>Saydam bir pencerenin hemen arkasında duran, arkasını bulanıklaştıran pencere.</summary>
public sealed class Glass : IDisposable
{
    delegate IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public uint Style; public Proc WndProc; public int A, B; public IntPtr Instance, Icon, Cursor, Background; public string? Menu; public string Name; }
    [StructLayout(LayoutKind.Sequential)] struct Accent { public int State, Flags; public uint Color; public int Animation; }
    [StructLayout(LayoutKind.Sequential)] struct Attr { public int Id; public IntPtr Data; public int Size; }
    [DllImport("user32", EntryPoint = "RegisterClassW", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClass(ref WNDCLASS c);
    [DllImport("user32", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32", EntryPoint = "DefWindowProcW")] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern int SetWindowCompositionAttribute(IntPtr h, ref Attr a);
    [DllImport("user32")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    [DllImport("gdi32")] static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32")] static extern IntPtr GetStockObject(int i);
    static readonly Proc _proc = DefWindowProc; static bool _registered;

    readonly IntPtr _h; (int, int, int, int, int) _at; uint _colour; bool _shown;
    public bool Works { get; }

    public Glass()
    {
        if (!_registered) { var c = new WNDCLASS { WndProc = _proc, Name = "KiyiCam", Background = GetStockObject(4) }; RegisterClass(ref c); _registered = true; }
        _h = CreateWindowEx((uint)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST), "KiyiCam", "", 0x80000000, 0, 0, 10, 10, default, default, default, default);
        Works = _h != default && Tint(1);
    }
    unsafe bool Tint(uint colour)
    {
        if (_colour == colour) return true; _colour = colour;
        var p = new Accent { State = 4, Color = colour }; var a = new Attr { Id = 19, Data = (IntPtr)(&p), Size = sizeof(Accent) };
        try { return SetWindowCompositionAttribute(_h, ref a) != 0; } catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>Verilen öğenin tam arkasına yerleşir.</summary>
    public void Follow(FrameworkElement e, IntPtr front, double radius)
    {
        if (!Works) return; if (!e.IsVisible || e.ActualWidth < 2 || PresentationSource.FromVisual(e) == null) { Hide(); return; }
        var a = e.PointToScreen(new Point(0, 0)); var b = e.PointToScreen(new Point(e.ActualWidth, e.ActualHeight)); int x = (int)Math.Round(a.X), y = (int)Math.Round(a.Y), w = (int)Math.Round(b.X) - x, h = (int)Math.Round(b.Y) - y, r = (int)Math.Round(radius * (b.X - a.X) / e.ActualWidth);
        var c = ((SolidColorBrush)Theme.Get("Solid")).Color; Tint(0x40000000u | (uint)c.B << 16 | (uint)c.G << 8 | c.R);
        var at = (x, y, w, h, r); if (at != _at) { _at = at; SetWindowRgn(_h, CreateRoundRectRgn(0, 0, w + 1, h + 1, r * 2, r * 2), true); }
        Native.SetWindowPos(_h, front, x, y, w, h, Native.SWP_NOACTIVATE | 0x40); _shown = true;
    }
    public void Hide() { if (!_shown) return; _shown = false; Native.ShowWindowAsync(_h, 0); }
    public void Dispose() => DestroyWindow(_h);
}
