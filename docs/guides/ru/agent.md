[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Agent с вашего согласия (MCP)

Локальный сервер MCP соединяет Agent с реальным состоянием, настройками, профилями, диагностикой и сохранённой историей. По умолчанию он выключен и слушает только петлевой интерфейс (`http://127.0.0.1:20000/mcp`). Каждое разрешение — отдельный переключатель, управление прокси требует собственного разрешения, а Agent не может менять собственные права.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/mcp.night.webp"><img src="../../assets/guide/ru/mcp.day.webp" width="100%" alt="Отдельные разрешения сервера MCP"></picture>
</p>

1. Откройте **Настройки › Сервер MCP**, включите сервер и выберите разрешения. Заранее выбрано только чтение состояния.
2. Нажмите **Применить** и убедитесь, что фактическое состояние — **Работает**.
3. С помощью **Копировать конфигурацию** передайте адрес и заголовок авторизации клиенту с поддержкой Streamable HTTP. Копия исключается из истории буфера обмена Windows и облачной синхронизации.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/settings-mcp.night.webp"><img src="../../assets/screenshots/ru/settings-mcp.png" width="100%" alt="Настройки сервера MCP"></picture>
</p>

Сочетания разрешений и решение проблем описаны в [руководстве по подключению и разрешениям (на английском языке)](../native-agent.md).

---

[Оформление и языки](./appearance.md) · [Руководство](./README.md) · [Триггеры](./triggers.md)

<div align="center" dir="ltr">

[English](../en/agent.md) · [简体中文](../zh-Hans/agent.md) · [繁體中文](../zh-Hant/agent.md) · [한국어](../ko/agent.md) · **Русский** · [فارسی](../fa/agent.md)

</div>
