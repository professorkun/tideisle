using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>Reads desktop WeChat's visible conversation rows through Windows UI Automation (no injection or file changes).</summary>
internal static class WeChatUiReader
{
    public sealed record Row(string Name, string Preview, int Unread);

    private const int ListType = 50008, ListItemType = 50007, TextType = 50020;
    private const int MaxNodes = 6000, MaxDepth = 32;
    private static readonly Guid Clsid = new("ff48dba4-60ef-4201-aa87-54103eef594e");
    private static readonly Guid Iid = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");

    [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint mode);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
    [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr instance);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int FromHandle(IntPtr self, IntPtr hwnd, out IntPtr element);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetWalker(IntPtr self, out IntPtr walker);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetElement(IntPtr self, IntPtr element, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetInt(IntPtr self, out int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetBstr(IntPtr self, out IntPtr value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetPattern(IntPtr self, int patternId, out IntPtr pattern);

    private static T Delegate<T>(IntPtr instance, int slot) where T : Delegate
    {
        IntPtr table = Marshal.ReadIntPtr(instance);
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, slot * IntPtr.Size));
    }

    private static IntPtr Child(IntPtr walker, IntPtr element) =>
        Delegate<GetElement>(walker, 4)(walker, element, out IntPtr child) == 0 ? child : IntPtr.Zero;

    private static IntPtr Sibling(IntPtr walker, IntPtr element) =>
        Delegate<GetElement>(walker, 6)(walker, element, out IntPtr next) == 0 ? next : IntPtr.Zero;

    private static int TypeOf(IntPtr element) =>
        Delegate<GetInt>(element, 21)(element, out int type) == 0 ? type : 0;

    private static string NameOf(IntPtr element)
    {
        IntPtr value = IntPtr.Zero;
        try
        {
            if (Delegate<GetBstr>(element, 23)(element, out value) != 0 || value == IntPtr.Zero) return "";
            return Marshal.PtrToStringBSTR(value) ?? "";
        }
        finally
        {
            if (value != IntPtr.Zero) Marshal.FreeBSTR(value);
        }
    }

    private static string ValueOf(IntPtr element)
    {
        IntPtr pattern = IntPtr.Zero, value = IntPtr.Zero;
        try
        {
            if (Delegate<GetPattern>(element, 16)(element, 10002, out pattern) != 0 || pattern == IntPtr.Zero) return "";
            if (Delegate<GetBstr>(pattern, 4)(pattern, out value) != 0 || value == IntPtr.Zero) return "";
            return Marshal.PtrToStringBSTR(value) ?? "";
        }
        finally
        {
            if (value != IntPtr.Zero) Marshal.FreeBSTR(value);
            if (pattern != IntPtr.Zero) Marshal.Release(pattern);
        }
    }

    private static bool Badge(string text, out int count)
    {
        count = 0;
        if (text.Length is < 1 or > 5) return false;
        if (text.EndsWith('+')) text = text[..^1];
        return text.Length > 0 && text.All(char.IsAsciiDigit) && int.TryParse(text, out count);
    }

    public static IReadOnlyList<Row>? Read(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        int initHr = CoInitializeEx(IntPtr.Zero, 0);
        try
        {
            Guid clsid = Clsid, iid = Iid;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out IntPtr platform);
            if (hr != 0 || platform == IntPtr.Zero) return null;
            try
            {
                if (Delegate<FromHandle>(platform, 6)(platform, hwnd, out IntPtr root) != 0 || root == IntPtr.Zero) return null;
                try
                {
                    if (Delegate<GetWalker>(platform, 16)(platform, out IntPtr walker) != 0 || walker == IntPtr.Zero) return null;
                    try
                    {
                        var rows = new List<Row>();
                        int budget = MaxNodes;
                        return FindSidebar(walker, root, 0, ref budget, rows) ? rows : null;
                    }
                    finally { Marshal.Release(walker); }
                }
                finally { Marshal.Release(root); }
            }
            finally { Marshal.Release(platform); }
        }
        catch { return null; }
        finally { if (initHr >= 0) CoUninitialize(); }
    }

    private static bool FindSidebar(IntPtr walker, IntPtr element, int depth, ref int budget, List<Row> rows)
    {
        if (depth > MaxDepth || budget-- <= 0) return false;
        if (TypeOf(element) == ListType)
        {
            var local = new List<Row>();
            if (ReadList(walker, element, ref budget, local) && local.Count > 0)
            {
                rows.AddRange(local);
                return true;
            }
        }
        IntPtr child = Child(walker, element);
        while (child != IntPtr.Zero && budget > 0)
        {
            bool found = FindSidebar(walker, child, depth + 1, ref budget, rows);
            IntPtr next = Sibling(walker, child);
            Marshal.Release(child);
            if (found) return true;
            child = next;
        }
        return false;
    }

