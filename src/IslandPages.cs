using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kiyi.UI;

public sealed partial class IslandWindow
{
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    bool _draggingOut; DateTime _month = DateTime.Today, _day = DateTime.Today;

    UIElement BuildPage(string id) => id switch
    {
        "muzik" => Music(), "bildirim" => Notices(), "takvim" => CalendarPage(), "notlar" => Notes(),
        "zamanlayici" => TimerPage(), "pano" => Clips(), "raf" => Shelf(), "hava" => WeatherPage(), "sistem" => LoadPage(), _ => Controls()
    };

    /// <summary>İçeriği yerinde yenilenen sayfa: veri değişince yalnızca bu kısım yeniden kurulur.</summary>
    ContentControl Live(Func<UIElement> build)
    {
        var c = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        void Do() => c.Content = build();
        _refresh = Do; Do(); return c;
    }

    UIElement Music()
    {
        string sig = "";
        var c = new ContentControl { Focusable = false, VerticalContentAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        void Build()
        {
            var m = _app.Media.State;
            var now = m == null ? "yok" : $"{m.SourceId}|{m.Title}|{m.Artist}|{m.Playing}|{m.Art?.GetHashCode()}|{m.Duration}|{string.Join(",", _app.Media.Sources)}|{_app.Lyrics.Lines.Count}";
            if (now == sig) return; sig = now;
            if (m == null) { _tick = null; c.Content = Ui.Empty("music", "Şu an çalan bir şey yok", "Spotify, tarayıcı ya da başka bir oynatıcı başlatınca burada görünür."); return; }

            var title = Ui.Text(m.Title, 18, "Text", FontWeights.SemiBold); var artist = Ui.Text(m.Artist, 13.5, "Dim");
            var seek = new Slider { Minimum = 0, Maximum = Math.Max(1, m.Duration.TotalSeconds), IsEnabled = m.CanSeek && m.Duration > TimeSpan.Zero };
            var pos = Ui.Text("", 11.5, "Dim"); var len = Ui.Text(m.Duration > TimeSpan.Zero ? Logic.Span(m.Duration) : "", 11.5, "Dim"); len.HorizontalAlignment = HorizontalAlignment.Right;
            bool own = false, drag = false;
            seek.PreviewMouseLeftButtonDown += (_, _) => drag = true;
            seek.PreviewMouseLeftButtonUp += (_, _) => { drag = false; _app.Media.Seek(TimeSpan.FromSeconds(seek.Value)); };
            var vol = VolumeRow(out var volTick);
            var play = Ui.Button(Ui.Icon(m.Playing ? "pause" : "play", 20), _app.Media.Toggle, "Primary", m.Playing ? "Duraklat" : "Çal"); play.Padding = new Thickness(11);
            var ctl = Ui.Row(6, Ui.IconButton("skip-back", "Önceki", _app.Media.Prev, 19), play, Ui.IconButton("skip-forward", "Sonraki", _app.Media.Next, 19));
            if (_app.Media.Sources.Count > 1)
                ctl.Children.Add(new Border { Margin = new Thickness(10, 0, 0, 0), Child = Ui.Button(Ui.Text("Kaynak değiştir", 12), () =>
                {
                    var l = _app.Media.Sources; _app.Media.Choose(l[(l.IndexOf(m.SourceId) + 1) % l.Count]);
                }, "Soft"), VerticalAlignment = VerticalAlignment.Center });
            var info = Ui.Col(3, title, artist, new Border { Height = 5 }, seek, Ui.Cols("*,*", pos, len), ctl);
            info.VerticalAlignment = VerticalAlignment.Center; info.Margin = new Thickness(20, 0, 4, 0);
            bool words = _app.Lyrics.Lines.Count > 0; var line = Center(Ui.Text("", 14.5, "Text", FontWeights.SemiBold)); var next = Center(Ui.Text("", 12.5, "Dim"));
            var top = Ui.Cols("auto,*", Ui.Image(m.Art, words ? 128 : 158, 16, "music"), info);
            c.Content = words ? Ui.Rows("*,auto,auto", top, Ui.Col(1, line, next), vol) : Ui.Rows("*,auto", top, vol);
            _tick = () =>
            {
                volTick(); if (words) { line.Text = _app.Lyrics.Current() is { Length: > 0 } l ? l : "♪"; next.Text = _app.Lyrics.Next() ?? ""; }
                if (_app.Media.State is not { } s || drag) return;
                own = true; seek.Value = s.Now.TotalSeconds; own = false; pos.Text = Logic.Span(s.Now);
            };
            _ = own; _tick();
        }
        _refresh = Build; Build(); return c;
    }

    UIElement VolumeRow(out Action tick)
    {
        var a = _app.Audio; bool own = false;
        var icon = new ContentControl { Focusable = false }; string shown = "";
        var mute = Ui.Button(icon, a.ToggleMute, null, "Sesi aç/kapat");
        var s = new Slider { Minimum = 0, Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0), IsEnabled = a.Available };
        var t = Ui.Text("", 12, "Dim");
        s.ValueChanged += (_, _) => { if (!own) a.Set(s.Value); };
        tick = () =>
        {
            own = true; if (!s.IsMouseCaptureWithin) s.Value = a.Volume; own = false;
            t.Text = !a.Available ? "Yok" : a.Muted ? "Sessiz" : $"%{a.Volume * 100:0}";
            var i = VolumeIcon(a); if (i != shown) { shown = i; icon.Content = Ui.Icon(i, 17); }
        };
        tick();
        return Ui.Cols("auto,*,44", mute, s, t);
    }

