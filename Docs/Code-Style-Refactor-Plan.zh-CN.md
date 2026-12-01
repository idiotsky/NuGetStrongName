# 代码风格重构 — 实施计划

Status: in progress
Slice tag: `code-style`
Delivery: 每个切片都需要验收检查和一次记录在案的 diff 审查。未经用户明确授权不得提交或发布。验证通过的改动可以不提交直接交付；只暂存属于本工作的明确路径。

## 目标与约定

本文档负责一次重构：让现有 C# 代码符合 `a659a1e` 中加入 `AGENTS.md` 和 `.editorconfig` 的约定，然后由构建强制执行这些约定。以[英文版计划](Code-Style-Refactor-Plan.md)为准；中文译本须在同一改动中同步维护。

- 局部变量使用显式类型和 target-typed `new`（`List<string> names = new();`），不使用 `var`。代码转换完成后，`.editorconfig` 中 IDE0008 和 IDE0090 的级别从 `suggestion` 提到 `warning`，在 `EnforceCodeStyleInBuild` 和 `TreatWarningsAsErrors` 下，违规会使构建失败。
- 每个受版本控制的 `.cs` 文件的每一行（包括注释和字符串字面量）都不超过 120 个字符。Roslyn 没有行长分析器，因此由一个单元测试检查。
- 纯重构：行为、CLI 选项、报告字段、退出码、包身份和公共 API 均不变。所有现有测试不改动即通过，兼容性测试工具仍然通过。
- 范围：所有受版本控制的 `.cs` 文件 —— `src/`、`tests/NuGetStrongName.Tool.Tests/` 和 `tests/Compatibility/`（基于文件的 `run.cs`、消费者项目和夹具项目，它们继承 `Directory.Build.props` 和 `.editorconfig`）。不在范围内：其他风格规则、超出转换行所需的重命名，以及 `bin/` 和 `obj/` 下的生成文件。

使用共享的 continue-plan skill，每次恢复一个切片或一项未完成的收尾。

## 预检发现

2026-12-01 在分支 `main` 的 `dd3845f`（工具版本 0.3.0）上检查：

- 临时把 IDE0008 和 IDE0090 设为 `warning` 并设置 `TreatWarningsAsErrors=false`，`dotnet build NuGetStrongName.slnx -c Release --no-incremental` 报告 18 个文件中 123 处不同的 IDE0008 位置，没有 IDE0090。最多的是 `tests/NuGetStrongName.Tool.Tests/Fixtures/FixtureAssembly.cs`（36）、`src/NuGetStrongName.Tool/Signing/AssemblyRewriter.cs`（11）、`src/NuGetStrongName.Tool/Packaging/PackageArchive.cs`（11）和 `src/NuGetStrongName.Tool/Processing/PackageCommands.cs`（10）。其中包括 26 个 `using var` 和 2 个 `out var` 声明。
- `tests/Compatibility` 不在 `NuGetStrongName.slnx` 中，因此上述数字不含它；`run.cs` 有 11 行使用 `var`，`Consumer/Program.cs` 有 1 行。
- 14 个受版本控制的 `.cs` 文件中有 50 行超过 120 个字符：`tests/Compatibility/run.cs` 25 行，`tests/NuGetStrongName.Tool.Tests/Fixtures/FixturePackage.cs` 5 行，`src/NuGetStrongName.Tool/Packaging/PackageArchive.cs` 3 行，其余 11 个文件各 1 到 2 行。
- 命名规则（IDE1006）已在构建中强制执行，代码没有违规。
- `.editorconfig` 的 `max_line_length = 120` 只对 IDE 生效；把 `var` 换成显式类型可能让行变长，所以换行必须放在类型转换之后。

## 切片

| # | 成果                                                   | 状态        | 依赖    |
|---|--------------------------------------------------------|-------------|---------|
| 1 | 全部使用显式类型和 target-typed `new`，由构建强制执行  | done        | 无      |
| 2 | 每行 C# 都不超过 120 个字符，由单元测试强制执行        | pending     | Slice 1 |

