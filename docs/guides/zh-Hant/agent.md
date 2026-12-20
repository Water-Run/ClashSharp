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

權限組合與疑難排解見[連線與權限指南](../native-agent.zh-CN.md)。

---

[外觀與語言](./appearance.md) · [使用指南](./README.md) · [觸發器](./triggers.md)

<div align="center" dir="ltr">

[English](../en/agent.md) · [简体中文](../zh-Hans/agent.md) · **繁體中文** · [한국어](../ko/agent.md) · [Русский](../ru/agent.md) · [فارسی](../fa/agent.md)

</div>
