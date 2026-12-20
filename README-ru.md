<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**Нативный прокси-клиент Mihomo для Windows**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](#установка)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · [简体中文](./README-zh.md) · [繁體中文](./README-zh-Hant.md) · [한국어](./README-ko.md) · **Русский** · [فارسی](./README-fa.md)

[Плитки](#плитки) · [Область уведомлений](#область-уведомлений) · [Отдельный менеджер установки](#отдельный-менеджер-установки) · [Установка](#установка) · [Начало работы](#начало-работы)

<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/home.night.webp"><img src="./docs/assets/guide/ru/home.day.webp" width="100%" alt="Окно Clash# с плитками в центре рабочего стола Windows 11"></picture>

</div>

> [!IMPORTANT]
> Clash# 1.0.0 проходит проверку перед выпуском. Официальной версии пока нет. Сборки CI предназначены для тестирования. Порядок загрузки и проверки приведён в разделе [Установка](#установка).

Clash# использует [Mihomo](https://github.com/MetaCubeX/mihomo) для маршрутизации трафика. Приложение создано на C#, .NET 10 и WinUI 3 и поставляется в пакете MSIX с программой установки, восстановления, обновления и удаления.

Снимки и записи сделаны в Песочнице Windows 11. Сервер подписок, узлы и трафик используются для демонстрации. Оформление иллюстраций следует настройкам браузера за исключением сравнения тем. При ограничении анимации показываются статичные кадры.

## Почему Clash#

| | |
| :--- | :--- |
| **Интеграция с Windows** | Элементы WinUI 3, уведомления Windows, меню в области уведомлений и системные параметры прокси. [Подробнее](#интеграция-с-windows) |
| **Интеграция с Windows за один шаг** | Установщик настраивает доверие к сертификату пакета и при необходимости службу Mihomo. Параметры прокси восстанавливаются при выходе, после сбоя или при следующем запуске. [Подробнее](#интеграция-с-windows-за-один-шаг) |
| **Готов к работе с Agent** | Локальный сервер MCP позволяет Agent читать реальное состояние и, только с вашего разрешения, изменять его. Каждое разрешение — отдельный переключатель. [Подробнее](#agent-с-вашего-согласия-mcp) |
| **Отдельный менеджер установки** | `Setup.exe` устанавливает, восстанавливает, обновляет и удаляет приложение. Прерванную операцию можно продолжить с сохранённого этапа. [Подробнее](#отдельный-менеджер-установки) |
| **Автоматизация, объясняющая себя** | Триггеры выполняют действия по порядку, когда выполнены все условия. [Подробнее](#триггеры) |
| **Функции материкового Китая** | Необязательные правила отображения названий регионов, флагов и текста, применяемые только к интерфейсу. [Подробнее](#функции-материкового-китая) |
| **Переносимые данные** | Экспорт и импорт настроек, профилей и подписок; экспорт журналов; долгосрочная статистика. [Подробнее](#переносимые-данные) |

## Интеграция с Windows

Следите за трафиком на плитках главной панели, используйте уведомления Windows и переключайте режимы прокси из области уведомлений.

### Плитки

На странице «Управление» по умолчанию отображаются 12 из 74 доступных плиток. Среди показателей — состояние ядра, текущая скорость и суммарный трафик, узел, задержка, активные подключения, расход трафика по подписке и дата её окончания.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/wall.night.webp"><img src="./docs/assets/guide/ru/wall.day.webp" width="100%" alt="12 плиток исходной раскладки"></picture>
</p>

Графики скорости показывают последние 60 замеров. Разместите рядом плитку трафика за сеанс, чтобы сопоставить текущую скорость с объёмом данных с момента запуска. Расход по подписке берётся из сведений о квоте на сервере.

Плитка с **показателем** открывает подробности. С помощью **действий** можно проверить подключение, узнать внешний IP-адрес или открыть настройки. **Переключатель** сразу меняет состояние функции.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/types.night.webp"><img src="./docs/assets/guide/ru/types.day.webp" width="100%" alt="Показатели, действия и переключатели"></picture>
</p>

#### Как переместить плитку

Перетащите узел вправо через плитки задержки и активных подключений. Соседние плитки по очереди освободят место. Отпустите кнопку мыши, чтобы закрепить плитку, или нажмите <kbd>Esc</kbd> до отпускания, чтобы отменить перенос.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/drag.night.webp"><img src="./docs/assets/guide/ru/drag.day.webp" width="100%" alt="При переносе узла соседние плитки сдвигаются"></picture>
</p>

#### Подробности и проверка подключения

Щёлкните по расходу трафика подписки, чтобы увидеть объём переданных данных, лимит и остаток. Отсюда можно перейти к ссылкам. Из плиток скорости и трафика за сеанс можно перейти к статистике, из активных подключений — к подключениям, а из режима DNS — к профилям.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/detail.night.webp"><img src="./docs/assets/guide/ru/detail.day.webp" width="792" alt="Переход к ссылкам из сведений о расходе трафика"></picture>
</p>

Плитка проверки подключения сразу проверяет каждый адрес по текущему маршруту. В песочнице отключён доступ в интернет, поэтому недоступны все три адреса. Щёлкните по результату для повторной проверки.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/action.night.webp"><img src="./docs/assets/guide/ru/action.day.webp" width="792" alt="Проверка доступности трёх адресов без доступа в интернет"></picture>
</p>

#### Переключатели на панели

Плитка системного прокси показывает состояние настройки Windows. На соседней плитке можно включить или выключить прозрачный прокси. Под основным значением видно, успело ли изменение вступить в силу.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/toggle.night.webp"><img src="./docs/assets/guide/ru/toggle.day.webp" width="100%" alt="Смена состояния прозрачного прокси"></picture>
</p>

Здесь рядом с показанием системного прокси расположены восемь переключателей. При переключении сбора данных о подключениях и маскировки URL меняются надпись и фон. Синий цвет в примере взят из настроек Windows.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/checks.night.webp"><img src="./docs/assets/guide/ru/checks.day.webp" width="100%" alt="Переключение сбора данных и маскировки URL"></picture>
</p>

#### Как открепить плитку

Щёлкните правой кнопкой по задержке и выберите **Открепить от панели**. Соседние плитки займут свободное место. Изменится только раскладка. Вернуть плитку можно в редакторе. При работе пальцем или пером проведите по экрану для прокрутки или нажмите и удерживайте для вызова меню.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/unpin.night.webp"><img src="./docs/assets/guide/ru/unpin.day.webp" width="100%" alt="Открепление плитки задержки через меню"></picture>
</p>

### Правка плиток и макета

«Изменить плитки» открывает нативный список всех плиток с поиском и счётчиком. Начните с «Шаблон макета»: «По умолчанию», «Расширенный», «Минимум», «Технический», «Общий» или «Все плитки». Затем отметьте нужные плитки, воспользуйтесь «Показать все» и «Скрыть все» или вернитесь к началу командой «Вернуть рекомендуемый макет». «Сохранить как шаблон» сохраняет ваш макет, «Удалить выбранный шаблон» удаляет её, а «Восстановить шаблоны по умолчанию» возвращает встроенные. Раскладки и шаблоны входят в настройки, которые можно экспортировать и импортировать.

Выберите шаблон **Технический** и сохраните изменения. На панели появится 21 плитка. Прокрутите страницу, чтобы увидеть остальные.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/preset.night.webp"><img src="./docs/assets/guide/ru/preset.day.webp" width="100%" alt="Применение технического шаблона из 21 плитки"></picture>
</p>

Чтобы добавить одну плитку к исходному набору, найдите `DNS` и отметьте режим DNS. Счётчик изменится с 12 на 13. Команда **Сохранить как шаблон** позволяет дать набору имя, в примере это `Work`. Чтобы применить выбор на панели, нажмите **Сохранить** внизу редактора.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/filter.night.webp"><img src="./docs/assets/guide/ru/filter.day.webp" width="720" alt="Поиск режима DNS и ввод имени шаблона"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/tiles-editor.night.webp"><img src="./docs/assets/screenshots/ru/tiles-editor.png" width="49%" alt="Редактор плиток"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/tiles-technical.night.webp"><img src="./docs/assets/screenshots/ru/tiles-technical.png" width="49%" alt="Технический шаблон"></picture>
</p>

<details>
<summary>Показать все 74 плитки</summary>

Общий вид собран из последовательных снимков при прокрутке. Скорость, память и трафик показаны на момент съёмки каждой части.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/grid.night.webp"><img src="./docs/assets/guide/ru/grid.day.webp" width="100%" alt="Все плитки, включая скорость, подключения, подписку, DNS, уведомления и настройки системы"></picture>
</p>

</details>

### Уведомления

Clash# отправляет уведомления через Windows. Отображение баннеров и записей в центре уведомлений зависит от системных настроек.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/toast.night.webp"><img src="./docs/assets/screenshots/ru/toast.png" width="356" alt="Уведомление Windows от Clash#"></picture>
</p>

Clash# сообщает, что изменилось, к какому объекту это относится и что делать дальше, а в остальное время молчит. Параметр «Включить системные уведомления» включает и выключает их все, а уровень задаёт объём:

| Уровень | О чём вы получаете уведомления |
| :--- | :--- |
| **Только критические** | Ядро неожиданно остановилось, служба прозрачного прокси стала недоступна, перехват не удалось применить или проверить, проверка при запуске требует действий, либо текущая подписка истекла или исчерпала трафик. |
| **По умолчанию** | Всё перечисленное, а также смена режима и прозрачного прокси, выбор профиля и узла, неудачные импорт и обновление, превышение времени теста, сообщения триггеров и текущая подписка, которая истекает в ближайшие три дня или израсходовала 90 % трафика. |
| **Больше** | Всё перечисленное, а также успешные импорт, обновление, экспорт и сохранение настроек. |

Напоминание о подписке приходит один раз на каждом этапе и начинается заново после продления или сброса трафика. Уведомление об ошибке содержит ту же причину и код поддержки, что и страница, поэтому узнать причину можно, не открывая окно. Пассивные проверки, отменённые действия и выборка данных никогда не вызывают уведомлений.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/notify.night.webp"><img src="./docs/assets/guide/ru/notify.day.webp" width="100%" alt="Выбор уровня и просмотр состава уведомлений"></picture>
</p>

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/settings-notifications.night.webp"><img src="./docs/assets/screenshots/ru/settings-notifications.png" width="100%" alt="Настройки уведомлений"></picture>
</p>

</details>

### Область уведомлений

Щёлкните правой кнопкой мыши по значку Clash# в области уведомлений, чтобы проверить статус, сменить режим, перейти к странице или безопасно выйти. На персидском языке подменю открываются влево.

Включите цветовую индикацию в разделе **Настройки › Панель задач и трей**. Цвет значка покажет, как перехватывается трафик.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/states.night.png"><img src="./docs/assets/guide/ru/states.day.png" width="100%" alt="Серый без перехвата, зелёный для системного прокси и фиолетовый для TUN"></picture>
</p>

При работающем TUN приоритет имеет фиолетовый цвет. Серый также появляется, когда состояние неизвестно. В подменю «Статус» видны режим и объём трафика.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/popups.night.webp"><img src="./docs/assets/guide/ru/popups.day.webp" width="594" alt="Подменю статуса, режима и страниц"></picture>
</p>

В подменю «Режим» можно изменить маршрутизацию, а в «Страницах» перейти к нужному разделу. Часто используемые команды можно перенести в начало меню.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/traysettings.night.webp"><img src="./docs/assets/guide/ru/traysettings.day.webp" width="765" alt="Состав и порядок пунктов меню в трее"></picture>
</p>

При закрытии окна ядро по умолчанию продолжает работать. Откройте скрытые значки на панели задач и дважды щёлкните по Clash#, чтобы вернуть окно. Для завершения работы выберите **Безопасный выход**.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/return.night.webp"><img src="./docs/assets/guide/ru/return.day.webp" width="100%" alt="Возврат окна из области уведомлений"></picture>
</p>

### Тема и цвет акцента

Можно использовать тему Windows или выбрать светлую либо тёмную тему отдельно для приложения. Цвет акцента берётся из системы или задаётся в палитре. Он виден на выделенных элементах и переключателях.

<p align="center">
<img src="./docs/assets/screenshots/ru/master.png" alt="Страница «Управление» Clash# в светлой теме" width="49%" />&nbsp;<img src="./docs/assets/screenshots/ru/master-dark.png" alt="Страница «Управление» Clash# в тёмной теме" width="49%" />
</p>

<p align="center">
<picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/theme.still.webp"><img src="./docs/assets/guide/ru/theme.webp" width="100%" alt="Переключение тем и возврат к теме Windows"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/accent.night.webp"><img src="./docs/assets/guide/ru/accent.day.webp" width="738" alt="Палитра цвета акцента"></picture>
</p>

### Механизмы Windows — так, как они задуманы

| Механизм Windows | Что с ним делает Clash# |
| :--- | :--- |
| **Дизайн и материалы Fluent** | Нативные элементы WinUI 3 и значки Fluent. Следует системной светлой или тёмной теме, системному цвету акцента, темам высокой контрастности и масштабированию текста. |
| **Уведомления** | Настоящие уведомления Windows с общим выключателем и тремя уровнями; щелчок по ним возвращает в приложение. Собственные разрешения и режимы фокусировки Windows всегда имеют приоритет. |
| **Область уведомлений** | Значок в трее, цвет которого показывает текущее состояние, и меню с частыми действиями. |
| **Автозапуск** | Запуск при входе использует собственную регистрацию автозагрузки Windows. Отдельная очистка при входе может восстановить прокси, не дожидаясь приложения. |
| **Службы** | Прозрачный прокси работает в службе Windows под управлением диспетчера служб, с наблюдением и автоматическим перезапуском ядра. |
| **Защита учётных данных** | Токен Agent и учётные данные контроллера защищены средствами защиты данных Windows. |
| **Время жизни процессов** | Дочерние процессы находятся в объекте задания, поэтому после остановки приложения ядро не остаётся запущенным. |
| **Параметры прокси Windows** | Перехватывает системный прокси и возвращает ровно то, что заменил. |
| **Пакеты MSIX** | Идентификатор приложения, регистрация для текущего пользователя и ярлык в меню «Пуск». |
| **Языки** | Восемь языков интерфейса, переключаемых мгновенно, включая персидский с письмом справа налево. |

### Восемь языков

Язык интерфейса меняется сразу; немногие тексты, которые предоставляет Windows, например названия цветов, обновятся при следующем запуске. Для персидского страницы, диалоги и меню в области уведомлений зеркально отражаются справа налево.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hans/master-dark.png"><img src="./docs/assets/screenshots/zh-Hans/master.png" width="24%" alt="简体中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hant/master-dark.png"><img src="./docs/assets/screenshots/zh-Hant/master.png" width="24%" alt="繁體中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/en/master-dark.png"><img src="./docs/assets/screenshots/en/master.png" width="24%" alt="English"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ru/master-dark.png"><img src="./docs/assets/screenshots/ru/master.png" width="24%" alt="Русский"></picture><br>
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fr/master.night.webp"><img src="./docs/assets/screenshots/fr/master.png" width="24%" alt="Français"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/de/master.night.webp"><img src="./docs/assets/screenshots/de/master.png" width="24%" alt="Deutsch"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/fa/master-dark.png"><img src="./docs/assets/screenshots/fa/master.png" width="24%" alt="فارسی"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ko/master-dark.png"><img src="./docs/assets/screenshots/ko/master.png" width="24%" alt="한국어"></picture>
</p>

## Интеграция с Windows за один шаг

### Режимы

Режимы Clash# названы по их действию на сеть:

| Clash# | Общепринятое название | Поведение |
| :--- | :--- | :--- |
| **Отключено** | Выкл. | Ядро останавливается, системный прокси восстанавливается. |
| **Ожидание** | Напрямую | Ядро работает, трафик по умолчанию идёт напрямую. |
| **По правилам** | Правила | Трафик распределяется по правилам профиля. |
| **Полный перехват** | Глобальный | Весь трафик идёт через выбранный прокси. |

Прозрачный прокси (TUN) управляется параметром «Прозрачный прокси» в разделе **Настройки › Прокси** и по умолчанию включён. Если он включён и служба Mihomo доступна, перехват выполняется через TUN и распространяется также на программы, не использующие системный прокси. Если служба Mihomo не развёрнута, перехват выполняется через системный прокси Windows.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/mode.night.webp"><img src="./docs/assets/guide/ru/mode.day.webp" width="846" alt="Смена режима с ожидания на перехват по правилам и проверка состояния ядра и прокси"></picture>
</p>

> [!CAUTION]
> Прозрачный прокси перехватывает маршрутизацию и DNS всего компьютера. Clash# рассчитан на один компьютер с одним интерактивным пользователем и не изолирует трафик между пользовательскими сеансами.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/settings-proxy.night.webp"><img src="./docs/assets/screenshots/ru/settings-proxy.png" width="100%" alt="Настройки прокси"></picture>
</p>

### Восстановление, о котором не нужно думать

| Ситуация | Что делает Clash# |
| :--- | :--- |
| Вы выходите из приложения | Останавливает ядро и восстанавливает системный прокси, принадлежащий Clash# (настраивается). |
| Приложение аварийно завершается | Процесс восстановления немедленно возвращает системный прокси. |
| Windows выключается раньше | Оставшаяся настройка обнаруживается и удаляется при следующем запуске или при входе, если зарегистрирована очистка при запуске. |
| Ядро неожиданно останавливается | Вы получаете уведомление, а служба перезапускает ядро в пределах бюджета попыток. |
| Перехват не удаётся проверить | Неудавшееся изменение сохраняется и сообщается, а не выдаётся за применённое; следующее действие устраняет проблему. |

### Проверки при запуске и нативные исправления

Перед запуском режима прокси Clash# проверяет наличие внешнего процесса mihomo, занятого порта, ручного прокси Windows и других адаптеров TUN или VPN и предлагает исправления для того, что можно обработать безопасно. Раздел **Настройки › Интеграция с Windows** отдельно диагностирует WSL, терминалы и приложения Microsoft Store, которые не используют системный прокси, и применяет или откатывает исправление для каждого из них.

Проверка при запуске показывает состояние подписки, службы, восстановления при входе и остаточных настроек прокси. Если сеть недоступна только для отдельных типов приложений, откройте раздел интеграции с Windows и проверьте соответствующий пункт.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/guide.night.webp"><img src="./docs/assets/guide/ru/guide.day.webp" width="49%" alt="Результаты четырёх проверок при запуске"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/bridge.night.webp"><img src="./docs/assets/guide/ru/bridge.day.webp" width="49%" alt="Исправления сетевых параметров Windows"></picture>
</p>

При исправлении настроек терминала сохраняются исключения из `NO_PROXY`. Значение `*` обходит прокси для всех адресов. После изменений заново откройте терминал. Локальный прокси для WSL поддерживается в WSL 1 и в зеркальном режиме сети. При NAT и неизвестном режиме параметры моста сохраняются без изменений.

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/settings-startup.night.webp"><img src="./docs/assets/screenshots/ru/settings-startup.png" width="100%" alt="Настройки запуска"></picture>
</p>

</details>

## Agent с вашего согласия (MCP)

Локальный сервер MCP соединяет Agent с реальным состоянием, настройками, профилями, диагностикой и сохранённой историей. По умолчанию он выключен и слушает только петлевой интерфейс (`http://127.0.0.1:20000/mcp`). Каждое разрешение — отдельный переключатель, управление прокси требует собственного разрешения, а Agent не может менять собственные права.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/mcp.night.webp"><img src="./docs/assets/guide/ru/mcp.day.webp" width="100%" alt="Отдельные разрешения сервера MCP"></picture>
</p>

1. Откройте **Настройки › Сервер MCP**, включите сервер и выберите разрешения. Заранее выбрано только чтение состояния.
2. Нажмите **Применить** и убедитесь, что фактическое состояние — **Работает**.
3. С помощью **Копировать конфигурацию** передайте адрес и заголовок авторизации клиенту с поддержкой Streamable HTTP. Копия исключается из истории буфера обмена Windows и облачной синхронизации.

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/settings-mcp.night.webp"><img src="./docs/assets/screenshots/ru/settings-mcp.png" width="100%" alt="Настройки сервера MCP"></picture>
</p>

</details>

Сочетания разрешений и решение проблем описаны в [руководстве по подключению и разрешениям (на английском языке)](./docs/guides/native-agent.md).

## Отдельный менеджер установки

`Setup.exe` устанавливает приложение для текущего пользователя Windows. Для изменения общесистемных компонентов запрашиваются права администратора. Поддерживается восемь языков. До начала операции язык можно изменить в правом верхнем углу.

Запустите установщик из полностью распакованной папки. Проверьте параметры, выполните установку и запустите Clash# из окна завершения. В записи использованы подписанные тестовые сборки в изолированной среде. Часть ожидания пропущена. В конце записи язык приложения переключён на русский. При первом запуске он зависит от выбранных при установке настроек.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/entry.night.webp"><img src="./docs/assets/guide/ru/entry.day.webp" width="49%" alt="Параметры установки на рабочем столе Windows"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/finished.night.webp"><img src="./docs/assets/guide/ru/finished.day.webp" width="49%" alt="Запуск приложения после установки"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/install.night.webp"><img src="./docs/assets/guide/ru/install.day.webp" width="100%" alt="Установка и запуск Clash#"></picture>
</p>

Сохраните распакованную папку целиком. Для восстановления или удаления закройте приложение и снова запустите `Setup.exe`. Для обновления используйте установщик новой версии. Прерванную операцию продолжайте тем же установщиком.

**Обновление** — запустите установщик из нового пакета и сверьте установленную и целевую версии. В примере показан переход между внутренними сборками с `1.0.0.0` на `1.0.0.1`.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/upgrade.night.webp"><img src="./docs/assets/guide/ru/upgrade.day.webp" width="747" alt="Пробное обновление на новую сборку"></picture>
</p>

**Восстановление** — завершите работу Clash# и снова откройте установщик текущей версии. Выберите восстановление. После завершения приложение можно запустить из того же окна.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/repair.night.webp"><img src="./docs/assets/guide/ru/repair.day.webp" width="747" alt="Восстановление текущей версии"></picture>
</p>

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/installer.night.webp"><img src="./docs/assets/screenshots/ru/installer.png" width="738" alt="Первая установка"></picture>
</p>

</details>

## Триггеры

Триггер выполняет упорядоченный список действий, когда выполнены все его условия. Условия: вход в приложение, запуск прокси, уведомления выбранного уровня, трафик за временное окно, трафик текущего запуска, скорость, число активных соединений, время работы и системное время. Действия: смена режима, разрыв соединений, включение и выключение прозрачного прокси, выборки соединений и запуска при входе, отправка уведомления и выход. Для каждого триггера показано, когда он срабатывал в последний раз.

Для напоминания о расходе трафика за сеанс выберите это условие, задайте порог и добавьте отправку уведомления. Если это единственное действие, режим прокси останется прежним.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/trigger.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/trigger.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/trigger.night.webp"><img src="./docs/assets/guide/ru/trigger.day.webp" width="100%" alt="Выбор условия триггера"></picture>
</p>

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/triggers.night.webp"><img src="./docs/assets/screenshots/ru/triggers.png" width="100%" alt="Триггеры"></picture>
</p>

</details>

## Функции материкового Китая

Необязательные правила отображения для тех, кто использует Clash# в материковом Китае; находятся в разделе **Настройки › Функции материкового Китая**. Они изменяют только то, что показывает интерфейс: профили, журналы, поиск, скопированный текст и экспортированные данные не изменяются никогда, и ничто здесь не блокирует доступ к сети.

Параметр «Встроенный фильтр проверки» задаёт, насколько далеко идут правила; каждый вариант включает предыдущие:

| Вариант | Что показывает интерфейс |
| :--- | :--- |
| **Только замена флагов** | Тайвань отображается с флагом Китайской Народной Республики; Гонконг и Макао сохраняют флаги своих регионов. |
| **Только замена флагов и дополнение текста** | Названия регионов тоже следуют этой норме, например «Китай, Гонконг», «Китай, Макао» и «Китай, Тайвань». |
| **Флаги, дополнение текста и фильтр ключевых слов** | Короткий список чувствительных китайских слов также скрывается в отображаемом тексте. |

По умолчанию включены замена флагов и дополнение текста, а вариант **Не включать** отключает всё. Отдельный переключатель «Маскировать отмеченные URL в отображаемом тексте» скрывает и адреса из встроенного списка; по умолчанию он выключен.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/region.night.webp"><img src="./docs/assets/guide/ru/region.day.webp" width="100%" alt="Выбор отображения названий регионов и флагов"></picture>
</p>

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/settings-china.night.webp"><img src="./docs/assets/screenshots/ru/settings-china.png" width="100%" alt="Настройки функций материкового Китая"></picture>
</p>

</details>

## Переносимые данные

**Настройки › Данные** экспортирует настройки Clash# в один файл, при необходимости вместе с конфигурацией прокси и подписками, и импортирует его обратно. Журналы экспортируются отдельно в виде базы данных SQLite. Статистика трафика, соединений, состояния узлов и срабатываний правил хранится локально по профилям, узлам и времени, а перед удалением показывается предварительный просмотр очистки. Исходные записи об отдельных соединениях хранятся 90 дней и затем удаляются автоматически; общий и суточный трафик, а также статистика по профилям, узлам и правилам сохраняются, пока вы не очистите их сами.

Храните резервные копии в защищённом месте. Они могут содержать адреса подписок и учётные данные. До подтверждения импорта Clash# проверяет структуру файла. Если при запуске не удалось проверить рабочую конфигурацию, сделайте резервную копию перед началом работы с чистого листа. Clash# переместит исходную папку и создаст новую с настройками по умолчанию.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/backup.night.webp"><img src="./docs/assets/guide/ru/backup.day.webp" width="756" alt="Выбор содержимого резервной копии"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/statistics.night.webp"><img src="./docs/assets/screenshots/ru/statistics.png" width="49%" alt="Статистика"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/settings-data.night.webp"><img src="./docs/assets/screenshots/ru/settings-data.png" width="49%" alt="Настройки данных"></picture>
</p>

## Установка

**Системные требования:** Windows 11 x64 или Windows Server 2025 с возможностями рабочего стола.

После выпуска архив для Windows x64, файл `SHA256SUMS.txt` и описание версии будут доступны на странице [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases).

1. Скачайте `ClashSharp-1.0.0-win-x64.zip` и `SHA256SUMS.txt` из одного выпуска. [Проверьте хеш и подпись](./SECURITY.md#verifying-a-download).
2. Распакуйте весь архив в локальную папку, сохранив относительное расположение `Setup.exe`, `payload` и остальных файлов. Запустите `Setup.exe` из своей учётной записи. Отдельно устанавливать .NET не требуется.
3. Выберите параметры установки и подтвердите запрос прав администратора. Если сертификат Clash# отсутствует, установщик добавит его в хранилище Windows «Доверенные лица» (Trusted People).

Используется долгосрочный самоподписанный сертификат. При первом запуске Windows может указать неизвестного издателя или показать предупреждение SmartScreen. Если подписи нет, хеш не совпадает или издателя невозможно подтвердить, остановите установку. Добавлять сертификат в доверенные корневые центры вручную не требуется.

**Перед удалением** экспортируйте нужные данные в разделе **Настройки › Данные** и завершите работу через меню в области уведомлений. По умолчанию удаляются только добавленные установщиком сертификаты, которые больше не используются. Если отключить этот параметр, Windows продолжит доверять оставленным сертификатам. При повторной установке они будут считаться уже существовавшими.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/maintenance.night.webp"><img src="./docs/assets/screenshots/ru/maintenance.png" width="702" alt="Обслуживание и удаление сертификатов"></picture>
</p>

В примере очистку сертификата сначала отключают, затем возвращают исходную настройку и удаляют программу. Убираются только добавленные установщиком сертификаты, которые больше не используются.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/remove.night.webp"><img src="./docs/assets/guide/ru/remove.day.webp" width="747" alt="Отключение и повторное включение очистки сертификата перед удалением"></picture>
</p>

> [!WARNING]
> Удаление следует выполнять через `Setup.exe`. При удалении только через «Параметры › Приложения» Windows ресурсы уровня компьютера, в том числе служба Mihomo, остаются.

## Начало работы

По подписке загружаются профили. Активный профиль определяет группы и правила. Выбор узла в ручной группе влияет на трафик, направленный через неё.

1. Добавьте подписку в разделе **Прокси › Ссылки**. На время загрузки и проверки обе кнопки добавления недоступны. Если загрузка не удалась, повторите импорт по той же ссылке.
2. В разделе **Прокси › Профили** выберите импортированный профиль и сделайте его текущим.
3. На странице **Управление** выбирается режим **По правилам**.
4. В разделе **Прокси › Узлы** выбирается узел; предварительно можно выполнить проверку задержки.

### Повторная загрузка подписки

На первый запрос подписки `Atlas` локальный сервер отвечает HTTP 503. Когда сервер снова доступен, выберите **Повторить импорт** у той же записи. После загрузки и проверки профиль появится в разделе «Профили».

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/import.night.webp"><img src="./docs/assets/guide/ru/import.day.webp" width="100%" alt="Успешный повторный импорт после ответа HTTP 503"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/links.night.webp"><img src="./docs/assets/screenshots/ru/links.png" width="49%" alt="Ссылки на подписки"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/profiles.night.webp"><img src="./docs/assets/screenshots/ru/profiles.png" width="49%" alt="Профили"></picture>
</p>

### От профиля к узлу

Сделайте профиль `Atlas` активным. В разделе «Узлы» выберите `Singapore 01` в группе с ручным выбором. Если подключение всё ещё идёт через другой узел, проверьте порядок применения правил.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/select.night.webp"><img src="./docs/assets/guide/ru/select.day.webp" width="100%" alt="Активация Atlas и выбор Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/nodes.night.webp"><img src="./docs/assets/screenshots/ru/nodes.png" width="49%" alt="Узлы"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/rules.night.webp"><img src="./docs/assets/screenshots/ru/rules.png" width="49%" alt="Правила"></picture>
</p>

При переходе с другого клиента сохраните исходные профили и подписки. После проверки импортированного профиля закройте прежний клиент и повторно проверьте порт, системный прокси и состояние TUN. Одновременный перехват трафика двумя клиентами может привести к конфликту.

При каждом запуске Clash# показывает руководство, сводящее результаты проверок подписки, службы прозрачного прокси, восстановления при запуске и остаточных настроек прокси. Руководство отключается в разделе **Настройки › Запуск**.

Локальный смешанный порт по умолчанию — `10000`; он обслуживает HTTP и SOCKS. Программы, не использующие системный прокси, могут обращаться к `127.0.0.1:10000` напрямую. Порт изменяется в разделе **Настройки › Прокси**.

При закрытии главного окна Clash# по умолчанию сворачивается в трей и продолжает работу. Для выхода предназначен пункт «Безопасный выход» в меню трея; при выходе по умолчанию ядро останавливается, а системный прокси восстанавливается.

При включённой цветовой индикации сверьте значок с данными в подменю «Статус».

<table>
<tr>
<td align="center" valign="middle" rowspan="3" width="27%"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/tray-menu.night.webp"><img src="./docs/assets/screenshots/ru/tray-menu.png" width="174" alt="Меню в трее"></picture></td>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="Серый значок" /></td>
<td><strong>Отключено или Ожидание</strong><br>Проверьте ядро и режим. В режиме ожидания ядро работает.</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="Зелёный значок" /></td>
<td><strong>Системный прокси</strong><br>Действует системный прокси Windows. У приложений могут быть свои настройки прокси.</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="Фиолетовый значок" /></td>
<td><strong>Прозрачный прокси</strong><br>Работает TUN. Проверьте состояние на плитке прозрачного прокси.</td>
</tr>
</table>

### Страницы

| Страница | Назначение |
| :--- | :--- |
| **Управление** | Переключение режимов; плитки показывают состояние ядра, скорость, трафик, задержку, расход подписки, внешний IP и другие сведения. |
| **Прокси** | Узлы, профили (с историей версий), ссылки на подписки и правила. |
| **Триггеры** | Задачи автоматизации, проверяемые сверху вниз. |
| **Соединения** | Активные соединения с процессом, сработавшим правилом и маршрутом прокси. |
| **Статистика** | Долгосрочные итоги по профилям, узлам и времени; отсюда же открываются системные журналы. |
| **Настройки** | Язык и оформление, запуск, прокси, интеграция с Windows, сервер MCP и разрешения, уведомления, трей, функции материкового Китая и резервное копирование данных. |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/connections.night.webp"><img src="./docs/assets/screenshots/ru/connections.png" width="49%" alt="Соединения"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/about.night.webp"><img src="./docs/assets/screenshots/ru/about.png" width="49%" alt="Сведения о приложении и версии"></picture>
</p>

## Частые вопросы

<details>
<summary><b>WSL, терминал или приложение Microsoft Store не получают доступ к сети через прокси</b></summary>
<br />

Некоторые программы не используют системный прокси автоматически. Раздел **Настройки › Интеграция с Windows** позволяет отдельно проверить WSL, терминал и Microsoft Store. После изменения переменных среды заново откройте терминал. Исправление для магазина меняет только его исключение для локальных соединений.
</details>

<details>
<summary><b>При запуске сообщается о конфликте</b></summary>
<br />

Проверка конфликтов охватывает четыре случая: внешний процесс mihomo, занятый порт прокси, включённый ручной прокси Windows и другие адаптеры TUN или VPN. Диалог поясняет каждый пункт и предлагает исправление там, где его можно применить безопасно. Об адаптерах TUN и VPN только сообщается; Clash# их не отключает. Проверку можно повторить в любой момент в разделе **Настройки › Запуск**. Завершение процесса немедленно остановит внешнее ядро. Если им пользуются другие программы, сохраните работу и закройте прежний клиент обычным способом.
</details>

<details>
<summary><b>После аварийного завершения системный прокси остаётся включённым</b></summary>
<br />

При аварийном завершении Clash# процесс восстановления немедленно возвращает системный прокси, всё ещё принадлежащий Clash#. Если компьютер был выключен раньше, Clash# проверяет и удаляет остаточную настройку при следующем запуске. Кроме того, в разделе **Настройки › Интеграция с Windows** можно зарегистрировать «Восстановление прокси при входе», чтобы та же очистка выполнялась при входе в Windows, не дожидаясь запуска Clash#.
</details>

<details>
<summary><b>Прозрачный прокси не запускается с моей подпиской</b></summary>
<br />

Служба прозрачного прокси запускает ядро со своими файлами GeoData и фиксированным набором безопасных параметров, поэтому никогда не берёт из профиля адреса загрузки, дополнительные порты прослушивания и учётные данные. Безвредный адрес загрузки GeoData (`geox-url`) Clash# исключает автоматически, а если профиль задаёт то, что служба разместить не может, например прослушиватель DNS или дополнительный порт, сообщает об этом с кодом поддержки. Удалите эту запись или отключите прозрачный прокси и используйте системный прокси.
</details>

<details>
<summary><b>Одно действие завершилось ошибкой, и все последующие тоже</b></summary>
<br />

Неудавшееся изменение прокси сохраняется и сообщается, а не выдаётся за применённое. При смене режима или переключателя прозрачного прокси оно автоматически повторяется в рамках вашего действия. Ссылка **Повторить** в уведомлении на странице **Настройки** делает то же самое, ничего больше не меняя.
</details>

<details>
<summary><b>Резервное копирование и обновления</b></summary>
<br />

В разделе **Настройки › Данные** настройки Clash# экспортируются в один файл, при необходимости вместе с конфигурацией прокси и подписками, для последующего импорта. Журналы экспортируются отдельно в виде базы данных SQLite; их импорт не поддерживается.

На странице **О программе** указаны версии приложения и ядра, сведения о сборке и результат проверки стабильной версии на GitHub Releases. Для обновления скачайте и запустите новый установщик.
</details>

## Сборка из исходного кода

Текущее состояние реализации, проверка кандидатов и план разработки описаны в [документации разработки](./docs/README.md).

Для сборки требуются Windows x64, PowerShell 7 и версия .NET SDK, указанная в [`global.json`](./global.json).

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

Сборка пакета установщика описана в [Installer/README.md](./ClashSharp/Installer/README.md) (на китайском языке).

<details>
<summary><b>Структура репозитория</b></summary>
<br />

| Путь | Содержимое |
| :--- | :--- |
| `ClashSharp/ClashSharp` | Приложение WinUI 3 |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | Модель предметной области, логика приложения, адаптеры Windows и хранилища |
| `ClashSharp/ClashSharp.MihomoService` | Служба Windows, запускающая ядро для прозрачного прокси |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | Процесс восстановления системного прокси после аварийного завершения |
| `ClashSharp/ClashSharp.Installer*` | Установщик на WPF и логика его транзакций |
| `ClashSharp/SandboxTest` | Проверки пакета в Windows Sandbox |
| `docs/` | Проектные и рабочие записи (на китайском языке) |

</details>

Соглашения о коде описаны в [CodingStyle.md](./CodingStyle.md).

## Лицензия

Ядро прокси — [mihomo](https://github.com/MetaCubeX/mihomo) от MetaCubeX, распространяется по лицензии GPL-3.0. Данные GeoIP и GeoSite предоставляются проектом [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat).

Clash# распространяется по лицензии [AGPL-3.0](./LICENSE).
