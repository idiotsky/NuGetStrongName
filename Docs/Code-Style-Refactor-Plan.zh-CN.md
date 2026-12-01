# 代码风格重构 — 实施计划

Status: in progress
Slice tag: `code-style`
Delivery: 每个切片都需要验收检查和一次记录在案的 diff 审查。未经用户明确授权不得提交或发布。验证通过的改动可以不提交直接交付；只暂存属于本工作的明确路径。

## 目标与约定

本文档负责一次重构：让现有 C# 代码符合 `a659a1e` 中加入 `AGENTS.md` 和 `.editorconfig` 的约定，然后由构建强制执行这些约定。以[英文版计划](Code-Style-Refactor-Plan.md)为准；中文译本须在同一改动中同步维护。

- 局部变量使用显式类型和 target-typed `new`（`List<string> names = new();`），不使用 `var`。代码转换完成后，`.editorconfig` 中 IDE0008 和 IDE0090 的级别从 `suggestion` 提到 `warning`，在 `EnforceCodeStyleInBuild` 和 `TreatWarningsAsErrors` 下，违规会使构建失败。
- 每个受版本控制的 `.cs` 文件的每一行（包括注释和字符串字面量）都不超过 120 个字符。Roslyn 没有行长分析器，因此由一个单元测试检查。
- 集合用集合表达式构建：`List<string> names = [];`，构造参数用 `[with(StringComparer.Ordinal)]`，有元素时用 `[a, b]`，用 `[.. query]` 代替末尾的 `.ToList()` 或 `.ToArray()`。这只对集合类型取代 target-typed `new()`；其他类型仍用 `new()`。代码转换完成后，IDE0028 和 IDE0300 到 IDE0305 设为 `warning`，由构建强制执行。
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
- 集合表达式，2026-12-01 在 `025bf42` 加未提交的切片 2 改动上检查：临时设置 `dotnet_style_prefer_collection_expression = when_types_loosely_match`，把 IDE0028 和 IDE0300 到 IDE0305 设为 `warning` 并设置 `TreatWarningsAsErrors=false`，`dotnet build NuGetStrongName.slnx -c Release --no-incremental` 报告 15 个文件中 43 处不同位置：26 处 IDE0028、17 处 IDE0305，IDE0300 到 IDE0304 没有。IDE0028 中 16 处是空的 `new()`，8 处传入比较器（`Cli/Options.cs`、`PackageArchive.cs`、`PackageVerifier.cs`、`SigningPlanner.cs` 和 `AssemblyRewriter.cs` 中的 `new(StringComparer.OrdinalIgnoreCase)` 等），1 处是初始化器（`PackageCommands.cs` 中的 `new() { directory }`），1 处是 `AssemblyRewriter.cs` 中显式的 `new Dictionary<string, (TypeReference, Type)>()`。IDE0305 都是 LINQ 链末尾的 `.ToList()` 或 `.ToArray()`，其中 8 处在 `PackageVerifier.cs` 和 `SigningPlanner.cs`。`tests/Compatibility` 不在解决方案中，未统计；其中有 7 行含 `new()`、`= new(`、`.ToList()` 或 `.ToArray()`。工具使用 `LangVersion` `latest` 和 SDK 11.0.100；`[with(...)]`（集合表达式参数）尚未在此编译验证。

## 切片

| # | 成果                                                   | 状态        | 依赖    |
|---|--------------------------------------------------------|-------------|---------|
| 1 | 全部使用显式类型和 target-typed `new`，由构建强制执行  | done        | 无      |
| 2 | 每行 C# 都不超过 120 个字符，由单元测试强制执行        | done        | Slice 1 |
| 3 | 集合使用集合表达式，由构建强制执行                     | pending     | Slice 2 |
| 4 | 更早代码遵守 `+` 和 `=` 规则；测试工具选最新 sn.exe    | pending     | Slice 2 |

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

