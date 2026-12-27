using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Kiyi;

/// <summary>Bir duvar kağıdı. Thumb ve Full web adresi ya da dosya yolu olabilir.</summary>
public sealed class Wallpaper
{
    public string Id { get; set; } = "";
    public string Thumb { get; set; } = "";
    public string Full { get; set; } = "";
    /// <summary>Kaynak sayfa; yoksa boş.</summary>
    public string Page { get; set; } = "";
    public string Title { get; set; } = "";
}

public enum WallpaperSort { EnSevilen, BuAy, Karisik, EnYeni }

/// <summary>Duvar kağıdı kaynakları: kategori listesi, sorgu adresleri ve yanıtların okunması. Windows gerektirmez.</summary>
public static class WallpaperFeeds
{
    public const string Daily = "gunun", Favorites = "favori", Folder = "klasor";

    /// <summary>Kind: Wallhaven kategori bitleri (genel, anime, kişiler).</summary>
    public sealed record Category(string Id, string Title, string Query, string Kind = "100");

    public static readonly Category[] All =
    {
        new("sehir", "Şehir manzarası", "cityscape +photography -\"digital art\""), new("sehirgece", "Işıklı şehir", "cityscape +\"city lights\" -\"digital art\""), new("sehiraksam", "Şehirde gün batımı", "cityscape +sunset -\"digital art\""),
        new(Daily, "Günün fotoğrafı", ""),
        new("doga", "Doğa", "nature +photography -\"digital art\""), new("dag", "Dağlar", "mountains +photography"), new("deniz", "Deniz", "sea +waves -\"digital art\""), new("orman", "Orman", "forest +mist"),
        new("uzay", "Uzay", "space +planet"), new("gece", "Gece", "\"night sky\" +stars"), new("sade", "Sade", "minimalism +\"simple background\""),
        new("soyut", "Soyut", "abstract +shapes"), new("hayvan", "Hayvanlar", "wildlife"), new("araba", "Arabalar", "\"sports car\""), new("oyun", "Oyun", "\"video game landscape\""),
        new("anime", "Anime manzara", "anime +sky +clouds", "010"),
        new(Favorites, "Favorilerim", ""), new(Folder, "Kendi klasörüm", ""),
    };
    /// <summary>Manzara seçkisine karışan figür resimlerini eler.</summary>
    const string Exclude = " -women -\"anime girls\"";
    public static Category? Find(string id) => All.FirstOrDefault(c => c.Id == id);
    public static bool IsWeb(string id) => Find(id) is { Query.Length: > 0 };

    /// <summary>Yalnızca herkese uygun (SFW) içerik istenir: purity=100.</summary>
    public static string SearchUrl(Category c, WallpaperSort sort, int page, int minW, int minH, string seed)
    {
        var s = sort switch { WallpaperSort.BuAy => "toplist&topRange=1M", WallpaperSort.Karisik => "random&seed=" + seed, WallpaperSort.EnYeni => "date_added", _ => "favorites" };
        return $"https://wallhaven.cc/api/v1/search?q={Uri.EscapeDataString(c.Query + Exclude)}&categories={c.Kind}&purity=100&atleast={minW}x{minH}&ratios=landscape&order=desc&sorting={s}&page={page}";
    }

    public static (List<Wallpaper> Items, int LastPage) ParseSearch(string json)
    {
        using var d = JsonDocument.Parse(json); var l = new List<Wallpaper>();
        foreach (var x in d.RootElement.GetProperty("data").EnumerateArray())
        {
            if (Str(x, "purity") != "sfw") continue;
            var w = new Wallpaper { Id = "wh-" + Str(x, "id"), Full = Str(x, "path"), Page = Str(x, "url"), Title = Str(x, "resolution") };
            if (x.TryGetProperty("thumbs", out var t)) w.Thumb = Str(t, "small") is { Length: > 0 } s ? s : Str(t, "large");
            if (SafeId(w.Id) && Trusted(w.Full, "wallhaven.cc") && Trusted(w.Thumb, "wallhaven.cc")) l.Add(w);
        }
        int last = d.RootElement.TryGetProperty("meta", out var m) && m.TryGetProperty("last_page", out var p) && p.TryGetInt32(out var n) ? n : 1;
        return (l, last);
    }

    /// <summary>Bing en çok iki haftalık geçmiş verir: ilk sayfa bugünden, ikincisi bir hafta öncesinden başlar.</summary>
    public static string DailyUrl(int page) => $"https://www.bing.com/HPImageArchive.aspx?format=js&idx={(page <= 1 ? 0 : 7)}&n=8&mkt=tr-TR";

    public static List<Wallpaper> ParseDaily(string json)
    {
        using var d = JsonDocument.Parse(json); var l = new List<Wallpaper>();
        foreach (var x in d.RootElement.GetProperty("images").EnumerateArray())
        {
            var b = "https://www.bing.com" + Str(x, "urlbase"); var w = new Wallpaper { Id = "bing-" + Str(x, "startdate"), Full = b + "_UHD.jpg", Thumb = b + "_400x240.jpg", Page = Str(x, "copyrightlink"), Title = Str(x, "copyright") };
            if (!w.Page.StartsWith("https://", StringComparison.Ordinal)) w.Page = "";
            if (SafeId(w.Id) && Str(x, "urlbase").StartsWith('/') && Trusted(w.Full, "bing.com")) l.Add(w);
        }
        return l;
    }

    static string Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    /// <summary>Kimlik dosya adı olarak kullanılır.</summary>
    static bool SafeId(string id) => id.Length is > 3 and < 60 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && id[^1] != '-';
    static bool Trusted(string url, string host) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && (u.Host == host || u.Host.EndsWith("." + host, StringComparison.Ordinal));

    /// <summary>Dosyanın gerçekten resim olduğunu ilk baytlarından anlar; değilse null.</summary>
    public static string? ImageExt(ReadOnlySpan<byte> b) =>
        b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? ".jpg" : b.Length > 8 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G' ? ".png" : null;

    /// <summary>Değişim zamanı geldi mi? Günlük seçimde takvim günü değişince, diğerlerinde süre dolunca.</summary>
    public static bool Due(DateTime last, DateTime now, int minutes) => minutes >= 1440 ? now.Date != last.Date : now < last || (now - last).TotalMinutes >= minutes;

    /// <summary>Kategorilerin denenme sırası: ağırlıklı kategori dörtte üç olasılıkla öne geçer, gerisi rastgele dizilir.</summary>
    public static List<string> Order(IEnumerable<string> cats, string main, Random rnd)
    {
        var rest = cats.Where(c => c != main && Find(c) != null).Distinct().OrderBy(_ => rnd.Next()).ToList(); if (Find(main) == null) return rest;
        rest.Insert(rest.Count == 0 || rnd.Next(4) < 3 ? 0 : 1, main); return rest;
    }

    /// <summary>Son kullanılanlardan kaçınarak rastgele seçer; hepsi kullanılmışsa en eskiyi verir.</summary>
    public static Wallpaper? Pick(IReadOnlyList<Wallpaper> items, IReadOnlyList<string> history, Random rnd)
    {
        if (items.Count == 0) return null;
        var fresh = items.Where(w => !history.Contains(w.Id)).ToList();
        if (fresh.Count > 0) return fresh[rnd.Next(fresh.Count)];
        return items.OrderBy(w => history.ToList().LastIndexOf(w.Id)).First();
    }
    public static string Interval(int m) => m switch { >= 1440 => "Her gün", >= 60 => string.Create(CultureInfo.InvariantCulture, $"{m / 60} saat"), _ => $"{m} dk" };
}
