using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Kiyi;

public sealed record AppLoad(string Name, double Cpu, long Memory);
public sealed record Load(double Cpu, double Ram, long RamUsed, long RamTotal, double? Gpu, double? Disk, double Down, double Up, AppLoad? TopCpu, AppLoad? TopRam);

/// <summary>Sistem sayfası açıkken ölçüm yapar; kapanınca birkaç saniyede kendini durdurur.</summary>
public sealed class LoadProbe
{
    readonly App _app; readonly Dictionary<int, (string Name, long Time)> _last = new(); DateTime _seen, _sampled; int _busy; IntPtr _q, _gpu, _disk; long _rx = -1, _tx; DateTime _at;
    public Load? Now { get; private set; }
    public List<Load> History { get; } = new();
    public event Action? Changed;
    public LoadProbe(App app) => _app = app;
    public void SetDemo(List<Load> l) { History.AddRange(l); Now = l[^1]; }

    /// <summary>Sayfa açıkken sık sık çağrılır.</summary>
    public void Touch()
    {
        if (_app.Demo) return; var now = DateTime.UtcNow; bool first = now - _seen > TimeSpan.FromSeconds(6); _seen = now;
        if (now - _sampled < TimeSpan.FromSeconds(1.5) || Interlocked.Exchange(ref _busy, 1) == 1) return; _sampled = now;
        double cpu = _app.Status.Cpu; var ui = _app.Dispatcher;
        Task.Run(() =>
        {
            try { if (first) Reset(); var l = Sample(cpu); ui.BeginInvoke(() => { if (first) History.Clear(); Now = l; History.Add(l); if (History.Count > 60) History.RemoveAt(0); Changed?.Invoke(); }); }
            catch (Exception e) { Log.Write("sistem ölçümü", e); }
            finally { Volatile.Write(ref _busy, 0); }
        });
        _ = Idle(now);
    }
    async Task Idle(DateTime at)
    {
        await Task.Delay(8000); if (_seen > at || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try { Close(); _last.Clear(); } finally { Volatile.Write(ref _busy, 0); }
    }
    void Close() { if (_q != default) PdhCloseQuery(_q); _q = _gpu = _disk = default; }
    void Reset()
    {
        Close(); _rx = -1; _last.Clear(); if (PdhOpenQuery(null, default, out _q) != 0) { _q = default; return; }
        if (PdhAddEnglishCounter(_q, @"\GPU Engine(*engtype_3D)\Utilization Percentage", default, out _gpu) != 0) _gpu = default;
        if (PdhAddEnglishCounter(_q, @"\PhysicalDisk(_Total)\% Idle Time", default, out _disk) != 0) _disk = default;
        PdhCollectQueryData(_q); Processes(); Net(); Thread.Sleep(500); // oranlar iki ölçüm arasından çıkar
    }

    Load Sample(double cpu)
    {
        double? gpu = null, disk = null;
        if (_q != default && PdhCollectQueryData(_q) == 0)
        {
            if (_gpu != default && Values(_gpu) is { Count: > 0 } g) gpu = Math.Clamp(g.Sum() / 100, 0, 1);
            if (_disk != default && Values(_disk) is { Count: > 0 } d) disk = Math.Clamp(1 - d[0] / 100, 0, 1);
        }
        var m = new Native.MEMSTATUS { Length = (uint)Marshal.SizeOf<Native.MEMSTATUS>() }; Native.GlobalMemoryStatusEx(ref m);
        var (down, up) = Net(); var (c, r) = Processes(); long total = (long)m.TotalPhys, used = total - (long)m.AvailPhys;
        return new(cpu, total > 0 ? (double)used / total : 0, used, total, gpu, disk, down, up, c, r);
    }

    (double, double) Net()
    {
        long rx = 0, tx = 0;
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) && n.GetIPProperties().GatewayAddresses.Count > 0))
            { var s = n.GetIPStatistics(); rx += s.BytesReceived; tx += s.BytesSent; }
        }
        catch (NetworkInformationException) { return (0, 0); }
        var now = DateTime.UtcNow; var sec = (now - _at).TotalSeconds; var res = _rx < 0 || sec <= 0 ? (0, 0) : (Math.Max(0, (rx - _rx) / sec), Math.Max(0, (tx - _tx) / sec)); (_rx, _tx, _at) = (rx, tx, now); return res;
    }

    long _clock;
    /// <summary>Bütün süreçleri tek çağrıyla okur; süreç tutamacı açmak gerekmez.</summary>
    unsafe (AppLoad?, AppLoad?) Processes()
    {
        int size = 1 << 20; IntPtr buf = Marshal.AllocHGlobal(size);
        try
        {
            int rc; while ((rc = NtQuerySystemInformation(5, buf, size, out int need)) == unchecked((int)0xC0000004)) { Marshal.FreeHGlobal(buf); buf = default; size = Math.Max(size * 2, need + 65536); if (size > 64 << 20) return default; buf = Marshal.AllocHGlobal(size); }
            if (rc != 0) return default;
            long now = System.Diagnostics.Stopwatch.GetTimestamp(); double span = System.Diagnostics.Stopwatch.GetElapsedTime(_clock, now).Ticks * (double)Environment.ProcessorCount; _clock = now;
            var cpu = new Dictionary<string, (double C, long M)>(StringComparer.OrdinalIgnoreCase); var seen = new HashSet<int>();
            for (byte* p = (byte*)buf; ;)
            {
                int pid = (int)*(long*)(p + 80); var len = *(ushort*)(p + 56); var name = pid == 0 || *(char**)(p + 64) == null ? "" : new string(*(char**)(p + 64), 0, len / 2);
                if (name.Length > 0)
                {
                    long time = *(long*)(p + 40) + *(long*)(p + 48), priv = *(long*)(p + 8); seen.Add(pid); double d = _last.TryGetValue(pid, out var was) && was.Name == name ? Math.Max(0, time - was.Time) : 0; _last[pid] = (name, time);
                    if (name is not ("System" or "Memory Compression" or "Registry" or "Secure System")) { var o = cpu.GetValueOrDefault(name); cpu[name] = (o.C + d, o.M + priv); }
                }
                uint next = *(uint*)p; if (next == 0) break; p += next;
            }
            foreach (var k in _last.Keys.Where(k => !seen.Contains(k)).ToList()) _last.Remove(k); if (cpu.Count == 0) return default;
            AppLoad Make(KeyValuePair<string, (double C, long M)> x) => new(Friendly(x.Key), span > 0 ? Math.Clamp(x.Value.C / span, 0, 1) : 0, x.Value.M);
            return (Make(cpu.MaxBy(x => x.Value.C)), Make(cpu.MaxBy(x => x.Value.M)));
        }
        finally { if (buf != default) Marshal.FreeHGlobal(buf); }
    }
    static string Friendly(string exe) { var n = Path.GetFileNameWithoutExtension(exe); return n.Length > 1 && char.IsLower(n[0]) ? char.ToUpper(n[0], CultureInfo.InvariantCulture) + n[1..] : n; }

    // ---- Başarım sayaçları ----
    static unsafe List<double> Values(IntPtr counter)
    {
        var l = new List<double>(); int size = 0; if (PdhGetFormattedCounterArray(counter, 0x200, ref size, out _, default) != unchecked((int)0x800007D2) || size <= 0) return l;
        var b = Marshal.AllocHGlobal(size);
        try { if (PdhGetFormattedCounterArray(counter, 0x200, ref size, out int n, b) == 0) for (int i = 0; i < n; i++) { byte* p = (byte*)b + i * 24; if (*(uint*)(p + 8) is 0 or 1) l.Add(*(double*)(p + 16)); } }
        finally { Marshal.FreeHGlobal(b); }
        return l;
    }
    [DllImport("pdh", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string? src, IntPtr user, out IntPtr q);
    [DllImport("pdh", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
    [DllImport("pdh")] static extern int PdhCollectQueryData(IntPtr q);
    [DllImport("pdh", EntryPoint = "PdhGetFormattedCounterArrayW")] static extern int PdhGetFormattedCounterArray(IntPtr c, uint fmt, ref int size, out int count, IntPtr items);
    [DllImport("pdh")] static extern int PdhCloseQuery(IntPtr q);
    [DllImport("ntdll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int need);
}
