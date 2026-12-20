# ClashSharp 1.0.0 安装器构建

安装器采用 WPF，主程序采用 WinUI 3。Installer Core 定义事务与权限协议，
Presentation 管理页面状态，Windows 适配器负责包、服务、证书和受保护状态。
安装平台检查接受 Windows 11+ 和 Windows Server 2025+ 桌面体验，系统与安装器进程均须为原生 x64。
服务器同时核对原生产品类型与 64 位注册表的 InstallationType；Server Core、未知安装类型和较旧服务器仍被拒绝。
平台检查通过后仍须完成签名、离线依赖、包、服务及最终状态验证；各候选的实际安装与故障验收以开发执行账本为准。

## 单页安装与维护

界面采用简化的 VS Installer 平面布局：页头显示版本和当前状态，底部固定可执行操作。
未安装时提供安装，已安装时提供修复与卸载，有未完成事务时提供继续操作；
按钮由运行端口的检查结果决定。进度仅在操作进行时显示，检查结果和可复制的诊断代码
放在默认收起的“安装详情与诊断”中。关闭窗口会请求取消并等待已开始的任务收尾。

### 软件包证书

首次安装无需预装 Clash# 证书。安装器核验完整发行目录后，分别记录当前用户和本机
TrustedPeople 存储中软件包证书的归属。安装或修复会补齐缺少的信任。安装器不会向
根证书存储添加证书，也不分发签名私钥。自签名发行包的核对方式见[安全说明](../../SECURITY.md#verifying-a-download)。

常规卸载默认开启“卸载时移除 Clash# 安装的证书”。只有安装器记录为自己添加的证书才会进入清理流程。
机器证书仍有包引用时保留。关闭此选项会保留证书并解除安装器的所有权，重新安装时按已有证书处理。
只卸载旧账户副本时使用独立的账户归属检查，不调整共享服务和机器信任。

保留选择由事务记录末尾的可选字段 `keepPackageCertificates` 表示，仅限卸载且值为 `true`。
默认路径省略该字段，兼容既有 v2 记录。恢复未完成的卸载时沿用原选择。核验过程与结果见
[证书和安装验收](../../docs/reviews/2026-12-20-deployment-preparation.md)。

安装器为 WPF 自包含 EXE，无需预装 .NET，也无需单独安装安装器本身。主程序仍是
Windows 管理的 WinUI 3 应用包，代理服务使用系统目录；这里的绿色运行指安装器入口，
不表示主程序或服务无需注册。

仓库当前没有 Rust/Slint 安装器源码、Cargo 清单、锁文件或 Rust 工具链入口，
旧的空 src、ui、tests 目录也已清理。Logo.png 与 LogoInstaller.png 是
品牌重建的设计参考，保留用于追溯；运行时使用 WPF 矢量资源和生成的多尺寸 ICO。

## 离线输入与开发构建

在独立的 Windows 构建机使用 PowerShell 7 和 `global.json` 锁定的 .NET SDK。

    dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
    ./Tools/Get-ReleaseInputs.ps1
    $inputRoot = Join-Path $PWD 'artifacts/release-inputs/1.0.0'
    $assets = @('Country.mmdb', 'GeoIP.dat', 'GeoSite.dat', 'ASN.mmdb') |
        ForEach-Object { Join-Path $inputRoot $_ }
    ./Tools/Prepare-GeoData.ps1 -AssetPath $assets
    ./Tools/Get-MihomoSourceMaterials.ps1
    ./ClashSharp/Installer/build.ps1 -Development

开发构建会在构建用户的 My 证书存储创建开发 MSIX 签名证书，材料放在 `artifacts/installer/development-signing`。不执行安装、不信任证书，
不更改系统代理。请在 CI 或隔离构建机运行。已有 PFX 需要导入时，通过进程环境变量
CLASHSHARP_CERTIFICATE_PASSWORD 提供密码；脚本在启动子进程前清除该环境变量。

release-inputs.json 固定四项 GeoData 的上游提交、长度和 SHA-256，以及
Windows App Runtime x64 包的长度、摘要和签名者。下载脚本使用提交地址；
缓存损坏、输入更新或依赖漂移会终止构建，更新输入需要代码审查。
NuGet 包和 SDK 由各项目锁文件与 global.json 固定。

构建会离线生成 THIRD-PARTY-NOTICES.zip，覆盖主程序、服务、恢复进程和安装器的
NuGet 构建/运行输入与 SDK 下载依赖。生成器用 SDK 自带的 NuGet 读取器验证实际
包的内容摘要和签名包内容完整性，再与锁文件及固定下载摘要比对；不会通过复制
缓存侧车文件来代替内容校验。许可、通知和 nuspec 元数据保留原始字节，缺少包内
许可原文的已知依赖使用 ThirdParty/catalog.json 中精确匹配的来源快照。

ZIP 内的 `bom.cdx.json` 使用 CycloneDX 1.6，列出这些 NuGet 输入、固定内核和四项
GeoData。标准组件哈希是实际归档/二进制的 SHA-256，NuGet 对签名包使用的内容摘要
另列属性，不能互换。清单保守覆盖构建输入，不推断未验证的依赖边，也不宣称所有
输入文件均已部署或 GeoData 的移动上游来源完整。验证器会由同一库存重建清单并逐字节
比对；契约测试使用固定的完整标准 Schema 离线验证。整个 ZIP 的摘要随最终 MSIX
和安装载荷绑定，`payload-provenance.json` 另记录 BOM 摘要及组件数量。

同一份说明 ZIP 随安装器提供，并包含在主 MSIX 的 ThirdParty 目录内；打包会读取
最终 MSIX 确认其内部副本的摘要和文档引用。payload-provenance.json 记录它的
摘要、长度和输入数量。说明包中的 inventory.json 区分依赖来源并记录对应项目，
不包含构建机的 NuGet 缓存或用户目录路径。

source-materials.json 将内置 mihomo 的精确程序摘要绑定到源码提交、原始源码/vendor/工具链
归档及编译时使用的公开 CA 输入。Get-MihomoSourceMaterials.ps1 只取得固定摘要的输入，
公开 CA 从已核验的内置程序提取；已有缓存须匹配，构建过程只读取缓存并生成
MIHOMO-SOURCE-MATERIALS.zip。该材料包随完整发行目录提供，payload-provenance.json
记录它的摘要和对应内核；晋升到 release 目录前再次核验完整材料及元数据。

材料内的 BUILD-OFFLINE.py 可在 Linux x86_64、Python 3.12+ 上使用随附工具链进行离线
交叉编译，明确禁用 Go 下载，不执行生成的 Windows 程序。原始许可、vendor 与公开 CA
字节保持；固定编译输入及已完成的离线编译证据不代表原程序逐字节复现。

MSIX 内携带 .NET 10 运行时；WinUI 使用随安装器携带的独立微软
Windows App Runtime framework MSIX。构建直接检查最终主包中的 runtimeconfig、
RID、CLR/host 文件和原生 x64 PE 头，再验证依赖的身份、签名、时间戳与固定摘要。
服务和恢复进程分别发布为自包含单文件，通过独立 staging 校验后进入主包。

生成目录为 artifacts/installer/release/。使用时保留 EXE 与相邻 payload 目录；
EXE 的“自包含单文件”指安装器运行环境，安装载荷仍在该目录。开发文件名明确含
Development-Unsigned，另附标识文件；它不是正式发行版。

打包结束会启动最终 EXE 的 --verify-payload 只读入口，实际加载自包含运行时与
嵌入清单，验证相邻 payload 的精确文件集合、长度、摘要、MSIX 身份与内部
machine 文件，然后释放全部文件句柄。成功时退出码为 0，重定向 stdout 可取得
一条 JSON 收据；失败为 3，保留参数组合错误为 2。该入口不创建 UI，不提权、
安装、信任证书或修改服务；它不代表 EXE 签名、目标平台和安装事务已经验收。
正式提权入口只接受 Setup.exe，开发标识文件名不能获得安装权限。

正式发行资产是 `ClashSharp-<版本>-win-x64.zip`，由 `Tools/New-ReleaseBundle.ps1` 从发行目录生成，
流程见[正式发布流程](../../docs/guides/release.md)。文件名不用 `Clash#`，因为 GitHub 会改写资产名中的 `#`。
完整解压后，第一层的文件只有 `Setup.exe`、`LICENSE` 和 `README.md`，
不再套一层 `release`。保留相邻 `payload`、`licenses` 和 `metadata` 子目录并双击 `Setup.exe`。
随包 README 是六语言简明安装说明，并链接各语言完整文档；不是仓库开发说明的副本。
身份、校验和、第三方说明及源码材料位于子目录；内部审计工作目录不影响用户解压布局。

CI 的 Offline Installer package 在干净 Windows runner 上执行以上完整打包，
产物保留五天供检查。此检查验证构建和载荷，不代表 GUI 安装或故障恢复已经验收。

## 正式签名与启用

发布预检用 `Tools/Test-MihomoReleaseSecurity.ps1` 核对内置 Mihomo 的摘要并扫描实际二进制。
发现已知漏洞或扫描失败都会阻止预检通过，扫描报告及摘要可在预检产物中复核。
生成安装器清单前，打包器会逐项核对最终 MSIX 内的 Mihomo、GeoData 和服务文件，
确保它们与固定输入和构建阶段记录的摘要一致。

主 MSIX 的发布者在 Windows 中显示为 `WaterRun`，证书主题为 `CN=WaterRun, OU="Clash#"`。用户从完整解压目录运行
`Setup.exe` 并确认 Windows 管理员提示。提权助手核验随包的公开证书，按需将该叶证书加入
Trusted People，卸载时清理安装器拥有的记录。发布构建应持续使用同一 MSIX 签名身份。
已安装旧内部版时，先备份应用数据，用原版本的 Setup 卸载，再安装新版本。

不带 -Development 的构建另外需要受控的 MSIX PFX/CER、精确的
CLASHSHARP_MSIX_CERTIFICATE_THUMBPRINT、可用的 Authenticode 私钥、
CLASHSHARP_AUTHENTICODE_CERTIFICATE_THUMBPRINT、
HTTP 或 HTTPS CLASHSHARP_AUTHENTICODE_TIMESTAMP_URL 和固定
CLASHSHARP_WINDOWS_SDK_VERSION。脚本验证签名与时间戳后才产生正式文件名。
公开发行构建在签署主 MSIX 和 `Setup.exe` 时分别取得 SHA-256 RFC3161 时间戳，
并核验两个成品的签名者、信任链与时间戳。
可选的 CLASHSHARP_WINDOWS_APP_RUNTIME_SIGNER_THUMBPRINT 必须与仓库固定输入一致。

### 没有公共 CA 证书时的发行方式

正式版 `Setup.exe` 在提权时会用 Windows 校验自己的 Authenticode 签名（`WinVerifyTrust`）。默认的正式构建要求签名能追溯到**目标机器**上受信任的根，因此自签名的普通正式包在没有信任该证书的机器上会被拒绝，错误码 `installer.elevation.certificate_untrusted`。2026-11-14 在干净的 Windows 沙盒里实测：自签名正式包的 `Get-AuthenticodeSignature` 为 `UnknownError`（链终止于不受信任的根），把随包的 CER 导入“受信任的根证书颁发机构”后变为 `Valid`。

没有公共 CA 证书时，用 `build.ps1 -PinnedSelfSignedRelease` 构建“固定指纹的自签名正式版”（MSBuild 属性 `ClashSharpInstallerPinnedSelfSignedRelease`，编译常量 `CLASHSHARP_INSTALLER_PINNED_SELF_SIGNED_RELEASE`）。这个配置只能在构建时选择，不能由清单或命令行参数打开，也不能与 `-Development`、`-InternalCandidate` 同用。它让安装器在 Windows 报告“根不受信任”时，只在同时满足以下条件时放行：

- 签名与映像摘要仍然由 Windows 校验有效，修改过的文件照样被拒绝；
- 签名者证书只有一级，自签发，主题与 MSIX 发布者逐字相同（`CN=WaterRun, OU="Clash#"`），带代码签名用途，并在 Windows 校验所取的时间（有效时间戳或当前时间）仍在有效期内；
- 签名者指纹与构建时嵌入安装器的指纹完全一致，由外层校验器核对后才发出提权租约。

安装器不会修改任何系统证书存储，目标机器无需先导入证书。代价要知道：校验的锚点来自安装器自身嵌入的指纹，所以能替换 `Setup.exe` 的人可以带上另一份自签名证书和指纹；防的是被篡改的映像，不是被整体替换的安装器。用户在管理员提示里看到的发布者仍是“未知发布者”。需要让所有用户获得受信任的发布者名称时，改用公共 CA 签发的代码签名证书（OV／EV 证书，或 Azure Trusted Signing 这类云签名服务）并去掉这个开关。

用一份长期证书、所有正式版本共用，才能保持包家族不变、支持原地升级；每个内部候选使用的是一次性临时证书，不能原地升级。

构建方式：

1. 在受控的构建机上生成一份长期证书并导出 PFX 与 CER。示例（有效期十年，密钥不要放进仓库，PFX 与口令由维护者保管）：

       $cert = New-SelfSignedCertificate -Type Custom -Subject 'CN=WaterRun, OU="Clash#"' -KeyUsage DigitalSignature `
           -FriendlyName 'Clash# release signing' -CertStoreLocation Cert:\CurrentUser\My `
           -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3') -NotAfter (Get-Date).AddYears(10)

2. 把 PFX 与 CER 放到 `ClashSharp/Installer/signing/`（目录内容被 Git 忽略），文件名为 `ClashSharp_TemporaryKey.pfx` 与 `ClashSharp_TemporaryKey.cer`，通过环境变量 `CLASHSHARP_CERTIFICATE_PASSWORD` 提供 PFX 口令，并设置 `CLASHSHARP_MSIX_CERTIFICATE_THUMBPRINT` 与 `CLASHSHARP_AUTHENTICODE_CERTIFICATE_THUMBPRINT` 为该证书的指纹。
3. 在构建机上信任该证书，让构建时的 `signtool verify /pa /all /tw` 能建立链（只影响这台构建机）。
4. 设置 `CLASHSHARP_AUTHENTICODE_TIMESTAMP_URL`（如 `http://timestamp.digicert.com`）和 `CLASHSHARP_WINDOWS_SDK_VERSION`，运行 `build.ps1 -PinnedSelfSignedRelease`。RFC3161 时间戳使签名在证书到期后仍然有效。

2026-11-15 已按此方案在受控的开发机上产出固定指纹自签名正式包，证书指纹以 `59ED7BC9` 开头；备份位置由维护者保管。同一天在一台不信任该证书的 Windows 机器上，通过真实的安装器窗口完成了这份包的安装：安装器放行提权，完成页诊断 `installer.completed`，证书由安装器加入 `LocalMachine\TrustedPeople` 而没有进入受信任的根，应用与服务正常运行。证书私钥一旦丢失，只能换新证书和新的包家族，用户需要卸载重装；因此要像保管发布密钥一样备份 PFX 与口令。

时间戳地址须为绝对 URI，不能含用户凭据、片段或空白。使用时间戳服务商公布的
RFC3161 地址；例如 [DigiCert 官方地址](https://knowledge.digicert.com/general-information/rfc3161-compliant-time-stamp-authority-server)
为 `http://timestamp.digicert.com`。Windows SDK 10.0.26100.0 的 SignTool 在服务器
实测中拒绝对应 HTTPS 地址，HTTP 地址成功取得签名时间戳。允许 HTTP 不改变
`signtool verify /pa /all /tw`、签名者固定、信任链和时间戳证书的最终校验要求。

正式签名构建现在显式编译生产安装与 helper 入口；`-Development` 显式关闭该入口，
普通项目构建仍使用预览运行时。嵌入清单、签名者固定与可信时间戳校验继续决定
正式文件能否输出，重命名开发文件不能启用安装权限。CI 用真实 MSBuild 评估三个
构建配置，并检查缺少正式构建标志或嵌入清单时会拒绝启用。

Windows 11 Sandbox 已通过生产 parent/helper 的安装、修复和卸载事务，并在服务
就绪修复后完成七个持久阶段终止与一个文件占用恢复场景。安装会完成受认证的服务
Hello 握手；卸载后包、服务、安装器拥有的两类证书及私有运行目录均已移除。
该验证使用一次性客体信任和明确记录的客体目录 ACL 夹具；WPF 页面操作、升级、
跨用户关联与完整故障矩阵仍需完成，开发包不能被提升为 1.0.0 正式发布。
最新结果见 [执行账本](../../docs/reviews/1.0.0-execution-ledger.md)。

## 上游数据来源

GeoData 使用 [MetaCubeX/meta-rules-dat 固定数据提交](https://github.com/MetaCubeX/meta-rules-dat/tree/8b2495481407ab931fbc201a245f1982b60b5a70)。
生成与归属信息见固定的
[上游说明](https://github.com/MetaCubeX/meta-rules-dat/blob/4178770badecb1b349fbcd62c737e0d7a2079729/README.md)
和 [仓库许可](https://github.com/MetaCubeX/meta-rules-dat/blob/4178770badecb1b349fbcd62c737e0d7a2079729/LICENSE)。
该数据汇总了多个上游。说明包保留固定版本的生成材料、三份直拷文件的上游 Git Blob、
可核对的发布资产引用、两家 GeoIP 仓库的许可证和 MaxMind 归属声明。正式发行仍须核对
冻结 GeoLite 数据的分发条款，并补齐 GeoSite 的对应源材料与各上游许可。
