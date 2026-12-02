# 外部枚举常量 — 实施计划

Status: done
Slice tag: `enum-constant`
Delivery: 每个切片都需要验收检查和一次记录在案的 diff 审查。未经用户明确授权不得提交或发布。验证通过的改动可以不提交直接交付；只暂存属于本工作的明确路径。

## 目标与约定

本文档负责修复 [idiotsky/NuGetStrongName#1](https://github.com/idiotsky/NuGetStrongName/issues/1)。它扩展了[原始计划](NuGetStrongName-Plan.zh-CN.md)的签名约定；现有的签名、校验、安全、平台和分发约定继续适用，包括 Windows 和 Linux 验收。以英文版计划为准；中文译本须在同一改动中同步维护。

- 动机：`Serilog.Sinks.PersistentFile` 4.2.0 在每个 TFM 上执行 `sign-package` 都失败，报 `Failed to resolve assembly: 'Serilog, Version=2.0.0.0, ..., PublicKeyToken=24c2f752a8e58a10'`，而 `Serilog` 本身已经强名称签名，也没有任何引用需要改写。它的可选参数 `LogEventLevel restrictedToMinimumLevel = LevelAlias.Minimum` 的默认值类型是 `Serilog.dll` 中的枚举。Mono.Cecil 0.11.6 写回这条 `Constant` 行时，`MetadataBuilder.GetConstantType` 要解析该类型以取得枚举的底层类型，而解析器只搜索包内自身的资产目录。
- 字段、参数或属性的常量，其类型是包外程序集中定义的枚举时，改写不再失败。常量保留原值和原存储元素类型，因此 `Constant` 行不变；程序集引用保持原身份，或按现有规则获得相应的 token。
- 工具在此不联网：不下载依赖包。包内目录无法解析该程序集时，解析器返回一个内存中的存根程序集，只定义模块常量用到的枚举类型。每个存根枚举的底层类型就是存储常量值的 CLR 类型，这正是 Cecil 写回的内容。存根从不写出，也不出现在报告中。
- 不在范围内：其他需要包外程序集的写入路径（目前未知有）。这类路径仍以现有的 `Failed to rewrite or sign` 错误失败。CLI 选项、报告字段、退出码和包身份均不变。

使用共享的 continue-plan skill，每次恢复一个切片或一项未完成的收尾。

## 预检发现

2026-12-01 在分支 `main` 的 `dc142fb`（工具版本 0.3.0）上检查：

- 该包含 `lib/net472`、`lib/net8.0` 和 `lib/netstandard2.0/Serilog.Sinks.PersistentFile.dll`，均未签名，均依赖 `serilog` 3.1.1（程序集 `Serilog` 2.0.0.0，token `24c2f752a8e58a10`）。三者失败方式相同。
- 调用栈：`ModuleDefinition.Write` → `MetadataBuilder.AddParameter` → `AddConstant` → `GetConstantType` → `TypeReference.CheckedResolve` → `DefaultAssemblyResolver.Resolve` → `AssemblyResolutionException`。`ReadingMode.Immediate` 读取和 `DecodeCustomAttributes` 都成功；只有写入失败。
- `AssemblyRewriter.Rewrite` 创建的 `DefaultAssemblyResolver` 只包含资产组的搜索目录（`src/NuGetStrongName.Tool/Signing/AssemblyRewriter.cs`）。
- 每个 DLL 中唯一的外部枚举常量类型是 `Serilog.Events.LogEventLevel`，存储为 `Int32`（四个参数；`LoggingLevelSwitch levelSwitch = null` 的默认值是 null 类常量，无需解析）。
- 原型（用 Mono.Cecil 0.11.6 写的一次性 `dotnet run` 脚本）：一个 `DefaultAssemblyResolver` 子类，解析失败时回退到含 `public sealed enum LogEventLevel : int` 的存根程序集，三个 DLL 都能写出。读回后 `restrictedToMinimumLevel = 0 : Int32` 和 `Serilog, Version=2.0.0.0, PublicKeyToken=24c2f752a8e58a10` 引用均不变。
- 测试夹具用 Cecil 生成（`tests/NuGetStrongName.Tool.Tests/Fixtures/FixtureAssembly.cs`），已有用于引用程序集中类型的 `TypeArgumentFrom` 选项；枚举常量选项可沿用同一模式。

## 切片

| # | 成果                                           | 状态    | 依赖 |
|---|------------------------------------------------|---------|------|
| 1 | 类型为外部枚举的常量原样写回                   | done        | 无   |

### 切片 1 — 为常量生成外部枚举存根

- 范围：在 `AssemblyRewriter` 中读取之后，收集字段、参数和属性上非 null `Constant` 值的类型：按 Cecil 的方式去掉修饰符、`ByRef` 和 `Nullable<T>` 后是作用域为 `AssemblyNameReference` 的值类型 `TypeReference`，按程序集名和完整类型名（含嵌套类型）建索引，以存储值的 CLR 类型作为底层类型。把 `DefaultAssemblyResolver` 换成一个私有子类：先正常解析，仅当对已收集集合中的程序集解析失败时，返回同名同版本、包含这些枚举的存根 `AssemblyDefinition`（基类 `System.Enum`，一个底层类型的 `value__` 字段，嵌套类型挂在其声明类型的存根下）。若同一枚举出现两种不同的存储类型，则以指明该类型的清晰错误使改写失败。为引用程序集中的枚举常量添加夹具选项。在 README“What gets signed”中补一句说明。排除项：见目标与约定。
- 参考：目标与约定；`src/NuGetStrongName.Tool/Signing/AssemblyRewriter.cs`、`tests/NuGetStrongName.Tool.Tests/Fixtures/FixtureAssembly.cs`、`tests/NuGetStrongName.Tool.Tests/ExternalEnumConstantTests.cs`、`README.md`。
- 依赖：无。
- 验收：
    - 给定一个未签名的包内程序集，其参数默认值和字段常量的类型为包外、由供应商签名的 `Dep` 中的 `Dep.Level`（`Int32` 枚举）、嵌套的 `Dep.Outer/Inner`（`Byte` 枚举）和 `Dep.Mode?`（仅在此处使用的可空 `Int16` 枚举），当运行 `sign-package` 时，则成功，每个常量保留原值和存储元素类型，`Dep` 引用保留供应商 token，且 `verify-package --public-key-token` 通过。
    - 给定同一程序集，但 `Dep` 未签名并以 `--map-assembly Dep` 映射，当运行 `sign-package` 时，则 `Dep` 引用获得签名 token，常量不变。
    - 给定来自 nuget.org 的 `Serilog.Sinks.PersistentFile` 4.2.0，当对其签名并校验时，则在每个 TFM 上都通过，并且一个强名称消费者以默认 `restrictedToMinimumLevel` 调用 `WriteTo.PersistentFile(path)`，在 .NET Framework 4.8 和 .NET 10 上都能写出一条日志事件。
    - 给定此改动，当在 Windows 和 Linux 上对两个工具 TFM 运行单元测试套件时，则全部通过。
- 决策：2026-12-01：采用枚举存根，而不是下载依赖包。Cecil 只需要枚举的底层类型，而存储的常量已精确给出，因此输出不依赖依赖解析、版本范围、TFM 选择或网络访问。包内目录中找到的真实程序集仍优先，存根只是回退。测试先写；两个夹具测试在改动前必须以 `Failed to resolve assembly` 失败。审查中发现 Cecil 的 `GetConstantType` 还会展开 `Nullable<T>`，因此 `LogEventLevel? level = ...` 仍会失败；现以同样方式展开，并用一个其枚举不在别处出现的 `Mode?` 参数覆盖，展开前该用例以 `Failed to resolve Dep.Mode` 失败。存储类型冲突检查在收集常量时执行，即使真实程序集能够解析也会触发，因为这种元数据无论如何都无效。测试放在新的 `ExternalEnumConstantTests.cs` 中（与 `EmbeddedAssemblyTests.cs` 相同的做法），而不是 `SignPackageTests.cs`。
- 验证（2026-12-01，Windows 11 Enterprise 10.0.26300 x64，SDK 11.0.100，运行时 10.0.15 和 11.0.0，.NET Framework 4.8.10008.0）：改动前两个 `ExternalEnumConstantTests` 均以 `Failed to resolve assembly: 'Dep, ...'` 失败。改动后 `dotnet test tests/NuGetStrongName.Tool.Tests -c Release` 在 net10.0 和 net11.0 上均为 87 通过、0 失败、0 跳过（原有 85 个加新增 2 个）。用两个工具构建分别执行 `sign-package --package-id Serilog.Sinks.PersistentFile --version 4.2.0 --key-file Key/NuGetStrongName.snk --output-version 4.2.0-signed`，结果为 `signed`，`lib/net472`、`lib/net8.0` 和 `lib/netstandard2.0` 均为 `signed`；唯一的警告是移除了 `.signature.p7s`。对输出执行 `verify-package --public-key-token 43203feb910a45dc` 结果为 `verified`，无警告。一个强名称控制台应用（密钥 `Key/NuGetStrongName.snk`，从该 feed 引用 `PackageReference Serilog.Sinks.PersistentFile 4.2.0-signed`，独立的 `RestorePackagesPath`，目标 `net48` 和 `net10.0`）以默认 `restrictedToMinimumLevel` 调用 `WriteTo.PersistentFile(path)`，读回其 `[INF]` 事件，并在 .NET Framework 4.8.10008.0 和 .NET 10.0.15 上报告 sink 的 token 为 `43203feb910a45dc`。以上检查在 `Nullable<T>` 修复后重新运行。审查修改（重命名 `CreateStub` 的参数和局部变量、用插值替代拼接、把行宽控制在 120 字符以内、使用 target-typed `new`）之后，重新运行单元测试：net10.0 和 net11.0 上均为 87 通过。Linux：未运行；本次会话无法访问 Linux 主机。Diff 审查（由作者进行，非独立审查）：4 个代码与文档文件（`AssemblyRewriter.cs`、`FixtureAssembly.cs`、新增的 `ExternalEnumConstantTests.cs`、`README.md`），321 行新增、6 行删除，其中包括把 `AssemblyRewriter.cs` 和 `FixtureAssembly.cs` 中各两处原有的文档注释重新换行到 120 字符以内；CLI 选项、报告字段、退出码和包身份均无变化。 Linux（2026-12-02，用户的远程 Ubuntu 22.04 x64 主机，经 SSH，SDK 11.0.100，工具版本 0.3.1，基于 `f60443d` 加版本号提升；受跟踪的文件用 `tar` 复制到 `/root/nsn-compat/repo-031`）：`dotnet test tests/NuGetStrongName.Tool.Tests -c Release` 在 net10.0 和 net11.0 上均为 88 个通过、0 个失败、1 个跳过（`Verifier_matches_sn_exe_on_windows`，仅限 Windows）；只运行 `ExternalEnumConstant` 的筛选运行中，两个测试在两个目标框架上都通过。
- 恢复：无。
- 遗留：无。此修复随工具版本 0.3.1 发布。

## 完成证据

2026-12-01：切片 1 已在 Windows 上实现并验证（见切片 1 的验证）。经用户授权，在 Linux 验收尚未完成时提交了实现、测试、README 和两份计划译本，因此切片保持 `in progress`。每个切片在状态改为 `done` 之前，必须在两种译本中记录实际检查、审查发现、不可用的前提条件和剩余工作。 2026-12-02：Linux 验收在两个工具目标框架上通过（见切片 1 的验证）；所有验收项均已满足，因此切片 1 和本计划为 `done`，在发布 0.3.1 时完成收尾。
