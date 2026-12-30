using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Kiyi;

/// <summary>Seçkideki bir hareketli duvar kağıdı. Full, videonun adresidir.</summary>
public sealed class LiveItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Thumb { get; set; } = "";
    public string Url { get; set; } = "";
    public string Page { get; set; } = "";
    public string By { get; set; } = "";
    public int Seconds { get; set; }
    public List<string> Cats { get; set; } = new();
}

/// <summary>Hareketli duvar kağıdı seçkisi. Liste depodaki "secki" dalında her gün yenilenir; uygulama anahtar taşımaz. Windows gerektirmez.</summary>
public static class VideoFeeds
{
    public const string Url = "https://raw.githubusercontent.com/TheMimet/Kiyi/secki/videolar.json";
    public const string Favorites = "favori";
    public static readonly (string Id, string Title)[] All =
    {
        ("sehir", "Şehir manzarası"), ("sehirgece", "Işıklı şehir"), ("sehiraksam", "Şehirde gün batımı"), ("doga", "Doğa"), ("deniz", "Deniz"), ("gokyuzu", "Gökyüzü"), ("uzay", "Uzay"), ("yagmur", "Yağmur ve kar"), ("ates", "Ateş"), ("soyut", "Soyut"), (Favorites, "Favorilerim"),
    };
    public static bool Known(string id) => All.Any(c => c.Id == id);
    static readonly string[] Hosts = { "coverr.co" };

    public static List<LiveItem> Parse(string json)
    {
        using var d = JsonDocument.Parse(json); var l = new List<LiveItem>(); var ids = new HashSet<string>();
        if (d.RootElement.ValueKind != JsonValueKind.Object || !d.RootElement.TryGetProperty("videolar", out var all) || all.ValueKind != JsonValueKind.Array) throw new JsonException("Seçki okunamadı.");
        foreach (var x in all.EnumerateArray())
        {
            if (x.ValueKind != JsonValueKind.Object) continue;
            var v = new LiveItem { Id = Str(x, "id"), Title = Str(x, "ad"), Thumb = Str(x, "kucuk"), Url = Str(x, "url"), Page = Str(x, "sayfa"), By = Str(x, "kaynak"), Seconds = x.TryGetProperty("sn", out var s) && s.TryGetInt32(out var n) ? n : 0 };
            if (x.TryGetProperty("k", out var k) && k.ValueKind == JsonValueKind.Array) v.Cats = k.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.String).Select(c => c.GetString()!).Where(c => c != Favorites && Known(c)).ToList();
            if (v.Title.Length > 120) v.Title = v.Title[..120]; if (!Trusted(v.Page)) v.Page = "";
            if (SafeId(v.Id) && v.Cats.Count > 0 && Trusted(v.Url) && Trusted(v.Thumb) && ids.Add(v.Id)) l.Add(v);
        }
        return l;
    }
    static string Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    /// <summary>Kimlik dosya adı olarak kullanılır.</summary>
    static bool SafeId(string id) => id.Length is > 3 and < 80 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && id[^1] != '-';
    static bool Trusted(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && Hosts.Any(h => u.Host == h || u.Host.EndsWith("." + h, StringComparison.Ordinal));

    /// <summary>Dosyanın gerçekten video olduğunu ilk baytlarından anlar.</summary>
    public static bool IsVideo(ReadOnlySpan<byte> b) => b.Length >= 8 && b[4] == 'f' && b[5] == 't' && b[6] == 'y' && b[7] == 'p';

    /// <summary>Son oynatılanlardan kaçınarak rastgele seçer; hepsi oynatılmışsa en eskisini verir.</summary>
    public static LiveItem? Pick(IReadOnlyList<LiveItem> items, IReadOnlyList<string> history, Random rnd)
    {
        if (items.Count == 0) return null; var fresh = items.Where(w => !history.Contains(w.Id)).ToList(); if (fresh.Count > 0) return fresh[rnd.Next(fresh.Count)];
        var h = history.ToList(); return items.OrderBy(w => h.LastIndexOf(w.Id)).First();
    }
}
