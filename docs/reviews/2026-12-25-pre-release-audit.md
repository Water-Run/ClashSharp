# Clash# 1.0.0 发布前深度审查与缺口清单

2026-12-25 · `main@53bdfb6f` · Windows x64 · .NET SDK 10.0.403 · Release x64

**结论：建议暂缓 1.0.0 正式发布。** 本轮审查以[首轮修复与验证](./2026-12-22-implementation-validation.md)后的 `main@53bdfb6f` 为基线，覆盖 CI 与供应链、LocalSystem 服务/MCP/安装器/看门狗安全边界、核心代理与网络逻辑、WinUI 3 生命周期与持久化、8 语言本地化、发布工程及文档合规。共确认 **7 项 P0 发布阻断项**、**10 项 P1 高优先级问题**、**11 项 P2 中优先级问题**及若干 P3 细节项。本轮未修改任何产品代码或已安装环境。

## 一、实跑基线验证

| 验证项 | 结果 | 说明 |
| :--- | :--- | :--- |
| GitHub Actions `CI`（`main@53bdfb6f`，运行 `51013122632`） | **失败** | `.NET build, format, and test` 在 `Restore locked dependencies` 阶段因 `YamlDotNet 18.1.0` 高危漏洞 `GHSA-r5w3-c3gf-w53h` 触发 `error NU1903` 失败。 |
| 本地 Release x64 构建（固定 `.NET 10.0.403`，`--no-restore`） | **通过** | 全部 20 个工程生成成功，0 警告、0 错误。 |
| 代码格式检查（`dotnet format --verify-no-changes`） | **通过** | 退出码 `0`。 |
| 工程与打包契约脚本（23 项） | **通过** | PowerShell 74 文件语法、CI 范围、发布说明、安装器构建档位、第三方声明（74 断言）、源码材料（57 断言）、沙盒契约（149 断言）、PS 5.1 图标与 46 份应用 PNG 全部通过。 |
| 媒体与文档链接检查（`./eng/Test-ReadmeMedia.ps1`） | **通过** | 6 语 README 与 78 篇指南、1,024 条图片路径全部有效。 |
| 8 语言本地化静态核对 | **通过** | 主应用 1,167 键 × 8 语、安装器 359 键 × 8 语完全对齐，0 缺失、0 占位符错配、0 漏译。 |

## 二、P0 发布阻断项（发布 1.0.0 前必须修复）

### P0-1. `YamlDotNet 18.1.0` 高危栈溢出漏洞（`GHSA-r5w3-c3gf-w53h` / `CVE-2026-142212`）阻断 CI 并暴露于不可信 YAML 路径

