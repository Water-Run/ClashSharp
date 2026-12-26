[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 從原始碼構建

目前實作狀態、候選驗證與開發計畫見[開發文件](../../README.md)。

構建需要 Windows x64、PowerShell 7，以及 [`global.json`](../../../global.json) 指定的 .NET SDK 版本。

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
./Tools/Get-ReleaseInputs.ps1 -StageGeoData
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

`--locked-mode` 要求相依套件與儲存庫中的鎖定檔完全一致，有出入即報錯，不會自行更新。方案只面向 x64，建置與測試都要帶上 `-p:Platform=x64`。

安裝包的構建說明見 [Installer/README.md](../../../ClashSharp/Installer/README.md)。

開發用的安裝套件由 `ClashSharp/Installer/build.ps1 -Development` 產生。它會在目前使用者的憑證存放區中建立開發簽署憑證，建議在 CI 或隔離的建置機上執行。產物標有 `Development-Unsigned`，僅供測試，不能當作正式版本散布。

<details>
<summary><b>倉庫結構</b></summary>
<br />

| 路徑 | 內容 |
| :--- | :--- |
| `ClashSharp/ClashSharp` | WinUI 3 主程式 |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | 領域模型、應用邏輯，以及 Windows 與儲存適配 |
| `ClashSharp/ClashSharp.MihomoService` | 為透明代理執行核心的 Windows 服務 |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | 異常結束後還原系統代理的復原處理程序 |
| `ClashSharp/ClashSharp.Installer*` | WPF 安裝器及其事務邏輯 |
| `ClashSharp/SandboxTest` | 在 Windows 沙盒中進行的軟體包冒煙測試 |
| `docs/` | 設計與開發記錄 |

</details>

編碼約定見 [CodingStyle.md](../../../CodingStyle.md)。

深入了解如何參與開發與提交變更，請參閱 [CONTRIBUTING.md](../../../CONTRIBUTING.md)。

深入了解正式發布流程，請參閱 [正式發布流程](../release.md)（簡體中文）。

---

[常見問題](./faq.md) · [使用指南](./README.md)

<div align="center" dir="ltr">

[English](../en/build.md) · [简体中文](../zh-Hans/build.md) · **繁體中文** · [한국어](../ko/build.md) · [Русский](../ru/build.md) · [فارسی](../fa/build.md)

</div>
