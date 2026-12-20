<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**Нативный прокси-клиент Mihomo для Windows**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](./docs/guides/ru/installer.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · [简体中文](./README-zh.md) · [繁體中文](./README-zh-Hant.md) · [한국어](./README-ko.md) · **Русский** · [فارسی](./README-fa.md)

[Установка](./docs/guides/ru/installer.md) · [Начало работы](./docs/guides/ru/subscriptions.md) · [Руководство](./docs/guides/ru/README.md) · [Частые вопросы](./docs/guides/ru/faq.md) · [Сборка из исходного кода](./docs/guides/ru/build.md)

<a href="./docs/guides/ru/README.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/home.night.webp"><img src="./docs/assets/guide/ru/home.day.webp" width="100%" alt="Окно Clash# с плитками в центре рабочего стола Windows 11"></picture></a>

</div>

> [!IMPORTANT]
> Clash# 1.0.0 проходит проверку перед выпуском. Официальной версии пока нет. Сборки CI предназначены для тестирования. Порядок загрузки и проверки приведён в разделе [Установка](./docs/guides/ru/installer.md).

Clash# использует [Mihomo](https://github.com/MetaCubeX/mihomo) для маршрутизации трафика. Приложение создано на C#, .NET 10 и WinUI 3 и поставляется в пакете MSIX с программой установки, восстановления, обновления и удаления.

В примерах использованы локальная подписка и тестовые узлы. Щёлкните по изображению, чтобы открыть соответствующий раздел.

## [Плитки на панели управления](./docs/guides/ru/tiles.md)

Перетащите плитку узла. Соседние плитки освободят место.

<p align="center">
<a href="./docs/guides/ru/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/drag.night.webp"><img src="./docs/assets/guide/ru/drag.day.webp" width="100%" alt="При переносе узла соседние плитки сдвигаются"></picture></a>
</p>

Отметьте режим DNS в редакторе и сохраните раскладку. Плитка появится на панели.

<p align="center">
<a href="./docs/guides/ru/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/add.night.webp"><img src="./docs/assets/guide/ru/add.day.webp" width="100%" alt="Отметьте режим DNS в редакторе и сохраните раскладку. Плитка появится на панели."></picture></a>
</p>

Щёлкните по плитке проверки подключения, чтобы увидеть ответы трёх сайтов.

<p align="center">
<a href="./docs/guides/ru/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/action.night.webp"><img src="./docs/assets/guide/ru/action.day.webp" width="100%" alt="Все три сайта ответили HTTP 200 при проверке подключения"></picture></a>
</p>

Включите или отключите прозрачный прокси и сверьте состояние.

<p align="center">
<a href="./docs/guides/ru/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/toggle.night.webp"><img src="./docs/assets/guide/ru/toggle.day.webp" width="100%" alt="Смена состояния прозрачного прокси"></picture></a>
</p>

**[Все 74 плитки, управление и шаблоны раскладки](./docs/guides/ru/tiles.md)**

## [Подписки, профили и узлы](./docs/guides/ru/subscriptions.md)

Импортируйте подписку, сделайте один из профилей активным и выберите узел в группе прокси.

<p align="center">
<a href="./docs/guides/ru/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/select.night.webp"><img src="./docs/assets/guide/ru/select.day.webp" width="100%" alt="Активация Atlas и выбор Singapore 01"></picture></a>
</p>

**[От добавления подписки до выбора узла](./docs/guides/ru/subscriptions.md)**

## [Уведомления и системный трей](./docs/guides/ru/desktop.md)

После закрытия окна значок рядом с часами Windows позволяет проверить состояние, изменить режим или вернуть окно.

<p align="center">
<a href="./docs/guides/ru/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/states.night.png"><img src="./docs/assets/guide/ru/states.day.png" width="100%" alt="Серый без перехвата, зелёный для системного прокси и фиолетовый для TUN"></picture></a>
</p>

<p align="center">
<a href="./docs/guides/ru/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/popups.night.webp"><img src="./docs/assets/guide/ru/popups.day.webp" width="100%" alt="Открытие подменю статуса, режима и страниц через значок Clash# рядом с часами"></picture></a>
</p>

**[Меню в трее, цвета значков и уровни уведомлений](./docs/guides/ru/desktop.md)**

## [Установка](./docs/guides/ru/installer.md)

В Windows 11 x64 запустите `Setup.exe` из распакованной папки. Откройте Clash# в конце установки.

<p align="center">
<a href="./docs/guides/ru/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/install.night.webp"><img src="./docs/assets/guide/ru/install.day.webp" width="100%" alt="Установка и запуск Clash#"></picture></a>
</p>

**[Установка, сертификаты, обновление, восстановление и удаление](./docs/guides/ru/installer.md)**

## [Другие возможности](./docs/guides/ru/README.md)

| | |
| :--- | :--- |
| **[Режимы прокси и восстановление](./docs/guides/ru/network.md)** | Системный прокси и TUN, конфликты, восстановление и диагностика сети для WSL, терминала и Microsoft Store. |
| **[Оформление и языки](./docs/guides/ru/appearance.md)** | Тема Windows, цвет акцента и восемь языков интерфейса. |
| **[Agent с вашего согласия (MCP)](./docs/guides/ru/agent.md)** | Отдельные разрешения для чтения состояния, диагностики и управления через локального агента. |
| **[Триггеры](./docs/guides/ru/triggers.md)** | Запуск действий по времени, объёму трафика или количеству подключений. |
| **[Функции материкового Китая](./docs/guides/ru/regions.md)** | Выбор правил отображения названий регионов, флагов и текста. |
| **[Резервные копии, журнал и статистика](./docs/guides/ru/data.md)** | Перенос настроек и подписок, история подключений, трафика и совпадений правил. |

[Частые вопросы](./docs/guides/ru/faq.md) · [Сборка из исходного кода](./docs/guides/ru/build.md) · [Руководство](./docs/guides/ru/README.md)

## Лицензия

Ядро прокси — [mihomo](https://github.com/MetaCubeX/mihomo) от MetaCubeX, распространяется по лицензии GPL-3.0. Данные GeoIP и GeoSite предоставляются проектом [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat).

Clash# распространяется по лицензии [AGPL-3.0](./LICENSE).
