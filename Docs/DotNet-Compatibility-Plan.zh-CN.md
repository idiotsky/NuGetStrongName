# .NET 兼容性 — 实施计划

本文是[英文计划](DotNet-Compatibility-Plan.md)的简体中文翻译，英文版本为权威版本；两份文档须同步维护。

Status: done
Slice tag: `compat`
Delivery: 每个阶段须通过验收并记录差异审查结果。未经用户明确授权，不提交或发布。已验证的修改可以不经提交交付；只暂存属于本次工作的明确路径。

## 目标与约定

本文定义本次对话提出的兼容性扩展，扩展[原计划](NuGetStrongName-Plan.md)最初的 `net11.0` 要求；现有签名、验证、安全和分发约定继续适用。

- 发布一个面向 `net10.0;net11.0`、依赖框架的 .NET 工具包，在 Windows 和 Linux 上可使用任一受支持运行时。保留 `global.json` 中的 .NET 11 构建 SDK；构建与运行要求分开说明。
- 不新增 .NET Framework、.NET Standard、.NET 8/9 或更早版本的工具运行目标。不要求自包含分发或自动跨主版本滚动。
- 独立验证真实编译的 `net462`、`net472`、`net48`、`netstandard2.0`、`netstandard2.1`、`net8.0`、`net10.0`、`net11.0` 输入程序集。这是代表性测试范围，不是完整白名单，也不保证所有二进制格式可处理。
- 处理 `net8.0` 输入不要求工具运行于 .NET 8。现有混合模式、ReadyToRun 和 PDB 限制继续保留。
- 保持 CLI 参数、JSON 报告、退出码、包标识和工具自身强名称标识。

使用共享 continue-plan 技能，每次继续一个阶段或其未完成收尾。本次请求只授权编写计划。

## 前置检查结果

2026-11-26 检查，分支为 `main`：

- 工具和测试项目目前均为 `net11.0`，SDK 固定为 `11.0.100`。
- 依赖集中固定版本。修改前检查实际目标资产；保留显式的密码学依赖漏洞缓解措施。
- 现有 `FixtureAssembly` 使用 Cecil 生成程序集。仅使用 TFM 目录名称不能证明编译器和运行时兼容性。
- README 记录 Windows/Linux、.NET 11 安装、本地 Release 检查和 GitHub Release 打包。当前不存在 `.github/workflows`；新增托管 CI 不在范围内。
- `src/NuGetStrongName.Tool/StringExtensions.cs` 已有用户暂存修改，须保留，实施开始时重新检查现状。
- 本次计划编写未运行构建、测试、打包或兼容性验收。

## 阶段

| # | 结果                                  | Status      | 依赖 |
|---|---------------------------------------|-------------|------|
| 1 | 工具及测试在 .NET 10 和 11 上构建运行 | done        | 无   |
| 2 | 真实编译输入通过兼容性矩阵            | done        | 1    |
| 3 | 工具包通过隔离安装及发布验收          | done        | 1, 2 |

### Slice 1 — 双运行时目标

