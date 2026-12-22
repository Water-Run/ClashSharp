[Clash#](../../../README.md) · [User guide](./README.md)

# Agents with your consent (MCP)

A local MCP server connects an agent to the real status, settings, profiles, diagnostics and retained history. It is off by default and listens only on loopback (`http://127.0.0.1:20000/mcp`). Each permission is a separate switch, proxy control needs its own grant, and the agent cannot change its own permissions.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/mcp.night.webp"><img src="../../assets/guide/en/mcp.day.webp" width="100%" alt="Individual permissions for the local MCP server"></picture>
</p>

1. Open **Settings › MCP server**, enable the server and choose the permissions to grant. Only status reading is preselected.
2. Select **Apply changes** and confirm that the actual state is **Running**.
3. Use **Copy client configuration** to supply the endpoint and authorization header to a client that supports Streamable HTTP. The copy is excluded from Windows clipboard history and cloud synchronization.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/settings-mcp.night.webp"><img src="../../assets/screenshots/en/settings-mcp.png" width="100%" alt="MCP server settings"></picture>
</p>

## Permissions

The eight permissions are independent and can be changed at any time. Changes take effect after you select **Apply changes**. Clients that are already connected are checked against the new permissions on their next call.

| Permission | What it allows |
| :--- | :--- |
| **Read status** | See the current state of the app, the core and the proxy. The only permission selected by default. |
| **Read configuration** | See settings and profile summaries, without passwords or other sensitive content. |
| **Modify configuration** | Save settings or profiles. Changes that affect networking also need **Control proxy state**. |
| **Read diagnostics** | Read the redacted logs of the current run. |
| **Read history summaries** | See profile versions, log times and traffic totals, without log text. |
| **Read history details** | Read the summary of a specific version and the log text. |
| **Read sensitive configuration** | Read the original profile, which may contain passwords. The matching read permission is also required. |
| **Control proxy state** | Switch modes, activate profiles and select nodes. |

> [!CAUTION]
> Before granting **Control proxy state**, consider that the Agent itself often goes online through this proxy. Once it has turned the proxy off, it may not get a chance to turn it back on.

## Access control

- The server listens only on this computer. Other devices on the local network cannot connect.
- Every request must carry the token, which is stored encrypted with Windows data protection. If you suspect that it has leaked, select **Replace token**. The old token stops working immediately.
- An Agent cannot change the MCP server switch or its permissions, so it cannot grant itself more.
- The server stops when Clash# exits. It keeps working while Clash# is in the tray.
- Exported backups do not contain the MCP switch, permissions or token.

Agents connect to port `20000`, while proxy traffic uses port `10000`. The two serve different purposes and are not interchangeable.

To learn more about permission combinations, retries and connection problems, see [Connect an Agent to Clash#](../native-agent.md).

To learn more about automation without an Agent, see [Triggers](./triggers.md).

---

[Appearance and languages](./appearance.md) · [User guide](./README.md) · [Triggers](./triggers.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/agent.md) · [繁體中文](../zh-Hant/agent.md) · [한국어](../ko/agent.md) · [Русский](../ru/agent.md) · [فارسی](../fa/agent.md)

</div>
