# NuGetStrongName — 实施计划

本文为[英文权威计划](NuGetStrongName-Plan.md)的中文翻译，两份文档同步维护。

Status: done
Slice tag: `strongname`
Delivery: 按切片完成验收及独立评审，经明确授权提交实现和双语计划；等待提交保持 `in progress`。本次仅迁移计划，不授权实施、提交或发布。

## 目标与继续方式

构建通用、独立的跨平台 NuGet strong-name CLI，并发布可供其他工具使用的固定版本 GitHub Release。使用共享 `continue-plan` 技能，每次继续一个切片或交付收尾；使用 `pending`、`in progress`、`done`，记录实际命令、结果、阻塞和下一步。

## 切片

| # | 结果                              | Status | 依赖 |
|---|-----------------------------------|--------|------|
| 1 | 通用跨平台 .NET CLI、签名及包验证 | done   | 无   |

### Slice 1 — 实现通用跨平台 .NET CLI

范围与分发：

- 在本仓库实现可测试的跨平台 .NET Console 工具，不引用消费方项目或 WPF。直接负责下载、检查、程序集引用改写、签名、重打包及结果报告。
- 使用经检查许可及固定版本的程序集元数据处理库（优先验证 Mono.Cecil），不使用第三方签名 CLI，也不自行实现 PE/CLI 解析或密码算法。先验证现代 IL、引用程序集及两平台签名/验证能力。
- 以 `PackAsTool` 构建固定版本 .NET tool `.nupkg`，命令名 `nuget-strongname`，包 ID `NuGetStrongName.Tool`。初版目标为 `net11.0`，明确记录 .NET 11 运行时及工具安装所需 SDK；跨平台不代表无需 .NET 环境。不引入多 RID 自包含发布或双重分发方案。
- 提供 `sign-package`、`verify-package`、`--help`、`--version`。签名输入为互斥的 `--package-id` 加 `--version`，或 `--input` 本地包；另有显式 `--key-file`、`--output` 和依赖映射参数。包版本参数属于子命令，顶层 `--version` 表示工具版本。已强命名检查完成前不要求密钥和输出参数，需要签名而缺少参数时明确失败，不弹交互提示；由调用方询问用户。
- 从目标仓库上下文解析有效 NuGet 配置、源映射及认证；允许显式传入仓库根目录/配置位置，不要求特定目录布局。密钥及输出目录来自调用方参数，工具不内置消费仓库的专用路径。
- 明确支持 Windows 和 Linux，不引用 WPF、WinForms、注册表，不依赖 Windows 专用 sn.exe/ildasm.exe/ilasm.exe 或 PowerShell。路径使用平台 API，覆盖空格和大小写敏感性；前置条件缺失时明确诊断。
- CLI 源码、NUnit 测试及发布说明由本仓库维护；消费仓库仅使用固定发布版本，不添加跨仓库源码引用。
- 工具自身启用真实 strong-name 签名，使用本仓库独立的 `Key/NuGetStrongName.snk`，不复用消费仓库的密钥。该 2048 位密钥已生成、导入验证并提交；后续项目加入 SignAssembly 和相对仓库根解析的 AssemblyOriginatorKeyFile。所有自有程序集包括测试按共享配置签名；验证发布程序集及其公钥令牌，重新构建后身份保持一致。此工具构建密钥不作为处理第三方包的默认密钥，也不包含在任何发布产物中。
- 目标是在 GitHub 维护并发布工具：固定工具版本，记录可复现构建/pack 命令，准备 GitHub Release 的 .NET tool `.nupkg`、SHA-256 清单及使用说明。标签使用 `v<version>`，资产名固定为 `NuGetStrongName.Tool.<version>.nupkg`，便于调用方按 URL 下载固定版本并校验 SHA-256；已发布的 Release 不替换资产。完成本地和双平台验收后再按用户授权提交、推送、创建标签及 Release。NuGet.org 发布不在当前范围。不得将密钥、凭据或输入包包含在发布产物中。

必须保留的行为：

