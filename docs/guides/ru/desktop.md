[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Уведомления и системный трей

После закрытия окна значок рядом с часами Windows позволяет проверить состояние, изменить режим или вернуть окно.

## Область уведомлений

Щёлкните правой кнопкой по значку Clash# рядом с часами Windows и откройте подменю статуса, режима или страниц. Если значок скрыт, сначала нажмите стрелку вверх. Меню рисует Windows, поэтому оно может оставаться светлым на тёмном рабочем столе.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/popups.night.webp"><img src="../../assets/guide/ru/popups.day.webp" width="100%" alt="Открытие подменю статуса, режима и страниц через значок Clash# рядом с часами"></picture>
</p>

Включите цветовую индикацию в разделе **Настройки › Панель задач и трей**. Цвет значка покажет, как перехватывается трафик.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/states.night.png"><img src="../../assets/guide/ru/states.day.png" width="100%" alt="Серый без перехвата, зелёный для системного прокси и фиолетовый для TUN"></picture>
</p>

При работающем TUN приоритет имеет фиолетовый цвет. Серый также появляется, когда состояние неизвестно. В подменю «Статус» видны режим и объём трафика.

<table>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="Серый значок" /></td><td><strong>Отключено или Ожидание</strong><br>Проверьте ядро и режим. В режиме ожидания ядро работает.</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="Зелёный значок" /></td><td><strong>Системный прокси</strong><br>Действует системный прокси Windows. У приложений могут быть свои настройки прокси.</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="Фиолетовый значок" /></td><td><strong>Прозрачный прокси</strong><br>Работает TUN. Проверьте состояние на плитке прозрачного прокси.</td></tr>
</table>

В подменю «Режим» можно изменить маршрутизацию, а в «Страницах» перейти к нужному разделу. Часто используемые команды можно перенести в начало меню.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/traysettings.night.webp"><img src="../../assets/guide/ru/traysettings.day.webp" width="100%" alt="Состав и порядок пунктов меню в трее"></picture>
</p>

При закрытии окна ядро по умолчанию продолжает работать. Откройте скрытые значки на панели задач и дважды щёлкните по Clash#, чтобы вернуть окно. Для завершения работы выберите **Безопасный выход**.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/return.night.webp"><img src="../../assets/guide/ru/return.day.webp" width="100%" alt="Возврат окна из области уведомлений"></picture>
</p>

## Уведомления

Clash# отправляет уведомления через Windows. Отображение баннеров и записей в центре уведомлений зависит от системных настроек.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/toast.night.webp"><img src="../../assets/screenshots/ru/toast.png" width="498" alt="Уведомление Windows от Clash#"></picture>
</p>

Clash# сообщает, что изменилось, к какому объекту это относится и что делать дальше, а в остальное время молчит. Параметр «Включить системные уведомления» включает и выключает их все, а уровень задаёт объём:

| Уровень | О чём вы получаете уведомления |
| :--- | :--- |
| **Только критические** | Ядро неожиданно остановилось, служба прозрачного прокси стала недоступна, перехват не удалось применить или проверить, проверка при запуске требует действий, либо текущая подписка истекла или исчерпала трафик. |
| **По умолчанию** | Всё перечисленное, а также смена режима и прозрачного прокси, выбор профиля и узла, неудачные импорт и обновление, превышение времени теста, сообщения триггеров и текущая подписка, которая истекает в ближайшие три дня или израсходовала 90 % трафика. |
| **Больше** | Всё перечисленное, а также успешные импорт, обновление, экспорт и сохранение настроек. |

Напоминание о подписке приходит один раз на каждом этапе и начинается заново после продления или сброса трафика. Уведомление об ошибке содержит ту же причину и код поддержки, что и страница, поэтому узнать причину можно, не открывая окно. Пассивные проверки, отменённые действия и выборка данных никогда не вызывают уведомлений.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/notify.night.webp"><img src="../../assets/guide/ru/notify.day.webp" width="100%" alt="Выбор уровня и просмотр состава уведомлений"></picture>
</p>

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/settings-notifications.night.webp"><img src="../../assets/screenshots/ru/settings-notifications.png" width="100%" alt="Настройки уведомлений"></picture>
</p>

</details>

## Механизмы Windows — так, как они задуманы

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

---

[Плитки на панели управления](./tiles.md) · [Руководство](./README.md) · [Режимы прокси и восстановление](./network.md)

<div align="center" dir="ltr">

[English](../en/desktop.md) · [简体中文](../zh-Hans/desktop.md) · [繁體中文](../zh-Hant/desktop.md) · [한국어](../ko/desktop.md) · **Русский** · [فارسی](../fa/desktop.md)

</div>
