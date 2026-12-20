[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Подписки, профили и узлы

По подписке загружаются профили. Активный профиль определяет группы и правила. Выбор узла в ручной группе влияет на трафик, направленный через неё.

## Начало работы

1. Добавьте подписку в разделе **Прокси › Ссылки**. На время загрузки и проверки обе кнопки добавления недоступны. Если загрузка не удалась, повторите импорт по той же ссылке.
2. В разделе **Прокси › Профили** выберите импортированный профиль и сделайте его текущим.
3. На странице **Управление** выбирается режим **По правилам**.
4. В разделе **Прокси › Узлы** выбирается узел; предварительно можно выполнить проверку задержки.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/links.night.webp"><img src="../../assets/screenshots/ru/links.png" width="49%" alt="Ссылки на подписки"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/profiles.night.webp"><img src="../../assets/screenshots/ru/profiles.png" width="49%" alt="Профили"></picture>
</p>

## От профиля к узлу

Сделайте профиль `Atlas` активным. В разделе «Узлы» выберите `Singapore 01` в группе с ручным выбором. Если подключение всё ещё идёт через другой узел, проверьте порядок применения правил.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/select.night.webp"><img src="../../assets/guide/ru/select.day.webp" width="100%" alt="Активация Atlas и выбор Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/nodes.night.webp"><img src="../../assets/screenshots/ru/nodes.png" width="49%" alt="Узлы"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/rules.night.webp"><img src="../../assets/screenshots/ru/rules.png" width="49%" alt="Правила"></picture>
</p>

## Повторная загрузка подписки

На первый запрос подписки `Atlas` локальный сервер отвечает HTTP 503. Когда сервер снова доступен, выберите **Повторить импорт** у той же записи. После загрузки и проверки профиль появится в разделе «Профили».

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/import.night.webp"><img src="../../assets/guide/ru/import.day.webp" width="100%" alt="Успешный повторный импорт после ответа HTTP 503"></picture>
</p>

При переходе с другого клиента сохраните исходные профили и подписки. После проверки импортированного профиля закройте прежний клиент и повторно проверьте порт, системный прокси и состояние TUN. Одновременный перехват трафика двумя клиентами может привести к конфликту.

При каждом запуске Clash# показывает руководство, сводящее результаты проверок подписки, службы прозрачного прокси, восстановления при запуске и остаточных настроек прокси. Руководство отключается в разделе **Настройки › Запуск**.

Локальный смешанный порт по умолчанию — `10000`; он обслуживает HTTP и SOCKS. Программы, не использующие системный прокси, могут обращаться к `127.0.0.1:10000` напрямую. Порт изменяется в разделе **Настройки › Прокси**.

При закрытии главного окна Clash# по умолчанию сворачивается в трей и продолжает работу. Для выхода предназначен пункт «Безопасный выход» в меню трея; при выходе по умолчанию ядро останавливается, а системный прокси восстанавливается.

При включённой цветовой индикации сверьте значок с данными в подменю «Статус».

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/tray-menu.night.webp"><img src="../../assets/screenshots/ru/tray-menu.png" width="760" alt="Меню в трее"></picture>
</p>

## Страницы

| Страница | Назначение |
| :--- | :--- |
| **Управление** | Переключение режимов; плитки показывают состояние ядра, скорость, трафик, задержку, расход подписки, внешний IP и другие сведения. |
| **Прокси** | Узлы, профили (с историей версий), ссылки на подписки и правила. |
| **Триггеры** | Задачи автоматизации, проверяемые сверху вниз. |
| **Соединения** | Активные соединения с процессом, сработавшим правилом и маршрутом прокси. |
| **Статистика** | Долгосрочные итоги по профилям, узлам и времени; отсюда же открываются системные журналы. |
| **Настройки** | Язык и оформление, запуск, прокси, интеграция с Windows, сервер MCP и разрешения, уведомления, трей, функции материкового Китая и резервное копирование данных. |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/connections.night.webp"><img src="../../assets/screenshots/ru/connections.png" width="49%" alt="Соединения"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/about.night.webp"><img src="../../assets/screenshots/ru/about.png" width="49%" alt="Сведения о приложении и версии"></picture>
</p>

---

[Установка, обновление и удаление](./installer.md) · [Руководство](./README.md) · [Плитки на панели управления](./tiles.md)

<div align="center" dir="ltr">

[English](../en/subscriptions.md) · [简体中文](../zh-Hans/subscriptions.md) · [繁體中文](../zh-Hant/subscriptions.md) · [한국어](../ko/subscriptions.md) · **Русский** · [فارسی](../fa/subscriptions.md)

</div>
