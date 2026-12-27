using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Kiyi;

/// <summary>Windows'a bağlı olmayan, test edilebilen küçük işler.</summary>
public static class Logic
{
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    // ---- Bildirim içeriği ----
    public static (string Title, string Body, string? Url)? ParseToast(byte[] payload)
    {
        try
        {
            using var ms = new MemoryStream(payload);
            var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
            using var r = System.Xml.XmlReader.Create(ms, settings);
            var root = XDocument.Load(r).Root;
            if (root == null || root.Name.LocalName != "toast") return null;
            var binding = root.Descendants().FirstOrDefault(e => e.Name.LocalName == "binding");
            if (binding == null) return null;
            var texts = binding.Descendants().Where(e => e.Name.LocalName == "text")
                .Select(e => e.Value.Trim())
                .Where(t => t.Length > 0 && !(t.StartsWith('{') && t.EndsWith('}'))).ToList();
            if (texts.Count == 0) return null;
            string? url = null;
            if ((string?)root.Attribute("activationType") == "protocol" &&
                Uri.TryCreate((string?)root.Attribute("launch"), UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
                url = (string?)root.Attribute("launch");
            return (texts[0], string.Join("\n", texts.Skip(1)), url);
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>"Kiyi-0.6.0" klasör adındaki sürüm; başka adlarda null.</summary>
    public static Version? FolderVersion(string name) => name.StartsWith("Kiyi-", StringComparison.OrdinalIgnoreCase) && name.Count(c => c == '.') == 2 && Version.TryParse(name[5..], out var v) ? v : null;

    /// <summary>Çöküş kodları 0xC… ve 0xE… ile başlar. Görev Yöneticisi'nden kapatma (1, -1) ve bir dakika dolmadan çökme sayılmaz: açılışta çöken kopya sonsuz döngüye girmesin.</summary>
    public static bool Crashed(int exit, TimeSpan lived) => ((uint)exit >> 28) is 0xC or 0xE && lived > TimeSpan.FromMinutes(1);

    // ---- Tam ekran ----
    public readonly record struct Cover(IntPtr Monitor, bool Full, bool Topmost, bool Front);

    /// <summary>En üstteki penceresi tam ekran olan monitörler. Hep üstte duran küçük pencereler (resim içinde resim gibi) sayılmaz.</summary>
    public static HashSet<IntPtr> FullscreenMonitors(IEnumerable<Cover> topDown)
    {
        var seen = new HashSet<IntPtr>(); var full = new HashSet<IntPtr>();
        foreach (var w in topDown)
            if ((w.Full || w.Front || !w.Topmost) && seen.Add(w.Monitor) && w.Full) full.Add(w.Monitor);
        return full;
    }

    /// <summary>Pencere bütün ekranı kaplıyor mu? Büyütülmüş çerçeveli pencere, ancak çubuğa ayrılan yeri de örtüyorsa ya da ekranla birebir aynıysa tam ekrandır.</summary>
    public static bool Fills((int L, int T, int R, int B) r, (int L, int T, int R, int B) m, (int L, int T, int R, int B) work, bool maximizedFrame)
    {
        if (r.L > m.L || r.T > m.T || r.R < m.R || r.B < m.B) return false;
        const int overhang = 20;
        bool reserved = work.L - m.L > overhang || work.T - m.T > overhang || m.R - work.R > overhang || m.B - work.B > overhang;
        return !maximizedFrame || reserved || r == m;
    }

    // ---- Dosya arama ve hız ----
    /// <summary>Windows arama dizini için dosya adı koşulu. Yalnızca harf ve rakam geçer, sorgu dışına çıkılamaz.</summary>
    public static string? FileQuery(string q)
    {
        var words = new string(q.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6).ToList();
        return words.Sum(w => w.Length) < 2 ? null : "CONTAINS(System.FileName,'" + string.Join(" AND ", words.Select(w => $"\"{w}*\"")) + "')";
    }
    public static string Rate(double bytes)
    {
        string[] u = { "B", "KB", "MB", "GB" }; int i = 0; while (bytes >= 1000 && i < 3) { bytes /= 1024; i++; }
        return bytes.ToString(i > 0 && bytes < 10 ? "0.#" : "0", CultureInfo.GetCultureInfo("tr-TR")) + " " + u[i] + "/sn";
    }

    // ---- Pencere gruplama ----
    /// <summary>Aynı uygulamanın pencerelerini tek düğmede toplayan anahtar.</summary>
    public static string GroupKey(string? appId, string? exePath)
    {
        bool own = appId != null && (appId.Contains('!') || appId.Contains("_crx_", StringComparison.OrdinalIgnoreCase));
        if (own) return "id:" + appId!.ToLowerInvariant();
        if (!string.IsNullOrEmpty(exePath)) return "exe:" + exePath.ToLowerInvariant();
        return "id:" + (appId ?? "").ToLowerInvariant();
    }

    public static bool SameApp(PinnedApp pin, string? appId, string? exePath) =>
        GroupKey(string.IsNullOrEmpty(pin.AppId) ? null : pin.AppId, pin.Path) == GroupKey(appId, exePath)
        || (pin.AppId.Length > 0 && string.Equals(pin.AppId, appId, StringComparison.OrdinalIgnoreCase));

    // ---- Arama ----
    static string Fold(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Replace('ı', 'i').Replace('İ', 'i').Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    /// <summary>0 = eşleşmiyor; büyük puan önce gelir. "gorev" yazınca "Görev" de bulunur.</summary>
    public static int Score(string query, string name)
    {
        var q = Fold(query.Trim()); var n = Fold(name);
        if (q.Length == 0) return 0;
        if (n == q) return 1000;
        if (n.StartsWith(q)) return 800 - Math.Min(n.Length, 200);
        var words = n.Split(' ', '-', '_', '.', '(');
        if (words.Any(w => w.StartsWith(q))) return 600 - Math.Min(n.Length, 200);
        if (q.Length >= 2 && string.Concat(words.Where(w => w.Length > 0).Select(w => w[0])).StartsWith(q)) return 380;
        if (n.Contains(q)) return 350 - Math.Min(n.Length, 200);
        return 0;
    }

    // ---- Hesap makinesi ----
    /// <summary>"12*(3+4,5)" gibi işlemleri çözer; işlem değilse null.</summary>
    public static string? Calculate(string text)
    {
        var s = text.Trim().TrimEnd('=').Replace(" ", "").Replace(',', '.').Replace('×', '*').Replace('÷', '/');
        if (s.Length is 0 or > 200 || !s.Any(char.IsAsciiDigit) || !s.Any(c => "+-*/^%".Contains(c))) return null;
        int i = 0, depth = 0;
        double? Expr()
        {
            var a = Term();
            while (a != null && i < s.Length && s[i] is '+' or '-') { var op = s[i++]; var b = Term(); a = b == null ? null : op == '+' ? a + b : a - b; }
            return a;
        }
        double? Term()
        {
            var a = Unary();
            while (a != null && i < s.Length && s[i] is '*' or '/' or '%') { var op = s[i++]; var b = Unary(); a = b == null ? null : op == '*' ? a * b : op == '/' ? a / b : a % b; }
            return a;
        }
        double? Unary()
        {
            if (++depth > 250) return null;
            if (i < s.Length && s[i] == '-') { i++; return -Unary(); }
            var a = Atom();
            if (a != null && i < s.Length && s[i] == '^') { i++; var b = Unary(); a = b == null ? null : Math.Pow(a.Value, b.Value); }
            return a;
        }
        double? Atom()
        {
            if (i < s.Length && s[i] == '(') { i++; var v = Expr(); if (v == null || i >= s.Length || s[i] != ')') return null; i++; return v; }
            int st = i; while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] == '.')) i++;
            return double.TryParse(s.AsSpan(st, i - st), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : null;
        }
        var r = Expr();
        if (r == null || i != s.Length || !double.IsFinite(r.Value)) return null;
        return Math.Round(r.Value, 10).ToString("#,0.##########", Tr);
    }

    // ---- Zaman ----
    public static string Ago(DateTime t, DateTime now)
    {
        var d = now - t;
        if (d.TotalMinutes < 1) return "şimdi";
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes} dk";
        if (t.Date == now.Date) return t.ToString("HH:mm");
        if (t.Date == now.Date.AddDays(-1)) return "dün";
        return t.ToString("d MMM", Tr);
    }

    public static string Span(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";

    /// <summary>Pazartesi başlayan 6 haftalık takvim ızgarasının ilk günü.</summary>
    public static DateTime GridStart(DateTime month)
    {
        var first = new DateTime(month.Year, month.Month, 1);
        return first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
    }

    // ---- Kısayol ----
    [Flags] public enum Mods : uint { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

    public static (Mods Mods, string Key)? ParseHotkey(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = Mods.None; string? key = null;
        foreach (var p in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            switch (p.ToLowerInvariant())
            {
                case "alt": m |= Mods.Alt; break;
                case "ctrl": m |= Mods.Ctrl; break;
                case "shift": m |= Mods.Shift; break;
                case "win": m |= Mods.Win; break;
                default: if (key != null) return null; key = p; break;
            }
        return key == null || m == Mods.None ? null : (m, key);
    }

    // ---- Dock büyütme ----
    /// <summary>İmlece uzaklığa göre 1..max arası yumuşak büyütme.</summary>
    public static double Magnify(double distance, double reach, double max)
    {
        var x = Math.Abs(distance) / reach;
        return x >= 1 ? 1 : 1 + (max - 1) * (0.5 + 0.5 * Math.Cos(Math.PI * x));
    }
}
