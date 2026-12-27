using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Kiyi;

public sealed record CalEvent(DateTime Start, DateTime End, bool AllDay, string Title, string Place)
{
    public bool On(DateTime day) => Start < day.Date.AddDays(1) && (End > day.Date || Start >= day.Date);
}

/// <summary>iCalendar (.ics) okuyucu: yinelenen, taşınan ve iptal edilen etkinlikleri verilen aralığa açar.</summary>
public static class Ics
{
    sealed class Item
    {
        public string Uid = "", Title = "", Place = "", Rule = ""; public DateTime Start, End, RecurrenceId; public TimeZoneInfo? Zone; public bool AllDay, HasStart, HasEnd, Cancelled, Moved; public TimeSpan? Length;
        public readonly HashSet<DateTime> Skip = new(); public readonly List<DateTime> Extra = new();
    }

    public static List<CalEvent> Parse(string text, DateTime from, DateTime to)
    {
        var items = new List<Item>(); Item? cur = null; int inner = 0;
        foreach (var line in Unfold(text))
        {
            int c = Colon(line); if (c <= 0) continue;
            var head = line[..c].Split(';'); var name = head[0].ToUpperInvariant(); var val = line[(c + 1)..];
            if (name == "BEGIN") { if (val.Trim().Equals("VEVENT", StringComparison.OrdinalIgnoreCase)) { cur = new(); inner = 0; } else if (cur != null) inner++; continue; }
            if (name == "END") { if (val.Trim().Equals("VEVENT", StringComparison.OrdinalIgnoreCase)) { if (cur is { HasStart: true }) items.Add(cur); cur = null; } else if (cur != null) inner--; continue; }
            if (cur == null || inner > 0) continue; // VALARM gibi iç bölümler
            string P(string k) => head.Skip(1).FirstOrDefault(h => h.StartsWith(k + "=", StringComparison.OrdinalIgnoreCase))?[(k.Length + 1)..].Trim('"') ?? "";
            switch (name)
            {
                case "UID": cur.Uid = val; break;
                case "SUMMARY": cur.Title = Text(val); break;
                case "LOCATION": cur.Place = Text(val); break;
                case "STATUS": cur.Cancelled = val.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase); break;
                case "RRULE": cur.Rule = val.ToUpperInvariant(); break;
                case "DURATION": cur.Length = Duration(val); break;
                case "DTSTART": if (Date(val, P("TZID"), out var s, out var z, out var day)) { cur.Start = s; cur.Zone = z; cur.AllDay = day; cur.HasStart = true; } break;
                case "DTEND": if (Date(val, P("TZID"), out var e, out var ez, out _)) { cur.End = Local(e, ez); cur.HasEnd = true; } break;
                case "RECURRENCE-ID": if (Date(val, P("TZID"), out var r, out var rz, out _)) { cur.RecurrenceId = Local(r, rz); cur.Moved = true; } break;
                case "EXDATE": foreach (var x in val.Split(',')) if (Date(x, P("TZID"), out var d, out var dz, out _)) cur.Skip.Add(Local(d, dz)); break;
                case "RDATE": foreach (var x in val.Split(',')) if (Date(x, P("TZID"), out var d, out var dz, out _)) cur.Extra.Add(Local(d, dz)); break;
            }
        }
        var moved = items.Where(i => i.Moved).Select(i => (i.Uid, i.RecurrenceId)).ToHashSet(); var res = new List<CalEvent>();
        foreach (var i in items)
        {
            if (i.Cancelled) continue;
            var first = Local(i.Start, i.Zone); var len = i.HasEnd ? i.End - first : i.Length ?? (i.AllDay ? TimeSpan.FromDays(1) : TimeSpan.Zero); if (len < TimeSpan.Zero) len = TimeSpan.Zero;
            var starts = i.Moved || i.Rule.Length == 0 ? new[] { first }.AsEnumerable() : Expand(i.Start, i.Rule, i.Zone, to).Select(d => Local(d, i.Zone));
            foreach (var s in starts.Concat(i.Extra).Distinct())
            {
                if (s >= to || s + len < from || s + len == from && len > TimeSpan.Zero || i.Skip.Contains(s) || i.AllDay && i.Skip.Contains(s.Date) || !i.Moved && moved.Contains((i.Uid, s))) continue;
                res.Add(new(s, s + len, i.AllDay, i.Title.Length > 0 ? i.Title : "Adsız etkinlik", i.Place));
            }
        }
        return res.OrderBy(e => e.Start.Date).ThenByDescending(e => e.AllDay).ThenBy(e => e.Start).ThenBy(e => e.Title, StringComparer.CurrentCulture).ToList();
    }

    static IEnumerable<string> Unfold(string text)
    {
        StringBuilder? b = null;
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.TrimEnd('\r');
            if (l.Length > 0 && l[0] is ' ' or '\t') { b?.Append(l, 1, l.Length - 1); continue; }
            if (b is { Length: > 0 }) yield return b.ToString(); b = new StringBuilder(l);
        }
        if (b is { Length: > 0 }) yield return b.ToString();
    }
    /// <summary>Tırnak içindeki iki nokta ayırıcı değildir.</summary>
    static int Colon(string l) { bool q = false; for (int i = 0; i < l.Length; i++) { if (l[i] == '"') q = !q; else if (l[i] == ':' && !q) return i; } return -1; }
    static string Text(string s) => Regex.Replace(s, @"\\([nN\\;,])", m => m.Groups[1].Value is "n" or "N" ? " " : m.Groups[1].Value).Trim();

    static bool Date(string v, string tz, out DateTime d, out TimeZoneInfo? zone, out bool day)
    {
        v = v.Trim(); zone = null; day = v.Length == 8;
        if (day) return DateTime.TryParseExact(v, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        if (v.EndsWith('Z')) { zone = TimeZoneInfo.Utc; v = v[..^1]; } else if (tz.Length > 0) zone = Zone(tz);
        return DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
    }
    /// <summary>Tanınmayan saat dilimi yerel saat sayılır.</summary>
    static TimeZoneInfo? Zone(string id) => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var z) ? z : null;
    static DateTime Local(DateTime d, TimeZoneInfo? z)
    {
        if (z == null) return d;
        if (z.IsInvalidTime(d)) d = d.AddHours(1); // yaz saatine geçişte atlanan saat
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(d, z, TimeZoneInfo.Local), DateTimeKind.Unspecified);
    }
    static TimeSpan? Duration(string s)
    {
        var m = Regex.Match(s.Trim(), @"^([+-])?P(?:(\d+)W)?(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?$"); if (!m.Success) return null;
        int N(int i) => int.TryParse(m.Groups[i].Value, out var n) ? Math.Min(n, 10000) : 0;
        return new TimeSpan(N(2) * 7 + N(3), N(4), N(5), N(6));
    }

    static readonly string[] Days = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };
    /// <summary>Başlangıcı kendi saat diliminde alır; yaz saati geçişlerinde etkinliğin saati kaymaz.</summary>
    static IEnumerable<DateTime> Expand(DateTime start, string rule, TimeZoneInfo? zone, DateTime to)
    {
        var r = rule.Split(';').Select(x => x.Split('=', 2)).Where(x => x.Length == 2).GroupBy(x => x[0]).ToDictionary(g => g.Key, g => g.First()[1]);
        string G(string k) => r.TryGetValue(k, out var v) ? v : "";
        int[] Ints(string k) => G(k).Split(',').Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n != 0).ToArray();
        int step = int.TryParse(G("INTERVAL"), out var iv) ? Math.Clamp(iv, 1, 1000) : 1, count = int.TryParse(G("COUNT"), out var cn) ? cn : int.MaxValue;
        var until = DateTime.MaxValue; if (G("UNTIL").Length > 0 && Date(G("UNTIL"), "", out var u, out var uz, out var ud)) until = ud ? u.AddDays(1).AddTicks(-1) : uz != null && zone != null ? TimeZoneInfo.ConvertTime(u, uz, zone) : Local(u, uz);
        var by = G("BYDAY").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => (N: int.TryParse(x[..^Math.Min(2, x.Length)], out var n) ? n : 0, D: Array.IndexOf(Days, x[^Math.Min(2, x.Length)..]))).Where(x => x.D >= 0).ToArray();
        int[] md = Ints("BYMONTHDAY"), mo = Ints("BYMONTH"), pos = Ints("BYSETPOS"); int wk = Math.Max(0, Array.IndexOf(Days, G("WKST") is { Length: 2 } w ? w : "MO"));
        var limit = to.AddDays(2); int made = 0; var t = start.TimeOfDay; var d0 = start.Date;

        IEnumerable<DateTime> Month(int y, int m)
        {
            int len = DateTime.DaysInMonth(y, m); var all = Enumerable.Range(1, len).Select(d => new DateTime(y, m, d));
            if (md.Length > 0) all = all.Where(d => md.Contains(d.Day) || md.Contains(d.Day - len - 1));
            if (by.Length > 0) all = all.Where(d => by.Any(b => b.D == (int)d.DayOfWeek && (b.N == 0 || b.N == (d.Day - 1) / 7 + 1 || b.N == -((len - d.Day) / 7 + 1))));
            if (md.Length == 0 && by.Length == 0) all = all.Where(d => d.Day == d0.Day);
            return all;
        }
        for (int i = 0; i < 40000; i++)
        {
            IEnumerable<DateTime> set; DateTime head;
            switch (G("FREQ"))
            {
                case "DAILY": head = d0.AddDays((double)i * step); set = by.Length == 0 || by.Any(b => b.D == (int)head.DayOfWeek) ? new[] { head } : Array.Empty<DateTime>(); if (mo.Length > 0) set = set.Where(d => mo.Contains(d.Month)); break;
                case "WEEKLY": head = d0.AddDays(-(((int)d0.DayOfWeek - wk + 7) % 7)).AddDays(7.0 * i * step); { var h = head; set = Enumerable.Range(0, 7).Select(k => h.AddDays(k)).Where(d => by.Length == 0 ? d.DayOfWeek == d0.DayOfWeek : by.Any(b => b.D == (int)d.DayOfWeek)); } if (mo.Length > 0) set = set.Where(d => mo.Contains(d.Month)); break;
                case "MONTHLY": head = new DateTime(d0.Year, d0.Month, 1).AddMonths(i * step); set = mo.Length > 0 && !mo.Contains(head.Month) ? Array.Empty<DateTime>() : Month(head.Year, head.Month); break;
                case "YEARLY": { int y = d0.Year + i * step; if (y > 9998) yield break; head = new DateTime(y, 1, 1); set = (mo.Length > 0 ? mo.Where(m => m is > 0 and < 13).Order() : new[] { d0.Month }.AsEnumerable()).SelectMany(m => Month(y, m)); break; }
                default: yield return start; yield break;
            }
            if (head > limit) yield break;
            if (pos.Length > 0) { var l = set.ToList(); set = pos.Select(p => p > 0 ? p - 1 : l.Count + p).Where(p => p >= 0 && p < l.Count).Order().Select(p => l[p]).ToList(); }
            foreach (var d in set) { var x = d + t; if (x < start) continue; if (x > until || made++ >= count) yield break; if (x > limit) yield break; yield return x; }
        }
    }
}

