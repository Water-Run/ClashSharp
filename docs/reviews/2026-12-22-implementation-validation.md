# Clash# 1.0.0 首轮修复与验证

2026-12-22 · 基于 main 的 `6808a640` 工作树 · .NET SDK 10.0.403 · Release x64

[原始缺口](./2026-12-22-release-gaps.md)与[110 个场景](./2026-12-22-acceptance-matrix.md)保留修复前的结论。下表记录本轮已落实的部分。没有据此放行正式版本。

## 修复记录

| 对应用例 | 落实内容 | 仍需注意 |
| --- | --- | --- |
| B01–B05、C02 | [订阅传输](../../ClashSharp/ClashSharp/Service/SubscriptionHttpTransport.cs)统一发送 `ClashSharp/<版本>`，包括重定向、检查与本机代理拒绝后的直连。支持 gzip、deflate、Brotli，按解压后的流限制大小。普通 HEAD 不支持或返回 403 时可用 GET 检查。首次成功导入时可采纳有效的小时数建议。 | 保留 TLS 校验、总超时、4 MiB 读取上限。临时入口不自动追加 GET。尚未增加用户自定义请求标识和下载通路编辑器。 |
| B11、C01、C08–C10 | 地址列表只显示来源，编辑时保留原文。更换地址清除上次成功时间和用量。相邻相同内容且上一份历史仍完好时复用历史。删除配置时停更关联链接，仍允许人工使用。HTTP 410 保留旧配置并暂停更新。 | 历史不会追溯清理所有旧重复项。链接、导入文件和完整备份仍可能含敏感信息。 |
| C07、E01–E05 | [订阅更新检查](../../ClashSharp/ClashSharp/Service/ProfileRoutePolicy.cs)在提交前拦截已工作来源失去节点、规则或代理目标的已验证情形。只限网络替换，不阻止用户还原版本。全局模式区分用户已存偏好、显式配置默认与自动生成的 GLOBAL。未保存且无显式 GLOBAL 时优先寻找能通向代理的配置目标。 | 结构检查不能证明每个远端都在线。用户主动配置纯直连与明确保存 DIRECT 仍受尊重。 |
| D01、D05、F05 | 文件选择器及拖放接受一份主配置和用户同时选择的 YAML 依赖，导入为自包含副本。缺少文件时明确失败。预览展开合并键和内联提供者成员。 | [多文件导入](../../ClashSharp/ClashSharp/Service/ProfileCatalogService.LocalBundle.cs)只读取手选文件，不跟随 YAML 打开任意路径。每批最多 64 个文件，总内容及合成结果均有 4 MiB 上限。未支持二进制 MRS 打包或外部文件自动监听。 |
| E05、E07、F01–F06 | 主控和托盘规则模式按已验证配置的 MATCH 目标或默认 DIRECT 显示兜底。不可选组禁用操作。代理页可从运行时读取提供者成员。内核活动时用[单节点 HTTPS 测速](../../ClashSharp/ClashSharp/Service/ProxyLatencyService.cs)，空闲时按入口去重测 TCP，并发上限 6。服务接收限定节点和来源的类型化请求，测试目标固定。健康数据库按配置和节点隔离。 | 测速不调用会清除固定项的组接口。超过 IPC 上限会保留摘要。旧健康数据不分配给任意配置。旧连接默认不强制关闭。 |
| G01–G05 | [局域网门户检查](../../ClashSharp/ClashSharp/Service/LanPortalDiscovery.cs)在后台检查已保存短链来源、配置的私网 IPv4 和 `yy-lan-vpn.local`，响应须符合产品头、JSON 格式与健康状态。提示可关闭，仅由用户点击打开。启动、网络地址变化和定时复查均受窗口生命周期约束。 | 若局域网没有发布该名称且没有已保存短链，可在启动进程环境以 `CLASHSHARP_LAN_PORTAL` 提供私网 IPv4，不带协议和端口。不会扫描整个子网。健康响应仅用于提示可达，不校验用户身份。 |
| G03、G06–G08 | 已知私网端口 26952 的 `/sub/<令牌>` 链接默认停更，不经系统 HTTP 代理取用。生成 TUN 副本时移除 `dns.listen` 及监听路由标记，不改订阅源文件，服务端仍拒绝独立 DNS 监听。 | 浏览器自身可能仍受系统代理影响。忽略 HTTP 代理也不保证能绕过整机 TUN。采用已知门户地址实测了匿名检查，未改用户的 DNS、环境变量或代理设置。 |

