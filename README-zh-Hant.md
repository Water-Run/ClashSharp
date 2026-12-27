<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**Windows 原生 Mihomo 代理用戶端**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](./docs/guides/zh-Hant/installer.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · [简体中文](./README-zh.md) · **繁體中文** · [한국어](./README-ko.md) · [Русский](./README-ru.md) · [فارسی](./README-fa.md)

[安裝](./docs/guides/zh-Hant/installer.md) · [快速上手](./docs/guides/zh-Hant/subscriptions.md) · [使用指南](./docs/guides/zh-Hant/README.md) · [常見問題](./docs/guides/zh-Hant/faq.md) · [從原始碼構建](./docs/guides/zh-Hant/build.md)

<a href="./docs/guides/zh-Hant/README.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/home.night.webp"><img src="./docs/assets/guide/zh-Hant/home.day.webp" width="100%" alt="Windows 11 桌面中央的 Clash# 主控與即時磁貼"></picture></a>

</div>

> [!IMPORTANT]
> Clash# 1.0.0 尚未正式發行。首次發行僅透過 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) 提供獨立安裝程式。CI 產物僅供測試。下載與驗證方式見[安裝指南](./docs/guides/zh-Hant/installer.md)。

Clash# 是 Windows 上的代理用戶端，使用 [Mihomo](https://github.com/MetaCubeX/mihomo) 處理代理流量。

## Windows 原生

Clash# 是 Windows 原生的。這不止是技術上使用 C#、.NET 10 與 WinUI 3 開發，頁面遵循 Fluent 設計，以 MSIX 封裝，還包括大量對應 Windows 特定設計的功能：

- 主控頁使用類似 Windows 快速設定的磁貼，呈現狀態與常用操作
- 通知區域的圖示與選單，以及 Windows 系統通知
- 啟動時的代理衝突檢查；結束、當機或關機時還原系統代理，避免重新開機後無法上網
- WSL、終端機與 Microsoft Store 的網路診斷和修正
- 以 Windows 服務執行的透明代理（TUN）
- 獨立的安裝程式，負責安裝、更新、修復與解除安裝

以下畫面取自 Windows 11，訂閱與節點為示範資料。按一下畫面可開啟對應的指南。

## 介面

### 佈景主題與主題色

視窗使用 Mica 材質，控制項與圖示來自 WinUI 3 和 Fluent。深淺色預設跟隨 Windows，也可在 **設定** 中固定為其中一種。高對比度主題與文字縮放同樣有效。

<p align="center">
<a href="./docs/guides/zh-Hant/appearance.md"><picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/theme.still.webp"><img src="./docs/assets/guide/zh-Hant/theme.webp" width="100%" alt="切換明暗佈景主題並恢復跟隨系統"></picture></a>
</p>

主題色可沿用系統設定，或由色彩選擇器指定。選取標記、開關與磁貼使用同一顏色。

<p align="center">
<a href="./docs/guides/zh-Hant/appearance.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/accent.night.webp"><img src="./docs/assets/guide/zh-Hant/accent.day.webp" width="100%" alt="開啟自訂主題色選擇器"></picture></a>
</p>

介面語言共八種，切換後立即生效。波斯語的頁面、對話方塊與系統匣選單為由右至左佈局。

深入了解佈景主題、語言與單位，請參閱 [外觀與語言](./docs/guides/zh-Hant/appearance.md)。

### 磁貼

主控的磁貼分為資訊、操作與開關三類。預設顯示 12 塊，共 74 塊可選，譬如即時速率、目前節點、訂閱用量、系統代理狀態與 DNS 模式。

拖曳磁貼可調整順序，相鄰磁貼依序讓位。放開滑鼠前按 <kbd>Esc</kbd> 可取消。

<p align="center">
<a href="./docs/guides/zh-Hant/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/drag.night.webp"><img src="./docs/assets/guide/zh-Hant/drag.day.webp" width="100%" alt="拖曳節點，鄰近磁貼依序讓位"></picture></a>
</p>

開關類磁貼按一下即可切換。譬如按一下「透明代理」，磁貼變為主題色，下方的執行狀態顯示該設定是否已實際生效。

<p align="center">
<a href="./docs/guides/zh-Hant/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/toggle.night.webp"><img src="./docs/assets/guide/zh-Hant/toggle.day.webp" width="100%" alt="切換透明代理並核對執行狀態"></picture></a>
</p>

在「編輯磁貼」中可搜尋和勾選磁貼，或選用佈局範本。不需要的磁貼也可在主控中按右鍵取消固定。

<p align="center">
<a href="./docs/guides/zh-Hant/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/add.night.webp"><img src="./docs/assets/guide/zh-Hant/add.day.webp" width="100%" alt="在「編輯磁貼」勾選 DNS 模式，儲存後就會出現在主控。"></picture></a>
</p>

深入了解磁貼與版面配置範本，請參閱 [主控磁貼](./docs/guides/zh-Hant/tiles.md)。

### 通知區域

關閉主視窗時，Clash# 預設收起到通知區域，核心繼續執行。按兩下圖示可恢復視窗。需要停止執行時，使用選單中的「安全結束」。

<p align="center">
<a href="./docs/guides/zh-Hant/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/return.night.webp"><img src="./docs/assets/guide/zh-Hant/return.day.webp" width="100%" alt="關閉主視窗，再從通知區域按兩下還原"></picture></a>
</p>

圖示顏色表示目前的接管方式：灰色為未啟用或待命，綠色為系統代理，紫色為透明代理。執行狀態無法確認時也顯示為灰色。

<p align="center">
<a href="./docs/guides/zh-Hant/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/states.night.png"><img src="./docs/assets/guide/zh-Hant/states.day.png" width="100%" alt="灰色未接管、綠色系統代理與紫色透明代理"></picture></a>
</p>

右鍵選單可查看狀態、切換模式、前往頁面與開關透明代理，由 Windows 繪製。選單的項目和順序在 **設定 › 工作列托盤** 中調整。

<p align="center">
<a href="./docs/guides/zh-Hant/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/popups.night.webp"><img src="./docs/assets/guide/zh-Hant/popups.day.webp" width="100%" alt="從工作列時鐘旁的 Clash# 圖示開啟狀態、模式和頁面子功能表"></picture></a>
</p>

### 通知

通知經由 Windows 傳送，遵循系統的通知許可與專注設定，按一下後回到 Clash#。

<p align="center">
<a href="./docs/guides/zh-Hant/desktop.md"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/toast.night.webp"><img src="./docs/assets/screenshots/zh-Hant/toast.png" width="498" alt="Clash# 發出的 Windows 通知"></picture></a>
</p>

「啟用系統通知」是總開關，級別決定通知的範圍：

| 級別 | 通知的內容 |
| :--- | :--- |
| **僅重要** | 核心意外停止、透明代理服務無法使用、接管失敗、啟動檢查需要處理，以及目前訂閱到期或流量用盡。 |
| **預設** | 另包括模式變更、設定檔與節點選擇、匯入或更新失敗、觸發器訊息，以及目前訂閱三天內到期或流量已用 90%。 |
| **詳細** | 另包括匯入、更新、匯出與儲存設定成功。 |

深入了解系統匣與通知級別，請參閱 [通知與系統匣](./docs/guides/zh-Hant/desktop.md)。

## 網路接管

### 模式

Clash# 的模式以其對網路的作用命名，與常見名稱的對應如下：

| Clash# | 常見名稱 | 行為 |
| :--- | :--- | :--- |
| **未啟用** | 關閉 | 停止核心，還原系統代理。 |
| **待命** | 直連 | 核心執行，流量預設直連。 |
| **依規則接管** | 規則 | 按設定檔中的規則分流。 |
| **接管全部** | 全域 | 全部流量經由所選代理。 |

<p align="center">
<a href="./docs/guides/zh-Hant/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/mode.night.webp"><img src="./docs/assets/guide/zh-Hant/mode.day.webp" width="100%" alt="從待命切換為依規則接管，確認核心與系統代理狀態"></picture></a>
</p>

接管透過透明代理或 Windows 系統代理完成。透明代理即 TUN 模式，由 Windows 服務執行，預設開啟，不讀取系統代理的程式同樣受其接管。服務未部署時，改用系統代理。

> [!CAUTION]
> 透明代理接管整臺電腦的路由與 DNS。Clash# 按一臺電腦、一個互動使用者設計，不隔離多個使用者工作階段之間的流量。

### 還原系統代理

使用系統代理的用戶端若未正常結束，Windows 的代理設定仍會指向一個已無程式接聽的本機連接埠，常見的表現是重新開機後無法上網。Clash# 在接管前記錄原有設定，並在以下情形還原：

| 情形 | 處理 |
| :--- | :--- |
| 結束 Clash# | 停止核心，還原系統代理。 |
| Clash# 當機或被強制結束 | 獨立的復原處理程序隨即還原。 |
| Windows 關機、重新啟動或登出 | 在工作階段結束時還原。 |
| 斷電等未及還原的情形 | 由「登入時還原代理」在登入 Windows 時清理，無須啟動 Clash#。未註冊該項時，在下次啟動 Clash# 時清理。 |

還原只涉及仍為 Clash# 所寫入的值。其他程式在此期間修改的代理設定會保留。結束與關機時的還原可透過「結束時還原系統代理」關閉。

### 啟動檢查

啟動代理前，Clash# 檢查外部 mihomo 處理程序、連接埠占用、Windows 手動代理，以及其他 TUN 或 VPN 網路卡，並對可安全處理的項目提供修復。TUN 與 VPN 網路卡僅作提示，不會被停用。

啟動後的導引彙總訂閱、透明代理服務、登入時還原代理與代理殘留的狀態。

<p align="center">
<a href="./docs/guides/zh-Hant/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/guide.night.webp"><img src="./docs/assets/guide/zh-Hant/guide.day.webp" width="100%" alt="啟動檢查的四項結果"></picture></a>
</p>

### WSL、終端機與 Microsoft Store

這幾類程式不會自動採用 Windows 系統代理。**設定 › Windows 整合** 對其分別提供診斷、套用與還原：

<p align="center">
<a href="./docs/guides/zh-Hant/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/bridge.night.webp"><img src="./docs/assets/guide/zh-Hant/bridge.day.webp" width="100%" alt="Windows 整合中的網路修正"></picture></a>
</p>

| 對象 | 修正 | 說明 |
| :--- | :--- | :--- |
| **終端機** | 設定目前使用者的 `HTTP_PROXY`、`HTTPS_PROXY`、`ALL_PROXY` 與 `NO_PROXY`。 | 保留 `NO_PROXY` 中已有的例外。重新開啟終端機後生效。 |
| **WSL** | 設定上述變數，並透過 `WSLENV` 傳入 WSL。 | 支援 WSL 1，以及使用鏡像網路的 WSL 2。偵測到 NAT 時不作修改。 |
| **Microsoft Store** | 新增本機迴路豁免，使其可存取本機代理。 | 僅限 Microsoft Store，不涉及其他應用程式。 |

透明代理開啟時，終端機與 WSL 無須修正。

深入了解系統代理、透明代理與復原過程，請參閱 [接管模式與網路復原](./docs/guides/zh-Hant/network.md)。

### 使用的 Windows 機制

| 機制 | 用途 |
| :--- | :--- |
| **Windows 服務** | 執行透明代理，監督核心，並在限額內自動重新啟動。 |
| **啟動工作** | 「登入時啟動」與「登入時還原代理」各自註冊，互不依賴。 |
| **工作物件** | 核心隨所屬處理程序一同結束，不會遺留在背景。 |
| **資料保護（DPAPI）** | 加密儲存 MCP 的存取權杖。 |
| **剪貼簿選項** | 複製含權杖的 MCP 設定時，不寫入剪貼簿歷程記錄，也不參與雲端同步。 |
| **MSIX** | 提供應用程式識別、開始功能表項目與按使用者的安裝註冊。 |

## 安裝

系統需求為 Windows 11 x64，或具備桌面體驗的 Windows Server 2025。無須預裝 .NET。

1. 正式發行後，從 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) 下載安裝套件，並[核對雜湊值與簽章](./SECURITY.md#verifying-a-download)。
2. 將 ZIP 完整解壓縮至本機目錄，以準備使用 Clash# 的帳戶執行 `Setup.exe`。
3. 選擇安裝選項，並確認系統管理員授權。

<p align="center">
<a href="./docs/guides/zh-Hant/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/install.night.webp"><img src="./docs/assets/guide/zh-Hant/install.day.webp" width="100%" alt="從執行安裝程式到啟動 Clash#"></picture></a>
</p>

安裝套件使用自我簽署的憑證，首次執行時 Windows 可能提示「未知的發行者」或顯示 SmartScreen。安裝程式會將所需憑證放入 Trusted People 憑證存放區，無須手動匯入。

再次執行 `Setup.exe` 可修復或解除安裝，執行新版本的 `Setup.exe` 可更新。現有設定與資料在更新後保留。

<p align="center">
<a href="./docs/guides/zh-Hant/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/upgrade.night.webp"><img src="./docs/assets/guide/zh-Hant/upgrade.day.webp" width="100%" alt="使用新版測試套件模擬升級"></picture></a>
</p>

> [!WARNING]
> 解除安裝應透過 `Setup.exe` 進行。僅在 Windows 的「設定 › 應用程式」中移除時，Mihomo 服務等電腦層級資源會遺留。

深入了解安裝、更新與解除安裝，請參閱 [安裝、更新與解除安裝](./docs/guides/zh-Hant/installer.md)。

## 快速上手

使用 Clash# 需要一個 Clash 訂閱。

1. 在 **代理 › 連結** 中新增訂閱。
2. 在 **代理 › 設定檔** 中選擇匯入的設定檔，按一下「設為目前」。
3. 在 **代理 › 節點** 中選擇節點，可先測試延遲。
4. 在 **主控** 中選擇 **依規則接管**。

<p align="center">
<a href="./docs/guides/zh-Hant/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/select.night.webp"><img src="./docs/assets/guide/zh-Hant/select.day.webp" width="100%" alt="啟用 Atlas 設定檔並切換到 Singapore 01"></picture></a>
</p>

本機混合連接埠預設為 `10000`，HTTP 與 SOCKS 共用，可在 **設定 › 代理** 中修改。

深入了解訂閱、策略群組與自動更新，請參閱 [訂閱、設定檔與節點](./docs/guides/zh-Hant/subscriptions.md)。

## 其他功能

| | |
| :--- | :--- |
| **[觸發器](./docs/guides/zh-Hant/triggers.md)** | 在流量、時間或連線數等條件滿足時執行操作，譬如切換模式或傳送通知。 |
| **[MCP 伺服器](./docs/guides/zh-Hant/agent.md)** | 供本機 Agent 讀取狀態、診斷與控制代理。預設關閉，僅接聽迴路位址，各項權限獨立授予。 |
| **[備份、日誌與統計](./docs/guides/zh-Hant/data.md)** | 匯入與匯出設定和訂閱，按設定檔、節點與時間查看流量統計。 |
| **[中國大陸特色功能](./docs/guides/zh-Hant/regions.md)** | 調整地區名稱與旗幟的顯示。僅作用於介面，不修改設定檔，也不影響網路存取。 |

深入了解各項功能，請參閱 [使用指南](./docs/guides/zh-Hant/README.md)。遇到問題時，請參閱 [常見問題](./docs/guides/zh-Hant/faq.md)。深入了解編譯方式，請參閱 [從原始碼構建](./docs/guides/zh-Hant/build.md)。

## 許可

代理核心為 MetaCubeX 的 [mihomo](https://github.com/MetaCubeX/mihomo)，以 GPL-3.0 釋出。GeoIP 與 ASN 採用 [DB-IP Lite](https://db-ip.com/db/lite.php)（[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)），GeoSite 採用 [v2fly/domain-list-community](https://github.com/v2fly/domain-list-community)（MIT）。

Clash# 以 [AGPL-3.0](./LICENSE) 許可釋出。
