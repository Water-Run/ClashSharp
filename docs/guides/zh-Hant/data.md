[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 備份、記錄與統計

## 備份與還原

**設定 › 資料** 提供三種匯出範圍：

| 範圍 | 內容 | 可否匯入 |
| :--- | :--- | :--- |
| **僅 Clash# 設定** | 應用程式設定、顯示偏好、代理行為與磁貼版面配置。 | 可以 |
| **Clash# 設定和代理設定檔** | 在上一項之外，加上訂閱目錄、設定檔與 provider 檔案。 | 可以 |
| **系統日誌 SQLite** | 日誌資料庫，需用 `sqlite3` 等工具查看。 | 不可以 |

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/backup.night.webp"><img src="../../assets/guide/zh-Hant/backup.day.webp" width="100%" alt="匯出前選擇備份範圍"></picture>
</p>

備份可能包含訂閱網址與認證資訊，請妥善保管。程式會在確認匯入前檢查檔案結構。若啟動時無法驗證執行設定，請先備份現有資料，再選擇保留資料並重新開始。原目錄會移至別處，新目錄使用預設設定。

匯入前請先匯出目前狀態。只匯入設定會保留現有訂閱與設定檔。匯入含代理設定檔的備份會整批取代訂閱、設定檔與歷史記錄，備份之後新增的內容不會合併。備份不含觸發器、統計資料，以及 MCP 伺服器的開關、授權與權杖。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/statistics.night.webp"><img src="../../assets/screenshots/zh-Hant/statistics.png" width="49%" alt="統計資料"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/settings-data.night.webp"><img src="../../assets/screenshots/zh-Hant/settings-data.png" width="49%" alt="資料設定"></picture>
</p>

## 統計從何而來

背景連線採樣預設開啟，每 30 秒讀取一次核心的活動連線並寫入本機資料庫。間隔可在 **設定 › 代理** 中設為 3 到 300 秒。

採樣意味著連線與規則記錄是近似的。開始與結束都落在兩次採樣之間的連線不會留下記錄，規則命中次數統計的是採樣到的次數，而非實際比對成功的次數。縮短間隔可使記錄更細，代價是資料庫成長更快。關閉採樣後，不再寫入新的連線、流量與規則記錄。

| 資料 | 保留時間 |
| :--- | :--- |
| 逐筆的連線記錄 | 90 天，之後自動刪除 |
| 總流量、每日流量，以及依設定檔、節點與規則的彙總 | 直到你手動清理 |

所有記錄只儲存在本機。

## 清理本機記錄

在系統日誌頁中清理，執行前會顯示預計清理的數量：

| 方式 | 作用 |
| :--- | :--- |
| **依日期清理** | 刪除早於指定天數的日誌、連線、流量快照、節點健康與規則命中記錄。可設為 1 到 3650 天。 |
| **依大小清理** | 從最舊的記錄開始刪除並壓縮資料庫，盡量降到目標大小以下。 |
| **依筆數清理** | 只限制日誌筆數，統計不受影響。 |
| **全部清理** | 刪除上述全部記錄。 |

## 還原設定與清除資料

**還原所有設定** 只把設定恢復為預設值，設定檔、訂閱、觸發器、日誌與統計都會保留。

**清除所有資料** 會刪除上述全部內容並重新啟動應用程式，無法復原。先匯出需要保留的部分。

深入了解設定檔的歷史版本，請參閱 [訂閱、設定檔與節點](./subscriptions.md)。

深入了解解除安裝前需要保留哪些內容，請參閱 [安裝、更新與解除安裝](./installer.md)。

---

[中國大陸特色功能](./regions.md) · [使用指南](./README.md) · [常見問題](./faq.md)

<div align="center" dir="ltr">

[English](../en/data.md) · [简体中文](../zh-Hans/data.md) · **繁體中文** · [한국어](../ko/data.md) · [Русский](../ru/data.md) · [فارسی](../fa/data.md)

</div>
