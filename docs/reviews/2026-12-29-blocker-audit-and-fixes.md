# Clash# 历史审计阻断项全量盘点与深度修复记录

- **审查基线**：`main@fef7365e`（Windows x64，固定 `.NET 10.0.403`）
- **汇总来源**：[生产就绪审查](2026-12-12-production-readiness-review.md)、[首轮修复与缺口](2026-12-22-release-gaps.md)、[发布前深度审查](2026-12-25-pre-release-audit.md)、[独立安装器首发待验项目](2026-12-27-release-gaps.md) 及 [稳定化账本](../architecture/stabilization-ledger.md)
- **本轮范围**：逐条回读源码验证所有历史阻断项的真实状态，对当前 `HEAD` 仍未闭合或存在边界缺陷的代码、安全、可靠性、诊断与文档问题执行深度优化与回归测试补齐；不改动宿主机安装状态、不生成正式签名、不公开发布。

---

## 一、历史审计阻断项全量盘点

### 1.1 已在基线 `fef7365e` 闭合的历史阻断项（本轮逐条源码复核确认）

| 来源编号 | 议题摘要 | 核实结论 |
| --- | --- | --- |
| 2026-12-25 P0-1 | `YamlDotNet 18.1.0` 高危漏洞（`GHSA-r5w3-c3gf-w53h`）致 CI 失败 | **已闭合**：已升级至 `18.2.0`（锁定文件同步），并经 `fef7365e` 完整产品 CI / CodeQL / 安全审计通过。 |
| 2026-12-25 P0-2 | 硬编码私有局域网门户探测 | **已闭合**：已改为读取本机默认网关与配置端口探测。 |
| 2026-12-25 P0-3 | LocalSystem 服务三处信任边界绕过 | **已闭合**：服务侧拒绝 `type: http` 远端代理源、规范化键名校验、受控大小写与合并键展开。 |
| 2026-12-25 P0-4 | TUN 测速并发饿死单实例命名管道 | **已闭合**：已切换为受限并发并做通道/超时隔离。 |
| 2026-12-25 P0-5 | 全接管模式 provider / 冷启动路由误杀 | **已闭合**：已通过 `ProfileRoutePolicy` 与 `ProxySelectionService` 修正。 |
| 2026-12-25 P0-7（GeoData 部分） | GeoData 过期与许可证合规 | **已闭合**：已更新至 DB-IP Lite + v2fly 并同步第三方声明与离线测试；仅剩 `Unreleased` 正式定版门禁（归入 R2）。 |
| 2026-12-25 P1-1..P1-10（主体） | 订阅更新原子性、服务停止释放证明、安装链接审核、限流等待等 | **主体已闭合**：仅 `P1-3` 在根级 `tls.private-key` 存在大小写/别名遗漏，已于本轮补齐。 |
| 2026-12-25 P2-1、P2-3..P2-11 & P3 全部 13 项 | 资源边界、日志/历史/代理回滚、多语言与 UI 细节 | **已闭合**：仅 `P2-2` 在非特定 YAML `!` 标签键上留有边界缺口，已于本轮补齐。 |

### 1.2 本轮定位并深度修复的阻断与残留缺口

