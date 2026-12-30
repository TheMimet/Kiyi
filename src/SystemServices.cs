using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Kiyi;

/// <summary>Varsayılan hoparlör ve mikrofonun ses düzeyi (Core Audio).</summary>
public sealed class AudioService
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice? device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(in Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object? o);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr p);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr p);
        [PreserveSig] int GetChannelCount(out int c);
        [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float v, IntPtr ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, IntPtr ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float v, IntPtr ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2 { [PreserveSig] int GetAudioSessionControl(IntPtr g, uint f, out IntPtr c); [PreserveSig] int GetSimpleAudioVolume(IntPtr g, uint f, out IntPtr v); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator? e); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object? s); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int s); [PreserveSig] int GetDisplayName(out IntPtr s); [PreserveSig] int SetDisplayName(IntPtr s, IntPtr c); [PreserveSig] int GetIconPath(out IntPtr s); [PreserveSig] int SetIconPath(IntPtr s, IntPtr c);
        [PreserveSig] int GetGroupingParam(out Guid g); [PreserveSig] int SetGroupingParam(in Guid g, IntPtr c); [PreserveSig] int RegisterAudioSessionNotification(IntPtr p); [PreserveSig] int UnregisterAudioSessionNotification(IntPtr p);
        [PreserveSig] int GetSessionIdentifier(out IntPtr s); [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr s); [PreserveSig] int GetProcessId(out uint pid);
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume { [PreserveSig] int SetMasterVolume(float v, IntPtr c); [PreserveSig] int GetMasterVolume(out float v); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr c); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float v); }
    IAudioMeterInformation? _meter; string _meterFor = "";
    /// <summary>Çıkıştaki sesin o anki tepe düzeyi (0..1). Ses kaydedilmez, yalnızca düzeyi okunur. Ölçülemiyorsa null.</summary>
    public double? Peak()
    {
        if (_outId.Length == 0) return null;
        try
        {
            if (_meter == null || _meterFor != _outId) { _meterFor = _outId; _meter = OnDevice(d => d.Activate(typeof(IAudioMeterInformation).GUID, 23, default, out var o) == 0 ? o as IAudioMeterInformation : null); }
            if (_meter == null) return null; if (_meter.GetPeakValue(out var v) == 0) return v; _meter = null; return null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { _meter = null; return null; }
    }

    /// <summary>Varsayılan ses çıkışı değişti (ör. kulaklık bağlandı); yeni aygıtın adıyla.</summary>
    public event Action<string>? DeviceChanged;
    public bool Ready => _tick >= 0 || _timer.Interval.TotalSeconds > 1;

    static string NameOf(IMMDevice d)
    {
        if (d.OpenPropertyStore(0, out var p) != 0 || p == default) return "";
        var st = (Native.IPropertyStore)Marshal.GetObjectForIUnknown(p); Marshal.Release(p);
        try
        {
            var k = new Native.PROPERTYKEY { Fmt = new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Pid = 14 }; if (st.GetValue(k, out var v) != 0) return "";
            var s = v.Vt == 31 ? Marshal.PtrToStringUni(v.Ptr) ?? "" : ""; Native.PropVariantClear(ref v); return s;
        }
        finally { Marshal.ReleaseComObject(st); }
    }
    static T? OnDevice<T>(Func<IMMDevice, T?> f)
    {
        var en = (IMMDeviceEnumerator)new Enumerator(); IMMDevice? d = null;
        try { return en.GetDefaultAudioEndpoint(0, 1, out d) == 0 && d != null ? f(d) : default; } finally { if (d != null) Marshal.ReleaseComObject(d); Marshal.ReleaseComObject(en); }
    }

    /// <summary>Bir uygulamanın ses düzeyini değiştirir; o uygulama ses çalmıyorsa null.</summary>
    public double? NudgeApp(string exe, double delta)
    {
        try
        {
            return OnDevice<double?>(d =>
            {
                if (d.Activate(typeof(IAudioSessionManager2).GUID, 23, default, out var o) != 0 || o is not IAudioSessionManager2 m) return null; double? res = null;
                try
                {
                    if (m.GetSessionEnumerator(out var e) != 0 || e == null) return null;
                    try
                    {
                        e.GetCount(out var n);
                        for (int i = 0; i < n; i++)
                        {
                            if (e.GetSession(i, out var s) != 0 || s == null) continue;
                            try
                            {
                                if (s is not IAudioSessionControl2 c || c.GetProcessId(out var pid) != 0 || pid == 0 || !string.Equals(Native.ProcessInfo(pid).Path, exe, StringComparison.OrdinalIgnoreCase) || s is not ISimpleAudioVolume v || v.GetMasterVolume(out var now) != 0) continue;
                                res ??= Math.Clamp(Math.Round(now + delta, 2), 0, 1); v.SetMasterVolume((float)res.Value, default); if (delta > 0) v.SetMute(false, default);
                            }
                            finally { Marshal.ReleaseComObject(s); }
                        }
                    }
                    finally { Marshal.ReleaseComObject(e); }
                }
                finally { Marshal.ReleaseComObject(m); }
                return res;
            });
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { Log.Write("uygulama sesi", e); return null; }
    }

    readonly DispatcherTimer _timer;
    IAudioEndpointVolume? _out, _in; string _outId = "", _inId = ""; int _tick = -1; DateTime _own;
    public double Volume { get; private set; }
    public bool Muted { get; private set; }
    public bool MicMuted { get; private set; }
    public bool Available => _out != null || _demo;
    public bool HasMic => _in != null;
    bool _demo;
    /// <summary>true: değişiklik uygulamanın dışından geldi (klavye tuşu vb.).</summary>
    public event Action<bool>? Changed;

    public AudioService()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Poll();
    }
    public void Start() { Poll(); _timer.Start(); }

    static (IAudioEndpointVolume?, string) Open(int flow, string known)
    {
        var en = (IMMDeviceEnumerator)new Enumerator();
        IMMDevice? d = null;
        try
        {
            if (en.GetDefaultAudioEndpoint(flow, 1, out d) != 0 || d == null) return (null, "");
            d.GetId(out var id);
            if (id == known) return (null, id); // aynı aygıt: elimizdeki bağlantı geçerli
            return d.Activate(typeof(IAudioEndpointVolume).GUID, 23, default, out var o) == 0 ? (o as IAudioEndpointVolume, id) : (null, "");
        }
        finally { if (d != null) Marshal.ReleaseComObject(d); Marshal.ReleaseComObject(en); }
    }

    void Poll()
    {
        try
        {
            _tick++;
            bool deviceChanged = false;
            if (_tick % 12 == 0)
            {
                var (o, id) = Open(0, _outId);
                if (id != _outId) { deviceChanged = true; if (_outId.Length > 0 && id.Length > 0) { var name = OnDevice(NameOf); if (!string.IsNullOrEmpty(name)) DeviceChanged?.Invoke(name); } _out = o; _outId = id; }
                var (mi, mid) = Open(1, _inId); if (mid != _inId) { _in = mi; _inId = mid; }
            }
            if (_out == null) { if (deviceChanged) Changed?.Invoke(false); return; }
            if (_out.GetMasterVolumeLevelScalar(out var v) != 0 || _out.GetMute(out var m) != 0) { _outId = ""; _tick = -1; return; }
            bool mic = _in != null && _in.GetMute(out var mm) == 0 && mm;
            if (Math.Abs(v - Volume) < .004 && m == Muted && mic == MicMuted) return;
            bool outside = _tick > 0 && !deviceChanged && DateTime.UtcNow - _own > TimeSpan.FromMilliseconds(600) && (Math.Abs(v - Volume) >= .004 || m != Muted);
            Volume = v; Muted = m; MicMuted = mic;
            Changed?.Invoke(outside);
        }
        catch (Exception e) { if (_timer.Interval.TotalSeconds < 1) Log.Write("ses", e); _out = _in = null; _outId = _inId = ""; _tick = -1; _timer.Interval = TimeSpan.FromSeconds(10); return; }
        if (_timer.Interval.TotalSeconds > 1) _timer.Interval = TimeSpan.FromMilliseconds(250);
    }

    public void Set(double v)
    {
        v = Math.Clamp(v, 0, 1); _own = DateTime.UtcNow;
        _out?.SetMasterVolumeLevelScalar((float)v, default);
        if (Muted && v > 0) _out?.SetMute(false, default);
        Volume = v; if (v > 0) Muted = false; Changed?.Invoke(false);
    }
    public void ToggleMute() { _own = DateTime.UtcNow; Muted = !Muted; _out?.SetMute(Muted, default); Changed?.Invoke(false); }
    public void ToggleMic() { if (_in == null) return; MicMuted = !MicMuted; _in.SetMute(MicMuted, default); Changed?.Invoke(false); }
    public void SetDemo(double v) { _demo = true; Volume = v; Changed?.Invoke(false); }
}

