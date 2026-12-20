[Clash#](../../../README.md) · [User guide](./README.md)

# Building from source

See the [development documentation](../../README.md) for current implementation status, candidate validation and the development plan.

Building requires Windows x64, PowerShell 7, and the .NET SDK version specified in [`global.json`](../../../global.json).

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

Building the installer package is described in [Installer/README.md](../../../ClashSharp/Installer/README.md) (Chinese).

<details>
<summary><b>Repository layout</b></summary>
<br />

| Path | Contents |
| :--- | :--- |
| `ClashSharp/ClashSharp` | WinUI 3 application |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | Domain model, application logic, and Windows and storage adapters |
| `ClashSharp/ClashSharp.MihomoService` | Windows service that runs the core for transparent proxy |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | Recovery process that restores the system proxy after an abnormal exit |
| `ClashSharp/ClashSharp.Installer*` | WPF installer and its transaction logic |
| `ClashSharp/SandboxTest` | Package smoke tests in Windows Sandbox |
| `docs/` | Design and development records (Chinese) |

</details>

Coding conventions are described in [CodingStyle.md](../../../CodingStyle.md).

---

[FAQ](./faq.md) · [User guide](./README.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/build.md) · [繁體中文](../zh-Hant/build.md) · [한국어](../ko/build.md) · [Русский](../ru/build.md) · [فارسی](../fa/build.md)

</div>
