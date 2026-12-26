using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DynamicIsland.Services;

/// <summary>
/// Opens the app behind a mirrored Windows notification: wakes the matching running window if there is one,
/// otherwise starts the executable by path, packaged-app activation, App Paths or Start Menu shortcut.
/// </summary>
internal static class NotificationAppLauncher
{
    private static readonly string[] GenericIdParts =
        ["app", "application", "beta", "client", "cn", "com", "desktop", "dev", "electron", "net", "org", "pc", "release", "stable", "sync"];

    internal readonly record struct Target(int Pid, IntPtr Window, string ProcessName, string Product, string Description, int Score);

    internal static bool Open(string? appName, string? appId = null)
    {
        appName = (appName ?? "").Trim();
        appId = (appId ?? "").Trim();
        if (appName.Length == 0 && appId.Length == 0) return false;
        string label = appName.Length > 0 ? appName : appId;
        try
        {
            if (FindRunning(appName, appId) is { } target)
            {
                if (Activate(target.Window))
                {
                    Log.Write($"notification open: focused {target.ProcessName} for '{label}' (score {target.Score})");
                    return true;
                }
                Log.Write($"notification open: found {target.ProcessName} for '{label}', but could not bring its window forward");
            }
            if (TryStartPath(appId) || TryActivatePackaged(appId) || TryStartFromAppPaths(appName, appId) || TryStartFromShortcut(appName, appId))
            {
                Log.Write($"notification open: launched '{label}' ({appId})");
                return true;
            }
            Log.Write($"notification open: no launch target for '{label}' ({appId})");
        }
        catch (Exception e) { Log.Write($"notification open: {label}: {e.GetType().Name}: {e.Message}"); }
        return false;
    }

    // ---------------------------------------------------------------- find and focus a running app

