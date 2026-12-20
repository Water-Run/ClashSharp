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
> Clash# 1.0.0 正在進行發行前驗證，尚未正式發行。CI 產物供測試使用。取得安裝套件與驗證檔案的方法見[安裝](./docs/guides/zh-Hant/installer.md)。

Clash# 使用 [Mihomo](https://github.com/MetaCubeX/mihomo) 處理代理流量。應用程式以 C#、.NET 10 和 WinUI 3 建置，透過 MSIX 散佈，隨附的安裝程式負責安裝、修復、升級和解除安裝。

示範使用本機訂閱和範例節點。按一下圖片可開啟對應的指南。

## [主控磁貼](./docs/guides/zh-Hant/tiles.md)

拖曳「節點」時，相鄰的磁貼會依序讓出位置。

<p align="center">
<a href="./docs/guides/zh-Hant/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/drag.night.webp"><img src="./docs/assets/guide/zh-Hant/drag.day.webp" width="100%" alt="拖曳節點，鄰近磁貼依序讓位"></picture></a>
</p>

在「編輯磁貼」勾選 DNS 模式，儲存後就會出現在主控。

<p align="center">
<a href="./docs/guides/zh-Hant/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/add.night.webp"><img src="./docs/assets/guide/zh-Hant/add.day.webp" width="100%" alt="在「編輯磁貼」勾選 DNS 模式，儲存後就會出現在主控。"></picture></a>
</p>

按一下「連線測試」，查看三個網站的回應。

<p align="center">
<a href="./docs/guides/zh-Hant/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/action.night.webp"><img src="./docs/assets/guide/zh-Hant/action.day.webp" width="100%" alt="連線測試中三個網站均回傳 HTTP 200"></picture></a>
</p>

按一下「透明代理」，直接切換並查看執行狀態。

<p align="center">
<a href="./docs/guides/zh-Hant/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/toggle.night.webp"><img src="./docs/assets/guide/zh-Hant/toggle.day.webp" width="100%" alt="切換透明代理並核對執行狀態"></picture></a>
</p>

**[查看所有 74 塊磁貼、操作方式與版面配置範本](./docs/guides/zh-Hant/tiles.md)**

## [訂閱、設定檔與節點](./docs/guides/zh-Hant/subscriptions.md)

匯入訂閱後，選用其中的設定檔，再為代理群組選擇節點。

<p align="center">
<a href="./docs/guides/zh-Hant/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/select.night.webp"><img src="./docs/assets/guide/zh-Hant/select.day.webp" width="100%" alt="啟用 Atlas 設定檔並切換到 Singapore 01"></picture></a>
</p>

**[從新增訂閱到選擇節點](./docs/guides/zh-Hant/subscriptions.md)**

## [通知與系統匣](./docs/guides/zh-Hant/desktop.md)

關閉主視窗後，可以透過工作列時鐘旁的圖示查看狀態、切換模式或回到主控。

<p align="center">
<a href="./docs/guides/zh-Hant/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/states.night.png"><img src="./docs/assets/guide/zh-Hant/states.day.png" width="100%" alt="灰色未接管、綠色系統代理與紫色透明代理"></picture></a>
</p>

<p align="center">
<a href="./docs/guides/zh-Hant/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/popups.night.webp"><img src="./docs/assets/guide/zh-Hant/popups.day.webp" width="100%" alt="從工作列時鐘旁的 Clash# 圖示開啟狀態、模式和頁面子功能表"></picture></a>
</p>

**[查看系統匣功能表、圖示色彩與通知層級](./docs/guides/zh-Hant/desktop.md)**

## [安裝](./docs/guides/zh-Hant/installer.md)

在 Windows 11 x64 上執行解壓縮資料夾中的 `Setup.exe`，安裝完成後即可啟動 Clash#。

<p align="center">
<a href="./docs/guides/zh-Hant/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hant/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hant/install.night.webp"><img src="./docs/assets/guide/zh-Hant/install.day.webp" width="100%" alt="從執行安裝程式到啟動 Clash#"></picture></a>
</p>

**[查看安裝、憑證、更新、修復與解除安裝步驟](./docs/guides/zh-Hant/installer.md)**

## [更多功能](./docs/guides/zh-Hant/README.md)

| | |
| :--- | :--- |
| **[接管模式與網路復原](./docs/guides/zh-Hant/network.md)** | 系統代理與 TUN、衝突檢查、異常復原，以及 WSL、終端機和 Microsoft Store 的網路診斷。 |
| **[外觀與語言](./docs/guides/zh-Hant/appearance.md)** | 跟隨 Windows 的佈景主題和主題色，支援八種介面語言。 |
| **[經你許可的 Agent（MCP）](./docs/guides/zh-Hant/agent.md)** | 分別授權本機 Agent 讀取狀態、診斷問題和操作代理。 |
| **[觸發器](./docs/guides/zh-Hant/triggers.md)** | 依流量、時間或連線數等條件自動執行動作。 |
| **[中國大陸特色功能](./docs/guides/zh-Hant/regions.md)** | 選擇地區名稱、旗幟與文字的顯示方式。 |
| **[備份、記錄與統計](./docs/guides/zh-Hant/data.md)** | 匯入及匯出設定與訂閱，查看流量、連線和規則命中記錄。 |

[常見問題](./docs/guides/zh-Hant/faq.md) · [從原始碼構建](./docs/guides/zh-Hant/build.md) · [使用指南](./docs/guides/zh-Hant/README.md)

## 許可

代理核心為 MetaCubeX 的 [mihomo](https://github.com/MetaCubeX/mihomo)，以 GPL-3.0 釋出。GeoIP 與 GeoSite 資料來自 [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat)。

Clash# 以 [AGPL-3.0](./LICENSE) 許可釋出。