- 检查相关托管编译/运行程序集和引用身份；已满足强命名且无需改写时，退出码 0、JSON `status: already-strong-named`、原包 ID/版本、`outputPath: null`。不读取私钥、不要求签名工具、不创建输出。不能将 NuGet 包签名或仅有令牌等同于有效 strong name；考虑引用程序集签名约定。
- 将每组兼容 TFM/RID 资产内相互引用的 DLL 作为一个集合，先建立精确的程序集身份映射，再改写所有受影响 AssemblyRef 并用匹配密钥签名；不只逐个签名或按名称前缀猜测，不跨 TFM 混合相同名称的 DLL。支持跨包显式依赖映射，必要时处理 InternalsVisibleTo；不自动递归重签全部第三方依赖。
- 签名覆盖包内所有托管程序集：`lib/`、`ref/`、`runtimes/*/lib/` 下的每个 TFM/RID 都要处理，不能只处理当前平台或最新 TFM。所有 TFM 使用同一密钥，同名程序集签名后的公钥令牌一致，程序集版本不变。`already-strong-named` 按全部 TFM 判断：任一 TFM 未签名即需处理未签名部分，并保留已有的有效签名。JSON 报告按 TFM/RID 列出逐程序集结果。
- QuickBooksApi（`IppDotNetSdkForQuickBooksApiV3`）作为必需真实回归案例：其多个未签名且相互引用的 DLL 必须一起处理，包括传递引用；若实际存在环，也必须正确处理。仅签名 DLL 而留下旧的空令牌引用不算成功。
- 保留有效原厂签名；若改写已签名程序集需要无法取得的匹配私钥，明确失败，不静默更换供应商身份。保留全部 TFM/RID、ref/lib、资源、原生资产、构建文件和许可证，不签原生 DLL。
- 按调用方显式约定生成自制包，例如同 ID、`X.Y.Z-signed`；不把特定项目约定强加给所有调用方。正确更新映射中的包依赖及程序集引用，移除因重打包失效的原 NuGet 包签名，不新增 NuGet 包签名。
- 唯一临时目录、输入不可变、不覆盖已有输出、验证完成后才生成最终产物。CLI stdout 为 JSON，stderr 为诊断，退出码 0 成功、1 处理/验证失败、2 参数错误；正确传播底层失败、超时及带空格路径，报告版本、哈希和逐程序集结果，不泄露凭据或密钥。

验收与验证：

- 按 TDD 验证新增 CLI 行为；覆盖已签名无操作、混合/无效签名、相互引用、多 TFM/ref/RID、缺失依赖、空格路径、工具失败、超时、冲突及输入完整性。
- 真实 QuickBooksApi 原包经过下载、集合引用改写、签名及重打包后，逐项检查变更引用的目标令牌与实际 DLL 一致，所有必需签名有效；从隔离本地源干净还原，编译并运行不调用远程 QuickBooks 服务的代表性消费者。
- 使用多 TFM 包（QuickBooksApi 若含多个 TFM 则直接使用）验证每个 TFM/RID 下的每个 DLL 均已签名，且同名程序集公钥令牌一致。
- 在 Windows 和 Linux 上分别执行同一套确定性测试及真实 QuickBooksApi 下载/重签/重打包/消费者验证，检查包布局及依赖身份的一致性，不要求 ZIP 字节哈希跨平台相同。Linux 验收未执行或失败时明确标记阻塞，不以 Windows 通过替代。Windows 专用包资产保留完整，但不因此承诺其可在 Linux 运行。
- 验证其他所需自制包所覆盖的资产类型，并安排独立评审。记录 CLI 所用库及许可、固定版本、确切命令、实际结果和验证限制。不因 CLI 运行结束就认为产物验收通过；消费仓库自行管理旧工具退役。

Decisions:

