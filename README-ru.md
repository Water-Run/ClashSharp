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
> Clash# 1.0.0 проходит проверку перед выпуском. Первый выпуск будет доступен только в виде автономного установщика на странице [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases). Сборки CI предназначены для тестирования. Порядок загрузки и проверки описан в разделе [Установка](./docs/guides/ru/installer.md).

Clash# — прокси-клиент для Windows. Трафик обрабатывает [Mihomo](https://github.com/MetaCubeX/mihomo).

## Нативность для Windows

Clash# — нативное приложение Windows. Оно написано на C# с использованием .NET 10 и WinUI 3, следует дизайну Fluent и поставляется в пакете MSIX. Многие функции также спроектированы специально для Windows:

- плитки на странице «Управление», похожие на быстрые параметры Windows, с состоянием и частыми действиями;
- значок и меню в области уведомлений, а также системные уведомления Windows;
- проверка конфликтов прокси при запуске и восстановление системного прокси при выходе, сбое или выключении, чтобы после перезагрузки не пропадал доступ в интернет;
- диагностика и исправление сети для WSL, терминалов и Microsoft Store;
- прозрачный прокси (TUN), работающий как служба Windows;
- отдельная программа для установки, обновления, восстановления и удаления.

Записи ниже сделаны в Windows 11, подписка и узлы демонстрационные. Щелчок по изображению открывает соответствующий раздел руководства.

## Интерфейс

### Тема и цвет акцента

В окне используется материал Mica, элементы управления и значки взяты из WinUI 3 и Fluent. Светлая или тёмная тема по умолчанию выбирается как в Windows, но её можно закрепить в разделе **Настройки**. Темы высокой контрастности и масштабирование текста также действуют.

<p align="center">
<a href="./docs/guides/ru/appearance.md"><picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/theme.still.webp"><img src="./docs/assets/guide/ru/theme.webp" width="100%" alt="Переключение тем и возврат к теме Windows"></picture></a>
</p>

Цвет акцента берётся из системы или задаётся в палитре. Он общий для отметок выбора, переключателей и плиток.

<p align="center">
<a href="./docs/guides/ru/appearance.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/accent.night.webp"><img src="./docs/assets/guide/ru/accent.day.webp" width="100%" alt="Палитра цвета акцента"></picture></a>
</p>

Доступны восемь языков интерфейса, язык меняется сразу. Для персидского страницы, диалоги и меню в трее располагаются справа налево.

Подробнее о темах, языках и единицах см. в разделе [Оформление и языки](./docs/guides/ru/appearance.md).

### Плитки

Плитки на странице «Управление» показывают сведения, выполняют действие или служат переключателем. По умолчанию видны 12 из 74 плиток: например, текущая скорость, узел, расход подписки и состояние системного прокси. Можно добавить и другие, например режим DNS.

Плитку можно перетащить, соседние при этом по очереди освобождают место. Чтобы отменить перемещение, нажмите <kbd>Esc</kbd>, не отпуская кнопку мыши.

<p align="center">
<a href="./docs/guides/ru/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/drag.night.webp"><img src="./docs/assets/guide/ru/drag.day.webp" width="100%" alt="При переносе узла соседние плитки сдвигаются"></picture></a>
</p>

Плитка-переключатель срабатывает по щелчку. Например, после щелчка по плитке «Прозрачный прокси» она окрашивается в цвет акцента, а строка состояния под значением показывает, действует ли настройка на самом деле.

<p align="center">
<a href="./docs/guides/ru/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/toggle.night.webp"><img src="./docs/assets/guide/ru/toggle.day.webp" width="100%" alt="Смена состояния прозрачного прокси"></picture></a>
</p>

Команда «Изменить плитки» позволяет найти и отметить нужные плитки или выбрать шаблон макета. Ненужную плитку можно также открепить через контекстное меню.

<p align="center">
<a href="./docs/guides/ru/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/add.night.webp"><img src="./docs/assets/guide/ru/add.day.webp" width="100%" alt="Отметьте режим DNS в редакторе и сохраните раскладку. Плитка появится на панели."></picture></a>
</p>

