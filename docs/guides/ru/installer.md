[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Установка, обновление и удаление

**Системные требования:** Windows 11 x64 или Windows Server 2025 с возможностями рабочего стола.

После выпуска архив для Windows x64, файл `SHA256SUMS.txt` и описание версии будут доступны на странице [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases).

## Проверка пакета перед запуском

1. Скачайте `ClashSharp-1.0.0-win-x64.zip` и `SHA256SUMS.txt` из одного выпуска. [Проверьте хеш и подпись](../../../SECURITY.md#verifying-a-download).
2. Распакуйте весь архив в локальную папку, сохранив относительное расположение `Setup.exe`, `payload` и остальных файлов. Запустите `Setup.exe` из своей учётной записи. Отдельно устанавливать .NET не требуется.
3. Выберите параметры установки и подтвердите запрос прав администратора. Если сертификат Clash# отсутствует, установщик добавит его в хранилище Windows «Доверенные лица» (Trusted People).

Используется долгосрочный самоподписанный сертификат. При первом запуске Windows может указать неизвестного издателя или показать предупреждение SmartScreen. Если подписи нет, хеш не совпадает или издателя невозможно подтвердить, остановите установку. Добавлять сертификат в доверенные корневые центры вручную не требуется.

## Установка и первый запуск

`Setup.exe` устанавливает приложение для текущего пользователя Windows. Для изменения общесистемных компонентов запрашиваются права администратора. Поддерживается восемь языков. До начала операции язык можно изменить в правом верхнем углу.

Запустите установщик из полностью распакованной папки. Проверьте параметры, выполните установку и запустите Clash# из окна завершения. В записи использованы подписанные тестовые сборки в изолированной среде. Часть ожидания пропущена. В конце записи язык приложения переключён на русский. При первом запуске он зависит от выбранных при установке настроек.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/entry.night.webp"><img src="../../assets/guide/ru/entry.day.webp" width="49%" alt="Параметры установки на рабочем столе Windows"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/finished.night.webp"><img src="../../assets/guide/ru/finished.day.webp" width="49%" alt="Запуск приложения после установки"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/install.night.webp"><img src="../../assets/guide/ru/install.day.webp" width="100%" alt="Установка и запуск Clash#"></picture>
</p>

<details>
<summary>Показать окна целиком</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/installer.night.webp"><img src="../../assets/screenshots/ru/installer.png" width="100%" alt="Первая установка"></picture>
</p>

## Что делает установщик

| Компонент | Расположение и область действия |
| :--- | :--- |
| **Приложение Clash#** | Пакет MSIX, который устанавливается для текущей учётной записи и управляется Windows. |
| **Служба Mihomo** | Устанавливается для всего компьютера и нужна прозрачному прокси. От неё можно отказаться в параметрах установки, тогда перехват возможен только через системный прокси. |
| **Сертификат пакета** | Добавляется в хранилище «Доверенные лица». В доверенные корневые центры сертификации ничего не записывается. |
| **Ярлыки и автозапуск** | Ярлык на рабочем столе, запуск при входе и восстановление прокси при входе необязательны. |

Службой одновременно может пользоваться только одна учётная запись Windows. Если Clash# устанавливала другая учётная запись, службу можно переключить на текущую в установщике. Приложение и профили прежней учётной записи сохранятся, но пользоваться службой она больше не сможет.

</details>

## Отдельный менеджер установки

Ход установки, восстановления и удаления записывается. После отключения питания или принудительного завершения откройте тот же установщик. Он сначала проверит текущее состояние, а затем предложит продолжить. До этого Clash# не запускает ядро и прозрачный прокси.

Установщик не понижает версию. Если установленная версия новее пакета, её можно только удалить или восстановить пакетом той же или более новой версии.

Сохраните распакованную папку целиком. Для восстановления или удаления закройте приложение и снова запустите `Setup.exe`. Для обновления используйте установщик новой версии. Прерванную операцию продолжайте тем же установщиком.

**Обновление** — запустите установщик из нового пакета и сверьте установленную и целевую версии. В примере показан переход между внутренними сборками с `1.0.0.0` на `1.0.0.1`.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/upgrade.night.webp"><img src="../../assets/guide/ru/upgrade.day.webp" width="100%" alt="Пробное обновление на новую сборку"></picture>
</p>

**Восстановление** — завершите работу Clash# и снова откройте установщик текущей версии. Выберите восстановление. После завершения приложение можно запустить из того же окна.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/repair.night.webp"><img src="../../assets/guide/ru/repair.day.webp" width="100%" alt="Восстановление текущей версии"></picture>
</p>

**Перед удалением** экспортируйте нужные данные в разделе **Настройки › Данные** и завершите работу через меню в области уведомлений. По умолчанию удаляются только добавленные установщиком сертификаты, которые больше не используются. Если отключить этот параметр, Windows продолжит доверять оставленным сертификатам. При повторной установке они будут считаться уже существовавшими.

Также отмените исправления для WSL, терминала и Microsoft Store, если применяли их в разделе **Настройки › Интеграция с Windows**. Если установщик не может убедиться, что они отменены, он прекращает удаление, чтобы не оставить переменные среды, указывающие на уже не существующий прокси.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/maintenance.night.webp"><img src="../../assets/screenshots/ru/maintenance.png" width="100%" alt="Обслуживание и удаление сертификатов"></picture>
</p>

В примере очистку сертификата сначала отключают, затем возвращают исходную настройку и удаляют программу. Убираются только добавленные установщиком сертификаты, которые больше не используются.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/remove.night.webp"><img src="../../assets/guide/ru/remove.day.webp" width="100%" alt="Отключение и повторное включение очистки сертификата перед удалением"></picture>
</p>

> [!WARNING]
> Удаление следует выполнять через `Setup.exe`. При удалении только через «Параметры › Приложения» Windows ресурсы уровня компьютера, в том числе служба Mihomo, остаются.

Подробнее о проверке источника загрузки и отпечатка сертификата см. в [сведениях о безопасности](../../../SECURITY.md#verifying-a-download) (на английском языке).

Подробнее о добавлении подписки после первого запуска см. в разделе [Подписки, профили и узлы](./subscriptions.md).

---

[Руководство](./README.md) · [Подписки, профили и узлы](./subscriptions.md)

<div align="center" dir="ltr">

[English](../en/installer.md) · [简体中文](../zh-Hans/installer.md) · [繁體中文](../zh-Hant/installer.md) · [한국어](../ko/installer.md) · **Русский** · [فارسی](../fa/installer.md)

</div>
