[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 通知與系統匣

關閉主視窗後，可以透過工作列時鐘旁的圖示查看狀態、切換模式或回到主控。

## 通知區域

在工作列時鐘旁的 Clash# 圖示上按右鍵，依序展開「狀態」「模式」和「頁面」。若圖示隱藏，先按向上的箭頭。功能表由 Windows 繪製，在深色桌面也可能顯示淺色背景。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/popups.night.webp"><img src="../../assets/guide/zh-Hant/popups.day.webp" width="100%" alt="從工作列時鐘旁的 Clash# 圖示開啟狀態、模式和頁面子功能表"></picture>
</p>

在 **設定 › 工作列托盤** 啟用圖示色彩指示，就能從圖示辨識目前的接管方式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/states.night.png"><img src="../../assets/guide/zh-Hant/states.day.png" width="100%" alt="灰色未接管、綠色系統代理與紫色透明代理"></picture>
</p>

透明代理生效時會優先顯示紫色。暫時無法確認執行狀態時，也會顯示灰色。展開「狀態」可查看模式與流量。

<table>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="灰色托盤圖示" /></td><td><strong>未啟用或待命</strong><br>先確認核心是否正在執行，再查看目前的模式。</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="綠色托盤圖示" /></td><td><strong>系統代理</strong><br>已由 Windows 系統代理接管。使用自有代理設定的程式可能需要個別設定。</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="紫色托盤圖示" /></td><td><strong>透明代理</strong><br>已由 TUN 接管。可在主控的「透明代理」磁貼核對執行狀態。</td></tr>
</table>

展開「模式」可以直接切換，展開「頁面」則可前往對應位置。把常用項目移到前面，下次開啟功能表就能看到。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/traysettings.night.webp"><img src="../../assets/guide/zh-Hant/traysettings.day.webp" width="100%" alt="編輯工作列托盤的項目和順序"></picture>
</p>

系統匣功能表有六項功能：狀態、模式切換、頁面跳轉、透明代理、設定與安全結束，預設全部顯示。在「顯示的功能」中取消勾選即可隱藏，至少保留一項。在選項上按右鍵，或按 <kbd>Shift</kbd>+<kbd>F10</kbd>，可以調整順序。

按視窗右上角的關閉按鈕，預設會收起視窗，核心繼續執行。展開工作列的隱藏圖示，按兩下 Clash# 即可回到主控。要停止執行，請選擇「安全結束」。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/return.night.webp"><img src="../../assets/guide/zh-Hant/return.day.webp" width="100%" alt="關閉主視窗，再從通知區域按兩下還原"></picture>
</p>

關閉按鈕的行為由 **設定 › 工作列托盤** 中的「關閉時行為」決定：

| 選項 | 行為 |
| :--- | :--- |
| **最小化** | 預設。只收起視窗，代理照常執行。 |
| **關閉程式(進行確認)** | 詢問後結束。 |
| **關閉程式(不確認)** | 立即結束，不再詢問。 |

系統代理隨應用程式結束而失效。無論選擇哪一項，結束時都會先停止核心並還原系統代理，除非你關閉了「結束時還原系統代理」。

## 通知

Clash# 透過 Windows 發送通知。橫幅和通知中心的顯示方式依照系統設定。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/toast.night.webp"><img src="../../assets/screenshots/zh-Hant/toast.png" width="498" alt="Clash# 發出的 Windows 通知"></picture>
</p>

Clash# 告訴你發生了什麼變化、與哪個項目有關、接下來該做什麼，其餘時間保持安靜。「啟用系統通知」是總開關，級別決定通知的多寡：

| 級別 | 會通知的內容 |
| :--- | :--- |
| **僅重要** | 核心意外停止、透明代理服務無法使用、接管未能套用或驗證、啟動檢查需要處理，以及目前訂閱已到期或流量已用完。 |
| **預設** | 上述內容，加上模式與透明代理變更、設定檔與節點選擇、匯入或更新失敗、測試逾時、觸發器訊息，以及目前訂閱三天內到期或流量已用到 90%。 |
| **詳細** | 以上全部，加上匯入、更新、匯出與設定儲存成功。 |

訂閱提醒每個階段只發一次，續費或流量重置後重新開始。失敗通知帶有與頁面相同的原因和支援代碼，不必開啟視窗也能知道原因。被動檢查、已取消的操作與取樣不會產生通知。

Clash# 位於前景時，重要結果直接顯示在視窗中，不再重複傳送 Windows 通知。因此同一操作有時有通知，有時沒有，取決於當時視窗是否可見。

收不到任何通知時，依序檢查三處：Clash# 的「啟用系統通知」、Windows **設定 › 系統 › 通知** 中 Clash# 的開關，以及 Windows 的「請勿打擾」與專注。後兩處由 Windows 掌管，Clash# 不會繞過。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/notify.night.webp"><img src="../../assets/guide/zh-Hant/notify.day.webp" width="100%" alt="選擇通知層級並展開通知內容"></picture>
</p>

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/settings-notifications.night.webp"><img src="../../assets/screenshots/zh-Hant/settings-notifications.png" width="100%" alt="通知設定"></picture>
</p>

</details>

## 按 Windows 本來的方式使用系統機制

| Windows 機制 | Clash# 如何使用 |
| :--- | :--- |
| **Fluent 設計與材質** | 原生 WinUI 3 控制元件與 Fluent 圖示，跟隨系統的淺色／深色主題與系統主題色，支援高對比度主題與文字縮放。 |
| **通知** | 真正的 Windows 通知，一個總開關加三個級別，點選後回到應用程式。Windows 自身的通知許可與專注設定始終生效。 |
| **通知區域** | 托盤圖示以顏色表示目前狀態，選單提供常用操作。 |
| **開機啟動** | 登入時啟動使用 Windows 自己的啟動註冊；另有獨立的登入清理項，可不等應用啟動就還原代理。 |
| **服務** | 透明代理執行在由服務控制管理器管理的 Windows 服務中，對核心進行監督並在失敗時自動重啟。 |
| **憑證保護** | Agent 的存取權杖使用 Windows 資料保護（DPAPI）加密儲存，僅目前的 Windows 帳戶可以解密。 |
| **處理程序生命週期** | 子處理程序放入工作物件，應用程式停止後不會遺留核心處理程序。 |
| **Windows 代理設定** | 接管系統代理，並原樣還原被它替換的內容。 |
| **MSIX 打包** | 提供應用程式識別、開始功能表項目與目前使用者的安裝註冊。 |
| **介面語言** | 八種介面語言即時切換，含從右到左佈局的波斯語。 |

深入了解系統代理、透明代理與復原過程，請參閱 [接管模式與網路復原](./network.md)。

深入了解如何依條件自動傳送通知，請參閱 [觸發器](./triggers.md)。

---

[主控磁貼](./tiles.md) · [使用指南](./README.md) · [接管模式與網路復原](./network.md)

<div align="center" dir="ltr">

[English](../en/desktop.md) · [简体中文](../zh-Hans/desktop.md) · **繁體中文** · [한국어](../ko/desktop.md) · [Русский](../ru/desktop.md) · [فارسی](../fa/desktop.md)

</div>