- 依赖库：使用 Mono.Cecil 0.11.6（MIT）读取、改写和签名程序集。可行性已于 2026-11-21 验证：在 .NET 11 上通过 `WriterParameters.StrongNameKeyBlob` 签名，无需 `StrongNameKeyPair`。NuGet.Protocol 与 NuGet.Credentials 8.0.0（Apache-2.0）负责配置、源映射、凭据和下载。NuGet.Packaging 8.0.0 会传递引入有漏洞的 System.Security.Cryptography.Pkcs 8.0.1，因此以传递固定方式改用 10.0.14。测试使用 NUnit 5.0.0、NUnit3TestAdapter 6.3.1 和 Microsoft.NET.Test.Sdk 18.12.0。所有固定版本的发布时间都早于当前两周以上。SDK 由 `global.json` 固定为 11.0.100（`latestFeature`）。
- 签名验证：Cecil 不提供验证功能，nuget.org 上也没有跨平台验证库。`StrongNameIdentity` 基于 System.Reflection.Metadata 解析的 PE 头计算 ECMA-335 II.6.2.1.3 签名区域哈希，并用 BCL RSA 校验；`StrongNameKey` 负责解析 CAPI `.snk` 数据块。这是有意设定的窄范围例外：没有自写密码原语，也没有自写元数据解析器。Windows 测试会用 `sn.exe -vf` 交叉核对验证结果。
- CLI 约定：依赖映射通过可重复的 `--map-package <id>=<newId>@<version>` 与 `--map-assembly <name>[=<token>]` 参数提供，不使用映射文件；不带令牌的映射表示使用 `--key-file` 的令牌。`--output` 是目录，输出文件名为 `<output-id>.<output-version>.nupkg`。签名时必须提供 `--output-version`，确保不会遮蔽上游身份；`--output-id` 默认与输入 ID 相同。另提供 `--repository`、`--configfile`、`--timeout`（默认 600 秒）。`--help` 与 `--version` 输出纯文本，其余每条命令的结果都是一份 JSON 文档。下载得到的输入报告为 `inputPath: null` 并附带 `inputSource`。
- 强命名规则：实现程序集需要有效签名，或使用 ECMA 平台密钥。位于 `ref/` 或标记 `[ReferenceAssembly]` 的程序集只需带有公钥（遵循公开签名约定）。只改写空令牌引用。名称解析依次查找同一资产组、同 TFM 的 `lib/` 组；只有全部候选最终令牌一致时，才在整个包范围内解析。附属资源程序集会签名，但不参与身份映射。有效签名逐字节保留；改写或重签只能使用该程序集自身的密钥。
- 符号文件：portable 与 embedded PDB 随程序集一起改写。Cecil 无法跨平台写入 Windows 原生 PDB（QuickBooksApi 附带的就是这种 PDB），因此原样保留，并在报告中给出警告。

Verification（Windows 11 与 Ubuntu 22.04，.NET SDK 11.0.100，2026-11-21）：

- 独立评审（code-reviewer 代理，静态阅读代码）：0 个严重，2 个高，7 个中，9 个低。除以下三项外，其余问题均已修复，并在 `ReviewRegressionTests` 中补充了回归测试：
    - 已修复 H1：增加兜底异常处理，确保输出 JSON 并以退出码 1 结束；nuget.config 或清单格式错误时会正常报错失败，不再因 `Single`/`First` 崩溃。
    - 已修复 H2：需要签名的混合模式或 ReadyToRun 映像会直接失败，不做改写。
    - 已修复 M1：已保留程序集引用包外未签名程序集时，签名和验证两条路径都统一报告为警告。
    - 已修复 M2：拒绝不安全的条目名（`..`、`.`、空段、`:`、非法字符）。
    - 已修复 M3：在解析参数阶段校验 ID 和版本（包括 `--map-package` 中的版本范围），不合法时以退出码 2 结束。
    - 已修复 M4：截断的 PE 报告为 `Invalid`，不会崩溃。
    - 已修复 M5：损坏的托管映像会报错失败，不再被当作原生映像。
    - 已修复 M6：解压上限为 100,000 个条目、4 GiB，读取 XML 时禁用 DTD 处理。
    - 已修复 M7 与 L8：移除 Authenticode 签名和 `.signature.p7s` 时会给出警告。
    - 已修复 L3：记录日志前对源 URL 做脱敏处理。
    - 已修复 L4：在 Unix 上以 0700 权限创建工作目录。
    - 已修复 L5：拒绝仅大小写不同的条目。
    - 已修复 L6：只改写 `_rels/.rels` 和 core-properties 下的 `.psmdcp`；`.rels` 无法完成重命名时直接失败。
    - 已修复 L9：解压过程会检查超时。
    - 延后到 Carry-over 的有三项：L1（增强型强命名密钥的哈希算法优先级）、L2（在签名前而不是最终验证时，识别部分 TFM 由厂商签名、其余 TFM 未签名的包）、L7（已保留程序集中的 IVT）。M7 的 Authenticode 警告目前没有测试夹具覆盖。
    - 变异检查：移除 ILOnly 防护后有 1 个测试失败；移除条目名校验后有 4 个测试失败。
