using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Kiyi;

/// <summary>Windows'un kendi arama dizininde dosya adı arar. Bilgisayardan dışarı bir şey çıkmaz.</summary>
static class FileSearch
{
    static bool _logged;
    public static string? Problem { get; private set; }

    public static Task<List<string>> Find(string text, int max) => Task.Run(() =>
    {
        var l = new List<string>(); if (Logic.FileQuery(text) is not { } where) return l;
        object? con = null, rs = null;
        try
        {
            con = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection") ?? throw new InvalidOperationException("ADODB yok")); dynamic c = con!;
            c.ConnectionTimeout = 3; c.CommandTimeout = 4; c.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            rs = c.Execute($"SELECT TOP 60 System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:' AND {where} ORDER BY System.DateModified DESC"); dynamic r = rs;
            while (!(bool)r.EOF && l.Count < max)
            {
                if (r.Fields.Item(0).Value is string p && !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && !p.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase) && (File.Exists(p) || Directory.Exists(p))) l.Add(p);
                r.MoveNext();
            }
            Problem = null; try { r.Close(); c.Close(); } catch (COMException) { }
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException or UnauthorizedAccessException)
        { Problem = e.Message; if (!_logged) { _logged = true; Log.Write("dosya araması", e); } }
        finally { if (rs != null) Marshal.FinalReleaseComObject(rs); if (con != null) Marshal.FinalReleaseComObject(con); }
        return l;
    });
}