    UIElement Notices() => Live(() =>
    {
        var o = SettingsStore.Current.Notifications; var svc = _app.Notices;
        var quiet = Ui.Button(Ui.Row(7, Ui.Icon(o.Quiet ? "bell-off" : "bell", 15), Ui.Text(o.Quiet ? "Sessiz mod açık" : "Sessiz mod", 12)), () => { o.Quiet = !o.Quiet; SettingsStore.Commit(); }, "Soft");
        var clear = Ui.Button(Ui.Text("Listeyi temizle", 12), svc.Clear, "Soft"); clear.IsEnabled = svc.Items.Count > 0;
        var bar = Ui.Cols("auto,*,auto", quiet, new Border(), clear);
        UIElement body;
        if (svc.Problem != null) body = Ui.Empty("bell-off", "Windows bildirimleri okunamıyor", svc.Problem);
        else if (svc.Items.Count == 0) body = Ui.Empty("bell", "Yeni bildirim yok");
        else
        {
            var list = Ui.Col(6);
            foreach (var n in svc.Items.Take(40))
            {
                var img = Ui.Image(null, 32, 9, "bell");
                IconService.Get(null, n.AppId, default, s => { if (s != null) { img.Background = new ImageBrush(s) { Stretch = Stretch.Uniform }; img.Child = null; } });
                var txt = Ui.Col(1, Ui.Text(n.Title, 13, "Text", FontWeights.SemiBold)); txt.Margin = new Thickness(11, 0, 8, 0); txt.VerticalAlignment = VerticalAlignment.Center;
                if (n.Body.Length > 0) { var b = Ui.Text(n.Body, 12.5, "Dim"); b.TextWrapping = TextWrapping.Wrap; b.MaxHeight = 34; txt.Children.Add(b); }
                txt.Children.Add(Ui.Text($"{n.App}, {Logic.Ago(n.Time, DateTime.Now)}", 11.5, "Dim"));
                var act = Ui.Row(0, Ui.IconButton("bell-off", $"{n.App} bildirimlerini sustur", () => { if (!o.MutedApps.Contains(n.AppId)) o.MutedApps.Add(n.AppId); foreach (var x in svc.Items.Where(x => x.AppId == n.AppId).ToList()) svc.Remove(x); SettingsStore.Commit(); }, 14, 7),
                    Ui.IconButton("x", "Kaldır", () => svc.Remove(n), 14, 7));
                var card = Ui.Button(Ui.Cols("auto,*,auto", img, txt, act), () => { _app.OpenNotice(n); Close_(); }, "Soft");
                card.HorizontalContentAlignment = HorizontalAlignment.Stretch; card.Padding = new Thickness(10, 8, 6, 8);
                list.Children.Add(new Border { Child = card, Margin = new Thickness(0, list.Children.Count > 0 ? 6 : 0, 4, 0) });
            }
            body = Ui.Scroll(list);
        }
        ((FrameworkElement)body).Margin = new Thickness(0, 10, 0, 0);
        return Ui.Rows("auto,*", bar, body);
    });