- 修复后执行 `dotnet test NuGetStrongName.slnx`：53 个通过，0 个失败（修复前为 34 个通过，0 个失败）。测试覆盖已签名包无操作；混合签名、无效签名、外部密钥签名；含循环的相互引用；IVT 与 `typeof` 改写；多 TFM、ref、RID、附属程序集和原生资产；缺失依赖与已映射依赖；带空格路径；损坏输入；无响应源超时；包不存在；源映射；输出冲突；输入不可变；输出 ID 重命名；portable PDB。`sn.exe` 对照测试实际执行，没有被跳过。测试与实现同步编写，并非严格先写失败测试；作为补偿做了变异检查：移除引用改写后 5 个测试失败，移除 IVT 改写后 1 个测试失败。
- `dotnet pack src/NuGetStrongName.Tool/NuGetStrongName.Tool.csproj -c Release -o artifacts` 生成 `NuGetStrongName.Tool.0.1.0.nupkg`，包内不含 `.snk`。随后用 `dotnet tool install --tool-path <tmp> NuGetStrongName.Tool --version 0.1.0 --add-source artifacts` 安装；`--version` 输出 `0.1.0`。
- 工具身份：工具及测试程序集均通过 `sn -vf`，令牌为 `43203feb910a45dc`（来自 `Key/NuGetStrongName.snk`）。用 `--no-incremental` 重新构建 Release，输出与之前逐字节相同。
- QuickBooksApi：运行
  `nuget-strongname sign-package --package-id IppDotNetSdkForQuickBooksApiV3 --version 14.7.1.6 --key-file "<tmp>/keys/consumer test.snk" --output "<tmp>/local feed" --output-version 14.7.1.6-signed` ，退出码 0，耗时约 4.5 秒。使用 `sn -k 2048` 生成的一次性测试密钥（令牌 `887f7ba4a4ba02b9`）签名了 48 个程序集（16 个 × net461/net472/netstandard2.0），并改写了全部 `Intuit.*` 引用；对保留的原生 PDB 给出警告。`verify-package --public-key-token 887f7ba4a4ba02b9` 退出码 0，48/48 个 DLL 通过 `sn -vf`。除移除的 `.signature.p7s` 外，条目列表与上游一致。上游包不含循环引用、`ref/` 或 `runtimes/` 资产，这些情况由测试夹具覆盖。
- 消费者：一个强命名的 `net48;net11.0` 项目（启用 `TreatWarningsAsErrors`，出现 CS8002 即构建失败）通过源映射和独立的 `globalPackagesFolder`，从隔离本地源还原 `14.7.1.6-signed`。项目构建成功，并在不调用远程服务的情况下运行了 `ServiceContext`、`DataService`、`QueryService<Customer>` 和 `Customer`。两个 TFM 上加载的所有 `Intuit.Ipp.*` 程序集令牌均为 `887f7ba4a4ba02b9`，没有任何空令牌引用。过程中遇到两个环境问题，均不属于工具缺陷：上游 SDK 的 NU1902/NU1904 审计警告只在消费者项目中豁免；为避开 Windows MAX_PATH 限制，将运行目录移到了更短的临时路径。
- 评审修复后，在 `<tmp>` 中用 Release 构建重新执行验收，结果相同：退出码 0，48 个程序集已签名。`verify-package` 报告 `verified`，`sn -vf` 48/48 通过，消费者在 net11.0 和 net48 上均输出 `CONSUMER OK`。报告中现在包含 `.signature.p7s` 移除警告。在消费者仓库内运行工具时，因该仓库的源映射只允许从本地源获取此包，工具正确地以 "not found" 报错失败。
- Linux 验收：本工作站无法运行 Docker，因此改用用户提供的一台远程 Ubuntu 22.04 x64 主机（通过 SSH），并用 `dotnet-install.sh` 在私有目录中安装 SDK 11.0.100。将工作区打包，连同验收脚本（保存在被 git 忽略的 `artifacts/linux-acceptance/` 中）一起，在带空格的工作路径下执行以下步骤，并与 Windows 产物比较：
    - `dotnet test NuGetStrongName.slnx -c Release`。
    - 打包，然后从全新的包目录安装工具。
    - 从 nuget.org 下载 QuickBooksApi 14.7.1.6，用同一个测试密钥签名。
    - `verify-package --public-key-token 887f7ba4a4ba02b9`。
    - 运行 net11.0 消费者（net48 无法在 Linux 上运行）。
    - 与 Windows 产物比较：状态、输入 SHA-256、输出 ID/版本、令牌、各程序集资产组、依赖变更、条目列表以及每个条目的 SHA-256。
