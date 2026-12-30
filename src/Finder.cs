using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Kiyi;

/// <summary>Aramaya yazılan "5 km", "50 dolar", "10 dk" gibi kısa istekler. Windows gerektirmez.</summary>
public static partial class Finder
{
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    sealed record Unit(string Kind, string Name, double Factor, string Default, string[] Words);

    static readonly Unit[] Units =
    {
        new("uzunluk", "km", 1000, "mil", new[] { "km", "kilometre" }), new("uzunluk", "m", 1, "ft", new[] { "m", "metre" }), new("uzunluk", "cm", .01, "inç", new[] { "cm", "santim", "santimetre" }), new("uzunluk", "mm", .001, "inç", new[] { "mm", "milimetre" }),
        new("uzunluk", "mil", 1609.344, "km", new[] { "mil", "mile", "miles", "mi" }), new("uzunluk", "ft", .3048, "m", new[] { "ft", "feet", "foot", "ayak" }), new("uzunluk", "inç", .0254, "cm", new[] { "inc", "inch", "inches" }), new("uzunluk", "yd", .9144, "m", new[] { "yd", "yard", "yarda" }), new("uzunluk", "deniz mili", 1852, "km", new[] { "nm", "deniz mili" }),
        new("ağırlık", "kg", 1, "lb", new[] { "kg", "kilo", "kilogram" }), new("ağırlık", "g", .001, "oz", new[] { "g", "gr", "gram" }), new("ağırlık", "lb", .45359237, "kg", new[] { "lb", "lbs", "libre" }), new("ağırlık", "oz", .028349523125, "g", new[] { "oz", "ons" }), new("ağırlık", "ton", 1000, "kg", new[] { "ton" }),
        new("sıcaklık", "°C", 1, "°F", new[] { "c", "°c", "santigrat", "celsius", "derece" }), new("sıcaklık", "°F", 1, "°C", new[] { "f", "°f", "fahrenhayt", "fahrenheit" }),
        new("hacim", "L", 1, "galon", new[] { "l", "lt", "litre" }), new("hacim", "ml", .001, "L", new[] { "ml", "mililitre" }), new("hacim", "galon", 3.785411784, "L", new[] { "gal", "galon", "gallon" }), new("hacim", "m³", 1000, "L", new[] { "m3", "m³", "metrekup" }),
        new("alan", "m²", 1, "dönüm", new[] { "m2", "m²", "metrekare" }), new("alan", "dönüm", 1000, "m²", new[] { "donum", "dekar" }), new("alan", "hektar", 10000, "dönüm", new[] { "ha", "hektar" }), new("alan", "ft²", .09290304, "m²", new[] { "ft2", "ft²" }), new("alan", "km²", 1e6, "hektar", new[] { "km2", "km²" }),
        new("hız", "km/sa", 1, "mil/sa", new[] { "km/s", "km/sa", "km/h", "kmh", "kmsa" }), new("hız", "mil/sa", 1.609344, "km/sa", new[] { "mph", "mil/sa" }), new("hız", "m/sn", 3.6, "km/sa", new[] { "m/s", "m/sn" }), new("hız", "knot", 1.852, "km/sa", new[] { "kn", "knot", "knots" }),
        new("veri", "KB", 1, "MB", new[] { "kb" }), new("veri", "MB", 1024, "GB", new[] { "mb" }), new("veri", "GB", 1048576, "MB", new[] { "gb" }), new("veri", "TB", 1073741824, "GB", new[] { "tb" }),
        new("süre", "sn", 1, "", new[] { "sn", "saniye" }), new("süre", "dk", 60, "", new[] { "dk", "dakika" }), new("süre", "saat", 3600, "", new[] { "sa", "saat" }), new("süre", "gün", 86400, "saat", new[] { "gun" }), new("süre", "hafta", 604800, "gün", new[] { "hafta" }),
    };
    static readonly (string Code, string[] Words)[] Money =
    {
        ("TRY", new[] { "tl", "try", "lira", "₺", "turk lirasi" }), ("USD", new[] { "usd", "dolar", "dollar", "$", "amerikan dolari" }), ("EUR", new[] { "eur", "euro", "avro", "€" }), ("GBP", new[] { "gbp", "sterlin", "pound", "£" }),
        ("CHF", new[] { "chf", "frank", "isvicre frangi" }), ("JPY", new[] { "jpy", "yen", "¥" }), ("CAD", new[] { "cad", "kanada dolari" }), ("AUD", new[] { "aud", "avustralya dolari" }), ("SAR", new[] { "sar", "riyal" }), ("AED", new[] { "aed", "dirhem" }),
        ("RUB", new[] { "rub", "ruble" }), ("CNY", new[] { "cny", "yuan" }), ("KRW", new[] { "krw", "won" }), ("AZN", new[] { "azn", "manat" }), ("SEK", new[] { "sek", "isvec kronu" }), ("NOK", new[] { "nok", "norvec kronu" }), ("DKK", new[] { "dkk", "danimarka kronu" }),
    };
    static readonly HashSet<string> Filler = new() { "kac", "ne", "kadar", "eder", "yapar", "to", "in", "=", "?" };