| 维度 | 来源编号 | 本轮发现的具体缺口 | 修复方式与主要文件 |
| --- | --- | --- | --- |
| 服务 IPC 与健康检查 | 2026-12-27 R3 / 边界 1 | ① `MihomoServiceIpcResponse.ValidateFor` 拒绝旧版 v4 服务返回的 `service.ipc.protocol_incompatible` 响应，导致明确的版本不兼容诊断坍缩为通用帧错误；② `ApplyNetworkSettingsConfigurationAsync` 在服务停止或 IPC 协议不兼容时未提前快速失败；③ `NetworkTakeoverService` 在已安装服务故障回退系统代理时仍显示“服务未安装”；④ `StartupCheckService` 仅判断 `IsInstalled` 即报告健康，未校验 `IsScmRunning` 与 `IpcFailureCode`。 | 放行 `service.ipc.protocol_incompatible` 的跨版本关联响应并补充独立诊断映射；在代际晋升与停止应用内核前拦截不健康/不兼容服务；区分“未安装”与“不可用”回退提示及启动检查三态（已停止/版本不兼容/IPC 不可用），8 种语言目录全部补齐 8 个新键。<br>文件：`MihomoServiceIpcResponse.cs`、`RuntimeFailureDiagnostics.cs`、`NetworkTakeoverService.cs`、`NetworkTakeoverService.NetworkSettings.cs`、`StartupCheckService.cs`、`LocalizationResources.*.cs`。 |
| TUN 节点源与路由/YAML 安全 | 2026-12-25 P1-3、P2-2；2026-12-27 P1 | ① 根级 `tls:` 校验只检查精确小写 `"key"`，遗漏 `private-key` / `Private_Key` / `KEY`；② `NormalizeTaggedKeys` 只处理 `!!str` 遗漏非特定 `!` 标签键；③ `NormalizeProviderFields` 遗漏大写 `Interval`；④ 应用重启后 `_tunProviderSchedule` 内存调度表为空，导致自动与手动 TUN 节点源刷新失效；⑤ 远端节点源含 YAML 合并键（`<<:`）会被服务侧拒收；⑥ 多源到期刷新时单源失败会阻断同批其他到期源刷新，且缺乏无 `Retry-After` 时的本地指数退避与时钟回拨防冻结保护；⑦ `ProfileRoutePolicy` 对 `SUB-RULE` 盲目放行、未静态评估内联/本地节点的 `filter`/`exclude-filter`/`exclude-type`，且 `MihomoRuleSyntax` 的 `no-resolve`/`src` 选项区分大小写；⑧ 订阅下载嵌套异常可能丢失 HTTP 410 与 429/503 `Retry-After`。 | 根级 `tls:` 改用键规范化拦截 `key` 与 `private-key`；`NormalizeTaggedKeys` 同步剥离 `!` 标签；规范化 `interval`；`CoreConfigurationService` 增加惰性重启水合（带哈希防重复读盘）；`TunProxyProviderSnapshot` 在应用侧受控展开合并键后走严格策略校验，支持多源隔离回退与本地指数退避（15 分钟至 6 小时，兼容 `Retry-After` 上限 24 小时）；`TunProviderSchedule` 增设时钟回拨保护；`ProfileRoutePolicy` 补齐 `sub-rules` 图遍历、组级正则/类型过滤（250ms 超时保护）与不区分大小写规则选项；`ProfileCatalogService` 递归提取 `SubscriptionDownloadException`。<br>文件：`MihomoServiceConfigurationTrustValidator.cs`、`MihomoYamlSemanticValidator.cs`、`MihomoRuntimeConfigurationBuilder.cs`、`MihomoRuleSyntax.cs`、`ProfileRoutePolicy.cs`、`TunProviderSchedule.cs`、`TunProxyProviderSnapshot.cs`、`CoreConfigurationService.cs`、`CoreConfigurationService.ProviderRefresh.cs`、`ProfileCatalogService.SubscriptionImport.cs`。 |
| 休眠唤醒、网卡恢复与子进程稳定性 | 2026-12-27 边界 2 / P1 长期运行 | ① 系统休眠唤醒（`WM_POWERBROADCAST`）和网卡地址/可用性变化（`NetworkChange`）无法立即唤醒处于长间隔等待的订阅刷新与触发器调度；② `SubscriptionHttpTransport` 使用无连接池寿命上限的 `HttpClientHandler`，网络切换/DNS 变更后易复用陈旧 TCP 连接；③ `MihomoChildSupervisor` 的异常退出重启配额永不重置，长期运行数周内累计 3 次孤立崩溃即永久进入 `restart_exhausted`。 | `SupervisedLoop` 增加线程安全 `SignalWake()`，`TriggerScheduler` 增加 `SignalPeriodicWake()`，`MainWindow` 监听 `PBT_APMRESUMEAUTOMATIC` / `PBT_APMRESUMESUSPEND`，`MainWindowComposition` 订阅 `NetworkChange`（5 秒防抖、释放时解绑）；`SubscriptionHttpTransport` 改为 `SocketsHttpHandler`（连接池寿命 2 分钟、空闲超时 30 秒）；`MihomoChildSupervisor` 引入可测试 `TimeProvider`，持续健康运行满 5 分钟后自动清零 `_unexpectedRestartCount`。<br>文件：`SupervisedLoop.cs`、`TriggerScheduler.cs`、`ProfileSubscriptionScheduler.cs`、`MainWindow.xaml.cs`、`MainWindowComposition.cs`、`SubscriptionHttpTransport.cs`、`MihomoChildSupervisor.cs`、`MihomoChildSupervisor.UnexpectedExit.cs`。 |
| 安装器 AppX 韧性、代理还原与触发器保留策略 | 2026-12-27 R5、R7；2026-12-12 D-3 | ① `WindowsPackageManagerFacade` 长期缓存单个 `PackageManager` 实例，AppXSvc 重启后易残留失效 RPC 代理且未显式检查 `DeploymentResult.ExtendedErrorCode`；② 共享框架在 `0x80073CFB` 去依赖重试期间若被 AppXSvc 异步 GC 移除触发 `0x80073CF3`，原实现直接失败；③ 预检读取依赖包指纹期间若遇到目录已被异步回收抛出 `DirectoryNotFoundException`/`FileNotFoundException` 会误报故障；④ 外部应用已接管所有代理字段时 `WindowsProxyOwnershipRestorer` 仍会执行冗余写回；⑤ `SqliteTriggerRepository` 已终结执行记录与诊断表无限增长（`2026-12-12 D-3`）。 | 每次部署/移除创建新的 `PackageManager` 并校验 `ExtendedErrorCode`；在 `0x80073CFB → 0x80073CF3` 精确两步竞态中重新核验后携依赖重试一次（严守单次普通失败不重试契约）；预检对依赖目录消失复查包目录，确认已回收才放行、否则仍故障关闭；代理还原在 `merged == current` 时跳过注册表写入；SQLite 触发器仓储增加原子终态裁剪（保留最近 1,000 条完全终结执行并级联清理 outbox/handoffs，保留最近 500 条诊断，启动及每 64 次终态跃迁自动执行，绝不触碰活跃执行与 `trigger_states`）。<br>文件：`WindowsPackageManagerFacade.cs`、`WindowsCurrentUserPackageStoreAdapter.cs`、`WindowsPackageDeploymentPreflight.cs`、`WindowsProxyOwnershipRestorer.cs`、`SqliteTriggerRepository.cs`、`SqliteTriggerRepository.Executions.cs`。 |
| 配置激活诊断、订阅拒绝原因与 RTL 对齐 | 2026-12-12 D-4、D-5；2026-12-22 界面细节 | ① 配置切换失败仅返回 `bool`，用户看不到具体稳定故障码（如 `[configuration.tun_policy_unsupported]`）；② 订阅导入将 YAML 语法错、缺少配置段与服务策略拒绝混作通用错误；③ `ConnectionTestResultsPanel` 延迟列在 RTL 布局下表头与数值对齐不一致。 | 引入 `ProfileActivationResult` 贯穿运行时至 `ProfilesViewModel`（保留兼容方法以不破坏架构测试）；引入 `MihomoConfigurationFailure` 保持 `ArgumentException` 精确运行时类型同时区分 YAML 语法与配置结构错误，同步透传 `RuntimeFailureDiagnostics` 稳定故障码；统一延迟列表头与数据列尾对齐。<br>文件：`ProfileActivationResult.cs`、`MihomoConfigurationFailure.cs`、`IProfileCatalog.cs`、`ProfileCatalogService*.cs`、`GenerationProfileRuntime.cs`、`GenerationProfileCatalog.cs`、`IProfileManagementCatalog.cs`、`ProfileManagementCatalogAdapter.cs`、`ProfilesViewModel.cs`、`SubscriptionFailureText.cs`、`ConnectionTestResultsPanel.cs`。 |
| 仓库卫生与文档同步 | 2026-12-25 P0-6；文档漂移 | 历史文档仍残留 2 处本机工作区绝对路径与 2 处旧开发证书 `PublisherId`；`CHANGELOG.md`、`2026-12-27-release-gaps.md` 与 `stabilization-ledger.md` 需同步本轮进展。 | 全面脱敏并经 `git grep` 核实零残留；同步更新 `CHANGELOG.md`、[首发待验项目](2026-12-27-release-gaps.md) 与[稳定化账本](../architecture/stabilization-ledger.md)。 |