public enum Repeat { Yok, HerGun, HerHafta }
public sealed class Reminder { public string Text { get; set; } = ""; public DateTime At { get; set; } public Repeat Repeat { get; set; } }

/// <summary>"yarın 9:30 diş hekimi", "20 dk çay", "her gün 22:00 ilaç" gibi kısa cümleleri hatırlatıcıya çevirir.</summary>
public static partial class ReminderText
{
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    [GeneratedRegex(@"(?<![\d:.])(\d{1,4})\s*(dakika|dk|saat|sa|gün)(?:\s+sonra)?(?!\p{L})", RegexOptions.IgnoreCase)] private static partial Regex Rel();
    [GeneratedRegex(@"(?:\bsaat\s+)?(?<![\d.])([01]?\d|2[0-3])[:.]([0-5]\d)(?![\d.])(?:'?\p{L}{1,3}(?!\p{L}))?", RegexOptions.IgnoreCase)] private static partial Regex Clock();
    [GeneratedRegex(@"(?<!\d)(\d{1,2})[./](\d{1,2})[./](\d{4})(?!\d)|(?<!\d)(\d{1,2})\s+(ocak|şubat|mart|nisan|mayıs|haziran|temmuz|ağustos|eylül|ekim|kasım|aralık)(?!\p{L})", RegexOptions.IgnoreCase)] private static partial Regex Dated();
    [GeneratedRegex(@"(?<!\p{L})(her gün|her hafta|bugün|yarın|her)(?!\p{L})", RegexOptions.IgnoreCase)] private static partial Regex Word();
    [GeneratedRegex(@"(?<!\p{L})(pazartesi|salı|çarşamba|perşembe|cumartesi|cuma|pazar)(?:\s+günü)?(?!\p{L})", RegexOptions.IgnoreCase)] private static partial Regex Weekday();
    static readonly string[] Months = { "ocak", "şubat", "mart", "nisan", "mayıs", "haziran", "temmuz", "ağustos", "eylül", "ekim", "kasım", "aralık" };
    static readonly string[] Week = { "pazar", "pazartesi", "salı", "çarşamba", "perşembe", "cuma", "cumartesi" };

