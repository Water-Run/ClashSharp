[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 安裝、更新與解除安裝

**系統要求**：Windows 11 x64，或帶桌面體驗的 Windows Server 2025。

Clash# 1.0.0 僅提供獨立安裝程式。您可以使用系統代理，也可以視需要安裝透明代理（TUN）服務。請保留完整的解壓縮資料夾，日後使用 `Setup.exe` 更新、修復或解除安裝。

正式發行後，可在 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) 取得 Windows x64 安裝套件、`SHA256SUMS.txt` 與發行說明。

## 執行前確認套件來源

1. 下載同一版本的 `ClashSharp-1.0.0-win-x64.zip` 與 `SHA256SUMS.txt`，[核對雜湊值與簽章](../../../SECURITY.md#verifying-a-download)。
2. 將 ZIP 完整解壓縮至本機目錄，保留 `Setup.exe`、`payload` 與其他檔案的相對位置。使用要執行 Clash# 的帳戶開啟 `Setup.exe`，無須預裝 .NET。
3. 選擇安裝選項，依提示確認系統管理員授權。電腦上沒有 Clash# 憑證時，安裝程式會將套件憑證加入 Windows 的 Trusted People 憑證存放區。

安裝套件使用長期自我簽署的憑證。首次執行時，Windows 可能顯示「未知的發行者」或 SmartScreen 提示。簽章遺失、雜湊值不符或無法確認來源時，請停止安裝。無須手動將憑證加入受信任的根憑證授權單位。

## 安裝與首次啟動

`Setup.exe` 為目前的 Windows 帳戶安裝應用程式，設定電腦層級的元件時會要求系統管理員授權。安裝程式支援八種語言，預設跟隨 Windows 顯示語言，也可在開始前於右上角切換。

從完整解壓縮的資料夾執行安裝程式，確認選項後開始安裝，再從完成畫面啟動 Clash#。以下畫面使用隔離環境中的簽署測試套件，省略部分等待時間。首次啟動的介面語言取決於安裝時選擇的環境設定。片尾已將應用程式切換為繁體中文。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/entry.night.webp"><img src="../../assets/guide/zh-Hant/entry.day.webp" width="49%" alt="Windows 桌面上的安裝選項"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/finished.night.webp"><img src="../../assets/guide/zh-Hant/finished.day.webp" width="49%" alt="安裝完成後的啟動按鈕"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/install.night.webp"><img src="../../assets/guide/zh-Hant/install.day.webp" width="100%" alt="從執行安裝程式到啟動 Clash#"></picture>
</p>

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/installer.night.webp"><img src="../../assets/screenshots/zh-Hant/installer.png" width="100%" alt="首次安裝"></picture>
</p>

## 安裝程式做了什麼

| 組成 | 位置與範圍 |
| :--- | :--- |
| **Clash# 應用程式** | 以 MSIX 套件安裝給目前的 Windows 帳戶，由 Windows 管理。 |
| **Mihomo 服務** | 安裝到整臺電腦，供透明代理使用。可在安裝選項中取消，此時只能以系統代理方式接管。 |
| **套件憑證** | 放入「受信任的人」。不會寫入受信任的根憑證授權單位。 |
| **捷徑與啟動項目** | 桌面捷徑、登入時啟動與登入時還原代理，均為可選項。 |

服務在同一時間只供一個 Windows 帳戶使用。電腦上另有帳戶安裝過 Clash# 時，可在安裝程式中把服務切換到目前的帳戶。原帳戶的應用程式與設定檔會保留，但不能繼續使用該服務。

</details>

## 獨立的安裝管理器

安裝、修復與解除安裝都會記錄進度。斷電或強制關機後，用同一個安裝程式重新開啟，它會先核對目前狀態，再提供「繼續」。在此之前，Clash# 不會啟動核心與透明代理。

安裝程式不會降級。本機版本比安裝套件新時，只能解除安裝，或改用同版本及更新的安裝套件修復。

請保留完整的解壓縮目錄。結束應用程式後，再次執行 `Setup.exe` 即可修復或解除安裝。更新時請執行新版目錄內的安裝程式。如果操作中斷，請重新執行原安裝程式並依提示繼續。

**更新**　開啟新版資料夾裡的安裝程式，確認已安裝版本與目標版本。示範使用兩個內部組建，從 `1.0.0.0` 更新至 `1.0.0.1`。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/upgrade.night.webp"><img src="../../assets/guide/zh-Hant/upgrade.day.webp" width="100%" alt="使用新版測試套件模擬升級"></picture>
</p>

**修復**　結束 Clash#，重新開啟目前版本的安裝程式並選擇修復。完成後可從同一個視窗重新啟動應用程式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/repair.night.webp"><img src="../../assets/guide/zh-Hant/repair.day.webp" width="100%" alt="使用目前的套件修復"></picture>
</p>

**解除安裝前**，請先在 **設定 › 資料** 匯出要保留的內容，並從系統匣安全結束。預設會移除安裝程式加入且不再使用的憑證。若關閉「解除安裝時移除 Clash# 安裝的憑證」，Windows 會繼續信任這些憑證，重新安裝時視為既有憑證。

在 **設定 › Windows 整合** 中套用過的 WSL、終端機與 Microsoft Store 修正也應先行還原。無法確認已還原時，安裝程式會停止解除安裝，避免留下指向已不存在的代理的環境變數。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/maintenance.night.webp"><img src="../../assets/screenshots/zh-Hant/maintenance.png" width="100%" alt="維護與憑證移除選項"></picture>
</p>

示範先關閉移除憑證的選項，再開啟並解除安裝。安裝程式只會移除自己安裝且已無其他用途的憑證。

目前版本會在解除安裝前提醒匯出資料。選擇「暫不解除安裝」可返回，確認後才開始移除。下方錄影早於這個步驟。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/remove.night.webp"><img src="../../assets/guide/zh-Hant/remove.day.webp" width="100%" alt="切換移除憑證選項，還原預設值後解除安裝"></picture>
</p>

> [!WARNING]
> 獨立版請透過 `Setup.exe` 解除安裝。僅在 Windows 的「設定 › 應用程式」移除應用程式套件，可能會留下 Mihomo 服務等系統元件。

若 Windows 中斷了安裝或更新，請等待系統完成進行中的應用程式操作，再從原本的完整目錄開啟同一份 `Setup.exe`，依提示繼續。若再次失敗，請保留診斷代碼。請勿手動刪除共用執行階段或安裝記錄。

深入了解如何核對下載來源與憑證指紋，請參閱 [安全說明](../../../SECURITY.md#verifying-a-download)。

深入了解首次啟動之後如何新增訂閱，請參閱 [訂閱、設定檔與節點](./subscriptions.md)。

---

[使用指南](./README.md) · [訂閱、設定檔與節點](./subscriptions.md)

<div align="center" dir="ltr">

[English](../en/installer.md) · [简体中文](../zh-Hans/installer.md) · **繁體中文** · [한국어](../ko/installer.md) · [Русский](../ru/installer.md) · [فارسی](../fa/installer.md)

</div>
