[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 觸發器

觸發器在全部條件滿足後，按順序執行一組動作。條件包括進入程式、啟動代理、某級別的通知、單位時間內流量、本次執行流量、速率、活動連線數、執行時間與系統時間。動作包括切換模式、關閉連線、開關透明代理、連線取樣或登入時啟動、傳送通知與結束程式。每個觸發器會顯示最近一次觸發的時間。

若想在本次執行的流量達到指定值時收到提醒，可先選擇本次執行流量作為條件，設定臨界值，再加入傳送通知的動作。只加入這個動作會保留目前的代理模式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/trigger.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/trigger.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/trigger.night.webp"><img src="../../assets/guide/zh-Hant/trigger.day.webp" width="100%" alt="在觸發器編輯器選擇條件"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/triggers.night.webp"><img src="../../assets/screenshots/zh-Hant/triggers.png" width="100%" alt="觸發器"></picture>
</p>

## 條件的判定

同一觸發器內的多個條件須同時滿足。除進入程式、啟動代理與通知在發生時立即判定外，其餘條件約每 30 秒檢查一次。只持續幾秒的速率峰值可能落在兩次檢查之間。

| 條件 | 何時觸發 | 何時可再次觸發 |
| :--- | :--- | :--- |
| **進入程式時**、**啟動代理時**、**出現某級別通知** | 事件發生時 | 下一次發生時 |
| **上傳速率**、**下載速率**、**活動連線數**、**單位時間內流量** | 達到閾值時 | 回落到閾值以下，再次達到時 |
| **本次執行流量**、**執行時間** | 達到閾值時 | 重新啟動 Clash# 後 |
| **消耗總流量** | 累計達到閾值時 | 修改該觸發器後 |
| **系統時間** | 到達指定時間後 | 隔天 |

速率持續高於閾值時只觸發一次，不會每 30 秒重複提醒。系統時間以「當天已過指定時間」判斷：設為 09:00 而 10:00 才開啟 Clash#，仍會觸發。

> [!NOTE]
> 事件只在發生的那一刻成立。把「進入程式時」與「啟動代理時」放進同一個觸發器，兩者不會同時成立，它也就永遠不會執行。應拆成兩個觸發器。

## 動作的執行

動作嚴格依清單順序執行。**結束程式** 只能放在最後，它之後的動作不會有機會執行。多個觸發器同時滿足時，由上而下依序處理，動作衝突時以上方為準。

切換模式與開關透明代理會影響整臺電腦的連網。先只加一個「傳送通知」，確認觸發時機符合預期，再換成實際動作，可以少走彎路。

## 幾種組合

| 目的 | 條件 | 動作 |
| :--- | :--- | :--- |
| 夜間停止代理 | 系統時間 23:30 | 切換代理模式，選擇未啟用 |
| 避免流量超支 | 單位時間內流量達到閾值 | 傳送通知，切換代理模式，選擇待命 |
| 啟動後清理舊連線 | 啟動代理時 | 斷開連線 |

觸發器沒有依預期執行時，先開啟 **觸發器日誌**，其中記錄了觸發時間與每個動作的結果。隨後檢查 **設定 › 觸發器** 中的總開關。

深入了解通知級別，請參閱 [通知與系統匣](./desktop.md)。

深入了解流量統計的來源，請參閱 [備份、記錄與統計](./data.md)。

---

[經你許可的 Agent（MCP）](./agent.md) · [使用指南](./README.md) · [中國大陸特色功能](./regions.md)

<div align="center" dir="ltr">

[English](../en/triggers.md) · [简体中文](../zh-Hans/triggers.md) · **繁體中文** · [한국어](../ko/triggers.md) · [Русский](../ru/triggers.md) · [فارسی](../fa/triggers.md)

</div>
