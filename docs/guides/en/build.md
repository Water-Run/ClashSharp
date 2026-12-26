[Clash#](../../../README.md) · [User guide](./README.md)

# Building from source

See the [development documentation](../../README.md) for current implementation status, candidate validation and the development plan.

Building requires Windows x64, PowerShell 7, and the .NET SDK version specified in [`global.json`](../../../global.json).

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
./Tools/Get-ReleaseInputs.ps1 -StageGeoData
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

`--locked-mode` requires dependencies to match the lock files in the repository exactly. Any difference is an error, and nothing is updated on its own. The solution targets x64 only, so pass `-p:Platform=x64` when building and testing.

Building the installer package is described in [Installer/README.md](../../../ClashSharp/Installer/README.md) (Chinese).

`ClashSharp/Installer/build.ps1 -Development` produces an installer for development. It creates a development signing certificate in the current user's certificate store, so run it in CI or on an isolated build machine. The output is marked `Development-Unsigned`. It is for testing only and must not be distributed as a release.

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

To learn more about contributing and submitting changes, see [CONTRIBUTING.md](../../../CONTRIBUTING.md).

To learn more about the release process, see [the release guide](../release.md) (Chinese).

---

[FAQ](./faq.md) · [User guide](./README.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/build.md) · [繁體中文](../zh-Hant/build.md) · [한국어](../ko/build.md) · [Русский](../ru/build.md) · [فارسی](../fa/build.md)

</div>