Подробнее о плитках и шаблонах раскладки см. в разделе [Плитки на панели управления](./docs/guides/ru/tiles.md).

### Область уведомлений

При закрытии главного окна Clash# по умолчанию сворачивается в область уведомлений, а ядро продолжает работать. Двойной щелчок по значку возвращает окно. Чтобы завершить работу, выберите в меню «Безопасный выход».

<p align="center">
<a href="./docs/guides/ru/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/return.night.webp"><img src="./docs/assets/guide/ru/return.day.webp" width="100%" alt="Возврат окна из области уведомлений"></picture></a>
</p>

Цвет значка показывает способ перехвата: серый — отключено или ожидание, зелёный — системный прокси, фиолетовый — прозрачный прокси. Серый цвет также означает, что состояние не удалось определить.

<p align="center">
<a href="./docs/guides/ru/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/states.night.png"><img src="./docs/assets/guide/ru/states.day.png" width="100%" alt="Серый без перехвата, зелёный для системного прокси и фиолетовый для TUN"></picture></a>
</p>

Контекстное меню рисует Windows. В нём можно посмотреть состояние, сменить режим, перейти на страницу и переключить прозрачный прокси. Состав и порядок пунктов задаются в разделе **Настройки › Панель задач и трей**.

<p align="center">
<a href="./docs/guides/ru/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/popups.night.webp"><img src="./docs/assets/guide/ru/popups.day.webp" width="100%" alt="Открытие подменю статуса, режима и страниц через значок Clash# рядом с часами"></picture></a>
</p>

### Уведомления

Уведомления отправляются через Windows и подчиняются её разрешениям и настройкам фокусировки. Щелчок по уведомлению возвращает в Clash#.

<p align="center">
<a href="./docs/guides/ru/desktop.md"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/toast.night.webp"><img src="./docs/assets/screenshots/ru/toast.png" width="498" alt="Уведомление Windows от Clash#"></picture></a>
</p>

«Включить системные уведомления» — общий выключатель, а уровень определяет, о чём сообщать:

| Уровень | Содержание уведомлений |
| :--- | :--- |
| **Только критические** | Неожиданная остановка ядра, недоступность службы прозрачного прокси, неудачный перехват, проверка при запуске, требующая действий, истечение текущей подписки или исчерпание её трафика. |
| **По умолчанию** | Дополнительно: смена режима, выбор профиля и узла, неудачные импорт и обновление, сообщения триггеров, а также текущая подписка, которая истекает в течение трёх дней или израсходовала 90 % трафика. |
| **Больше** | Дополнительно: успешные импорт, обновление, экспорт и сохранение настроек. |

Подробнее о трее и уровнях уведомлений см. в разделе [Уведомления и системный трей](./docs/guides/ru/desktop.md).

## Перехват трафика

### Режимы

Режимы Clash# названы по их действию на сеть. Соответствие общепринятым названиям:

| Clash# | Общепринятое название | Поведение |
| :--- | :--- | :--- |
| **Отключено** | Выкл. | Ядро останавливается, системный прокси восстанавливается. |
| **Ожидание** | Напрямую | Ядро работает, трафик по умолчанию идёт напрямую. |
| **По правилам** | Правила | Трафик распределяется по правилам профиля. |
| **Полный перехват** | Глобальный | Весь трафик идёт через выбранный прокси. |

<p align="center">
<a href="./docs/guides/ru/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/mode.night.webp"><img src="./docs/assets/guide/ru/mode.day.webp" width="100%" alt="Смена режима с ожидания на перехват по правилам и проверка состояния ядра и прокси"></picture></a>
</p>

Перехват выполняется через прозрачный прокси или через системный прокси Windows. Прозрачный прокси — это режим TUN. Он работает в службе Windows, включён по умолчанию и охватывает также программы, не использующие системный прокси. Если служба не развёрнута, используется системный прокси.

> [!CAUTION]
> Прозрачный прокси перехватывает маршрутизацию и DNS всего компьютера. Clash# рассчитан на один компьютер с одним интерактивным пользователем и не изолирует трафик между сеансами пользователей.

### Восстановление системного прокси

