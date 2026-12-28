using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kiyi;

public sealed record City(string Name, string Region, double Lat, double Lon);
public sealed record WeatherHour(DateTime Time, double Temp, int Code, bool Day);
public sealed record WeatherDay(DateTime Date, double Max, double Min, int Code, int Rain);
public sealed record WeatherNow(double Temp, double Feels, int Code, bool Day, double Wind, int Humidity, List<WeatherHour> Hours, List<WeatherDay> Days);

/// <summary>Open-Meteo adresleri ve yanıtları. Windows gerektirmez.</summary>
public static class WeatherFeeds
{
    static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    public static string CityUrl(string q) => "https://geocoding-api.open-meteo.com/v1/search?count=6&language=tr&format=json&name=" + Uri.EscapeDataString(q);
    public static string Url(double lat, double lon) => $"https://api.open-meteo.com/v1/forecast?latitude={N(lat)}&longitude={N(lon)}&current=temperature_2m,apparent_temperature,weather_code,is_day,wind_speed_10m,relative_humidity_2m&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto&forecast_days=6";

    public static List<City> ParseCities(string json)
    {
        using var d = JsonDocument.Parse(json); var l = new List<City>();
        if (!d.RootElement.TryGetProperty("results", out var r)) return l; // sonuç yoksa alan hiç gelmez
        foreach (var x in r.EnumerateArray())
        {
            string S(string k) => x.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
            l.Add(new(S("name"), string.Join(", ", new[] { S("admin1"), S("country") }.Where(s => s.Length > 0).Distinct()), x.GetProperty("latitude").GetDouble(), x.GetProperty("longitude").GetDouble()));
        }
        return l;
    }

    public static WeatherNow Parse(string json)
    {
        using var d = JsonDocument.Parse(json); var root = d.RootElement; var c = root.GetProperty("current");
        static double V(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : 0;
        static DateTime T(JsonElement e) => DateTime.Parse(e.GetString()!, CultureInfo.InvariantCulture);
        var now = T(c.GetProperty("time")); var h = root.GetProperty("hourly"); var y = root.GetProperty("daily");
        var hours = h.GetProperty("time").EnumerateArray().Select((t, i) => new WeatherHour(T(t), V(h.GetProperty("temperature_2m")[i]), (int)V(h.GetProperty("weather_code")[i]), V(h.GetProperty("is_day")[i]) > 0)).Where(x => x.Time > now).Take(24).ToList();
        var days = y.GetProperty("time").EnumerateArray().Select((t, i) => new WeatherDay(T(t), V(y.GetProperty("temperature_2m_max")[i]), V(y.GetProperty("temperature_2m_min")[i]), (int)V(y.GetProperty("weather_code")[i]), (int)V(y.GetProperty("precipitation_probability_max")[i]))).ToList();
        return new(V(c.GetProperty("temperature_2m")), V(c.GetProperty("apparent_temperature")), (int)V(c.GetProperty("weather_code")), V(c.GetProperty("is_day")) > 0, V(c.GetProperty("wind_speed_10m")), (int)V(c.GetProperty("relative_humidity_2m")), hours, days);
    }

    /// <summary>WMO hava kodunun Türkçesi ve simgesi.</summary>
    public static (string Text, string Icon) Describe(int code, bool day) => code switch
    {
        0 => ("Açık", day ? "sun" : "moon"), 1 or 2 => ("Parçalı bulutlu", day ? "cloud-sun" : "cloud-moon"), 3 => ("Bulutlu", "cloud"), 45 or 48 => ("Sisli", "cloud-fog"),
        >= 51 and <= 57 => ("Çisenti", "cloud-drizzle"), >= 61 and <= 67 => ("Yağmurlu", "cloud-rain"), >= 71 and <= 77 => ("Karlı", "cloud-snow"),
        >= 80 and <= 82 => ("Sağanak", "cloud-rain"), 85 or 86 => ("Kar sağanağı", "cloud-snow"), >= 95 => ("Fırtına", "cloud-lightning"), _ => ("Bulutlu", "cloud")
    };
    public static string Deg(double t) => Math.Round(t) is var r && r == 0 ? "0°" : r.ToString("0", CultureInfo.InvariantCulture) + "°";
}

public sealed record LyricLine(TimeSpan At, string Text);

/// <summary>LRCLIB adresleri ve zaman damgalı şarkı sözü okuma. Windows gerektirmez.</summary>
public static partial class LyricsFeeds
{
    [GeneratedRegex(@"[\(\[][^\)\]]*(official|video|audio|lyric|visualizer|remaster|klip|resmi|hd|4k|m/v)[^\)\]]*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Junk();
    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.CultureInvariant)] private static partial Regex Stamp();

    /// <summary>Tarayıcıdan gelen "Sanatçı - Şarkı (Official Video)" biçimini ayıklar.</summary>
    public static (string Title, string Artist) Clean(string title, string artist)
    {
        var t = Junk().Replace(title, "").Trim(); var a = artist.EndsWith(" - Topic", StringComparison.Ordinal) ? artist[..^8] : artist;
        int i = t.IndexOf(" - ", StringComparison.Ordinal);
        if (i > 0 && i + 3 < t.Length) { var left = t[..i].Trim(); if (a.Length == 0 || a.Contains(left, StringComparison.OrdinalIgnoreCase) || left.Contains(a, StringComparison.OrdinalIgnoreCase) || a.EndsWith("VEVO", StringComparison.OrdinalIgnoreCase)) { a = left; t = t[(i + 3)..].Trim(); } }
        return (t.Length > 0 ? t : title, a);
    }
    public static string Url(string title, string artist) => $"https://lrclib.net/api/search?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}";

