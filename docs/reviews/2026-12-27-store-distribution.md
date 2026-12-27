# Clash# Microsoft Store 技术储备与本地实验

**Microsoft Store 仅作技术储备。1.0.0 首发只交付独立安装器。** 没有预订商店产品、公开商店 ID 或上架时间表。首发的 README、安装指南和安装器都不提供商店版下载。独立版继续通过 GitHub Releases 分发完整 ZIP，详见[正式发布流程](../guides/release.md)。

以下内容供开发者复现实验。预览包使用单独的包族和通知激活标识。只在手动选择预览构建时生成，输出不得进入正式发布附件。独立版仍保留对其他包族的识别与数据保护。正常构建、签名和验收无需 Partner Center 账户、商店签名或预览包。

## 渠道边界

| 能力 | 独立安装器 | 商店方案（实验） |
| --- | --- | --- |
| 初次安装和更新 | 完整解压后运行 `Setup.exe`，关于页查询 GitHub Releases | 经核准后在商店获取，Windows 负责更新。关于页和主控不查询 GitHub 版本 |
| 数据和启动任务 | 独立包族的 LocalState、应用设置及启动任务 | 另一包族独立保存。切换前先备份、关闭代理、退出应用并通过原渠道卸载 |
| 系统代理 | 当前账户运行内核和恢复程序 | 同样保留用户态内核和崩溃恢复程序。两版共用每用户运行锁，避免并发修改系统代理 |
| 透明代理 | 可由安装器配置 LocalSystem 服务 | 不打包服务，不读取独立版服务凭据，不发送控制命令。导入或重置不会启用 TUN |
| Windows 集成 | 提供诊断和可撤销的网络修正 | 保留诊断。商店直接卸载不会执行独立安装器的恢复流程，因此不写入长期环境变量或回环豁免 |

微软对 [MSIX 包和版本](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/app-package-requirements?pivots=store-installer-msix)有单独要求。商店构建的第四段为 0。识别已安装版本时保留 Windows 返回的修订号。[受限功能说明](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations)列出了完整信任桌面进程、取消虚拟化和打包服务的审核要求。当前方案保留 `runFullTrust` 及 `unvirtualizedResources`，后者用于实际 Internet Settings 和应用生命周期锁。没有声明打包服务权限。提交前仍需说明这些用途并通过审核。

## 独立安装器如何判断