- **位置**：[ClashSharp.csproj](../../ClashSharp/ClashSharp/ClashSharp.csproj#L142)、[ClashSharp.MihomoService.csproj](../../ClashSharp/ClashSharp.MihomoService/ClashSharp.MihomoService.csproj#L40)、[ClashSharp.Tests.csproj](../../ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj#L35)。
- **问题**：`YamlDotNet <= 18.1.0` 在 `YamlSequenceNode` / `YamlMappingNode.GetHashCode` 存在无界递归缺陷；极小恶意 YAML（自引用锚点序列作为映射键）即可在 `YamlStream.Load` 阶段触发不可捕获的 `StackOverflowException` 直接终止进程。该依赖同时位于主应用订阅解析与 `LocalSystem` 服务校验路径，并已因 [Directory.Build.props](../../Directory.Build.props#L12-L17) 的 `NuGetAudit` 与 `TreatWarningsAsErrors` 导致 `main` 最新 CI 失败（`NU1903`）。
- **修复要点**：升级三处 `YamlDotNet` 至 `18.1.2` 或更高修复版，同步更新 `packages.lock.json` 与 [catalog.json](../../ClashSharp/Installer/ThirdParty/catalog.json) 归属输入并重跑全量 CI。

### P0-2. 私人局域网门户发现逻辑硬编码进公开版，引发后台广播探测与局域网钓鱼弹窗

- **位置**：[LanPortalDiscovery.cs](../../ClashSharp/ClashSharp/Service/LanPortalDiscovery.cs#L19-L122)、[LanSubscription.cs](../../ClashSharp/ClashSharp/Model/LanSubscription.cs#L9-L21)、[MainWindow.xaml](../../ClashSharp/ClashSharp/MainWindow.xaml#L151-L158)、[MainWindow.xaml.cs](../../ClashSharp/ClashSharp/MainWindow.xaml.cs#L211-L215)、[SubscriptionHttpTransport.cs](../../ClashSharp/ClashSharp/Service/SubscriptionHttpTransport.cs#L73-L77)、[Links.xaml.cs](../../ClashSharp/ClashSharp/View/Links.xaml.cs#L193-L201)。
- **问题**：
  1. `LanPortalDiscovery.MonitorAsync` 无条件挂载在主窗口启动循环中，公开版会在启动、每次网络变化及每 3 分钟持续解析硬编码的私有 `.local` 主机名并访问固定端口 `26952` 的 `/healthz`，同时读取未文档化的环境变量 `CLASHSHARP_LAN_PORTAL`。
  2. 在共享局域网（咖啡馆、酒店、校园网等）中，任意同网段主机均可响应 mDNS/LLMNR 并返回明文 HTTP 200 与匹配的 `Server` 头和 JSON，诱使 Clash# 在主窗口顶部弹出可点击的 `InfoBar` 链接指向攻击者 HTTP 页面。
  3. 任意指向 RFC1918 端口 `26952` `/sub/<token>` 的地址（含从公网 HTTP 重定向跳入的地址）都会自动绕过系统代理并锁定关闭自动更新。
- **修复要点**：从公开 1.0.0 版本移除硬编码的私有局域网主机名、响应头与端口特判（如需保留通用能力，应改为默认关闭且由用户显式配置的选项，且不对未经认证的明文 HTTP 弹窗或赋予代理绕过特权）。

### P0-3. `LocalSystem` 服务（`ClashSharp.MihomoService`）存在三处信任边界绕过

以下三处均违背 [SECURITY.md](../../SECURITY.md#L33-L41) 关于服务端校验暂存配置与隔离不可信输入访问应用外文件的安全边界声明：

1. **`proxy-providers`（`type: http` / `type: file`）跳过服务侧信任校验**：[MihomoServiceConfigurationTrustValidator.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceConfigurationTrustValidator.cs#L253-L326)、[MihomoRuntimeAssetStager.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoRuntimeAssetStager.cs#L113-L186)。服务端对 `file` 提供者仅原样复制字节，对 `http` 提供者直接交由 `LocalSystem` `mihomo.exe` 拉取解析，均未执行信任校验。已核实随包 `mihomo.exe` v1.19.34 编译了 `ssh`（`private-key` 可读任意绝对路径）、`tailscale`（`state-dir`）与 `easytier`（`listeners`），且提供者条目走同一出站解析器。
2. **`MihomoGenerationStore.CopyAndHashAsync` 存在同用户 TOCTOU 重解析点/硬链接跟随与无上限拷贝**：[MihomoServiceSourcePaths.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceSourcePaths.cs#L6-L30)、[MihomoGenerationStore.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoGenerationStore.cs#L456-L492)。`ResolveConfiguration` 仅做路径级属性检查，未钉住父目录；`CopyAndHashAsync` 直接以 `new FileStream(sourcePath, FileMode.Open, ...)` 打开（无 `FILE_FLAG_OPEN_REPARSE_POINT`、`GetFinalPathNameByHandle` 与 `GetLinkCount == 1`），且在校验 8 MiB 上限之前无界拷贝至 `ProgramData`，同用户进程可在间隙替换为 junction/符号链接/硬链接，诱使 `LocalSystem` 读取受限文件、触发 SMB/WebDAV 机器账号认证或打满磁盘。
3. **提供者映射键名大小写走私（`Path` / `Url`）绕过校验与路径改写**：[MihomoServiceConfigurationTrustValidator.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceConfigurationTrustValidator.cs#L259-L312)、[MihomoRuntimeAssetStager.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoRuntimeAssetStager.cs#L105-L186)。`mihomo.exe` 的 `common/structure` 按大小写不敏感（`EqualFold`）读取 `path`/`url`，而服务侧仅查精确小写键名；`SetMappingScalar` 仅新增小写 `path` 而保留 `Path`，可绕过 URL/路径检查并覆写 `runtimeDirectory` 内的 GeoData/缓存或在未清理目录制造文件触发启动拒绝服务。

- **修复要点**：对 `file` 提供者字节执行完整信任校验，并避免 `LocalSystem` `mihomo.exe` 直接消费未经校验的 `http` 代理提供者；用 `ReparseSafeFile.OpenDirectoryPinned` + `FILE_FLAG_OPEN_REPARSE_POINT` + `GetFinalPathOf` + `GetLinkCount == 1` 与 8 MiB 流式硬上限改造 `CopyAndHashAsync`；提供者键名统一使用 `NormalizeStructureKey` 折叠并拒绝冲突键，写入 `path` 前清除全部变体。

### P0-4. 默认 TUN（服务）模式下节点测速饿死单实例管道并抛出未捕获 `TimeoutException`

- **位置**：[ProxyLatencyService.cs](../../ClashSharp/ClashSharp/Service/ProxyLatencyService.cs#L92-L133)、[MihomoServiceIpcClient.cs](../../ClashSharp/ClashSharp/Service/MihomoServiceIpcClient.cs#L23-L97)、[MihomoServiceIpcServer.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceIpcServer.cs#L284-L345)、[MihomoChildSupervisor.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoChildSupervisor.cs#L183-L226)、[ProxiesViewModel.cs](../../ClashSharp/ClashSharp/ViewModel/ProxiesViewModel.cs#L346-L363)。
- **问题**：TUN（服务）为默认模式。点击测速时 `ProxyLatencyService` 以 `MaxDegreeOfParallelism = 6` 并发发送 `ProbeProxyDelay`（单次上游超时 3 秒），但服务管道 `maxNumberOfServerInstances: 1` 且串行处理，`_commandGate` 独占串行执行，而客户端 IPC 超时仅 5 秒。只要配置中存在 2 个及以上超时节点（2 × 3s > 5s），第 3–6 个请求就会抛出 `TimeoutException`。`TestRouteAsync` 与 `ProxiesViewModel.TestLatencyAsync` 均未捕获 `TimeoutException`，导致整批测速中止、不返回任何结果、弹出 `Application.UnexpectedError` 通知，并饿死托盘轮询。
- **修复要点**：在 `TestRouteAsync` 及 `ProxiesViewModel` 补齐 `TimeoutException` 处理；在服务 IPC 路径限制客户端并发度为 1，或解耦服务端 `ProbeProxyDelay` 与独占生命周期的 `_commandGate` 并对齐超时。

### P0-5. `ProfileRoutePolicy.InitialSelection` 在 provider 配置 / `DIRECT` 首选 / 冷启动 `COMPATIBLE` 下打断全接管模式

- **位置**：[ProfileRoutePolicy.cs](../../ClashSharp/ClashSharp/Service/ProfileRoutePolicy.cs#L28-L52)、[ProfileRoutePolicy.cs](../../ClashSharp/ClashSharp/Service/ProfileRoutePolicy.cs#L118-L160)、[ProxySelectionService.cs](../../ClashSharp/ClashSharp/Service/ProxySelectionService.cs#L160-L185)。
- **问题**：`ProfileRoutePolicy.Parse` 仅从顶层 `proxies:` 填充 `_nodes`，未读取 `proxy-providers` 节点。在纯 provider（含本地多文件导入产生的 `inline` provider）且策略组首项为 `DIRECT` 或无策略组时，`FullTakeover` 激活调用 `InitialSelection` 仅扫描 `_groups.Concat(_nodes)` 而忽略 live `GLOBAL.Candidates`，误抛 `SubscriptionRouteLossException` 并回滚全接管激活；冷启动时 `url-test`/`fallback` 组短暂处于 `COMPATIBLE` 也会触发同样回滚。
- **修复要点**：从 `inline` `proxy-providers.*.payload` 提取节点，并在 `GLOBAL` 候选兜底扫描 live `group.Candidates` 中所有非 `_local` 节点，同时避免因自动组冷启动 `COMPATIBLE` 阻断激活。

### P0-6. 公开仓库跟踪文件存在个人网络地址、本机路径与内部会话记录待脱敏清理

- **涉及文件与类别**（此处仅列路径与类别，不复述原始敏感值）：
  - 个人公网 DDNS SSH 地址与端口：[2026-10-25-current-candidate-terminal-recovery.md](./2026-10-25-current-candidate-terminal-recovery.md#L3)、[2026-10-25-fixed-cancellation-native-acceptance.md](./2026-10-25-fixed-cancellation-native-acceptance.md#L35)。
  - 个人内网 SSH 地址、测试机主机名、测试账号与公网 IP 前缀：[2026-10-01-development-status-and-gaps.md](./2026-10-01-development-status-and-gaps.md#L142)、[2026-10-05-original-installation-evidence.md](./2026-10-05-original-installation-evidence.md#L29)、[2026-10-05-pause-checkpoint.md](./2026-10-05-pause-checkpoint.md#L16)、[2026-10-08-administrator-ssh-validation.md](./2026-10-08-administrator-ssh-validation.md#L3-L7)、[2026-10-24-system-proxy-exit-policy.md](./2026-10-24-system-proxy-exit-policy.md#L40)、[2026-10-25-installer-exception-graph.md](./2026-10-25-installer-exception-graph.md#L3) 等审查文档。
  - 本机用户目录路径、测试夹具个人证书主体名与内部会话交接文档：[handoff-2026-11-05.md](../handoff-2026-11-05.md#L17-L35)、[2026-11-05-release-static-review.md](./2026-11-05-release-static-review.md#L215)、[InstallerTestData.cs](../../ClashSharp/ClashSharp.Installer.Tests/InstallerTestData.cs#L22)、[InstallerMachineCertificateOwnershipTests.cs](../../ClashSharp/ClashSharp.Installer.Tests/InstallerMachineCertificateOwnershipTests.cs#L35-L38)、[InstallerMsixPackageVerifierTests.cs](../../ClashSharp/ClashSharp.Installer.Tests/InstallerMsixPackageVerifierTests.cs#L18)、[InstallerPackagePayloadTests.cs](../../ClashSharp/ClashSharp.Installer.Tests/InstallerPackagePayloadTests.cs#L22)、[WindowsPayloadFixture.cs](../../ClashSharp/ClashSharp.Installer.Windows.Tests/WindowsPayloadFixture.cs#L36)。
  - 商业代理服务名称与私人机器代号：[2026-12-22-release-gaps.md](./2026-12-22-release-gaps.md#L21-L56)、[2026-12-22-implementation-validation.md](./2026-12-22-implementation-validation.md#L16-L37)、[2026-12-20-pre-release-validation.md](./2026-12-20-pre-release-validation.md#L7)、[docs/README.md](../README.md#L23-L24) 等历史文档。
- **修复要点**：脱敏或移除上述跟踪内容，删除内部交接文档，替换测试夹具证书主体名为中性值；如对应公网 SSH 端口仍开放，应先改端口或关闭并评估历史记录处理方案。

### P0-7. 正式发布门禁与随包 GeoData 再分发合规尚未闭环

- **位置**：[CHANGELOG.md](../../CHANGELOG.md#L7)（`## [1.0.0] - Unreleased`）、6 语 `README*.md` 预发布横幅（如 [README.md](../../README.md#L22-L23)）与 6 语 `docs/guides/*/installer.md`、[release-inputs.json](../../ClashSharp/Installer/release-inputs.json#L19)、[ThirdParty/README.md](../../ClashSharp/Installer/ThirdParty/README.md#L35-L42)、[ThirdParty/catalog.json](../../ClashSharp/Installer/ThirdParty/catalog.json#L587)。
- **问题**：随包 GeoData 快照（`GeoLite2-Country` 2026-09-04、`GeoLite2-ASN` 2026-09-02）已陈旧约 110–114 天，超出 MaxMind GeoLite2 EULA 30 天陈旧数据限制；`xishang0128/rules` 的 `biliintl.list`、`sharepoint.list` 缺少确认的再分发许可，GeoSite 上游版本标记为 `upstreamInputRevisionsRecorded: false`。此外 `CHANGELOG.md` 仍为 `Unreleased`，`New-ReleaseBundle.ps1` 会拒绝生成正式发布包。
- **修复要点**：确定 GeoData 的合规来源或运行时获取策略；定版提交时落定 `CHANGELOG.md` 发布日期并更新 6 语 README 与安装指南的预发布提示。

## 三、P1 高优先级问题（强烈建议 1.0.0 前修复）

1. **YAML 合并键展开无上限导致 $O(N^2)$ 资源耗尽**：[MihomoRuntimeConfigurationBuilder.cs](../../ClashSharp/ClashSharp/Service/MihomoRuntimeConfigurationBuilder.cs#L215-L279)。`ExpandMergeKeys` 未设累计条目上限，约 80 KB 链式平铺锚点合并（深度为 2）即可展开 ~800 万条目引发卡死或 OOM。应在展开循环中强制总条目预算（如 `100_000`）。
2. **`ProfileRoutePolicy` / `CoreConfigurationService` 文件提供者大小写绕过与目录边界过宽**：[ProfileRoutePolicy.cs](../../ClashSharp/ClashSharp/Service/ProfileRoutePolicy.cs#L31-L86)、[CoreConfigurationService.cs](../../ClashSharp/ClashSharp/Service/CoreConfigurationService.cs#L275-L507)、[CoreConfigurationService.ProfileRuntimeTransaction.cs](../../ClashSharp/ClashSharp/Service/CoreConfigurationService.ProfileRuntimeTransaction.cs#L105)、[ProfileCatalogService.LocalBundle.cs](../../ClashSharp/ClashSharp/Service/ProfileCatalogService.LocalBundle.cs#L65-L101)、[RuntimeDnsConfigurationReader.cs](../../ClashSharp/ClashSharp/Service/RuntimeDnsConfigurationReader.cs#L29-L30)。`type: File` 绕过 `EnsureProviderFiles`，`type: HTTP` 误判无出口，小写 `match` 漏匹配；订阅路径传入整个 `mihomo/` 目录导致远程订阅可引用 `./config.yaml` 或其他配置目录文件；`ValidateImportedProfileAsync` 未调用 `EnsureProviderFiles`。
3. **`LocalSystem` 直接配置策略缺口与 `OpenProviderSource` 中间目录窗口**：[MihomoServiceConfigurationTrustValidator.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceConfigurationTrustValidator.cs#L77-L237)、[L1066-L1135](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceConfigurationTrustValidator.cs#L1066-L1135)、[MihomoRuntimeAssetStager.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoRuntimeAssetStager.cs#L146-L161)、[L435-L462](../../ClashSharp/ClashSharp.MihomoService/MihomoRuntimeAssetStager.cs#L435-L462)。未禁止嵌套 `easytier` 的 `listeners`/`no-listener: false` 及 `tls.custom-certifactes`/`ech-key`/`client-auth-cert`；`OpenProviderSource` 未逐级钉住子目录且 `File.OpenHandle` 未传 `FILE_FLAG_OPEN_REPARSE_POINT | SECURITY_SQOS_PRESENT | SECURITY_ANONYMOUS`。
4. **`MihomoServicePipeServer` 每次请求销毁重建管道导致同用户永久抢占 DoS + `IsElevated` 过宽**：[MihomoServiceIpcServer.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceIpcServer.cs#L253-L336)、[MihomoServicePipeClientIdentity.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServicePipeClientIdentity.cs#L53-L97)。每次请求释放 `FirstPipeInstance` 管道名，同用户未打包进程可从 SCM 读取 `--pipe-name` 抢占该管道造成永久拒绝服务；`IsElevated` 仅判断 `TokenElevation != 0` 未验 `BUILTIN\Administrators`/`LocalSystem` 成员。应改为单实例持久管道 + `Disconnect()` 复用，并在同一客户端句柄上用 `CheckTokenMembership` 验权。
5. **`About` 页面 `async void` 缺少异常兜底导致进程崩溃**：[About.xaml.cs](../../ClashSharp/ClashSharp/View/About.xaml.cs#L31-L62)、[L126-L142](../../ClashSharp/ClashSharp/View/About.xaml.cs#L126-L142)、[AboutViewModel.cs](../../ClashSharp/ClashSharp/ViewModel/AboutViewModel.cs#L360-L376)。`PageLoadSession` 未传入 `errorSink`，`LoadCoreStatusAsync` 未捕获 `mihomo.exe -v` 抛出的 `Win32Exception`/`IOException`/`UnauthorizedAccessException`；`OpenProxyInformationButton_Click` 无 `try/catch` 与取消令牌保护（`Links`/`Profiles`/`Rules`/`Statistics` 也应统一向 `PageLoadSession` 传入 `errorSink`）。
6. **数据代指针 `current.json` 损坏时隐藏恢复按钮**：[GenerationRecoveryDataStartupStep.cs](../../ClashSharp/ClashSharp/AppHost/Startup/GenerationRecoveryDataStartupStep.cs#L19-L24)、[DataGenerationStartupStep.cs](../../ClashSharp/ClashSharp/AppHost/Startup/DataGenerationStartupStep.cs#L49-L50)、[MainWindow.xaml.cs](../../ClashSharp/ClashSharp/MainWindow.xaml.cs#L251-L253)。损坏指针返回 `"data-generation.pointer_unavailable"`，与显示“保留现有数据并重新开始”按钮所需的 `"data-generation.recovery_required"` 不匹配；另 `bootstrap.InitializeAdmittedAsync` 位于 `try/catch` 之外，失败同样无恢复按钮。
7. **`--restore-proxy-on-startup` 在数据代初始化前写日志抛出未捕获 `DataGenerationManagerException`**：[ClashSharpAppHostFactory.cs](../../ClashSharp/ClashSharp/AppHost/ClashSharpAppHostFactory.cs#L71)、[StartupRestoreFallbackStep.cs](../../ClashSharp/ClashSharp/AppHost/Startup/StartupRestoreFallbackStep.cs#L37-L53)、[GenerationLogStorage.cs](../../ClashSharp/ClashSharp/AppHost/Data/GenerationLogStorage.cs#L29-L34)。order 200 早于 order 225，首次运行或搁置恢复后记录失败日志会在 L39 与 L48 二次抛出 `Uninitialized` 逃逸。
8. **`LogStorageService.DisposeCoreAsync` 未捕获 `SQLITE_FULL` / `SQLITE_CORRUPT`，阻断「清除所有数据」自救**：[LogStorageService.cs](../../ClashSharp/ClashSharp/Service/LogStorageService.cs#L110-L129)、[App.xaml.cs](../../ClashSharp/ClashSharp/App.xaml.cs#L666-L674)、[L796-L805](../../ClashSharp/ClashSharp/App.xaml.cs#L796-L805)。磁盘满或库损坏残留 `_pendingLogs` 时，宿主销毁阶段 `WriteLogs(null)` 抛异常会导致 `CompleteDataMaintenanceAsync` 跳过 `ClearLocalFilesAsync()`。
9. **卸载前网络恢复门禁遗漏 WinINet 系统代理，且退役账号卸载跳过恢复门禁**：[WindowsInstallerParentEngine.cs](../../ClashSharp/ClashSharp.Installer.Windows/Execution/WindowsInstallerParentEngine.cs#L206-L237)、[L387-L397](../../ClashSharp/ClashSharp.Installer.Windows/Execution/WindowsInstallerParentEngine.cs#L387-L397)、[WindowsInstallerUserSetup.cs](../../ClashSharp/ClashSharp.Installer.Windows/Execution/WindowsInstallerUserSetup.cs#L29-L62)、[WindowsNetworkDiagnosticService.cs](../../ClashSharp/ClashSharp/Service/WindowsNetworkDiagnosticService.cs#L211-L227)。常规卸载仅检查 `WindowsNetworkMutationJournal.json` 未还原 `WindowsProxyMutationJournal.json`；退役账号卸载未调用 `RestoreNetworkBeforeRemovalAsync`。
10. **6 语用户指南与提交 `53bdfb6f` 及 Mihomo v1.19.34 实际行为矛盾**：`docs/guides/{en,zh-Hans,zh-Hant,ko,ru,fa}/` 下的 `subscriptions.md`、`faq.md`、`network.md` 仍宣称测速仅做 TCP 握手、仍列已移除的 `relay` 组、仍写 TUN 模式拒绝含 `dns.listen` 配置并需手工删改。

## 四、P2 中优先级问题

| 编号 | 领域 | 位置 | 问题摘要 |
| :--- | :--- | :--- | :--- |
| P2-1 | 服务 IPC | [MihomoServiceControllerBroker.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceControllerBroker.cs#L383-L409) | `GetProxyRuntimeAsync` 缺序列化字节守卫，CJK/Emoji 节点名经 `\uXXXX` 转义可能突破 1 MiB 帧上限中断代理页与恢复（日志缓冲同理）。 |
| P2-2 | YAML 改写 | [MihomoRuntimeConfigurationBuilder.cs](../../ClashSharp/ClashSharp/Service/MihomoRuntimeConfigurationBuilder.cs#L325-L496)、[ProfileCatalogService.LocalBundle.cs](../../ClashSharp/ClashSharp/Service/ProfileCatalogService.LocalBundle.cs#L79-L81)、[MihomoYamlSemanticValidator.cs](../../ClashSharp/ClashSharp/Service/MihomoYamlSemanticValidator.cs#L217) | `PlainScalar` 键匹配不识别 `!!str` 带标签键名，会绕过 TUN `dns.listen` 剥离或产出重复键；`ConfineDnsListenerToLoopback` 漏端口 `0`；语义校验拒绝 `dns.enable: True`/`yes`。 |
| P2-3 | 节点测速/统计 | [ProxyLatencyService.cs](../../ClashSharp/ClashSharp/Service/ProxyLatencyService.cs#L115-L118)、[AppDataGenerationRepositories.cs](../../ClashSharp/ClashSharp/AppHost/Data/AppDataGenerationRepositories.cs#L48-L49)、[LogStorageService.Statistics.cs](../../ClashSharp/ClashSharp/Service/LogStorageService.Statistics.cs#L210-L235)、[TrayStatusService.cs](../../ClashSharp/ClashSharp/Service/TrayStatusService.cs#L79-L81)、[ProxiesViewModel.cs](../../ClashSharp/ClashSharp/ViewModel/ProxiesViewModel.cs#L545-L571) | Provider 节点按 `"provider / node"` 入库但托盘按原名查不到；同时向 `NodeTrafficStats` 写入零流量脏行（且未 `.Trim()`）；停用态测速入库到 `"unknown"` profile；`ExpandProviderMembers` 每次刷新清零已测延迟。 |
| P2-4 | 网络/SSRF | [SubscriptionHttpTransport.cs](../../ClashSharp/ClashSharp/Service/SubscriptionHttpTransport.cs#L51-L67)、[DashboardNetworkProbe.cs](../../ClashSharp/ClashSharp.Infrastructure/Networking/DashboardNetworkProbe.cs#L39-L61) | 订阅重定向未拦截回环/链路本地/私网目标；`DashboardNetworkProbe` 允许 HTTPS→HTTP 降级重定向与 Cookies，且 `ProxyServer` 带协议头时拼接失败。 |
| P2-5 | 备份导入/导出 | [GenerationDataCandidatePreparer.cs](../../ClashSharp/ClashSharp/AppHost/Data/GenerationDataCandidatePreparer.cs#L108-L121)、[MihomoUserFilePolicy.cs](../../ClashSharp/ClashSharp.Core/Data/MihomoUserFilePolicy.cs#L10-L35) | 导入旧 `SettingsAndProxyConfiguration` 备份会残留当前代孤儿配置/凭据文件；导出未排除 `history/.pending`。 |
| P2-6 | Win32 托盘 | [MainWindow.xaml.cs](../../ClashSharp/ClashSharp/MainWindow.xaml.cs#L1225-L1260)、[SystemTrayService.cs](../../ClashSharp/ClashSharp/Service/SystemTrayService.cs#L203-L278) | `WindowProc`/`ShowContextMenu` 缺托管异常边界、数据维护期未屏蔽、嵌套循环后未复查 `_disposed`、`HMENU` 缺 `finally` 释放、缺 `WM_NULL` 投递。 |
| P2-7 | SQLite 维护 | [LogStorageService.Traffic.cs](../../ClashSharp/ClashSharp/Service/LogStorageService.Traffic.cs#L35-L103)、[LogStorageMaintenance.cs](../../ClashSharp/ClashSharp/Service/LogStorageMaintenance.cs#L102-L118)、[LogStorageService.Export.cs](../../ClashSharp/ClashSharp/Service/LogStorageService.Export.cs#L67-L73) | 90 天清理后 `VACUUM` 失败可令已提交采样报错，且 6 小时退避在清理前即推进；`ReaderDrainScope.Dispose` 与导出清理缺次生异常保护。 |
| P2-8 | 波斯语 RTL | [MasterControlDiagnosticsPresenter.cs](../../ClashSharp/ClashSharp/Presentation/Dialogs/MasterControlDiagnosticsPresenter.cs#L218-L223)、[ConnectionTestResultsPanel.cs](../../ClashSharp/ClashSharp/Presentation/Layout/ConnectionTestResultsPanel.cs#L50-L75) | 延迟弹窗手动翻转 `TextAlignment` 造成 WinUI 3 RTL 双重翻转；连接测试 URL 列强制 LTR+Left 在 RTL 第 0 列内贴近中缝。 |
| P2-9 | 看门狗恢复 | [RecoveryWatchdogRunner.cs](../../ClashSharp/ClashSharp.RecoveryWatchdog/RecoveryWatchdogRunner.cs#L42-L68) | 父 PID 被提权/SYSTEM/PPL 进程复用时读取 `StartTime` 抛出未捕获 `Win32Exception(ERROR_ACCESS_DENIED)`，导致看门狗退出而放弃代理恢复。 |
| P2-10 | 签名吊销 | [WindowsInstallerExecutableTrustVerifier.cs](../../ClashSharp/ClashSharp.Installer.Windows/Machines/WindowsInstallerExecutableTrustVerifier.cs#L270-L328) | `WinTrustData.RevocationChecks` 默认 `WTD_REVOKE_NONE`，虽映射 `CERT_E_REVOKED` 但跳过检查（影响 `SystemTrustOnly` CA 档位）。 |
| P2-11 | CI 与文档工程 | [security-audit.yml](../../.github/workflows/security-audit.yml#L53)、[release-preflight.yml](../../.github/workflows/release-preflight.yml#L66)、[config.yml](../../.github/ISSUE_TEMPLATE/config.yml#L7)、[CHANGELOG.md](../../CHANGELOG.md#L14)、[ci.yml](../../.github/workflows/ci.yml#L17-L336)、[ProductCiRun.psm1](../../eng/ProductCiRun.psm1#L16-L34)、[release.md](../guides/release.md#L70) | Go 工具链漂移（`1.27.3` vs `1.27.5`）；Issue 模板 `#faq` 断链；`CHANGELOG.md` 英文模式名与 UI/README 不一致；`ci.yml` 未跑 `Test-ReadmeMedia.ps1` 且缺 `timeout-minutes`/`persist-credentials: false`；`ProductCiRun.psm1` 必检步骤列表陈旧；`release.md` 升版清单漏列多处硬编码 `1.0.0`。 |

## 五、P3 低优先级项

- **MCP "Show" 文本框 `Ctrl+C` 绕过私密剪贴板**：[McpConfigurationPresenter.cs](../../ClashSharp/ClashSharp/Presentation/Dialogs/McpConfigurationPresenter.cs#L16-L85) 未拦截 `CopyingToClipboard`，与 [SECURITY.md](../../SECURITY.md#L40) 描述存在细微出入。
- **卸载后偶发自竞态（`installer.application_running`）**：[WindowsInstallerParentEngine.cs](../../ClashSharp/ClashSharp.Installer.Windows/Execution/WindowsInstallerParentEngine.cs#L387-L408) 与 [WindowsPackageProcessInspector.cs](../../ClashSharp/ClashSharp.Installer.Windows/Packages/WindowsPackageProcessInspector.cs#L138-L183) 在退出瞬态将 `ERROR_INVALID_PARAMETER (87)` 归为 `Uncertain`。
- **启动早期 `WM_ENDSESSION` 空窗与零星 `async void`**：[MainWindow.xaml.cs](../../ClashSharp/ClashSharp/MainWindow.xaml.cs#L1238-L1241)（order 450–600 期间 `_runtime` 尚为 `null`）；[MasterInfoTilePointerReorder.cs](../../ClashSharp/ClashSharp/Presentation/Layout/MasterInfoTilePointerReorder.cs#L219-L253) 与 [McpConfigurationPresenter.cs](../../ClashSharp/ClashSharp/Presentation/Dialogs/McpConfigurationPresenter.cs#L72-L94) 建议补齐非致命 `catch`。
- **其他清理项**：`Reload` 15.3s 上限与管道 5s 超时不匹配（[MihomoChildSupervisor.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoChildSupervisor.cs#L91-L92)）；看门狗与代理日志存储缺少长度上限和重解析点检查（[RecoveryWatchdogProtocol.cs](../../ClashSharp/ClashSharp.RecoveryWatchdog/RecoveryWatchdogProtocol.cs#L163-L180)、[WindowsProxyMutationJournal.cs](../../ClashSharp/ClashSharp/Service/WindowsProxyMutationJournal.cs#L142-L172)）；[MihomoServiceConfigurationTrustValidator.cs](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceConfigurationTrustValidator.cs#L344-L565) 存在未调用死代码；UI 多文件导入不支持子目录（[Profiles.xaml.cs](../../ClashSharp/ClashSharp/View/Profiles.xaml.cs#L120-L162)）；[.gitignore](../../.gitignore#L39-L43) 的 `**/packages/*` 误匹配 `ClashSharp.Installer.Core/Packages/`；[Package.appxmanifest](../../ClashSharp/ClashSharp/Package.appxmanifest#L43-L44) `MaxVersionTested="10.0.26226.0"` 为非 GA 构建号；[About.xaml](../../ClashSharp/ClashSharp/View/About.xaml#L98-L101) 可补充 AGPL-3.0 无担保声明与 `LICENSE` 直链；[Update-Mihomo.ps1](../../Tools/Update-Mihomo.ps1#L240-L241) 模板文字与安全重编不符；[docs/README.md](../README.md#L5) 基线滞后。

## 六、已验证过关的核心基线

- **MCP 服务器**：默认关闭、严格绑定 `127.0.0.1`、精确校验 `Host`/`Origin`、256-bit 随机令牌 + 常量时间比较 + `CurrentUser` DPAPI 代级熵加密、全部 20 工具闭合参数校验与逐层权限开关、敏感数据脱敏与 Kestrel 限流均完全符合 [SECURITY.md](../../SECURITY.md)。
- **Mihomo 子进程与控制器隔离**：挂起创建 + `KILL_ON_JOB_CLOSE` Job + 显式句柄白名单、`LISTEN_NAMEDPIPE_SDDL = D:P(A;;GA;;;SY)`、每代随机控制器管道与密钥、发包前核验 `GetNamedPipeServerProcessId`。
- **安装器 UAC 与证书账本**：主程序 `asInvoker`、提权助手自检管理员身份与嵌入式 Authenticode 指纹钉扎、父进程镜像校验、载荷重解析点锁定与 ZIP 二次哈希、证书安装/保留/卸载归属账本逻辑严密。
- **签名身份、工作流钉扎与本地化**：自签名证书主体/指纹/到期日与版本矩阵全仓库一致；全部 9 个工作流 `uses:` 钉死 40 位 Commit SHA 且无脚本注入；1,211 份生产 `.cs` 无 UI 线程死锁；触发器防循环机制完备；8 语言词条与占位符完整对齐。

## 七、建议收口顺序

1. **安全与红灯止血**：升级 `YamlDotNet` 至 `18.1.2` 恢复 CI 绿灯；处理 P0-2 局域网门户逻辑；修补 `MihomoService` 的 P0-3 三处绕过、P1-1 合并键预算、P1-2~P1-4 策略与管道加固。
2. **核心体验与稳定性**：修复 P0-4 默认 TUN 测速 `TimeoutException`、P0-5 全接管 provider 路由选择、P1-5~P1-9 崩溃与恢复路径及 P2-1~P2-9。
3. **隐私脱敏、合规与定版**：落实 P0-6 敏感跟踪内容清理与 P0-7 GeoData 合规决策；同步 6 语指南（P1-10）、CI 与发布文档细节（P2-11），定版 `CHANGELOG.md` 并移除预发布横幅。
4. **最终候选统一复验**：在同一最终提交上重跑全量 CI、`security-audit.yml`、`release-preflight.yml`、长期签名打包及干净沙盒安装/升级/卸载与真实订阅验收。