    private static bool ReadList(IntPtr walker, IntPtr list, ref int budget, List<Row> rows)
    {
        IntPtr child = Child(walker, list);
        while (child != IntPtr.Zero && budget > 0)
        {
            budget--;
            if (TypeOf(child) == ListItemType && ReadRow(walker, child, ref budget) is { } row) rows.Add(row);
            IntPtr next = Sibling(walker, child);
            Marshal.Release(child);
            child = next;
        }
        return rows.Count > 0;
    }

    private static Row? ReadRow(IntPtr walker, IntPtr item, ref int budget)
    {
        string name = NameOf(item).Trim();
        if (name.Length == 0) return null;
        string value = ValueOf(item).Trim();
        var texts = new List<string>();
        CollectTexts(walker, item, 0, ref budget, texts);
        return ParseRow(name, value, texts);
    }

    internal static Row? ParseRow(string name, string value, IReadOnlyList<string> texts)
    {
        name = (name ?? "").Trim();
        value = (value ?? "").Trim();
        if (name.Length == 0) return null;
        int unread = 0;
        if (texts.Count > 0 && Badge(texts[^1], out int count) && !string.Equals(texts[^1], value, StringComparison.Ordinal))
        {
            unread = count;
        }
        string preview = value.Length > 0 ? value : texts.Count >= 3 ? texts[^2] : texts.Count > 0 ? texts[^1] : "";
        return new Row(name, preview, unread);
    }

    private static void CollectTexts(IntPtr walker, IntPtr element, int depth, ref int budget, List<string> texts)
    {
        if (depth > 5 || budget-- <= 0) return;
        IntPtr child = Child(walker, element);
        while (child != IntPtr.Zero && budget > 0)
        {
            budget--;
            int type = TypeOf(child);
            if (type == TextType)
            {
                string text = NameOf(child).Trim();
                if (text.Length > 0) texts.Add(text);
            }
            else if (type != ListItemType)
            {
                CollectTexts(walker, child, depth + 1, ref budget, texts);
            }
            IntPtr next = Sibling(walker, child);
            Marshal.Release(child);
            child = next;
        }
    }
}

/// <summary>Compares consecutive visible WeChat rows; memory only, never persisted.</summary>
internal sealed class WeChatNoticeTracker
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (int Unread, string Preview)> _last = new(StringComparer.Ordinal);
    public bool Primed { get; private set; }

    public void Prime(IReadOnlyList<WeChatUiReader.Row> rows)
    {
        lock (_gate)
        {
            foreach (var row in rows) _last[row.Name] = (row.Unread, row.Preview);
            Primed = true;
        }
    }

    public IReadOnlyList<WeChatUiReader.Row> Observe(IReadOnlyList<WeChatUiReader.Row> rows, bool flash)
    {
        var alerts = new List<WeChatUiReader.Row>();
        lock (_gate)
        {
            foreach (var row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.Name) || !_last.TryGetValue(row.Name, out var before))
                {
                    if (Primed && flash && row.Unread > 0 && !Ignored(row.Name)) alerts.Add(row);
                }
                else
                {
                    bool countUp = row.Unread > before.Unread;
                    bool previewChanged = row.Preview != before.Preview;
                    bool changed = countUp || (row.Unread > 0 && previewChanged) || (flash && row.Unread == 0 && previewChanged);
                    if (Primed && changed && !Ignored(row.Name) && !Ignored(row.Preview)) alerts.Add(row);
                }
                _last[row.Name] = (row.Unread, row.Preview);
            }
            Primed = true;
        }
        return alerts;
    }

    private static bool Ignored(string text) =>
        text.Contains("公众号", StringComparison.Ordinal) || text.Contains("服务号", StringComparison.Ordinal)
        || text.Contains("订阅号", StringComparison.Ordinal) || text.Contains("微信团队", StringComparison.Ordinal)
        || text.Contains("文件传输助手", StringComparison.Ordinal) || text.Contains("QQ邮箱提醒", StringComparison.Ordinal)
        || text.Contains("微信支付", StringComparison.Ordinal) || text.Contains("服务通知", StringComparison.Ordinal)
        || text.Contains("消息免打扰", StringComparison.Ordinal);
}
