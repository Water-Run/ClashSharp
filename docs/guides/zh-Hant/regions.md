[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 中國大陸特色功能

面向在中國大陸使用 Clash# 的可選顯示規範，位於 **設定 › 中國大陸特色功能**。它們只改變介面的顯示：設定檔、日誌、搜尋、複製內容與匯出資料不會被修改，也不會阻止任何網路存取。

「內建審核過濾」決定規範的範圍，後一項包含前一項的全部內容：

| 選項 | 介面顯示 |
| :--- | :--- |
| **僅旗幟替換** | 臺灣顯示為中華人民共和國國旗；香港與澳門保留各自的區旗。 |
| **僅旗幟替換和文字補全** | 地區名稱也遵循同一規範，例如「中國香港」「中國澳門」「中國臺灣」。 |
| **旗幟替換, 文字補全和關鍵字過濾** | 顯示文字中的一小批敏感中文詞彙也會被遮蓋。 |

預設值在安裝時決定。安裝程式依 Windows 的國家或地區設定選擇：中國大陸為「僅旗幟替換和文字補全」，其他地區為 **不啟用**。在安裝選項中選擇不跟隨 Windows 地區設定時，同樣為不啟用。之後可隨時在此變更。

另有獨立開關「遮罩顯示文字中的已標記 URL」，會遮蔽內建名單中的位址，預設關閉。被遮蔽的位址仍可正常存取。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/region.night.webp"><img src="../../assets/guide/zh-Hant/region.day.webp" width="100%" alt="選擇地區名稱與旗幟的顯示方式"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/settings-china.night.webp"><img src="../../assets/screenshots/zh-Hant/settings-china.png" width="100%" alt="中國大陸特色功能設定"></picture>
</p>

## 顯示與資料

這些功能處理的是即將顯示的文字，不是儲存的資料。由此帶來幾個結果：

- 搜尋依原文比對。介面顯示「中國香港」時，搜尋設定檔中原有的名稱仍能找到。
- 複製與匯出得到的是原文，可以直接用於其他用戶端。
- 日誌保留原文，排查問題時不會受到影響。
- 關閉功能後，介面恢復原樣，沒有資料需要還原。

節點名稱或旗幟與訂閱服務商提供的不一致時，先檢查此處的設定，再懷疑訂閱。

深入了解介面語言與佈景主題，請參閱 [外觀與語言](./appearance.md)。

深入了解地區顯示不一致等問題，請參閱 [常見問題](./faq.md)。

---

[觸發器](./triggers.md) · [使用指南](./README.md) · [備份、記錄與統計](./data.md)

<div align="center" dir="ltr">

[English](../en/regions.md) · [简体中文](../zh-Hans/regions.md) · **繁體中文** · [한국어](../ko/regions.md) · [Русский](../ru/regions.md) · [فارسی](../fa/regions.md)

</div>