- 范围：把受版本控制的 `.cs` 文件中超过 120 字符的每一行按周围风格换行（长文档注释用多行 `<summary>`；长字符串拆成字符串字面量和插值字符串，在行尾用 `+` 连接，`+` 两侧从不出现变量或表达式；长调用每行一组参数）。在 `tests/NuGetStrongName.Tool.Tests` 中添加一个单元测试：找到仓库根目录（包含 `NuGetStrongName.slnx` 的目录），读取 `src/` 和 `tests/` 下除 `bin/`、`obj/` 目录外的每个 `.cs` 文件，对每一行超过 120 字符的情况以 `path:line (length)` 报告并失败。更新 `AGENTS.md` 的条目和 `.editorconfig` 的注释，指明由该测试检查。
- 参考：目标与约定；`AGENTS.md`、`.editorconfig`、预检发现中列出的文件。
- 依赖：切片 1，其显式类型可能使行变长。
- 验收：
    - Given 重构后的代码，When 运行新测试，Then 通过；Given `src/` 下某个 `.cs` 行被临时改为 121 字符，When 再次运行，Then 失败并指出该文件和行。
    - Given 此改动，When 在 Windows 和 Linux 上对 net10.0 和 net11.0 运行单元测试套件，并在 Windows 上运行兼容性测试工具，Then 全部通过。
    - Given 此 diff，When 审查，Then 每个 hunk 只重新换行；注释文字和字符串的值不变。