---

## 二、仍待处理的延后项与发布运营门禁

### 2.1 按设计延后至 1.0.0 之后的低风险项

1. **SCM 服务命令行令牌传递（`2026-12-12 D-1`）**：`--ipc-token` 当前作为受保护服务启动参数传递。该问题在原审查中已定性为低危纵深防御项（服务边界另有 owner SID + 打包家族身份 + 命名管道 SDDL 校验），改动 SCM 命令行格式会影响安装器所有权契约与跨版本升级兼容矩阵，留待 1.0.0 后统筹迭代。
2. **Microsoft Store 分发（`R6`）**：已明确移出 1.0.0 首发范围，仅保留包族隔离与技术储备。
3. **逐条订阅自定义请求标识 / 独立下载路径（`2026-12-27 P2`）**：功能增强项，不阻塞 1.0.0。

### 2.2 仍需维护者与真机/云端执行的发布前门禁（不可由本地单测替代）

| 门禁 | 当前状态 | 关闭所需动作 |
| --- | --- | --- |
| **R1 同一最终提交的云端全量验收** | 待执行 | 本轮代码提交推送后，对拟发布的最终提交统一运行产品 CI、CodeQL、安全审计与 `release-preflight.yml`，核对全部工件摘要指向同一提交。 |
| **R2 正式发行签名与版本定版** | 待维护者决策 | 维护者确定正式发布日期（替换 `CHANGELOG.md` 中的 `Unreleased`），使用长期发行签名证书签名并加盖时间戳，核验归档与 SHA-256。 |
| **R3 / R4 / R5 / R7 真机与沙盒端到端实测** | 代码侧已加固，待真机复验 | 在干净 Windows 11 及 Windows Server 2025 环境使用最终正式包完成：旧版到新版升级与服务 v5 配套（R3）、已安装窗口全流程端到端交互（R4）、原有手动代理/PAC/自动检测还原复验（R5）、以及含共享框架异步回收场景的离线安装/修复/重装（R7），并复核跨休眠唤醒与外部可撤销 HTTPS 节点源刷新。 |
| **P0-6 Git 历史是否重写** | 工作树与 `HEAD` 已零残留 | 公开当前工作树及文档已清理全部本机路径与旧开发证书 `PublisherId`；若需从既有历史提交对象中彻底抹除旧记录，须由维护者评估是否执行 `git filter-repo` 及强制推送协调。 |