    UIElement CalendarPage()
    {
        if (_day < DateTime.Today) { _day = DateTime.Today; _month = _day; }
        var add = new TextBox { Tag = "Hatırlat: yarın 9:30 diş hekimi", FontSize = 12.5, MaxLength = 160 };
        var list = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch }; var grid = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        var hint = Ui.Text("Bir saat ya da gün yaz: 15:30, yarın, 20 dk, her salı", 11.5, "Accent"); hint.Margin = new Thickness(2, 4, 0, 0); hint.Visibility = Visibility.Collapsed; hint.TextWrapping = TextWrapping.Wrap;
        add.TextChanged += (_, _) => hint.Visibility = Visibility.Collapsed;
        add.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || add.Text.Trim().Length == 0) return;
            if (ReminderText.Parse(add.Text, DateTime.Now, _day) is not { } r) { hint.Visibility = Visibility.Visible; return; }
            add.Clear(); _app.Data.Data.Reminders.Add(r); _day = r.At.Date; _month = _day; _app.Data.Touch();
        };
        void Build() { list.Content = Agenda(); grid.Content = MonthGrid(); }
        _refresh = Build; Build();
        var left = Ui.Rows("*,auto", list, Ui.Col(0, add, hint)); left.Margin = new Thickness(0, 0, 16, 0);
        return Ui.Cols("*,264", left, grid);
    }

    UIElement Agenda()
    {
        var now = DateTime.Now; bool today = _day == now.Date;
        var head = Ui.Col(0, Ui.Text(today ? "Bugün" : _day == now.Date.AddDays(1) ? "Yarın" : _day.ToString("dddd", Tr), 13, "Accent", FontWeights.SemiBold), Ui.Text(_day.ToString("d MMMM", Tr), 24, "Text", FontWeights.SemiBold), Ui.Text($"{ISOWeek.GetWeekOfYear(_day)}. hafta, yılın {_day.DayOfYear}. günü", 11.5, "Dim"));
        head.Margin = new Thickness(0, 0, 0, 8); var p = Ui.Col(0);
        void Line(string icon, string when, string text, string? tip, Action? del, bool past)
        {
            var t = Ui.Text(text, 13); t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new Thickness(8, 0, 0, 0); var h = Ui.Text(when, 12.5, "Dim"); h.Margin = new Thickness(8, 0, 0, 0); h.VerticalAlignment = t.VerticalAlignment = VerticalAlignment.Center;
            var g = Ui.Cols("auto,auto,*,auto", Ui.Icon(icon, 14, "Accent"), h, t, del != null ? Ui.IconButton("x", "Sil", del, 13, 5) : new Border()); g.MinHeight = 27; g.ToolTip = tip ?? text; if (past) g.Opacity = .5; g.Background = Brushes.Transparent; p.Children.Add(g);
        }
        foreach (var e in _app.Calendar.Events.Where(e => e.On(_day)))
            Line("calendar", e.AllDay ? "Tüm gün" : e.Start.Date < _day ? "Sürüyor" : e.Start.ToString("HH:mm"), e.Title, $"{e.Title}\n{(e.AllDay ? "Tüm gün" : $"{e.Start:HH:mm} - {e.End:HH:mm}")}{(e.Place.Length > 0 ? "\n" + e.Place : "")}", null, !e.AllDay && e.End < now);
        foreach (var r in _app.Data.Data.Reminders.Where(r => Due(r, _day)).OrderBy(r => r.At.TimeOfDay))
            Line(r.Repeat == Repeat.Yok ? "bell-ring" : "repeat", r.At.ToString("HH:mm"), r.Text, r.Repeat switch { Repeat.HerGun => r.Text + "\nHer gün", Repeat.HerHafta => r.Text + "\nHer hafta", _ => null }, () => { _app.Data.Data.Reminders.Remove(r); _app.Data.Touch(); }, false);
        if (p.Children.Count == 0)
        {
            p.Children.Add(Ui.Text("Bu gün için kayıt yok.", 12.5, "Dim"));
            if (_app.Data.Data.Calendars.Count == 0) { var b = Ui.Button(Ui.Text("Takvimini bağla", 12), () => { Close_(); _app.ShowSettings("icerik"); }, "Soft"); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(b); }
        }
        return Ui.Rows("auto,*", head, Ui.Scroll(p));
    }
    static bool Due(Reminder r, DateTime day) => r.At.Date == day || r.At.Date < day && (r.Repeat == Repeat.HerGun || r.Repeat == Repeat.HerHafta && (day - r.At.Date).Days % 7 == 0);

    UIElement MonthGrid()
    {
        var now = DateTime.Today; void Go(int d) { _month = _month.AddMonths(d); _refresh?.Invoke(); }
        var name = Ui.Button(Ui.Text(_month.ToString("MMMM yyyy", Tr), 13.5, "Text", FontWeights.SemiBold), () => { _month = _day = DateTime.Today; _refresh?.Invoke(); }, null, "Bugüne dön");
        name.Padding = new Thickness(6, 4, 6, 4); name.HorizontalAlignment = HorizontalAlignment.Left;
        var head = Ui.Cols("*,auto,auto", name, Ui.IconButton("chevron-left", "Önceki ay", () => Go(-1), 15, 6), Ui.IconButton("chevron-right", "Sonraki ay", () => Go(1), 15, 6));
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, Rows = 7 };
        foreach (var d in new[] { "Pt", "Sa", "Ça", "Pe", "Cu", "Ct", "Pz" }) { var t = Ui.Text(d, 11.5, "Dim"); t.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(t); }
        var start = Logic.GridStart(_month); var busy = new HashSet<DateTime>();
        for (int i = 0; i < 42; i++) { var d = start.AddDays(i); if (_app.Calendar.Events.Any(e => e.On(d)) || _app.Data.Data.Reminders.Any(r => r.Repeat != Repeat.HerGun && Due(r, d))) busy.Add(d); }
        for (int i = 0; i < 42; i++)
        {
            var d = start.AddDays(i); bool today = d == now, sel = d == _day;
            var t = Ui.Text(d.Day.ToString(), 12.5, today ? "OnAccent" : "Text", today || sel ? FontWeights.SemiBold : null); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            var dot = new System.Windows.Shapes.Ellipse { Width = 3.5, Height = 3.5, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2), Visibility = busy.Contains(d) ? Visibility.Visible : Visibility.Hidden }; dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, today ? "OnAccentBrush" : "AccentBrush");
            var c = new Grid(); c.Children.Add(t); c.Children.Add(dot);
            var b = new Border { Width = 27, Height = 27, CornerRadius = new CornerRadius(13.5), Child = c, BorderThickness = new Thickness(sel && !today ? 1.4 : 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            b.SetResourceReference(Border.BorderBrushProperty, "AccentBrush"); if (d.Month != _month.Month) b.Opacity = .32; if (today) b.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; _day = d; if (d.Month != _month.Month) _month = d; _refresh?.Invoke(); };
            System.Windows.Automation.AutomationProperties.SetName(b, d.ToString("d MMMM dddd", Tr)); g.Children.Add(b);
        }
        return Ui.Rows("auto,*", head, g);
    }

    UIElement LoadPage()
    {
        var p = _app.Load; _tick = p.Touch; p.Touch();
        return Live(() =>
        {
            if (p.Now is not { } n) return Ui.Empty("activity", "Ölçülüyor");
            var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Rows = 2 };
            void Tile(string icon, string name, string value, string sub, Func<Load, double>? line, double top = 1)
            {
                var v = Ui.Text(value, 20, "Text", FontWeights.SemiBold); v.Margin = new Thickness(0, 4, 0, 0); v.TextTrimming = TextTrimming.CharacterEllipsis; var s = Ui.Text(sub, 11.5, "Dim"); s.TextTrimming = TextTrimming.CharacterEllipsis;
                var c = Ui.Rows("auto,auto,auto,*", Ui.Row(7, Ui.Icon(icon, 14, "Dim"), Ui.Text(name, 12, "Dim")), v, s, line == null ? new Border() : new Spark { Values = p.History.Select(line).ToArray(), Top = top, Margin = new Thickness(0, 5, 0, 0) });
                var k = Ui.Card(c, 10); k.Margin = new Thickness(3); g.Children.Add(k);
            }
            const double GB = 1L << 30; double net = Math.Max(100_000, p.History.Max(x => x.Down));
            Tile("cpu", "İşlemci", Pct(n.Cpu), n.TopCpu is { Cpu: > .005 } a ? $"{a.Name}, {Pct(a.Cpu)}" : "Boşta", x => x.Cpu);
            Tile("memory-stick", "Bellek", Pct(n.Ram), string.Format(Tr, "{0:0.0} / {1:0} GB", n.RamUsed / GB, n.RamTotal / GB), x => x.Ram);
            Tile("monitor", "Ekran kartı", n.Gpu is { } u ? Pct(u) : "Yok", n.Gpu == null ? "Ölçülemiyor" : "3B kullanımı", n.Gpu == null ? null : x => x.Gpu ?? 0);
            Tile("hard-drive", "Disk", n.Disk is { } d ? Pct(d) : "Yok", n.Disk == null ? "Ölçülemiyor" : "Etkin süre", n.Disk == null ? null : x => x.Disk ?? 0);
            Tile("arrow-down-up", "Ağ", Logic.Rate(n.Down), "Gönderilen " + Logic.Rate(n.Up), x => x.Down, net);
            Tile("app-window", "En çok bellek", n.TopRam?.Name ?? "Yok", n.TopRam is { } r ? r.Memory >= GB ? string.Format(Tr, "{0:0.0} GB", r.Memory / GB) : $"{r.Memory >> 20} MB" : "", null);
            return g;
        });
    }
    static string Pct(double v) => $"%{v * 100:0}";

    UIElement Notes()
    {
        var d = _app.Data;
        var list = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        void Build()
        {
            if (d.Data.Todos.Count == 0) { var e = Ui.Text("Yapılacak iş yok.", 12.5, "Dim"); e.VerticalAlignment = VerticalAlignment.Top; e.Margin = new Thickness(2, 6, 0, 0); list.Content = e; return; }
            var p = Ui.Col(0);
            foreach (var t in d.Data.Todos.OrderBy(t => t.Done).ToList())
            {
                var mark = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.6) };
                mark.SetResourceReference(Border.BorderBrushProperty, t.Done ? "AccentBrush" : "DimBrush");
                if (t.Done) { mark.SetResourceReference(Border.BackgroundProperty, "AccentBrush"); mark.Child = Ui.Icon("check", 11, "OnAccent"); }
                var x = Ui.Text(t.Text, 13, t.Done ? "Dim" : "Text"); x.Margin = new Thickness(10, 0, 0, 0); if (t.Done) x.TextDecorations = TextDecorations.Strikethrough;
                var row = Ui.Button(Ui.Cols("auto,*", mark, x), () => { t.Done = !t.Done; d.Touch(); }); row.HorizontalContentAlignment = HorizontalAlignment.Stretch; row.Padding = new Thickness(6);
                p.Children.Add(Ui.Cols("*,auto", row, Ui.IconButton("x", "Sil", () => { d.Data.Todos.Remove(t); d.Touch(); }, 13, 6)));
            }
            list.Content = Ui.Scroll(p);
        }
        _refresh = Build; Build();
        var add = new TextBox { Tag = "Yeni iş ekle, Enter'a bas", FontSize = 13, MaxLength = 200 };
        add.KeyDown += (_, e) => { if (e.Key == Key.Enter && add.Text.Trim().Length > 0) { d.Data.Todos.Insert(0, new TodoItem { Text = add.Text.Trim() }); add.Clear(); d.Touch(); } };
        var note = new TextBox { Tag = "Not defteri. Yazdıkların kendiliğinden kaydedilir.", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 13, Text = d.Data.Note, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top };
        note.TextChanged += (_, _) => { d.Data.Note = note.Text; d.Touch(false); };
        var left = Ui.Rows("auto,*", add, list); list.Margin = new Thickness(0, 6, 0, 0); left.Margin = new Thickness(0, 0, 14, 0);
        return Ui.Cols("*,*", left, note);
    }

    UIElement TimerPage()
    {
        bool? built = null; var c = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        ProgressArc? arc = null; TextBlock? txt = null; bool paused = false; var t = _app.Timer;
        void Build()
        {
            if (built == t.Active && paused == t.Paused) { if (t.Active) { arc!.Value = t.Left / t.Total; arc.InvalidateVisual(); txt!.Text = Logic.Span(t.Left); } return; }
            built = t.Active; paused = t.Paused;
            if (t.Active)
            {
                arc = Ui.Arc(170); arc.Value = t.Left / t.Total; txt = Ui.Text(Logic.Span(t.Left), 36, "Text", FontWeights.SemiBold); txt.HorizontalAlignment = HorizontalAlignment.Center;
                var l = Ui.Text(t.Label, 12.5, "Dim"); l.HorizontalAlignment = HorizontalAlignment.Center;
                var mid = Ui.Col(0, txt, l); mid.VerticalAlignment = VerticalAlignment.Center;
                var ring = new Grid { Width = 170, Height = 170 }; ring.Children.Add(arc); ring.Children.Add(mid);
                var b = Ui.Col(8, Ui.Button(Ui.Row(8, Ui.Icon(t.Paused ? "play" : "pause", 15), Ui.Text(t.Paused ? "Devam et" : "Duraklat", 13, "OnAccent")), t.TogglePause, "Primary"), Ui.Button(Ui.Text("Bitir", 13), t.Cancel, "Soft"));
                b.VerticalAlignment = VerticalAlignment.Center; b.Width = 140; b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(34, 0, 0, 0);
                ring.HorizontalAlignment = HorizontalAlignment.Right; c.Content = Ui.Cols("1.2*,*", ring, b); return;
            }
            Button P(string big, string small, double min, string label)
            {
                var x = Ui.Button(Ui.Col(1, Center(Ui.Text(big, 20, "Text", FontWeights.SemiBold)), Center(Ui.Text(small, 11.5, "Dim"))), () => t.Start(TimeSpan.FromMinutes(min), label), "Soft");
                x.Margin = new Thickness(4); return x;
            }
            var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Rows = 2 };
            g.Children.Add(P("25", "Odaklan", 25, "Odaklanma")); g.Children.Add(P("5", "Kısa mola", 5, "Kısa mola")); g.Children.Add(P("15", "Uzun mola", 15, "Uzun mola")); g.Children.Add(P("50", "Derin çalışma", 50, "Derin çalışma"));
            foreach (var m in new[] { 1, 3, 10, 30 }) g.Children.Add(P(m.ToString(), "dakika", m, $"{m} dakika"));
            var custom = new TextBox { Tag = "Başka süre (dakika)", FontSize = 13, MaxLength = 5 };
            void Go() { if (double.TryParse(custom.Text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v > 0 && v <= 1440) t.Start(TimeSpan.FromMinutes(v), "Zamanlayıcı"); else custom.SelectAll(); }
            custom.KeyDown += (_, e) => { if (e.Key == Key.Enter) Go(); };
            var start = Ui.Button(Ui.Text("Başlat", 13, "OnAccent"), Go, "Primary"); start.Margin = new Thickness(8, 0, 0, 0);
            var bottom = Ui.Cols("*,auto", custom, start); bottom.Margin = new Thickness(4, 8, 4, 0);
            c.Content = Ui.Rows("*,auto", g, bottom);
        }
        _refresh = Build; Build(); return c;
    }
    static TextBlock Center(TextBlock t) { t.HorizontalAlignment = HorizontalAlignment.Center; return t; }

    string _clipFind = "";
    UIElement Clips()
    {
        var d = _app.Data; var body = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        var find = new TextBox { Tag = "Panoda ara", FontSize = 13, MaxLength = 100, Text = _clipFind }; var clear = Ui.Button(Ui.Text("Geçmişi temizle", 12), d.ClearClips, "Soft", "Sabitlenenler kalır"); clear.Margin = new Thickness(8, 0, 0, 0);
        var top = Ui.Cols("*,auto", find, clear); top.Margin = new Thickness(0, 0, 0, 8);
        void Build()
        {
            top.Visibility = d.Clips.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (d.Clips.Count == 0) { body.Content = Ui.Empty("clipboard", "Pano geçmişi boş", "Kopyaladığın metin ve resimler burada birikir. Sabitlemediklerin yalnızca bellekte tutulur, uygulama kapanınca silinir."); return; }
            var q = _clipFind.Trim(); var fold = Logic.Fold(q); var l = d.Clips.Where(c => q.Length == 0 || (c.Text != null ? Logic.Fold(c.Text).Contains(fold) : "resim".StartsWith(fold, StringComparison.Ordinal))).OrderByDescending(c => c.Pinned).ToList();
            if (l.Count == 0) { body.Content = Ui.Empty("search", "Panoda bulunamadı"); return; }
            var p = Ui.Col(0);
            foreach (var c in l)
            {
                FrameworkElement inner;
                if (c.Text is { } s) { var one = string.Join(" ", s.Split((char[]?)null, 60, StringSplitOptions.RemoveEmptyEntries)); inner = Ui.Text(one.Length > 200 ? one[..200] : one, 13); }
                else
                {
                    var img = new Image { Height = 52, MaxWidth = 150, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left }; if (c.Thumb != null) img.Source = c.Thumb; else LoadThumb(c, img); var t = Ui.Text(c.Size.Length > 0 ? c.Size : "Resim", 12, "Dim"); t.Margin = new Thickness(12, 0, 0, 0); inner = Ui.Row(0, img, t);
                }
                var b = Ui.Button(inner, () => { _app.CopyClip(c); Close_(); }, "Soft", "Yeniden kopyala"); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(12, 8, 12, 8);
                var pin = Ui.IconButton("pin", c.Pinned ? "Sabitlemeyi kaldır" : "Sabitle, kapanınca da kalsın", () => _app.Report(d.PinClip(c, !c.Pinned)), 14, 8); pin.SetResourceReference(ForegroundProperty, c.Pinned ? "AccentBrush" : "DimBrush");
                var row = Ui.Cols("*,auto,auto", b, pin, Ui.IconButton("x", "Sil", () => d.RemoveClip(c), 13, 8)); row.Margin = new Thickness(0, p.Children.Count > 0 ? 6 : 0, 0, 0); p.Children.Add(row);
            }
            body.Content = Ui.Scroll(p);
        }
        find.TextChanged += (_, _) => { _clipFind = find.Text; Build(); }; _refresh = Build; Build(); return Ui.Rows("auto,*", top, body);
    }
    static async void LoadThumb(Clip c, Image img)
    {
        try { var t = await System.Threading.Tasks.Task.Run(() => c.Bytes() is { } b ? App.ClipThumb(b) : null); if (t != null) img.Source = c.Thumb = t; }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException) { Log.Write("pano resmi okunamadı: " + e.GetType().Name); }
    }

    UIElement Shelf() => Live(() =>
    {
        var d = _app.Data;
        if (d.Data.Shelf.Count == 0) return Ui.Empty("folder-open", "Dosyaları buraya bırak", "Raftaki dosyayı sonra başka bir klasöre ya da uygulamaya sürükleyebilirsin. Dosyanın aslı yerinde kalır.");
        var w = new WrapPanel();
        foreach (var f in d.Data.Shelf.ToList())
        {
            bool ok = File.Exists(f) || Directory.Exists(f);
            var img = new Image { Width = 44, Height = 44 }; if (ok) IconService.Get(f, null, default, s => img.Source = s);
            var name = Center(Ui.Text(Path.GetFileName(f.TrimEnd('\\')), 11.5)); name.MaxWidth = 88;
            var tile = Ui.Card(Ui.Col(6, img, name), 8); tile.Width = 104; tile.Margin = new Thickness(0, 0, 7, 7); tile.Cursor = Cursors.Hand; tile.ToolTip = ok ? f : "Dosya bulunamadı: " + f; if (!ok) tile.Opacity = .4;
            Point? down = null;
            tile.MouseLeftButtonDown += (_, e) => { down = e.GetPosition(tile); if (e.ClickCount == 2 && ok) { down = null; _app.Report(WindowsActions.Open(f)); } };
            tile.MouseMove += (_, e) =>
            {
                if (!ok || down == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(tile) - down.Value).Length < 6) return;
                down = null; _draggingOut = true;
                try { DragDrop.DoDragDrop(tile, new DataObject(DataFormats.FileDrop, new[] { f }), DragDropEffects.Copy | DragDropEffects.Link); } finally { _draggingOut = false; }
            };
            var m = new ContextMenu(); m.Items.Add(Ui.Item("Aç", () => _app.Report(WindowsActions.Open(f)), ok)); m.Items.Add(Ui.Item("Klasörde göster", () => WindowsActions.Open("explorer.exe", $"/select,\"{f}\""), ok)); m.Items.Add(Ui.Item("Raftan kaldır", () => { d.Data.Shelf.Remove(f); d.Touch(); }));
            tile.ContextMenu = m; tile.MouseRightButtonUp += (_, e) => { e.Handled = true; m.IsOpen = true; };
            w.Children.Add(tile);
        }
        var clear = Ui.Button(Ui.Text("Rafı boşalt", 12), () => { d.Data.Shelf.Clear(); d.Touch(); }, "Soft"); clear.HorizontalAlignment = HorizontalAlignment.Right;
        return Ui.Rows("*,auto", Ui.Scroll(w), clear);
    });

    UIElement Controls()
    {
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Rows = 2 };
        var ticks = new List<Action>();
        void Tile(string icon, string text, Func<bool>? on, Action act, Action? more = null)
        {
            var b = Ui.Button(Ui.Col(6, Ui.Icon(icon, 18), Center(Ui.Text(text, 12, ""))), act, "Soft"); b.Margin = new Thickness(3); b.Padding = new Thickness(6, 6, 6, 6); if (more != null) { b.ToolTip = "Sağ tık: Windows ayarları"; b.MouseRightButtonUp += (_, e) => { e.Handled = true; more(); }; }
            ((TextBlock)((StackPanel)b.Content).Children[1]).SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
            bool? was = null;
            void T() { var v = on?.Invoke() ?? false; if (v == was) return; was = v; b.SetResourceReference(BackgroundProperty, v ? "AccentBrush" : "FaintBrush"); b.SetResourceReference(ForegroundProperty, v ? "OnAccentBrush" : "TextBrush"); }
            T(); ticks.Add(T); g.Children.Add(b);
        }
        void Go(string uri) { _app.Report(WindowsActions.Open(uri)); Close_(); }
        var n = SettingsStore.Current.Notifications;
        bool dark = WindowsActions.DarkMode;
        var radio = _app.Radios; radio.Refresh(); _app.Brightness.Refresh();
        // Verici varsa tek dokunuşla açılıp kapanır, yoksa Windows ayarları açılır.
        void Flip(Windows.Devices.Radios.RadioKind k, string uri) { if (radio.Has(k)) Do(k); else Go(uri); }
        async void Do(Windows.Devices.Radios.RadioKind k) { var bad = await radio.Toggle(k); if (bad != null) { Close_(); _app.Report(bad); } }
        const Windows.Devices.Radios.RadioKind Wi = Windows.Devices.Radios.RadioKind.WiFi, Bt = Windows.Devices.Radios.RadioKind.Bluetooth;
        if (radio.Has(Wi)) Tile("wifi", "Wi-Fi", () => radio.On(Wi), () => Flip(Wi, ""), () => Go("ms-settings:network-wifi")); else
        Tile(_app.Status.Net == NetKind.Yok ? "wifi-off" : _app.Status.Net == NetKind.Kablolu ? "ethernet-port" : "wifi", "Ağ", () => _app.Status.Net != NetKind.Yok, () => Go("ms-settings:network-status"));
        Tile("bluetooth", "Bluetooth", () => radio.On(Bt), () => Flip(Bt, "ms-settings:bluetooth"), () => Go("ms-settings:bluetooth"));
        Tile("moon", "Koyu mod", () => dark, () => { WindowsActions.ToggleDarkMode(); dark = !dark; _tick?.Invoke(); });
        Tile("bell-off", "Sessiz mod", () => n.Quiet, () => { n.Quiet = !n.Quiet; SettingsStore.Save(); _tick?.Invoke(); });
        Tile("mic", "Mikrofonu kapat", () => _app.Audio.MicMuted, _app.Audio.ToggleMic);
        Tile("camera", "Ekran alıntısı", null, () => Go("ms-screenclip:"));
        Tile("lock", "Kilitle", null, () => { Close_(); Native.LockWorkStation(); });
        Tile("monitor", "Ekran", null, () => Go("ms-settings:display"));

        var vol = VolumeRow(out var vt); ticks.Add(vt);
        var cpu = Meter("cpu", "İşlemci", () => _app.Status.Cpu, ticks); var ram = Meter("memory-stick", "Bellek", () => _app.Status.Ram, ticks);
        var light = BrightnessRow(ticks); var levels = Ui.Cols("*,*", vol, light); ticks.Add(() => { var on = _app.Brightness.Available; light.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Grid.SetColumnSpan(vol, on ? 1 : 2); });
        var meters = Ui.Row(18, cpu, ram); meters.HorizontalAlignment = HorizontalAlignment.Right; var bottom = Ui.Col(2, levels, meters); bottom.Margin = new Thickness(0, 6, 0, 0); foreach (var t in ticks) t();
        _tick = () => { foreach (var t in ticks) t(); };
        return Ui.Rows("*,auto", g, bottom);
    }

    FrameworkElement BrightnessRow(List<Action> ticks)
    {
        var br = _app.Brightness; bool own = false; var s = new Slider { Minimum = 0, Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) }; var t = Ui.Text("", 12, "Dim"); System.Windows.Automation.AutomationProperties.SetName(s, "Parlaklık");
        s.ValueChanged += (_, _) => { if (!own) br.Set(s.Value); }; ticks.Add(() => { own = true; if (!s.IsMouseCaptureWithin) s.Value = br.Value; own = false; t.Text = $"%{br.Value * 100:0}"; });
        var g = Ui.Cols("auto,*,40", Ui.Icon("sun-medium", 17), s, t); g.Margin = new Thickness(14, 0, 0, 0); return g;
    }

    UIElement WeatherPage() => Live(() =>
    {
        var o = SettingsStore.Current.Weather; var svc = _app.Weather;
        if (o.City.Length == 0 && !_app.Demo) { var e = Ui.Empty("map-pin", "Şehir seçilmedi", "Hava durumunu görmek için ayarlardan şehrini seç."); var b = Ui.Button("Şehir seç", () => { Close_(); _app.ShowSettings("icerik"); }, "Primary"); b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 12, 0, 0); var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; p.Children.Add(e); p.Children.Add(b); return p; }
        if (svc.Now is not { } n) return svc.Problem != null ? Ui.Empty("wifi-off", svc.Problem, "Birkaç dakika içinde yeniden denenecek.") : Ui.Empty("cloud", "Yükleniyor");
        var (text, icon) = WeatherFeeds.Describe(n.Code, n.Day); var big = Ui.Text(WeatherFeeds.Deg(n.Temp), 44, "Text", FontWeights.SemiBold); big.Margin = new Thickness(14, 0, 0, 0);
        var info = Ui.Col(1, Ui.Text(o.City, 15, "Text", FontWeights.SemiBold), Ui.Text($"{text}, hissedilen {WeatherFeeds.Deg(n.Feels)}", 12.5, "Dim"), Ui.Text($"Rüzgâr {n.Wind:0} km/sa, nem %{n.Humidity}", 12.5, "Dim")); info.VerticalAlignment = VerticalAlignment.Center; info.Margin = new Thickness(18, 0, 0, 0);
        var head = Ui.Cols("auto,auto,*", Ui.Icon(icon, 44, "Accent"), big, info);
        var hours = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 10, 0, 8) };
        foreach (var h in n.Hours.Where((_, i) => i % 2 == 0).Take(9)) { var i = Ui.Icon(WeatherFeeds.Describe(h.Code, h.Day).Icon, 17); hours.Children.Add(Ui.Col(3, Center(Ui.Text(h.Time.ToString("HH"), 11.5, "Dim")), i, Center(Ui.Text(WeatherFeeds.Deg(h.Temp), 12.5)))); }
        var days = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        foreach (var d in n.Days.Take(6))
        {
            var c = Ui.Card(Ui.Col(3, Center(Ui.Text(d.Date == DateTime.Today ? "Bugün" : d.Date.ToString("ddd", Tr), 12, "Dim")), Ui.Icon(WeatherFeeds.Describe(d.Code, true).Icon, 19, "Accent"), Center(Ui.Text($"{WeatherFeeds.Deg(d.Max)} {WeatherFeeds.Deg(d.Min)}", 12.5, "Text", FontWeights.SemiBold)), Center(Ui.Text(d.Rain > 0 ? $"%{d.Rain} yağış" : "Yağış yok", 11, "Dim"))), 7); c.Margin = new Thickness(2, 0, 2, 0); days.Children.Add(c);
        }
        return Ui.Rows("auto,*,auto", head, hours, days);
    });

    static FrameworkElement Meter(string icon, string tip, Func<double> v, List<Action> ticks)
    {
        var t = Ui.Text("", 12.5, "Text", FontWeights.SemiBold);
        var r = Ui.Row(7, Ui.Icon(icon, 15, "Dim"), Ui.Text(tip, 12, "Dim"), t); r.HorizontalAlignment = HorizontalAlignment.Right; r.VerticalAlignment = VerticalAlignment.Center;
        void T() => t.Text = $"%{v() * 100:0}"; T(); ticks.Add(T); return r;
    }
}
