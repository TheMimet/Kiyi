using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Kiyi;

/// <summary>Windows'un bildirim veritabanını SALT OKUNUR okur. Windows ile gelen winsqlite3.dll kullanılır.</summary>
public sealed unsafe class NoticeDb : IDisposable
{
    const string L = "winsqlite3";
    [DllImport(L)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string f, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(L)] static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(L)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport(L)] static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int n, out IntPtr st, IntPtr tail);
    [DllImport(L)] static extern int sqlite3_bind_int64(IntPtr st, int i, long v);
    [DllImport(L)] static extern int sqlite3_step(IntPtr st);
    [DllImport(L)] static extern int sqlite3_finalize(IntPtr st);
    [DllImport(L)] static extern long sqlite3_column_int64(IntPtr st, int i);
    [DllImport(L)] static extern IntPtr sqlite3_column_blob(IntPtr st, int i);
    [DllImport(L)] static extern IntPtr sqlite3_column_text(IntPtr st, int i);
    [DllImport(L)] static extern int sqlite3_column_bytes(IntPtr st, int i);

    IntPtr _db;
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db");

    public NoticeDb(string path)
    {
        int rc = sqlite3_open_v2(path, out _db, 1 /* READONLY */, default);
        if (rc != 0) { sqlite3_close_v2(_db); _db = default; throw new IOException("Bildirim veritabanı açılamadı, kod " + rc); }
        sqlite3_busy_timeout(_db, 200);
    }

    IntPtr Prepare(string sql)
    {
        int rc = sqlite3_prepare_v2(_db, sql, -1, out var st, default);
        if (rc != 0) throw new IOException("Bildirim sorgusu hazırlanamadı, kod " + rc);
        return st;
    }

    long Scalar(string sql)
    {
        var st = Prepare(sql);
        try { return sqlite3_step(st) == 100 ? sqlite3_column_int64(st, 0) : 0; } finally { sqlite3_finalize(st); }
    }
    public long MaxId() => Scalar("SELECT COALESCE(MAX(Id), 0) FROM Notification");
    public long DataVersion() => Scalar("PRAGMA data_version");

    public List<(long Id, string AppId, string? Name, byte[] Payload, DateTime Time)> Read(long afterId, int limit)
    {
        var res = new List<(long, string, string?, byte[], DateTime)>();
        var st = Prepare("""
            SELECT n.Id, h.PrimaryId,
                   (SELECT a.AssetValue FROM HandlerAssets a WHERE a.HandlerId = h.RecordId AND a.AssetKey = 'DisplayName' LIMIT 1),
                   n.Payload, n.ArrivalTime
            FROM Notification n JOIN NotificationHandler h ON h.RecordId = n.HandlerId
            WHERE n.Type = 'toast' AND n.Id > ?1 ORDER BY n.Id DESC LIMIT ?2
            """);
        try
        {
            sqlite3_bind_int64(st, 1, afterId); sqlite3_bind_int64(st, 2, limit);
            int rc;
            while ((rc = sqlite3_step(st)) == 100)
            {
                var p = sqlite3_column_blob(st, 3); var bytes = new byte[sqlite3_column_bytes(st, 3)];
                if (p != IntPtr.Zero) Marshal.Copy(p, bytes, 0, bytes.Length);
                long ft = sqlite3_column_int64(st, 4);
                var time = ft > 0 && ft < DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(ft).ToLocalTime() : DateTime.Now;
                res.Add((sqlite3_column_int64(st, 0), Marshal.PtrToStringUTF8(sqlite3_column_text(st, 1)) ?? "", Marshal.PtrToStringUTF8(sqlite3_column_text(st, 2)), bytes, time));
            }
            if (rc != 101) throw new IOException("Bildirimler okunamadı, kod " + rc);
        }
        finally { sqlite3_finalize(st); }
        res.Reverse();
        return res;
    }
    public void Dispose() { if (_db != IntPtr.Zero) sqlite3_close_v2(_db); _db = default; }
}
