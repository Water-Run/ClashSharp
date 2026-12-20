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
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](#نصب)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · [简体中文](./README-zh.md) · [繁體中文](./README-zh-Hant.md) · [한국어](./README-ko.md) · [Русский](./README-ru.md) · **فارسی**

[کاشی‌ها](#کاشی‌ها) · [ناحیهٔ اعلان](#ناحیهٔ-اعلان) · [مدیر نصب مستقل](#مدیر-نصب-مستقل) · [نصب](#نصب) · [شروع کار](#شروع-کار)

<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/home.night.webp"><img src="./docs/assets/guide/fa/home.day.webp" width="100%" alt="پنجرهٔ کنترل اصلی در مرکز میزکار ویندوز ۱۱"></picture>

</div>

> [!IMPORTANT]
> ‏Clash#&lrm; 1.0.0 در مرحلهٔ آزمون پیش از انتشار است و هنوز نسخهٔ رسمی ندارد. خروجی‌های CI برای آزمون‌اند. روش دریافت و بررسی بسته در بخش [نصب](#نصب) آمده است.

‏Clash#&lrm; برای مسیریابی ترافیک از [Mihomo](https://github.com/MetaCubeX/mihomo) استفاده می‌کند. این برنامه با C#، ‏.NET 10 و WinUI 3 ساخته شده و به صورت بستهٔ MSIX همراه با نصب‌کنندهٔ اختصاصی برای نصب، تعمیر، ارتقا و حذف ارائه می‌شود.

تصویرها در محیط ایزولهٔ Windows 11 Sandbox با سرور اشتراک محلی، گره‌های نمونه و ترافیک آزمایشی گرفته شده‌اند. به‌جز مقایسهٔ پوسته‌ها، رنگ‌بندی تصویرها از ترجیح مرورگر پیروی می‌کند. با فعال بودن گزینهٔ کاهش حرکت، تصویری ثابت از هر پویانمایی نمایش داده می‌شود.

## چرا Clash#&lrm;

| | |
| :--- | :--- |
| **تجربه بومی ویندوز** | برنامه از کنترل‌های WinUI 3، اعلان‌های Windows، منوی ناحیهٔ اعلان و تنظیمات پروکسی سیستم استفاده می‌کند. [بیشتر](#تجربه-بومی-ویندوز) |
| **یکپارچگی با Windows در یک گام** | نصب‌کننده گواهی بسته و در صورت انتخاب، سرویس Mihomo را تنظیم می‌کند. تنظیمات پروکسی هنگام خروج، پس از توقف غیرمنتظره یا در شروع بعدی بازیابی می‌شوند. [بیشتر](#یکپارچگی-با-windows-در-یک-گام) |
| **آمادهٔ Agent** | سرور محلی MCP به Agent اجازه می‌دهد وضعیت واقعی را بخواند و، فقط با اجازهٔ شما، تغییر دهد. هر مجوز یک کلید جداگانه است. [بیشتر](#agent-با-رضایت-شما-mcp) |
| **مدیر نصب مستقل** | ‏`Setup.exe` نصب، تعمیر، به‌روزرسانی و حذف را انجام می‌دهد. عملیات نیمه‌تمام از مرحلهٔ ثبت‌شده ادامه می‌یابد. [بیشتر](#مدیر-نصب-مستقل) |
| **خودکارسازی که خودش را توضیح می‌دهد** | محرک‌ها با برقراری همهٔ شرط‌ها کنش‌ها را به ترتیب اجرا می‌کنند. [بیشتر](#محرک‌ها) |
| **قابلیت‌های چین قاره‌ای** | قراردادهای نمایشی اختیاری برای نام مناطق، پرچم‌ها و متن که فقط بر رابط اعمال می‌شوند. [بیشتر](#قابلیت‌های-چین-قاره‌ای) |
| **داده‌های قابل انتقال** | صادرکردن و واردکردن تنظیمات، پیکربندی‌ها و اشتراک‌ها؛ صادرکردن گزارش‌ها؛ نگهداری آمار بلندمدت. [بیشتر](#داده‌های-قابل-انتقال) |

## تجربه بومی ویندوز

ترافیک لحظه‌ای را روی کاشی‌های صفحهٔ اصلی ببینید، اعلان‌های ویندوز را دنبال کنید و حالت پروکسی را از سینی سیستم تغییر دهید.

### کاشی‌ها

در «کنترل اصلی» به‌طور پیش‌فرض ۱۲ کاشی از ۷۴ کاشی قابل انتخاب نمایش داده می‌شود. وضعیت هسته، سرعت انتقال، ترافیک کل، گره فعلی، تأخیر، اتصال‌های فعال، مصرف و تاریخ انقضای اشتراک از جمله اطلاعات این بخش است.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/wall.night.webp"><img src="./docs/assets/guide/fa/wall.day.webp" width="100%" alt="۱۲ کاشی پیش‌فرض"></picture>
</p>

نمودار سرعت، ۶۰ نمونهٔ آخر را نشان می‌دهد. کاشی ترافیک این نشست را کنار آن بگذارید تا سرعت لحظه‌ای و حجم انتقال از زمان اجرا را با هم ببینید. مصرف اشتراک از اطلاعات سهمیه‌ای که سرور می‌فرستد به دست می‌آید.

کاشی **اطلاعات** جزئیات را نشان می‌دهد. با کاشی **عملیات** می‌توان اتصال را آزمود، نشانی IP عمومی را دید یا تنظیمات را باز کرد. **کلید** وضعیت قابلیت را مستقیم تغییر می‌دهد.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/types.night.webp"><img src="./docs/assets/guide/fa/types.day.webp" width="100%" alt="مقایسهٔ کاشی اطلاعات، عملیات و کلید"></picture>
</p>

#### جابه‌جایی کاشی

کاشی گره را بگیرید و از روی کاشی‌های تأخیر و اتصال‌های فعال بکشید. آن‌ها به‌ترتیب جا باز می‌کنند. دکمهٔ ماوس را رها کنید تا جای کاشی ثبت شود. پیش از رها کردن، با <kbd>Esc</kbd> می‌توانید جابه‌جایی را لغو کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/drag.night.webp"><img src="./docs/assets/guide/fa/drag.day.webp" width="100%" alt="جابه‌جایی کاشی گره و کنار رفتن دو کاشی دیگر"></picture>
</p>

#### جزئیات و آزمون اتصال

با کلیک روی کاشی مصرف اشتراک، مقدار مصرف، کل سهمیه و مانده را می‌بینید و از همان‌جا به پیوندها می‌روید. از کاشی سرعت و ترافیک نشست می‌توان به آمار رفت، از اتصال‌های فعال به صفحهٔ اتصال‌ها و از حالت DNS به پیکربندی‌ها.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/detail.night.webp"><img src="./docs/assets/guide/fa/detail.day.webp" width="792" alt="رفتن به پیوندها از جزئیات مصرف اشتراک"></picture>
</p>

آزمون اتصال هر مقصد را از مسیر کنونی شبکه بررسی می‌کند. اینترنت در این محیط قطع است و هر سه مقصد دور از دسترس‌اند. برای تکرار آزمون روی نتیجه کلیک کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/action.night.webp"><img src="./docs/assets/guide/fa/action.day.webp" width="792" alt="آزمون سه مقصد در محیط بدون اینترنت"></picture>
</p>

#### روشن و خاموش کردن قابلیت‌ها

کاشی پروکسی سیستم وضعیت فعلی ویندوز را نشان می‌دهد. روی کاشی پروکسی شفاف می‌توانید آن را روشن یا خاموش کنید. پس از تغییر، سطر زیر مقدار اصلی وضعیت واقعی اجرا را نشان می‌دهد.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/toggle.night.webp"><img src="./docs/assets/guide/fa/toggle.day.webp" width="100%" alt="تغییر پروکسی شفاف و بررسی وضعیت اجرا"></picture>
</p>

اینجا وضعیت پروکسی سیستم و هشت کلید در سه ردیف چیده شده‌اند. با تغییر جداگانهٔ نمونه‌برداری اتصال‌ها و پوشاندن نشانی‌ها، متن و پس‌زمینهٔ کاشی تغییر می‌کند. رنگ آبی همان رنگ تأکیدی ویندوز است.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/checks.night.webp"><img src="./docs/assets/guide/fa/checks.day.webp" width="100%" alt="تغییر کلیدهای نمونه‌برداری و پوشاندن نشانی‌ها"></picture>
</p>

#### برداشتن کاشی

روی تأخیر راست‌کلیک و **برداشتن از داشبورد** را انتخاب کنید. کاشی‌های بعدی جایش را پر می‌کنند. فقط چیدمان عوض می‌شود و می‌توانید کاشی را در ویرایشگر دوباره انتخاب کنید. با لمس یا قلم برای پیمایش بکشید و برای باز کردن منو فشار دهید و نگه دارید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/unpin.night.webp"><img src="./docs/assets/guide/fa/unpin.day.webp" width="100%" alt="برداشتن کاشی تأخیر از منو"></picture>
</p>

### ویرایش کاشی‌ها و چیدمان

«ویرایش کاشی‌ها» فهرستی بومی از همهٔ کاشی‌ها با جست‌وجو و شمارندهٔ زنده باز می‌کند. از «الگوی چیدمان» شروع کنید: «پیش‌فرض»، «گسترده»، «ساده»، «فنی»، «عمومی» یا «همهٔ کاشی‌ها». سپس کاشی‌های دلخواه را علامت بزنید، با «نمایش همه» و «پنهان کردن همه» یکجا تغییر دهید یا با «بازیابی چیدمان پیشنهادی» به آغاز برگردید. «ذخیره به‌عنوان الگو» چیدمان شما را نگه می‌دارد، «حذف الگوی انتخاب‌شده» آن را پاک می‌کند و «بازگردانی الگوهای پیش‌فرض» الگوهای داخلی را برمی‌گرداند. چیدمان‌ها و الگوها جزو تنظیماتی‌اند که می‌توان صادر و وارد کرد.

الگوی **فنی** را انتخاب و ذخیره کنید. حالا ۲۱ کاشی روی داشبورد قرار دارد. برای دیدن بقیه به پایین بروید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/preset.night.webp"><img src="./docs/assets/guide/fa/preset.day.webp" width="100%" alt="اعمال الگوی فنی با ۲۱ کاشی"></picture>
</p>

برای افزودن یک کاشی به چیدمان پیش‌فرض، `DNS` را جست‌وجو و حالت DNS را انتخاب کنید. شمارنده از ۱۲ به ۱۳ می‌رسد. با **ذخیره به‌عنوان الگو** نامی مانند `Work` به این مجموعه بدهید. برای اعمال آن روی داشبورد، **ذخیره** را در پایین ویرایشگر بزنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/filter.night.webp"><img src="./docs/assets/guide/fa/filter.day.webp" width="720" alt="جست‌وجوی حالت DNS و نام‌گذاری الگو"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/tiles-editor.night.webp"><img src="./docs/assets/screenshots/fa/tiles-editor.png" width="49%" alt="ویرایشگر کاشی‌ها"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/tiles-technical.night.webp"><img src="./docs/assets/screenshots/fa/tiles-technical.png" width="49%" alt="چیدمان فنی"></picture>
</p>

<details>
<summary>نمایش هر ۷۴ کاشی</summary>

این نما از کنار هم گذاشتن بخش‌های پیاپی صفحه هنگام پیمایش ساخته شده است. سرعت، حافظه و ترافیک هر بخش به لحظهٔ ثبت همان بخش مربوط است.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/grid.night.webp"><img src="./docs/assets/guide/fa/grid.day.webp" width="100%" alt="همهٔ کاشی‌ها از جمله سرعت، اتصال‌ها، اشتراک، DNS، اعلان‌ها و تنظیمات سیستم"></picture>
</p>

</details>

### اعلان‌ها

اعلان‌ها از طریق Windows فرستاده می‌شوند. نمایش آن‌ها در گوشهٔ صفحه و مرکز اعلان‌ها تابع تنظیمات سیستم است.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/toast.night.webp"><img src="./docs/assets/screenshots/fa/toast.png" width="356" alt="اعلان Windows از Clash#&lrm;"></picture>
</p>

‏Clash#&lrm; می‌گوید چه چیزی تغییر کرده، به کدام شیء مربوط بوده و گام بعدی چیست، و در بقیهٔ موارد ساکت می‌ماند. «فعال‌سازی اعلان‌های سیستم» کلید اصلی است و سطح، میزان اعلان‌ها را تعیین می‌کند:

| سطح | دربارهٔ چه چیزهایی اعلان می‌گیرید |
| :--- | :--- |
| **فقط بحرانی** | توقف غیرمنتظرهٔ هسته، در دسترس نبودن سرویس پروکسی شفاف، ناتوانی در اعمال یا تأیید تصاحب، بررسی راه‌اندازی که نیاز به اقدام دارد، و منقضی شدن اشتراک فعال یا تمام شدن حجم آن. |
| **پیش‌فرض** | موارد بالا، به‌علاوهٔ تغییر حالت و پروکسی شفاف، انتخاب پیکربندی و گره، شکست واردکردن یا به‌روزرسانی، پایان مهلت آزمون‌ها، پیام‌های محرک‌ها، و اشتراک فعالی که ظرف سه روز منقضی می‌شود یا ۹۰٪ حجمش مصرف شده است. |
| **بیشتر** | همهٔ موارد بالا، به‌علاوهٔ واردکردن، به‌روزرسانی، صادرکردن و ذخیرهٔ موفق تنظیمات. |

یادآوری اشتراک در هر مرحله فقط یک بار ارسال می‌شود و پس از تمدید یا بازنشانی حجم دوباره آغاز می‌شود. اعلان شکست همان دلیل و کد پشتیبانی‌ای را دارد که صفحه نشان می‌دهد؛ بنابراین برای دانستن علت لازم نیست پنجره را باز کنید. بررسی‌های غیرفعال، کنش‌های لغوشده و نمونه‌برداری هرگز اعلان نمی‌دهند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/notify.night.webp"><img src="./docs/assets/guide/fa/notify.day.webp" width="100%" alt="انتخاب سطح و نمایش محتوای اعلان"></picture>
</p>

<details>
<summary>نمایش پنجره‌های کامل</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/settings-notifications.night.webp"><img src="./docs/assets/screenshots/fa/settings-notifications.png" width="100%" alt="تنظیمات اعلان‌ها"></picture>
</p>

</details>

### ناحیهٔ اعلان

روی نماد برنامه در ناحیهٔ اعلان راست‌کلیک کنید تا وضعیت را ببینید، حالت را تغییر دهید، صفحه‌ای باز کنید یا از برنامه خارج شوید. در فارسی زیرمنوها به سمت چپ باز می‌شوند.

در **تنظیمات › سینی نوار وظیفه** نشانگر رنگی وضعیت را روشن کنید تا نحوهٔ هدایت ترافیک از رنگ نماد مشخص شود.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/states.night.png"><img src="./docs/assets/guide/fa/states.day.png" width="100%" alt="خاکستری در حالت غیرفعال، سبز برای پروکسی سیستم و بنفش برای TUN"></picture>
</p>

هنگام کار TUN رنگ بنفش اولویت دارد. اگر وضعیت فعلی مشخص نباشد نیز نماد خاکستری می‌شود. زیرمنوی «وضعیت» حالت و ترافیک را نشان می‌دهد.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/popups.night.webp"><img src="./docs/assets/guide/fa/popups.day.webp" width="594" alt="زیرمنوهای وضعیت و حالت و صفحه‌ها"></picture>
</p>

از منوی «حالت» مسیر را عوض کنید یا از منوی صفحه‌ها به بخش دلخواه بروید. فرمان‌های پرکاربرد را می‌توان بالای منو گذاشت.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/traysettings.night.webp"><img src="./docs/assets/guide/fa/traysettings.day.webp" width="765" alt="ویرایش موارد منو و ترتیب آن‌ها"></picture>
</p>

با بستن پنجره، هسته به‌طور پیش‌فرض به کار ادامه می‌دهد. نمادهای پنهان نوار وظیفه را باز کنید و روی نماد برنامه دوبار کلیک کنید تا پنجره برگردد. برای پایان کار **خروج ایمن** را انتخاب کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/return.night.webp"><img src="./docs/assets/guide/fa/return.day.webp" width="100%" alt="بستن پنجره و بازگرداندن آن از ناحیهٔ اعلان"></picture>
</p>

### پوسته و رنگ تأکیدی

از تنظیمات ویندوز پیروی کنید یا برای برنامه پوستهٔ روشن یا تیره برگزینید. می‌توانید رنگ تأکیدی سیستم را نگه دارید یا رنگ دلخواهتان را در انتخابگر رنگ تعیین کنید. نشانه‌های انتخاب و کلیدها همین رنگ را می‌گیرند.

<p align="center">
<img src="./docs/assets/screenshots/fa/master.png" alt="کنترل اصلی Clash# در پوستهٔ روشن" width="49%" />&nbsp;<img src="./docs/assets/screenshots/fa/master-dark.png" alt="کنترل اصلی Clash# در پوستهٔ تیره" width="49%" />
</p>

<p align="center">
<picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/theme.still.webp"><img src="./docs/assets/guide/fa/theme.webp" width="100%" alt="تغییر پوسته و بازگشت به تنظیم سیستم"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/accent.night.webp"><img src="./docs/assets/guide/fa/accent.day.webp" width="738" alt="انتخاب رنگ تأکیدی دلخواه"></picture>
</p>

### سازوکارهای Windows، همان‌طور که طراحی شده‌اند

| سازوکار Windows | کاری که Clash#&lrm; با آن می‌کند |
| :--- | :--- |
| **طراحی و جنس‌های Fluent** | کنترل‌های بومی WinUI 3 و نمادهای Fluent. از پوستهٔ روشن یا تیرهٔ سیستم، رنگ تأکیدی سیستم، پوسته‌های با کنتراست بالا و مقیاس متن پیروی می‌کند. |
| **اعلان‌ها** | اعلان‌های واقعی Windows با یک کلید اصلی و سه سطح، با بازگشت به برنامه با کلیک. مجوزها و تنظیمات تمرکز خود Windows همیشه مقدم‌اند. |
| **ناحیهٔ اعلان** | نماد سینی که رنگش وضعیت فعلی را نشان می‌دهد، با منویی برای کارهای رایج. |
| **راه‌اندازی** | اجرا هنگام ورود از ثبت راه‌اندازی خود Windows استفاده می‌کند. پاک‌سازی جداگانهٔ هنگام ورود می‌تواند بدون انتظار برای برنامه، پروکسی را بازگرداند. |
| **سرویس‌ها** | پروکسی شفاف در یک سرویس Windows اجرا می‌شود که مدیر کنترل سرویس آن را مدیریت می‌کند، با نظارت و راه‌اندازی مجدد خودکار هسته. |
| **حفاظت از اعتبارنامه‌ها** | توکن Agent و اعتبارنامه‌های کنترل‌کننده با حفاظت از داده در Windows محافظت می‌شوند. |
| **طول عمر فرایندها** | فرایندهای فرزند در یک شیء کار (job object) زندگی می‌کنند؛ پس برنامهٔ متوقف‌شده هرگز هسته‌ای را پشت سر نمی‌گذارد. |
| **تنظیمات پروکسی Windows** | پروکسی سیستم را تصاحب می‌کند و دقیقاً همان چیزی را که جایگزین کرده بود برمی‌گرداند. |
| **بسته‌بندی MSIX** | شناسهٔ برنامه، ثبت برای کاربر فعلی و ورودی منوی Start را فراهم می‌کند. |
| **زبان‌ها** | هشت زبان رابط که بی‌درنگ عوض می‌شوند، از جمله فارسی با چینش راست‌به‌چپ. |

### هشت زبان

زبان رابط بی‌درنگ عوض می‌شود و چند متن که Windows فراهم می‌کند، مانند نام رنگ‌ها، در اجرای بعدی تغییر می‌کنند. برای فارسی صفحه‌ها، پنجره‌های گفت‌وگو و منوی سینی راست‌به‌چپ می‌شوند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hans/master-dark.png"><img src="./docs/assets/screenshots/zh-Hans/master.png" width="24%" alt="简体中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hant/master-dark.png"><img src="./docs/assets/screenshots/zh-Hant/master.png" width="24%" alt="繁體中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/en/master-dark.png"><img src="./docs/assets/screenshots/en/master.png" width="24%" alt="English"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ru/master-dark.png"><img src="./docs/assets/screenshots/ru/master.png" width="24%" alt="Русский"></picture><br>
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fr/master.night.webp"><img src="./docs/assets/screenshots/fr/master.png" width="24%" alt="Français"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/de/master.night.webp"><img src="./docs/assets/screenshots/de/master.png" width="24%" alt="Deutsch"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/fa/master-dark.png"><img src="./docs/assets/screenshots/fa/master.png" width="24%" alt="فارسی"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ko/master-dark.png"><img src="./docs/assets/screenshots/ko/master.png" width="24%" alt="한국어"></picture>
</p>

## یکپارچگی با Windows در یک گام

### حالت‌ها

‏Clash#&lrm; هر حالت را بر اساس اثر آن بر شبکه نام‌گذاری می‌کند:

| Clash#&lrm; | نام رایج | رفتار |
| :--- | :--- | :--- |
| **غیرفعال** | خاموش | هسته متوقف و پروکسی سیستم بازگردانده می‌شود. |
| **آماده‌به‌کار** | مستقیم | هسته در حال اجراست و ترافیک به‌طور پیش‌فرض مستقیم می‌رود. |
| **تصاحب بر اساس قانون** | قانون | ترافیک طبق قوانین پیکربندی مسیریابی می‌شود. |
| **تصاحب کامل** | سراسری | همهٔ ترافیک از پروکسی انتخاب‌شده عبور می‌کند. |

پروکسی شفاف (TUN) با گزینهٔ «پروکسی شفاف» در **تنظیمات › پروکسی** کنترل می‌شود و به‌طور پیش‌فرض روشن است. در صورت روشن بودن و در دسترس بودن سرویس Mihomo، تصاحب از طریق TUN انجام می‌شود و برنامه‌هایی را که پروکسی سیستم را نمی‌خوانند نیز در بر می‌گیرد. در صورت مستقر نبودن سرویس Mihomo، تصاحب از طریق پروکسی سیستم Windows انجام می‌شود.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/mode.night.webp"><img src="./docs/assets/guide/fa/mode.day.webp" width="846" alt="بررسی هسته و پروکسی سیستم پس از تغییر از آماده‌به‌کار به تصاحب بر اساس قانون"></picture>
</p>

> [!CAUTION]
> پروکسی شفاف مسیریابی و DNS کل رایانه را تصاحب می‌کند. Clash#&lrm; برای یک رایانه با یک کاربر تعاملی طراحی شده و ترافیک نشست‌های کاربری مختلف را از یکدیگر جدا نمی‌کند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/settings-proxy.night.webp"><img src="./docs/assets/screenshots/fa/settings-proxy.png" width="100%" alt="تنظیمات پروکسی"></picture>
</p>

### بازیابی‌ای که لازم نیست به آن فکر کنید

| وضعیت | کاری که Clash#&lrm; می‌کند |
| :--- | :--- |
| از برنامه خارج می‌شوید | هسته را متوقف و پروکسی سیستمی را که متعلق به Clash#&lrm; است بازمی‌گرداند (قابل تنظیم). |
| برنامه از کار می‌افتد | فرایند بازیابی بی‌درنگ پروکسی سیستم را بازمی‌گرداند. |
| Windows زودتر خاموش می‌شود | تنظیم باقی‌مانده در راه‌اندازی بعدی، یا اگر پاک‌سازی راه‌اندازی ثبت شده باشد هنگام ورود، شناسایی و پاک می‌شود. |
| هسته به‌طور غیرمنتظره متوقف می‌شود | به شما اعلان داده می‌شود و سرویس در چارچوب یک سقف تلاش، هسته را دوباره راه‌اندازی می‌کند. |
| تصاحب قابل تأیید نیست | تغییر ناموفق به‌جای آنکه اعمال‌شده فرض شود نگه داشته و گزارش می‌شود؛ کنش بعدی شما آن را حل می‌کند. |

### بررسی‌های راه‌اندازی و اصلاح بومی

پیش از شروع حالت پروکسی، Clash#&lrm; وجود فرایند خارجی mihomo، درگاه اشغال‌شده، پروکسی دستی Windows و دیگر آداپتورهای TUN یا VPN را بررسی می‌کند و برای مواردی که به‌طور ایمن قابل رسیدگی‌اند اصلاح پیشنهاد می‌دهد. **تنظیمات › یکپارچگی با Windows** برای WSL، ترمینال‌ها و برنامه‌های Microsoft Store که پروکسی سیستم را نمی‌خوانند جداگانه عیب‌یابی می‌کند و برای هر کدام اصلاح را اعمال یا بازمی‌گرداند.

ابتدا وضعیت اشتراک، سرویس، بازیابی هنگام ورود و تنظیمات باقی‌ماندهٔ پروکسی را در گزارش راه‌اندازی ببینید. اگر تنها یک دسته از برنامه‌ها مشکل اتصال دارند، در بخش یکپارچگی ویندوز گزینهٔ مربوط به آن‌ها را بررسی کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/guide.night.webp"><img src="./docs/assets/guide/fa/guide.day.webp" width="49%" alt="نتیجهٔ چهار بررسی هنگام راه‌اندازی"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/bridge.night.webp"><img src="./docs/assets/guide/fa/bridge.day.webp" width="49%" alt="گزینه‌های تعمیر شبکه در ویندوز"></picture>
</p>

اصلاح تنظیمات ترمینال استثناهای فعلی `NO_PROXY` را حفظ می‌کند. مقدار `*` همهٔ نشانی‌ها را از پروکسی مستثنا می‌کند. پس از تغییرات، ترمینال را دوباره باز کنید. اتصال به پروکسی محلی در WSL 1 و حالت شبکهٔ آینه‌ای پشتیبانی می‌شود. در حالت NAT یا وقتی حالت شبکه تشخیص داده نشود، تنظیمات پل دست‌نخورده می‌ماند.

<details>
<summary>نمایش پنجره‌های کامل</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/settings-startup.night.webp"><img src="./docs/assets/screenshots/fa/settings-startup.png" width="100%" alt="تنظیمات راه‌اندازی"></picture>
</p>

</details>

## Agent با رضایت شما (MCP)

سرور محلی MCP یک Agent را به وضعیت واقعی، تنظیمات، پیکربندی‌ها، عیب‌یابی و تاریخچهٔ نگهداری‌شده وصل می‌کند. به‌طور پیش‌فرض خاموش است و فقط روی loopback گوش می‌دهد (`http://127.0.0.1:20000/mcp`). هر مجوز یک کلید جداگانه است، کنترل پروکسی مجوز مستقل می‌خواهد و Agent نمی‌تواند مجوزهای خودش را تغییر دهد.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/mcp.night.webp"><img src="./docs/assets/guide/fa/mcp.day.webp" width="100%" alt="مجوزهای مستقل سرور MCP"></picture>
</p>

1. در **تنظیمات › سرور MCP** سرور را فعال و مجوزهای موردنظر را انتخاب کنید. فقط خواندن وضعیت از قبل انتخاب شده است.
2. **اعمال تغییرات** را بزنید و مطمئن شوید وضعیت واقعی **در حال اجرا** است.
3. با **کپی پیکربندی** نشانی و سرآیند احراز هویت را به کارخواهی با پشتیبانی Streamable HTTP بدهید. این رونوشت از تاریخچهٔ کلیپ‌بورد Windows و همگام‌سازی ابری مستثنا می‌شود.

<details>
<summary>نمایش پنجره‌های کامل</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/settings-mcp.night.webp"><img src="./docs/assets/screenshots/fa/settings-mcp.png" width="100%" alt="تنظیمات سرور MCP"></picture>
</p>

</details>

برای ترکیب مجوزها و رفع اشکال، [راهنمای اتصال و مجوزها (انگلیسی)](./docs/guides/native-agent.md) را ببینید.

## مدیر نصب مستقل

‏`Setup.exe` برنامه را برای حساب فعلی Windows نصب می‌کند و برای تغییر اجزای سراسری سیستم از مدیر اجازه می‌گیرد. نصب‌کننده هشت زبان دارد. پیش از آغاز عملیات، زبان را از بالای پنجره انتخاب کنید.

نصب‌کننده را از پوشهٔ کاملاً استخراج‌شده باز کنید. گزینه‌ها را بررسی کنید و پس از نصب، برنامه را از پنجرهٔ پایان کار اجرا کنید. تصویرها با بسته‌های آزمایشی امضاشده در محیط ایزوله گرفته شده‌اند. بخشی از زمان انتظار حذف شده است. زبان اجرای نخست به تنظیمات انتخاب‌شده هنگام نصب بستگی دارد. نمای پایانی پس از تغییر زبان برنامه به فارسی ضبط شده است.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/entry.night.webp"><img src="./docs/assets/guide/fa/entry.day.webp" width="49%" alt="گزینه‌های نصب در میزکار ویندوز"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/finished.night.webp"><img src="./docs/assets/guide/fa/finished.day.webp" width="49%" alt="گزینهٔ اجرای برنامه پس از نصب"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/install.night.webp"><img src="./docs/assets/guide/fa/install.day.webp" width="100%" alt="نصب و اجرای برنامه"></picture>
</p>

پوشهٔ استخراج‌شده را کامل نگه دارید. برای تعمیر یا حذف، از برنامه خارج شوید و `Setup.exe` را دوباره اجرا کنید. برای به‌روزرسانی، نصب‌کنندهٔ نسخهٔ جدید را اجرا کنید. اگر عملیات متوقف شد، آن را با همان نصب‌کننده ادامه دهید.

**به‌روزرسانی** — نصب‌کنندهٔ پوشهٔ جدید را باز و نسخهٔ فعلی و مقصد را بررسی کنید. نمونه، به‌روزرسانی بین دو ساخت داخلی از `1.0.0.0` به `1.0.0.1` را نشان می‌دهد.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/upgrade.night.webp"><img src="./docs/assets/guide/fa/upgrade.day.webp" width="747" alt="شبیه‌سازی ارتقا با نسخهٔ آزمایشی جدید"></picture>
</p>

**تعمیر** — از برنامه خارج شوید و نصب‌کنندهٔ نسخهٔ فعلی را دوباره باز کنید. تعمیر را انتخاب کنید. پس از پایان می‌توانید برنامه را از همان پنجره اجرا کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/repair.night.webp"><img src="./docs/assets/guide/fa/repair.day.webp" width="747" alt="تعمیر با بستهٔ نسخهٔ فعلی"></picture>
</p>

<details>
<summary>نمایش پنجره‌های کامل</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/installer.night.webp"><img src="./docs/assets/screenshots/fa/installer.png" width="738" alt="نصب اولیه"></picture>
</p>

</details>

## محرک‌ها

یک محرک فهرستی مرتب از کنش‌ها را وقتی همهٔ شرط‌هایش برقرار شد اجرا می‌کند. شرط‌ها شامل ورود به برنامه، شروع پروکسی، اعلان‌های سطح انتخاب‌شده، ترافیک در یک بازهٔ زمانی، ترافیک اجرای جاری، سرعت، تعداد اتصال‌های فعال، مدت اجرا و زمان سیستم‌اند. کنش‌ها شامل تغییر حالت، قطع اتصال‌ها، روشن و خاموش کردن پروکسی شفاف، نمونه‌برداری از اتصال‌ها یا اجرا هنگام ورود، ارسال اعلان و خروج‌اند. هر محرک نشان می‌دهد آخرین بار کِی اجرا شده است.

برای یادآوری مصرف، ترافیک نشست جاری را به‌عنوان شرط انتخاب کنید، آستانه را تعیین کنید و فرستادن اعلان را به کنش‌ها بیفزایید. اگر تنها کنش همین باشد، حالت پروکسی تغییر نمی‌کند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/trigger.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/trigger.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/trigger.night.webp"><img src="./docs/assets/guide/fa/trigger.day.webp" width="100%" alt="انتخاب شرط محرک"></picture>
</p>

<details>
<summary>نمایش پنجره‌های کامل</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/triggers.night.webp"><img src="./docs/assets/screenshots/fa/triggers.png" width="100%" alt="محرک‌ها"></picture>
</p>

</details>

## قابلیت‌های چین قاره‌ای

قراردادهای نمایشی اختیاری برای کسانی که Clash#&lrm; را در چین قاره‌ای به کار می‌برند، در **تنظیمات › قابلیت‌های چین قاره‌ای**. این قابلیت‌ها فقط آنچه رابط نشان می‌دهد را تغییر می‌دهند: پیکربندی‌ها، گزارش‌ها، جست‌وجو، متن رونوشت‌شده و داده‌های صادرشده هرگز تغییر نمی‌کنند و هیچ‌یک از این‌ها دسترسی به شبکه را مسدود نمی‌کند.

«پالایه بررسی داخلی» دامنهٔ این قراردادها را تعیین می‌کند و هر گزینه گزینه‌های پیش از خود را هم در بر دارد:

| گزینه | آنچه رابط نشان می‌دهد |
| :--- | :--- |
| **فقط جایگزینی پرچم** | تایوان با پرچم جمهوری خلق چین نمایش داده می‌شود؛ هنگ‌کنگ و ماکائو پرچم منطقهٔ خود را نگه می‌دارند. |
| **فقط جایگزینی پرچم و تکمیل متن** | نام مناطق نیز از همان قرارداد پیروی می‌کند، برای مثال «چین هنگ‌کنگ»، «چین ماکائو» و «چین تایوان». |
| **جایگزینی پرچم، تکمیل متن و پالایش کلیدواژه** | فهرستی کوتاه از واژه‌های حساس چینی نیز در متن نمایش‌داده‌شده پوشانده می‌شود. |

پیش‌فرض جایگزینی پرچم و تکمیل متن است و گزینهٔ **غیرفعال** همه را خاموش می‌کند. کلید جداگانهٔ «پوشاندن URLهای علامت‌خورده در متن نمایش‌داده‌شده» نشانی‌های فهرست درون‌ساخت را هم می‌پوشاند و به‌طور پیش‌فرض خاموش است.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/region.night.webp"><img src="./docs/assets/guide/fa/region.day.webp" width="100%" alt="نمایش نام و پرچم منطقه‌ها"></picture>
</p>

<details>
<summary>نمایش پنجره‌های کامل</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/settings-china.night.webp"><img src="./docs/assets/screenshots/fa/settings-china.png" width="100%" alt="تنظیمات قابلیت‌های چین قاره‌ای"></picture>
</p>

</details>

## داده‌های قابل انتقال

**تنظیمات › داده** تنظیمات Clash#&lrm; را در یک پرونده صادر می‌کند، به‌دلخواه همراه با پیکربندی پروکسی و اشتراک‌ها، و دوباره وارد می‌کند. گزارش‌ها جداگانه به‌صورت پایگاه‌دادهٔ SQLite صادر می‌شوند. آمار ترافیک، اتصال‌ها، سلامت گره‌ها و برخورد قوانین به تفکیک پیکربندی، گره و زمان به‌صورت محلی نگهداری می‌شود و پیش از هر حذف، پیش‌نمایش پاک‌سازی نشان داده می‌شود. سوابق خام هر اتصال ۹۰ روز نگه داشته و سپس به‌طور خودکار حذف می‌شوند؛ ترافیک کل و روزانه و آمار هر پیکربندی، گره و قانون تا زمانی که خودتان پاکشان نکنید باقی می‌مانند.

نسخهٔ پشتیبان را در جای امن نگه دارید، چون ممکن است نشانی اشتراک و اطلاعات ورود را در بر داشته باشد. پیش از درخواست تأیید ورود داده‌ها، ساختار پرونده بررسی می‌شود. اگر هنگام راه‌اندازی امکان تأیید پیکربندی اجرایی وجود نداشت، پیش از انتخاب شروع دوباره از داده‌ها نسخهٔ پشتیبان بگیرید. پوشهٔ اصلی جداگانه نگهداری می‌شود و پوشه‌ای تازه با تنظیمات پیش‌فرض ساخته می‌شود.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/backup.night.webp"><img src="./docs/assets/guide/fa/backup.day.webp" width="756" alt="انتخاب محتوای نسخهٔ پشتیبان"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/statistics.night.webp"><img src="./docs/assets/screenshots/fa/statistics.png" width="49%" alt="آمار"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/settings-data.night.webp"><img src="./docs/assets/screenshots/fa/settings-data.png" width="49%" alt="تنظیمات داده"></picture>
</p>

## نصب

**پیش‌نیازهای سیستم:** ‏Windows 11 x64، یا Windows Server 2025 همراه با Desktop Experience.

پس از انتشار، بایگانی Windows x64، فایل `SHA256SUMS.txt` و یادداشت‌های هر نسخه در [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) در دسترس خواهند بود.

1. ‏`ClashSharp-1.0.0-win-x64.zip` و `SHA256SUMS.txt` را از همان نسخه دریافت کنید و [هش و امضا را بررسی کنید](./SECURITY.md#verifying-a-download).
2. تمام فایل ZIP را در یک پوشهٔ محلی استخراج کنید. `Setup.exe`، پوشهٔ `payload` و بقیهٔ فایل‌ها را کنار هم نگه دارید. با حساب کاربری مورد نظر `Setup.exe` را اجرا کنید. نیازی به نصب جداگانهٔ ‎.NET نیست.
3. گزینه‌های نصب را انتخاب کنید و درخواست دسترسی مدیر را تأیید کنید. اگر گواهی Clash#&lrm; از قبل نصب نباشد، نصب‌کننده آن را به مخزن Trusted People در Windows می‌افزاید.

گواهی امضای بسته بلندمدت و خودامضاست. ممکن است Windows در اجرای نخست ناشر را ناشناخته اعلام کند یا هشدار SmartScreen نشان دهد. اگر امضا وجود ندارد، هش متفاوت است یا هویت ناشر تأیید نمی‌شود، نصب را متوقف کنید. افزودن دستی گواهی به مخزن ریشه‌های مورد اعتماد لازم نیست.

**پیش از حذف**، داده‌های لازم را از بخش **تنظیمات › داده‌ها** صادر کنید و از منوی ناحیهٔ اعلان از برنامه خارج شوید. نصب‌کننده به‌طور پیش‌فرض گواهی‌هایی را که خود افزوده و دیگر استفاده نمی‌شوند حذف می‌کند. با خاموش کردن این گزینه، Windows به آن‌ها اعتماد خواهد کرد و در نصب بعدی گواهی‌های موجود محسوب می‌شوند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/maintenance.night.webp"><img src="./docs/assets/screenshots/fa/maintenance.png" width="702" alt="تعمیر و گزینهٔ حذف گواهی‌ها"></picture>
</p>

در نمونه، پیش از حذف برنامه گزینهٔ پاک‌سازی گواهی را خاموش و دوباره روشن می‌کنیم. تنها گواهی‌هایی حذف می‌شوند که نصب‌کننده افزوده است و دیگر کاربردی ندارند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/remove.night.webp"><img src="./docs/assets/guide/fa/remove.day.webp" width="747" alt="خاموش و روشن کردن پاک‌سازی گواهی و حذف با تنظیم پیش‌فرض"></picture>
</p>

> [!WARNING]
> حذف باید از طریق `Setup.exe` انجام شود. حذف تنها از «Settings › Apps» در Windows، منابع سطح رایانه از جمله سرویس Mihomo را برجا می‌گذارد.

## شروع کار

اشتراک منبع دریافت پیکربندی است. گروه‌ها و قوانین را پیکربندی جاری تعیین می‌کند. انتخاب دستی گره فقط روی ترافیکی اثر می‌گذارد که از آن گروه می‌گذرد.

1. در **پروکسی‌ها › پیوندها** اشتراک را اضافه کنید. هنگام دریافت و بررسی پیکربندی، هر دو دکمهٔ افزودن غیرفعال‌اند. اگر دریافت ناموفق بود، ورود را با همان پیوند دوباره امتحان کنید.
2. در **پروکسی‌ها › پیکربندی‌ها** پیکربندی واردشده را انتخاب و به‌عنوان پیکربندی جاری تنظیم کنید.
3. در **کنترل اصلی**، حالت **تصاحب بر اساس قانون** انتخاب می‌شود.
4. در **پروکسی‌ها › گره‌ها** گره انتخاب می‌شود؛ پیش از آن می‌توان آزمون تأخیر را اجرا کرد.

### تلاش دوباره پس از خطای دریافت

سرور محلی در اولین درخواست اشتراک `Atlas` پاسخ HTTP 503 می‌دهد. پس از بازگشت سرور، در همان ردیف **تلاش دوباره برای وارد کردن** را بزنید. پس از دریافت و اعتبارسنجی، پیکربندی در بخش پیکربندی‌ها دیده می‌شود.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/import.night.webp"><img src="./docs/assets/guide/fa/import.day.webp" width="100%" alt="دریافت موفق اشتراک پس از پاسخ ۵۰۳"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/links.night.webp"><img src="./docs/assets/screenshots/fa/links.png" width="49%" alt="پیوندهای اشتراک"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/profiles.night.webp"><img src="./docs/assets/screenshots/fa/profiles.png" width="49%" alt="پیکربندی‌ها"></picture>
</p>

### از پیکربندی تا گره

پیکربندی `Atlas` را فعال کنید. در صفحهٔ گره‌ها، از گروه دارای انتخاب دستی، `Singapore 01` را برگزینید. اگر اتصال همچنان از گره دیگری می‌گذرد، ترتیب تطبیق قوانین را بررسی کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/select.night.webp"><img src="./docs/assets/guide/fa/select.day.webp" width="100%" alt="فعال کردن Atlas و انتخاب Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/nodes.night.webp"><img src="./docs/assets/screenshots/fa/nodes.png" width="49%" alt="گره‌ها"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/rules.night.webp"><img src="./docs/assets/screenshots/fa/rules.png" width="49%" alt="قوانین"></picture>
</p>

هنگام مهاجرت، نسخه‌ای از اشتراک‌ها و تنظیمات قبلی را نگه دارید. پس از بررسی پیکربندی جدید، از برنامهٔ قبلی خارج شوید و درگاه، پروکسی سیستم و وضعیت TUN را دوباره بررسی کنید. کنترل هم‌زمان ترافیک توسط دو برنامه ممکن است تداخل ایجاد کند.

‏Clash#&lrm; در هر بار راه‌اندازی راهنمایی نمایش می‌دهد که نتایج بررسی اشتراک، سرویس پروکسی شفاف، بازیابی هنگام راه‌اندازی و تنظیمات باقی‌ماندهٔ پروکسی را خلاصه می‌کند. این راهنما در **تنظیمات › راه‌اندازی** غیرفعال می‌شود.

درگاه ترکیبی محلی به‌طور پیش‌فرض `10000` است و HTTP و SOCKS را با هم پوشش می‌دهد. برنامه‌هایی که پروکسی سیستم را نمی‌خوانند می‌توانند مستقیماً از `127.0.0.1:10000` استفاده کنند. درگاه در **تنظیمات › پروکسی** تغییر می‌کند.

با بستن پنجرهٔ اصلی، Clash#&lrm; به‌طور پیش‌فرض به سینی کوچک می‌شود و به کار ادامه می‌دهد. برای خروج، گزینهٔ «خروج ایمن» در منوی سینی در نظر گرفته شده است؛ هنگام خروج، به‌طور پیش‌فرض هسته متوقف و پروکسی سیستم بازگردانده می‌شود.

وقتی نشانگر رنگی روشن است، وضعیت نماد را در زیرمنوی «وضعیت» بررسی کنید.

<table>
<tr>
<td align="center" valign="middle" rowspan="3" width="27%"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/tray-menu.night.webp"><img src="./docs/assets/screenshots/fa/tray-menu.png" width="174" alt="منوی سینی"></picture></td>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="نماد خاکستری" /></td>
<td><strong>غیرفعال یا آماده‌به‌کار</strong><br>هسته و حالت را بررسی کنید. در حالت آماده‌به‌کار هم هسته کار می‌کند.</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="نماد سبز" /></td>
<td><strong>پروکسی سیستم</strong><br>پروکسی سیستم ویندوز فعال است. برخی برنامه‌ها تنظیمات پروکسی جداگانه دارند.</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="نماد بنفش" /></td>
<td><strong>پروکسی شفاف</strong><br>‏TUN فعال است. وضعیت اجرا را روی کاشی پروکسی شفاف ببینید.</td>
</tr>
</table>

### صفحه‌ها

| صفحه | کاربرد |
| :--- | :--- |
| **کنترل اصلی** | تغییر حالت؛ کاشی‌ها وضعیت هسته، سرعت، ترافیک، تأخیر، مصرف اشتراک، IP عمومی و موارد دیگر را نشان می‌دهند. |
| **پروکسی‌ها** | گره‌ها، پیکربندی‌ها (همراه با تاریخچهٔ نسخه‌ها)، پیوندهای اشتراک و قوانین. |
| **محرک‌ها** | وظایف خودکارسازی که از بالا به پایین ارزیابی می‌شوند. |
| **اتصالات** | اتصال‌های فعال همراه با فرایند، قانون منطبق و مسیر پروکسی. |
| **آمار** | جمع‌های بلندمدت به تفکیک پیکربندی، گره و زمان؛ گزارش‌های سیستم نیز از این صفحه باز می‌شوند. |
| **تنظیمات** | زبان و ظاهر، راه‌اندازی، پروکسی، یکپارچگی با Windows، سرور MCP و مجوزها، اعلان‌ها، سینی، قابلیت‌های چین قاره‌ای و پشتیبان‌گیری از داده. |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/connections.night.webp"><img src="./docs/assets/screenshots/fa/connections.png" width="49%" alt="اتصالات"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/about.night.webp"><img src="./docs/assets/screenshots/fa/about.png" width="49%" alt="اطلاعات و نسخهٔ برنامه"></picture>
</p>

## پرسش‌های متداول

<details>
<summary><b>‏WSL، ترمینال یا برنامه‌های Microsoft Store از طریق پروکسی به شبکه دسترسی ندارند</b></summary>
<br />

بعضی برنامه‌ها به‌طور خودکار از پروکسی Windows استفاده نمی‌کنند. در **تنظیمات › یکپارچگی با Windows** می‌توان WSL، ترمینال و Microsoft Store را جداگانه بررسی کرد. پس از تغییر متغیرهای محیطی ترمینال را دوباره باز کنید. اصلاح فروشگاه فقط استثنای اتصال محلی Microsoft Store را تغییر می‌دهد.
</details>

<details>
<summary><b>هنگام راه‌اندازی تداخل گزارش می‌شود</b></summary>
<br />

بررسی تداخل چهار حالت را پوشش می‌دهد: فرایند خارجی mihomo، درگاه پروکسی اشغال‌شده، پروکسی دستی روشن Windows، و دیگر آداپتورهای TUN یا VPN. پنجرهٔ گفت‌وگو هر مورد را توضیح می‌دهد و هر جا اصلاح به‌طور ایمن ممکن باشد، آن را ارائه می‌کند. آداپتورهای TUN و VPN فقط گزارش می‌شوند؛ Clash#&lrm; آن‌ها را غیرفعال نمی‌کند. بررسی در هر زمان از **تنظیمات › راه‌اندازی** قابل تکرار است. پایان دادن به فرایند، هستهٔ دیگر را بلافاصله متوقف می‌کند. اگر برنامه‌های دیگری به آن وابسته‌اند، کارتان را ذخیره کنید و از برنامهٔ قبلی به روش معمول خارج شوید.
</details>

<details>
<summary><b>پس از خروج غیرعادی، پروکسی سیستم روشن می‌ماند</b></summary>
<br />

هنگام خروج غیرعادی Clash#&lrm;، فرایند بازیابی بی‌درنگ پروکسی سیستمی را که هنوز متعلق به Clash#&lrm; است بازمی‌گرداند. اگر رایانه پیش از آن خاموش شده باشد، Clash#&lrm; در راه‌اندازی بعدی تنظیم باقی‌مانده را بررسی و پاک می‌کند. همچنین «بازیابی پروکسی هنگام ورود» در **تنظیمات › یکپارچگی با Windows** قابل ثبت است تا همین پاک‌سازی هنگام ورود به Windows و بدون انتظار برای اجرای Clash#&lrm; انجام شود.
</details>

<details>
<summary><b>پروکسی شفاف با اشتراک من شروع نمی‌شود</b></summary>
<br />

سرویس پروکسی شفاف هسته را با پرونده‌های GeoData خودش و مجموعه‌ای ثابت از گزینه‌های ایمن اجرا می‌کند؛ بنابراین هرگز نشانی بارگیری، درگاه‌های شنود اضافی یا اعتبارنامه را از پیکربندی نمی‌گیرد. ‏Clash#&lrm; نشانی بی‌خطر بارگیری GeoData (`geox-url`) را خودکار کنار می‌گذارد و اگر پیکربندی چیزی را تنظیم کرده باشد که سرویس نمی‌تواند میزبانی کند، مثل شنوندهٔ DNS یا درگاه اضافی، آن را همراه با کد پشتیبانی اعلام می‌کند. آن مورد را حذف کنید یا پروکسی شفاف را خاموش کنید و از پروکسی سیستم استفاده کنید.
</details>

<details>
<summary><b>یک کنش ناموفق بود و همهٔ کنش‌های بعدی هم ناموفق‌اند</b></summary>
<br />

تغییر ناموفق پروکسی به‌جای آنکه اعمال‌شده فرض شود نگه داشته و گزارش می‌شود. تغییر حالت یا کلید پروکسی شفاف آن را به‌طور خودکار و در چارچوب کنش شما دوباره امتحان می‌کند. پیوند **تلاش دوباره** در اعلان صفحهٔ **تنظیمات** همان کار را بدون تغییر چیز دیگری انجام می‌دهد.
</details>

<details>
<summary><b>پشتیبان‌گیری و به‌روزرسانی</b></summary>
<br />

در **تنظیمات › داده**، تنظیمات Clash#&lrm; در یک پرونده صادر می‌شود و در صورت نیاز پیکربندی پروکسی و اشتراک‌ها را نیز در بر می‌گیرد تا بعداً وارد شود. گزارش‌ها جداگانه به‌صورت پایگاه‌دادهٔ SQLite صادر می‌شوند؛ ورود آن‌ها پشتیبانی نمی‌شود.

صفحهٔ **درباره** نسخهٔ برنامه، اطلاعات ساخت و نسخهٔ هسته را نشان می‌دهد و نسخهٔ پایدار را در GitHub Releases بررسی می‌کند. برای به‌روزرسانی، نصب‌کنندهٔ نسخهٔ جدید را دریافت و اجرا کنید.
</details>

## ساخت از کد منبع

وضعیت فعلی پیاده‌سازی، اعتبارسنجی نامزدها و برنامهٔ توسعه در [مستندات توسعه](./docs/README.md) آمده است.

ساخت به Windows x64،‏ PowerShell 7 و نسخه‌ای از .NET SDK که در [`global.json`](./global.json) مشخص شده نیاز دارد.

<div dir="ltr">

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

</div>

مراحل ساخت بستهٔ نصب در [Installer/README.md](./ClashSharp/Installer/README.md) (به زبان چینی) شرح داده شده است.

<details>
<summary><b>ساختار مخزن</b></summary>
<br />

| مسیر | محتوا |
| :--- | :--- |
| `ClashSharp/ClashSharp` | برنامهٔ WinUI 3 |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | مدل دامنه، منطق برنامه، و آداپتورهای Windows و ذخیره‌سازی |
| `ClashSharp/ClashSharp.MihomoService` | سرویس Windows که هسته را برای پروکسی شفاف اجرا می‌کند |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | فرایند بازیابی که پس از خروج غیرعادی پروکسی سیستم را بازمی‌گرداند |
| `ClashSharp/ClashSharp.Installer*` | نصب‌کنندهٔ WPF و منطق تراکنشی آن |
| `ClashSharp/SandboxTest` | آزمون‌های دود بسته در Windows Sandbox |
| `docs/` | سوابق طراحی و توسعه (به زبان چینی) |

</details>

قراردادهای کدنویسی در [CodingStyle.md](./CodingStyle.md) آمده است.

## مجوز

هستهٔ پروکسی [mihomo](https://github.com/MetaCubeX/mihomo) از MetaCubeX است که تحت مجوز GPL-3.0 منتشر می‌شود. داده‌های GeoIP و GeoSite از [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat) تأمین می‌شوند.

‏Clash#&lrm; تحت مجوز [AGPL-3.0](./LICENSE) منتشر شده است.

</div>