先用当前账户的[包族查询](https://learn.microsoft.com/en-us/uwp/api/windows.management.deployment.packagemanager.findpackagesforuser)定位，检查包名、发布者、包族、主包全名、架构和 [Package.SignatureKind](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.packagesignaturekind)。正式产品必须为 Store 签名。只有内部候选额外识别固定的本地预览身份，预览版可使用 Developer 或 Enterprise 签名。显示名称相同不能取得维护权限。

| 当前账户 | 可用操作 |
| --- | --- |
| 未安装 | 仅提供独立版安装，不显示商店占位提示 |
| 只有独立版 | 按版本、运行状态和恢复记录选择修复、更新、卸载等操作 |
| 只有商店版 | 显示版本和 Windows 健康状态，可进入系统的已安装应用。禁止安装、修复、卸载、账户切换及服务接管 |
| 两个不同包族并存 | 仅能卸载独立版。首次卸载需单独确认，键盘焦点先落在“暂不卸载”。保留商店版和它的本地数据 |
| 签名与目标包族不符、身份歧义或无法确认 | 停止维护，保留诊断代码。若独立包族自身出现 Store 签名，同样拒绝维护 |

上一次已经授权的独立版卸载可能在 Windows 移除主包之后中断。仅允许同一已验证日志的剩余卸载步骤继续。UI、父进程、核心协调器、部署及其重试、删除前的全名复核和提升端提交检查共同控制操作范围。安装器不会主动卸载商店版，也不会自动复制订阅、控制器密钥或用户数据。

[Clash Verge Rev 的安装脚本](https://github.com/clash-verge-rev/clash-verge-rev/blob/65ec8cdea56d4c609493d3566d8ac7885315f9d8/src-tauri/packages/windows/installer.nsi#L493-L510)在维护时记录旧服务的启动类型和运行状态，[安装后复核](https://github.com/clash-verge-rev/clash-verge-rev/blob/65ec8cdea56d4c609493d3566d8ac7885315f9d8/src-tauri/packages/windows/installer.nsi#L718-L734)。[Clash Nyanpasu 的升级选择](https://github.com/libnyanpasu/clash-nyanpasu/blob/af929432a4fc716422997a2dec43481255c8d1e2/backend/tauri/templates/installer.nsi#L333-L352)优先保留原安装，[卸载清理](https://github.com/libnyanpasu/clash-nyanpasu/blob/af929432a4fc716422997a2dec43481255c8d1e2/backend/tauri/templates/installer.nsi#L1326-L1361)区分服务和用户数据。Clash# 保留 WPF 单页维护、原有服务归属检查和事务恢复，使用 Windows 包身份约束每个操作。

## 手动验证技术储备

使用仓库锁定的 SDK 和 PowerShell 7，先按[安装器构建说明](../../ClashSharp/Installer/README.md)准备 GeoData、离线依赖及 Mihomo 对应源码材料。在仓库根目录执行以下命令。

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
./Tools/Get-ReleaseInputs.ps1 -StageGeoData
./ClashSharp/Installer/Test-StoreDistributionContract.ps1
dotnet test ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 -p:ClashSharpDistribution=StorePreview --no-restore --filter "FullyQualifiedName~DistributionChannelTests|FullyQualifiedName~StoreEndpointNever|FullyQualifiedName~DiagnosticOnlyEdition|FullyQualifiedName~AboutStoreChannel|FullyQualifiedName~AboutViewModel_LinkCommands"
./ClashSharp/Installer/build-store.ps1 -Mode Preview
```

新输出目录的 `delivery` 包含未签名预览 MSIX、预览用 Windows App Runtime、第三方声明、内核对应源码材料和 `store-package.json`。打包脚本核对最终包的发布者、两种设备族、启动任务、通知注册、.NET 版本、框架、内核和 GeoData 摘要、编译渠道标记及多余的服务和签名文件。预览包只在一次性 Windows 沙盒内签名、赋予临时信任和测试。

[沙盒说明](../../ClashSharp/SandboxTest/README.md)中的设备验收同时检查安装器显示的操作、效果和清理结果。仅运行 PowerShell 契约测试不会安装包或更改证书。

## 将来决定启动商店分发时再处理

以下事项不属于 1.0.0 首发验收。正式启用前需另行评审发布范围、更新独立版的产品身份测试和公开下载文案。

1. 按[商店就绪清单](https://learn.microsoft.com/en-us/windows/apps/publish/store-readiness-checklist)从 Partner Center 复制真实值。在 [MicrosoftStore.json](../../ClashSharp/ClashSharp.Core/Distribution/MicrosoftStore.json) 中填写 `product` 的 `name`、`publisher`、`publisherDisplayName`、`packageFamilyName`、`productId` 和布尔值 `published`。初次设为 `false`。保留 `preview` 原样，禁止填写账户凭据或签名材料。
2. 同一提交重新构建两个渠道。独立版此时已经能识别该产品。运行 `./ClashSharp/Installer/build-store.ps1 -Mode Submission`，核对生成的 MSIX 和回执。预览身份不能用于提交。分发前确认第三方声明、可获取的对应源码、隐私说明和商店政策均符合要求。
3. 用真正的商店签名样本复测全新安装、更新、商店直接卸载、独立版与商店版并存、离线和签名不符。核对每个入口实际打开的产品。验证商店卸载时的代理还原、异常退出和登录恢复，记录操作及结果。
4. 正式上架并确认公开页面可用后，才把 `published` 设为 `true`。核对六种语言的说明和下载地址，重新构建验证[商店深链接](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-store-app)、HTTPS 回退和关于页入口。发布动作仍需独立授权。

## 2026-12-27 初版双渠道回执

本节对应双渠道初版。包含卸载确认页、实际框架回收异常和故障恢复的后续候选见[最终本地验收](2026-12-27-release-gates.md)。

以下是首发范围确定之前的本地实验。不同轮次的输入和哈希单独记录，不能用作正式发布签字。

| 对象 | SHA-256 |
| --- | --- |
| 双渠道内部候选的构建输入清单 | `fa1e89fd62df5628e655930c297d3dfc70c8315124352cb97041299e83e03bb0` |
| 双渠道内部候选 Setup.exe | `fd823ba536c94382e9bfa3905a3f46d2862c4344e9cddd64ea184c4d693d6f59` |
| 配套独立版 MSIX | `2de71827bbd020f943a92165efb87036dbebf51fbc54f7c6faf99979caa50273` |
| 初次预览 MSIX，签名前 | `e98e1f14c121aed2f46e695dcae6805942bc299dda6964cd9862350fd676e320` |
| 带网络测试的预览 MSIX，签名前 | `89e0e17fa09c9c9699b1f0890a700f33b64b9696b296814b795860cd4c564d41` |
| 同一预览 MSIX，沙盒内签名后 | `77e25a18461a2d25cad115590a265f55c0c4a7618925af3cf18bf31a9badeac1` |
| 双渠道操作回执 | `3861bfffe1228eaf2dc167133abc58b121a7293a06f336d9d01bfc3446c925c9` |
| 双渠道及网络回执 | `64d290d7f95649d0252e148f0ef232e90edd76c2c075c8e8e75cdd84770cde60` |

- 安装器核心 4,311 项、展示层 420 项、来宾 Windows 适配器 1,903 项全部通过。商店编译配置的 490 项定向回归通过。缺少保留身份时，Submission 在创建交付目录前结束。错误身份、未发布产品、链接回退和四个无效 MSBuild 组合由契约覆盖。
- Windows 返回预览包的签名类型为 `Developer`。只装商店预览版时，Setup 的诊断为 `installer.package.store_managed`，无变更按钮。独立版单装时有两个维护动作。并存时为 `installer.package.channels_conflict`，仅提供卸载独立版。卸载后独立服务消失，商店版数据代次指针未变，重新启动成功。
- 首轮双渠道操作完成后，来宾共享运行库清理收到 `0x80073CFA`，该轮保留失败回执。后续观察发现部署服务重新排队，复查时包已移除。加入有界的精确身份和依赖检查后，下一轮记录两次移除错误及最终恢复。第三轮只需一次移除，无错误。每轮结果按实际注册状态判断。
- 第三轮从已安装预览包读取并复核 13 份程序和数据文件。使用独立测试宿主执行本地模拟订阅和真实系统代理，完成两个出口切换、长连接保持、限流和残缺响应拒绝、同名节点更新及停用。独立版服务进程保持不变。三个窗口观测期分别为 30,526、30,091、30,174 毫秒。WinHTTP 读数恢复，网络测试改变了来宾原始连接指纹，单独比较安装维护前后指纹一致。见[缺口 R5、R6](2026-12-27-release-gaps.md)。
- 关闭沙盒前复查应用、测试服务、预览信任、来宾新增框架和相关进程均无残留。临时签名租约删除了两枚私钥。关闭后复核宿主代理指纹、输入归档、交付文件和 112 个工具及物料文件。