- 决策：2026-12-01：用单元测试强制行宽，因为 Roslyn 和 `.editorconfig` 都不会因此使构建失败，而这条规则已经被漏掉过一次。测试遍历 `src/` 和 `tests/` 而不调用 `git ls-files`，因为 Linux 验收复制的工作区不含 `.git`；跳过 `bin/` 和 `obj/` 排除生成代码，不遍历 `artifacts/` 则排除存放在那里的仓库副本。2026-12-01：行长取 `File.ReadAllLines` 读出的每行的 `string.Length`，因此非 ASCII 字符只算一个（按字节计数曾把含 `→` 的 `SigningPlanner.cs:45` 算成 124，实际为 122）。过长的单行文档注释改为多行 `<summary>` 或 `<param>` 形式；注释段落只在换行波及的范围内重排，但 `ManifestEditor.SaveXml` 摘要的前半部分重排到 "upstream bytes." 为止，以免出现过短的行。`FixturePackage` 中，原始字符串里每个过长的单行 XML 部分改为在局部变量中用 `+` 连接较短的字面量和插值字符串片段，OPC 命名空间和内容类型前缀作为局部常量，原始字符串保持行结构，以 `{local}` 代替该行；`Nuspec` 的分组 lambda 改为语句体，依赖列表放入局部变量。`run.cs` 中 `COMPAT OK` 的条件表达式放入局部变量（`consumerNote`），日志头拆成两个用 `+` 连接的插值字符串。2026-12-01：用户确定多行字符串规则：一行放不下的字符串拆成字符串字面量和插值字符串，在行尾用 `+` 连接（代码中长消息原本就是这种写法），`+` 从不连接变量或表达式；`AGENTS.md` 已写明。IL 检查（SDK 11.0.100，net10.0，Release）显示，插值字符串之间的 `+` 编译成一个 `DefaultInterpolatedStringHandler`，而链中出现普通字面量或变量时会拆成几个字符串再用 `string.Concat` 连接；该规则着眼于可读性，热路径之外差别可以忽略。`FixturePackage` 和 `run.cs` 已从 `string.Concat` 和局部变量 `command` 改为这种写法。2026-12-01：用户确定了现已写入 `AGENTS.md` 的换行规则：过长的声明或赋值把右侧的开头留在 `=` 所在行，在右侧内部换行，续行再缩进四列；只有左侧已经没有空间时才在 `=` 后换行。本切片中在 `=` 后换行的行都已改过（`run.cs` 中的 `toolDll` 由用户直接改好）；`run.cs:215` 保留在 `=` 后换行，因为其元组声明本身已有 119 个字符；`run.cs` 中 `ProcessStartInfo` 的初始化器采用 `{` 对齐 `new` 的多行布局。`FixturePackage` 中 `coreProperties` 的第一段改为以空格结尾的普通原始字面量，使命名空间那一段能放到下一行。更早代码中在 `=` 后换行的地方留给切片 4。2026-12-01：`ReviewRegressionTests.cs` 第 306 行附近已符合现写入 `AGENTS.md` 的参数初始化器规则（见切片 4 的决策）。2026-12-01：用户确定了现已写入 `AGENTS.md` 的尾逗号规则：多行对象或集合初始化器的最后一项也以逗号结尾，多数代码原本就是如此。扫描“`}` 或 `]` 收尾行的前一行不以逗号结尾”的情况，找到 9 处，均在本改动中修正：`src/NuGetStrongName.Tool/Cli/CliApp.cs:47`、`tests/Compatibility/run.cs`（`ProcessStartInfo` 初始化器）、`tests/NuGetStrongName.Tool.Tests/CliAndVerifyTests.cs:304`、`ReviewRegressionTests.cs`（3 处）和 `SignPackageTests.cs`（3 处，其中一处是切片 3 会转换的 `new[]` 数组）。`.editorconfig` 原本没有关于 `max_line_length` 的注释，因此在其上方新增一条。
- 验证：2026-12-01，Windows 11，SDK 11.0.100，基于 `025bf42` 加本改动。测试先行：在任何换行之前加入 `LineLengthTests`，`dotnet test tests/NuGetStrongName.Tool.Tests -c Release -f net10.0 --filter FullyQualifiedName~LineLengthTests` 失败，列出 14 个文件中的 49 行，与重新扫描的结果一致（预检发现在切片 1 之前统计为 50 行）。换行之后：`dotnet build NuGetStrongName.slnx -c Release --no-incremental` 成功，0 个警告、0 个错误；`dotnet test tests/NuGetStrongName.Tool.Tests -c Release`：net10.0 和 net11.0 各 88 通过（87 个原有测试加 `LineLengthTests`）、0 失败、0 跳过。反向检查：把 `src/NuGetStrongName.Tool/Inspection/FriendAssembly.cs` 第 1 行补到 121 字符后，测试失败并报告 `src/NuGetStrongName.Tool/Inspection/FriendAssembly.cs:1 (121)`；该文件已还原。`FixturePackage` 输出：一个临时测试写出含两组共三个依赖并带包签名的包，分别用新旧 `FixturePackage.cs` 导出每个条目；四个 XML 条目除行尾外完全相同，行尾不同只是因为比较时旧文件以 CRLF 检出，而工作区副本为 LF（该类按设计保留源文件的行尾）；临时测试已删除。`dotnet run tests/Compatibility/run.cs`：`COMPAT OK (net10.0, net11.0; Framework consumers run)`，退出码 0。改为 `+` 后重新验证：同样的 `FixturePackage` 导出现在与 `025bf42` 逐字节相同，包括行尾（两份都是 CRLF）；Windows 上构建、两个目标框架各 88 个通过以及 `COMPAT OK` 均再次通过。换行调整后重新验证：导出结果再次与 `025bf42` 逐字节相同，构建 0 个警告，两个目标框架各 88 个通过，`COMPAT OK`；Linux 上每次运行一个目标框架：net10.0 和 net11.0 均为 87 个通过、0 个失败、1 个跳过。加尾逗号后重新验证：Windows 上构建 0 个警告，两个目标框架各 88 个通过，`COMPAT OK`；Linux 上每次运行一个目标框架：net10.0 和 net11.0 均为 87 个通过、0 个失败、1 个跳过。Diff 审查（作者本人，非独立审查）：14 个 `.cs` 文件加 `.editorconfig`、`AGENTS.md` 和新增的 `LineLengthTests.cs`；每个 hunk 都只给一行或一段注释重新换行、把单行文档注释改为多行形式，或按决策所述把长字符串的一部分移入局部变量；注释文字和字符串的值不变，没有改动任何测试断言。Linux（2026-12-01，用户通过 SSH 访问的远程 Ubuntu 22.04 x64 主机，内核 5.15.0-119，SDK 和环境与切片 1 相同；工作区中受版本控制的文件和新文件用 `tar` 复制到 `/root/nsn-compat/repo-linelength`，不含 `.git`）：`dotnet test tests/NuGetStrongName.Tool.Tests -c Release` 在 net10.0 和 net11.0 上均为 87 个通过、0 个失败、1 个跳过（`Verifier_matches_sn_exe_on_windows`，仅限 Windows），包括 `LineLengthTests`。改为 `+` 后重新验证：同时测试两个目标框架的运行在 4 次中都有 1 个目标框架的 `Downloads_from_the_repository_configuration_and_signs` 失败（工作目录 `DirectoryNotFoundException`，或本地源中找不到包）；依次运行 `-f net10.0` 和 `-f net11.0` 时，两次都是 87 个通过、0 个失败、1 个跳过。原因不在本切片：两个目标框架的测试进程共用 `/tmp/nuget strongname tests`，`WorkRootCleanup` 在每个进程启动时删除该目录，后启动的进程会删掉先启动进程的工作目录；Windows 上删除打开中的文件会失败并被忽略，因此看不出来。第一次 Linux 运行是因为时机碰巧而通过。
- 恢复：无。
- 遗留：无。

