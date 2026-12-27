<div dir="rtl">

[Clash#](../../../README-fa.md) · [راهنمای کاربر](./README.md)

# نصب، به‌روزرسانی و حذف

**پیش‌نیازهای سیستم:** ‏Windows 11 x64، یا Windows Server 2025 همراه با Desktop Experience.

‏Clash#&lrm; 1.0.0 فقط با نصب‌کنندهٔ مستقل عرضه می‌شود. می‌توانید از پروکسی سیستم استفاده کنید یا در صورت نیاز سرویس پروکسی شفاف (TUN) را نصب کنید. کل پوشهٔ استخراج‌شده را برای به‌روزرسانی، تعمیر یا حذف با `Setup.exe` نگه دارید.

پس از انتشار، بایگانی Windows x64، فایل `SHA256SUMS.txt` و یادداشت‌های هر نسخه در [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) در دسترس خواهند بود.

## بررسی بسته پیش از اجرا

1. ‏`ClashSharp-1.0.0-win-x64.zip` و `SHA256SUMS.txt` را از همان نسخه دریافت کنید و [هش و امضا را بررسی کنید](../../../SECURITY.md#verifying-a-download).
2. تمام فایل ZIP را در یک پوشهٔ محلی استخراج کنید. `Setup.exe`، پوشهٔ `payload` و بقیهٔ فایل‌ها را کنار هم نگه دارید. با حساب کاربری مورد نظر `Setup.exe` را اجرا کنید. نیازی به نصب جداگانهٔ ‎.NET نیست.
3. گزینه‌های نصب را انتخاب کنید و درخواست دسترسی مدیر را تأیید کنید. اگر گواهی Clash#&lrm; از قبل نصب نباشد، نصب‌کننده آن را به مخزن Trusted People در Windows می‌افزاید.

گواهی امضای بسته بلندمدت و خودامضاست. ممکن است Windows در اجرای نخست ناشر را ناشناخته اعلام کند یا هشدار SmartScreen نشان دهد. اگر امضا وجود ندارد، هش متفاوت است یا هویت ناشر تأیید نمی‌شود، نصب را متوقف کنید. افزودن دستی گواهی به مخزن ریشه‌های مورد اعتماد لازم نیست.

## نصب و اجرای نخست

‏`Setup.exe` برنامه را برای حساب فعلی Windows نصب می‌کند و برای تغییر اجزای سراسری سیستم از مدیر اجازه می‌گیرد. نصب‌کننده هشت زبان دارد. پیش از آغاز عملیات، زبان را از بالای پنجره انتخاب کنید.

نصب‌کننده را از پوشهٔ کاملاً استخراج‌شده باز کنید. گزینه‌ها را بررسی کنید و پس از نصب، برنامه را از پنجرهٔ پایان کار اجرا کنید. تصویرها با بسته‌های آزمایشی امضاشده در محیط ایزوله گرفته شده‌اند. بخشی از زمان انتظار حذف شده است. زبان اجرای نخست به تنظیمات انتخاب‌شده هنگام نصب بستگی دارد. نمای پایانی پس از تغییر زبان برنامه به فارسی ضبط شده است.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/entry.night.webp"><img src="../../assets/guide/fa/entry.day.webp" width="49%" alt="گزینه‌های نصب در میزکار ویندوز"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/finished.night.webp"><img src="../../assets/guide/fa/finished.day.webp" width="49%" alt="گزینهٔ اجرای برنامه پس از نصب"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/install.night.webp"><img src="../../assets/guide/fa/install.day.webp" width="100%" alt="نصب و اجرای برنامه"></picture>
</p>

<details>
<summary>نمایش پنجره‌های کامل</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/installer.night.webp"><img src="../../assets/screenshots/fa/installer.png" width="100%" alt="نصب اولیه"></picture>
</p>

## نصب‌کننده چه می‌کند

| جزء | محل و دامنه |
| :--- | :--- |
| **برنامهٔ Clash#&lrm;** | بستهٔ MSIX که برای حساب فعلی Windows نصب می‌شود و Windows آن را مدیریت می‌کند. |
| **سرویس Mihomo** | برای کل رایانه نصب می‌شود و پروکسی شفاف از آن استفاده می‌کند. می‌توان آن را در گزینه‌های نصب کنار گذاشت؛ در این صورت تصاحب فقط از طریق پروکسی سیستم ممکن است. |
| **گواهی بسته** | به «Trusted People» اضافه می‌شود. چیزی در مراجع صدور گواهی ریشهٔ مورد اعتماد نوشته نمی‌شود. |
| **میان‌برها و موارد راه‌اندازی** | میان‌بر میزکار، اجرا هنگام ورود و بازیابی پروکسی هنگام ورود همگی اختیاری‌اند. |

سرویس در هر زمان فقط در خدمت یک حساب Windows است. اگر حساب دیگری روی رایانه Clash#&lrm; را نصب کرده باشد، می‌توانید در نصب‌کننده سرویس را به حساب فعلی منتقل کنید. برنامه و پیکربندی حساب قبلی باقی می‌ماند، اما دیگر نمی‌تواند از این سرویس استفاده کند.

</details>

## مدیر نصب مستقل

پیشرفت نصب، تعمیر و حذف ثبت می‌شود. پس از قطع برق یا خاموش شدن اجباری، همان نصب‌کننده را دوباره باز کنید. ابتدا وضعیت فعلی را بررسی می‌کند و سپس ادامهٔ کار را پیشنهاد می‌دهد. تا آن زمان Clash#&lrm; هسته و پروکسی شفاف را اجرا نمی‌کند.

نصب‌کننده نسخه را پایین نمی‌آورد. اگر نسخهٔ نصب‌شده از بسته تازه‌تر باشد، فقط می‌توان آن را حذف کرد یا با بسته‌ای از همان نسخه یا تازه‌تر تعمیر کرد.

پوشهٔ استخراج‌شده را کامل نگه دارید. برای تعمیر یا حذف، از برنامه خارج شوید و `Setup.exe` را دوباره اجرا کنید. برای به‌روزرسانی، نصب‌کنندهٔ نسخهٔ جدید را اجرا کنید. اگر عملیات متوقف شد، آن را با همان نصب‌کننده ادامه دهید.

**به‌روزرسانی** — نصب‌کنندهٔ پوشهٔ جدید را باز و نسخهٔ فعلی و مقصد را بررسی کنید. نمونه، به‌روزرسانی بین دو ساخت داخلی از `1.0.0.0` به `1.0.0.1` را نشان می‌دهد.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/upgrade.night.webp"><img src="../../assets/guide/fa/upgrade.day.webp" width="100%" alt="شبیه‌سازی ارتقا با نسخهٔ آزمایشی جدید"></picture>
</p>

**تعمیر** — از برنامه خارج شوید و نصب‌کنندهٔ نسخهٔ فعلی را دوباره باز کنید. تعمیر را انتخاب کنید. پس از پایان می‌توانید برنامه را از همان پنجره اجرا کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/repair.night.webp"><img src="../../assets/guide/fa/repair.day.webp" width="100%" alt="تعمیر با بستهٔ نسخهٔ فعلی"></picture>
</p>

**پیش از حذف**، داده‌های لازم را از بخش **تنظیمات › داده‌ها** صادر کنید و از منوی ناحیهٔ اعلان از برنامه خارج شوید. نصب‌کننده به‌طور پیش‌فرض گواهی‌هایی را که خود افزوده و دیگر استفاده نمی‌شوند حذف می‌کند. با خاموش کردن این گزینه، Windows به آن‌ها اعتماد خواهد کرد و در نصب بعدی گواهی‌های موجود محسوب می‌شوند.

اصلاح‌های WSL، ترمینال و Microsoft Store را که در **تنظیمات › یکپارچگی با Windows** اعمال کرده‌اید نیز ابتدا لغو کنید. اگر نصب‌کننده نتواند از لغو آن‌ها مطمئن شود، حذف را متوقف می‌کند تا متغیرهای محیطی که به پروکسی ناموجود اشاره دارند باقی نمانند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/maintenance.night.webp"><img src="../../assets/screenshots/fa/maintenance.png" width="100%" alt="تعمیر و گزینهٔ حذف گواهی‌ها"></picture>
</p>

در نمونه، پیش از حذف برنامه گزینهٔ پاک‌سازی گواهی را خاموش و دوباره روشن می‌کنیم. تنها گواهی‌هایی حذف می‌شوند که نصب‌کننده افزوده است و دیگر کاربردی ندارند.

نصب‌کنندهٔ کنونی پیش از حذف، گرفتن خروجی از داده‌ها را یادآوری می‌کند. می‌توانید به عقب برگردید یا حذف را تأیید کنید. ویدیوی زیر پیش از افزودن این مرحله ضبط شده است.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/remove.night.webp"><img src="../../assets/guide/fa/remove.day.webp" width="100%" alt="خاموش و روشن کردن پاک‌سازی گواهی و حذف با تنظیم پیش‌فرض"></picture>
</p>

> **هشدار**
>
> نسخهٔ مستقل را با `Setup.exe` حذف کنید. حذف تنها از «Settings › Apps» در Windows ممکن است سرویس Mihomo را در سیستم باقی بگذارد.

اگر Windows نصب یا به‌روزرسانی را متوقف کرد، منتظر بمانید تا کارهای در حال اجرای برنامه‌ها تمام شود. همان `Setup.exe` را از پوشهٔ اصلی با همهٔ فایل‌هایش دوباره باز کنید و طبق راهنما ادامه دهید. اگر خطا تکرار شد کد تشخیص را نگه دارید. محیط‌های اجرای مشترک یا سوابق نصب را دستی حذف نکنید.

برای آگاهی بیشتر دربارهٔ بررسی منبع دریافت و اثر انگشت گواهی، [نکات امنیتی](../../../SECURITY.md#verifying-a-download) (انگلیسی) را ببینید.

برای آگاهی بیشتر دربارهٔ افزودن اشتراک پس از نخستین اجرا، [اشتراک، پیکربندی و گره‌ها](./subscriptions.md) را ببینید.

---

[راهنمای کاربر](./README.md) · [اشتراک، پیکربندی و گره‌ها](./subscriptions.md)

<div align="center" dir="ltr">

[English](../en/installer.md) · [简体中文](../zh-Hans/installer.md) · [繁體中文](../zh-Hant/installer.md) · [한국어](../ko/installer.md) · [Русский](../ru/installer.md) · **فارسی**

</div>

</div>
