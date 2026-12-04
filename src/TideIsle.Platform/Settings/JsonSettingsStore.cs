using System.Text.Json;
using System.Text.Json.Serialization;
using TideIsle.Core.Settings;

namespace TideIsle.Platform.Settings;

/// <summary>
/// <see cref="ISettingsStore"/> 的 JSON 实现：<c>%LOCALAPPDATA%\TideIsle\settings.json</c>（T-2.6 验收第 ① 条）。
/// 写盘用「临时文件 + 替换」，避免断电留下半截 JSON 把下次启动卡死。
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();
    private IslandSettings _current;

    public JsonSettingsStore(string? settingsDirectory = null)
    {
        var dir = settingsDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TideIsle");

        Directory.CreateDirectory(dir);
        FilePath = Path.Combine(dir, "settings.json");
        _current = Load();
    }

    /// <summary>配置文件绝对路径，证据里要贴它。</summary>
    public string FilePath { get; }

    public IslandSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current.Clone();
            }
        }
    }

    public event EventHandler<IslandSettings>? Changed;

    public void Save(IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IslandSettings snapshot;
        lock (_gate)
        {
            snapshot = settings.Clone().Normalize();
            _current = snapshot;

            try
            {
                var temp = FilePath + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, Options));
                File.Move(temp, FilePath, overwrite: true);
            }
            catch (IOException)
            {
                // 写不进去不能把调用方（UI 线程）带崩；内存里的值仍然生效。
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        Changed?.Invoke(this, snapshot.Clone());
    }

    public void Reload()
    {
        IslandSettings loaded;
        lock (_gate)
        {
            loaded = Load();
            _current = loaded;
        }

        Changed?.Invoke(this, loaded.Clone());
    }

    private IslandSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new IslandSettings();
            }

            var json = File.ReadAllText(FilePath);
            var parsed = JsonSerializer.Deserialize<IslandSettings>(json, Options);
            return (parsed ?? new IslandSettings()).Normalize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // 配置坏了就用默认值，并把坏文件留一份，方便排查
            try
            {
                if (File.Exists(FilePath))
                {
                    File.Copy(FilePath, FilePath + ".broken", overwrite: true);
                }
            }
            catch (IOException)
            {
            }

            return new IslandSettings();
        }
    }
}