public enum NetKind { Yok, Kablolu, Kablosuz }

public sealed class SystemStatus
{
    readonly DispatcherTimer _timer; long _idle, _total;
    public double Cpu { get; private set; }
    public double Ram { get; private set; }
    public bool HasBattery { get; private set; }
    public int Battery { get; private set; }
    public bool Charging { get; private set; }
    public NetKind Net { get; private set; }
    public event Action? Changed;

    public SystemStatus()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Poll();
        NetworkChange.NetworkAddressChanged += (_, _) => _timer.Dispatcher.BeginInvoke(ReadNet);
    }
    public void Start() { ReadNet(); Poll(); _timer.Start(); }

    void ReadNet()
    {
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up &&
                n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) &&
                n.GetIPProperties().GatewayAddresses.Count > 0).ToList();
            Net = up.Count == 0 ? NetKind.Yok : up.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) ? NetKind.Kablosuz : NetKind.Kablolu;
        }
        catch (NetworkInformationException e) { Log.Write("ağ durumu", e); }
        Changed?.Invoke();
    }

    void Poll()
    {
        if (Native.GetSystemTimes(out var i, out var k, out var u))
        {
            long total = k + u; // kernel süresi boşta süreyi de içerir
            if (_total > 0 && total > _total) Cpu = Math.Clamp(1 - (double)(i - _idle) / (total - _total), 0, 1);
            _idle = i; _total = total;
        }
        var m = new Native.MEMSTATUS { Length = (uint)Marshal.SizeOf<Native.MEMSTATUS>() };
        if (Native.GlobalMemoryStatusEx(ref m)) Ram = m.Load / 100.0;
        var p = System.Windows.Forms.SystemInformation.PowerStatus;
        HasBattery = (p.BatteryChargeStatus & (System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)) == 0 && p.BatteryLifePercent <= 1;
        Battery = (int)Math.Round(p.BatteryLifePercent * 100);
        Charging = p.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
        Changed?.Invoke();
    }
}

