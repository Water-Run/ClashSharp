[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 主控磁貼

主控採用 Windows 磁貼的配置方式。預設顯示 12 塊磁貼，共有 74 塊可選，可查看核心狀態、即時速率、累計流量、目前節點、延遲、使用中的連線、訂閱用量與到期時間。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/wall.night.webp"><img src="../../assets/guide/zh-Hant/wall.day.webp" width="100%" alt="預設版面中的 12 塊磁貼"></picture>
</p>

速率磁貼上的折線顯示最近 60 次取樣。把它和本次執行流量放在一起，就能同時看到目前的速度與開啟程式以來的用量。訂閱用量則以伺服器回傳的額度為準。

按一下**讀數**可查看詳細資料。**操作**磁貼可測試連線、查詢公用 IP 或開啟設定。**開關**可直接變更功能狀態。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/types.night.webp"><img src="../../assets/guide/zh-Hant/types.day.webp" width="100%" alt="資訊、操作與開關磁貼對照"></picture>
</p>

## 拖曳一塊磁貼

按住「節點」往右拖曳，經過「延遲」和「活動連線」時，這兩塊磁貼會依序讓出位置。放開滑鼠就能固定位置，放開前按 <kbd>Esc</kbd> 可取消移動。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/drag.night.webp"><img src="../../assets/guide/zh-Hant/drag.day.webp" width="100%" alt="拖曳節點，鄰近磁貼依序讓位"></picture>
</p>

## 新增一塊磁貼

開啟 **編輯磁貼**，搜尋 `DNS`，勾選 **DNS 模式**，按下方的 **儲存**。回到主控往下捲動，即可在最後一列看到新增的第 13 塊磁貼。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/add.night.webp"><img src="../../assets/guide/zh-Hant/add.day.webp" width="100%" alt="在「編輯磁貼」勾選 DNS 模式，儲存後就會出現在主控。"></picture>
</p>

## 從讀數查看詳細資料

按一下「訂閱用量」，即可查看已用流量、總額與剩餘額度，再從詳細資料前往「連結」。 例如，速率和本次執行流量可前往「統計資料」，活動連線可前往「連線」，DNS 模式可前往「設定檔」。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/detail.night.webp"><img src="../../assets/guide/zh-Hant/detail.day.webp" width="100%" alt="從訂閱用量的詳細資料前往連結頁面"></picture>
</p>

按一下 **連線測試**，程式會沿目前的網路路徑逐一檢查。示範在設定中選用 Microsoft、GitHub 與百度，三個網站均回傳 HTTP 200，磁貼顯示 3/3。按一下個別結果即可重試。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/action.night.webp"><img src="../../assets/guide/zh-Hant/action.day.webp" width="100%" alt="連線測試中三個網站均回傳 HTTP 200"></picture>
</p>

## 在主控切換功能

「系統代理」顯示 Windows 目前的代理狀態。「透明代理」可直接開關。切換後，查看主值下方的執行狀態，就能確認設定是否已生效。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/toggle.night.webp"><img src="../../assets/guide/zh-Hant/toggle.day.webp" width="100%" alt="切換透明代理並核對執行狀態"></picture>
</p>

下圖將系統代理讀數與八個開關排成三列。依序切換連線採樣與 URL 文字遮罩時，磁貼的文字和底色會一起改變。圖中的藍色取自 Windows 的主題色。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/checks.night.webp"><img src="../../assets/guide/zh-Hant/checks.day.webp" width="100%" alt="切換連線採樣與 URL 文字遮罩"></picture>
</p>

## 取消固定

在「延遲」上按右鍵，選取 **從主控取消固定**。後面的磁貼會自動補位。這只會改變版面配置，隨時可以在「編輯磁貼」重新勾選。使用觸控或手寫筆時，滑動可捲動頁面，長按可開啟功能表。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/unpin.night.webp"><img src="../../assets/guide/zh-Hant/unpin.day.webp" width="100%" alt="從快顯功能表取消固定延遲磁貼"></picture>
</p>

## 編輯磁貼與版面配置

開啟 **編輯磁貼**，在「版面配置範本」選擇預設、較多、精簡、技術向、一般使用或所有磁貼，再勾選想顯示的項目。「全部顯示」和「全部隱藏」可批次選取。「還原建議版面配置」會重新選取預設的 12 塊磁貼。

選擇 **技術向** 並儲存後，主控會展開為 21 塊磁貼。捲動頁面即可查看下方的項目。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/preset.night.webp"><img src="../../assets/guide/zh-Hant/preset.day.webp" width="100%" alt="套用包含 21 塊磁貼的技術向範本"></picture>
</p>

六種內建範本的取捨如下：

| 範本 | 磁貼 | 側重 |
| :--- | :--- | :--- |
| **預設** | 12 | 即時流量、目前節點、訂閱與接管狀態。 |
| **較多** | 24 | 在預設之上增加累計流量、公網 IP、核心狀態、節點與規則數量。 |
| **精簡** | 6 | 節點、延遲、設定檔、上下行速率與訂閱用量。 |
| **技術向** | 21 | 核心、服務、代理位址與六塊 DNS 磁貼。適合排查問題。 |
| **一般使用** | 12 | 連線狀態、累計流量、訂閱與應用程式更新。 |
| **所有磁貼** | 74 | 全部顯示。 |

範本最多儲存 16 個，名稱為 1 到 40 個字元。

也可以只新增一項。回到預設版面配置，搜尋 `DNS`，勾選「DNS 模式」，計數便會從 12 變成 13。「儲存為範本」可為這組選擇命名，例如 `Work`。要套用到主控，再按編輯器下方的「儲存」。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/filter.night.webp"><img src="../../assets/guide/zh-Hant/filter.day.webp" width="100%" alt="搜尋 DNS 模式並為版面配置命名"></picture>
</p>

自訂範本可以個別刪除，也可以還原內建範本。匯出設定時，會一併保留目前的版面配置和範本。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/tiles-editor.night.webp"><img src="../../assets/screenshots/zh-Hant/tiles-editor.png" width="49%" alt="磁貼編輯器"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/tiles-technical.night.webp"><img src="../../assets/screenshots/zh-Hant/tiles-technical.png" width="49%" alt="技術向版面配置"></picture>
</p>

<details>
<summary>展開查看所有 74 塊磁貼</summary>

這張完整配置圖由捲動時的連續畫面拼接而成。速率、記憶體與累計流量以各段擷取當下為準。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/grid.night.webp"><img src="../../assets/guide/zh-Hant/grid.day.webp" width="100%" alt="所有磁貼，包含速率、連線、訂閱、DNS、通知與系統設定"></picture>
</p>

</details>

深入了解流量、連線與統計方式，請參閱 [備份、記錄與統計](./data.md)。

深入了解模式與透明代理，請參閱 [接管模式與網路復原](./network.md)。

---

[訂閱、設定檔與節點](./subscriptions.md) · [使用指南](./README.md) · [通知與系統匣](./desktop.md)

<div align="center" dir="ltr">

[English](../en/tiles.md) · [简体中文](../zh-Hans/tiles.md) · **繁體中文** · [한국어](../ko/tiles.md) · [Русский](../ru/tiles.md) · [فارسی](../fa/tiles.md)

</div>