### 切片 3 — 集合表达式

- 范围：在 `.editorconfig` 中设置 `dotnet_style_prefer_collection_expression = when_types_loosely_match`，并把 `dotnet_diagnostic.IDE0028.severity` 和 `IDE0300` 到 `IDE0305` 设为 `warning`，附注释。转换每个报告的位置以及 `tests/Compatibility` 中对应的代码：集合类型的空 `new()` 或 `new T()` 改为 `[]`；比较器等构造参数改为 `[with(...)]`；有元素的初始化器或数组改为 `[a, b]`；结果赋给或作为集合类型返回的 `.ToList()` 或 `.ToArray()` 改为 `[.. chain]`。被改行超过 120 字符时换行。更新 `AGENTS.md` 中关于 target-typed `new` 的条目：集合类型使用集合表达式（`List<string> names = [];`），其他类型仍用 `new()`。
- 参考：目标与约定；预检发现（集合表达式）；`.editorconfig`、`AGENTS.md`、报告的 15 个文件和 `tests/Compatibility`。
- 依赖：切片 2，其 `LineLengthTests` 检查换行后的行。
- 验收：
    - Given 一个包含 `List<int> a = new();`、`HashSet<string> b = new(StringComparer.Ordinal);`、`int[] c = new[] { 1 };` 和 `List<int> d = c.Where(x => x > 0).ToList();` 的临时文件，When 在修改 `.editorconfig` 之前构建工具项目，Then 构建成功；When 在修改之后构建，Then 每行都以 IDE0028、IDE0300 或 IDE0305 使构建失败。之后删除该探针文件。
    - Given 转换后的代码，When 运行 `dotnet build NuGetStrongName.slnx -c Release --no-incremental`，Then 在这些规则为 `warning` 时构建成功，且 `tests/Compatibility` 通过测试工具构建成功。
    - Given 此改动，When 在 Windows 和 Linux 上对 net10.0 和 net11.0 运行 `dotnet test tests/NuGetStrongName.Tool.Tests -c Release`，Then 所有测试在断言不改的情况下通过，包括 `LineLengthTests`；When 在 Windows 上运行 `dotnet run tests/Compatibility/run.cs`，Then 通过。
    - Given 此 diff，When 审查，Then 每个 hunk 只把集合构造或末尾的 `.ToList()`/`.ToArray()` 改为集合表达式，或给被改行换行；每个比较器或容量参数都保留在 `with(...)` 中，非集合类型的 `new()` 不做改动。
- 决策：2026-12-01：用户选择在所有构建集合的地方使用集合表达式，包括比较器构造用 `[with(...)]`，这对集合类型取代了切片 1 的 `new()` 写法；并选择包含 IDE0305，因此末尾的 `.ToList()` 和 `.ToArray()` 改为展开。转换前先确认 `[with(StringComparer.OrdinalIgnoreCase)]` 能用 SDK 11.0.100 为两个工具目标框架编译；若不能，停下来把比较器构造的处理交回用户决定，因为保留 `new(...)` 会让 IDE0028 继续使构建失败。
- 验证：尚未开始。
- 恢复：尚未开始；先在 net10.0 和 net11.0 上编译一个 `[with(...)]` 探针，再在修改 `.editorconfig` 之前构建验收探针文件。
- 遗留：在“本计划之外的后续事项”中的工作根目录竞争修复之前，Linux 验收要依次运行 `-f net10.0` 和 `-f net11.0`。

