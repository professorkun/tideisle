# 第三方组件与许可证登记（THIRD-PARTY-NOTICES）

> 与 `docs/参考项目调研.md` §4.2 口径一致。本项目不复制任何第三方代码，只引用平台自带程序集。

## 运行时依赖

| 组件 | 来源 | 许可证 | 说明 |
| --- | --- | --- | --- |
| .NET 8 / WPF（Microsoft.WindowsDesktop.App） | Microsoft | MIT | 平台自带，随自包含发布包分发 |
| Windows SDK 投影（Microsoft.Windows.SDK.NET.dll） | Microsoft | MIT | 平台自带，用于 WinRT（SMTC / 通知 / DWM） |

## 第三方代码

**无。** 截至 M3，本仓库未复制任何第三方开源项目代码。
参考项目（见 `docs/参考项目调研.md`）只用于阅读交互与架构思路，未复制实现。

## 图标与字体

- 托盘图标使用系统自带 `IDI_APPLICATION`。
- 界面文字使用系统默认字体；未打包第三方字体文件。

## 备注

- 若后续以 `vendor:` 方式引入第三方代码，必须在本文件新增条目：组件、来源仓库、许可证、引入位置。
