# 嵌入程序集签名 — 实施计划

本文是[英文计划](Embedded-Assembly-Signing-Plan.md)的简体中文翻译，英文版本为权威版本；两份文档须同步维护。

Status: done
Slice tag: `embedded`
Delivery: 每个阶段须通过验收并记录差异审查结果。未经用户明确授权，不提交或发布。已验证的修改可以不经提交交付；只暂存属于本次工作的明确路径。

## 目标与约定

本文定义本次对话提出的嵌入程序集扩展，扩展[原计划](NuGetStrongName-Plan.md)的签名与验证约定；现有签名、验证、安全、平台和分发约定继续适用，包括 Windows 和 Linux 验收。英文计划为权威版本；须在同一次修改中同步维护中文翻译。

- 动机：`NAudio.Lame` 2.1.0（最新版）只带一个未签名的 `lib/netstandard2.0/NAudio.Lame.dll`，它引用 `LameDLLWrap` 2.0.0.0。该程序集不是包条目：x86 和 x64 两份副本以清单资源 `NAudio.Lame.x86.LameDLLWrap.dll` 和 `NAudio.Lame.x64.LameDLLWrap.dll` 嵌入在 `NAudio.Lame.dll` 中，运行时加载。本次修改之前，`sign-package` 因无法解析该引用而失败；加上 `--map-assembly LameDLLWrap` 后生成的包能在 .NET 10 上运行，但在 .NET Framework 4.8 上报 "A strongly-named assembly is required (0x80131044)"，因为嵌入的副本仍未签名。
- 包内程序集（宿主）的嵌入清单资源如果是托管程序集，且宿主有同名的 `AssemblyRef`，就是嵌入程序集。.NET Framework 正是按强名称绑定这个引用。宿主未引用的嵌入程序集只会从字节加载，因此逐字节保持不变；已经强名称签名的包行为不变。
- 嵌入程序集属于宿主所在的资产组，在报告中记为 `<宿主文件>!<资源名>`，并遵循所有现有规划规则：未签名的用包密钥签名，已强名称签名的保留，混合模式或 ReadyToRun 的失败，引用无需 `--map-assembly` 即可解析到它们。
- 对嵌入程序集签名会重写其宿主，宿主以相同的资源名和属性嵌入签名后的字节；保留供应商 token 的宿主只能用该供应商的密钥重写。无法签名的嵌入程序集会使其宿主失败。
- `verify-package` 和签名后的验证像检查其他资产一样检查嵌入程序集。
- 不在范围内：压缩资源（例如 Costura 的 `.dll.compressed`），不会被识别为程序集；嵌入程序集内再嵌入的程序集（只检查一层）；宿主不经静态引用加载的嵌入程序集。不改变任何 CLI 选项、报告字段、退出码或包标识。

使用共享的 continue-plan skill，每次只继续一个阶段或其未完成的收尾。

## 预检结果

2026-11-30 检查，分支 `main`，提交 `965a02b`（工具版本 0.2.0）：

- `PackageVerifier.CollectAssets` 只从 `lib/`、`ref/` 和 `runtimes/*/lib/` 下的包条目收集资产；从未检查清单资源。
- `AssemblyRewriter` 已经用 Mono.Cecil 读写整个模块，替换资源内容无需新增依赖。
- `NAudio.Core` 2.1.0 是 `NAudio.Lame` 2.1.0 的唯一依赖，已经强名称签名（token `e279aa5131008a41`）。
- 两份嵌入的 `LameDLLWrap` 副本都是纯 IL（x86 那份还带 `Requires32Bit`），未签名，只引用 `netstandard`。
- 在修改工具之前，已用手工方式验证了思路：通过临时包签名提取出的副本，用 Cecil 脚本重新嵌入，再用 `--map-assembly LameDLLWrap` 签名宿主；结果在 .NET Framework 4.8 x64、x86 和 .NET 10 上都能运行。
## 阶段

| # | 结果                                                                     | Status      | 依赖       |
|---|--------------------------------------------------------------------------|-------------|------------|
| 1 | 被引用的嵌入程序集得到签名、重新嵌入并通过验证                           | done        | None       |

### Slice 1 — 签名被引用的嵌入程序集