Если клиент, использующий системный прокси, завершился некорректно, параметры Windows продолжают указывать на локальный порт, который никто не прослушивает. Обычно это проявляется как отсутствие интернета после перезагрузки. Clash# запоминает исходные параметры перед перехватом и восстанавливает их в следующих случаях:

| Ситуация | Действие |
| :--- | :--- |
| Выход из Clash# | Ядро останавливается, системный прокси восстанавливается. |
| Сбой или принудительное завершение Clash# | Отдельный процесс восстановления сразу возвращает параметры. |
| Выключение, перезагрузка Windows или выход из системы | Параметры восстанавливаются при завершении сеанса. |
| Отключение питания и другие случаи, когда восстановить не удалось | «Восстановление прокси при входе» очищает параметры при входе в Windows без запуска Clash#. Если оно не зарегистрировано, очистка выполняется при следующем запуске Clash#. |

Восстанавливаются только значения, которые записал Clash# и которые с тех пор не изменились. Параметры прокси, изменённые за это время другой программой, сохраняются. Восстановление при выходе и выключении можно отключить параметром «Восстанавливать системный прокси при выходе».

### Проверка при запуске

Перед запуском прокси Clash# проверяет, нет ли внешнего процесса mihomo, занятого порта, ручного прокси Windows и других адаптеров TUN или VPN, и предлагает исправления там, где это безопасно. Об адаптерах TUN и VPN программа только сообщает и не отключает их.

Руководство, которое появляется после запуска, показывает состояние подписки, службы прозрачного прокси, восстановления прокси при входе и остаточных параметров прокси.

<p align="center">
<a href="./docs/guides/ru/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/guide.night.webp"><img src="./docs/assets/guide/ru/guide.day.webp" width="100%" alt="Результаты четырёх проверок при запуске"></picture></a>
</p>

### WSL, терминалы и Microsoft Store

Эти программы не используют системный прокси Windows автоматически. В разделе **Настройки › Интеграция с Windows** для каждой из них можно выполнить диагностику, применить исправление и сбросить его:

<p align="center">
<a href="./docs/guides/ru/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/bridge.night.webp"><img src="./docs/assets/guide/ru/bridge.day.webp" width="100%" alt="Исправления сетевых параметров Windows"></picture></a>
</p>

| Объект | Исправление | Примечания |
| :--- | :--- | :--- |
| **Терминалы** | Задаёт `HTTP_PROXY`, `HTTPS_PROXY`, `ALL_PROXY` и `NO_PROXY` для текущего пользователя. | Имеющиеся исключения `NO_PROXY` сохраняются. Чтобы изменения вступили в силу, откройте терминал заново. |
| **WSL** | Задаёт те же переменные и передаёт их в WSL через `WSLENV`. | Поддерживаются WSL 1 и WSL 2 с зеркальным режимом сети. При обнаружении NAT ничего не меняется. |
| **Microsoft Store** | Добавляет исключение для петлевого адреса, чтобы магазин мог обращаться к локальному прокси. | Действует только для Microsoft Store и не затрагивает другие приложения. |

При включённом прозрачном прокси терминалам и WSL исправление не требуется.

Подробнее о системном и прозрачном прокси и о восстановлении см. в разделе [Режимы прокси и восстановление](./docs/guides/ru/network.md).

### Используемые механизмы Windows

| Механизм | Назначение |
| :--- | :--- |
| **Служба Windows** | Запускает прозрачный прокси, следит за ядром и перезапускает его ограниченное число раз. |
| **Задачи автозагрузки** | «Запускать при входе» и «Восстановление прокси при входе» регистрируются отдельно и не зависят друг от друга. |
| **Объекты заданий** | Ядро завершается вместе с процессом-владельцем и не остаётся в фоне. |
| **Защита данных (DPAPI)** | Шифрует сохранённый токен доступа MCP. |
| **Параметры буфера обмена** | Скопированная конфигурация MCP с токеном не попадает в журнал буфера обмена и облачную синхронизацию. |
| **MSIX** | Обеспечивает идентификатор приложения, ярлык в меню «Пуск» и регистрацию для пользователя. |

## Установка

Требуется Windows 11 x64 или Windows Server 2025 с возможностями рабочего стола. Предварительно устанавливать .NET не нужно.

