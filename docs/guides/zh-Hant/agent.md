[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 經你許可的 Agent（MCP）

本機 MCP 伺服器將 Agent 接入真實的狀態、設定、設定檔、診斷及留存歷史。它預設關閉，僅監聽回送位址（`http://127.0.0.1:20000/mcp`）。各項權限獨立開關，代理狀態控制需要另外授權，Agent 無法修改自己的權限。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hant/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/mcp.night.webp"><img src="../../assets/guide/zh-Hant/mcp.day.webp" width="100%" alt="展開 MCP 伺服器的各項權限"></picture>
</p>

1. 開啟 **設定 › MCP 伺服器**，啟用伺服器並選擇授權範圍。僅預選狀態讀取。
2. 點選 **套用變更**，確認實際狀態為 **執行中**。
3. 點選 **複製用戶端設定**，將端點及認證標頭設定到支援 Streamable HTTP 的客戶端。這份複製內容會被排除在 Windows 剪貼簿歷史和雲端同步之外。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hant/settings-mcp.night.webp"><img src="../../assets/screenshots/zh-Hant/settings-mcp.png" width="100%" alt="MCP 伺服器設定"></picture>
</p>

## 權限

八項權限各自獨立，可隨時調整。變更在按下 **套用變更** 後生效，已連線的用戶端在下一次呼叫時即依新權限檢查。

| 權限 | 允許的操作 |
| :--- | :--- |
| **讀取狀態** | 查看程式、核心與代理的目前狀態。唯一預設選取的一項。 |
| **讀取設定** | 查看設定與設定檔摘要，不含密碼等敏感內容。 |
| **修改設定** | 儲存設定或設定檔。涉及連網的變更還需要「控制代理狀態」。 |
| **讀取診斷** | 讀取本次執行的去識別化日誌。 |
| **讀取歷程摘要** | 查看設定檔版本、日誌時間與流量彙總，不含日誌內文。 |
| **讀取歷程詳細資料** | 讀取指定的歷史版本摘要與日誌內文。 |
| **讀取敏感設定** | 讀取原始設定檔，其中可能含有密碼。需同時具備對應的讀取權限。 |
| **控制代理狀態** | 切換模式、啟用設定檔與選擇節點。 |

> [!CAUTION]
> 授予「控制代理狀態」前先考慮一點：Agent 自身往往也要經過這條代理連網。它關閉代理之後，可能就沒有機會再開啟了。

## 存取控制

- 伺服器只監聽本機。區域網路內的其他裝置無法連線。
- 每個請求都要攜帶權杖。權杖經 Windows 資料保護加密後儲存。懷疑外洩時，按下 **更換權杖**，舊權杖立即失效。
- Agent 不能修改 MCP 伺服器的開關與授權，也就無法為自己增加權限。
- 伺服器隨 Clash# 結束而停止，收在系統匣時照常運作。
- 匯出的備份不含 MCP 的開關、授權與權杖。

Agent 連線的是 `20000` 連接埠，代理使用的是 `10000` 連接埠，兩者用途不同，不能互換。

深入了解權限組合、失敗重試與連線排障，請參閱 [透過 Agent 使用 Clash#](../native-agent.zh-CN.md)（簡體中文）。

深入了解不借助 Agent 的自動化，請參閱 [觸發器](./triggers.md)。

---

[外觀與語言](./appearance.md) · [使用指南](./README.md) · [觸發器](./triggers.md)

<div align="center" dir="ltr">

[English](../en/agent.md) · [简体中文](../zh-Hans/agent.md) · **繁體中文** · [한국어](../ko/agent.md) · [Русский](../ru/agent.md) · [فارسی](../fa/agent.md)

</div>
