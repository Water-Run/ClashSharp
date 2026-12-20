<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**Windows 原生 Mihomo 代理用戶端**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](#安裝)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · [简体中文](./README-zh.md) · **繁體中文** · [한국어](./README-ko.md) · [Русский](./README-ru.md) · [فارسی](./README-fa.md)

[磁貼](#磁貼) · [通知區域](#通知區域) · [獨立的安裝管理器](#獨立的安裝管理器) · [安裝](#安裝) · [快速上手](#快速上手)

<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/home.night.webp"><img src="./docs/assets/guide/zh-Hant/home.day.webp" width="100%" alt="Windows 11 桌面中央的 Clash# 主控與即時磁貼"></picture>

</div>

> [!IMPORTANT]
> Clash# 1.0.0 正在進行發行前驗證，尚未正式發行。CI 產物供測試使用。取得安裝套件與驗證檔案的方法見[安裝](#安裝)。

Clash# 使用 [Mihomo](https://github.com/MetaCubeX/mihomo) 處理代理流量。應用程式以 C#、.NET 10 和 WinUI 3 建置，透過 MSIX 散佈，隨附的安裝程式負責安裝、修復、升級和解除安裝。

畫面取自 Windows 11 沙箱。訂閱、節點與流量來自本機示範環境。除了佈景主題對照圖，其餘配圖都會依瀏覽器的色彩偏好顯示。啟用「減少動態效果」時，動畫會改為靜態圖片。

## 為什麼選擇 Clash#

| | |
| :--- | :--- |
| **Windows 原生體驗** | 採用 WinUI 3 控制項，整合 Windows 通知中心、工作列通知區域與系統代理設定。 [詳細瞭解](#windows-原生體驗) |
| **Windows 功能一步到位** | 安裝程式會設定套件憑證及選用的 Mihomo 服務。結束應用程式、異常中斷或下次啟動時可還原代理設定。 [詳細瞭解](#windows-功能一步到位) |
| **為 Agent 而備** | 本機 MCP 伺服器讓 Agent 讀取真實狀態，並且僅在你允許時才能修改。每項權限都是獨立開關。[詳細瞭解](#經你許可的-agentmcp) |
| **獨立的安裝管理器** | `Setup.exe` 負責安裝、修復、更新與解除安裝。操作中斷後可從已記錄的步驟繼續。 [詳細瞭解](#獨立的安裝管理器) |
| **會解釋自己的自動化** | 觸發器在全部條件滿足後按順序執行動作。[詳細瞭解](#觸發器) |
| **中國大陸特色功能** | 可選的地區名稱、旗幟與文字顯示規範，僅作用於介面。[詳細瞭解](#中國大陸特色功能) |
| **資料可攜帶** | 設定、設定檔與訂閱可匯出匯入；日誌可匯出；統計資料長期留存。[詳細瞭解](#資料可攜帶) |

## Windows 原生體驗

主控磁貼、系統通知和系統匣選單都能直接操作。你可以在主視窗查看即時流量，也可以在工作列切換接管模式。

### 磁貼

主控採用 Windows 磁貼的配置方式。預設顯示 12 塊磁貼，共有 74 塊可選，可查看核心狀態、即時速率、累計流量、目前節點、延遲、使用中的連線、訂閱用量與到期時間。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/wall.night.webp"><img src="./docs/assets/guide/zh-Hant/wall.day.webp" width="100%" alt="預設版面中的 12 塊磁貼"></picture>
</p>

速率磁貼上的折線顯示最近 60 次取樣。把它和本次執行流量放在一起，就能同時看到目前的速度與開啟程式以來的用量。訂閱用量則以伺服器回傳的額度為準。

按一下**讀數**可查看詳細資料。**操作**磁貼可測試連線、查詢公用 IP 或開啟設定。**開關**可直接變更功能狀態。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/types.night.webp"><img src="./docs/assets/guide/zh-Hant/types.day.webp" width="100%" alt="資訊、操作與開關磁貼對照"></picture>
</p>

#### 拖曳一塊磁貼

按住「節點」往右拖曳，經過「延遲」和「活動連線」時，這兩塊磁貼會依序讓出位置。放開滑鼠就能固定位置，放開前按 <kbd>Esc</kbd> 可取消移動。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/drag.night.webp"><img src="./docs/assets/guide/zh-Hant/drag.day.webp" width="100%" alt="拖曳節點，鄰近磁貼依序讓位"></picture>
</p>

#### 從讀數查看詳細資料

按一下「訂閱用量」，即可查看已用流量、總額與剩餘額度，再從詳細資料前往「連結」。 例如，速率和本次執行流量可前往「統計資料」，活動連線可前往「連線」，DNS 模式可前往「設定檔」。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/detail.night.webp"><img src="./docs/assets/guide/zh-Hant/detail.day.webp" width="792" alt="從訂閱用量的詳細資料前往連結頁面"></picture>
</p>

按一下「連線測試」，會依目前的網路路徑逐一檢查。示範沙箱無法連上外部網路，三個目標都無法連線。按一下結果即可重試。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/action.night.webp"><img src="./docs/assets/guide/zh-Hant/action.day.webp" width="792" alt="在離線環境執行連線測試並逐一查看結果"></picture>
</p>

#### 在主控切換功能

「系統代理」顯示 Windows 目前的代理狀態。「透明代理」可直接開關。切換後，查看主值下方的執行狀態，就能確認設定是否已生效。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/toggle.night.webp"><img src="./docs/assets/guide/zh-Hant/toggle.day.webp" width="100%" alt="切換透明代理並核對執行狀態"></picture>
</p>

下圖將系統代理讀數與八個開關排成三列。依序切換連線採樣與 URL 文字遮罩時，磁貼的文字和底色會一起改變。圖中的藍色取自 Windows 的主題色。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/checks.night.webp"><img src="./docs/assets/guide/zh-Hant/checks.day.webp" width="100%" alt="切換連線採樣與 URL 文字遮罩"></picture>
</p>

#### 取消固定

在「延遲」上按右鍵，選取 **從主控取消固定**。後面的磁貼會自動補位。這只會改變版面配置，隨時可以在「編輯磁貼」重新勾選。使用觸控或手寫筆時，滑動可捲動頁面，長按可開啟功能表。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/unpin.night.webp"><img src="./docs/assets/guide/zh-Hant/unpin.day.webp" width="100%" alt="從快顯功能表取消固定延遲磁貼"></picture>
</p>

### 編輯磁貼與版面配置

開啟 **編輯磁貼**，在「版面配置範本」選擇預設、較多、精簡、技術向、一般使用或所有磁貼，再勾選想顯示的項目。「全部顯示」和「全部隱藏」可批次選取。「還原建議版面配置」會重新選取預設的 12 塊磁貼。

選擇 **技術向** 並儲存後，主控會展開為 21 塊磁貼。捲動頁面即可查看下方的項目。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/preset.night.webp"><img src="./docs/assets/guide/zh-Hant/preset.day.webp" width="100%" alt="套用包含 21 塊磁貼的技術向範本"></picture>
</p>

也可以只新增一項。回到預設版面配置，搜尋 `DNS`，勾選「DNS 模式」，計數便會從 12 變成 13。「儲存為範本」可為這組選擇命名，例如 `Work`。要套用到主控，再按編輯器下方的「儲存」。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/filter.night.webp"><img src="./docs/assets/guide/zh-Hant/filter.day.webp" width="720" alt="搜尋 DNS 模式並為版面配置命名"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/tiles-editor.night.webp"><img src="./docs/assets/screenshots/zh-Hant/tiles-editor.png" width="49%" alt="磁貼編輯器"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/tiles-technical.night.webp"><img src="./docs/assets/screenshots/zh-Hant/tiles-technical.png" width="49%" alt="技術向版面配置"></picture>
</p>

自訂範本可以個別刪除，也可以還原內建範本。匯出設定時，會一併保留目前的版面配置和範本。

<details>
<summary>展開查看所有 74 塊磁貼</summary>

這張完整配置圖由捲動時的連續畫面拼接而成。速率、記憶體與累計流量以各段擷取當下為準。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/grid.night.webp"><img src="./docs/assets/guide/zh-Hant/grid.day.webp" width="100%" alt="所有磁貼，包含速率、連線、訂閱、DNS、通知與系統設定"></picture>
</p>

</details>

### 通知

Clash# 透過 Windows 發送通知。橫幅和通知中心的顯示方式依照系統設定。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/toast.night.webp"><img src="./docs/assets/screenshots/zh-Hant/toast.png" width="356" alt="Clash# 發出的 Windows 通知"></picture>
</p>

Clash# 告訴你發生了什麼變化、與哪個項目有關、接下來該做什麼，其餘時間保持安靜。「啟用系統通知」是總開關，級別決定通知的多寡：

| 級別 | 會通知的內容 |
| :--- | :--- |
| **僅重要** | 核心意外停止、透明代理服務無法使用、接管未能套用或驗證、啟動檢查需要處理，以及目前訂閱已到期或流量已用完。 |
| **預設** | 上述內容，加上模式與透明代理變更、設定檔與節點選擇、匯入或更新失敗、測試逾時、觸發器訊息，以及目前訂閱三天內到期或流量已用到 90%。 |
| **詳細** | 以上全部，加上匯入、更新、匯出與設定儲存成功。 |

訂閱提醒每個階段只發一次，續費或流量重置後重新開始。失敗通知帶有與頁面相同的原因和支援代碼，不必開啟視窗也能知道原因。被動檢查、已取消的操作與取樣不會產生通知。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/notify.night.webp"><img src="./docs/assets/guide/zh-Hant/notify.day.webp" width="100%" alt="選擇通知層級並展開通知內容"></picture>
</p>

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/settings-notifications.night.webp"><img src="./docs/assets/screenshots/zh-Hant/settings-notifications.png" width="100%" alt="通知設定"></picture>
</p>

</details>

### 通知區域

在通知區域的 Clash# 圖示上按右鍵，即可查看狀態、切換模式、開啟頁面或安全結束。波斯語的子功能表會向左展開。

在 **設定 › 工作列托盤** 啟用圖示色彩指示，就能從圖示辨識目前的接管方式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/states.night.png"><img src="./docs/assets/guide/zh-Hant/states.day.png" width="100%" alt="灰色未接管、綠色系統代理與紫色透明代理"></picture>
</p>

透明代理生效時會優先顯示紫色。暫時無法確認執行狀態時，也會顯示灰色。展開「狀態」可查看模式與流量。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/popups.night.webp"><img src="./docs/assets/guide/zh-Hant/popups.day.webp" width="594" alt="展開狀態、模式與頁面子功能表"></picture>
</p>

展開「模式」可以直接切換，展開「頁面」則可前往對應位置。把常用項目移到前面，下次開啟功能表就能看到。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/traysettings.night.webp"><img src="./docs/assets/guide/zh-Hant/traysettings.day.webp" width="765" alt="編輯工作列托盤的項目和順序"></picture>
</p>

按視窗右上角的關閉按鈕，預設會收起視窗，核心繼續執行。展開工作列的隱藏圖示，按兩下 Clash# 即可回到主控。要停止執行，請選擇「安全結束」。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/return.night.webp"><img src="./docs/assets/guide/zh-Hant/return.day.webp" width="100%" alt="關閉主視窗，再從通知區域按兩下還原"></picture>
</p>

### 外觀與主題色

佈景主題可跟隨 Windows，也可單獨選擇淺色或深色。主題色可以沿用系統設定，或透過色彩選擇器自行指定。選取標記和開關會隨之變色。

<p align="center">
<img src="./docs/assets/screenshots/zh-Hant/master.png" alt="淺色主題下的 Clash# 主控頁" width="49%" />&nbsp;<img src="./docs/assets/screenshots/zh-Hant/master-dark.png" alt="深色主題下的 Clash# 主控頁" width="49%" />
</p>

<p align="center">
<picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/theme.still.webp"><img src="./docs/assets/guide/zh-Hant/theme.webp" width="100%" alt="切換明暗佈景主題並恢復跟隨系統"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/accent.night.webp"><img src="./docs/assets/guide/zh-Hant/accent.day.webp" width="738" alt="開啟自訂主題色選擇器"></picture>
</p>

### 按 Windows 本來的方式使用系統機制

| Windows 機制 | Clash# 如何使用 |
| :--- | :--- |
| **Fluent 設計與材質** | 原生 WinUI 3 控制元件與 Fluent 圖示，跟隨系統的淺色／深色主題與系統主題色，支援高對比度主題與文字縮放。 |
| **通知** | 真正的 Windows 通知，一個總開關加三個級別，點選後回到應用程式。Windows 自身的通知許可與專注設定始終生效。 |
| **通知區域** | 托盤圖示以顏色表示目前狀態，選單提供常用操作。 |
| **開機啟動** | 登入時啟動使用 Windows 自己的啟動註冊；另有獨立的登入清理項，可不等應用啟動就還原代理。 |
| **服務** | 透明代理執行在由服務控制管理器管理的 Windows 服務中，對核心進行監督並在失敗時自動重啟。 |
| **認證資訊保護** | Agent 令牌與控制器認證資訊由 Windows 資料保護機制保護。 |
| **處理程序生命週期** | 子處理程序放入工作物件，應用程式停止後不會遺留核心處理程序。 |
| **Windows 代理設定** | 接管系統代理，並原樣還原被它替換的內容。 |
| **MSIX 打包** | 提供應用程式識別、開始功能表項目與目前使用者的安裝註冊。 |
| **介面語言** | 八種介面語言即時切換，含從右到左佈局的波斯語。 |

### 八種語言

介面文字即時切換語言，色彩名稱等少數由 Windows 提供的文字在下次啟動後跟隨；波斯語會把頁面、對話方塊和系統匣選單鏡像為由右至左。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hans/master-dark.png"><img src="./docs/assets/screenshots/zh-Hans/master.png" width="24%" alt="简体中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hant/master-dark.png"><img src="./docs/assets/screenshots/zh-Hant/master.png" width="24%" alt="繁體中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/en/master-dark.png"><img src="./docs/assets/screenshots/en/master.png" width="24%" alt="English"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ru/master-dark.png"><img src="./docs/assets/screenshots/ru/master.png" width="24%" alt="Русский"></picture><br>
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fr/master.night.webp"><img src="./docs/assets/screenshots/fr/master.png" width="24%" alt="Français"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/de/master.night.webp"><img src="./docs/assets/screenshots/de/master.png" width="24%" alt="Deutsch"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/fa/master-dark.png"><img src="./docs/assets/screenshots/fa/master.png" width="24%" alt="فارسی"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ko/master-dark.png"><img src="./docs/assets/screenshots/ko/master.png" width="24%" alt="한국어"></picture>
</p>

## Windows 功能一步到位

### 模式

Clash# 以模式對網路的作用為其命名：

| Clash# | 常見名稱 | 行為 |
| :--- | :--- | :--- |
| **未啟用** | 關閉 | 停止核心，還原系統代理。 |
| **待命** | 直連 | 核心執行，流量預設直連。 |
| **依規則接管** | 規則 | 按設定檔中的規則分流。 |
| **接管全部** | 全域性 | 全部流量經由所選代理。 |

透明代理（TUN）由 **設定 › 代理** 中的「透明代理」控制，預設開啟。開啟且 Mihomo 服務可用時，接管透過 TUN 完成，不讀取系統代理的程式同樣受其覆蓋；服務未部署時，接管改由 Windows 系統代理完成。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/mode.night.webp"><img src="./docs/assets/guide/zh-Hant/mode.day.webp" width="846" alt="從待命切換為依規則接管，確認核心與系統代理狀態"></picture>
</p>

> [!CAUTION]
> 透明代理接管整臺電腦的路由與 DNS。Clash# 按「一臺電腦、一個互動使用者」設計，不提供多使用者會話之間的流量隔離。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/settings-proxy.night.webp"><img src="./docs/assets/screenshots/zh-Hant/settings-proxy.png" width="100%" alt="代理設定"></picture>
</p>

### 無需操心的恢復

| 情形 | Clash# 的做法 |
| :--- | :--- |
| 你結束應用程式 | 停止核心，並還原歸 Clash# 所有的系統代理（可設定）。 |
| 應用程式當機 | 復原處理程序立即還原系統代理。 |
| Windows 先於恢復而關機 | 下次啟動時檢測並清理殘留；若註冊了啟動清理，則在登入時清理。 |
| 核心意外停止 | 通知你，並由服務在限額內重啟核心。 |
| 接管無法驗證 | 失敗的變更會被保留並如實報告，而不是當作已應用；你的下一次操作會處理它。 |

### 啟動檢查與原生修正

啟動代理前，Clash# 會檢查外部 mihomo 處理程序、埠占用、Windows 手動代理以及其他 TUN／VPN 網路卡，並對可安全處理的項目提供修復。**設定 › Windows 整合** 分別診斷不讀取系統代理的 WSL、終端與 Microsoft Store 應用，並逐項應用或撤銷修正。

先在「啟動檢查」查看訂閱、服務、登入時還原與代理殘留。若只有特定類型的程式無法連線，再前往「Windows 整合」檢查對應的修正項目。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/guide.night.webp"><img src="./docs/assets/guide/zh-Hant/guide.day.webp" width="49%" alt="啟動檢查的四項結果"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/bridge.night.webp"><img src="./docs/assets/guide/zh-Hant/bridge.day.webp" width="49%" alt="Windows 整合中的網路修正"></picture>
</p>

終端機修正會保留 `NO_PROXY` 裡的內網例外。若其中有 `*`，請先確認是否要讓所有位址都略過代理。變更後請重新開啟終端機。WSL 的本機代理橋接支援 WSL 1 和鏡像網路。偵測到 NAT 或無法識別網路模式時，會保留原設定。

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/settings-startup.night.webp"><img src="./docs/assets/screenshots/zh-Hant/settings-startup.png" width="100%" alt="啟動設定"></picture>
</p>

</details>

## 經你許可的 Agent（MCP）

本機 MCP 伺服器將 Agent 接入真實的狀態、設定、設定檔、診斷及留存歷史。它預設關閉，僅監聽回送位址（`http://127.0.0.1:20000/mcp`）。各項權限獨立開關，代理狀態控制需要另外授權，Agent 無法修改自己的權限。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/mcp.night.webp"><img src="./docs/assets/guide/zh-Hant/mcp.day.webp" width="100%" alt="展開 MCP 伺服器的各項權限"></picture>
</p>

1. 開啟 **設定 › MCP 伺服器**，啟用伺服器並選擇授權範圍。僅預選狀態讀取。
2. 點選 **套用變更**，確認實際狀態為 **執行中**。
3. 點選 **複製用戶端設定**，將端點及認證標頭設定到支援 Streamable HTTP 的客戶端。這份複製內容會被排除在 Windows 剪貼簿歷史和雲端同步之外。

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/settings-mcp.night.webp"><img src="./docs/assets/screenshots/zh-Hant/settings-mcp.png" width="100%" alt="MCP 伺服器設定"></picture>
</p>

</details>

權限組合與疑難排解見[連線與權限指南](./docs/guides/native-agent.zh-CN.md)。

## 獨立的安裝管理器

`Setup.exe` 為目前的 Windows 帳戶安裝應用程式，設定電腦層級的元件時會要求系統管理員授權。安裝程式支援八種語言，預設跟隨 Windows 顯示語言，也可在開始前於右上角切換。

從完整解壓縮的資料夾執行安裝程式，確認選項後開始安裝，再從完成畫面啟動 Clash#。以下畫面使用隔離環境中的簽署測試套件，省略部分等待時間。首次啟動的介面語言取決於安裝時選擇的環境設定。片尾已將應用程式切換為繁體中文。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/entry.night.webp"><img src="./docs/assets/guide/zh-Hant/entry.day.webp" width="49%" alt="Windows 桌面上的安裝選項"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/finished.night.webp"><img src="./docs/assets/guide/zh-Hant/finished.day.webp" width="49%" alt="安裝完成後的啟動按鈕"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/install.night.webp"><img src="./docs/assets/guide/zh-Hant/install.day.webp" width="100%" alt="從執行安裝程式到啟動 Clash#"></picture>
</p>

請保留完整的解壓縮目錄。結束應用程式後，再次執行 `Setup.exe` 即可修復或解除安裝。更新時請執行新版目錄內的安裝程式。如果操作中斷，請重新執行原安裝程式並依提示繼續。

**更新**　開啟新版資料夾裡的安裝程式，確認已安裝版本與目標版本。示範使用兩個內部組建，從 `1.0.0.0` 更新至 `1.0.0.1`。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/upgrade.night.webp"><img src="./docs/assets/guide/zh-Hant/upgrade.day.webp" width="747" alt="使用新版測試套件模擬升級"></picture>
</p>

**修復**　結束 Clash#，重新開啟目前版本的安裝程式並選擇修復。完成後可從同一個視窗重新啟動應用程式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/repair.night.webp"><img src="./docs/assets/guide/zh-Hant/repair.day.webp" width="747" alt="使用目前的套件修復"></picture>
</p>

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/installer.night.webp"><img src="./docs/assets/screenshots/zh-Hant/installer.png" width="738" alt="首次安裝"></picture>
</p>

</details>

## 觸發器

觸發器在全部條件滿足後，按順序執行一組動作。條件包括進入程式、啟動代理、某級別的通知、單位時間內流量、本次執行流量、速率、活動連線數、執行時間與系統時間。動作包括切換模式、關閉連線、開關透明代理、連線取樣或登入時啟動、傳送通知與結束程式。每個觸發器會顯示最近一次觸發的時間。

若想在本次執行的流量達到指定值時收到提醒，可先選擇本次執行流量作為條件，設定臨界值，再加入傳送通知的動作。只加入這個動作會保留目前的代理模式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/trigger.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/trigger.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/trigger.night.webp"><img src="./docs/assets/guide/zh-Hant/trigger.day.webp" width="100%" alt="在觸發器編輯器選擇條件"></picture>
</p>

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/triggers.night.webp"><img src="./docs/assets/screenshots/zh-Hant/triggers.png" width="100%" alt="觸發器"></picture>
</p>

</details>

## 中國大陸特色功能

面向在中國大陸使用 Clash# 的可選顯示規範，位於 **設定 › 中國大陸特色功能**。它們只改變介面的顯示：設定檔、日誌、搜尋、複製內容與匯出資料不會被修改，也不會阻止任何網路存取。

「內建審核過濾」決定規範的範圍，後一項包含前一項的全部內容：

| 選項 | 介面顯示 |
| :--- | :--- |
| **僅旗幟替換** | 臺灣顯示為中華人民共和國國旗；香港與澳門保留各自的區旗。 |
| **僅旗幟替換和文字補全** | 地區名稱也遵循同一規範，例如「中國香港」「中國澳門」「中國臺灣」。 |
| **旗幟替換, 文字補全和關鍵字過濾** | 顯示文字中的一小批敏感中文詞彙也會被遮蓋。 |

預設為旗幟替換和文字補全，選擇 **不啟用** 即全部關閉。另有獨立開關「遮罩顯示文字中的已標記 URL」，會遮蓋內建名單中的位址，預設關閉。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/region.night.webp"><img src="./docs/assets/guide/zh-Hant/region.day.webp" width="100%" alt="選擇地區名稱與旗幟的顯示方式"></picture>
</p>

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/settings-china.night.webp"><img src="./docs/assets/screenshots/zh-Hant/settings-china.png" width="100%" alt="中國大陸特色功能設定"></picture>
</p>

</details>

## 資料可攜帶

**設定 › 資料** 可將 Clash# 設定匯出為單個檔案（可選包含代理設定與訂閱），並再次匯入。日誌可單獨匯出為 SQLite 資料庫。流量、連線、節點健康與規則命中統計儲存在本機，按設定檔、節點與時間彙總，清理前提供預覽。逐筆的原始連線記錄保留 90 天後自動刪除；總流量、每日流量以及按設定檔、節點和規則的統計會一直保留，直到你手動清理。

備份可能包含訂閱網址與認證資訊，請妥善保管。程式會在確認匯入前檢查檔案結構。若啟動時無法驗證執行設定，請先備份現有資料，再選擇保留資料並重新開始。原目錄會移至別處，新目錄使用預設設定。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/backup.night.webp"><img src="./docs/assets/guide/zh-Hant/backup.day.webp" width="756" alt="匯出前選擇備份範圍"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/statistics.night.webp"><img src="./docs/assets/screenshots/zh-Hant/statistics.png" width="49%" alt="統計資料"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/settings-data.night.webp"><img src="./docs/assets/screenshots/zh-Hant/settings-data.png" width="49%" alt="資料設定"></picture>
</p>

## 安裝

**系統要求**：Windows 11 x64，或帶桌面體驗的 Windows Server 2025。

正式發行後，可在 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) 取得 Windows x64 安裝套件、`SHA256SUMS.txt` 與發行說明。

1. 下載同一版本的 `ClashSharp-1.0.0-win-x64.zip` 與 `SHA256SUMS.txt`，[核對雜湊值與簽章](./SECURITY.md#verifying-a-download)。
2. 將 ZIP 完整解壓縮至本機目錄，保留 `Setup.exe`、`payload` 與其他檔案的相對位置。使用要執行 Clash# 的帳戶開啟 `Setup.exe`，無須預裝 .NET。
3. 選擇安裝選項，依提示確認系統管理員授權。電腦上沒有 Clash# 憑證時，安裝程式會將套件憑證加入 Windows 的 Trusted People 憑證存放區。

安裝套件使用長期自我簽署的憑證。首次執行時，Windows 可能顯示「未知的發行者」或 SmartScreen 提示。簽章遺失、雜湊值不符或無法確認來源時，請停止安裝。無須手動將憑證加入受信任的根憑證授權單位。

**解除安裝前**，請先在 **設定 › 資料** 匯出要保留的內容，並從系統匣安全結束。預設會移除安裝程式加入且不再使用的憑證。若關閉「解除安裝時移除 Clash# 安裝的憑證」，Windows 會繼續信任這些憑證，重新安裝時視為既有憑證。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/maintenance.night.webp"><img src="./docs/assets/screenshots/zh-Hant/maintenance.png" width="702" alt="維護與憑證移除選項"></picture>
</p>

示範先關閉移除憑證的選項，再開啟並解除安裝。安裝程式只會移除自己安裝且已無其他用途的憑證。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/remove.night.webp"><img src="./docs/assets/guide/zh-Hant/remove.day.webp" width="747" alt="切換移除憑證選項，還原預設值後解除安裝"></picture>
</p>

> [!WARNING]
> 解除安裝應透過 `Setup.exe` 進行。僅在 Windows 的「設定 › 應用程式」中移除時，Mihomo 服務等電腦層級資源不會同步清理。

## 快速上手

訂閱提供設定檔。目前的設定檔決定可用的代理群組和規則。手動選擇的節點只影響經過該群組的流量。

1. 在 **代理 › 連結** 新增訂閱。下載和驗證期間，兩個新增按鈕會暫時停用。下載失敗可重試匯入，無須再次新增連結。
2. 在 **代理 › 設定檔** 選取剛匯入的設定檔，設為目前的設定檔。
3. 在 **主控** 中選擇 **依規則接管**。
4. 在 **代理 › 節點** 中選擇節點，可先進行延遲測試。

### 連結下載失敗時

第一次要求示範訂閱 `Atlas` 時，本機伺服器回傳 HTTP 503。伺服器恢復後，直接在原有項目按 **重試匯入**。下載並驗證成功後，就能在「設定檔」找到它。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/import.night.webp"><img src="./docs/assets/guide/zh-Hant/import.day.webp" width="100%" alt="本機訂閱第一次回傳 503，重試匯入成功"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/links.night.webp"><img src="./docs/assets/screenshots/zh-Hant/links.png" width="49%" alt="訂閱連結"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/profiles.night.webp"><img src="./docs/assets/screenshots/zh-Hant/profiles.png" width="49%" alt="設定檔"></picture>
</p>

### 從設定檔到節點

將 `Atlas` 設為目前的設定檔，再到「節點」的手動選擇群組切換至 `Singapore 01`。若連線仍未經過預期的節點，可到「規則」核對比對順序。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/select.night.webp"><img src="./docs/assets/guide/zh-Hant/select.day.webp" width="100%" alt="啟用 Atlas 設定檔並切換到 Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/nodes.night.webp"><img src="./docs/assets/screenshots/zh-Hant/nodes.png" width="49%" alt="節點"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/rules.night.webp"><img src="./docs/assets/screenshots/zh-Hant/rules.png" width="49%" alt="規則"></picture>
</p>

從其他用戶端移轉時，先保留原有設定檔與訂閱。確認新設定檔可用後，結束原用戶端，再次檢查連接埠、系統代理與 TUN 狀態。兩套用戶端同時接管網路可能造成衝突。

Clash# 每次啟動時顯示啟動導引，彙總訂閱、透明代理服務、啟動還原與代理殘留的檢查結果。該提示可在 **設定 › 啟動時** 中關閉。

本地混合埠預設為 `10000`，HTTP 與 SOCKS 共用。不讀取系統代理的程式可直接使用 `127.0.0.1:10000`。埠可在 **設定 › 代理** 中修改。

關閉主視窗時，Clash# 預設最小化到托盤並繼續執行。結束應使用托盤選單中的「安全結束」；結束時預設停止核心並還原系統代理。

啟用托盤色彩指示後，可從「狀態」核對圖示。

<table>
<tr>
<td align="center" valign="middle" rowspan="3" width="27%"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/tray-menu.night.webp"><img src="./docs/assets/screenshots/zh-Hant/tray-menu.png" width="174" alt="托盤選單"></picture></td>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="灰色托盤圖示" /></td>
<td><strong>未啟用或待命</strong><br>先確認核心是否正在執行，再查看目前的模式。</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="綠色托盤圖示" /></td>
<td><strong>系統代理</strong><br>已由 Windows 系統代理接管。使用自有代理設定的程式可能需要個別設定。</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="紫色托盤圖示" /></td>
<td><strong>透明代理</strong><br>已由 TUN 接管。可在主控的「透明代理」磁貼核對執行狀態。</td>
</tr>
</table>

### 頁面

| 頁面 | 用途 |
| :--- | :--- |
| **主控** | 切換模式；以磁貼顯示核心狀態、速率、流量、延遲、訂閱用量、公網 IP 等資訊。 |
| **代理** | 節點、設定檔（含歷史版本）、訂閱連結與規則。 |
| **觸發器** | 自動化任務，自上而下依次評估。 |
| **連線** | 作用中連線及其所屬處理程序、命中規則與代理路徑。 |
| **統計資料** | 按設定檔、節點與時間彙總的長期統計；系統日誌亦由此進入。 |
| **設定** | 語言與外觀、啟動、代理、Windows 整合、MCP 伺服器與權限、通知、托盤、中國大陸特色功能與資料備份。 |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/connections.night.webp"><img src="./docs/assets/screenshots/zh-Hant/connections.png" width="49%" alt="連線"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/about.night.webp"><img src="./docs/assets/screenshots/zh-Hant/about.png" width="49%" alt="應用程式資訊與版本"></picture>
</p>

## 常見問題

<details>
<summary><b>WSL、終端或 Microsoft Store 應用無法透過代理存取網路</b></summary>
<br />

部分程式不會自動採用 Windows 系統代理。**設定 › Windows 整合** 可分別診斷 WSL、終端機和 Microsoft Store。變更環境變數後請重新開啟終端機。商店修正只調整 Microsoft Store 的本機回送豁免。
</details>

<details>
<summary><b>啟動時提示衝突</b></summary>
<br />

衝突檢查涵蓋四類情況：外部 mihomo 處理程序、代理埠被佔用、Windows 手動代理已開啟、存在其他 TUN 或 VPN 網路卡。對話方塊逐項說明，並對可安全處理的項目提供修復操作。TUN 與 VPN 網路卡僅作提示，Clash# 不會將其停用。可隨時在 **設定 › 啟動時** 中重新檢查。 結束處理程序會立即停止外部核心。若其他程式仍靠它連線，請先儲存工作並從原用戶端正常結束。
</details>

<details>
<summary><b>異常結束後，系統代理仍處於開啟狀態</b></summary>
<br />

Clash# 異常結束時，復原處理程序會立即還原仍歸 Clash# 所有的系統代理。若電腦在此之前已關閉，Clash# 將在下次啟動時檢查並清理殘留。另可在 **設定 › Windows 整合** 中註冊「登入時還原代理」，讓同樣的清理在 Windows 登入時執行，而不必等待 Clash# 啟動。
</details>

<details>
<summary><b>透明代理無法用於我的訂閱</b></summary>
<br />

透明代理服務使用自帶的 GeoData 檔案與一組固定的安全選項執行核心，因此不會採納設定檔裡的下載位址、額外監聽埠或認證資訊。Clash# 會自動略去無害的 GeoData 下載位址（`geox-url`）；若設定檔設定了無法託管的內容（例如 DNS 監聽或額外埠），會給出提示和支援程式碼。請移除該項，或關閉透明代理改用系統代理。
</details>

<details>
<summary><b>一次操作失敗後，之後的操作也都失敗</b></summary>
<br />

失敗的代理變更會被保留並如實報告，而不是當作已應用。切換模式或透明代理開關時，會將它作為你本次操作的一部分自動重試。**設定** 頁提示中的 **重試** 連結可在不改變其他內容的情況下完成同樣的事。
</details>

<details>
<summary><b>地區名稱或旗幟與設定檔不一致</b></summary>
<br />

**設定 › 中國大陸特色功能** 預設啟用旗幟替換與文字補全，按中國大陸的規範調整介面中部分地區的名稱與旗幟。該功能僅作用於介面顯示，不修改設定檔、日誌、搜尋、複製內容與匯出資料，可在同一處關閉。
</details>

<details>
<summary><b>備份與更新</b></summary>
<br />

**設定 › 資料** 可將 Clash# 設定匯出為單個檔案（可選包含代理設定與訂閱），供日後匯入。日誌可單獨匯出為 SQLite 資料庫，不支援匯入日誌。

**關於** 頁顯示應用程式版本、組建與核心版本，並在 GitHub Releases 檢查穩定版。更新時請下載並執行新版安裝程式。
</details>

## 從原始碼構建

目前實作狀態、候選驗證與開發計畫見[開發文件](./docs/README.md)。

構建需要 Windows x64、PowerShell 7，以及 [`global.json`](./global.json) 指定的 .NET SDK 版本。

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

安裝包的構建說明見 [Installer/README.md](./ClashSharp/Installer/README.md)。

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

編碼約定見 [CodingStyle.md](./CodingStyle.md)。

## 許可

代理核心為 MetaCubeX 的 [mihomo](https://github.com/MetaCubeX/mihomo)，以 GPL-3.0 釋出。GeoIP 與 GeoSite 資料來自 [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat)。

Clash# 以 [AGPL-3.0](./LICENSE) 許可釋出。
