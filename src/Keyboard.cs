using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Kiyi;

/// <summary>
/// Windows tuşu ve Win+1…9. Tuşu yakalayan kod geç yanıt verirse Windows onu sessizce kaldırır;
/// bu yüzden kendi iş parçacığında, hiç beklemeden çalışır ve kendini düzenli yeniler.
/// </summary>
public sealed class WinKeyHook
{
    delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct KBD { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr Hwnd; public uint Message; public IntPtr W, L; public uint Time; public int X, Y; }
    [DllImport("user32", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr p);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? n);

    readonly Dispatcher _ui; readonly Proc _proc; Thread? _thread; uint _tid; IntPtr _hook;
    bool _held, _alone; uint _which, _eaten;
    public volatile bool OpenStart, Numbers;
    public bool Installed => _hook != default;
    public bool WasInstalled { get; private set; }
    public event Action? Start;
    /// <summary>0 tabanlı sıra.</summary>
    public event Action<int>? Number;
    public WinKeyHook(Dispatcher ui) { _ui = ui; _proc = Hook; }

    public void Apply(bool start, bool numbers) { OpenStart = start; Numbers = numbers; if (start || numbers) Run(); else Stop(); }
    void Run()
    {
        if (_thread != null) return; using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _tid = GetCurrentThreadId(); _held = false; _eaten = 0; Install(); SetTimer(default, default, 30000, default); ready.Set();
            while (GetMessage(out var m, default, 0, 0) > 0) if (m.Message == 0x113 && !_held) Install(); // WM_TIMER
            if (_hook != default) UnhookWindowsHookEx(_hook); _hook = default;
        }) { IsBackground = true, Name = "Windows tuşu", Priority = ThreadPriority.Highest };
        _thread.Start(); ready.Wait(2000);
    }
    void Install() { var old = _hook; _hook = SetWindowsHookEx(13, _proc, GetModuleHandle(null), 0); if (old != default) UnhookWindowsHookEx(old); if (_hook != default) WasInstalled = true; else Log.Write("Windows tuşu yakalanamadı: " + Marshal.GetLastWin32Error()); }
    public void Stop() { if (_thread == null) return; PostThreadMessage(_tid, 0x12, default, default); _thread.Join(1000); _thread = null; }

    /// <summary>Win bırakılmadan önce boş bir tuş araya girerse Windows kendi Başlat'ını açmaz.</summary>
    static void Mask() { Native.keybd_event(0xE8, 0, 0, default); Native.keybd_event(0xE8, 0, 2, default); }

    IntPtr Hook(int code, IntPtr w, IntPtr l)
    {
        if (code < 0) return CallNextHookEx(_hook, code, w, l);
        var k = Marshal.PtrToStructure<KBD>(l); bool down = w == 0x100 || w == 0x104;
        if ((k.Flags & 0x10) != 0) return CallNextHookEx(_hook, code, w, l); // başka uygulamanın ürettiği tuşlara karışma
        if (k.Vk is 0x5B or 0x5C)
        {
            if (down) { if (!_held) { _held = true; _alone = true; _which = k.Vk; } }
            else if (_held && k.Vk == _which) { _held = false; if (_alone && OpenStart) { Mask(); _ui.BeginInvoke(() => Start?.Invoke()); } }
        }
        else if (_held && down)
        {
            // Win+L gibi durumlarda bırakma olayı hiç gelmeyebilir.
            if ((Native.GetAsyncKeyState((int)_which) & 0x8000) == 0) _held = false;
            else
            {
                _alone = false;
                if (Numbers && k.Vk is >= 0x31 and <= 0x39 && !Down(0x10) && !Down(0x11) && !Down(0x12))
                { if (_eaten != k.Vk) { _eaten = k.Vk; Mask(); int n = (int)k.Vk - 0x31; _ui.BeginInvoke(() => Number?.Invoke(n)); } return 1; }
            }
        }
        else if (!down && _eaten == k.Vk && _eaten != 0) { _eaten = 0; return 1; }
        return CallNextHookEx(_hook, code, w, l);
    }
    static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
}
