using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kiyi.UI;

/// <summary>Çubuktaki uygulama grupları ve klasörler.</summary>
public sealed partial class DockWindow
{
    static bool IsGroup(Item it) => it.Pin?.Kind == PinKind.Grup;
    static bool IsFolder(Item it) => it.Pin?.Kind == PinKind.Klasor;
    static string PinKey(PinnedApp p) => p.Kind switch { PinKind.Grup => "grup:" + p.Name + "|" + string.Join("|", p.Apps!.Select(a => a.AppId + a.Path)), PinKind.Klasor => "klasor:" + p.Path, _ => "pin:" + p.AppId + "|" + p.Path };

    /// <summary>Gruptaki ilk dört uygulamanın küçük simgeleri.</summary>
    public static void GroupIcon(IReadOnlyList<PinnedApp> apps, Action<ImageSource> done)
    {
        var got = new ImageSource?[Math.Min(4, apps.Count)];
        void Draw()
        {
            var g = new DrawingGroup();
            using (var d = g.Open())
            {
                d.DrawRoundedRectangle(Theme.Get("AccentSoft"), null, new Rect(0, 0, 48, 48), 12, 12);
                for (int i = 0; i < got.Length; i++) if (got[i] is { } s) d.DrawImage(s, got.Length == 1 ? new Rect(10, 10, 28, 28) : new Rect(6 + i % 2 * 19, (got.Length == 2 ? 15.5 : 6) + i / 2 * 19, 17, 17));
            }
            done(new DrawingImage(g));
        }
        Draw(); for (int i = 0; i < got.Length; i++) { int n = i; IconService.Get(apps[i].Path, apps[i].AppId, default, s => { if (s == null) return; got[n] = s; Draw(); }); }
    }

    /// <summary>Kapalı uygulamaları açar; hepsi zaten açıksa pencerelerini öne getirir.</summary>
    void OpenGroup(Item it)
    {
        ClosePopup(); var apps = it.Pin!.Apps!; WindowInfo? Win(PinnedApp a) => _app.Shell.Windows.FirstOrDefault(w => Logic.SameApp(a, w.AppId, w.Exe));
        var off = apps.Where(a => Win(a) == null).ToList();
        if (off.Count == 0) foreach (var a in apps.AsEnumerable().Reverse()) Native.Activate(Win(a)!.Hwnd);
        else foreach (var a in off) if (WindowsActions.Launch(a) is { } bad) _app.Report($"{a.Name}: {bad}");
    }

    ContextMenu PinMenu(Item it)
    {
        var m = new ContextMenu(); var pin = it.Pin!;
        void Drop() { O.Pins.Remove(pin); SettingsStore.Save(); _app.SyncDocks(); }
        if (IsFolder(it)) { m.Items.Add(Ui.Item("Klasörü Gezgin'de aç", () => _app.Report(WindowsActions.Open(pin.Path)))); m.Items.Add(Ui.Item("Çubuktan kaldır", Drop)); return m; }
        m.Items.Add(Ui.Item("Hepsini aç", () => OpenGroup(it))); m.Items.Add(new System.Windows.Controls.Separator());
        foreach (var a in pin.Apps!) m.Items.Add(Ui.Item(a.Name, () => _app.Report(WindowsActions.Launch(a))));
        m.Items.Add(new System.Windows.Controls.Separator()); m.Items.Add(Ui.Item("Grubu düzenle", () => _app.ShowSettings("cubuk")));
        m.Items.Add(Ui.Item("Grubu dağıt", () => { int i = Math.Max(0, O.Pins.IndexOf(pin)); O.Pins.Remove(pin); O.Pins.InsertRange(i, pin.Apps!.Where(a => !O.Pins.Any(p => Logic.SameApp(p, a.AppId, a.Path)))); SettingsStore.Save(); _app.SyncDocks(); }));
        m.Items.Add(Ui.Item("Çubuktan kaldır", Drop)); return m;
    }