### 切片 4 — 字符串 `+` 的操作数、`=` 换行与测试工具选用的 sn.exe

- 范围：把 2026-12-01 在 `AGENTS.md` 中确定的字符串规则应用到此前已有的代码：字符串 `+` 的每个操作数都是字符串字面量或插值字符串，变量或表达式放进插值的洞里。已知违规：`tests/NuGetStrongName.Tool.Tests/TestSupport.cs:64`（`Guid.NewGuid().ToString("N")[..8] + " work dir"`，改为 `$"{Guid.NewGuid().ToString("N")[..8]} work dir"`）和 `tests/Compatibility/run.cs:177`（`Path.Combine(outputDir + "-build")`，改为 `Path.Combine($"{outputDir}-build")`）。修改前先扫描 `src/` 和 `tests/` 下所有 `.cs` 文件，找出其他带非字面量操作数的字符串 `+`。同时把 `AGENTS.md` 中的换行规则应用到在 `=` 后断开声明或赋值的代码；2026-12-01 找到的候选：`src/NuGetStrongName.Tool/Acquisition/PackageDownloader.cs:75` and `:124`, `src/NuGetStrongName.Tool/Cli/CliApp.cs:20` and `:29`, `src/NuGetStrongName.Tool/Cli/Options.cs:43`, `:52` and `:264`, `src/NuGetStrongName.Tool/Processing/PackageCommands.cs:29`, `tests/NuGetStrongName.Tool.Tests/EmbeddedAssemblyTests.cs:112`, `tests/NuGetStrongName.Tool.Tests/ReviewRegressionTests.cs:308` and `tests/Compatibility/run.cs:39`。同时把 `AGENTS.md` 中关于“参数是带多行初始化器的对象创建”的规则（单独成行，`{` 对齐 `new`）应用到把初始化器对齐在同一行其他参数之后的 `new` 下的位置，2026-12-01 找到：`tests/NuGetStrongName.Tool.Tests/EmbeddedAssemblyTests.cs:51`, `:94` and `:117`, `tests/NuGetStrongName.Tool.Tests/ExternalEnumConstantTests.cs:21` and `tests/NuGetStrongName.Tool.Tests/ReviewRegressionTests.cs:35` and `:214`。逐个人工检查：左侧已经没有空间的保留断行，多行原始字符串、集合或对象初始化器按周围风格判断。没有分析器强制执行这些规则；本切片也不添加。另外修正 `tests/Compatibility/run.cs` 中的 `FindSn`：它对 `NETFX` 文件夹下的 `sn.exe` 路径用 `OrderBy(p => p)` 排序后取 `LastOrDefault()`，而该排序按当前文化比较（`Contains` 是 ordinal 比较），字符串顺序又把 `v10.0A` 排在 `v8.1A` 之前，所以在同时装有两个 SDK 的机器上，它选的是 `v8.1A/bin/NETFX 4.5.1 Tools/x64/sn.exe`，而不是 4.8 的工具。改为从文件夹名解析版本号来选最新的 NETFX 工具（仍优先 `x64` 副本），不使用依赖文化的比较，并在测试工具输出中打印所选路径。这会改变测试工具的行为，因此不是纯重构；测试工具没有单元测试，所以以它自己的输出作为检查依据。
- 参考：`AGENTS.md`（C# 代码中关于字符串的条目）；切片 2 的决策（多行字符串规则）。
- 依赖：切片 2。
- 验收：
    - Given 此改动，When 用 `rg` 或等效方式扫描列出 `src/` 和 `tests/` 下的字符串 `+` 表达式，Then 每个操作数都是字符串字面量或插值字符串。
    - Given 此改动，When 在 Windows 和 Linux 上对 net10.0 和 net11.0 运行单元测试套件，并在 Windows 上运行兼容性测试工具，Then 全部通过。
    - Given 此 diff，When 审查，Then 每个 hunk 只把一个操作数移进插值的洞里或重新换行一个声明，生成的字符串都不变；仍在 `=` 后换行的候选都记录了原因。`FindSn` 的改动例外，单独审查。
    - Given 一台同时装有 `v10.0A/bin/NETFX 4.8 Tools` 和 `v8.1A/bin/NETFX 4.5.1 Tools` 的 Windows 机器，When 在改动前运行 `dotnet run tests/Compatibility/run.cs`，Then 其输出或对 `FindSn` 的探针显示选中的是 4.5.1 副本；When 在改动后运行，Then 它打印并使用 `NETFX 4.8 Tools/x64/sn.exe`，所有 `sn -vf` 检查通过，运行以 `COMPAT OK` 结束。
