[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Плитки на панели управления

На странице «Управление» по умолчанию отображаются 12 из 74 доступных плиток. Среди показателей — состояние ядра, текущая скорость и суммарный трафик, узел, задержка, активные подключения, расход трафика по подписке и дата её окончания.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/wall.night.webp"><img src="../../assets/guide/ru/wall.day.webp" width="100%" alt="12 плиток исходной раскладки"></picture>
</p>

Графики скорости показывают последние 60 замеров. Разместите рядом плитку трафика за сеанс, чтобы сопоставить текущую скорость с объёмом данных с момента запуска. Расход по подписке берётся из сведений о квоте на сервере.

Плитка с **показателем** открывает подробности. С помощью **действий** можно проверить подключение, узнать внешний IP-адрес или открыть настройки. **Переключатель** сразу меняет состояние функции.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/types.night.webp"><img src="../../assets/guide/ru/types.day.webp" width="100%" alt="Показатели, действия и переключатели"></picture>
</p>

## Как переместить плитку

Перетащите узел вправо через плитки задержки и активных подключений. Соседние плитки по очереди освободят место. Отпустите кнопку мыши, чтобы закрепить плитку, или нажмите <kbd>Esc</kbd> до отпускания, чтобы отменить перенос.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/drag.night.webp"><img src="../../assets/guide/ru/drag.day.webp" width="100%" alt="При переносе узла соседние плитки сдвигаются"></picture>
</p>

## Как добавить плитку

Откройте **Изменить плитки**, найдите `DNS`, отметьте режим DNS и нажмите **Сохранить** внизу. Прокрутите панель вниз. В последней строке появится тринадцатая плитка.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/add.night.webp"><img src="../../assets/guide/ru/add.day.webp" width="100%" alt="Отметьте режим DNS в редакторе и сохраните раскладку. Плитка появится на панели."></picture>
</p>

## Подробности и проверка подключения

Щёлкните по расходу трафика подписки, чтобы увидеть объём переданных данных, лимит и остаток. Отсюда можно перейти к ссылкам. Из плиток скорости и трафика за сеанс можно перейти к статистике, из активных подключений — к подключениям, а из режима DNS — к профилям.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/detail.night.webp"><img src="../../assets/guide/ru/detail.day.webp" width="100%" alt="Переход к ссылкам из сведений о расходе трафика"></picture>
</p>

Проверка подключения обращается к сайтам по текущему сетевому маршруту. В примере выбраны Microsoft, GitHub и Baidu. Все три сайта ответили HTTP 200, на плитке видно 3/3. Щёлкните по отдельному результату, чтобы повторить проверку.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/action.night.webp"><img src="../../assets/guide/ru/action.day.webp" width="100%" alt="Все три сайта ответили HTTP 200 при проверке подключения"></picture>
</p>

## Переключатели на панели

Плитка системного прокси показывает состояние настройки Windows. На соседней плитке можно включить или выключить прозрачный прокси. Под основным значением видно, успело ли изменение вступить в силу.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/toggle.night.webp"><img src="../../assets/guide/ru/toggle.day.webp" width="100%" alt="Смена состояния прозрачного прокси"></picture>
</p>

Здесь рядом с показанием системного прокси расположены восемь переключателей. При переключении сбора данных о подключениях и маскировки URL меняются надпись и фон. Синий цвет в примере взят из настроек Windows.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/checks.night.webp"><img src="../../assets/guide/ru/checks.day.webp" width="100%" alt="Переключение сбора данных и маскировки URL"></picture>
</p>

## Как открепить плитку

Щёлкните правой кнопкой по задержке и выберите **Открепить от панели**. Соседние плитки займут свободное место. Изменится только раскладка. Вернуть плитку можно в редакторе. При работе пальцем или пером проведите по экрану для прокрутки или нажмите и удерживайте для вызова меню.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/unpin.night.webp"><img src="../../assets/guide/ru/unpin.day.webp" width="100%" alt="Открепление плитки задержки через меню"></picture>
</p>

## Правка плиток и макета

«Изменить плитки» открывает нативный список всех плиток с поиском и счётчиком. Начните с «Шаблон макета»: «По умолчанию», «Расширенный», «Минимум», «Технический», «Общий» или «Все плитки». Затем отметьте нужные плитки, воспользуйтесь «Показать все» и «Скрыть все» или вернитесь к началу командой «Вернуть рекомендуемый макет». «Сохранить как шаблон» сохраняет ваш макет, «Удалить выбранный шаблон» удаляет её, а «Восстановить шаблоны по умолчанию» возвращает встроенные. Раскладки и шаблоны входят в настройки, которые можно экспортировать и импортировать.

Выберите шаблон **Технический** и сохраните изменения. На панели появится 21 плитка. Прокрутите страницу, чтобы увидеть остальные.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/preset.night.webp"><img src="../../assets/guide/ru/preset.day.webp" width="100%" alt="Применение технического шаблона из 21 плитки"></picture>
</p>

Шесть встроенных шаблонов:

| Шаблон | Плитки | Назначение |
| :--- | :--- | :--- |
| **По умолчанию** | 12 | Текущий трафик, узел, подписка и состояние перехвата. |
| **Расширенный** | 24 | Дополнительно общий трафик, внешний IP, состояние ядра, число узлов и правил. |
| **Минимум** | 6 | Узел, задержка, профиль, скорость отправки и загрузки, расход подписки. |
| **Технический** | 21 | Ядро, служба, адрес прокси и шесть плиток DNS. Удобен для поиска неисправностей. |
| **Общий** | 12 | Состояние соединения, общий трафик, подписка и обновления приложения. |
| **Все плитки** | 74 | Показано всё. |

Можно сохранить до 16 шаблонов с именами длиной от 1 до 40 символов.

Чтобы добавить одну плитку к исходному набору, найдите `DNS` и отметьте режим DNS. Счётчик изменится с 12 на 13. Команда **Сохранить как шаблон** позволяет дать набору имя, в примере это `Work`. Чтобы применить выбор на панели, нажмите **Сохранить** внизу редактора.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ru/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/filter.night.webp"><img src="../../assets/guide/ru/filter.day.webp" width="100%" alt="Поиск режима DNS и ввод имени шаблона"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/tiles-editor.night.webp"><img src="../../assets/screenshots/ru/tiles-editor.png" width="49%" alt="Редактор плиток"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/tiles-technical.night.webp"><img src="../../assets/screenshots/ru/tiles-technical.png" width="49%" alt="Технический шаблон"></picture>
</p>

<details>
<summary>Показать все 74 плитки</summary>

Общий вид собран из последовательных снимков при прокрутке. Скорость, память и трафик показаны на момент съёмки каждой части.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ru/grid.night.webp"><img src="../../assets/guide/ru/grid.day.webp" width="100%" alt="Все плитки, включая скорость, подключения, подписку, DNS, уведомления и настройки системы"></picture>
</p>

</details>

Подробнее об учёте трафика и соединений см. в разделе [Резервные копии, журнал и статистика](./data.md).

Подробнее о режимах и прозрачном прокси см. в разделе [Режимы прокси и восстановление](./network.md).

---

[Подписки, профили и узлы](./subscriptions.md) · [Руководство](./README.md) · [Уведомления и системный трей](./desktop.md)

<div align="center" dir="ltr">

[English](../en/tiles.md) · [简体中文](../zh-Hans/tiles.md) · [繁體中文](../zh-Hant/tiles.md) · [한국어](../ko/tiles.md) · **Русский** · [فارسی](../fa/tiles.md)

</div>
