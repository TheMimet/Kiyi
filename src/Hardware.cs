using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Devices.Radios;

namespace Kiyi;

/// <summary>Bluetooth ve Wi-Fi vericilerini açıp kapatır.</summary>
public sealed class RadioService
{
    readonly Dispatcher _ui; List<Radio> _all = new(); DateTime _read;
    public event Action? Changed;
    public RadioService(Dispatcher ui) => _ui = ui;
    public bool Has(RadioKind k) => _all.Any(r => r.Kind == k);
    public bool On(RadioKind k) => _all.Any(r => r.Kind == k && r.State == RadioState.On);

    public async void Refresh()
    {
        if (DateTime.UtcNow - _read < TimeSpan.FromSeconds(5)) return; _read = DateTime.UtcNow;
        try
        {
            var l = (await Radio.GetRadiosAsync()).Where(r => r.Kind is RadioKind.Bluetooth or RadioKind.WiFi).ToList();
            foreach (var o in _all) o.StateChanged -= OnState; _all = l; foreach (var r in l) r.StateChanged += OnState; Changed?.Invoke();
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException or TypeLoadException) { Log.Write("vericiler okunamadı", e); }
    }
    void OnState(Radio r, object o) => _ui.BeginInvoke(() => Changed?.Invoke());

    /// <summary>Sorun varsa kullanıcıya gösterilecek açıklama.</summary>
    public async Task<string?> Toggle(RadioKind k)
    {
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return "Windows bu anahtarı değiştirmeye izin vermedi.";
            var to = On(k) ? RadioState.Off : RadioState.On; string? bad = null;
            foreach (var r in _all.Where(r => r.Kind == k)) if (await r.SetStateAsync(to) != RadioAccessStatus.Allowed) bad = "Anahtar değiştirilemedi.";
            Changed?.Invoke(); return bad;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException) { Log.Write("verici", e); return "Anahtar değiştirilemedi: " + e.Message; }
    }
}

/// <summary>Ekran parlaklığı: harici ekranlarda DDC/CI, dizüstü ekranında WMI. İkisi de yavaş olduğundan arka planda çalışır.</summary>
public sealed class BrightnessService
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PHYSICAL { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; }
    [DllImport("dxva2")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
    [DllImport("dxva2")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PHYSICAL[] l);
    [DllImport("dxva2")] static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
    [DllImport("dxva2")] static extern bool SetMonitorBrightness(IntPtr h, uint v);

    readonly Dispatcher _ui; readonly AutoResetEvent _go = new(false); double _want = -1; bool _read; Thread? _t; DateTime _last;
    public bool Available { get; private set; }
    public double Value { get; private set; }
    public event Action? Changed;
    public BrightnessService(Dispatcher ui) => _ui = ui;

    public void Refresh() { if (DateTime.UtcNow - _last < TimeSpan.FromSeconds(20)) return; _last = DateTime.UtcNow; Volatile.Write(ref _read, true); Kick(); }
    public void Set(double v) { Value = Math.Clamp(v, 0, 1); Volatile.Write(ref _want, Value); Kick(); }
    void Kick() { if (_t == null) { _t = new Thread(Loop) { IsBackground = true, Name = "Parlaklık" }; _t.Start(); } _go.Set(); }

    void Loop()
    {
        while (true)
        {
            _go.WaitOne();
            try
            {
                var w = Interlocked.Exchange(ref _want, -1); if (w >= 0) { Each((h, min, _, max) => SetMonitorBrightness(h, (uint)Math.Round(min + w * (max - min)))); Laptop(w); }
                if (_read) { _read = false; var l = new List<double>(); Each((_, min, cur, max) => { if (max > min) l.Add((double)(cur - min) / (max - min)); }); if (Laptop(null) is { } b) l.Insert(0, b); _ui.BeginInvoke(() => { Available = l.Count > 0; if (l.Count > 0) Value = l[0]; Changed?.Invoke(); }); }
            }
            catch (Exception e) { Log.Write("parlaklık", e); }
        }
    }
    static void Each(Action<IntPtr, uint, uint, uint> f)
    {
        var mons = new List<IntPtr>(); Native.EnumDisplayMonitors(default, default, (IntPtr m, IntPtr _, ref Native.RECT _, IntPtr _) => { mons.Add(m); return true; }, default);
        foreach (var m in mons)
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m, out var n) || n == 0) continue; var p = new PHYSICAL[n]; if (!GetPhysicalMonitorsFromHMONITOR(m, n, p)) continue;
            foreach (var x in p) { try { if (GetMonitorBrightness(x.Handle, out var a, out var c, out var b)) f(x.Handle, a, c, b); } finally { DestroyPhysicalMonitor(x.Handle); } }
        }
    }
    /// <summary>Dizüstü ekranı yoksa null. v verilirse ayarlar.</summary>
    static double? Laptop(double? v)
    {
        if (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)) return null;
        try
        {
            dynamic loc = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!)!; dynamic svc = loc.ConnectServer(".", "root\\wmi");
            if (v is { } x) { foreach (dynamic m in svc.ExecQuery("SELECT * FROM WmiMonitorBrightnessMethods")) m.WmiSetBrightness(0, (int)Math.Round(x * 100)); return x; }
            foreach (dynamic m in svc.ExecQuery("SELECT CurrentBrightness FROM WmiMonitorBrightness")) return (double)(int)m.CurrentBrightness / 100;
        }
        catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException) { }
        return null;
    }
}

/// <summary>Çentikte kısa süre görünen olaylar: Caps Lock, mikrofon, ses aygıtı, şarj.</summary>
public sealed class EventService
{
    [DllImport("user32")] static extern short GetKeyState(int k);
    readonly App _app; readonly DispatcherTimer _t; bool _caps, _mic, _plug, _low, _ready;
    public EventService(App app) { _app = app; _t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) }; _t.Tick += (_, _) => Tick(); app.Audio.DeviceChanged += n => Show("headphones", n, "Ses artık buradan geliyor", 2.6); }
    public static bool Caps => (GetKeyState(0x14) & 1) != 0;
    public void Start() => _t.Start();
    public void Stop() => _t.Stop();
    void Show(string icon, string a, string b, double s = 1.8) { if (SettingsStore.Current.Island.Events) _app.Island.ShowBanner(icon, a, b, null, s); }
    void Tick()
    {
        bool c = Caps, m = _app.Audio.MicMuted, p = _app.Status.Charging, low = _app.Status.HasBattery && !p && _app.Status.Battery <= 15;
        if (_ready)
        {
            if (c != _caps) Show("arrow-big-up", c ? "Caps Lock açık" : "Caps Lock kapalı", c ? "Harfler büyük yazılır" : "Harfler küçük yazılır");
            if (m != _mic) Show(m ? "mic-off" : "mic", m ? "Mikrofon kapalı" : "Mikrofon açık", m ? "Sesin karşıya gitmiyor" : "Sesin karşıya gidiyor");
            if (_app.Status.HasBattery && p != _plug) Show(p ? "plug" : "battery", p ? "Şarj oluyor" : "Pille çalışıyor", $"Pil %{_app.Status.Battery}");
            if (low && !_low) Show("battery", "Pil azaldı", $"%{_app.Status.Battery} kaldı", 5);
        }
        (_caps, _mic, _plug, _low) = (c, m, p, low); if (!_ready && _app.Audio.Ready) _ready = true;
    }
}