public static class WindowsActions
{
    const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool DarkMode => Registry.CurrentUser.OpenSubKey(Personalize)?.GetValue("AppsUseLightTheme") is int v && v == 0;
    public static void ToggleDarkMode() => SetDarkMode(!DarkMode);
    public static void SetDarkMode(bool dark)
    {
        int light = dark ? 0 : 1;
        using (var k = Registry.CurrentUser.CreateSubKey(Personalize)) { k.SetValue("AppsUseLightTheme", light); k.SetValue("SystemUsesLightTheme", light); }
        Native.SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, default, "ImmersiveColorSet", 2, 300, out _);
    }

    public static string? AccentColor()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
        return k?.GetValue("AccentColor") is int abgr ? $"#{abgr & 0xFF:X2}{(abgr >> 8) & 0xFF:X2}{(abgr >> 16) & 0xFF:X2}" : null;
    }

    static string LinkFile => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Kıyı.lnk");
    /// <summary>Windows'un Başlat menüsündeki Kıyı kısayolu.</summary>
    public static bool StartMenu
    {
        get => System.IO.File.Exists(LinkFile);
        set { if (value) StartMenuAt(Environment.ProcessPath!); else try { System.IO.File.Delete(LinkFile); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { Log.Write("kısayol silinemedi", e); } }
    }
    public static bool StartMenuAt(string exe)
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!; dynamic l = shell.CreateShortcut(LinkFile);
            l.TargetPath = exe; l.WorkingDirectory = System.IO.Path.GetDirectoryName(exe); l.IconLocation = exe + ",0"; l.Description = "Kıyı"; l.Save(); return true;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or System.IO.IOException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { Log.Write("kısayol oluşturulamadı", e); return false; }
    }
    public static void AutostartAt(string exe) { using var k = Registry.CurrentUser.CreateSubKey(RunKey); k.SetValue("Kiyi", $"\"{exe}\""); }
    public static bool Autostart
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Kiyi") is string s && s.Contains(Environment.ProcessPath ?? "?", StringComparison.OrdinalIgnoreCase); }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("Kiyi", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("Kiyi", false);
        }
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string? root, uint flags);
    [StructLayout(LayoutKind.Sequential)] struct BIN { public int Size; public long Bytes, Items; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string? root, ref BIN i);
    /// <summary>Windows'un kendi onay penceresiyle boşaltır.</summary>
    public static string? EmptyBin()
    {
        var b = new BIN { Size = Marshal.SizeOf<BIN>() }; if (SHQueryRecycleBin(null, ref b) == 0 && b.Items == 0) return "Geri Dönüşüm Kutusu zaten boş.";
        var t = new System.Threading.Thread(() => SHEmptyRecycleBin(default, null, 0)) { IsBackground = true, Name = "Çöp kutusu" }; t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); return null;
    }

    /// <summary>Uygulama, dosya ya da ms-settings: adresi açar. Hata varsa kullanıcıya gösterilecek metni döndürür.</summary>
    public static string? Open(string target, string? args = null)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, Arguments = args ?? "" })?.Dispose(); return null; }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return null; } // kullanıcı UAC'de vazgeçti
        catch (Exception e) { Log.Write("açılamadı: " + target, e); return "Açılamadı: " + e.Message; }
    }

    public static string? Launch(PinnedApp a, string? file = null)
    {
        if (file != null && File.Exists(a.Path)) return Open(a.Path, $"\"{file}\"");
        // Kimlikle açmak, kısayoldaki parametreleri de korur (Discord gibi uygulamalarda gerekli).
        if (a.AppId.Length > 0) return Open("explorer.exe", "\"shell:AppsFolder\\" + a.AppId + "\"");
        return a.Path.Length > 0 ? Open(a.Path) : "Uygulama bulunamadı";
    }
}