- 范围：工具及测试项目改为多目标；只修复已证实的 .NET 10 API/依赖不兼容。保留共享源码及 SDK 固定版本，除非证据要求另行记录决策。更新开发构建和测试说明。
- 引用：目标与约定；`src/NuGetStrongName.Tool/NuGetStrongName.Tool.csproj`、`tests/NuGetStrongName.Tool.Tests/NuGetStrongName.Tool.Tests.csproj`、`Directory.Packages.props`、`Directory.Build.props`、`global.json`。
- 依赖：无。
- 验收：Given 固定 SDK 和 .NET 10/11 运行时，When 在 Windows/Linux 分别对每个 TFM 运行 Release 测试，Then 均通过，且 CLI 约定和工具签名标识不变。
- 验证：`dotnet --info`；`dotnet --list-runtimes`；`dotnet test NuGetStrongName.slnx -c Release -f net10.0`；再以 `-f net11.0` 执行。检查还原兼容性警告及两个工具程序集的公钥令牌，记录操作系统、SDK/运行时版本和结果。
- 决策：除非不兼容，否则保留依赖版本；不能为通过还原而删除安全版本固定。安装 SDK 是前提，不是运行时可用的证据。2026-11-30：所有版本固定均保留；全部固定包均可为 `net10.0` 还原，无兼容性警告。唯一的 .NET 10 不兼容是 `TextWriter.WriteLineAsync(string, CancellationToken)`，该重载仅存在于 .NET 11；`CliApp` 中六处调用改为传入 `string.AsMemory()`，使用两个版本都有的 `ReadOnlyMemory<char>` 重载，输出和取消行为不变。SDK 固定版本和共享源码不变。
- 验证（2026-11-30，Windows 11 Enterprise 10.0.26300 x64，SDK 11.0.100，运行时 10.0.15 和 11.0.0）：`dotnet build NuGetStrongName.slnx -c Release` 两个 TFM 均为 0 警告、0 错误。`dotnet test NuGetStrongName.slnx -c Release -f net10.0` 82 通过、0 失败、0 跳过（`.NETCoreApp,Version=v10.0`，`sn.exe` 对照测试已运行）；`-f net11.0` 82 通过、0 失败、0 跳过。两个 `bin/Release/<tfm>/NuGetStrongName.Tool.dll` 版本均为 0.1.0.0，公钥令牌均为 `43203feb910a45dc`。主机跟踪显示 net10.0 构建选用 `Microsoft.NETCore.App 10.0.15`，net11.0 选用 `11.0.0`；两者 `--version` 均输出 `0.1.0`（退出码 0），无输入的 `verify-package` 退出码为 2。差异审查（由作者完成，非独立审查）：两处 `TargetFrameworks`、六处 `AsMemory()` 调用及 README 构建命令；CLI、报告、退出码和签名均无变化。本机无 Linux 环境（只有 `docker-desktop` WSL 发行版），因此 Linux 在用户的远程主机上运行。
- 验证（2026-11-30，Linux：用户的远程 Ubuntu 22.04.4 x64 主机，经 SSH 访问，内核 5.15.0-119；SDK 11.0.100 和运行时 10.0.15 通过 `dotnet-install.sh` 私有安装在 `/root/nsn-compat`，其 `dotnet --list-runtimes` 只列出 `Microsoft.NETCore.App` 10.0.15 和 11.0.0；含本阶段修改的工作树以受跟踪文件包的形式复制）：`dotnet build NuGetStrongName.slnx -c Release` 0 警告、0 错误。`dotnet test NuGetStrongName.slnx -c Release -f net10.0 --no-build` 共 82 个，81 通过、0 失败、1 跳过（`Verifier_matches_sn_exe_on_windows`，仅限 Windows）；`-f net11.0` 结果相同。主机跟踪显示 net10.0 选用 `Microsoft.NETCore.App 10.0.15`，net11.0 选用 `11.0.0`；两者 `--version` 均输出 `0.1.0`（退出码 0），无输入的 `verify-package` 退出码为 2。公钥令牌只在 Windows 构建上检查；Linux 构建使用同一个受跟踪的密钥文件。
- 继续：无。
- 后续：安装行为在阶段 3 验收。

### Slice 2 — 编译程序集兼容性