- 第一次 Linux 运行全部通过，但 `.nuspec` 和 `.psmdcp` 与 Windows 版本仅在换行符上不同：上游文件使用 CRLF，而 `XDocument.Save` 写出的是当前平台的换行符，因此 Linux 上变成了 LF。已修复：`ManifestEditor` 改为通过 `XmlWriter` 保存，并沿用文件原有的换行符。回归测试 `Edited_manifests_keep_their_line_endings_on_every_platform`（CRLF 与 LF 两种情况）在旧的保存方式下会失败。该修复是在独立评审之后完成的，尚未经过独立评审。
- 修复后，Windows 上 `dotnet test` 为 55 个通过、0 个失败。在 Windows 上重新执行 QuickBooksApi 签名和验证（退出码 0），产出的条目与之前的 Windows 产物逐字节相同，因此之前的 `sn -vf` 和消费者结果仍然有效。Linux 重新运行全部通过：
    - 测试：54 个通过、0 个失败、1 个跳过（仅限 Windows 的 `sn.exe` 对照测试）。
    - 包状态为 `signed`，共 48 个程序集，并给出原生 PDB 和 `.signature.p7s` 警告；`verify-package` 报告 `verified`。
    - 消费者输出 `CONSUMER OK`，加载的 8 个 `Intuit.Ipp.*` 程序集令牌均为 `887f7ba4a4ba02b9`。
    - 比较结果所有字段一致，全部 149 个条目逐字节相同（0 个不同），依赖身份也一致。
- 未验证：其他自制包的资产类型（尚未指定具体包）；凭据提供程序插件访问需认证的源；Release 发布。

Resume：无；切片 1 已完成（提交 `1483426`），剩余工作见 Carry-over。

Carry-over:

- 只有在双平台验收通过并获得明确授权后，才发布 GitHub Release `v0.1.0`（`NuGetStrongName.Tool.0.1.0.nupkg` + `SHA256SUMS` ）。README 中的安装 URL 暂留 `<owner>` 占位符，待仓库 remote 建立后填写。
- 消费方需要指出还有哪些自制包的资产类型需要覆盖。

## 验证与交接记录

从消费仓库的升级计划迁入 CLI 开发要求，消费方工具退役留在原仓库。`Key/NuGetStrongName.snk` 已生成、导入验证，并与本计划一同提交。保留已有密钥，不重新生成。

2026-11-21：切片 1 已实现，并在 Windows 和 Linux 上通过验收（见切片 1 的 Verification）。

2026-11-26：经用户明确授权，切片 1 已提交为 `1483426`。在 Linux 验收和提交之间，代码做了不改变行为的整理：私有字段统一使用 `m_` 前缀命名、根命名空间加 `JIT.` 前缀、IDE 重新排版、改用字符串插值、测试监听器去掉闭包、新增 `StringExtensions.cs` 辅助类，以及删除未使用的 `AssemblyReferenceInfo.Version`/`Culture`。已提交的代码在 Windows 上 `dotnet test` 55/55 通过；未在 Linux 上重新运行。切片 1 已完成，后续工作见 Carry-over。

2026-11-26：在已提交的代码（`f94729e`）上，用同一脚本和主机重新执行 Linux 验收（重新在私有目录安装 SDK 11.0.100）：`dotnet test` 54 个通过、0 个失败、1 个跳过（`sn.exe` 对照测试）；QuickBooksApi 状态为 `signed`（48 个程序集）且 `verified`；消费者在 `887f7ba4a4ba02b9` 上输出 `CONSUMER OK`；与 Windows 产物比较，所有字段和全部 149 个条目逐字节一致。输出 SHA-256 与之前的 Linux 运行相同，说明这些整理没有改变输出。

2026-11-26：评审了 `ManifestEditor.SaveXml` 的换行符修复（由修复作者本人评审，不算独立评审）：实现正确，探测确认 CRLF 和 LF 文件都保留原有换行符，多行文本内容也一样。另将 `SaveXml` 改为同时保留 UTF-8 BOM 的有无，而不是总是写入 BOM；回归测试扩展为四种情况（CRLF/LF，有/无 BOM），并加入多行 `<description>`；两个无 BOM 的情况在旧行为下会失败。Windows 上 `dotnet test` 57/57 通过。Windows 上的 QuickBooksApi：上游 `.psmdcp` 没有 BOM，因此该条目现在与上游一致，而与之前的产物不同；其余条目均未变化，`verify-package` 通过，输出 SHA-256 变为 `d2cf3e4a…`。Linux 参考清单已重新生成；未针对这次改动重新运行 Linux。