    [GeneratedRegex(@"^([$€£¥₺])?\s*(-?\d[\d.,]*)\s*(.*)$", RegexOptions.CultureInvariant)] private static partial Regex Head();
    [GeneratedRegex(@"^\d{1,3}(\.\d{3})+$", RegexOptions.CultureInvariant)] private static partial Regex Thousands();

    /// <summary>"1.250,50", "1250.5" ve "1.250" biçimlerini okur.</summary>
    public static double? Number(string s)
    {
        int d = s.LastIndexOf('.'), c = s.LastIndexOf(',');
        if (d >= 0 && c >= 0) s = c > d ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", ""); else if (c >= 0) s = s.Replace(',', '.'); else if (Thousands().IsMatch(s)) s = s.Replace(".", "");
        return double.TryParse(s, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
    }

    /// <summary>Sayı, birim ve varsa istenen birim. Fazladan sözcük kalırsa bu bir çeviri isteği değildir.</summary>
    static (double N, string From, string? To)? Split(string q, Func<string, string?> find)
    {
        if (q.Length > 60 || Head().Match(q.Trim()) is not { Success: true } m || Number(m.Groups[2].Value.TrimEnd('.', ',')) is not { } n) return null;
        var words = (m.Groups[1].Value + " " + m.Groups[3].Value).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Logic.Fold(w.Split('\'', '’')[0])).Where(w => w.Length > 0 && !Filler.Contains(w)).ToList();
        if (words.Count > 1 && words[0] is "bin" or "milyon") { n *= words[0] == "bin" ? 1e3 : 1e6; words.RemoveAt(0); }
        var hit = new List<string>();
        for (int i = 0; i < words.Count;)
        {
            if (i + 1 < words.Count && find(words[i] + " " + words[i + 1]) is { } two) { hit.Add(two); i += 2; }
            else if (find(words[i]) is { } one) { hit.Add(one); i++; } else return null;
        }
        return hit.Count is 1 or 2 ? (n, hit[0], hit.Count == 2 && hit[1] != hit[0] ? hit[1] : null) : null;
    }

    public static string Show(double v) { var a = Math.Abs(v); return v.ToString(a >= 100 ? "#,0.##" : a >= 1 || a == 0 ? "#,0.####" : "0.######", Tr); }

    /// <summary>"5 km", "10 kg kaç lb", "100 f". Birim değilse null.</summary>
    public static (string Result, string Hint)? Convert(string q)
    {
        if (Split(q, w => Units.FirstOrDefault(u => u.Words.Contains(w))?.Name) is not { } s) return null;
        var a = Units.First(u => u.Name == s.From); var name = s.To ?? a.Default; if (name.Length == 0) return null; var b = Units.First(u => u.Name == name); if (a.Kind != b.Kind) return null;
        double r = a.Kind == "sıcaklık" ? a.Name == b.Name ? s.N : a.Name == "°C" ? s.N * 9 / 5 + 32 : (s.N - 32) * 5 / 9 : s.N * a.Factor / b.Factor;
        return double.IsFinite(r) ? ($"{Show(r)} {b.Name}", $"{Show(s.N)} {a.Name}") : null;
    }

    public sealed record Cash(double Amount, string From, string? To);
    public static Cash? Currency(string q) => Split(q, w => Money.FirstOrDefault(m => m.Words.Contains(w)).Code) is { } s ? new(s.N, s.From, s.To) : null;

