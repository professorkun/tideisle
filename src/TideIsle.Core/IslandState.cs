namespace TideIsle.Core;

/// <summary>胶囊的几种形态，定义见 <c>docs/项目初始计划.md</c> §4.4。</summary>
public enum IslandState
{
    /// <summary>收起态：顶部细条。</summary>
    Collapsed,

    /// <summary>展开态：面板。</summary>
    Expanded,

    /// <summary>临时通知态：细条变宽显示一条活动。</summary>
    CompactNotice,

    /// <summary>隐藏态：全屏应用期间不显示。</summary>
    Hidden,

    /// <summary>完全收起态：只留一枚很小的实体，鼠标靠近或点它就回来。</summary>
    Tucked,
}