### 切片 1 — 显式类型与 Target-Typed New

- 范围：把每个 `var` 替换为显式类型，左侧已写出类型时使用 target-typed `new`，包括 `using var` 和 `out var`。先用 `dotnet format style --diagnostics IDE0008 IDE0090`（两个规则临时设为 `warning`）处理，再逐处人工审查：类型名保持易读（文件的 `using` 已覆盖的不写完全限定名），原本不超过 120 字符的行改后仍不超过 120 字符。`tests/Compatibility` 同样转换并确认能构建。然后在 `.editorconfig` 中把 `dotnet_diagnostic.IDE0008.severity` 和 `dotnet_diagnostic.IDE0090.severity` 设为 `warning`，更新其注释，并把 `AGENTS.md` 中的条目改为说明由构建强制执行。
- 参考：目标与约定；`.editorconfig`、`AGENTS.md`、预检发现中列出的所有受版本控制的 `.cs` 文件。
- 依赖：无。
- 验收：
    - Given 重构后的代码，When 运行 `dotnet build NuGetStrongName.slnx -c Release --no-incremental`，Then 在 IDE0008 和 IDE0090 为 `warning` 时构建成功。
    - Given 一个包含 `var x = new T()`、`T x = new T()` 和字段 `= new T()` 的临时文件，When 构建工具项目，Then 每处都报告为 IDE0008 或 IDE0090 并使构建失败；之后删除该探针文件。
    - Given 此改动，When 在 Windows 和 Linux 上对 net10.0 和 net11.0 运行 `dotnet test tests/NuGetStrongName.Tool.Tests -c Release`，Then 所有现有测试在断言不改的情况下通过。
    - Given 此改动，When 在 Windows 上运行 `dotnet run tests/Compatibility/run.cs`，Then 和以前一样通过。
    - Given 此 diff，When 审查，Then 每个 hunk 只改动声明（`var` 改为类型、`new T(...)` 改为 `new(...)`）或被改行的换行。
- 决策：2026-12-01：规则先以 `suggestion` 级别加入，保证构建通过；本切片在没有违规后再提升级别。`dotnet format` 只作为起点，因为它生成的显式类型可能是完全限定名或很长。2026-12-01：`dotnet format` 把多行对象初始化器的 `{` 移到语句缩进处，而主体留在原位；现有布局是 `{` 对齐 `new`、主体再缩进四列，所以每个这样的块按 `new` 移动的距离整体平移，被推到超过 120 字符的条目在 `=` 后换行。`PackageDownloader` 中的 `AsyncLazy` lambda 保持原布局，只改声明。引用类型的 `out` 声明加 `?`（`Dictionary<...>? enumTypes`），与 `var` 推断的一致，因为不可空写法会报告 CS8600。赋值为字面量或强制转换的局部变量（`int i = 0`、`byte[] x = (byte[])y`）也一并转换，因为 IDE0008 会报告它们。
- 验证：2026-12-01，Windows 11，SDK 11.0.100，基于 `dd3845f` 加本改动。改动前重新统计：123 处 IDE0008、0 处 IDE0090，与预检发现一致。改动后：IDE0008 和 IDE0090 为 `warning` 时，`dotnet build NuGetStrongName.slnx -c Release --no-incremental` 成功，0 个警告、0 个错误。探针 `src/NuGetStrongName.Tool/StyleProbe.cs` 含字段 `= new List<string>()`、`var a = new List<int>()` 和 `List<int> b = new List<int>()`：`dotnet build src/NuGetStrongName.Tool -c Release -f net10.0` 失败，3 个错误，5,45 和 10,23 处为 IDE0090，9,9 处为 IDE0008；探针已删除。`dotnet test tests/NuGetStrongName.Tool.Tests -c Release`：net10.0 和 net11.0 各 87 通过、0 失败、0 跳过。`dotnet run tests/Compatibility/run.cs`：`COMPAT OK (net10.0, net11.0; Framework consumers run)`，退出码 0。受版本控制的 `.cs` 文件中已没有 `var`。Diff 审查（作者本人，非独立审查）：20 个 `.cs` 文件加 `.editorconfig` 和 `AGENTS.md`；每个 hunk 都只改动声明、重新缩进被改声明的初始化器块，或给被改行换行（`AssemblyRewriter` 的 `TryGetValue` 条件、`FixtureAssembly.WriteEnumAssembly`、`EmbeddedAssemblyTests` 的资源条目）；没有改动任何测试断言。除 `run.cs` 第 241 行外没有被改行超过 120 字符，该行改动前就超长（145），现为 140，由切片 2 换行。Linux（2026-12-01，用户通过 SSH 访问的远程 Ubuntu 22.04 x64 主机，内核 5.15.0-119；SDK 11.0.100 和运行时 10.0.15、11.0.0 位于 `/root/nsn-compat/dotnet`，`DOTNET_ROOT`、`PATH`、`NUGET_PACKAGES` 和 `DOTNET_MULTILEVEL_LOOKUP=0` 指向该处；`d93e3cb` 的 `git archive` 复制到 `/root/nsn-compat/repo-codestyle`）：`dotnet test tests/NuGetStrongName.Tool.Tests -c Release` 在样式规则为 `warning` 时构建成功，net10.0 和 net11.0 上均为 86 个通过、0 个失败、1 个跳过（`Verifier_matches_sn_exe_on_windows`，仅限 Windows）。
- 恢复：无。
- 遗留：若本切片没有处理被改长到超过 120 字符的行，则在切片 2 中处理。