2026-11-26：针对 BOM 改动，在 `0d1f214` 上重新执行 Linux 验收（同一脚本和主机，重新在私有目录安装 SDK 11.0.100）：`dotnet test` 56 个通过、0 个失败、1 个跳过（`sn.exe` 对照测试）；QuickBooksApi 状态为 `signed` 且 `verified`；消费者在 `887f7ba4a4ba02b9` 上输出 `CONSUMER OK`；全部 149 个条目与重新生成的 Windows 参考清单逐字节一致，包括无 BOM 的 `.psmdcp`。`.nupkg` 的 SHA-256 因 ZIP 容器元数据而随平台不同（Linux 为 `4a7da26e…`，Windows 为 `d2cf3e4a…`）；本计划比较的是包布局和内容，不比较 ZIP 哈希。

2026-11-26：对 `ManifestEditor.SaveXml` 做了独立评审（由不带本会话上下文的独立评审代理只读完成，探测在 Windows 上运行）：没有严重或高级别问题；确认输出与操作系统无关，错误都以 JSON 报告。复现并修复了两个中级问题：输出编码取自 XML 声明而不是实际字节（无声明的 UTF-16LE 变成 UTF-8，UTF-16BE 变成 LE），以及没有声明的清单会被加上声明。评审代理还假定 UTF-8 BOM 优先于声明的 Latin-1；探测表明 XML 读取器会按 Latin-1 解码这类文件，因此 `SaveXml` 现在与读取器保持一致：由 UTF-16/32 BOM 或 UTF-16 首字符决定编码，否则按声明（默认 UTF-8）；原有 BOM 字节原样复制；不添加声明。低级问题接受并在 `SaveXml` 注释中说明：混合换行统一写成 CRLF；声明按写入器格式重写（双引号、小写编码名、大端 UTF-16 写作 `utf-16BE`）；文本中的 `&#xD;` 变为换行；属性值中的换行变为空格。新增 `ManifestEditorTests`（10 个逐字节用例：UTF-8 CRLF/LF 有/无 BOM、无声明、UTF-16 LE/BE、无声明的 UTF-16、带 Latin-1 声明的 UTF-8 BOM、混合换行；覆盖注释、CDATA 和多行文本），其中 4 个在 `0d1f214` 上会失败。Windows 上 `dotnet test` 67/67 通过；QuickBooksApi 产物不变（`d2cf3e4a…`，与参考清单 0 个条目不同）。未针对这次改动重新运行 Linux。

2026-11-26：在 Linux（Ubuntu 22.04，SDK 11.0.100）上对 `5189154` 运行 `dotnet test`：共 67 个，66 个通过、0 个失败、1 个跳过（`sn.exe` 对照测试），包括全部 10 个 `ManifestEditorTests` 用例和 4 个换行符/BOM 用例。

2026-11-26：补充了 Authenticode 测试夹具（评审 M7 遗留项）：`FixtureAssembly.Authenticode` 会追加一个占位的 WIN_CERTIFICATE，并让证书表指向它。新增测试：带 Authenticode 的程序集被改写后只产生一条移除警告、证书表被去掉且强命名签名有效，旁边未签名的程序集不产生警告；同时带 Authenticode 的厂商强命名程序集保持强命名有效、逐字节保留且不报告警告。去掉警告会使第一个测试失败；对所有改写都发警告会使两个测试都失败。Windows 上 `dotnet test` 69/69 通过；这次只改了测试，未在 Linux 上运行。

2026-11-27：实现了 L2。提供签名密钥时，`SigningPlanner.Plan` 会把所有资产组中的非附属程序集按名称分组；如果同一名称最终会有多个令牌，其中每个将被签名或重签的副本都标记为 `Fail`，并列出保留的副本、它们的令牌以及解决办法（用那个密钥签名，或提供强命名的构建），因此运行会在任何改写之前 以 "The package cannot be strong-named as requested." 结束，而不是到最终验证时才失败。验证器的检查保留作为兜底；判断是否需要处理的预检不受影响。测试：使用我们的密钥时提前失败，结果为 `failed`，没有任何改写，也没有输出；使用厂商密钥时两个副本都用其令牌签名。关闭该检查会使第一个测试失败。Windows 上 `dotnet test` 71/71 通过；未在 Linux 上运行（逻辑与平台无关）。README 已说明该规则。

