[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 接管模式與網路復原

## 模式

Clash# 以模式對網路的作用為其命名：

| Clash# | 常見名稱 | 行為 |
| :--- | :--- | :--- |
| **未啟用** | 關閉 | 停止核心，還原系統代理。 |
| **待命** | 直連 | 核心執行，流量預設直連。 |
| **依規則接管** | 規則 | 按設定檔中的規則分流。 |
| **接管全部** | 全域性 | 全部流量經由所選代理。 |

透明代理（TUN）由 **設定 › 代理** 中的「透明代理」控制，預設開啟。開啟且 Mihomo 服務可用時，接管透過 TUN 完成，不讀取系統代理的程式同樣受其覆蓋；服務未部署時，接管改由 Windows 系統代理完成。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/mode.night.webp"><img src="../../assets/guide/zh-Hant/mode.day.webp" width="100%" alt="從待命切換為依規則接管，確認核心與系統代理狀態"></picture>
</p>

> [!CAUTION]
> 透明代理接管整臺電腦的路由與 DNS。Clash# 按「一臺電腦、一個互動使用者」設計，不提供多使用者會話之間的流量隔離。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/settings-proxy.night.webp"><img src="../../assets/screenshots/zh-Hant/settings-proxy.png" width="100%" alt="代理設定"></picture>
</p>

## 系統代理與透明代理

兩種接管方式的差別在於由誰決定流量走向。系統代理把位址寫進 Windows 的代理設定，是否採用由每個程式自行決定。透明代理建立一張虛擬網路卡並接管路由，程式不需要配合，也察覺不到。

| | 系統代理 | 透明代理（TUN） |
| :--- | :--- | :--- |
| **涵蓋範圍** | 讀取系統代理的程式，例如瀏覽器 | 整臺電腦 |
| **核心執行於** | Clash# 的子處理程序 | Mihomo 服務 |
| **本機混合連接埠** | 監聽 `127.0.0.1:10000` | 不監聽 |
| **DNS** | 不更動系統解析 | 送往 53 連接埠的查詢由核心處理 |
| **一律略過** | `localhost`、`127.*`、`[::1]` 與不含點的本機名稱 | 由設定檔中的規則決定 |

> [!IMPORTANT]
> 透明代理執行時，`127.0.0.1:10000` 無法使用。若曾在程式中手動填寫這個位址，請改為直接連線，或關閉透明代理。

## Clash# 會覆寫的設定檔欄位

啟動核心時，Clash# 以目前的設定檔為基礎另行產生一份執行設定，原始檔案不會改寫。下列欄位由應用程式決定，設定檔中的同名設定不生效：

| 欄位 | 值 |
| :--- | :--- |
| `mode` | 由所選模式決定。待命對應 `direct`，依規則接管對應 `rule`，接管全部對應 `global`。 |
| `mixed-port` | 取自 **設定 › 代理**。 |
| `allow-lan` · `bind-address` | 固定為 `false` 與 `127.0.0.1`。區域網路內的其他裝置不能把這臺電腦當作代理。 |
| `external-controller` · `secret` | 由應用程式產生，僅限本機存取。 |
| `log-level` | 固定為 `info`。 |
| `tun` | 僅在透明代理啟用時寫入。 |

透明代理會補齊缺少的 DNS 參數，預設使用 `fake-ip` 和內建上游，並移除獨立的 `dns.listen` 監聽。系統代理模式下，設定檔的 DNS 監聽只繫結至本機回環位址。這些調整只影響執行設定。

## 無需操心的恢復

| 情形 | Clash# 的做法 |
| :--- | :--- |
| 你結束應用程式 | 停止核心，並還原歸 Clash# 所有的系統代理（可設定）。 |
| 應用程式當機 | 復原處理程序立即還原系統代理。 |
| Windows 先於恢復而關機 | 下次啟動時檢測並清理殘留；若註冊了啟動清理，則在登入時清理。 |
| 核心意外停止 | 通知你，並由服務在限額內重啟核心。 |
| 接管無法驗證 | 失敗的變更會被保留並如實報告，而不是當作已應用；你的下一次操作會處理它。 |

還原的前提是分清哪些值屬於 Clash#。接管前，Clash# 記下 Windows 代理設定的原值，包括代理位址、例外清單與自動設定指令碼（PAC），再記下自己寫入的值。還原時逐項比較：仍是 Clash# 寫入的，恢復為原值；已被你或其他程式更動的，保持不動。

主程式執行期間，另有一個復原處理程序等待它結束。正常結束時，復原處理程序不做任何事。主程式當機或被強制結束時，由復原處理程序完成還原。登出和關機時 Windows 會同時結束這兩個處理程序，因此 Clash# 在收到工作階段結束的通知時先行還原。這一步也沒趕上的，由登入時的復原工作或下一次啟動處理。

透明代理的核心意外停止後，服務依序等待 0.25 秒、1 秒和 3 秒，各重新啟動一次。三次都用完即停止重試並回報失敗，不會無限循環。

## 啟動檢查與原生修正

啟動代理前，Clash# 會檢查外部 mihomo 處理程序、埠占用、Windows 手動代理以及其他 TUN／VPN 網路卡，並對可安全處理的項目提供修復。**設定 › Windows 整合** 分別診斷不讀取系統代理的 WSL、終端與 Microsoft Store 應用，並逐項應用或撤銷修正。

| 檢查結果 | 可用的操作 |
| :--- | :--- |
| 另一個 mihomo 核心正在執行 | **結束處理程序**。會中斷正在使用該核心的連線，建議優先從原用戶端正常結束。 |
| 代理連接埠已被占用 | **重新檢查**。先關閉占用連接埠的程式，或在 **設定 › 代理** 中更換連接埠。 |
| Windows 手動代理已啟用 | **停用代理**。 |
| 偵測到其他 TUN 或 VPN 網卡 | 僅提示。是否停用由你決定，Clash# 不會更動它們。 |

先在「啟動檢查」查看訂閱、服務、登入時還原與代理殘留。若只有特定類型的程式無法連線，再前往「Windows 整合」檢查對應的修正項目。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/guide.night.webp"><img src="../../assets/guide/zh-Hant/guide.day.webp" width="100%" alt="啟動檢查的四項結果"></picture>
</p>

終端機修正會保留 `NO_PROXY` 裡的內網例外。若其中有 `*`，請先確認是否要讓所有位址都略過代理。變更後請重新開啟終端機。WSL 的本機代理橋接支援 WSL 1 和鏡像網路。偵測到 NAT 或無法識別網路模式時，會保留原設定。

| 對象 | 套用修正時的變更 |
| :--- | :--- |
| **終端機** | 為目前使用者設定 `HTTP_PROXY`、`HTTPS_PROXY` 與 `ALL_PROXY`，指向本機混合連接埠，並在 `NO_PROXY` 中補上本機位址。 |
| **WSL** | 除上述變數外，再寫入 `WSLENV`，使它們傳入 Linux 環境。 |
| **Microsoft Store** | 為商店應用程式新增回送存取豁免。只涉及商店本身，不會放行其他應用程式。 |

撤銷修正時，各變數恢復為套用之前的值。透明代理啟用時不需要終端機與 WSL 修正，此時按下套用會撤銷先前寫入的環境變數，因為它們指向的連接埠已不再監聽。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/bridge.night.webp"><img src="../../assets/guide/zh-Hant/bridge.day.webp" width="100%" alt="Windows 整合中的網路修正"></picture>
</p>

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/settings-startup.night.webp"><img src="../../assets/screenshots/zh-Hant/settings-startup.png" width="100%" alt="啟動設定"></picture>
</p>

</details>

深入了解系統匣顏色與通知級別，請參閱 [通知與系統匣](./desktop.md)。

深入了解衝突、殘留代理與設定檔不相容的處理方式，請參閱 [常見問題](./faq.md)。

---

[通知與系統匣](./desktop.md) · [使用指南](./README.md) · [外觀與語言](./appearance.md)

<div align="center" dir="ltr">

[English](../en/network.md) · [简体中文](../zh-Hans/network.md) · **繁體中文** · [한국어](../ko/network.md) · [Русский](../ru/network.md) · [فارسی](../fa/network.md)

</div>