    /// <summary>Süresi en yakın, zaman damgalı sonucu seçer. Süre çok farklıysa başka bir kayıttır.</summary>
    public static List<LyricLine> ParseSearch(string json, TimeSpan duration)
    {
        using var d = JsonDocument.Parse(json); string? best = null; double gap = double.MaxValue;
        foreach (var x in d.RootElement.EnumerateArray())
        {
            if (!x.TryGetProperty("syncedLyrics", out var s) || s.ValueKind != JsonValueKind.String || s.GetString() is not { Length: > 0 } txt) continue;
            double len = x.TryGetProperty("duration", out var l) && l.ValueKind == JsonValueKind.Number ? l.GetDouble() : 0, g = duration > TimeSpan.Zero && len > 0 ? Math.Abs(len - duration.TotalSeconds) : 5;
            if (g < gap) { gap = g; best = txt; }
        }
        return best == null || gap > 8 ? new() : ParseLrc(best);
    }
    public static List<LyricLine> ParseLrc(string s)
    {
        var l = new List<LyricLine>();
        foreach (var line in s.Split('\n'))
        {
            var m = Stamp().Matches(line); if (m.Count == 0) continue; var text = line[(m[^1].Index + m[^1].Length)..].Trim();
            foreach (Match x in m)
            {
                var f = x.Groups[3].Value; double sec = int.Parse(x.Groups[1].Value) * 60 + int.Parse(x.Groups[2].Value) + (f.Length > 0 ? int.Parse(f) / Math.Pow(10, f.Length) : 0);
                l.Add(new(TimeSpan.FromSeconds(sec), text));
            }
        }
        return l.OrderBy(x => x.At).ToList();
    }
    /// <summary>O an söylenen satır; şarkı başlamadıysa -1.</summary>
    public static int IndexAt(List<LyricLine> l, TimeSpan t) { int lo = 0, hi = l.Count; while (lo < hi) { int m = (lo + hi) / 2; if (l[m].At <= t) lo = m + 1; else hi = m; } return lo - 1; }
}

/// <summary>Bir resmin baskın renginden okunaklı tema renkleri çıkarır.</summary>
public static class Palette
{
    public static (string Background, string Text, string Accent) From(ReadOnlySpan<byte> bgra)
    {
        Span<double> w = stackalloc double[24]; Span<double> sx = stackalloc double[24], sy = stackalloc double[24]; double all = 0; int n = bgra.Length / 4;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            var (h, s, v) = Hsv(bgra[i + 2], bgra[i + 1], bgra[i]); double k = s * s * v; int b = (int)(h / 15) % 24;
            w[b] += k; sx[b] += Math.Cos(h * Math.PI / 180) * k; sy[b] += Math.Sin(h * Math.PI / 180) * k; all += k;
        }
        if (n == 0 || all / n < .012) return ("#121315", "#F2F2F2", "#C9CDD3"); // siyah beyaz resim
        int best = 0; double top = -1; for (int i = 0; i < 24; i++) { double x = w[i] + .5 * (w[(i + 1) % 24] + w[(i + 23) % 24]); if (x > top) { top = x; best = i; } }
        double hue = Math.Atan2(sy[best], sx[best]) * 180 / Math.PI; if (hue < 0) hue += 360; double sat = Math.Clamp(all / n * 3, .45, .8);
        return (Hex(hue, .28, .085), "#F4F3EF", Hex(hue, sat, .68));
    }
    static (double H, double S, double V) Hsv(byte r, byte g, byte b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min; if (d == 0) return (0, 0, max / 255);
        double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4; h *= 60; return (h < 0 ? h + 360 : h, d / max, max / 255);
    }
    static string Hex(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        var (r, g, b) = ((int)(h / 60) % 6) switch { 0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x), 3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x) };
        static int B(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255); return $"#{B(r + m):X2}{B(g + m):X2}{B(b + m):X2}";
    }
}

/// <summary>GitHub'daki yayın: sürüm, kurulum dosyasının adresi ve SHA-256 özeti.</summary>
public sealed record Release(Version Version, string Url, string Sha256);

public static partial class ReleaseFeed
{
    public const string Page = "https://github.com/TheMimet/Kiyi/releases/latest", Latest = "https://api.github.com/repos/TheMimet/Kiyi/releases/latest";
    const string Asset = "Kiyi-Kurulum.exe";

    /// <summary>Kurulum dosyası ya da özeti olmayan yayın yok sayılır: doğrulanamayan dosya çalıştırılmaz.</summary>
    public static Release? Parse(string json)
    {
        using var d = JsonDocument.Parse(json); var r = d.RootElement;
        if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean() || ParseVersion((r.GetProperty("tag_name").GetString() ?? "").TrimStart('v')) is not { } v) return null;
        foreach (var a in r.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != Asset || !a.TryGetProperty("digest", out var g) || g.GetString() is not { } dg || !dg.StartsWith("sha256:") || !Sha().IsMatch(dg[7..])) continue;
            return a.GetProperty("browser_download_url").GetString() is { } url ? new(v, url, dg[7..]) : null;
        }
        return null;
    }
    static Version? ParseVersion(string s) => s.Count(c => c == '.') == 2 && Version.TryParse(s, out var v) ? v : null;

    public static string FileName(Release r) => $"Kiyi-Kurulum-{r.Version}-{r.Sha256}.exe";
    public static (Version Version, string Sha256)? ParseFileName(string name)
    {
        var p = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4].Split('-') : Array.Empty<string>();
        return p.Length == 4 && p[0] == "Kiyi" && p[1] == "Kurulum" && ParseVersion(p[2]) is { } v && Sha().IsMatch(p[3]) ? (v, p[3]) : null;
    }
    [GeneratedRegex("^[0-9a-fA-F]{64}$")] private static partial Regex Sha();
}