2026-11-27：实现了 L7 以及相关的友元密钥缺口。`AssemblyInspector` 现在会记录程序集的公钥和它的 `InternalsVisibleTo` 条目，条目由 `FriendAssembly.Parse` 解析（"Name" 或 "Name, PublicKey=hex"；其他形式在规划器和改写器中都一律忽略）。提供签名密钥时，如果某个已保留的程序集用另一个密钥 指名一个友元，而 `SigningPlanner.Plan` 将对这个友元签名或重签，就把该友元标记为失败，使运行在任何改写之前结束，而不是产出一个运行时会失去访问权的友元。`SignedNames` 改为每个程序集各自的 `FriendKeys` 映射：包内的每个友元（按引用的同样方式解析）都写入其最终身份的完整公钥，即签名密钥或已保留友元自己的密钥；已经写明该密钥的条目以及包外的友元保持不变。测试：使用我们的密钥时提前失败，并指出授予方及其令牌；使用厂商密钥时友元被签名；被改写的程序集用已保留友元自己的密钥、用我们的密钥（替换过时的密钥）分别指名两个友元，包外友元保持不变；另有 `FriendAssembly.Parse` 的若干用例。关闭对已保留授予方的检查会使 1 个测试失败；对已保留友元也写入签名密钥会使 1 个测试失败。Windows 上 `dotnet test` 80/80 通过；未在 Linux 上运行（逻辑与平台无关）。README 已说明这两条规则。

2026-11-27：实现了 L1。`StrongNameIdentity.Verify` 现在支持增强型强命名：程序集带有 `[AssemblySignatureKey(publicKey, countersignature)]` 时，用该签名密钥及其声明的哈希算法校验文件签名，再用元数据中的身份密钥校验副署签名（身份密钥对签名公钥 blob 的签名，使用身份密钥的哈希算法，CAPI 字节序）；特性格式错误或副署签名校验失败时，程序集为 `Invalid`。没有该特性时，仍按身份密钥声明的算法校验。此前有效的增强型强命名会被判为 `Invalid`，导致 `sign-package` 以 "already carries public key token ..." 结束，`verify-package` 也会失败。新增夹具选项：`FixtureAssembly.SignatureKey` （增强型：厂商身份密钥加独立的 SHA-256 签名密钥，可选 `TamperCountersignature`）和 `Sha256`（单个密钥声明 SHA-256）；`TestKeys.SignHash` 按 CAPI 字节序签名，`StrongNameIdentity.ComputeSigningHash(byte[], HashAlgorithmName)` 公开签名区域的哈希。`sn.exe` 对照测试接受增强型和 SHA-256 夹具、拒绝副署签名损坏的夹具，验证器结论一致。CLI 测试中，增强型厂商程序集被逐字节保留，对它的引用改写为身份密钥令牌，并通过 `verify-package`。变异检查：忽略该特性会使 2 个测试失败，跳过副署签名校验会使 1 个测试失败，强制使用 SHA-1 会使 2 个测试失败。Windows 上 `dotnet test` 82/82 通过 （`sn.exe` 对照测试实际执行）；未在 Linux 上运行（逻辑与平台无关，但对照测试仅限 Windows）。延后的评审项至此全部完成。

2026-11-30：在 `8a97e6d` 上重新执行 Linux 验收（包含 L2、L7、L1 和格式调整的提交；脚本和主机不变，Ubuntu 22.04，SDK 11.0.100 重新私有安装在 `/root/nsn-acceptance`）：`dotnet test` 共 82 个，81 个通过，0 个失败，1 个跳过（`sn.exe` 对照测试）；QuickBooksApi 结果为 `signed` 和 `verified`；消费方在 `887f7ba4a4ba02b9` 上输出 `CONSUMER OK`；149 个条目与 Windows 参考逐字节一致。`8a97e6d` 在 Windows 上的输出没有变化（`d2cf3e4a…`，参考清单完全相同），Linux 输出的 SHA-256 仍为 `4a7da26e…`，说明 L2、L7、L1 不改变 QuickBooksApi 的结果。