    internal static Target? FindRunning(string? appName, string? appId)
    {
        Target? best = null;
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id == Environment.ProcessId) continue;
                var window = proc.MainWindowHandle;
                if (window == IntPtr.Zero) continue;
                string product = "", description = "";
                try
                {
                    var info = proc.MainModule?.FileVersionInfo;
                    if (info != null) { product = info.ProductName ?? ""; description = info.FileDescription ?? ""; }
                }
                catch { /* protected process: the name and window are still useful */ }
                string family = "";
                try { family = Native.PackageFamilyOf(proc.Id); } catch { }
                int score = MatchScore(appName, appId, proc.ProcessName, product, description, family);
                if (score <= 0 || best is { } old && score <= old.Score) continue;
                best = new Target(proc.Id, window, proc.ProcessName, product, description, score);
            }
            catch { /* process ended between enumeration and reading */ }
            finally { proc.Dispose(); }
        }
        return best;
    }

    /// <summary>How well a running process fits the notification's display name and AppUserModelId. 0 = another app.</summary>
    internal static int MatchScore(string? appName, string? appId, string processName, string product = "", string description = "", string packageFamily = "")
    {
        int score = string.IsNullOrWhiteSpace(appId) ? 0 : AudioMatch.Score(appId, processName, packageFamily);
        string want = Flat(appName ?? "");
        if (want.Length == 0) want = Flat(appId ?? "");
        foreach (var guess in new[] { processName, product, description })
        {
            string have = Flat(guess);
            if (have.Length < 2) continue;
            if (have == want) return 100;
            if (want.Length >= 4 && have.Length >= 4 && (want.EndsWith(have, StringComparison.Ordinal) || have.EndsWith(want, StringComparison.Ordinal)))
                score = Math.Max(score, 82);
            else if (want.Length >= 5 && have.Length >= 5 && (want.Contains(have, StringComparison.Ordinal) || have.Contains(want, StringComparison.Ordinal)))
                score = Math.Max(score, 60);
        }
        return score;
    }

    internal static string Flat(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var b = new System.Text.StringBuilder(text.Length);
        foreach (char c in text)
            if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
        return b.ToString();
    }

    private static bool Activate(IntPtr window)
    {
        if (window == IntPtr.Zero || !Native.IsWindow(window)) return false;
        uint fgThread = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
        uint targetThread = Native.GetWindowThreadProcessId(window, out _);
        bool attached = fgThread != 0 && targetThread != 0 && fgThread != targetThread && AttachThreadInput(fgThread, targetThread, true);
        try
        {
            if (Native.IsIconic(window)) Native.ShowWindow(window, 9);   // SW_RESTORE
            BringWindowToTop(window);
            bool ok = Native.SetForegroundWindow(window);
            return ok || Native.GetForegroundWindow() == window;
        }
        finally
        {
            if (attached) AttachThreadInput(fgThread, targetThread, false);
        }
    }

    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool on);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr window);

    // ---------------------------------------------------------------- launch when it is not running

    private static bool TryStartPath(string appId)
    {
        if (appId.Length == 0) return false;
        string path = appId.Trim('"');
        return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path) && StartExe(path);
    }

    private static bool StartExe(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) ?? "" });
            return true;
        }
        catch { return false; }
    }

    // AUMID for packaged/UWP apps: "PackageFamily_8wekyb3d8bbwe!App".
    private static bool TryActivatePackaged(string appId)
    {
        if (appId.Length == 0 || !appId.Contains('!')) return false;
        try
        {
            var manager = (IApplicationActivationManager)new ApplicationActivationManager();
            int hr = manager.ActivateApplication(appId, null, 0, out _);
            if (hr >= 0) return true;
            Log.Write($"notification open: packaged activation of '{appId}' failed (0x{hr:X8})");
        }
        catch (Exception e) { Log.Write($"notification open: packaged activation: {e.GetType().Name}: {e.Message}"); }
        return false;
    }

    private static bool TryStartFromAppPaths(string appName, string appId)
    {
        foreach (string exe in ExeNames(appName, appId))
        {
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using var key = root.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}");
                    var value = (key?.GetValue("") as string ?? "").Trim().Trim('"');
                    if (value.Length > 0 && File.Exists(value) && StartExe(value)) return true;
                }
                catch { /* an unreadable key does not stop the other launch routes */ }
            }
        }
        return false;
    }

    internal static IEnumerable<string> ExeNames(string? appName, string? appId)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? raw)
        {
            var s = (raw ?? "").Trim().Trim('"');
            if (s.Length < 2 || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return;
            if (!s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s += ".exe";
            if (s.Length >= 6) names.Add(s);
        }
        string id = (appId ?? "").Trim();
        if (id.StartsWith("electron.app.", StringComparison.OrdinalIgnoreCase)) Add(id[13..]);
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) Add(Path.GetFileName(id));
        int bang = id.IndexOf('!');
        if (bang > 0) id = id[..bang];
        foreach (string part in id.Split(['.', '/', '\\', '_'], StringSplitOptions.RemoveEmptyEntries))
            if (!GenericIdParts.Contains(part, StringComparer.OrdinalIgnoreCase)) Add(part);
        Add(id);
        Add(appName);
        Add((appName ?? "").Replace(" ", ""));
        return names;
    }

    private static bool TryStartFromShortcut(string appName, string appId)
    {
        var labels = Labels(appName, appId).ToList();
        if (labels.Count == 0) return false;
        string? bestPath = null;
        int best = 0;
        foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) })
        {
            string programs = Path.Combine(root, "Programs");
            if (!Directory.Exists(programs)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(programs, "*.lnk", SearchOption.AllDirectories); }
            catch { continue; }
            foreach (string file in files)
            {
                string stem = Flat(Path.GetFileNameWithoutExtension(file));
                foreach (string label in labels)
                {
                    string want = Flat(label);
                    int score = stem == want && stem.Length >= 2 ? 100
                              : stem.Length >= 4 && want.Length >= 4 && (stem.EndsWith(want, StringComparison.Ordinal) || want.EndsWith(stem, StringComparison.Ordinal)) ? 85
                              : stem.Length >= 5 && want.Length >= 5 && (stem.Contains(want, StringComparison.Ordinal) || want.Contains(stem, StringComparison.Ordinal)) ? 60 : 0;
                    if (score <= best) continue;
                    string? target = ShortcutTarget(file);
                    if (target is { Length: > 0 } && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
                    {
                        best = score;
                        bestPath = target;
                    }
                }
                if (best == 100) break;
            }
            if (best == 100) break;
        }
        return bestPath != null && StartExe(bestPath);
    }

    private static IEnumerable<string> Labels(string appName, string appId)
    {
        if (!string.IsNullOrWhiteSpace(appName)) yield return appName;
        string id = appId.Trim();
        if (id.StartsWith("electron.app.", StringComparison.OrdinalIgnoreCase) && id.Length > 13) yield return id[13..].Trim();
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) yield return Path.GetFileNameWithoutExtension(id);
        int bang = id.IndexOf('!');
        if (bang > 0) id = id[..bang];
        var parts = id.Split(['.', '/', '\\', '_'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = parts.Length - 1; i >= 0 && i >= parts.Length - 2; i--)
            if (parts[i].Length >= 3 && !GenericIdParts.Contains(parts[i], StringComparer.OrdinalIgnoreCase)) yield return parts[i];
    }

    private static string? ShortcutTarget(string file)
    {
        object? shell = null, link = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            shell = Activator.CreateInstance(type);
            if (shell == null) return null;
            link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file });
            return link?.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null) as string;
        }
        catch { return null; }
        finally
        {
            if (link != null) Marshal.FinalReleaseComObject(link);
            if (shell != null) Marshal.FinalReleaseComObject(shell);
        }
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    private class ApplicationActivationManager { }

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string? arguments, uint options, out uint processId);
    }
}