- 范围：为上述八种输入目标新增小型、可复现、真实编译的测试包及消费者检查。使用含跨程序集可执行调用的一对程序集，以验证引用修复。适用时通过引用程序集包编译 .NET Framework 目标。现有生成式夹具继续承担专项单元测试。
- 引用：目标与约定、现有测试夹具、原计划验收要求。
- 依赖：1。
- 验收：Given 未签名测试包，When 在任一工具运行时上签名和验证，Then 所有目标组签名有效、内部引用已修复、程序集版本不变、无关包内容保留。强名称消费者引用结果包编译成功，并将 CS8002 视为错误。
- 执行矩阵：Framework 消费者在 Windows 的兼容已安装 .NET Framework 上运行；记录 net462/net472 在较新原位升级运行时执行，不等于验证原始运行时。现代 .NET 消费者在 Windows/Linux 使用匹配运行时。netstandard2.0 由 net48 和 net10.0 消费者验证，netstandard2.1 由 net10.0 验证；.NET Standard 不独立运行。安装 .NET 8 仅为运行 net8.0 消费者的测试前提。
- 验证：在两个操作系统、两个工具 TFM 下处理全部八种输入。Windows 使用 `sn -vf` 独立检查重写的实现程序集，并执行真实消费者调用。记录准确命令和版本；将 Cecil 生成的 DLL 放入某个 TFM 目录不能满足本阶段。生成的密钥、包和构建产物不得进入版本控制。
- 决策：不将所有边界用例乘以所有 TFM；保留专项单元测试，以本矩阵验证编译器和消费者互操作。不宣称新增 AOT、裁剪或其他二进制格式支持。2026-11-30：测试驱动程序是基于文件的 C# 应用 `tests/Compatibility/run.cs`，Windows 和 Linux 只需 SDK 即可运行同一命令；它不属于 `NuGetStrongName.slnx`，单元测试及其计数不变。`tests/Compatibility/Directory.Build.props` 和空的 `Directory.Packages.props` 使夹具不使用仓库构建密钥和集中版本锁定。测试包 `Compat.Fixture` 1.2.3 由 `Compat.Api` 打包，并在其旁附带 `Compat.Core`；`Api` 调用 `Core` 的一个 public 成员和一个 `internal` 成员（`InternalsVisibleTo("Compat.Api")`），因此一次运行同时验证修复后的 `AssemblyRef` 和重写后的友元公钥；`docs/fixture-notes.txt` 是无关内容。消费者直接引用解压后签名包的 `lib/<tfm>/`（同一个消费者项目，通过 `-p:ConsumerTfm` 和 `-p:FixtureLibDir` 指定），因为 NuGet 资产选择永远不会把 `netstandard` 资产交给 net48 或 net10.0 消费者；测试包没有依赖项，nuspec 还原在此不增加覆盖。每个消费者在运行时检查两个程序集及 `Api`→`Core` 引用都带有包令牌，并检查所加载资产的 `TargetFrameworkAttribute` 符合预期。Roslyn 只对 .NET Framework 消费者报告 CS8002（强名称 net10.0 消费者引用未签名 DLL 时不报告），因此以引用未签名输入的 net48 消费者作为反向对照，它必须因 CS8002 失败；现代消费者依靠运行时令牌检查。密钥每次运行时生成；所有生成内容写入 git 忽略的 `artifacts/compat/`。`CheckEolTargetFramework=false` 屏蔽夹具和消费者的 .NET 8 停止支持警告。`tests/Compatibility/Compatibility.slnx` 包含 `Compat.Core`、`Compat.Api` 和 `Consumer`，便于在 IDE 中浏览和编辑，并将 `run.cs` 和两个 props 文件列为解决方案项（不是项目，构建时忽略）；`run.cs` 不使用该解决方案，仍通过 `dotnet run` 运行。`Consumer.csproj` 按 `ConsumerTfm` 分为两种模式：提供该属性时（驱动模式）即上文所述的强名称消费者；未提供时（IDE 模式）为未签名的 net10.0 构建，以项目引用指向夹具，不验证任何内容，且不带参数运行会失败。两者均在首次 Linux 运行之后添加，随后已重新检查（见下方 2026-11-30 重新检查）。
- 验证（2026-11-30，Windows 11 Enterprise 10.0.26300 x64，SDK 11.0.100，运行时 8.0.34、10.0.15 和 11.0.0，.NET Framework 4.8.1（release 533320），`sn.exe` 来自 `NETFX 4.8 Tools`）：`dotnet run tests/Compatibility/run.cs` 退出码 0，输出 `COMPAT OK (net10.0, net11.0; Framework consumers run)`，196 项检查通过、0 项失败。每个工具 TFM（`dotnet src/NuGetStrongName.Tool/bin/Release/<tfm>/NuGetStrongName.Tool.dll`，runtimeconfig 为 `Microsoft.NETCore.App` 10.0.0 / 11.0.0）：`sign-package` 为 `signed`，`verify-package --public-key-token` 为 `verified`；21 个条目全部保留，`_rels/.rels`、`[Content_Types].xml` 和 `docs/fixture-notes.txt` 逐字节相同；全部 16 个程序集（8 个 TFM × 2）输入均未签名，输出带有包令牌和强名称已签名标志，版本保持 1.2.3.0，`Compat.Api` 以包令牌引用 `Compat.Core` 1.2.3.0，且 `sn -q -vf` 通过；全部 9 个消费者在 CS8002 视为错误时构建成功并输出 `CONSUMER OK`（运行时：net462、net472、net48 及基于 `netstandard2.0` 的 net48 为 Framework 4.0.30319.42000；8.0.34；基于 `netstandard2.0`、`netstandard2.1` 和 `net10.0` 的 net10.0 为 10.0.15；11.0.0）。net462 和 net472 消费者运行在原位升级的 .NET Framework 4.8.1 上，而非原始 4.6.2/4.7.2 运行时。net48 反向对照按要求因 CS8002 失败。`dotnet test NuGetStrongName.slnx -c Release` 在 net10.0 和 net11.0 上仍为 82/82 通过。差异审查（由作者完成，非独立审查）：只新增 `tests/Compatibility/` 下的文件；工具源码、CLI、报告、退出码和签名均无变化。
- 验证（2026-11-30，Linux：用户的远程 Ubuntu 22.04.4 x64 主机，经 SSH 访问，内核 5.15.0-119；SDK 11.0.100 及运行时 8.0.34、10.0.15 和 11.0.0 通过 `dotnet-install.sh` 私有安装在 `/root/nsn-compat`，`DOTNET_ROOT`、`PATH`、`NUGET_PACKAGES` 和 `DOTNET_MULTILEVEL_LOOKUP=0` 均指向该处；工作树中受跟踪及已暂存的文件以 tar 包复制）：`dotnet run tests/Compatibility/run.cs` 退出码 0，输出 `COMPAT OK (net10.0, net11.0; Framework consumers compiled only)`，155 项检查通过、0 项失败。两个工具 TFM 均签名（`signed`）并验证（`verified`）测试包；21 个条目全部保留，三个非程序集条目逐字节相同；全部 16 个程序集带有包令牌和强名称已签名标志，版本为 1.2.3.0，`Compat.Core` 引用已修复。全部 9 个消费者在 CS8002 视为错误时构建成功（Framework 消费者使用引用程序集包）；每个工具 TFM 下 5 个现代消费者分别在 8.0.34、10.0.15（×3）和 11.0.0 上输出 `CONSUMER OK`；4 个 Framework 消费者按执行矩阵只编译不运行。net48 反向对照因 CS8002 失败。比 Windows 少的 41 项检查正好是仅限 Windows 的 32 项 `sn -vf` 检查、`sn.exe` 查找和 8 次 Framework 消费者运行。
- 验证（2026-11-30 重新检查，新增 `Compatibility.slnx`、双模式 `Consumer.csproj` 及 `Compat.Consumer` 命名空间（用于 `Consumer/Program.cs` 和消费者的 `RootNamespace`）之后，Windows 和 Linux 环境同上）：`dotnet build tests/Compatibility/Compatibility.slnx -c Release` 在两个平台上均为 0 警告、0 错误。`dotnet run tests/Compatibility/run.cs` 在两个平台上退出码均为 0：Windows 输出 `COMPAT OK (net10.0, net11.0; Framework consumers run)`，196 项检查通过；Linux 输出 `COMPAT OK (net10.0, net11.0; Framework consumers compiled only)`，155 项通过，8 次 Framework 运行跳过；两者均 0 项失败。之后新增的解决方案项不改变任何构建输入；随后 `dotnet build tests/Compatibility/Compatibility.slnx -c Release` 在 Windows 上仍为 0 警告、0 错误，未因此重跑测试驱动程序。
- 继续：无。
- 后续：阶段 3 复用本测试包验证已安装工具。

