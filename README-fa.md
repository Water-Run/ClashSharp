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

> [!IMPORTANT]
> ‏Clash#&lrm; 1.0.0 در مرحلهٔ آزمون پیش از انتشار است و هنوز نسخهٔ رسمی ندارد. خروجی‌های CI برای آزمون‌اند. روش دریافت و بررسی بسته در بخش [نصب](./docs/guides/fa/installer.md) آمده است.

‏Clash#&lrm; برای مسیریابی ترافیک از [Mihomo](https://github.com/MetaCubeX/mihomo) استفاده می‌کند. این برنامه با C#، ‏.NET 10 و WinUI 3 ساخته شده و به صورت بستهٔ MSIX همراه با نصب‌کنندهٔ اختصاصی برای نصب، تعمیر، ارتقا و حذف ارائه می‌شود.

نمونه‌ها از اشتراک محلی و گره‌های آزمایشی استفاده می‌کنند. با کلیک روی هر تصویر راهنمای آن را باز کنید.

## [کاشی‌های داشبورد](./docs/guides/fa/tiles.md)

کاشی گره را بکشید تا کاشی‌های کناری جا باز کنند.

<p align="center">
<a href="./docs/guides/fa/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/drag.night.webp"><img src="./docs/assets/guide/fa/drag.day.webp" width="100%" alt="جابه‌جایی کاشی گره و کنار رفتن دو کاشی دیگر"></picture></a>
</p>

حالت DNS را در ویرایشگر انتخاب و ذخیره کنید تا به داشبورد افزوده شود.

<p align="center">
<a href="./docs/guides/fa/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/add.night.webp"><img src="./docs/assets/guide/fa/add.day.webp" width="100%" alt="حالت DNS را در ویرایشگر انتخاب و ذخیره کنید تا به داشبورد افزوده شود."></picture></a>
</p>

روی آزمون اتصال کلیک کنید و پاسخ سه وب‌سایت را ببینید.

<p align="center">
<a href="./docs/guides/fa/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/action.night.webp"><img src="./docs/assets/guide/fa/action.day.webp" width="100%" alt="هر سه وب‌سایت در آزمون اتصال پاسخ HTTP 200 دادند"></picture></a>
</p>

پروکسی شفاف را روشن یا خاموش کنید و وضعیت اجرا را ببینید.

<p align="center">
<a href="./docs/guides/fa/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/toggle.night.webp"><img src="./docs/assets/guide/fa/toggle.day.webp" width="100%" alt="تغییر پروکسی شفاف و بررسی وضعیت اجرا"></picture></a>
</p>

**[هر ۷۴ کاشی، روش کار و الگوهای چیدمان](./docs/guides/fa/tiles.md)**

## [اشتراک، پیکربندی و گره‌ها](./docs/guides/fa/subscriptions.md)

اشتراک را وارد کنید، یک پیکربندی را فعال کنید و برای گروه پروکسی گره انتخاب کنید.

<p align="center">
<a href="./docs/guides/fa/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/select.night.webp"><img src="./docs/assets/guide/fa/select.day.webp" width="100%" alt="فعال کردن Atlas و انتخاب Singapore 01"></picture></a>
</p>

**[از افزودن اشتراک تا انتخاب گره](./docs/guides/fa/subscriptions.md)**

## [اعلان‌ها و سینی سیستم](./docs/guides/fa/desktop.md)

پس از بستن پنجره، از نماد کنار ساعت ویندوز وضعیت را ببینید، حالت را عوض کنید یا پنجره را دوباره باز کنید.

<p align="center">
<a href="./docs/guides/fa/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/states.night.png"><img src="./docs/assets/guide/fa/states.day.png" width="100%" alt="خاکستری در حالت غیرفعال، سبز برای پروکسی سیستم و بنفش برای TUN"></picture></a>
</p>

<p align="center">
<a href="./docs/guides/fa/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/popups.night.webp"><img src="./docs/assets/guide/fa/popups.day.webp" width="100%" alt="باز کردن منوهای وضعیت، حالت و صفحه‌ها از نماد برنامه کنار ساعت ویندوز"></picture></a>
</p>

**[منوی سینی، رنگ نماد و سطح اعلان‌ها](./docs/guides/fa/desktop.md)**

## [نصب](./docs/guides/fa/installer.md)

در ویندوز ۱۱ نسخهٔ x64 فایل `Setup.exe` را از پوشهٔ استخراج‌شده اجرا کنید. پس از نصب، برنامه را از پنجرهٔ پایانی باز کنید.

<p align="center">
<a href="./docs/guides/fa/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/fa/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fa/install.night.webp"><img src="./docs/assets/guide/fa/install.day.webp" width="100%" alt="نصب و اجرای برنامه"></picture></a>
</p>

**[نصب، بررسی گواهی، به‌روزرسانی، تعمیر و حذف](./docs/guides/fa/installer.md)**

## [امکانات دیگر](./docs/guides/fa/README.md)

| | |
| :--- | :--- |
| **[حالت‌های پروکسی و بازیابی](./docs/guides/fa/network.md)** | پروکسی سیستم، TUN، تداخل‌ها، بازیابی و عیب‌یابی شبکه برای WSL، پایانه و فروشگاه مایکروسافت. |
| **[ظاهر و زبان‌ها](./docs/guides/fa/appearance.md)** | پوسته و رنگ تأکیدی ویندوز و هشت زبان رابط کاربری. |
| **[Agent با رضایت شما (MCP)](./docs/guides/fa/agent.md)** | مجوزهای جداگانه برای خواندن وضعیت، عیب‌یابی و کنترل توسط عامل محلی. |
| **[محرک‌ها](./docs/guides/fa/triggers.md)** | اجرای خودکار کارها بر اساس ترافیک، زمان یا شمار اتصال‌ها. |
| **[قابلیت‌های چین قاره‌ای](./docs/guides/fa/regions.md)** | انتخاب شیوهٔ نمایش نام منطقه‌ها، پرچم‌ها و متن. |
| **[پشتیبان‌گیری، گزارش‌ها و آمار](./docs/guides/fa/data.md)** | انتقال تنظیمات و اشتراک‌ها و بررسی مصرف، اتصال‌ها و تطبیق قوانین. |

[پرسش‌های متداول](./docs/guides/fa/faq.md) · [ساخت از کد منبع](./docs/guides/fa/build.md) · [راهنمای کاربر](./docs/guides/fa/README.md)

## مجوز

هستهٔ پروکسی [mihomo](https://github.com/MetaCubeX/mihomo) از MetaCubeX است که تحت مجوز GPL-3.0 منتشر می‌شود. داده‌های GeoIP و GeoSite از [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat) تأمین می‌شوند.

‏Clash#&lrm; تحت مجوز [AGPL-3.0](./LICENSE) منتشر شده است.

</div>