### 切片 2 — 120 字符行宽

- 范围：把受版本控制的 `.cs` 文件中超过 120 字符的每一行按周围风格换行（长文档注释用多行 `<summary>`；长字符串把 `$""` 片段放进局部变量，而不是用 `+` 拼接；长调用每行一组参数）。在 `tests/NuGetStrongName.Tool.Tests` 中添加一个单元测试：找到仓库根目录（包含 `NuGetStrongName.slnx` 的目录），读取 `src/` 和 `tests/` 下除 `bin/`、`obj/` 目录外的每个 `.cs` 文件，对每一行超过 120 字符的情况以 `path:line (length)` 报告并失败。更新 `AGENTS.md` 的条目和 `.editorconfig` 的注释，指明由该测试检查。
- 参考：目标与约定；`AGENTS.md`、`.editorconfig`、预检发现中列出的文件。
- 依赖：切片 1，其显式类型可能使行变长。
- 验收：
    - Given 重构后的代码，When 运行新测试，Then 通过；Given `src/` 下某个 `.cs` 行被临时改为 121 字符，When 再次运行，Then 失败并指出该文件和行。
    - Given 此改动，When 在 Windows 和 Linux 上对 net10.0 和 net11.0 运行单元测试套件，并在 Windows 上运行兼容性测试工具，Then 全部通过。
    - Given 此 diff，When 审查，Then 每个 hunk 只重新换行；注释文字和字符串的值不变。
- 决策：2026-12-01：用单元测试强制行宽，因为 Roslyn 和 `.editorconfig` 都不会因此使构建失败，而这条规则已经被漏掉过一次。测试遍历 `src/` 和 `tests/` 而不调用 `git ls-files`，因为 Linux 验收复制的工作区不含 `.git`；跳过 `bin/` 和 `obj/` 排除生成代码，不遍历 `artifacts/` 则排除存放在那里的仓库副本。
- 验证：尚未开始。
- 恢复：在切片 1 完成后开始；先写行宽测试，并确认它在当前代码上失败。
- 遗留：无。

## 完成证据

2026-12-01：切片 1 已实现并在 Windows 上验证（见切片 1 的验证）；经用户授权，改动和两种计划译本已在 Linux 验收完成前提交，因此切片当时仍为 `in progress`。2026-12-01：切片 1 的 Linux 验收在两个工具目标框架上通过；所有验收项均已满足，因此切片 1 为 `done`。下一步是切片 2。每个切片在状态改为 `done` 之前，必须在两种译本中记录实际检查、审查发现、不可用的前提条件和剩余工作。
