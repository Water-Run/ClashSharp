[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 訂閱、設定檔與節點

訂閱提供設定檔。目前的設定檔決定可用的代理群組和規則。手動選擇的節點只影響經過該群組的流量。

## 快速上手

1. 在 **代理 › 連結** 新增訂閱。下載和驗證期間，兩個新增按鈕會暫時停用。下載失敗可重試匯入，無須再次新增連結。
2. 在 **代理 › 設定檔** 選取剛匯入的設定檔，設為目前的設定檔。
3. 在 **主控** 中選擇 **依規則接管**。
4. 在 **代理 › 節點** 中選擇節點，可先進行延遲測試。

在「設定檔」或「連結」頁面可以貼上 Clash、Clash Verge 或 Clash Nyanpasu 的 `install-config` 安裝連結。第一次確認只會展開訂閱網址和建議名稱。核對目的網站後再次確認，才會開始下載。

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

## 策略群組

規則決定一條連線交給哪個策略群組，策略群組決定使用哪個節點。規則由上而下比對，命中第一條後不再繼續，因此順序與內容同樣重要。

| 類型 | 節點由誰決定 |
| :--- | :--- |
| **手動選擇** | 由你指定。選擇依設定檔分別儲存，重新啟動後仍然有效。 |
| **自動測速** | 核心定期測試，使用延遲最低的節點。 |
| **故障切換** | 依順序使用第一個可用的節點。 |
| **負載平衡** | 把連線分配到多個節點。 |

在「自動測速」和「故障切換」群組中，按一下下拉式清單旁的圖釘可固定目前的節點。按一下帶斜線的圖釘可恢復自動選擇。節點無法使用時，固定的節點名稱與目前的出口可能不同。

核心執行時，延遲測試會透過每個節點請求 `https://www.gstatic.com/generate_204`，預期收到 HTTP 204。核心停止時，只測量到節點伺服器的 TCP 連線。每次探測限時 3 秒，逾時的節點會個別標示。若要確認特定網站能否開啟，請在主控執行「連線測試」。

## 連結下載失敗時

第一次要求示範訂閱 `Atlas` 時，本機伺服器回傳 HTTP 503。伺服器恢復後，直接在原有項目按 **重試匯入**。下載並驗證成功後，就能在「設定檔」找到它。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/import.night.webp"><img src="../../assets/guide/zh-Hant/import.day.webp" width="100%" alt="本機訂閱第一次回傳 503，重試匯入成功"></picture>
</p>

「連結」頁會說明失敗原因。常見的幾種：

| 提示 | 處理 |
| :--- | :--- |
| 訂閱伺服器拒絕存取 | 核對連結、授權與訂閱有效期限。 |
| 訂閱連結已失效或不存在 | 向訂閱提供者取得新連結。 |
| 訂閱請求過於頻繁 | 稍後再試。縮短更新間隔只會讓情況更糟。 |
| 無法以 UTF-8 讀取 | 連結傳回的多半不是 Clash／Mihomo 設定檔，而是網頁或其他格式。 |
| 無法建立安全連線 | 先檢查系統時間。時間錯誤會使憑證驗證失敗。 |

下載訂閱時先使用 Windows 系統代理。若系統代理指向本機且拒絕連線，則改為直連重試，所以核心未執行時仍可更新訂閱。單一訂閱的上限為 4 MB。

## 自動更新與歷史版本

每個訂閱單獨設定「自動更新」與「更新間隔」，間隔可為 1 到 8760 小時。應用程式執行期間，每 15 分鐘檢查一次有無到期的訂閱。更新失敗後，從 5 分鐘開始重試，每次間隔加倍，最長 6 小時。

伺服器回傳 HTTP 429 或 503 時，有效的 `Retry-After` 可以延長等待時間，最長為 24 小時。「連結」頁面會顯示下次自動檢查的最早時間。你仍可手動重試。

更新產生的執行設定沒有變化，且網路狀態通過複查時，Clash# 會保留執行中的核心和現有連線。若下載不完整或新設定檔會移除原有的預設代理路由，Clash# 會保留上一版。

新設定檔先下載，再驗證，全部通過後才取代舊設定檔。中途失敗時，正在使用的設定檔不受影響。每個設定檔最多保留 20 個歷史版本，可在「設定檔」頁開啟設定檔歷史，依節點數與規則數辨認後還原。

沒有訂閱連結時，可從檔案匯入，或把 YAML 檔案直接拖入「設定檔」頁。

本機設定檔使用 `type: file` 時，請先選取主 YAML 檔案。您可以一併選取參照的節點或規則檔案，也可以按 **選取參照檔案**，依資料夾分次選取，合計最多 64 個檔案。程式只會讀取您選取的檔案，並將節點和規則存入同一份設定檔。遠端訂閱不能參照電腦上的檔案。

透明代理每次套用設定檔時，程式會下載並驗證 HTTP 節點清單，再交給服務使用。僅接受公開網址的 YAML 節點清單，所有清單合計最多 4 MiB，下載共用 30 秒。可在節點頁單獨重新整理一個 HTTP 節點來源。TUN 執行時，程式每 15 分鐘檢查一次到期來源。節點來源的 `interval` 以秒為單位，省略或填 0 表示不單獨定時更新。更新失敗時會繼續使用上次有效的快照。若需專用下載代理、加密清單或其他格式，可改用系統代理模式。

## 從其他用戶端移轉

從其他用戶端移轉時，先保留原有設定檔與訂閱。確認新設定檔可用後，結束原用戶端，再次檢查連接埠、系統代理與 TUN 狀態。兩套用戶端同時接管網路可能造成衝突。

## 日常使用

Clash# 每次啟動時顯示啟動導引，彙總訂閱、透明代理服務、啟動還原與代理殘留的檢查結果。該提示可在 **設定 › 啟動時** 中關閉。

本機混合連接埠預設為 `10000`，HTTP 與 SOCKS 共用，可在 **設定 › 代理** 中修改。核心處於待命，或以系統代理方式接管時，不讀取系統代理的程式可直接使用 `127.0.0.1:10000`。透明代理執行時該連接埠不監聽，程式無須任何設定。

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

深入了解模式、系統代理與透明代理，請參閱 [接管模式與網路復原](./network.md)。

深入了解流量、連線與規則命中記錄，請參閱 [備份、記錄與統計](./data.md)。

---

[安裝、更新與解除安裝](./installer.md) · [使用指南](./README.md) · [主控磁貼](./tiles.md)

<div align="center" dir="ltr">

[English](../en/subscriptions.md) · [简体中文](../zh-Hans/subscriptions.md) · **繁體中文** · [한국어](../ko/subscriptions.md) · [Русский](../ru/subscriptions.md) · [فارسی](../fa/subscriptions.md)

</div>