---

## 三、本轮本地全量验证记录

所有验证均在固定 `.NET 10.0.403` SDK 上对当前工作树直接执行（未引用历史 CI 代替当前改动）：

1. **Release x64 全方案构建**（`dotnet build ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore`，20 个项目）：**0 警告，0 错误**。
2. **代码格式检查**（`Platform=x64`，`dotnet format ClashSharp/ClashSharp.slnx --verify-no-changes --no-restore`）：**退出码 0，零差异**。
3. **四套 xUnit 完整回归测试**（含本轮新增的 16 组阻断项回归用例）：
   - `ClashSharp.Tests`（Release x64）：**8,074 通过，0 失败，0 跳过**（总计 8,074）
   - `ClashSharp.Installer.Tests`（Release AnyCPU）：**4,311 通过，0 失败，0 跳过**（总计 4,311）
   - `ClashSharp.Installer.Presentation.Tests`（Release AnyCPU）：**423 通过，0 失败，0 跳过**（总计 423）
   - `ClashSharp.Installer.Windows.Tests`（Release x64）：**1,895 通过，0 失败，9 跳过**（总计 1,904；9 项为非提权宿主机下按设计跳过的机器证书存储与受保护目录原生用例）
   - **四套合计**：**14,703 项通过，0 失败，9 项按宿主环境跳过**（总计 14,712 项）。
4. **脚本、文档与媒体核查**：
   - `./eng/Test-PowerShellSyntax.ps1`：PowerShell 7.6.11 与 Windows PowerShell 5.1 均解析 80 个脚本，**0 语法错误**。
   - `./eng/Test-ReadmeMedia.ps1`：6 语言主 README 及各 13 篇指南页共 **1,024 条图片路径全部验证通过**。
   - `git diff --check`：**0 行尾/空白告警**；脱敏项检索确认本机路径与旧开发证书 `PublisherId` 在工作树零残留。
5. **未执行项声明**：本轮未修改宿主机已安装的 Clash#、代理或系统服务；未生成正式签名发布包；未推送远端或触发云端工作流。