public sealed class TodoItem { public string Text { get; set; } = ""; public bool Done { get; set; } }

/// <summary>Kısa adıyla Başlat'tan çağrılan metin ya da site.</summary>
public sealed class Snip { public string Name { get; set; } = ""; public string Text { get; set; } = ""; }
/// <summary>Sabitlenen pano öğesi: metin ya da pano klasöründeki bir resim.</summary>
public sealed class SavedClip { public string Text { get; set; } = ""; public string Image { get; set; } = ""; }

/// <summary>Pano geçmişindeki bir öğe. Sabitlenmedikçe yalnızca bellekte durur.</summary>
public sealed class Clip
{
    public string? Text; public byte[]? Png; public string File = ""; public string Hash = ""; public bool Pinned; public System.Windows.Media.Imaging.BitmapSource? Thumb; public string Size = "";
    public bool IsImage => Text == null;
    public byte[]? Bytes() { if (Png != null) return Png; try { return System.IO.File.ReadAllBytes(File); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }
}

/// <summary>Notlar, yapılacaklar, raf, hazır metinler (diskte) ve pano geçmişi (sabitlenenler dışında yalnızca bellekte).</summary>
public sealed class UserData
{
    public sealed class Doc { public string Note { get; set; } = ""; public List<TodoItem> Todos { get; set; } = new(); public List<string> Shelf { get; set; } = new(); public List<CalLink> Calendars { get; set; } = new(); public List<Reminder> Reminders { get; set; } = new(); public List<Snip> Snips { get; set; } = new(); public List<SavedClip> Clips { get; set; } = new(); }
    static string File_ => Path.Combine(SettingsStore.Folder, "veriler.json");
    static string ClipDir => Path.Combine(SettingsStore.Folder, "pano");
    readonly DispatcherTimer _save;
    public Doc Data { get; private set; } = new();
    /// <summary>En yenisi başta.</summary>
    public List<Clip> Clips { get; } = new();
    public event Action? Changed;

