[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Режимы прокси и восстановление

## Режимы

Режимы Clash# названы по их действию на сеть:

| Clash# | Общепринятое название | Поведение |
| :--- | :--- | :--- |
| **Отключено** | Выкл. | Ядро останавливается, системный прокси восстанавливается. |
| **Ожидание** | Напрямую | Ядро работает, трафик по умолчанию идёт напрямую. |
| **По правилам** | Правила | Трафик распределяется по правилам профиля. |
| **Полный перехват** | Глобальный | Весь трафик идёт через выбранный прокси. |

Прозрачный прокси (TUN) управляется параметром «Прозрачный прокси» в разделе **Настройки › Прокси** и по умолчанию включён. Если он включён и служба Mihomo доступна, перехват выполняется через TUN и распространяется также на программы, не использующие системный прокси. Если служба Mihomo не развёрнута, перехват выполняется через системный прокси Windows.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/mode.night.webp"><img src="../../assets/guide/ru/mode.day.webp" width="100%" alt="Смена режима с ожидания на перехват по правилам и проверка состояния ядра и прокси"></picture>
</p>

> [!CAUTION]
> Прозрачный прокси перехватывает маршрутизацию и DNS всего компьютера. Clash# рассчитан на один компьютер с одним интерактивным пользователем и не изолирует трафик между пользовательскими сеансами.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/settings-proxy.night.webp"><img src="../../assets/screenshots/ru/settings-proxy.png" width="100%" alt="Настройки прокси"></picture>
</p>

## Восстановление, о котором не нужно думать

| Ситуация | Что делает Clash# |
| :--- | :--- |
| Вы выходите из приложения | Останавливает ядро и восстанавливает системный прокси, принадлежащий Clash# (настраивается). |
| Приложение аварийно завершается | Процесс восстановления немедленно возвращает системный прокси. |
| Windows выключается раньше | Оставшаяся настройка обнаруживается и удаляется при следующем запуске или при входе, если зарегистрирована очистка при запуске. |
| Ядро неожиданно останавливается | Вы получаете уведомление, а служба перезапускает ядро в пределах бюджета попыток. |
| Перехват не удаётся проверить | Неудавшееся изменение сохраняется и сообщается, а не выдаётся за применённое; следующее действие устраняет проблему. |

## Проверки при запуске и нативные исправления

Перед запуском режима прокси Clash# проверяет наличие внешнего процесса mihomo, занятого порта, ручного прокси Windows и других адаптеров TUN или VPN и предлагает исправления для того, что можно обработать безопасно. Раздел **Настройки › Интеграция с Windows** отдельно диагностирует WSL, терминалы и приложения Microsoft Store, которые не используют системный прокси, и применяет или откатывает исправление для каждого из них.

Проверка при запуске показывает состояние подписки, службы, восстановления при входе и остаточных настроек прокси. Если сеть недоступна только для отдельных типов приложений, откройте раздел интеграции с Windows и проверьте соответствующий пункт.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/guide.night.webp"><img src="../../assets/guide/ru/guide.day.webp" width="100%" alt="Результаты четырёх проверок при запуске"></picture>
</p>

При исправлении настроек терминала сохраняются исключения из `NO_PROXY`. Значение `*` обходит прокси для всех адресов. После изменений заново откройте терминал. Локальный прокси для WSL поддерживается в WSL 1 и в зеркальном режиме сети. При NAT и неизвестном режиме параметры моста сохраняются без изменений.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/bridge.night.webp"><img src="../../assets/guide/ru/bridge.day.webp" width="100%" alt="Исправления сетевых параметров Windows"></picture>
</p>

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/settings-startup.night.webp"><img src="../../assets/screenshots/ru/settings-startup.png" width="100%" alt="Настройки запуска"></picture>
</p>

</details>

[Частые вопросы](./faq.md)

---

[Уведомления и системный трей](./desktop.md) · [Руководство](./README.md) · [Оформление и языки](./appearance.md)

<div align="center" dir="ltr">

[English](../en/network.md) · [简体中文](../zh-Hans/network.md) · [繁體中文](../zh-Hant/network.md) · [한국어](../ko/network.md) · **Русский** · [فارسی](../fa/network.md)

</div>