    /// <summary>"10 dk" ya da "sayaç 10": sayaç başlatılacak süre.</summary>
    public static TimeSpan? Timer(string q)
    {
        var f = Logic.Fold(q.Trim()); bool named = false;
        foreach (var w in new[] { "sayac", "zamanlayici", "kronometre" }) if (f.StartsWith(w + " ", StringComparison.Ordinal)) { f = f[(w.Length + 1)..]; named = true; } else if (f.EndsWith(" " + w, StringComparison.Ordinal)) { f = f[..^(w.Length + 1)]; named = true; }
        if (named && Number(f) is { } only) return Ok(only * 60);
        return Split(f, w => Units.FirstOrDefault(u => u.Kind == "süre" && u.Words.Contains(w))?.Name) is { To: null, From: "sn" or "dk" or "saat" } s ? Ok(s.N * Units.First(u => u.Name == s.From).Factor) : null;
        static TimeSpan? Ok(double sec) => sec is >= 5 and <= 86400 ? TimeSpan.FromSeconds(sec) : null;
    }

    /// <summary>Kısa bağlantının içeriği bir site adresi mi? Yalnızca http ve https açılır.</summary>
    public static string? Link(string text)
    {
        var s = text.Trim(); if (s.Length is 0 or > 2000 || s.Any(char.IsWhiteSpace)) return null;
        bool full = s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (!full) { if (s.Contains('@') || s.Contains(':') || !Bare().IsMatch(s)) return null; s = "https://" + s; }
        return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Host.Contains('.') ? u.AbsoluteUri : null;
    }
    [GeneratedRegex(@"^([a-z0-9çğıöşü-]+\.)+[a-z]{2,}(/.*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Bare();
}

/// <summary>Merkez Bankası'nın günlük kur dosyası.</summary>
public static class RateFeeds
{
    public const string Url = "https://www.tcmb.gov.tr/kurlar/today.xml";
    public sealed record Rates(DateTime Date, Dictionary<string, double> Lira)
    {
        public double? Convert(double n, string from, string to) => Lira.TryGetValue(from, out var a) && Lira.TryGetValue(to, out var b) && b > 0 ? n * a / b : null;
    }
    public static Rates Parse(string xml)
    {
        using var r = System.Xml.XmlReader.Create(new System.IO.StringReader(xml), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
        var root = XDocument.Load(r).Root ?? throw new FormatException("boş kur dosyası"); var d = new Dictionary<string, double> { ["TRY"] = 1 };
        static double N(XElement? e) => double.TryParse(e?.Value.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : 0;
        foreach (var c in root.Elements("Currency")) if ((string?)c.Attribute("CurrencyCode") is { Length: 3 } code && N(c.Element("ForexBuying")) is > 0 and var buy && N(c.Element("Unit")) is > 0 and var unit) d[code] = buy / unit;
        if (d.Count < 3) throw new FormatException("kur bulunamadı");
        return new(DateTime.TryParseExact((string?)root.Attribute("Tarih"), "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.Today, d);
    }
}

/// <summary>Güneşin konumu; internet gerektirmez.</summary>
public static class Sun
{
    /// <summary>Güneşin ufuktan yüksekliği (derece).</summary>
    public static double Altitude(double lat, double lon, DateTime utc)
    {
        const double R = Math.PI / 180; double n = (utc - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays;
        double g = (357.528 + .9856003 * n) * R, l = (280.46 + .9856474 * n + 1.915 * Math.Sin(g) + .02 * Math.Sin(2 * g)) * R, e = (23.439 - 4e-7 * n) * R;
        double ra = Math.Atan2(Math.Cos(e) * Math.Sin(l), Math.Cos(l)), dec = Math.Asin(Math.Sin(e) * Math.Sin(l));
        double h = (280.46061837 + 360.98564736629 * n + lon) * R - ra;
        return Math.Asin(Math.Sin(lat * R) * Math.Sin(dec) + Math.Cos(lat * R) * Math.Cos(dec) * Math.Cos(h)) / R;
    }
    public static bool Up(double lat, double lon, DateTime utc) => Altitude(lat, lon, utc) > -.833;
    /// <summary>Güneşin bundan sonraki doğuşu ya da batışı; kutup gecesi ve gündüzünde null.</summary>
    public static DateTime? Next(double lat, double lon, DateTime utc)
    {
        bool now = Up(lat, lon, utc); for (int i = 1; i <= 1440; i++) if (Up(lat, lon, utc.AddMinutes(i)) != now) return utc.AddMinutes(i); return null;
    }
}
