# 贡献指南（CONTRIBUTING）

## 提交信息规范（§9.2）

```
<type>(<scope>): <一句话说明做了什么>

<可选正文：为什么这么做>

Refs: T-<里程碑>.<序号>
```

- `type`：feat / fix / docs / refactor / test / chore / perf / vendor
- `scope`：模块名小写，如 shell / media / monitor / settings
- **一条提交只写一个任务号**，不允许跨任务。
- 禁止 `git add -A`：提交前逐项 `git status --porcelain`，只 `git add -- <自己改的路径>`。

## 分支

- `main` 随时可构建，不直接提交。
- `feat/<里程碑号>-<短描述>`、`fix/<短描述>`、`docs/<短描述>`、`chore/<短描述>`。
- 合并用 `--no-ff`。

## 代码约定

- 目标框架 `net8.0-windows10.0.19041.0`，C# + WPF。
- 依赖方向：`App → Modules → Core`，`Platform` 被 `Modules` 依赖但不反向依赖 UI；`Core` 不引用 WPF。
- 状态只能由 `ActivityCenter` 发起，UI 不得自行改形态（§4.4 强约束）。
- 新增依赖必须先写 ADR（`docs/决策/`）。
- 第三方开源代码不复制进仓库；需要时用 `vendor:` 提交并登记到 `THIRD-PARTY-NOTICES.md`。

## 提交前自检

1. `dotnet build TideIsle.sln` 0 警告 0 错误。
2. `dotnet test tests/TideIsle.Core.Tests` 全部通过。
3. 改动涉及窗口/UI 的，在真机跑一次并截图存 `docs/证据/`。
