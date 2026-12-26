using System.IO;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

/// <summary>User-added character images/GIFs stored under %APPDATA%\DynamicIsland\characters.</summary>
internal static class CustomCharacters
{
    public const string Prefix = "custom:";
    private const long MaxBytes = 20L * 1024 * 1024;
    private const int MaxFrames = 300;
    private static readonly string[] Extensions = [".png", ".gif", ".jpg", ".jpeg", ".bmp", ".webp"];
    private static readonly Dictionary<string, (long Stamp, IReadOnlyList<CustomFrame> Frames)> Cache = new(StringComparer.OrdinalIgnoreCase);

    internal sealed record CustomFrame(BitmapSource Image, int DelayMs);
    internal sealed record Entry(string Id, string Name);

    internal static string? FolderOverride { get; set; }
    public static string Folder => FolderOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", "characters");

    public static bool IsCustom(string? id) => id != null && id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    private static string? FileOf(string? id)
    {
        if (id == null || !IsCustom(id)) return null;
        string name = id[Prefix.Length..];
        if (name.Length == 0 || !string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) || name.Contains(Path.DirectorySeparatorChar) || name.Contains(Path.AltDirectorySeparatorChar)) return null;
        return Path.Combine(Folder, name);
    }

    public static bool Exists(string? id) => FileOf(id) is { } path && File.Exists(path) && Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<Entry> All()
    {
        try
        {
            if (!Directory.Exists(Folder)) return [];
            return Directory.EnumerateFiles(Folder)
                .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(File.GetLastWriteTimeUtc).ThenBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .Select(f => new Entry(Prefix + Path.GetFileName(f), Path.GetFileNameWithoutExtension(f)))
                .ToList();
        }
        catch { return []; }
    }

    public static string NameOf(string id) => FileOf(id) is { } path ? Path.GetFileNameWithoutExtension(path) : id;

    /// <summary>Copies a supported image/GIF into the character store and returns its custom id.</summary>
    public static string Import(string source)
    {
        string ext = Path.GetExtension(source).ToLowerInvariant();
        if (!Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("Поддерживаются PNG, JPG, BMP, WebP и GIF (до 20 МБ и 300 кадров)."));
        var info = new FileInfo(source);
        if (!info.Exists || info.Length <= 0) throw new InvalidOperationException(L.T("Файл пуст или недоступен"));
        if (info.Length > MaxBytes) throw new InvalidOperationException(L.T("Файл больше 20 МБ"));
        Validate(source);
        Directory.CreateDirectory(Folder);
        string stem = SafeStem(Path.GetFileNameWithoutExtension(source));
        string name = stem + ext;
        for (int i = 2; File.Exists(Path.Combine(Folder, name)); i++) name = $"{stem} ({i}){ext}";
        string target = Path.Combine(Folder, name);
        File.Copy(source, target);
        string id = Prefix + name;
        if (ReadFrames(id) is null) { try { File.Delete(target); } catch { } throw new InvalidOperationException(L.T("Картинка не открывается")); }
        return id;
    }

    private static void Validate(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
            if (decoder.Frames.Count == 0) throw new InvalidOperationException();
            if (decoder.Frames.Count > MaxFrames) throw new InvalidOperationException(L.T("Слишком много кадров в GIF (больше 300)"));
            if (decoder.Frames[0].PixelWidth <= 0 || decoder.Frames[0].PixelHeight <= 0) throw new InvalidOperationException();
        }
        catch (InvalidOperationException) { throw; }
        catch { throw new InvalidOperationException(L.T("Картинка не открывается")); }
    }

    private static string SafeStem(string raw)
    {
        var chars = raw.Trim().Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_').Take(48).ToArray();
        string stem = new string(chars).Trim();
        return stem.Length > 0 ? stem : L.T("Персонаж");
    }

    public static void Delete(string id)
    {
        if (FileOf(id) is not { } path || !File.Exists(path)) return;
        try { File.Delete(path); } catch (Exception e) { Log.Write("character delete: " + e.GetType().Name + ": " + e.Message); return; }
        lock (Cache) Cache.Remove(id);
    }

    /// <summary>Frames for a custom id (one for still images, all delays for an animated GIF). Null if unreadable.</summary>
    public static IReadOnlyList<CustomFrame>? ReadFrames(string id)
    {
        if (FileOf(id) is not { } path || !File.Exists(path)) return null;
        long stamp;
        try { stamp = File.GetLastWriteTimeUtc(path).Ticks; } catch { return null; }
        lock (Cache) if (Cache.TryGetValue(id, out var hit) && hit.Stamp == stamp) return hit.Frames;
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0 || decoder.Frames.Count > MaxFrames) return null;
            var frames = new List<CustomFrame>(decoder.Frames.Count);
            foreach (var raw in decoder.Frames)
            {
                int delay = 100;
                try
                {
                    if (raw.Metadata is BitmapMetadata meta && meta.ContainsQuery("/grctlext/Delay"))
                    {
                        var value = meta.GetQuery("/grctlext/Delay");
                        int hundredths = value is ushort u ? u : Convert.ToInt32(value);
                        if (hundredths > 0) delay = Math.Clamp(hundredths * 10, 20, 1000);
                    }
                }
                catch { /* static or metadata-less frame */ }
                var frame = raw;
                try { frame.Freeze(); } catch { }
                frames.Add(new CustomFrame(frame, delay));
            }
            lock (Cache) Cache[id] = (stamp, frames);
            return frames;
        }
        catch (Exception e)
        {
            Log.Write("character image: " + Path.GetFileName(path) + ": " + e.GetType().Name + ": " + e.Message);
            return null;
        }
    }
}