- 范围：读取嵌入的清单资源（`AssemblyInspector.ReadEmbeddedResources`）；把被引用的嵌入程序集作为带 `Host` 和 `ResourceName` 的资产收集（`PackageVerifier.CollectAssets`，提取到工作区生成的文件名下，从不使用资源名）；嵌入程序集需要签名时让规划器重写其宿主，嵌入程序集失败时让宿主失败（`SigningPlanner`）；先重写嵌入程序集再重写宿主，并用重写后的字节替换宿主资源（`PackageCommands`、`AssemblyRewriter`）；在 README 的 "What gets signed" 中说明该行为。排除项：见目标与约定。
- 参考：目标与约定；`src/NuGetStrongName.Tool/Inspection/AssemblyInspector.cs`、`src/NuGetStrongName.Tool/Processing/PackageVerifier.cs`、`src/NuGetStrongName.Tool/Processing/SigningPlanner.cs`、`src/NuGetStrongName.Tool/Processing/PackageCommands.cs`、`src/NuGetStrongName.Tool/Signing/AssemblyRewriter.cs`、`README.md`。
- 依赖：None。
- 验收：
    - Given 一个未签名的宿主，它引用 `Wrap`，并嵌入两份未签名的 `Wrap` 副本、一个未被引用的程序集和一个文本资源，When 不带 `--map-assembly` 运行 `sign-package`，Then 宿主和两份副本都有带包 token 的有效签名，宿主的 `Wrap` 引用带有该 token，报告把每份副本列为 `signed`，其他资源逐字节相同，且 `verify-package --public-key-token` 通过。
    - Given 一个供应商签名的宿主，它引用的嵌入程序集未签名，When 运行 `verify-package`，Then 它失败并指出 `<宿主>!<资源>` 未强名称签名，且不提及未被引用的嵌入程序集。
    - Given 一个强名称宿主，其嵌入程序集都未被引用，When 不带密钥运行 `sign-package`，Then 状态为 `already-strong-named`。
    - Given 来自 nuget.org 的 `NAudio.Lame` 2.1.0，When 不带 `--map-assembly` 签名，Then 包通过验证，且强名称使用方在 .NET Framework 4.8 x64、x86 和 .NET 10 上用它编码出 MP3。
    - Given 本次修改，When 在 Windows 和 Linux 上分别针对两个工具 TFM 运行单元测试，Then 全部通过。
- 决定：2026-11-30：只处理宿主按名称引用的嵌入程序集，这样只从字节加载嵌入程序集的供应商签名包不会突然被判为有问题，也不会因此需要供应商密钥。条目路径 `<宿主条目>!<资源名>` 让嵌入资产在报告和发现中与包条目区分开。嵌入内容写入以 GUID 命名的文件，因为资源名来自不受信任的包。嵌入资产通过现有查找解析，因此宿主引用无需 `--map-assembly` 即可重写；同名的两份副本最终使用同一个 token，由现有同名规则检查。规划器在现有供应商密钥检查之前把保留的宿主改为 `Resign`，因此供应商密钥规则对宿主照常适用。测试先写：两个功能测试在修改前失败（`Wrap` 引用无法解析；`verify-package` 放过未签名的嵌入副本），第三个作为回归保护本就通过。
- 验证（2026-11-30，Windows 11 Enterprise 10.0.26300 x64，SDK 11.0.100，运行时 10.0.15 和 11.0.0，.NET Framework 4.8）：`dotnet test tests/NuGetStrongName.Tool.Tests` 在 net10.0 和 net11.0 上均为 85 通过、0 失败、0 跳过（原有 82 个加 `EmbeddedAssemblyTests` 中的 3 个）。`dotnet run --project src/NuGetStrongName.Tool -f net10.0 -- sign-package --package-id NAudio.Lame --version 2.1.0 --key-file Key/NuGetStrongName.snk --output <feed> --output-version 2.1.0-signed`：`signed`，宿主和两份嵌入副本均为 `signed`，重写了 `LameDLLWrap, Version=2.0.0.0 -> 43203feb910a45dc`，唯一的警告是移除了 `.signature.p7s`；对输出运行 `verify-package --public-key-token 43203feb910a45dc`：`verified`，无警告。一个强名称控制台程序（密钥 `Key/NuGetStrongName.snk`，从该 feed 引用 `PackageReference NAudio.Lame 2.1.0-signed`，独立的 `RestorePackagesPath`）用 `LameMP3FileWriter` 把一秒 440 Hz 单声道 16 位 PCM 编码为 6271 字节的 MP3，并报告 `NAudio.Lame` 的 token 为 `43203feb910a45dc`；运行环境为以 x64 构建的 .NET Framework 4.8.10008.0、以 x86 构建的同一版本，以及 .NET 10.0.15。Linux（2026-12-01，用户的远程 Ubuntu 22.04.4 x64 主机，通过 SSH，内核 5.15.0-119；SDK 11.0.100 和运行时 8.0.34、10.0.15、11.0.0 位于 `/root/nsn-compat/dotnet`，`DOTNET_ROOT`、`PATH`、`NUGET_PACKAGES` 和 `DOTNET_MULTILEVEL_LOOKUP=0` 指向该处；工作区中已跟踪、已暂存和未被忽略的未跟踪文件打包为 tarball 复制过去）：`dotnet test tests/NuGetStrongName.Tool.Tests -c Release` 在 net10.0 和 net11.0 上均为 84 通过、0 失败、1 跳过；跳过的是仅限 Windows 的 `Verifier_matches_sn_exe_on_windows`。差异审查（作者本人，非独立审查）：8 个文件，新增 261 行、删除 17 行；没有 CLI 选项、报告字段、退出码或包标识的变化。
- 恢复：无；本阶段已完成。
- 后续事项：工具版本仍为 0.2.0；发布此功能需要提升版本号。压缩的嵌入资源和多层嵌入如有真实包需要，须另行立项。

## 完成记录

2026-11-30：Slice 1 已实现并在 Windows 上验证（见 Slice 1 验证）。2026-12-01：Linux 验收在两个工具 TFM 上通过；所有验收项均已满足，经用户授权，实现、测试、README 和两份计划翻译已一并提交，因此本阶段和计划均为 `done`。剩余工作：提升版本号，以及后续事项中列出的范围。每个阶段在状态改为 `done` 之前，必须在两份翻译中记录实际检查、审查结论、不可用的前提条件和剩余工作。