    /// <summary>"Gruba ekle": sabitlenmiş uygulama grubun içine taşınır.</summary>
    MenuItem GroupMenu(Item it)
    {
        var m = new MenuItem { Header = "Gruba ekle" }; var a = AppOf(it);
        void Into(Action add) { if (it.Pin != null) O.Pins.Remove(it.Pin); add(); SettingsStore.Save(); _app.SyncDocks(); }
        foreach (var g in O.Pins.Where(p => p.Kind == PinKind.Grup).ToList()) m.Items.Add(Ui.Item(g.Name, () => Into(() => { if (!g.Apps!.Any(x => Logic.SameApp(x, a.AppId, a.Path))) g.Apps!.Add(a); })));
        if (m.Items.Count > 0) m.Items.Add(new System.Windows.Controls.Separator());
        m.Items.Add(Ui.Item("Yeni grup", () => { int i = it.Pin != null ? O.Pins.IndexOf(it.Pin) : O.Pins.Count; Into(() => O.Pins.Insert(Math.Clamp(i, 0, O.Pins.Count), new PinnedApp { Kind = PinKind.Grup, Name = NewGroupName(), Apps = new() { a } })); }));
        return m;
    }
    public static string NewGroupName() { for (int i = 1; ; i++) { var n = i == 1 ? "Grup" : $"Grup {i}"; if (SettingsStore.Current.Dock.Pins.All(p => p.Kind != PinKind.Grup || p.Name != n)) return n; } }
    /// <summary>Klasörü çubuğa sabitler; zaten varsa bir şey yapmaz.</summary>
    public static bool PinFolder(string path)
    {
        var pins = SettingsStore.Current.Dock.Pins; if (!Directory.Exists(path) || pins.Any(p => p.Kind == PinKind.Klasor && p.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return false;
        var name = Path.GetFileName(path.TrimEnd('\\')); pins.Add(new PinnedApp { Kind = PinKind.Klasor, Path = path, Name = name.Length > 0 ? name : path }); return true;
    }

    // ---- Klasör içeriği ----
    bool _folderOpen; int _folderGen;
    sealed record Entry(string Path, bool Dir, DateTime At);
    static (List<Entry> Items, int All, string? Problem) Read(string dir)
    {
        try
        {
            var all = new DirectoryInfo(dir).EnumerateFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).Select(f => new Entry(f.FullName, (f.Attributes & FileAttributes.Directory) != 0, f.CreationTime > f.LastWriteTime ? f.CreationTime : f.LastWriteTime)).ToList();
            return (all.OrderByDescending(e => e.At).Take(40).ToList(), all.Count, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return (new(), 0, e is DirectoryNotFoundException ? "Klasör bulunamadı" : "Klasör okunamadı"); }
    }
    /// <summary>Görüntü ve tanılama için ilk klasörü açar.</summary>
    public async Task<FrameworkElement?> ShowFolder() { var it = _items.Values.FirstOrDefault(IsFolder); if (it == null) return null; OpenFolder(it); for (int i = 0; i < 40 && !_folderOpen; i++) await Task.Delay(50); _popClose.Stop(); return _folderOpen ? _popup.Child as FrameworkElement : null; }
    public void HideFolder() => ClosePopup();
    async void OpenFolder(Item it)
    {
        if (_folderOpen && _popItem == it) { ClosePopup(); return; }
        ClosePopup(); int gen = ++_folderGen; var pin = it.Pin!; var (items, all, problem) = await Task.Run(() => Read(pin.Path)); if (gen != _folderGen || _gone || !IsVisible) return;
        var p = Ui.Col(0);
        foreach (var e in items)
        {
            var img = new Image { Width = 26, Height = 26 }; IconService.File(e.Path, e.Dir, s => img.Source = s); var name = Path.GetFileName(e.Path);
            var t = Ui.Col(0, Ui.Text(name, 13), Ui.Text(Logic.Ago(e.At, DateTime.Now), 11.5, "Dim")); t.Margin = new Thickness(11, 0, 0, 0);
            var b = Ui.Button(Ui.Cols("auto,*", img, t), () => { ClosePopup(); _app.Report(WindowsActions.Open(e.Path)); }, null, name); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(9, 6, 9, 6);
            Point? down = null; b.PreviewMouseLeftButtonDown += (_, x) => down = x.GetPosition(b); b.PreviewMouseLeftButtonUp += (_, _) => down = null;
            b.PreviewMouseMove += (_, x) =>
            {
                if (down is not { } d || x.LeftButton != MouseButtonState.Pressed || (x.GetPosition(b) - d).Length < 8) return; down = null; b.ReleaseMouseCapture(); _popClose.Stop();
                DragDrop.DoDragDrop(b, new DataObject(DataFormats.FileDrop, new[] { e.Path }), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); ClosePopup();
            };
            p.Children.Add(b);
        }
        if (items.Count == 0) { var x = Ui.Empty("folder-open", problem ?? "Klasör boş"); x.Margin = new Thickness(0, 22, 0, 22); p.Children.Add(x); }
        var head = Ui.Text(pin.Name, 13.5, "Text", FontWeights.SemiBold); head.Margin = new Thickness(9, 0, 8, 0); var open = Ui.Button(Ui.Text(all > items.Count ? $"Tümü ({all})" : "Gezgin'de aç", 12), () => { ClosePopup(); _app.Report(WindowsActions.Open(pin.Path)); }, "Soft");
        var top = Ui.Cols("*,auto", head, open); top.Margin = new Thickness(0, 2, 2, 6); var list = Ui.Scroll(p); list.MaxHeight = 400; var body = Ui.Rows("auto,*", top, list); body.Width = 290;
        ShowPopup(body, it.Root); _popItem = it; _folderOpen = true; _popOut = -8; _popClose.Start(); // imlecin simgeden listeye geçmesine süre tanı
    }
}
