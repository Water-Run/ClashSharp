[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 備份、記錄與統計

**設定 › 資料** 可將 Clash# 設定匯出為單個檔案（可選包含代理設定與訂閱），並再次匯入。日誌可單獨匯出為 SQLite 資料庫。流量、連線、節點健康與規則命中統計儲存在本機，按設定檔、節點與時間彙總，清理前提供預覽。逐筆的原始連線記錄保留 90 天後自動刪除；總流量、每日流量以及按設定檔、節點和規則的統計會一直保留，直到你手動清理。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/backup.night.webp"><img src="../../assets/guide/zh-Hant/backup.day.webp" width="100%" alt="匯出前選擇備份範圍"></picture>
</p>

備份可能包含訂閱網址與認證資訊，請妥善保管。程式會在確認匯入前檢查檔案結構。若啟動時無法驗證執行設定，請先備份現有資料，再選擇保留資料並重新開始。原目錄會移至別處，新目錄使用預設設定。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/statistics.night.webp"><img src="../../assets/screenshots/zh-Hant/statistics.png" width="49%" alt="統計資料"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/settings-data.night.webp"><img src="../../assets/screenshots/zh-Hant/settings-data.png" width="49%" alt="資料設定"></picture>
</p>

---

[中國大陸特色功能](./regions.md) · [使用指南](./README.md) · [常見問題](./faq.md)

<div align="center" dir="ltr">

[English](../en/data.md) · [简体中文](../zh-Hans/data.md) · **繁體中文** · [한국어](../ko/data.md) · [Русский](../ru/data.md) · [فارسی](../fa/data.md)

</div>
