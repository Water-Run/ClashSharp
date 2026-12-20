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

## 無需操心的恢復

| 情形 | Clash# 的做法 |
| :--- | :--- |
| 你結束應用程式 | 停止核心，並還原歸 Clash# 所有的系統代理（可設定）。 |
| 應用程式當機 | 復原處理程序立即還原系統代理。 |
| Windows 先於恢復而關機 | 下次啟動時檢測並清理殘留；若註冊了啟動清理，則在登入時清理。 |
| 核心意外停止 | 通知你，並由服務在限額內重啟核心。 |
| 接管無法驗證 | 失敗的變更會被保留並如實報告，而不是當作已應用；你的下一次操作會處理它。 |

## 啟動檢查與原生修正

啟動代理前，Clash# 會檢查外部 mihomo 處理程序、埠占用、Windows 手動代理以及其他 TUN／VPN 網路卡，並對可安全處理的項目提供修復。**設定 › Windows 整合** 分別診斷不讀取系統代理的 WSL、終端與 Microsoft Store 應用，並逐項應用或撤銷修正。

先在「啟動檢查」查看訂閱、服務、登入時還原與代理殘留。若只有特定類型的程式無法連線，再前往「Windows 整合」檢查對應的修正項目。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/guide.night.webp"><img src="../../assets/guide/zh-Hant/guide.day.webp" width="100%" alt="啟動檢查的四項結果"></picture>
</p>

終端機修正會保留 `NO_PROXY` 裡的內網例外。若其中有 `*`，請先確認是否要讓所有位址都略過代理。變更後請重新開啟終端機。WSL 的本機代理橋接支援 WSL 1 和鏡像網路。偵測到 NAT 或無法識別網路模式時，會保留原設定。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/bridge.night.webp"><img src="../../assets/guide/zh-Hant/bridge.day.webp" width="100%" alt="Windows 整合中的網路修正"></picture>
</p>

<details>
<summary>查看完整視窗</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/settings-startup.night.webp"><img src="../../assets/screenshots/zh-Hant/settings-startup.png" width="100%" alt="啟動設定"></picture>
</p>

</details>

[常見問題](./faq.md)

---

[通知與系統匣](./desktop.md) · [使用指南](./README.md) · [外觀與語言](./appearance.md)

<div align="center" dir="ltr">

[English](../en/network.md) · [简体中文](../zh-Hans/network.md) · **繁體中文** · [한국어](../ko/network.md) · [Русский](../ru/network.md) · [فارسی](../fa/network.md)

</div>
