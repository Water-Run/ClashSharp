[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Резервные копии, журнал и статистика

**Настройки › Данные** экспортирует настройки Clash# в один файл, при необходимости вместе с конфигурацией прокси и подписками, и импортирует его обратно. Журналы экспортируются отдельно в виде базы данных SQLite. Статистика трафика, соединений, состояния узлов и срабатываний правил хранится локально по профилям, узлам и времени, а перед удалением показывается предварительный просмотр очистки. Исходные записи об отдельных соединениях хранятся 90 дней и затем удаляются автоматически; общий и суточный трафик, а также статистика по профилям, узлам и правилам сохраняются, пока вы не очистите их сами.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/backup.night.webp"><img src="../../assets/guide/ru/backup.day.webp" width="100%" alt="Выбор содержимого резервной копии"></picture>
</p>

Храните резервные копии в защищённом месте. Они могут содержать адреса подписок и учётные данные. До подтверждения импорта Clash# проверяет структуру файла. Если при запуске не удалось проверить рабочую конфигурацию, сделайте резервную копию перед началом работы с чистого листа. Clash# переместит исходную папку и создаст новую с настройками по умолчанию.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/statistics.night.webp"><img src="../../assets/screenshots/ru/statistics.png" width="49%" alt="Статистика"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/settings-data.night.webp"><img src="../../assets/screenshots/ru/settings-data.png" width="49%" alt="Настройки данных"></picture>
</p>

---

[Функции материкового Китая](./regions.md) · [Руководство](./README.md) · [Частые вопросы](./faq.md)

<div align="center" dir="ltr">

[English](../en/data.md) · [简体中文](../zh-Hans/data.md) · [繁體中文](../zh-Hant/data.md) · [한국어](../ko/data.md) · **Русский** · [فارسی](../fa/data.md)

</div>