1. После выхода официальной версии скачайте пакет со страницы [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) и [проверьте хеш и подпись](./SECURITY.md#verifying-a-download).
2. Распакуйте весь ZIP-архив в локальную папку и запустите `Setup.exe` из той учётной записи, в которой будет использоваться Clash#.
3. Выберите параметры установки и подтвердите запрос прав администратора.

<p align="center">
<a href="./docs/guides/ru/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/install.night.webp"><img src="./docs/assets/guide/ru/install.day.webp" width="100%" alt="Установка и запуск Clash#"></picture></a>
</p>

Пакет подписан самоподписанным сертификатом, поэтому при первом запуске Windows может сообщить о неизвестном издателе или показать SmartScreen. Программа установки сама добавляет нужный сертификат в хранилище «Доверенные лица», импортировать его вручную не требуется.

Повторный запуск `Setup.exe` позволяет восстановить или удалить приложение, а запуск `Setup.exe` новой версии — обновить его. Настройки и данные после обновления сохраняются.

<p align="center">
<a href="./docs/guides/ru/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/upgrade.night.webp"><img src="./docs/assets/guide/ru/upgrade.day.webp" width="100%" alt="Пробное обновление на новую сборку"></picture></a>
</p>

> [!WARNING]
> Удаляйте приложение через `Setup.exe`. При удалении только через «Параметры › Приложения» Windows остаются ресурсы уровня компьютера, в том числе служба Mihomo.

Подробнее об установке, обновлении и удалении см. в разделе [Установка, обновление и удаление](./docs/guides/ru/installer.md).

## Начало работы

Для работы Clash# нужна подписка Clash.

1. Добавьте подписку в разделе **Прокси › Ссылки**.
2. В разделе **Прокси › Профили** выберите импортированный профиль и нажмите «Сделать активным».
3. Выберите узел в разделе **Прокси › Узлы**. Предварительно можно проверить задержку.
4. На странице **Управление** выберите режим **По правилам**.

<p align="center">
<a href="./docs/guides/ru/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ru/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ru/select.night.webp"><img src="./docs/assets/guide/ru/select.day.webp" width="100%" alt="Активация Atlas и выбор Singapore 01"></picture></a>
</p>

Локальный смешанный порт по умолчанию — `10000`, он обслуживает HTTP и SOCKS. Изменить его можно в разделе **Настройки › Прокси**.

Подробнее о подписках, группах стратегий и автоматическом обновлении см. в разделе [Подписки, профили и узлы](./docs/guides/ru/subscriptions.md).

## Другие функции

| | |
| :--- | :--- |
| **[Триггеры](./docs/guides/ru/triggers.md)** | Выполняют действия, например смену режима или отправку уведомления, при выполнении условий по трафику, времени или числу соединений. |
| **[Сервер MCP](./docs/guides/ru/agent.md)** | Позволяет локальным агентам читать состояние, выполнять диагностику и управлять прокси. По умолчанию выключен, принимает подключения только по петлевому адресу, каждое разрешение выдаётся отдельно. |
| **[Резервные копии, журналы и статистика](./docs/guides/ru/data.md)** | Импорт и экспорт настроек и подписок, статистика трафика по профилям, узлам и времени. |
| **[Функции материкового Китая](./docs/guides/ru/regions.md)** | Настраивают отображение названий и флагов регионов. Действуют только в интерфейсе, не меняют профили и не влияют на доступ к сети. |

Подробнее о каждой функции см. в [руководстве](./docs/guides/ru/README.md). О частых проблемах см. [Частые вопросы](./docs/guides/ru/faq.md). Подробнее о сборке см. в разделе [Сборка из исходного кода](./docs/guides/ru/build.md).

## Лицензия

Ядро прокси — [mihomo](https://github.com/MetaCubeX/mihomo) от MetaCubeX, распространяется по лицензии GPL-3.0. Данные GeoIP и ASN взяты из [DB-IP Lite](https://db-ip.com/db/lite.php) по лицензии [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Для GeoSite используется [v2fly/domain-list-community](https://github.com/v2fly/domain-list-community) по лицензии MIT.

Clash# распространяется по лицензии [AGPL-3.0](./LICENSE).
