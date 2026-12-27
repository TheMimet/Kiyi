using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Kiyi;

public sealed record Notice(long Id, string AppId, string App, string Title, string Body, DateTime Time, string? Url);

public sealed class NotificationService
{
    readonly Dispatcher _ui; readonly CancellationTokenSource _stop = new();
    public ObservableCollection<Notice> Items { get; } = new();
    readonly List<Notice> _unread = new();
    public int Unread => _unread.Count;
    public int UnreadOf(Func<string, bool> app) => _unread.Count(n => app(n.AppId));
    public void MarkRead(Func<string, bool> app) { if (_unread.RemoveAll(n => app(n.AppId)) > 0) Changed?.Invoke(); }
    /// <summary>null: çalışıyor. Doluysa kullanıcıya gösterilecek neden.</summary>
    public string? Problem { get; private set; }
    public event Action<Notice>? Arrived;
    public event Action? Changed;
    /// <summary>Uygulama kimliğinden okunur ad bulan yardımcı (katalog yüklenince bağlanır).</summary>
    public Func<string, string?>? NameOf { get; set; }

    public NotificationService(Dispatcher ui) => _ui = ui;
    public void Start() => Task.Run(Loop);
    public void Stop() => _stop.Cancel();

    async Task Loop()
    {
        NoticeDb? db = null; long last = 0, ver = -1; bool first = true;
        while (!_stop.IsCancellationRequested)
        {
            int wait = 700;
            try
            {
                if (db == null)
                {
                    if (!File.Exists(NoticeDb.DefaultPath)) throw new IOException("Bildirim veritabanı bulunamadı");
                    db = new NoticeDb(NoticeDb.DefaultPath); ver = -1;
                }
                var v = db.DataVersion();
                if (v != ver)
                {
                    // Windows veritabanını yeniden kurarsa numaralar başa döner; yenileri kaçırma.
                    last = Math.Min(last, db.MaxId());
                    var rows = db.Read(last, first ? 30 : 50);
                    ver = v;
                    var list = rows.Select(r => (r, t: Logic.ParseToast(r.Payload))).Where(x => x.t != null)
                        .Select(x => new Notice(x.r.Id, x.r.AppId, AppName(x.r.AppId, x.r.Name), x.t!.Value.Title, x.t.Value.Body, x.r.Time, x.t.Value.Url)).ToList();
                    if (rows.Count > 0) last = rows.Max(r => r.Id);
                    bool initial = first; first = false;
                    if (list.Count > 0 || Problem != null || initial) _ = _ui.BeginInvoke(() => { Problem = null; Add(list, !initial); });
                }
            }
            catch (Exception e)
            {
                if (Problem == null) { Log.Write("bildirim okuma", e); _ = _ui.BeginInvoke(() => { Problem = e.Message; Changed?.Invoke(); }); }
                db?.Dispose(); db = null; wait = 10000;
            }
            try { await Task.Delay(wait, _stop.Token); } catch (OperationCanceledException) { }
        }
        db?.Dispose();
    }

    string AppName(string id, string? asset)
    {
        var n = NameOf?.Invoke(id);
        if (!string.IsNullOrEmpty(n)) return n;
        if (!string.IsNullOrEmpty(asset) && !asset.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase)) return asset;
        var s = id.Split('!')[0].Split('_')[0].Split('\\').Last();
        return s.Contains('.') ? s.Split('.').Last(p => p.Length > 0) : s;
    }

    public void Add(IEnumerable<Notice> list, bool announce)
    {
        var o = SettingsStore.Current.Notifications;
        foreach (var n in list)
        {
            if (o.MutedApps.Contains(n.AppId)) continue;
            Items.Insert(0, n);
            if (!announce) continue;
            _unread.Add(n);
            if (o.ShowInIsland && !o.Quiet) Arrived?.Invoke(n);
        }
        while (Items.Count > 60) Items.RemoveAt(Items.Count - 1);
        Changed?.Invoke();
    }
    public void MarkRead() { if (Unread == 0) return; _unread.Clear(); Changed?.Invoke(); }
    public void Remove(Notice n) { Items.Remove(n); _unread.Remove(n); Changed?.Invoke(); }
    public void Clear() { Items.Clear(); _unread.Clear(); Changed?.Invoke(); }
}
