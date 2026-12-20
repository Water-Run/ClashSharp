# Clash# 1.0.0 部署准备

本轮手验对象为 `7dad44574b6055198612872a9cc8e871cd0e5377` 对应的 Windows x64 长期自签名包，MSIX 版本为 1.0.0.0。发布说明仍为 Unreleased。没有发布 GitHub Release、草稿或版本标签。

## 文件核验

| 文件 | SHA-256 |
| --- | --- |
| `ClashSharp-1.0.0-win-x64.zip`，471,910,329 字节 | `8d25c2c7fa42dbf6bcf7b5c6d8f8c774be886a72df2b93a2583e9087832797bd` |
| `Setup.exe` | `4a042b36e5e7a32e5996cdb1a9d0f33f95bd7839a3d5e029258618ce69d2ef59` |
| `ClashSharp_1.0.0.0_x64.msix` | `e29c368a4cf7664f93e7c02a7611e64ffb62dfc8c751514669aab22be1cbab73` |

按 GitHub Releases 的附件结构单独放置 ZIP、`SHA256SUMS.txt` 和 `RELEASE-NOTES.md`，在下载目录模拟来自 Internet 的文件标记。完整解压后，10 个文件逐一与签名目录匹配。验证了 Setup 与 MSIX 的签名身份和时间戳，以及随附 Windows App Runtime 的签名。草稿命令使用真实附件模拟，未发送创建请求。

## 证书生命周期

测试使用断网的 Windows Sandbox 和安装器实际控件。分别检查当前用户和本机 TrustedPeople 的物理条目，并对照 Root 和 My 存储。下表的“已有”指安装前已经存在完全相同的证书。

| 安装前或操作 | 结果 |
| --- | --- |
| 两处均没有证书，完整安装 | 应用注册成功，服务运行，两处 TrustedPeople 均有证书，Root、My 未新增该证书 |
| 装好后在沙盒中移除两处证书，再点修复 | 证书补齐，服务运行，原数据目录不变 |
| 两处均由安装器添加，默认卸载 | 包和服务卸载，两处证书均移除 |
| 关闭证书清理后卸载 | 包和服务卸载，两处证书均保留，归属记录已清理 |
| 保留后再次安装并默认卸载 | 两处均按已有证书处理，仍保留 |
| 仅当前用户已有，安装后默认卸载 | 保留用户条目，移除机器条目 |
| 仅本机已有，安装后默认卸载 | 保留机器条目，移除用户条目 |
| 不部署透明代理服务 | 首次安装、正常启动、还原终端修正并默认卸载通过。再次安装后选择保留，两处证书均保留 |
| 安装目录缺少证书文件 | 执行安装时阻止，报告 `installer.release.payload_file_set_invalid` |
| 证书文件改动一个字节 | 执行安装时阻止，报告 `installer.release.locked_file_hash_mismatch` |

后两种异常均未留下包、服务、产品目录或信任条目。连续装卸后尝试“仅本机已有”时曾出现一次 `installer.package.deployment_failed`，事务停在 `machineReserved`。使用原安装器继续后成功，默认卸载结果正确。另开全新沙盒，仅预置本机证书，首次安装成功并按预期卸载。首次失败未能稳定复现。

全新沙盒在安装前读取到了预期签名证书，系统信任检查返回 `UnknownError`。安装器自行核验发行身份和内容后完成部署。此结果不涵盖所有 SmartScreen、应用控制或组织策略。下载来源与校验步骤见[安全说明](../../SECURITY.md#verifying-a-download)。

## 下载副本与升级

以用户下载目录里的解压副本作为只读输入，另行运行四个沙盒场景。四份来宾报告的运行标识、安装计划摘要和 MSIX 摘要均与预期一致。四次测试结束时均确认沙盒已经关闭、输入文件未改变、宿主代理未改变。

| 场景 | 步骤 | 本地运行标识 |
| --- | ---: | --- |
| 单独安装 | 11 | `8afa1834f29a4b92a395b448afdb7a80` |
| 无代理启动 | 12 | `6be4432988d44f36a8798aa7b4c173ea` |
| 卸载清理 | 10 | `e337979711084f829baf74e3e1771570` |
| 带代理配置重新启动 | 12 | `5b6be557a7b044b9a17873bbb5f9f871` |

`1cf33726` 只更新文档和截图。[升级演练](https://github.com/Water-Run/ClashSharp/actions/runs/50636618999)从该提交生成同包家族、同临时证书的 1.0.0.0 和 1.0.0.1。核对工作流归档摘要、两个 ZIP、Setup 和 MSIX 身份后，在隔离系统中从旧版安装，首启后写入合成 YAML，再更新并启动新版。原文件摘要和数据目录一致。卸载后核对应用、服务、测试证书、两个机器目录、进程和代理，七项均符合预期。旧版事务字段缺省行为由编解码回归单独验证。演练包不用于本机日常安装。

## 回归和资料

[`7dad4457` 完整 CI](https://github.com/Water-Run/ClashSharp/actions/runs/50633891092) 与 [CodeQL](https://github.com/Water-Run/ClashSharp/actions/runs/50633891087) 通过。已比对测试归档、四份 TRX 摘要和计数。主应用 7,729 项、安装器核心 4,303 项、展示层 408 项、Windows 适配器 1,861 项，合计 14,301 项通过，零失败、零跳过。原生探针另有 16 条结果。本地普通权限下跳过的 9 个 Windows 测试由完整 CI 覆盖。

六份 README 的安装与维护画面、关于页取自此包。其他应用页面在 `58be1dc8` 上使用合成订阅和本地测试流量拍摄，此次产品改动限于安装器。示例不含用户订阅或真实连接记录。保留[第二轮检查](2026-12-20-adversarial-validation.md)所列的实机验收范围。

核对了六份 README 的 342 处本地文件、图片和章节引用，涉及 134 张不同的截图。相应提交通过[发布保护与内核扫描](https://github.com/Water-Run/ClashSharp/actions/runs/50636610461)和[依赖审计](https://github.com/Water-Run/ClashSharp/actions/runs/50636614621)。[`1cf33726` 完整 CI](https://github.com/Water-Run/ClashSharp/actions/runs/50636523180) 的四份 TRX 和 16 条原生探针结果已回读。14,301 项测试全部通过，与前一轮按相同范围计数。
