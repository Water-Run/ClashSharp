[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 訂閱、設定檔與節點

訂閱提供設定檔。目前的設定檔決定可用的代理群組和規則。手動選擇的節點只影響經過該群組的流量。

## 快速上手

1. 在 **代理 › 連結** 新增訂閱。下載和驗證期間，兩個新增按鈕會暫時停用。下載失敗可重試匯入，無須再次新增連結。
2. 在 **代理 › 設定檔** 選取剛匯入的設定檔，設為目前的設定檔。
3. 在 **主控** 中選擇 **依規則接管**。
4. 在 **代理 › 節點** 中選擇節點，可先進行延遲測試。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/links.night.webp"><img src="../../assets/screenshots/zh-Hant/links.png" width="49%" alt="訂閱連結"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/profiles.night.webp"><img src="../../assets/screenshots/zh-Hant/profiles.png" width="49%" alt="設定檔"></picture>
</p>

## 從設定檔到節點

將 `Atlas` 設為目前的設定檔，再到「節點」的手動選擇群組切換至 `Singapore 01`。若連線仍未經過預期的節點，可到「規則」核對比對順序。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/select.night.webp"><img src="../../assets/guide/zh-Hant/select.day.webp" width="100%" alt="啟用 Atlas 設定檔並切換到 Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/nodes.night.webp"><img src="../../assets/screenshots/zh-Hant/nodes.png" width="49%" alt="節點"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/rules.night.webp"><img src="../../assets/screenshots/zh-Hant/rules.png" width="49%" alt="規則"></picture>
</p>

## 連結下載失敗時

第一次要求示範訂閱 `Atlas` 時，本機伺服器回傳 HTTP 503。伺服器恢復後，直接在原有項目按 **重試匯入**。下載並驗證成功後，就能在「設定檔」找到它。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/import.night.webp"><img src="../../assets/guide/zh-Hant/import.day.webp" width="100%" alt="本機訂閱第一次回傳 503，重試匯入成功"></picture>
</p>

從其他用戶端移轉時，先保留原有設定檔與訂閱。確認新設定檔可用後，結束原用戶端，再次檢查連接埠、系統代理與 TUN 狀態。兩套用戶端同時接管網路可能造成衝突。

Clash# 每次啟動時顯示啟動導引，彙總訂閱、透明代理服務、啟動還原與代理殘留的檢查結果。該提示可在 **設定 › 啟動時** 中關閉。

本地混合埠預設為 `10000`，HTTP 與 SOCKS 共用。不讀取系統代理的程式可直接使用 `127.0.0.1:10000`。埠可在 **設定 › 代理** 中修改。

關閉主視窗時，Clash# 預設最小化到托盤並繼續執行。結束應使用托盤選單中的「安全結束」；結束時預設停止核心並還原系統代理。

啟用托盤色彩指示後，可從「狀態」核對圖示。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/tray-menu.night.webp"><img src="../../assets/screenshots/zh-Hant/tray-menu.png" width="760" alt="托盤選單"></picture>
</p>

## 頁面

| 頁面 | 用途 |
| :--- | :--- |
| **主控** | 切換模式；以磁貼顯示核心狀態、速率、流量、延遲、訂閱用量、公網 IP 等資訊。 |
| **代理** | 節點、設定檔（含歷史版本）、訂閱連結與規則。 |
| **觸發器** | 自動化任務，自上而下依次評估。 |
| **連線** | 作用中連線及其所屬處理程序、命中規則與代理路徑。 |
| **統計資料** | 按設定檔、節點與時間彙總的長期統計；系統日誌亦由此進入。 |
| **設定** | 語言與外觀、啟動、代理、Windows 整合、MCP 伺服器與權限、通知、托盤、中國大陸特色功能與資料備份。 |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/connections.night.webp"><img src="../../assets/screenshots/zh-Hant/connections.png" width="49%" alt="連線"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/about.night.webp"><img src="../../assets/screenshots/zh-Hant/about.png" width="49%" alt="應用程式資訊與版本"></picture>
</p>

---

[安裝、更新與解除安裝](./installer.md) · [使用指南](./README.md) · [主控磁貼](./tiles.md)

<div align="center" dir="ltr">

[English](../en/subscriptions.md) · [简体中文](../zh-Hans/subscriptions.md) · **繁體中文** · [한국어](../ko/subscriptions.md) · [Русский](../ru/subscriptions.md) · [فارسی](../fa/subscriptions.md)

</div>
