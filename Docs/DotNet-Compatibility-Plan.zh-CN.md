# .NET 兼容性 — 实施计划

本文是[英文计划](DotNet-Compatibility-Plan.md)的简体中文翻译，英文版本为权威版本；两份文档须同步维护。

Status: in progress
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
| 2 | 真实编译输入通过兼容性矩阵            | pending     | 1    |
| 3 | 工具包通过隔离安装及发布验收          | pending     | 1, 2 |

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
- 决策：不将所有边界用例乘以所有 TFM；保留专项单元测试，以本矩阵验证编译器和消费者互操作。不宣称新增 AOT、裁剪或其他二进制格式支持。
- 继续：检查现有测试支持代码，选择最小可复现的夹具构建/运行方式，再在此记录具体命令。
- 后续：阶段 3 复用本测试包验证已安装工具。

### Slice 3 — 安装与文档验收

- 范围：打包单个多目标工具 nupkg，验证隔离安装和运行时选择，更新 README 要求、已测试输入目标、构建命令和发布清单。仅当现有消费者技能/说明含旧运行时要求时才同步更新。
- 引用：目标与约定、README 安装及发布章节、原有 QuickBooks 回归要求。
- 依赖：1、2。
- 验收：Given Windows/Linux 隔离 SDK/运行时环境，When 用 .NET 10 SDK 且仅有 .NET 10 运行时，或用 .NET 11 SDK 且仅有 .NET 11 运行时安装同一个包，Then 安装、`--help`、`--version`、签名及验证均成功。另检查同时安装两个运行时的环境，记录实际选用的 TFM/运行时。判断隔离时计入 SDK 自带运行时。
- 验证：以 `dotnet pack src/NuGetStrongName.Tool/NuGetStrongName.Tool.csproj -c Release -o artifacts` 打包；检查 `tools/net10.0/any`、`tools/net11.0/any` 内容及工具配置。在仓库外使用临时 `--tool-path`、本地源和准确打包版本安装，避免 `global.json` 干扰。使用干净容器/虚拟机或隔离 SDK 根目录；仅在双运行时机器上传入 `--framework` 不能证明隔离。通过安装后的命令运行阶段 2 测试包，并在两个系统、两个工具运行时上重复原有 QuickBooks 验收。验证包中没有私钥、工具标识稳定、现有包内容检查通过。
- 决策：验收不发布版本、标签或包。如果 SDK/包 TFM 选择失败，记录实际行为并明确调整设计，不能静默改成要求跨主版本滚动。
- 继续：先完成阶段 1/2，准备隔离环境，再记录准确安装及验收命令/结果，审查最终差异。
- 后续：未来运行时目标和托管 CI 须另定范围。文档列出测试目标，不暗示其他输入会自动遭到拒绝。

## 完成证据

2026-11-30：阶段 1 已实施并在 Windows 和 Linux 上验证（见阶段 1 验证），经用户明确授权提交。下一步：阶段 2。每个阶段改为 `done` 前，须在两份文档中记录实际检查、审查结果、缺失前提和剩余工作。