    /// <param name="day">Zaman yazılmış ama gün yazılmamışsa kullanılacak, takvimde seçili gün.</param>
    public static Reminder? Parse(string s, DateTime now, DateTime? day = null)
    {
        var rest = s.ToLower(Tr); var text = s; if (rest.Length != s.Length) return null;
        string? Take(Regex r, out Match m) { m = r.Match(rest); if (!m.Success) return null; text = text.Remove(m.Index, m.Length).Insert(m.Index, " "); rest = rest.Remove(m.Index, m.Length).Insert(m.Index, " "); return m.Value; }
        Reminder? Done(DateTime at, Repeat rep) { var t = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', ',', '-'); return new Reminder { Text = t.Length > 0 ? t : "Hatırlatma", At = at, Repeat = rep }; }

        DateTime? date = null; var rep = Repeat.Yok; bool every = false, named = false;
        if (Take(Dated(), out var dm) != null)
        {
            int d = int.Parse(dm.Groups[1].Success ? dm.Groups[1].Value : dm.Groups[4].Value), mo = dm.Groups[2].Success ? int.Parse(dm.Groups[2].Value) : Array.IndexOf(Months, dm.Groups[5].Value) + 1, y = dm.Groups[3].Success ? int.Parse(dm.Groups[3].Value) : now.Year;
            if (mo is < 1 or > 12 || y is < 2000 or > 9000 || d < 1 || d > DateTime.DaysInMonth(y, mo)) return null;
            date = new DateTime(y, mo, d); if (!dm.Groups[3].Success && date < now.Date) { if (d > DateTime.DaysInMonth(y + 1, mo)) return null; date = new DateTime(y + 1, mo, d); }
        }
        while (Take(Word(), out var wm) != null) switch (wm.Groups[1].Value) { case "her gün": rep = Repeat.HerGun; break; case "her hafta": rep = Repeat.HerHafta; break; case "her": every = true; break; case "bugün": date = now.Date; break; case "yarın": date = now.Date.AddDays(1); break; }
        if (Take(Weekday(), out var gm) != null) { int k = (Array.IndexOf(Week, gm.Groups[1].Value) - (int)now.DayOfWeek + 7) % 7; date = now.Date.AddDays(k); named = true; if (every) rep = Repeat.HerHafta; }

        if (Take(Clock(), out var cm) != null)
        {
            var at = (date ?? (day is { } sel && sel.Date > now.Date ? sel.Date : now.Date)) + new TimeSpan(int.Parse(cm.Groups[1].Value), int.Parse(cm.Groups[2].Value), 0);
            if (at <= now) { if (rep == Repeat.HerGun || date == null && day is not { } x || date == null && day!.Value.Date <= now.Date) at = at.AddDays(1); else if (rep == Repeat.HerHafta || named) at = at.AddDays(7); else return null; }
            return Done(at, rep);
        }
        if (date == null && rep == Repeat.Yok && Take(Rel(), out var rm) != null)
        {
            int n = int.Parse(rm.Groups[1].Value); if (n == 0) return null;
            return Done(rm.Groups[2].Value switch { "saat" or "sa" => now.AddHours(n), "gün" => now.AddDays(n), _ => now.AddMinutes(n) }, Repeat.Yok);
        }
        // Yalnızca gün yazıldıysa ya da takvimde ileri bir gün seçiliyse sabah 9.
        if (date == null && day is { } dd && dd.Date > now.Date) date = dd.Date;
        if (date == null) return null; var nine = date.Value.AddHours(9); if (nine <= now) { if (rep == Repeat.HerHafta || named) nine = nine.AddDays(7); else return null; }
        return Done(nine, rep);
    }

    /// <summary>Çalan yinelenen hatırlatıcının bir sonraki zamanı.</summary>
    public static DateTime Next(DateTime at, Repeat r, DateTime now) { int d = r == Repeat.HerHafta ? 7 : 1; while (at <= now) at = at.AddDays(d); return at; }
}
