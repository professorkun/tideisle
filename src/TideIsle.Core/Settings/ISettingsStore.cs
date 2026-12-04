namespace TideIsle.Core.Settings;

/// <summary>
/// 配置读写（§4.3 的 <c>ISettingsStore</c>）。实现放在 Platform，Core 不碰文件系统。
/// 读失败一律回落默认值，写失败不抛给调用方。
/// </summary>
public interface ISettingsStore
{
    /// <summary>当前生效的配置快照。调用方不得直接改它，要改用 <see cref="Save"/>。</summary>
    IslandSettings Current { get; }

    /// <summary>配置落盘成功后触发，参数是新的快照。</summary>
    event EventHandler<IslandSettings>? Changed;

    /// <summary>写入并落盘，成功后触发 <see cref="Changed"/>。</summary>
    void Save(IslandSettings settings);

    /// <summary>从磁盘重读，用于外部改了文件后的刷新。</summary>
    void Reload();
}