## 验证依据

本地锁定还原和 Release x64 全解决方案构建完成，零警告、零错误。已逐份读取四个 TRX 的计数及结果条目。变更范围的 `dotnet format --verify-no-changes` 和 `git diff --check` 通过。

| 套件 | 通过 | 失败 | 跳过 |
| --- | ---: | ---: | ---: |
| 主应用 | 7,769 | 0 | 0 |
| 安装器核心 | 4,303 | 0 | 0 |
| 安装器展示层 | 409 | 0 | 0 |
| Windows 适配器 | 1,848 | 0 | 9 |
| 合计 | **14,329** | **0** | **9** |

跳过的是要求提权或一次性测试机的目录清理、证书存储用例。以下额外验证与表中计数分开。沙盒等待合成上游发出就绪信号后，两个目标均一次成功，退出前后接口数一致。联网抽测中也遇到八戒个别节点超时和魔戒一轮 DNS 解析失败，后者切换策略后成功。

- [订阅和门户回归](../../ClashSharp/ClashSharp.Tests/Unit/AppServices/SubscriptionReadinessTests.cs)、[内核文件导入](../../ClashSharp/ClashSharp.Tests/Integration/SubscriptionNativeImportTests.cs)、[节点测速](../../ClashSharp/ClashSharp.Tests/Unit/Services/ProxyLatencyServiceTests.cs)、[选组](../../ClashSharp/ClashSharp.Tests/Unit/Services/ProxySelectionServiceTests.cs)、[服务经纪器](../../ClashSharp/ClashSharp.Tests/Unit/MihomoService/MihomoServiceControllerBrokerTests.cs)覆盖关键分支。
- 使用独立回环端口、应用配置事务与随包内核，21 项对照通过。正常代理与明确直连返回不同响应。模拟调度下载的空列表、仅 DNS、规则消失、损坏 YAML 均保留原代理。手选依赖、重启、删除后不重建、配置间延迟隔离均另有测试。
- 独立 Windows 桌面上的 WinUI 原生探针 16 项通过，含订阅、选组、列表、设置、多语言和窗口关闭。这组探针未模拟实体输入，未覆盖所有新增控件的手工体验。
- Windows 沙盒内用产品运行配置生成器和服务材料生成器生成受控副本，以 SYSTEM 启动随包内核。对照输入含独立 DNS 监听，最终运行时不开放该监听和混合端口。客户端禁用显式 HTTP 代理，两个合成请求分别命中 IP-CIDR 与 DOMAIN 并到达测试上游。活动接口数从 2 增至 3，停止后恢复为 2。已关闭沙盒。此验证未通过正式 Setup 和 SCM 安装事务。
- 绿机真实门户健康检查已通过。网关生成配置的下载及过期过程由回环服务回放，用户凭据走真实网关验证了 SOCKS5 转发。八戒、魔戒采用正常请求路径验证导入、重开与更新，分别取得 13 项与 1,352 条规则、30 项与 3,852 条规则。全局路径均曾由实际连接记录确认经代理返回 200。另以兼容标识取魔戒 Hysteria2 样本，三项中两项 HTTPS 测速成功。不同轮次出现过握手、解析或上游超时，不作为长期可用率证据。

## 发布前剩余工作

保留 [验收清单](./2026-12-22-acceptance-matrix.md) 中尚未覆盖的场景，特别是新旧服务组合、实体键盘和辅助功能、WSL 与商店真实联网、睡眠唤醒、长时运行、签名包升级卸载和真实短链二次验证。尚未发布、推送或替换当前开发机安装。
