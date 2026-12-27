# ClashSharp 开发文档

**Windows 原生Mihomo代理客户端**

**1.0.0 首发仅提供独立安装器，当前仍在验证。** 用户从 GitHub Releases 获取完整 Windows x64 ZIP，通过 `Setup.exe` 安装、更新、修复和卸载。系统代理和可选的透明代理（TUN）服务均在首发范围内。

- [首发待验项目](reviews/2026-12-27-release-gaps.md)列出内核、TUN、网络恢复和安装维护仍需取得的证据。[正式发布流程](guides/release.md)说明签名与交付步骤。
- [候选验收汇总](reviews/2026-12-27-release-gates.md)、[跨版本升级演练](reviews/2026-12-27-installer-upgrade.md)及[订阅、内核与 WinUI 3 验证](reviews/2026-12-27-subscription-runtime-validation.md)记录实测范围和限制。历次变更见[执行账本](reviews/1.0.0-execution-ledger.md)。
- [Microsoft Store 技术储备](reviews/2026-12-27-store-distribution.md)只供开发者研究包身份隔离和安装器兼容性。首发不提供商店下载，也不以商店上架为前提。

[上一轮修复和验证](reviews/2026-12-26-release-validation.md)记录了服务权限和离线输入等改动。早期验收文档中的测试主机、账号和订阅名称使用代称。

更新产品介绍和演示素材时，先读[README 配图与录屏规范](guides/readme-media.md)，逐项核对沙盒桌面、完整窗口、托盘入口和操作结果。

1.0.0 尚未公开发布。此前的手验包由 `71f35ffd` 构建，见[发布前检验](reviews/2026-12-20-pre-release-validation.md)中的候选身份、实测范围和剩余手验项。多次试装沿用同一版本号，请按提交和 SHA-256 区分安装包。追加的原生备份测试发现 GeoData 缓存超过导出上限，更新后的导入与导出会跳过运行缓存，保留用户配置和提供者文件。

内核沿用 12 月 19 日的安全更新，历史签名包仅用于匹配维护。可用 `gh workflow run release-preflight.yml --ref main -f security_only=true` 独立扫描内核。分阶段记录见[开发执行账本](reviews/1.0.0-execution-ledger.md)。

| 入口 | 用途 |
| --- | --- |
| [生产就绪审查与发布基建](reviews/2026-12-12-production-readiness-review.md) | 2026-12-12 独立审查结论、已修复的安全与可靠性问题、翻译复核、发布基建和待处理加固项 |
| [代理组选择、设置语言和关闭确认](reviews/1.0.0-execution-ledger.md#2026-12-12-代理组选择设置语言和关闭确认) | 2026-12-12 恢复开发后的修复、回归验证和实机验收范围 |
| [暂停检查点与缺口清单](reviews/2026-12-10-pause-checkpoint-and-gaps.md) | 2026-12-10 暂停时的源码与验证状态、待真机验收项、工程缺口和恢复顺序 |
| [发布级检验、缺口修复与文档](reviews/2026-11-10-release-pass.md) | 当前源码与候选、测试增长、两次实机验收、截图与 README、已知问题和剩余事项 |
| [Fluent 样式、交互与通知收敛](reviews/2026-11-04-fluent-production-pass.md) | 当前包、剪贴板根因、通知级别新策略、安装器调整与实机交付 |
| [磁贴、关于页与当前冻结](reviews/2026-11-03-tile-reorder-and-about.md) | 当前包、数据保护、用户暂停及未验收项目 |
| [手验反馈与通知覆盖清单](reviews/2026-11-02-manual-feedback-and-notification-matrix.md) | 当前修复范围、四档通知事件矩阵、实现和候选验证进度 |
| [干净环境 Setup 启动与指引](reviews/2026-11-02-installer-clean-start-and-guidance.md) | 当前修正版、无证书准备的实际安装及干净解压目录交接 |
| [验收机卸载与空间清理](reviews/2026-11-02-blue-uninstall-and-cleanup.md) | 当前未安装状态、唯一原始安装包及 C 盘空间 |
| [验收机部署与实机回归](reviews/2026-11-02-blue-deployment-acceptance.md) | 清理前的 17 项实机检查、真实修复与历史数据保护 |
| [安装选项风格统一](reviews/2026-11-01-installer-options-style.md) | 最新安装器布局、通知名称、推荐设置恢复与实机交付 |
| [基础导入与通知系统修正](reviews/2026-11-01-basic-workflows-and-notifications.md) | 本轮基础兼容、导入体验、通知级别覆盖与 Mihomo 升级进展 |
| [当前实现与开发计划](reviews/2026-11-01-development-status-and-plan.md) | 当前源码、已验候选、模块实现、验证结果、优先级和完成标准 |
| [1.0.0 执行账本](reviews/1.0.0-execution-ledger.md) | 持续追加实施结果、候选身份和验收证据 |
| [用户手验清单](reviews/2026-10-26-manual-handoff-checklist.md) | 冻结候选、用户检查项、数据保护与维护入口 |
| [验收范围与交付顺序](reviews/2026-10-26-validation-scope.md) | 既定 Server 2025 验收范围及用户反馈、修复、发布顺序 |
| [安装器构建说明](../ClashSharp/Installer/README.md) | 安装载荷、开发构建、正式入口和打包约束 |
| [Agent 接入指南](guides/native-agent.zh-CN.md) | MCP 客户端配置、权限和排障；另有 [English](guides/native-agent.md) |
| [正式发布流程](guides/release.md) | 定版、正式构建、生成发布资产与校验和、创建草稿 Release |
| [变更日志](../CHANGELOG.md) | 各版本的用户可见变化，正式发布说明从这里生成 |
| [安全策略](../SECURITY.md) | 私下报告漏洞、安全边界与下载校验 |
| [贡献指南](../CONTRIBUTING.md) | 开发环境、构建与测试命令、提交要求 |
| [编码约定](../CodingStyle.md) | 分层、生命周期、错误处理、文档和验证要求 |

## 历史资料

- `design/` 保存具体功能的设计决策。
- `reviews/` 保存按日期记录的审查与验收快照。旧文档中的待验项，应先与最新执行账本核对。
- [架构稳定化账本](architecture/stabilization-ledger.md)保存逐项关闭证据；其中的 Open 或 In Progress 不直接代表当前产品缺少该功能。
- `superpowers/` 保存早期架构方案与实施计划；继续开发以当前源码、现行计划及验收约定为准。

记录进展时区分源码实现、自动验证、指定候选实机验证和用户验收。仅执行文档范围检查的 CI 成功不能替代产品构建与测试，内部签名候选也不能代替正式发布。