### Slice 3 — 安装与文档验收

- 范围：打包单个多目标工具 nupkg，验证隔离安装和运行时选择，更新 README 要求、已测试输入目标、构建命令和发布清单。仅当现有消费者技能/说明含旧运行时要求时才同步更新。
- 引用：目标与约定、README 安装及发布章节、原有 QuickBooks 回归要求。
- 依赖：1、2。
- 验收：Given Windows/Linux 隔离 SDK/运行时环境，When 用 .NET 10 SDK 且仅有 .NET 10 运行时，或用 .NET 11 SDK 且仅有 .NET 11 运行时安装同一个包，Then 安装、`--help`、`--version`、签名及验证均成功。另检查同时安装两个运行时的环境，记录实际选用的 TFM/运行时。判断隔离时计入 SDK 自带运行时。
- 验证：以 `dotnet pack src/NuGetStrongName.Tool/NuGetStrongName.Tool.csproj -c Release -o artifacts` 打包；检查 `tools/net10.0/any`、`tools/net11.0/any` 内容及工具配置。在仓库外使用临时 `--tool-path`、本地源和准确打包版本安装，避免 `global.json` 干扰。使用干净容器/虚拟机或隔离 SDK 根目录；仅在双运行时机器上传入 `--framework` 不能证明隔离。通过安装后的命令运行阶段 2 测试包，并在两个系统、两个工具运行时上重复原有 QuickBooks 验收。验证包中没有私钥、工具标识稳定、现有包内容检查通过。
- 决策：验收不发布版本、标签或包。如果 SDK/包 TFM 选择失败，记录实际行为并明确调整设计，不能静默改成要求跨主版本滚动。2026-11-30：TFM 选择符合设计，无需调整。隔离使用 Microsoft `dotnet-install` 脚本创建的私有 SDK 根目录（经用户批准），而非容器：本工作站无法运行 Docker，且这样安装的根目录只含自身的 SDK 和运行时。每次运行将 `DOTNET_ROOT` 设为该根目录，设置 `DOTNET_MULTILEVEL_LOOKUP=0`、私有 `NUGET_PACKAGES` 和 `DOTNET_CLI_HOME`，并直接调用该根目录的 `dotnet`；主机跟踪证明实际选用的框架目录。安装后的工具使用测试工具的签名密钥处理阶段 2 测试包，并逐条目与测试工具输出比较；后者的程序集已通过 `sn -vf` 和消费者检查，条目逐字节相同即可沿用这些结果，无需重复。QuickBooksApi 输出同样与消费者验收所用的 Windows 参考清单比较。脚本（`accept.sh`、`entries.cs`）留在 git 忽略的 `artifacts/slice3/`。本仓库中没有消费者技能或说明文件写有旧要求；只修改了 README。
- 验证（2026-11-30，两个系统）：`dotnet pack src/NuGetStrongName.Tool/NuGetStrongName.Tool.csproj -c Release -o artifacts/slice3/feed` 生成一个 `NuGetStrongName.Tool.0.1.0.nupkg`（SHA-256 `85717a8d…`；同一文件复制到 Linux）。包内有 `tools/net10.0/any` 和 `tools/net11.0/any`，`DotnetToolSettings.xml` 相同（命令 `nuget-strongname`，runner `dotnet`），runtimeconfig 分别要求 `Microsoft.NETCore.App` 10.0.0 和 11.0.0，两个 `NuGetStrongName.Tool.dll` 均为 0.1.0.0、令牌 `43203feb910a45dc`；未打包 `.snk` 或 `.pfx`。每个环境中，`accept.sh` 在仓库外的工作目录用 `dotnet tool install --tool-path <work>/tools NuGetStrongName.Tool --version 0.1.0 --add-source <feed>` 安装，然后检查 `--help`（退出码 0）、`--version`（`0.1.0`）、主机跟踪、`Compat.Fixture.1.2.3.nupkg` 的 `sign-package`（`signed`）和 `verify-package --public-key-token fa4ae87f8f9d4f2b`（`verified`），以及从 nuget.org 下载的 `sign-package --package-id IppDotNetSdkForQuickBooksApiV3 --version 14.7.1.6`（`signed`）和 `verify-package --public-key-token 887f7ba4a4ba02b9`（`verified`）。所有环境均通过；测试包输出的 21 个条目与 Windows 测试工具输出逐字节相同，QuickBooksApi 输出的全部 149 个条目和每个报告字段与参考清单一致（`COMPARE OK`，0 个条目不同）。
- 验证（2026-11-30，Windows 11 Enterprise 10.0.26300 x64）：仅 SDK 10（根目录含 SDK 10.0.404 和运行时 10.0.15）：安装 `tools/net10.0`，在该根目录的 10.0.15 上运行。仅 SDK 11（SDK 11.0.100、运行时 11.0.0）：`tools/net11.0`，在该根目录的 11.0.0 上运行。两者都有（系统安装：选用 SDK 11.0.100，运行时 2.1 至 11.0.0，含 10.0.15）：`tools/net11.0`，在 11.0.0 上运行。在 HEAD `979bb4b` 上 `dotnet run tests/Compatibility/run.cs`：`COMPAT OK`，196 项检查通过，0 项失败。
- 验证（2026-11-30，Linux：用户的远程 Ubuntu 22.04.4 x64 主机，经 SSH，内核 5.15.0-119；根目录位于 `/root/nsn-compat-iso`）：仅 SDK 10（SDK 10.0.404、运行时 10.0.15）：`tools/net10.0`，在该根目录的 10.0.15 上运行。仅 SDK 11（SDK 11.0.100、运行时 11.0.0）：`tools/net11.0`，在 11.0.0 上运行。两者都有（`/root/nsn-compat/dotnet`：SDK 11.0.100，运行时 8.0.34、10.0.15、11.0.0）：`tools/net11.0`，在 11.0.0 上运行。三个环境的测试包和 QuickBooksApi 输出与 Windows 参考逐字节一致，因此 Windows 上的 `sn -vf` 和消费者结果同样适用。在 HEAD `979bb4b` 的 `git archive` 上 `dotnet run tests/Compatibility/run.cs`：`COMPAT OK`，155 项检查通过，0 项失败（Framework 消费者仅编译）。未检查：SDK 主版本与所有已安装运行时都不同的环境（例如 .NET 11 SDK 仅配 .NET 10 运行时），约定不要求此项；源代码未改，未重新运行 `dotnet test`。差异审查（由作者完成，非独立审查）：只改 README，即要求和 TFM 选择、已测试输入目标章节、测试工具命令和发布清单；没有源代码、CLI、报告、退出码或签名变更。
- 继续：无。
- 后续：未来运行时目标和托管 CI 须另定范围。文档列出测试目标，不暗示其他输入会自动遭到拒绝。

## 完成证据

2026-11-30：阶段 1 已实施并在 Windows 和 Linux 上验证（见阶段 1 验证），经用户明确授权提交。下一步：阶段 2。同日稍后：阶段 2 已实施并在 Windows 和 Linux 上验证（见阶段 2 验证）；按交付规则未经提交交付。下一步：阶段 3。同日稍后：阶段 3 已在 Windows 和 Linux 上验证（见阶段 3 验证），并更新 README；按交付规则未经提交交付。所有阶段均已完成。每个阶段改为 `done` 前，须在两份文档中记录实际检查、审查结果、缺失前提和剩余工作。
