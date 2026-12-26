# 潮汐岛 TideIsle ← Atoll 2.5.0（改制说明）

本目录是 [Fuwni/dynamic-island-windows](https://github.com/Fuwni/dynamic-island-windows) 的 **Atoll 2.5.0** 源码快照，用作「潮汐岛 · TideIsle」Windows 桌面灵动岛的新底座。

- 上游标签：`v2.5.0`（2026-12-13 发布）
- 上游提交：`18b478bef3c626387cb522b93b7e04c92d426237`
- 上游许可证：MIT（见同目录 `LICENSE`，版权归 mykolaichechelnytskyi）
- 引入日期：2026-12-26；只保留源码与资源，未带入上游 `.git`、`.github` 与构建产物。

## 本仓库相对上游的改动

1. **产品身份**：`DynamicIsland.csproj` 的 `AssemblyName` 改为 `TideIsle`（产物 `TideIsle.exe` / `TideIsle.dll`），`Product` / `AssemblyTitle` 改为「潮汐岛 TideIsle」，描述与版权补上 TideIsle 改制说明；`RootNamespace` 保持 `DynamicIsland` 以免大面积改内部代码。
2. **界面品牌**：`Assets/lang/*.json` 中的品牌词改成 TideIsle（中文表为「潮汐岛」）；C#/XAML 中用户可见的 Atoll 文案同步改名，并把主窗口标题设为「潮汐岛 TideIsle」。上游的 Telegram 频道按钮默认隐藏、Donate 按钮保持隐藏。
3. **上游链接**：更新检查、版本列表、主题源、品牌页与 User-Agent 里的仓库地址改指 `https://github.com/professorkun/tideisle`。
4. **可执行文件识别**：`Services/ClaudeHooks.cs`、`Services/MediaService.cs`、`Services/PrivacyMonitor.cs`、`Services/FpsMeter.cs`、`Services/ProgressWatcher.cs` 等改为同时识别 `TideIsle`（避免把自己当成外部程序）。
5. **安装器**：`installer/DynamicIsland.iss` 的产品名、AppId、默认安装目录、快捷方式、启动/卸载命令改为 TideIsle；默认装到 `%LOCALAPPDATA%\Programs\TideIsle-Atoll`，与旧版 v0.1.0 的 `Programs\TideIsle` 分开，不覆盖旧版。MSIX 清单只改到能对应新 exe 名，未重签证书、未做商店发布验证。
6. **打包附带许可证**：`LICENSE` 与本说明随编译/发布产物一起复制。

## 特意保留不变的内部标识

- 命名空间 `DynamicIsland.*`、设置/日志目录 `%APPDATA%\DynamicIsland` 与 `%LOCALAPPDATA%\DynamicIsland`、单实例互斥名、开机自启注册表值名 `DynamicIsland`、Claude/Codex hook 标记与 `~/.atoll/bridge.token`、主题代码前缀 `atoll-theme:`、内置测试夹具中的上游名称。它们不是界面文案，改动会扩大差异面并可能破坏既有功能或测试。
- 上游图标、截图、`README*.md`、`CHANGELOG.md` 保留原样（MIT 许可下的原作品资料）；采集类默认目录改为 `TideIsle`。

## 在本机构建

```powershell
# 需要 .NET 10 SDK（本机已装在 C:\Users\MI\AppData\Local\Microsoft\dotnet）
$env:Path = "C:\Users\MI\AppData\Local\Microsoft\dotnet;" + $env:Path
cd vendor\atoll
dotnet build DynamicIsland.csproj -c Release
dotnet test tests\DynamicIsland.Tests\DynamicIsland.Tests.csproj -c Release
dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -o publish\DynamicIsland
& "C:\Users\MI\AppData\Local\Programs\Inno Setup 6\ISCC.exe" /DAppVer=2.5.0 installer\DynamicIsland.iss
```

产物：`publish\DynamicIsland\TideIsle.exe`（绿色版目录）与 `dist\TideIsle-2.5.0-setup.exe`（安装包）。