- 决策：2026-12-01：在记录该规则时发现；用户选择以后作为单独的切片修复。2026-12-01：确定换行规则时，把更早代码中的 `=` 换行位置也加入本切片，使规则之前代码的清理都集中在一个切片中。2026-12-01：用户确定了参数中初始化器的布局，`SignPackageTests.cs` 中已在使用；用户指出的 `ReviewRegressionTests.cs` 第 306 行附近已在切片 2 的改动中重新换行（`new FixtureAssembly` 由用户移到单独一行，其 `InternalsVisibleTo` 条目现在保持在 `=` 所在行），其余 6 处加入本切片。2026-12-01：在回答 `OrderBy` 默认用什么比较时发现 `FindSn` 的排序问题；在用户的 Windows 机器（文化 `en-CA`）上的探针列出 4 个 NETFX `sn.exe` 副本，默认比较器和 `StringComparer.Ordinal` 排出的顺序相同，最后一个是 `v8.1A/bin/NETFX 4.5.1 Tools/x64/sn.exe`。用它时所有 `sn -vf` 检查都通过，所以目前没有出错；用户选择以后在本切片中修正。
- 验证：尚未开始。
- 恢复：尚未开始；先扫描违规。
- 遗留：工作根目录竞争未修复期间，Linux 验收每次只运行一个目标框架。

## 本计划之外的后续事项

- 共用的测试工作根目录（2026-12-01 在切片 2 的 Linux 验收中发现；用户选择以后修复）：`tests/NuGetStrongName.Tool.Tests/TestSupport.cs` 中的 `WorkRootCleanup` 在测试进程启动时删除 `Path.GetTempPath()/nuget strongname tests`，而一次 `dotnet test` 中 net10.0 和 net11.0 的进程共用该目录，后启动的进程会在测试进行中删掉先启动进程的工作目录。在 Linux 上，多数运行中会有一个目标框架的测试因此失败（见于 `Downloads_from_the_repository_configuration_and_signs`）；Windows 上删除打开中的文件会失败并被忽略，因此看不出来。可能的修法：每个进程使用自己的工作根目录（例如以目标框架或进程 id 命名），或只删除早于本次运行的目录。这是测试基础设施的 bug，不是代码风格改动；应在单独的改动中测试先行地修复，然后去掉切片 3 和 4 中每次只运行一个目标框架的变通做法。

## 完成证据

2026-12-01：切片 1 已实现并在 Windows 上验证（见切片 1 的验证）；经用户授权，改动和两种计划译本已在 Linux 验收完成前提交，因此切片当时仍为 `in progress`。2026-12-01：切片 1 的 Linux 验收在两个工具目标框架上通过；所有验收项均已满足，因此切片 1 为 `done`。下一步是切片 2。2026-12-01：切片 2 已实现，并在 Windows 和 Linux 的两个工具目标框架上验证，且有记录在案的 diff 审查（见切片 2 的验证）；所有验收项均已满足，因此切片 2 和本计划为 `done`。经用户授权，切片 2、其记录的 `AGENTS.md` 规则和两种计划译本一并提交。2026-12-01：应用户要求新增切片 3（集合表达式），状态为 `pending`，因此本计划重新变为 `in progress`。2026-12-01：新增切片 4（字符串 `+` 的操作数），状态为 `pending`；共用测试工作根目录的竞争问题记录在“本计划之外的后续事项”中；两者都按用户要求留待以后修复。每个切片在状态改为 `done` 之前，必须在两种译本中记录实际检查、审查发现、不可用的前提条件和剩余工作。