    public UserData()
    {
        _save = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(600) };
        _save.Tick += (_, _) => Flush();
    }
    public void Load()
    {
        Data = SettingsStore.ReadJson<Doc>(File_) ?? new(); Data.Todos ??= new(); Data.Shelf ??= new(); Data.Note ??= ""; Data.Calendars ??= new(); Data.Reminders ??= new(); Data.Snips = (Data.Snips ?? new()).Where(x => x is { Name.Length: > 0, Text.Length: > 0 }).ToList(); Data.Clips ??= new();
        foreach (var c in Data.Clips.Where(c => c != null))
        {
            if (!string.IsNullOrEmpty(c.Text)) Clips.Add(new Clip { Text = c.Text, Pinned = true });
            else if (!string.IsNullOrEmpty(c.Image) && Path.Combine(ClipDir, Path.GetFileName(c.Image)) is var f && File.Exists(f)) Clips.Add(new Clip { File = f, Hash = Path.GetFileNameWithoutExtension(f), Pinned = true });
        }
    }
    public void Touch(bool notify = true) { _save.Stop(); _save.Start(); if (notify) Changed?.Invoke(); }
    public void Flush() { if (!_save.IsEnabled) return; _save.Stop(); SettingsStore.WriteJson(File_, Data); }

    public void AddClip(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length > 100_000) return;
        Add(Clips.FirstOrDefault(c => c.Text == s) ?? new Clip { Text = s });
    }
    public void AddClip(byte[] png, System.Windows.Media.Imaging.BitmapSource thumb, string size)
    {
        var h = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png))[..24].ToLowerInvariant();
        Add(Clips.FirstOrDefault(c => c.Hash == h) ?? new Clip { Png = png, Hash = h, Thumb = thumb, Size = size });
    }
    void Add(Clip c)
    {
        Clips.Remove(c); Clips.Insert(0, c);
        // Resimler çok yer tutar: en çok 12 tane ve toplam 60 MB.
        int text = 0, img = 0; long bytes = 0; Clips.RemoveAll(x => !x.Pinned && (x.IsImage ? ++img > 12 || (bytes += x.Png?.Length ?? 0) > 60_000_000 && x != c : ++text > 50)); Changed?.Invoke();
    }
    public void ClearClips() { Clips.RemoveAll(c => !c.Pinned); Changed?.Invoke(); }
    public void RemoveClip(Clip c) { if (c.Pinned) PinClip(c, false); Clips.Remove(c); Changed?.Invoke(); }
    /// <summary>Sabitlenen öğe diske yazılır, sabitlemesi kalkınca silinir.</summary>
    public string? PinClip(Clip c, bool on)
    {
        if (c.Pinned == on) return null;
        try
        {
            if (c.IsImage)
            {
                if (on) { Directory.CreateDirectory(ClipDir); c.File = Path.Combine(ClipDir, c.Hash + ".png"); File.WriteAllBytes(c.File, c.Png!); c.Png = null; }
                else { c.Png = c.Bytes(); if (File.Exists(c.File)) File.Delete(c.File); c.File = ""; }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("pano sabitleme", e); return "Pano öğesi kaydedilemedi: " + e.Message; }
        c.Pinned = on; Data.Clips = Clips.Where(x => x.Pinned).Select(x => new SavedClip { Text = x.Text ?? "", Image = x.IsImage ? Path.GetFileName(x.File) : "" }).ToList(); Touch(); return null;
    }
    public void AddShelf(IEnumerable<string> files)
    {
        foreach (var f in files) if (!Data.Shelf.Contains(f, StringComparer.OrdinalIgnoreCase)) Data.Shelf.Insert(0, f);
        Touch();
    }
}

public sealed class TimerService
{
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(250) };
    DateTime _end; TimeSpan _left;
    public bool Active { get; private set; }
    public bool Paused { get; private set; }
    public string Label { get; private set; } = "";
    public TimeSpan Total { get; private set; }
    public TimeSpan Left => !Active ? default : Paused ? _left : _end - DateTime.UtcNow is var d && d > TimeSpan.Zero ? d : default;
    public event Action? Changed;
    public event Action<string>? Finished;
    public TimerService() => _t.Tick += (_, _) =>
    {
        if (Left <= TimeSpan.Zero) { var l = Label; Cancel(); Finished?.Invoke(l); } else Changed?.Invoke();
    };
    public void Start(TimeSpan d, string label) { Active = true; Paused = false; Label = label; Total = d; _end = DateTime.UtcNow + d; _t.Start(); Changed?.Invoke(); }
    public void TogglePause()
    {
        if (!Active) return;
        if (Paused) { _end = DateTime.UtcNow + _left; Paused = false; _t.Start(); } else { _left = Left; Paused = true; _t.Stop(); }
        Changed?.Invoke();
    }
    public void Cancel() { Active = false; Paused = false; _t.Stop(); Changed?.Invoke(); }
}
