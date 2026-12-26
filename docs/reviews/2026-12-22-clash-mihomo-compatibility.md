# 经典 Clash、随包 Mihomo 与 Clash# 的兼容边界

[总评与修复顺序](./2026-12-22-release-gaps.md) · [客户端源码对照](./2026-12-22-client-source-audit.md) · [验收清单](./2026-12-22-acceptance-matrix.md)

## 版本和判定方法

经典基线为 [Dreamacro/clash v1.18.0](https://pkg.go.dev/github.com/Dreamacro/clash@v1.18.0)，从 [Go 模块源包](https://proxy.golang.org/github.com/%21dreamacro/clash/@v/v1.18.0.zip)读取，版本元数据记录提交 `fae10881b5c1d33cdf458391ce5e27cd49fa45d3`。本文的“经典”仅指这份开源实现，不包含 Premium 或其他衍生版。经典代码位置以下直接写模块内路径。

实际运行基线由 [Clash# 源材料清单](../../ClashSharp/Installer/source-materials.json#L1-L26)锁定。核对源码压缩包、2026-12-19 覆盖包和 EXE 的 SHA-256 均匹配。EXE 自报 `v1.19.34-clashsharp-security`，Windows amd64，Go 1.27.5，标签 `with_gvisor`。上游链接固定到 `0455d0d28c4526937380505153e65a843d8612e8`。覆盖包另含依赖和结构解码修改。这里记录实际随包程序的结果，不外推其他构建。

**判定顺序**　先看内核是否识别，再看应用生成的运行副本是否保留，再看 TUN 服务是否允许，最后看用户能否操作和确认实际出口。下表“保留”只描述配置生成阶段。字段通过语法检查不等于系统调用、远端协议、DNS 或网络分流已经验证。没有将 Android、Linux 路由能力列为 Windows 欠缺。

## 一、最容易误判的迁移项

| 现象 | 代码与实测 | 处理 |
| --- | --- | --- |
| 全局接管走直连 | 经典 `config/config.go:364,452` 与 [Mihomo 默认列表](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L893-L915)均从 DIRECT 开始。未显式声明 GLOBAL 时，[内核生成选择组](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L966-L990)，无有效选择时[退到首项](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/selector.go#L103-L111)。 | 显示最终出口。区分明确选择直连、无用户选择和原选择失效。 |
| 提供者指定了默认节点却被改回首项 | [Selector 初始化](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/selector.go#L118-L140)读取 `default-selected`。[Clash# 恢复](../../ClashSharp/ClashSharp/Service/ProxySelectionService.cs#L155-L181)在无持久化选择时一律使用首项。实测默认 Exit 被换成 DIRECT。 | 先验证本配置已保存选择，再尊重显式默认值。不要恢复另一配置的内核缓存。 |
| 缺失或空的文件提供者导致直连 | [空回退值](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/parser.go#L71-L84)默认 COMPATIBLE。[组成员为空](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/groupbase.go#L225-L230)返回该占位，实际是 [Direct](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outbound/direct.go#L96-L106)。本地同一请求，缺文件直连，明确设 `empty-fallback: REJECT` 返回 502，补回文件经代理。 | 先判断资源是否完整。不能把有占位项当成有出口，也不应无条件重写用户的回退策略。 |
| 规则没命中 | 经典 `tunnel/tunnel.go:432` 返回 DIRECT。[Mihomo](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/tunnel/tunnel.go#L654-L710)也有未命中直连路径。无规则样本在规则模式选组显示 Exit，实测直连。 | 预览最终规则，提示无匹配流量的走向。不能只检查组里有没有节点。 |
| 旧链式组 | 经典 `adapter/outboundgroup/parser.go:131` 创建 Relay。[随包实现明确拒绝](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/parser.go#L209-L220)，建议使用 `dialer-proxy`。应用仍有 [Relay 文案](../../ClashSharp/ClashSharp/Strings/Catalogs/LocalizationResources.SimplifiedChinese.cs#L131)和[指南条目](../../docs/guides/zh-Hans/subscriptions.md#L40)。 | 显示迁移指引。多跳顺序、UDP 和动态选组的语义必须另验，不能机械替换。 |
| DNS 与 TUN | [普通模式收窄监听到回环](../../ClashSharp/ClashSharp/Service/MihomoRuntimeConfigurationBuilder.cs#L441-L477)，[TUN 模式拒绝独立监听](../../ClashSharp/ClashSharp/Service/MihomoRuntimeConfigurationBuilder.cs#L480-L525)。 | 导入时就预报两种使用方式。仅对运行副本提供受控兼容方案，保留原文。 |
| 订阅与节点列表 | [Mihomo 文件提供者解码路径](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/provider/provider.go#L368-L404)可调用 [URI 列表转换器](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/common/convert/converter.go#L15-L40)。Clash# 的完整订阅走 [UTF-8 文本](../../ClashSharp/ClashSharp/Service/ProfileCatalogService.SubscriptionImport.cs#L330-L357)与 [YAML 结构校验](../../ClashSharp/ClashSharp/Service/MihomoProfileShapeValidator.cs#L16-L35)。 | 把完整配置、仅节点来源、规则资源和普通网页分开。若支持节点列表，需要让用户确认组和兜底规则。不能把转换成功当成已有完整策略。 |

## 二、配置顶层全表

从 [RawConfig](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L404-L472) 逐行提取 65 个 YAML 键。经典 `config/config.go:189–216` 共 26 个，25 个名称仍存在。经典的 `inbounds` 不在这版 RawConfig，不能假设自动迁移为 `listeners`。同名只说明字段存在，字段类型及行为可能变化。

Clash# 的 [32 个自管键](../../ClashSharp/ClashSharp/Service/MihomoYamlSemanticValidator.cs#L22-L56)在合成运行副本时跳过原值，[写入受控字段](../../ClashSharp/ClashSharp/Service/MihomoRuntimeConfigurationBuilder.cs#L90-L147)。其余 33 个在此阶段保留，再按下表处理。表中行号是上游声明位置。**覆盖**表示应用决定值，**移除**表示源值不进入副本，**条件**表示还会发生改写、限制或拒绝。

| 字段 | 经典同名 | 应用处理 | 操作含义与验收重点 |
| --- | :---: | --- | --- |
| [`port`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L405) | 有 | 移除 | 独立端口不随订阅启用。客户端只管理混合端口。 |
| [`socks-port`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L406) | 有 | 移除 | 独立端口不随订阅启用。客户端只管理混合端口。 |
| [`redir-port`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L407) | 有 | 移除 | 独立端口不随订阅启用。客户端只管理混合端口。 |
| [`tproxy-port`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L408) | 有 | 移除 | 独立端口不随订阅启用。客户端只管理混合端口。 |
| [`mixed-port`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L409) | 有 | 覆盖 | 来自设置。普通内核校验 TCP 与 UDP，TUN 服务运行时不提供该入口。 |
| [`ss-config`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L410) | — | 移除 | 不按订阅新增入站服务、端口转发或隧道。 |
| [`vmess-config`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L411) | — | 移除 | 不按订阅新增入站服务、端口转发或隧道。 |
| [`inbound-tfo`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L412) | — | 移除 | 源入站调优不跟随。 |
| [`inbound-mptcp`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L413) | — | 移除 | 源入站调优不跟随。 |
| [`authentication`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L414) | 有 | 移除 | 不导入入站认证与 LAN 放行表。与远端节点认证不同。 |
| [`skip-auth-prefixes`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L415) | — | 移除 | 不导入入站认证与 LAN 放行表。与远端节点认证不同。 |
| [`lan-allowed-ips`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L416) | — | 移除 | 不导入入站认证与 LAN 放行表。与远端节点认证不同。 |
| [`lan-disallowed-ips`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L417) | — | 移除 | 不导入入站认证与 LAN 放行表。与远端节点认证不同。 |
| [`allow-lan`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L418) | 有 | 覆盖 | 固定 false。发现其他设备的网关不要求开放本机。 |
| [`bind-address`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L419) | 有 | 覆盖 | 固定为 127.0.0.1。 |
| [`mode`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L420) | 有 | 覆盖 | 待命 direct，按规则 rule，接管所有 global，未启用关闭内核。 |
| [`unified-delay`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L421) | — | 保留 | 内核时延计算。对应用目前的 TCP 握手测速无效。 |
| [`log-level`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L422) | 有 | 覆盖 | 写入 info。界面过滤与内核产生日志的级别不同。 |
| [`ipv6`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L423) | 有 | 保留 | 与 DNS 的 ipv6、TUN 地址和系统栈分别核对。 |
| [`external-controller`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L424) | 有 | 覆盖 | 固定回环控制器。单独验证 9090 冲突和端口归属。 |
| [`external-controller-routing-mark`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L425) | — | 移除 | 订阅不能变更控制器传输和访问策略。 |
| [`external-controller-pipe`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L426) | — | 移除 | 订阅不能变更控制器传输和访问策略。 |
| [`external-controller-unix`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L427) | — | 移除 | 订阅不能变更控制器传输和访问策略。 |
| [`external-controller-tls`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L428) | — | 移除 | 订阅不能变更控制器传输和访问策略。 |
| [`external-controller-cors`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L429) | — | 移除 | 订阅不能变更控制器传输和访问策略。 |
| [`external-ui`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L430) | 有 | 移除 | 不发布第三方管理页面或 DoH 服务。 |
| [`external-ui-url`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L431) | — | 移除 | 不发布第三方管理页面或 DoH 服务。 |
| [`external-ui-name`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L432) | — | 移除 | 不发布第三方管理页面或 DoH 服务。 |
| [`external-doh-server`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L433) | — | 移除 | 不发布第三方管理页面或 DoH 服务。 |
| [`secret`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L434) | 有 | 覆盖 | 由本机控制器凭据提供方生成和管理。 |
| [`interface-name`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L435) | 有 | 保留 | 系统相关。迁移到 Windows 后应预检网卡是否存在及实际支持性。 |
| [`routing-mark`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L436) | 有 | 保留 | 系统相关。迁移到 Windows 后应预检网卡是否存在及实际支持性。 |
| [`tunnels`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L437) | 有 | 移除 | 不按订阅新增入站服务、端口转发或隧道。 |
| [`geo-auto-update`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L438) | — | 条件 | TUN 副本关闭。不得由服务擅自联网写库。 |
| [`geo-update-interval`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L439) | — | 保留 | 服务不自动更新时，此值不会单独启动更新。 |
| [`geodata-mode`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L440) | — | 保留 | 分别检查实际数据格式、随包文件和加载失败。 |
| [`geodata-loader`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L441) | — | 保留 | 分别检查实际数据格式、随包文件和加载失败。 |
| [`geosite-matcher`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L442) | — | 保留 | 分别检查实际数据格式、随包文件和加载失败。 |
| [`tcp-concurrent`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L443) | — | 保留 | 内核连接行为，未验证每种 Windows 组合。 |
| [`find-process-mode`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L444) | — | 保留 | 进程识别受系统权限和流量类型限制。 |
| [`global-client-fingerprint`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L445) | — | 已废弃 | 源码仍声明，parseGeneral 已记录移除。改用节点级 client-fingerprint。 |
| [`global-ua`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L446) | — | 保留 | 作用于内核请求，无法补救客户端首次下载缺少 UA。 |
| [`etag-support`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L447) | — | 保留 | 内核资源请求设置，不能据此认定应用订阅做了条件更新。 |
| [`keep-alive-idle`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L448) | — | 保留 | 内核连接行为，未验证每种 Windows 组合。 |
| [`keep-alive-interval`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L449) | — | 保留 | 内核连接行为，未验证每种 Windows 组合。 |
| [`disable-keep-alive`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L450) | — | 保留 | 内核连接行为，未验证每种 Windows 组合。 |
| [`proxy-providers`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L452) | 有 | 条件 | 规范缓存路径，服务另查类型、路径和 URL。需核对依赖实体。 |
| [`rule-providers`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L453) | — | 条件 | 规范缓存路径，服务另查类型、路径和 URL。需核对依赖实体。 |
| [`proxies`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L454) | 有 | 条件 | 由内核解析。服务对本机凭据和路径另有限制。 |
| [`proxy-groups`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L455) | 有 | 保留 | 核对实际候选、默认项、隐藏、固定与取消固定。 |
| [`rules`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L456) | 有 | 保留 | 内核执行。静态预览不是展开后的完整运行规则。 |
| [`sub-rules`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L457) | — | 保留 | 内核执行。静态预览不是展开后的完整运行规则。 |
| [`listeners`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L458) | — | 移除 | 不按订阅新增入站服务、端口转发或隧道。 |
| [`hosts`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L459) | 有 | 保留 | 区分 hosts 命中、系统解析和代理端解析。 |
| [`dns`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L460) | 有 | 条件 | 系统代理模式收窄监听。TUN 补缺省项并拒绝显式 listen。 |
| [`ntp`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L461) | — | 条件 | TUN 副本关闭 write-to-system。 |
| [`tun`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L462) | — | 覆盖 | 由模式与透明代理设置决定。源内的路由排除等不会继承，见下表。 |
| [`tuic-server`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L463) | — | 移除 | 不按订阅新增入站服务、端口转发或隧道。 |
| [`iptables`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L464) | — | 平台 | Windows 不以 Linux 或 Android 配置作为接管依据。 |
| [`experimental`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L465) | 有 | 保留 | 实验功能应以固定内核版本判定。 |
| [`profile`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L466) | 有 | 条件 | 强制 store-selected 为 true。应用另按配置恢复选组。 |
| [`geox-url`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L467) | — | 条件 | TUN 副本移除。普通模式保留。 |
| [`sniffer`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L468) | — | 保留 | 可能改变识别到的域名及匹配结果，需在连接详情解释。 |
| [`tls`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L469) | — | 条件 | 保留结构，服务对证书及路径字段另有限制。 |
| [`clash-for-android`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L471) | — | 平台 | Windows 不以 Linux 或 Android 配置作为接管依据。 |

参见 [TUN 对敏感副作用的处理](../../ClashSharp/ClashSharp/Service/MihomoRuntimeConfigurationBuilder.cs#L380-L439)、[服务对资源的检查](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceConfigurationTrustValidator.cs#L245-L343)和 [指纹字段的移除说明](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L761-L765)。建议只记录生效差异，不在诊断界面或日志输出原始凭据。

## 三、DNS、TUN 与其他嵌套字段

### DNS

[RawDNS 的 27 个字段](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L221-L249)全部列于下方。经典还有 `dns.search-domains`，这版 RawDNS 没有同名字段。

| 范围 | 字段 | 应用判断 |
| --- | --- | --- |
| 接管与查询 | `enable`、`enhanced-mode`、`default-nameserver`、`nameserver` | TUN 仅在字段缺失时补上。已有 `enable: false` 不因“补默认”自动变真，需验证其与 DNS 劫持组合。 |
| 监听 | `listen`、`listen-routing-mark` | 只要有 listen 即触发服务限制。普通模式核对地址、端口冲突和响应。 |
| 系统、协议与分流 | `prefer-h3`、`ipv6`、`ipv6-timeout`、`use-hosts`、`use-system-hosts`、`respect-rules` | 要测系统 hosts、双栈、引导解析和代理域名循环依赖。 |
| 上游与策略 | `nameserver-policy`、`proxy-server-nameserver`、`proxy-server-nameserver-policy`、`direct-nameserver`、`direct-nameserver-follow-policy` | 运行时应能解释代理服务器、直连目标和普通请求的解析路径。 |
| 回退 | `fallback`、`fallback-filter`、`fallback-lazy-query` | 子项 `geoip`、`geoip-code`、`ipcidr`、`domain`、`geosite`。切换网络后要复测。 |
| Fake IP 与缓存 | `fake-ip-range`、`fake-ip-range6`、`fake-ip-filter`、`fake-ip-filter-mode`、`fake-ip-ttl`、`cache-algorithm`、`cache-max-size` | 覆盖局域网域名、内网地址、重启和切配置后的陈旧解析。 |

### TUN

[RawTun 52 项](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L273-L332)由 [Clash# 的受控结构](../../ClashSharp/ClashSharp/Service/MihomoRuntimeConfigurationBuilder.cs#L349-L361)整体替换。启用时固定 `enable=true`、`stack=system`、`dns-hijack=[any:53]`、`auto-route=true`、`auto-detect-interface=true`、`strict-route=false`。关闭时不沿用源 TUN。其余 46 项未从订阅继承。

- 设备、地址与路由表涉及 `device`、`dns-mode`、`mtu`、`gso`、`gso-max-size`、`inet4-address`、`inet6-address`、`iproute2-table-index`。
- 路由重定向与排除涉及 `iproute2-rule-index`、`auto-redirect`、`auto-redirect-input-mark`、`auto-redirect-output-mark`、`auto-redirect-iproute2-fallback-rule-index`、`loopback-address`、`route-address`、`route-address-set`。
- 接口、用户与端口涉及 `route-exclude-address`、`route-exclude-address-set`、`include-interface`、`exclude-interface`、`include-uid`、`include-uid-range`、`exclude-uid`、`exclude-uid-range`。
- 端口、应用与设备涉及 `exclude-src-port`、`exclude-src-port-range`、`exclude-dst-port`、`exclude-dst-port-range`、`include-android-user`、`include-package`、`exclude-package`、`include-mac-address`。
- 转发、超时与兼容字段涉及 `exclude-mac-address`、`endpoint-independent-nat`、`udp-timeout`、`icmp-timeout`、`disable-icmp-forwarding`、`congestion-controller`、`file-descriptor`、`inet4-route-address`。
- 兼容与平台参数涉及 `inet6-route-address`、`inet4-route-exclude-address`、`inet6-route-exclude-address`、`recvmsgx`、`sendmsgx`、`processors-per-channel`。

应先向用户列出源配置中丢失的排除路由、接口和 MTU。是否开放个别设置，取决于 Windows 服务能否验证并恢复。不要把全部上游字段改成可写设置。

### 其他结构

- [RawProfile](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L363-L366) 包含 `store-selected`、`store-fake-ip`。
- [RawSniffer](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L375-L388) 包含 `enable`、`override-destination`、`sniffing`、`force-domain`、`skip-src-address`、`skip-dst-address`、`skip-domain`、`port-whitelist`、`force-dns-mapping`、`parse-pure-ip`、`sniff`。
- [RawSniffingConfig](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L390-L393) 包含 `ports`、`override-destination`。
- [RawTLS](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L395-L402) 包含 `certificate`、`private-key`、`client-auth-type`、`client-auth-cert`、`ech-key`、`custom-certifactes`。
- [RawNTP](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L264-L271) 包含 `enable`、`server`、`port`、`interval`、`dialer-proxy`、`write-to-system`。
- [RawExperimental](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L356-L361) 包含 `fingerprints`、`quic-go-disable-gso`、`quic-go-disable-ecn`、`dialer-ip4p-convert`。
- [RawIPTables](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L349-L354) 包含 `enable`、`inbound-interface`、`bypass`、`dns-redirect`。
- [RawCors](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L216-L219) 包含 `allow-origins`、`allow-private-network`。
- [RawTuicServer](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L334-L347) 包含 `enable`、`listen`、`token`、`users`、`certificate`、`private-key`、`congestion-controller`、`max-idle-time`、`authentication-timeout`、`alpn`、`max-udp-relay-packet-size`、`cwnd`。
- [RawGeoXUrl](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L368-L373) 包含 `geoip`、`mmdb`、`asn`、`geosite`。
- [RawClashForAndroid](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L259-L262) 包含 `append-system-dns`、`ui-subtitle-pattern`。

子字段按上游源码拼写保留。结构中出现字段不代表运行时一定保留。特别是应用自管的外部接口、控制器和入站配置。

## 四、出站、入站与组

[出站解析分支](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L11-L235)共 28 个。经典见 `adapter/parser.go:11–80`。下表按类型名列出，未把“出站类型存在”记为“Clash# 提供对应协议编辑器”。本表不穷举每个协议内部全部 TLS、传输和厂商参数。

| 出站 | 经典也有 | 本次检查要点 |
| --- | :---: | --- |
| [`ss`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L30) | 有 | 检查传输、UDP 与服务端适配。实测订阅样本 A Shadowsocks、订阅样本 B VMess 仅覆盖抽样。 |
| [`ssr`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L37) | 有 | 检查传输、UDP 与服务端适配。实测订阅样本 A Shadowsocks、订阅样本 B VMess 仅覆盖抽样。 |
| [`socks5`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L44) | 有 | 测试网关 SOCKS5 和合成 HTTP 已有转发对照。代理认证与 HTTP 订阅认证分开。 |
| [`http`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L51) | 有 | 测试网关 SOCKS5 和合成 HTTP 已有转发对照。代理认证与 HTTP 订阅认证分开。 |
| [`vmess`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L58) | 有 | 检查传输、UDP 与服务端适配。实测订阅样本 A Shadowsocks、订阅样本 B VMess 仅覆盖抽样。 |
| [`vless`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L65) | — | 检查传输、UDP 与服务端适配。实测订阅样本 A Shadowsocks、订阅样本 B VMess 仅覆盖抽样。 |
| [`snell`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L72) | 有 | 检查传输、UDP 与服务端适配。实测订阅样本 A Shadowsocks、订阅样本 B VMess 仅覆盖抽样。 |
| [`trojan`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L79) | 有 | 检查传输、UDP 与服务端适配。实测订阅样本 A Shadowsocks、订阅样本 B VMess 仅覆盖抽样。 |
| [`hysteria`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L86) | — | TCP 端口探测不能代表这类传输可用。Hysteria2 已有反例。 |
| [`hysteria2`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L93) | — | TCP 端口探测不能代表这类传输可用。Hysteria2 已有反例。 |
| [`wireguard`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L100) | — | 核对驱动、路由、依赖、状态目录和构建标签。此处没有建立各类隧道。 |
| [`tuic`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L107) | — | TCP 端口探测不能代表这类传输可用。Hysteria2 已有反例。 |
| [`shadowquic`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L114) | — | TCP 端口探测不能代表这类传输可用。Hysteria2 已有反例。 |
| [`gost-relay`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L121) | — | 确认导入、选组、协议字段及内核版本。未对真实服务握手。 |
| [`direct`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L128) | — | 内核行为或特殊出口，不能作为可测速的远端代理计数。 |
| [`dns`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L135) | — | 内核行为或特殊出口，不能作为可测速的远端代理计数。 |
| [`reject`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L142) | — | 内核行为或特殊出口，不能作为可测速的远端代理计数。 |
| [`rematch`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L149) | — | 内核行为或特殊出口，不能作为可测速的远端代理计数。 |
| [`ssh`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L156) | — | TUN 服务对本地私钥引用有额外限制。 |
| [`mieru`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L163) | — | 确认导入、选组、协议字段及内核版本。未对真实服务握手。 |
| [`anytls`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L170) | — | 确认导入、选组、协议字段及内核版本。未对真实服务握手。 |
| [`sudoku`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L177) | — | 确认导入、选组、协议字段及内核版本。未对真实服务握手。 |
| [`masque`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L184) | — | 确认导入、选组、协议字段及内核版本。未对真实服务握手。 |
| [`trusttunnel`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L191) | — | 确认导入、选组、协议字段及内核版本。未对真实服务握手。 |
| [`openvpn`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L198) | — | 核对驱动、路由、依赖、状态目录和构建标签。此处没有建立各类隧道。 |
| [`tailscale`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L205) | — | 核对驱动、路由、依赖、状态目录和构建标签。此处没有建立各类隧道。 |
| [`zerotier`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L212) | — | 核对驱动、路由、依赖、状态目录和构建标签。此处没有建立各类隧道。 |
| [`easytier`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/parser.go#L219) | — | 核对驱动、路由、依赖、状态目录和构建标签。此处没有建立各类隧道。 |

[入站解析器](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/listener/parse.go#L23-L182)列出 `socks`、`http`、`tproxy`、`redir`、`mixed`、`tunnel`、`tun`、`shadowsocks`、`snell`、`vmess`、`vless`、`trojan`、`hysteria2`、`hysteria2-realm`、`tuic`、`shadowquic`、`anytls`、`mieru`、`sudoku`、`trusttunnel`。这些类型属于内核入站模型。Clash# 固定回环混合入口，管理自己的 TUN，移除订阅的 listeners。用户拿本机当服务端与用户通过测试网关上网是两个不同场景。

| 组类型 | 经典 | 随包内核 `-t` | 应用接入 |
| --- | --- | --- | --- |
| select | 有 | 通过 | 手选、保存、重新读取。要处理源默认项与失效选择。 |
| url-test | 有 | 通过 | [内核可固定](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/urltest.go#L36-L54)。需区分自动结果与用户锁定，并支持解除。 |
| fallback | 有 | 通过 | [也可固定且可触发健康检查](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/fallback.go#L126-L153)。展示当前可用项与首选项的差异。 |
| load-balance | 有 | 通过 | [分流算法](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/loadbalance.go#L295-L310)有一致哈希、轮询、粘性会话。手动 PUT 实测 400。应只读。 |
| relay | 有 | 拒绝 | 入口仍在源码 switch 中，分支直接返回移除错误。迁移时需逐跳核对。 |

[组公共字段](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/outboundgroup/parser.go#L25-L46)还包括候选来源、自动包含、筛选及排除、懒加载、超时、失败阈值、期望状态、UDP、图标和隐藏标志。[应用组模型](../../ClashSharp/ClashSharp/Model/MihomoProxyGroup.cs#L5-L14)仅携带名称、类型、当前选择和候选，无法据此还原固定、健康、来源或隐藏状态。应分别处理可选、自动、暂时无成员、禁用和不可写五类情况。


## 五、规则与提供者

按 [Mihomo 规则解析器](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L12-L99) 37 个关键字逐项构造一份最小配置，在 Windows 运行随包内核 `-t`。**36 项通过，UID 一项报平台不支持**。每项只验证能否构建，不代表实际命中。经典对应 `constant/rule.go:4–19` 与 `rule/parser.go:14–51`，表中“有”表示经典解析器有对应分支，平台限制另计。

| 关键字 | 经典同名 | 测试规则 | Windows 静态检查 |
| --- | :---: | --- | --- |
| [`DOMAIN`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L18) | 有 | `DOMAIN,test.invalid,DIRECT` | 通过 |
| [`DOMAIN-SUFFIX`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L20) | 有 | `DOMAIN-SUFFIX,example.org,DIRECT` | 通过 |
| [`DOMAIN-KEYWORD`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L22) | 有 | `DOMAIN-KEYWORD,example,DIRECT` | 通过 |
| [`DOMAIN-REGEX`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L24) | — | `DOMAIN-REGEX,^example[.]org$,DIRECT` | 通过 |
| [`DOMAIN-WILDCARD`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L26) | — | `DOMAIN-WILDCARD,*.example.org,DIRECT` | 通过 |
| [`GEOSITE`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L28) | — | `GEOSITE,cn,DIRECT` | 通过 |
| [`GEOIP`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L30) | 有 | `GEOIP,CN,DIRECT` | 通过 |
| [`SRC-GEOIP`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L33) | — | `SRC-GEOIP,CN,DIRECT` | 通过 |
| [`IP-ASN`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L35) | — | `IP-ASN,64512,DIRECT` | 通过 |
| [`SRC-IP-ASN`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L38) | — | `SRC-IP-ASN,64512,DIRECT` | 通过 |
| [`IP-CIDR`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L40) | 有 | `IP-CIDR,192.0.2.0/24,DIRECT` | 通过 |
| [`IP-CIDR6`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L40) | 有 | `IP-CIDR6,2001:db8::/32,DIRECT` | 通过 |
| [`SRC-IP-CIDR`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L43) | 有 | `SRC-IP-CIDR,192.0.2.0/24,DIRECT` | 通过 |
| [`IP-SUFFIX`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L45) | — | `IP-SUFFIX,0.0.0.1/8,DIRECT` | 通过 |
| [`SRC-IP-SUFFIX`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L48) | — | `SRC-IP-SUFFIX,0.0.0.1/8,DIRECT` | 通过 |
| [`SRC-PORT`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L50) | 有 | `SRC-PORT,10000,DIRECT` | 通过 |
| [`DST-PORT`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L52) | 有 | `DST-PORT,443,DIRECT` | 通过 |
| [`IN-PORT`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L54) | — | `IN-PORT,10000,DIRECT` | 通过 |
| [`DSCP`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L56) | — | `DSCP,8,DIRECT` | 通过 |
| [`PROCESS-NAME`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L58) | 有 | `PROCESS-NAME,dummy.exe,DIRECT` | 通过 |
| [`PROCESS-PATH`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L60) | 有 | `PROCESS-PATH,C:/Temp/demo.exe,DIRECT` | 通过 |
| [`PROCESS-NAME-REGEX`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L62) | — | `PROCESS-NAME-REGEX,^dummy.*,DIRECT` | 通过 |
| [`PROCESS-PATH-REGEX`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L64) | — | `PROCESS-PATH-REGEX,^C:/Temp,DIRECT` | 通过 |
| [`PROCESS-NAME-WILDCARD`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L66) | — | `PROCESS-NAME-WILDCARD,dummy*,DIRECT` | 通过 |
| [`PROCESS-PATH-WILDCARD`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L68) | — | `PROCESS-PATH-WILDCARD,C:/Temp/*,DIRECT` | 通过 |
| [`NETWORK`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L70) | — | `NETWORK,TCP,DIRECT` | 通过 |
| [`UID`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L72) | — | `UID,1000,DIRECT` | 不支持 |
| [`IN-TYPE`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L74) | — | `IN-TYPE,HTTP,DIRECT` | 通过 |
| [`IN-USER`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L76) | — | `IN-USER,sample,DIRECT` | 通过 |
| [`IN-NAME`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L78) | — | `IN-NAME,example,DIRECT` | 通过 |
| [`REMATCH-NAME`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L80) | — | `REMATCH-NAME,sample,DIRECT` | 通过 |
| [`SUB-RULE`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L82) | — | `SUB-RULE,(NETWORK,TCP),Inner` | 通过 |
| [`AND`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L84) | — | `AND,((NETWORK,TCP),(DST-PORT,443)),DIRECT` | 通过 |
| [`OR`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L86) | — | `OR,((NETWORK,TCP),(DST-PORT,443)),DIRECT` | 通过 |
| [`NOT`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L88) | — | `NOT,((NETWORK,TCP)),DIRECT` | 通过 |
| [`RULE-SET`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L90) | 显式拒绝 | `RULE-SET,List,DIRECT` | 通过 |
| [`MATCH`](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/parser.go#L93) | 有 | `MATCH,DIRECT` | 通过 |

复现时基础文件写 `proxies: []` 和 `rules` 列表，每次只加入表中一条，按字符串引用。SUB-RULE 另设 `sub-rules: {Inner: ['MATCH,DIRECT']}`。RULE-SET 另设 `rule-providers: {List: {type: inline, behavior: domain, payload: [example.org]}}`。GeoData 用随包四个文件。对照结果如下。

- 经典 `INBOUND-PORT` 在该内核被拒，改用 `IN-PORT` 后静态通过。`IPSET` 与 `SCRIPT` 也被拒绝。经典开源版同样显式拒绝 SCRIPT，不能归因于这次迁移。
- 缺失策略目标的 `MATCH,Missing` 被拒。无规则与目标缺失会得到不同结果，前者可启动并直连。见 [目标检查](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/config/config.go#L1098-L1132)。
- [应用解析规则外层字段](../../ClashSharp/ClashSharp.Core/Domain/Rules/MihomoRuleSyntax.cs#L4-L62)，[预览只读顶层 rules](../../ClashSharp/ClashSharp/Service/MihomoProfilePreviewParser.Semantic.cs#L51-L67)。提供者展开的规则数、嵌套子规则、内核命中与本机累计采样不可混为一谈。

| 来源 | 内核能力 | Clash# 需要核查 |
| --- | --- | --- |
| [代理提供者](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/adapter/provider/parser.go#L19-L103) | file、http、inline。支持路径、请求头、代理、更新周期、过滤、大小、健康检查、覆盖和内联内容等。 | 列表应区分来源数和节点数。导入时追踪本地依赖，按配置隔离缓存及同名成员，更新后核对实际成员。 |
| [规则提供者](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/rules/provider/parse.go#L14-L69) | file、http、inline。[行为与格式](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/constant/provider/interface.go#L133-L187)分 domain、ipcidr、classical 与 yaml、text、mrs，并非任意组合都有效。 | 验证格式、行为、引用名、下载路径和缓存。缺失资源或零条目应在切换前显示。 |
| [服务处理](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceConfigurationTrustValidator.cs#L280-L342) | inline 不接受 path，HTTP 只接受符合条件的 URL，file 需要受控相对路径。 | 静态路径合规不能证明文件存在。区分源目录、应用运行目录、服务私有目录。 |
| GeoData | 包含 Country、GeoIP、GeoSite、ASN 等资源。 | 冷启动不依赖用户自备缓存。核对缺失、版本差异、回滚与备份排除。TUN 不应接收订阅指定的下载位置。 |

## 六、控制器接口与桌面接入

以下按 [内核路由表](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/server.go#L119-L156)归类。应用进程的本地控制器与服务的 [受限 IPC](../../ClashSharp/ClashSharp.MihomoService/MihomoServiceControllerBroker.cs#L180-L239)分开验收。服务不能因缺功能而开放任意 HTTP 转发。

| 接口或能力 | 现状与缺口 |
| --- | --- |
| 根、version、[configs](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/configs.go#L25-L35) | 核对内核版本和实际配置。保留文件事务、端口身份及就绪校验，不开放任意配置替换。 |
| logs、traffic、memory | [日志与连接流](../../ClashSharp/ClashSharp/Service/MihomoControllerClient.Streaming.cs#L23-L111)及累计流量有专门路径。补断流、重连、计数重置、睡眠恢复和大流量测试。 |
| [proxies、成员、delay、PUT、DELETE](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/proxies.go#L24-L36) | [现有应用读组和选择](../../ClashSharp/ClashSharp/Service/MihomoControllerClient.ProxiesAndProviders.cs#L20-L119)。欠单节点真实 URL 延迟、取消固定和可写性提示。 |
| [group 与组测速](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/groups.go#L19-L29) | 组测速不等于顺序 TCP 连接。需按组及提供者分发，保留单个失败详情。 |
| [providers/proxies、健康检查、单成员健康检查](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/provider.go#L15-L38) | 可列出与更新资源。补真实成员、按提供者测同名节点及更新时间。 |
| [providers/rules](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/provider.go#L112-L121) | 查询和更新之外，展示当前来源、加载条数和失效原因。 |
| [rules 与 disable](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/rules.go#L14-L60) | 内核返回命中、未命中、时间和禁用状态。优先增加只读核对。临时禁用必须有恢复语义。 |
| [connections](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/connections.go#L16-L41) | 已有活动连接、搜索、单条和全部关闭。可补最近关闭记录、按旧链路关闭及切换影响提示。 |
| [DNS 查询](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/dns.go#L15-L25)、[缓存刷新](https://github.com/MetaCubeX/mihomo/blob/0455d0d28c4526937380505153e65a843d8612e8/hub/route/cache.go#L10-L20) | 设置、当前运行配置、真实解析与系统缓存要分别展示。失败时允许有限的单项诊断与恢复。 |
| storage、restart、upgrade、UI、DoH、调试路由 | 保留签名安装器、内核来源锁定、服务权限和原生管理体验。不将任意存储写入、在线替换内核或托管 Web 面板设为完工标准。 |

[IPC 容量](../../ClashSharp/ClashSharp.Core/ServiceProtocol/MihomoServiceIpcProtocol.cs#L14-L44)包括 1 MiB 帧、256 组、每组 1,024 候选、512 个提供者、2,048 条连接及额外总量限制。应测试每项边界及多项组合。达到限制要明确报告，避免将拒绝或部分结果显示为空配置。

## 七、哪些能力应保留边界

1. 保留回环监听和受控服务。发现局域网网关属于客户端出站能力，开放 LAN 入站是另一项产品决策。
2. 提供只读的源配置与运行副本差异。显示发生改写的字段路径、原因和实际效果，隐藏令牌、节点密码和私钥。
3. 允许用户明确选择纯直连。已有代理配置在无人值守更新中失去全部出口时，保留旧版并要求确认。用户配置的拒绝规则和自定义默认组均应受尊重。
4. 用能力检测和实际返回值驱动 UI。解析器含有某个分支、界面含有某个翻译或内核返回 HTTP 200，都不足以判定端到端可用。
