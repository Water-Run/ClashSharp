[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 从源码构建

当前实现状态、候选验证与开发计划见[开发文档](../../README.md)。

构建需要 Windows x64、PowerShell 7，以及 [`global.json`](../../../global.json) 指定的 .NET SDK 版本。

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
./Tools/Get-ReleaseInputs.ps1 -StageGeoData
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

`--locked-mode` 要求依赖与仓库中的锁文件完全一致，有出入即报错，不会自行更新。解决方案只面向 x64，构建与测试都要带上 `-p:Platform=x64`。

安装包的构建说明见 [Installer/README.md](../../../ClashSharp/Installer/README.md)。

开发用的安装包由 `ClashSharp/Installer/build.ps1 -Development` 生成。它会在当前用户的证书存储中创建开发签名证书，建议在 CI 或隔离的构建机上运行。产物标有 `Development-Unsigned`，仅供测试，不能当作正式版本分发。

<details>
<summary><b>仓库结构</b></summary>
<br />

| 路径 | 内容 |
| :--- | :--- |
| `ClashSharp/ClashSharp` | WinUI 3 主程序 |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | 领域模型、应用逻辑，以及 Windows 与存储适配 |
| `ClashSharp/ClashSharp.MihomoService` | 为透明代理运行内核的 Windows 服务 |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | 异常退出后还原系统代理的恢复进程 |
| `ClashSharp/ClashSharp.Installer*` | WPF 安装器及其事务逻辑 |
| `ClashSharp/SandboxTest` | 在 Windows 沙盒中进行的软件包冒烟测试 |
| `docs/` | 设计与开发记录 |

</details>

编码约定见 [CodingStyle.md](../../../CodingStyle.md)。

了解更多有关参与开发与提交改动的内容，参阅 [CONTRIBUTING.md](../../../CONTRIBUTING.md)。

了解更多有关正式发布流程的内容，参阅 [正式发布流程](../release.md)。

---

[常见问题](./faq.md) · [使用指南](./README.md)

<div align="center" dir="ltr">

[English](../en/build.md) · **简体中文** · [繁體中文](../zh-Hant/build.md) · [한국어](../ko/build.md) · [Русский](../ru/build.md) · [فارسی](../fa/build.md)

</div>
