using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Kiyi;

/// <summary>Takvim bağlantısı. Google ve Outlook'un verdiği adres gizlidir; bu yüzden ayarlarla dışa aktarılmaz, veriler.json içinde durur.</summary>
public sealed class CalLink { public string Name { get; set; } = ""; public string Url { get; set; } = ""; }

/// <summary>Takvim bağlantılarını okur (yalnızca okur), etkinlik ve hatırlatıcı zamanı gelince haber verir.</summary>
public sealed class CalendarService
{
    const int MaxBytes = 20 << 20;
    readonly App _app; readonly DispatcherTimer _t; readonly Dictionary<string, List<CalEvent>> _by = new(); readonly HashSet<string> _told = new(), _rung = new(), _bad = new();
    DateTime _next; bool _busy, _again;
    public List<CalEvent> Events { get; private set; } = new();
    public event Action? Changed;
    UserData.Doc D => _app.Data.Data;
    public bool Failed(CalLink l) => _bad.Contains(l.Url);

    public CalendarService(App app)
    {
        _app = app; _t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) }; _t.Tick += (_, _) => { if (DateTime.UtcNow >= _next) Refresh(); Tell(); };
    }
    public void Start() { _t.Start(); Refresh(); }
    public void Stop() => _t.Stop();
    public void SetDemo(List<CalEvent> l) { Events = l; Changed?.Invoke(); }

    /// <summary>Uygun değilse null.</summary>
    public static string? Clean(string s)
    {
        s = s.Trim(); if (s.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) s = "https://" + s[9..];
        return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host.Contains('.') ? u.AbsoluteUri : null;
    }
    public static async Task<string> Download(string url)
    {
        using var r = await Web.Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead); r.EnsureSuccessStatusCode(); using var s = await r.Content.ReadAsStreamAsync(); using var m = new MemoryStream(); var b = new byte[81920]; int n;
        while ((n = await s.ReadAsync(b)) > 0) { m.Write(b, 0, n); if (m.Length > MaxBytes) throw new InvalidOperationException("takvim çok büyük"); }
        var t = Encoding.UTF8.GetString(m.GetBuffer(), 0, (int)m.Length); return t.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) ? t : throw new FormatException("takvim dosyası değil");
    }

    public async void Refresh()
    {
        if (_app.Demo) return; if (_busy) { _again = true; return; }
        _busy = true; _next = DateTime.UtcNow.AddMinutes(20); var links = D.Calendars.Select(c => c.Url).ToList();
        try
        {
            foreach (var u in links)
                try { var t = await Download(u); var a = DateTime.Today.AddDays(-70); _by[u] = await Task.Run(() => Ics.Parse(t, a, a.AddDays(500))); _bad.Remove(u); }
                catch (Exception e) when (Web.Expected(e)) { if (_bad.Add(u)) Log.Write("takvim okunamadı: " + e.GetType().Name); _next = DateTime.UtcNow.AddMinutes(3); }
        }
        finally { _busy = false; }
        Merge(); if (_again) { _again = false; Refresh(); }
    }
    void Merge()
    {
        var live = D.Calendars.Select(c => c.Url).ToHashSet(); foreach (var k in _by.Keys.Where(k => !live.Contains(k)).ToList()) _by.Remove(k); _bad.RemoveWhere(k => !live.Contains(k));
        Events = _by.Values.SelectMany(x => x).Distinct().OrderBy(e => e.Start.Date).ThenByDescending(e => e.AllDay).ThenBy(e => e.Start).ToList(); Changed?.Invoke();
    }
    public void Remove(CalLink l) { D.Calendars.Remove(l); _app.Data.Touch(); Merge(); }

    /// <summary>Çentik o an gösteremiyorsa (tam ekran, açık sayfa) haber kaybolmaz, uygun olunca gelir.</summary>
    void Tell()
    {
        var now = DateTime.Now; int lead = SettingsStore.Current.CalendarLead;
        foreach (var r in D.Reminders.Where(r => r.At <= now).OrderBy(r => r.At).ToList())
        {
            var key = r.Text + r.At.Ticks; if (_rung.Add(key)) System.Media.SystemSounds.Exclamation.Play();
            if (!_app.CanTell) return;
            _app.Tell("bell-ring", r.Text, (now - r.At).TotalMinutes < 2 ? "Hatırlatma" : $"Hatırlatma, {r.At.ToString(r.At.Date == now.Date ? "HH:mm" : "d MMMM HH:mm", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))}");
            _rung.Remove(key); if (r.Repeat == Repeat.Yok) D.Reminders.Remove(r); else r.At = ReminderText.Next(r.At, r.Repeat, now); _app.Data.Touch(); return; // sıradaki bir sonraki turda
        }
        if (lead <= 0) return;
        foreach (var e in Events.Where(e => !e.AllDay && e.Start > now && e.Start <= now.AddMinutes(lead)))
        {
            if (!_app.CanTell) return;
            if (!_told.Add(e.Title + e.Start.Ticks)) continue; int m = (int)Math.Ceiling((e.Start - now).TotalMinutes);
            _app.Tell("calendar", e.Title, $"{m} dakika sonra, {e.Start:HH:mm}" + (e.Place.Length > 0 ? $", {e.Place}" : "")); return;
        }
        if (_told.Count > 500) _told.Clear();
    }
}
