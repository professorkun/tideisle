using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;

namespace DynamicIsland.Services;

/// <summary>
/// Reads Windows toast notifications straight from the notification database
/// (%LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db), so mirroring works for an
/// unpackaged app where UserNotificationListener.GetNotificationsAsync returns 0x80070490.
/// Adapted from BrimDeck (https://github.com/MoFeng2223/BrimDeck, Apache-2.0): the SQL and
/// row mapping follow src/BrimDeck/Native/WindowsToastStore.cs, the read-only winsqlite3 helper
/// follows Native/DesktopSources.cs, and the toast text extraction follows
/// Native/WindowsToastPicture.cs. Trimmed for TideIsle: texts only (no images, progress or launch data).
/// </summary>
internal static class ToastDatabaseReader
{
    public sealed class Toast
    {
        public uint Id { get; init; }
        public string AppId { get; init; } = "";
        public DateTimeOffset Created { get; init; }
        public long Version { get; init; }
        public string? Payload { get; init; }
        public string? Tag { get; init; }
        public string? Group { get; init; }
        public Dictionary<string, string> Data { get; } = new(StringComparer.Ordinal);
    }

    private static string Database => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft", "Windows", "Notifications", "wpndatabase.db");

    private static string Active => FormattableString.Invariant(
        $"n.Type = 'toast' AND (n.ExpiryTime IS NULL OR n.ExpiryTime <= 0 OR n.ExpiryTime > {DateTimeOffset.UtcNow.ToFileTime()})");

    /// <summary>Every live toast row, or null when the database cannot be read on this system.</summary>
    public static IReadOnlyList<Toast>? TryRead()
    {
        try
        {
            var rows = Query(Database, $"""
                SELECT n.Id, h.PrimaryId, n.ArrivalTime, n.DataVersion,
                       CASE WHEN length(n.Payload) <= 1048576 THEN n.Payload END, d.[Key], d.Value, n.Tag, n.[Group]
                FROM Notification n LEFT JOIN NotificationHandler h ON h.RecordId = n.HandlerId
                LEFT JOIN NotificationData d ON d.NotificationId = n.Id
                WHERE {Active}
                ORDER BY n.Id
                """, 250);
            if (rows is null) return null;
            var result = new List<Toast>();
            foreach (var row in rows)
            {
                if (!uint.TryParse(row[0], out uint id) || id == 0) continue;
                if (result.Count == 0 || result[^1].Id != id)
                {
                    if (!long.TryParse(row[2], out long time) || time <= 0 || time > DateTimeOffset.MaxValue.ToFileTime()) continue;
                    if (!long.TryParse(row[3] ?? "0", out long version)) version = 0;
                    result.Add(new Toast
                    {
                        Id = id,
                        AppId = row[1] ?? "",
                        Created = DateTimeOffset.FromFileTime(time).ToUniversalTime(),
                        Version = version,
                        Payload = row[4],
                        Tag = row[7],
                        Group = row[8],
                    });
                }
                if (row[5] is { Length: > 0 } key) result[^1].Data[key] = row[6] ?? "";
            }
            return result;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write("notification database: " + e.GetType().Name + ": " + e.Message);
            return null;
        }
    }

    /// <summary>Friendly application name for a toast's AppUserModelId; falls back to the id itself.</summary>
    public static string AppName(string appId)
    {
        if (string.IsNullOrEmpty(appId)) return "";
        try
        {
            var app = global::Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(appId);
            var name = app?.DisplayInfo?.DisplayName;
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        catch { /* no registration for this id: use the id */ }
        var s = appId.Trim();
        if (s.StartsWith("electron.app.", StringComparison.OrdinalIgnoreCase) && s.Length > 13) return s[13..].Trim();
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (File.Exists(s))
                {
                    var info = FileVersionInfo.GetVersionInfo(s);
                    var friendly = !string.IsNullOrWhiteSpace(info.FileDescription) ? info.FileDescription
                                 : !string.IsNullOrWhiteSpace(info.ProductName) ? info.ProductName : "";
                    if (friendly.Length > 0) return friendly.Trim();
                    if (Path.GetFileNameWithoutExtension(s) is { Length: > 0 } stem) return stem;
                }
            }
            catch { /* fall back to the executable name */ }
        }
        int bang = s.IndexOf('!');
        if (bang > 0) s = s[..bang];
        int slash = s.LastIndexOfAny(['\\', '/']);
        if (slash >= 0 && slash + 1 < s.Length) s = s[(slash + 1)..];
        return s;
    }

    private static readonly XmlReaderSettings XmlSettings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    /// <summary>Texts of the toast's selected visual binding, in order; {data} placeholders are filled from the row's data.</summary>
    public static List<string>? ExtractTexts(string? payload, IReadOnlyDictionary<string, string> data)
    {
        if (payload is not { Length: > 0 and <= 1048576 }) return null;
        try
        {
            using var reader = XmlReader.Create(new StringReader(payload.TrimStart('\uFEFF')), XmlSettings);
            var root = XElement.Load(reader);
            if (root.Name.LocalName != "toast") return null;
            var ns = root.Name.Namespace;
            var bindings = root.Element(ns + "visual")?.Elements(ns + "binding").ToList();
            var binding = bindings?.FirstOrDefault(b => (string?)b.Attribute("template") == "ToastGeneric") ?? bindings?.FirstOrDefault();
            if (binding is null) return null;
            var texts = new List<string>();
            foreach (var element in binding.Descendants(ns + "text"))
            {
                var text = element.Value.Trim();
                if (text.Length > 2 && text[0] == '{' && text[^1] == '}')
                {
                    if (!data.TryGetValue(text[1..^1], out var value)) continue;
                    text = value.Trim();
                }
                if (text.Length > 0) texts.Add(text);
            }
            return texts.Count > 0 ? texts : null;
        }
        catch (XmlException) { return null; }
    }

    // ---- read-only winsqlite3 access (same DllImport surface as BrimDeck's DesktopSources) ----

    private static IReadOnlyList<string?[]>? Query(string database, string sql, int busyMilliseconds)
    {
        if (!File.Exists(database)) return null;
        IntPtr db = IntPtr.Zero;
        try
        {
            int status = sqlite3_open_v2(database, out db, 1, IntPtr.Zero); // SQLITE_OPEN_READONLY
            if (status != 0) return null;
            sqlite3_busy_timeout(db, busyMilliseconds);
            return ExecuteQuery(db, sql);
        }
        finally
        {
            if (db != IntPtr.Zero) sqlite3_close(db);
        }
    }

    private static List<string?[]>? ExecuteQuery(IntPtr db, string sql)
    {
        IntPtr statement = IntPtr.Zero;
        try
        {
            if (sqlite3_prepare_v2(db, sql, -1, out statement, IntPtr.Zero) != 0) return null;
            var rows = new List<string?[]>();
            int columns = sqlite3_column_count(statement), step;
            while ((step = sqlite3_step(statement)) == 100) // SQLITE_ROW
            {
                var row = new string?[columns];
                for (int i = 0; i < columns; i++) row[i] = Marshal.PtrToStringUTF8(sqlite3_column_text(statement, i));
                rows.Add(row);
            }
            return step == 101 ? rows : null; // SQLITE_DONE
        }
        finally
        {
            if (statement != IntPtr.Zero) sqlite3_finalize(statement);
        }
    }

    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out IntPtr statement, IntPtr tail);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr statement);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_count(IntPtr statement);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(IntPtr db);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_busy_timeout(IntPtr db, int milliseconds);
}
