namespace TideIsle.Core.Settings;

/// <summary>主题。跟随系统时读注册表 AppsUseLightTheme（T-2.6）。</summary>
public enum AppTheme
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>展开触发方式（F-08）。</summary>
public enum ExpandTrigger
{
    Hover = 0,
    Click = 1,
    Hotkey = 2,
}

/// <summary>材质档位。T-2.7 只做三档本体，**不对外暴露为设置项**（可配置属 V1 的 F-15）。</summary>
public enum IslandMaterial
{
    Black = 0,
    Acrylic = 1,
    Mica = 2,
}

/// <summary>外形样式：圆胶囊 / 顶部方框。切换后窗口尺寸、圆角与动画都跟随这个值。</summary>
public enum IslandShape
{
    /// <summary>胶囊：贴顶居中、两端半圆的细条（默认，沿用原有外观）。</summary>
    Capsule = 0,

    /// <summary>方框：贴顶居中的矩形块，圆角更小、收起与展开都比胶囊更大。</summary>
    Box = 1,
}

/// <summary>
/// 用户可配置项。<see cref="IslandSettings.Normalize"/> 负责把越界值夹回合法区间，
/// 读盘失败或旧版本缺字段时一律用默认值，不允许因为配置坏掉而崩（R-05 的同口径）。
/// </summary>
public sealed class IslandSettings
{
    /// <summary>主题，默认跟随系统。</summary>
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>展开触发方式，默认悬停。</summary>
    public ExpandTrigger ExpandTrigger { get; set; } = ExpandTrigger.Hover;

    /// <summary>媒体模块开关。</summary>
    public bool MediaModuleEnabled { get; set; } = true;

    /// <summary>系统状态模块开关。</summary>
    public bool SystemMonitorEnabled { get; set; } = true;

    /// <summary>通知模块开关。</summary>
    public bool NotificationModuleEnabled { get; set; } = true;

    /// <summary>通知抑制开关，默认关（T-2.4 验收第 ① 条）。</summary>
    public bool NotificationSuppressionEnabled { get; set; } = false;

    /// <summary>系统状态采样周期（毫秒），默认 1000，合法区间 200–10000。</summary>
    public int SampleIntervalMs { get; set; } = 1000;

    /// <summary>材质档位。内部开关，设置界面不暴露。</summary>
    public IslandMaterial Material { get; set; } = IslandMaterial.Black;

    /// <summary>外形样式，默认胶囊。</summary>
    public IslandShape Shape { get; set; } = IslandShape.Capsule;

    /// <summary>
    /// 是否允许「完全收起」：只留一枚很小的实体（t-2.2 改造新增）。
    /// 关闭时收起态就是收起态，不会再缩到最小。
    /// </summary>
    public bool FullyCollapsedEnabled { get; set; } = true;

    /// <summary>把越界值夹回合法区间。任何读盘路径都必须先过这一关。</summary>
    public IslandSettings Normalize()
    {
        if (!Enum.IsDefined(Theme))
        {
            Theme = AppTheme.System;
        }

        if (!Enum.IsDefined(ExpandTrigger))
        {
            ExpandTrigger = ExpandTrigger.Hover;
        }

        if (!Enum.IsDefined(Material))
        {
            Material = IslandMaterial.Black;
        }

        if (!Enum.IsDefined(Shape))
        {
            Shape = IslandShape.Capsule;
        }

        SampleIntervalMs = Math.Clamp(SampleIntervalMs, 200, 10000);
        return this;
    }

    /// <summary>复制一份，避免调用方改到 store 内部实例。</summary>
    public IslandSettings Clone() => (IslandSettings)MemberwiseClone();
}
