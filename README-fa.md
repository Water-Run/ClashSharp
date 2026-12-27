<div dir="rtl">

<div align="center" dir="ltr">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

</div>

<div align="center">

**کلاینت بومی پروکسی Mihomo برای ویندوز**

</div>

<div align="center" dir="ltr">

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](./docs/guides/fa/installer.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · [简体中文](./README-zh.md) · [繁體中文](./README-zh-Hant.md) · [한국어](./README-ko.md) · [Русский](./README-ru.md) · **فارسی**

[نصب](./docs/guides/fa/installer.md) · [شروع کار](./docs/guides/fa/subscriptions.md) · [راهنمای کاربر](./docs/guides/fa/README.md) · [پرسش‌های متداول](./docs/guides/fa/faq.md) · [ساخت از کد منبع](./docs/guides/fa/build.md)

<a href="./docs/guides/fa/README.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/home.night.webp"><img src="./docs/assets/guide/fa/home.day.webp" width="100%" alt="پنجرهٔ کنترل اصلی در مرکز میزکار ویندوز ۱۱"></picture></a>

</div>

> **مهم**
>
> ‏Clash#&lrm; 1.0.0 هنوز به‌طور رسمی منتشر نشده است. نخستین نسخهٔ رسمی فقط با نصب‌کنندهٔ مستقل در [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) عرضه خواهد شد. خروجی‌های CI فقط برای آزمون‌اند. برای دریافت و بررسی بسته، [راهنمای نصب](./docs/guides/fa/installer.md) را ببینید.

‏Clash#&lrm; کلاینت پروکسی برای ویندوز است و ترافیک را با [Mihomo](https://github.com/MetaCubeX/mihomo) پردازش می‌کند.

## بومی ویندوز

‏Clash#&lrm; یک برنامهٔ بومی ویندوز است. با C#&lrm;، ‎.NET 10 و WinUI 3 نوشته شده، از طراحی Fluent پیروی می‌کند و در قالب MSIX بسته‌بندی می‌شود. بسیاری از قابلیت‌های آن نیز ویژهٔ ویندوز طراحی شده‌اند:

- کاشی‌هایی شبیه تنظیمات سریع ویندوز در کنترل اصلی، برای نمایش وضعیت و کارهای رایج
- نماد و منو در ناحیهٔ اعلان، و اعلان‌های سیستمی ویندوز
- بررسی تداخل پروکسی هنگام راه‌اندازی، و بازگرداندن پروکسی سیستم هنگام خروج، از کار افتادن یا خاموش شدن، تا پس از روشن کردن دوبارهٔ رایانه اینترنت قطع نباشد
- عیب‌یابی و اصلاح شبکه برای WSL، ترمینال‌ها و Microsoft Store
- پروکسی شفاف (TUN) که به‌صورت سرویس ویندوز اجرا می‌شود
- نصب‌کنندهٔ جداگانه برای نصب، به‌روزرسانی، تعمیر و حذف

تصویرهای زیر در ویندوز ۱۱ ضبط شده‌اند و اشتراک و گره‌ها نمایشی‌اند. با کلیک روی هر تصویر، راهنمای مربوط باز می‌شود.

## رابط کاربری

### پوسته و رنگ تأکید

پنجره از جنس Mica استفاده می‌کند و کنترل‌ها و نمادها از WinUI 3 و Fluent هستند. حالت روشن یا تیره به‌طور پیش‌فرض از ویندوز پیروی می‌کند و می‌توان آن را در **تنظیمات** ثابت کرد. پوسته‌های با کنتراست بالا و مقیاس متن نیز اعمال می‌شوند.

<p align="center">
<a href="./docs/guides/fa/appearance.md"><picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/theme.still.webp"><img src="./docs/assets/guide/fa/theme.webp" width="100%" alt="تغییر پوسته و بازگشت به تنظیم سیستم"></picture></a>
</p>

رنگ تأکید از سیستم گرفته می‌شود یا با انتخابگر رنگ تعیین می‌شود. نشانه‌های انتخاب، کلیدها و کاشی‌ها از همین رنگ استفاده می‌کنند.

<p align="center">
<a href="./docs/guides/fa/appearance.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/accent.night.webp"><img src="./docs/assets/guide/fa/accent.day.webp" width="100%" alt="انتخاب رنگ تأکیدی دلخواه"></picture></a>
</p>

رابط کاربری هشت زبان دارد و تغییر زبان بی‌درنگ اعمال می‌شود. در زبان فارسی، صفحه‌ها، پنجره‌های گفت‌وگو و منوی سینی راست‌به‌چپ چیده می‌شوند.

برای آگاهی بیشتر دربارهٔ پوسته، زبان و واحدها، [ظاهر و زبان‌ها](./docs/guides/fa/appearance.md) را ببینید.

### کاشی‌ها

کاشی‌های کنترل اصلی سه نوع‌اند: اطلاعات، کنش و کلید. از ۷۴ کاشی، ۱۲ کاشی به‌طور پیش‌فرض نمایش داده می‌شود. سرعت لحظه‌ای، گرهٔ فعلی، مصرف اشتراک، وضعیت پروکسی سیستم و حالت DNS نمونه‌هایی از کاشی‌ها هستند.

برای جابه‌جایی، کاشی را بکشید؛ کاشی‌های کناری به‌ترتیب جا باز می‌کنند. برای لغو، پیش از رها کردن دکمهٔ ماوس <kbd>Esc</kbd> را بزنید.

<p align="center">
<a href="./docs/guides/fa/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/drag.night.webp"><img src="./docs/assets/guide/fa/drag.day.webp" width="100%" alt="جابه‌جایی کاشی گره و کنار رفتن دو کاشی دیگر"></picture></a>
</p>

کاشی‌های کلیدی با یک کلیک تغییر می‌کنند. برای نمونه، با کلیک روی «پروکسی شفاف» کاشی به رنگ تأکید درمی‌آید و وضعیت اجرا در زیر آن نشان می‌دهد که تنظیم واقعاً اعمال شده است یا نه.

<p align="center">
<a href="./docs/guides/fa/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/toggle.night.webp"><img src="./docs/assets/guide/fa/toggle.day.webp" width="100%" alt="تغییر پروکسی شفاف و بررسی وضعیت اجرا"></picture></a>
</p>

در «ویرایش کاشی‌ها» می‌توان کاشی‌ها را جست‌وجو و انتخاب کرد یا یک الگوی چیدمان برگزید. کاشی‌های غیرلازم را می‌توان با راست‌کلیک در کنترل اصلی نیز برداشت.

<p align="center">
<a href="./docs/guides/fa/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/add.night.webp"><img src="./docs/assets/guide/fa/add.day.webp" width="100%" alt="حالت DNS را در ویرایشگر انتخاب و ذخیره کنید تا به داشبورد افزوده شود."></picture></a>
</p>

برای آگاهی بیشتر دربارهٔ کاشی‌ها و الگوهای چیدمان، [کاشی‌های داشبورد](./docs/guides/fa/tiles.md) را ببینید.

### ناحیهٔ اعلان

با بستن پنجرهٔ اصلی، Clash#&lrm; به‌طور پیش‌فرض به ناحیهٔ اعلان می‌رود و هسته به کار ادامه می‌دهد. با دوبار کلیک روی نماد، پنجره برمی‌گردد. برای پایان کار، در منو «خروج ایمن» را انتخاب کنید.

<p align="center">
<a href="./docs/guides/fa/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/return.night.webp"><img src="./docs/assets/guide/fa/return.day.webp" width="100%" alt="بستن پنجره و بازگرداندن آن از ناحیهٔ اعلان"></picture></a>
</p>

رنگ نماد شیوهٔ تصاحب فعلی را نشان می‌دهد: خاکستری برای غیرفعال یا آماده‌به‌کار، سبز برای پروکسی سیستم و بنفش برای پروکسی شفاف. اگر وضعیت اجرا قابل تأیید نباشد نیز نماد خاکستری است.

<p align="center">
<a href="./docs/guides/fa/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/states.night.png"><img src="./docs/assets/guide/fa/states.day.png" width="100%" alt="خاکستری در حالت غیرفعال، سبز برای پروکسی سیستم و بنفش برای TUN"></picture></a>
</p>

منوی راست‌کلیک را ویندوز رسم می‌کند. در آن می‌توان وضعیت را دید، حالت را عوض کرد، به صفحه‌ها رفت و پروکسی شفاف را روشن یا خاموش کرد. موارد منو و ترتیب آن‌ها در **تنظیمات › سینی نوار وظیفه** تنظیم می‌شود.

<p align="center">
<a href="./docs/guides/fa/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/popups.night.webp"><img src="./docs/assets/guide/fa/popups.day.webp" width="100%" alt="باز کردن منوهای وضعیت، حالت و صفحه‌ها از نماد برنامه کنار ساعت ویندوز"></picture></a>
</p>

### اعلان‌ها

اعلان‌ها از طریق ویندوز فرستاده می‌شوند و از مجوز اعلان و تنظیمات تمرکز سیستم پیروی می‌کنند. کلیک روی اعلان، Clash#&lrm; را باز می‌کند.

<p align="center">
<a href="./docs/guides/fa/desktop.md"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/toast.night.webp"><img src="./docs/assets/screenshots/fa/toast.png" width="498" alt="اعلان Windows از Clash#&lrm;"></picture></a>
</p>

«فعال‌سازی اعلان‌های سیستم» کلید اصلی است و سطح، دامنهٔ اعلان‌ها را تعیین می‌کند:

| سطح | محتوای اعلان |
| :--- | :--- |
| **فقط بحرانی** | توقف غیرمنتظرهٔ هسته، در دسترس نبودن سرویس پروکسی شفاف، شکست تصاحب، بررسی راه‌اندازی که نیاز به اقدام دارد، و منقضی شدن اشتراک فعال یا تمام شدن حجم آن. |
| **پیش‌فرض** | به‌علاوهٔ تغییر حالت، انتخاب پیکربندی و گره، شکست واردکردن یا به‌روزرسانی، پیام‌های محرک‌ها، و اشتراک فعالی که ظرف سه روز منقضی می‌شود یا ۹۰٪ حجمش مصرف شده است. |
| **بیشتر** | به‌علاوهٔ واردکردن، به‌روزرسانی، صادرکردن و ذخیرهٔ موفق تنظیمات. |

برای آگاهی بیشتر دربارهٔ سینی و سطح اعلان‌ها، [اعلان‌ها و سینی سیستم](./docs/guides/fa/desktop.md) را ببینید.

## تصاحب شبکه

### حالت‌ها

نام هر حالت در Clash#&lrm; اثر آن بر شبکه را نشان می‌دهد. برابر آن‌ها با نام‌های رایج چنین است:

| Clash#&lrm; | نام رایج | رفتار |
| :--- | :--- | :--- |
| **غیرفعال** | خاموش | هسته متوقف و پروکسی سیستم بازگردانده می‌شود. |
| **آماده‌به‌کار** | مستقیم | هسته در حال اجراست و ترافیک به‌طور پیش‌فرض مستقیم می‌رود. |
| **تصاحب بر اساس قانون** | قانون | ترافیک طبق قوانین پیکربندی مسیریابی می‌شود. |
| **تصاحب کامل** | سراسری | همهٔ ترافیک از پروکسی انتخاب‌شده عبور می‌کند. |

<p align="center">
<a href="./docs/guides/fa/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/mode.night.webp"><img src="./docs/assets/guide/fa/mode.day.webp" width="100%" alt="بررسی هسته و پروکسی سیستم پس از تغییر از آماده‌به‌کار به تصاحب بر اساس قانون"></picture></a>
</p>

تصاحب از طریق پروکسی شفاف یا پروکسی سیستم ویندوز انجام می‌شود. پروکسی شفاف همان حالت TUN است؛ در یک سرویس ویندوز اجرا می‌شود، به‌طور پیش‌فرض روشن است و برنامه‌هایی را که پروکسی سیستم را نمی‌خوانند نیز در بر می‌گیرد. اگر سرویس مستقر نباشد، از پروکسی سیستم استفاده می‌شود.

> **احتیاط**
>
> پروکسی شفاف مسیریابی و DNS کل رایانه را تصاحب می‌کند. Clash#&lrm; برای یک رایانه با یک کاربر تعاملی طراحی شده و ترافیک نشست‌های کاربران مختلف را از یکدیگر جدا نمی‌کند.

### بازگرداندن پروکسی سیستم

اگر برنامه‌ای که از پروکسی سیستم استفاده می‌کند به‌درستی بسته نشود، تنظیمات ویندوز همچنان به درگاهی محلی اشاره می‌کند که هیچ برنامه‌ای به آن گوش نمی‌دهد. نشانهٔ معمول آن، قطع بودن اینترنت پس از روشن کردن دوبارهٔ رایانه است. Clash#&lrm; پیش از تصاحب، تنظیمات اولیه را ثبت می‌کند و در این موارد آن‌ها را بازمی‌گرداند:

| وضعیت | اقدام |
| :--- | :--- |
| خروج از Clash#&lrm; | هسته متوقف و پروکسی سیستم بازگردانده می‌شود. |
| از کار افتادن یا بسته شدن اجباری Clash#&lrm; | یک فرایند بازیابی جداگانه بی‌درنگ تنظیمات را بازمی‌گرداند. |
| خاموش شدن یا راه‌اندازی دوبارهٔ ویندوز، یا خروج از حساب | تنظیمات هنگام پایان نشست بازگردانده می‌شود. |
| قطع برق و مواردی که فرصت بازگرداندن نبوده است | «بازیابی پروکسی هنگام ورود» هنگام ورود به ویندوز و بدون اجرای Clash#&lrm; پاک‌سازی می‌کند. اگر ثبت نشده باشد، پاک‌سازی در اجرای بعدی Clash#&lrm; انجام می‌شود. |

تنها مقدارهایی بازگردانده می‌شوند که Clash#&lrm; نوشته و هنوز تغییر نکرده‌اند. تنظیماتی که برنامهٔ دیگری در این فاصله عوض کرده باشد حفظ می‌شود. بازگردانی هنگام خروج و خاموش شدن را می‌توان با «بازگردانی پروکسی سیستم هنگام خروج» غیرفعال کرد.

### بررسی راه‌اندازی

پیش از شروع پروکسی، Clash#&lrm; وجود فرایند خارجی mihomo، درگاه اشغال‌شده، پروکسی دستی ویندوز و دیگر آداپتورهای TUN یا VPN را بررسی می‌کند و برای مواردی که به‌طور ایمن قابل رسیدگی‌اند اصلاح پیشنهاد می‌دهد. آداپتورهای TUN و VPN فقط گزارش می‌شوند و غیرفعال نمی‌شوند.

راهنمایی که پس از راه‌اندازی نمایش داده می‌شود، وضعیت اشتراک، سرویس پروکسی شفاف، بازیابی پروکسی هنگام ورود و تنظیمات باقی‌ماندهٔ پروکسی را خلاصه می‌کند.

<p align="center">
<a href="./docs/guides/fa/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/guide.night.webp"><img src="./docs/assets/guide/fa/guide.day.webp" width="100%" alt="نتیجهٔ چهار بررسی هنگام راه‌اندازی"></picture></a>
</p>

### WSL، ترمینال‌ها و Microsoft Store

این برنامه‌ها به‌طور خودکار از پروکسی سیستم ویندوز استفاده نمی‌کنند. در **تنظیمات › یکپارچگی با Windows** می‌توان برای هر کدام عیب‌یابی کرد و اصلاح را اعمال یا بازنشانی کرد:

<p align="center">
<a href="./docs/guides/fa/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/bridge.night.webp"><img src="./docs/assets/guide/fa/bridge.day.webp" width="100%" alt="گزینه‌های تعمیر شبکه در ویندوز"></picture></a>
</p>

| مورد | اصلاح | توضیح |
| :--- | :--- | :--- |
| **ترمینال‌ها** | متغیرهای `HTTP_PROXY`، `HTTPS_PROXY`، `ALL_PROXY` و `NO_PROXY` را برای کاربر فعلی تنظیم می‌کند. | استثناهای موجود در `NO_PROXY` حفظ می‌شود. پس از باز کردن دوبارهٔ ترمینال اعمال می‌شود. |
| **WSL** | همان متغیرها را تنظیم می‌کند و با `WSLENV` به WSL می‌فرستد. | از WSL 1 و از WSL 2 با شبکهٔ آینه‌ای پشتیبانی می‌کند. در صورت شناسایی NAT چیزی تغییر نمی‌کند. |
| **Microsoft Store** | استثنای loopback اضافه می‌کند تا به پروکسی محلی دسترسی داشته باشد. | فقط برای Microsoft Store است و برنامه‌های دیگر را در بر نمی‌گیرد. |

وقتی پروکسی شفاف روشن است، ترمینال‌ها و WSL به اصلاح نیاز ندارند.

برای آگاهی بیشتر دربارهٔ پروکسی سیستم، پروکسی شفاف و بازیابی، [حالت‌های پروکسی و بازیابی](./docs/guides/fa/network.md) را ببینید.

### سازوکارهای ویندوز که به کار رفته‌اند

| سازوکار | کاربرد |
| :--- | :--- |
| **سرویس ویندوز** | پروکسی شفاف را اجرا و بر هسته نظارت می‌کند و آن را تا سقف معینی دوباره راه می‌اندازد. |
| **وظایف راه‌اندازی** | «اجرا هنگام ورود» و «بازیابی پروکسی هنگام ورود» جداگانه ثبت می‌شوند و به یکدیگر وابسته نیستند. |
| **اشیای کار (job object)** | هسته همراه با فرایند مالک خود پایان می‌یابد و در پس‌زمینه باقی نمی‌ماند. |
| **حفاظت از داده (DPAPI)** | توکن دسترسی MCP را رمزگذاری‌شده نگه می‌دارد. |
| **گزینه‌های کلیپ‌بورد** | پیکربندی MCP که توکن دارد، هنگام کپی در تاریخچهٔ کلیپ‌بورد و همگام‌سازی ابری ثبت نمی‌شود. |
| **MSIX** | شناسهٔ برنامه، ورودی منوی Start و ثبت برای هر کاربر را فراهم می‌کند. |

## نصب

به Windows 11 x64 یا Windows Server 2025 با Desktop Experience نیاز است. نصب قبلی ‎.NET لازم نیست.

1. پس از انتشار رسمی، بسته را از [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) دریافت کنید و [هش و امضا را بررسی کنید](./SECURITY.md#verifying-a-download).
2. تمام فایل ZIP را در یک پوشهٔ محلی استخراج کنید و `Setup.exe` را با حسابی اجرا کنید که قرار است از Clash#&lrm; استفاده کند.
3. گزینه‌های نصب را انتخاب کنید و درخواست دسترسی مدیر را تأیید کنید.

<p align="center">
<a href="./docs/guides/fa/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/install.night.webp"><img src="./docs/assets/guide/fa/install.day.webp" width="100%" alt="نصب و اجرای برنامه"></picture></a>
</p>

بسته از گواهی خودامضا استفاده می‌کند؛ بنابراین ویندوز ممکن است در نخستین اجرا ناشر را ناشناس اعلام کند یا SmartScreen را نشان دهد. نصب‌کننده گواهی لازم را به مخزن Trusted People می‌افزاید و نیازی به واردکردن دستی آن نیست.

با اجرای دوبارهٔ `Setup.exe` می‌توان برنامه را تعمیر یا حذف کرد و با اجرای `Setup.exe` نسخهٔ جدید آن را به‌روز کرد. تنظیمات و داده‌های موجود پس از به‌روزرسانی حفظ می‌شود.

<p align="center">
<a href="./docs/guides/fa/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/upgrade.night.webp"><img src="./docs/assets/guide/fa/upgrade.day.webp" width="100%" alt="شبیه‌سازی ارتقا با نسخهٔ آزمایشی جدید"></picture></a>
</p>

> **هشدار**
>
> حذف باید از طریق `Setup.exe` انجام شود. حذف تنها از «Settings › Apps» در ویندوز، منابع سطح رایانه از جمله سرویس Mihomo را برجا می‌گذارد.

برای آگاهی بیشتر دربارهٔ نصب، به‌روزرسانی و حذف، [نصب، به‌روزرسانی و حذف](./docs/guides/fa/installer.md) را ببینید.

## شروع کار

برای استفاده از Clash#&lrm; به یک اشتراک Clash نیاز دارید.

1. اشتراک را در **پروکسی‌ها › پیوندها** اضافه کنید.
2. در **پروکسی‌ها › پیکربندی‌ها** پیکربندی واردشده را انتخاب کنید و «فعال کردن» را بزنید.
3. در **پروکسی‌ها › گره‌ها** یک گره انتخاب کنید. پیش از آن می‌توانید تأخیر را بیازمایید.
4. در **کنترل اصلی** حالت **تصاحب بر اساس قانون** را انتخاب کنید.

<p align="center">
<a href="./docs/guides/fa/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/select.night.webp"><img src="./docs/assets/guide/fa/select.day.webp" width="100%" alt="فعال کردن Atlas و انتخاب Singapore 01"></picture></a>
</p>

درگاه ترکیبی محلی به‌طور پیش‌فرض `10000` است و HTTP و SOCKS را با هم پوشش می‌دهد. آن را می‌توان در **تنظیمات › پروکسی** تغییر داد.

برای آگاهی بیشتر دربارهٔ اشتراک، گروه‌های راهبرد و به‌روزرسانی خودکار، [اشتراک، پیکربندی و گره‌ها](./docs/guides/fa/subscriptions.md) را ببینید.

## قابلیت‌های دیگر

| | |
| :--- | :--- |
| **[محرک‌ها](./docs/guides/fa/triggers.md)** | با برقرار شدن شرط‌هایی مانند ترافیک، زمان یا شمار اتصال‌ها، کارهایی مانند تغییر حالت یا فرستادن اعلان را انجام می‌دهند. |
| **[سرور MCP](./docs/guides/fa/agent.md)** | به Agentهای محلی امکان می‌دهد وضعیت را بخوانند، عیب‌یابی کنند و پروکسی را کنترل کنند. به‌طور پیش‌فرض خاموش است، فقط به نشانی loopback گوش می‌دهد و هر مجوز جداگانه داده می‌شود. |
| **[پشتیبان‌گیری، گزارش‌ها و آمار](./docs/guides/fa/data.md)** | تنظیمات و اشتراک‌ها را وارد و صادر می‌کند و آمار ترافیک را به تفکیک پیکربندی، گره و زمان نشان می‌دهد. |
| **[قابلیت‌های چین قاره‌ای](./docs/guides/fa/regions.md)** | نمایش نام و پرچم مناطق را تنظیم می‌کند. فقط بر رابط کاربری اثر دارد و پیکربندی‌ها و دسترسی به شبکه را تغییر نمی‌دهد. |

برای آگاهی بیشتر دربارهٔ هر قابلیت، [راهنمای کاربر](./docs/guides/fa/README.md) و برای مشکلات رایج، [پرسش‌های متداول](./docs/guides/fa/faq.md) را ببینید. برای آگاهی بیشتر دربارهٔ ساخت برنامه، [ساخت از کد منبع](./docs/guides/fa/build.md) را ببینید.

## مجوز

هستهٔ پروکسی [mihomo](https://github.com/MetaCubeX/mihomo) از MetaCubeX است که تحت مجوز GPL-3.0 منتشر می‌شود. داده‌های GeoIP و ASN از [DB-IP Lite](https://db-ip.com/db/lite.php) با مجوز [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) و داده‌های GeoSite از [v2fly/domain-list-community](https://github.com/v2fly/domain-list-community) با مجوز MIT گرفته شده‌اند.

‏Clash#&lrm; تحت مجوز [AGPL-3.0](./LICENSE) منتشر شده است.

</div>
