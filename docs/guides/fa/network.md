<div dir="rtl">

[Clash#](../../../README-fa.md) · [راهنمای کاربر](./README.md)

# حالت‌های پروکسی و بازیابی

## حالت‌ها

‏Clash#&lrm; هر حالت را بر اساس اثر آن بر شبکه نام‌گذاری می‌کند:

| Clash#&lrm; | نام رایج | رفتار |
| :--- | :--- | :--- |
| **غیرفعال** | خاموش | هسته متوقف و پروکسی سیستم بازگردانده می‌شود. |
| **آماده‌به‌کار** | مستقیم | هسته در حال اجراست و ترافیک به‌طور پیش‌فرض مستقیم می‌رود. |
| **تصاحب بر اساس قانون** | قانون | ترافیک طبق قوانین پیکربندی مسیریابی می‌شود. |
| **تصاحب کامل** | سراسری | همهٔ ترافیک از پروکسی انتخاب‌شده عبور می‌کند. |

پروکسی شفاف (TUN) با گزینهٔ «پروکسی شفاف» در **تنظیمات › پروکسی** کنترل می‌شود و به‌طور پیش‌فرض روشن است. در صورت روشن بودن و در دسترس بودن سرویس Mihomo، تصاحب از طریق TUN انجام می‌شود و برنامه‌هایی را که پروکسی سیستم را نمی‌خوانند نیز در بر می‌گیرد. در صورت مستقر نبودن سرویس Mihomo، تصاحب از طریق پروکسی سیستم Windows انجام می‌شود.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/mode.night.webp"><img src="../../assets/guide/fa/mode.day.webp" width="100%" alt="بررسی هسته و پروکسی سیستم پس از تغییر از آماده‌به‌کار به تصاحب بر اساس قانون"></picture>
</p>

> **احتیاط**
>
> پروکسی شفاف مسیریابی و DNS کل رایانه را تصاحب می‌کند. Clash#&lrm; برای یک رایانه با یک کاربر تعاملی طراحی شده و ترافیک نشست‌های کاربری مختلف را از یکدیگر جدا نمی‌کند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/settings-proxy.night.webp"><img src="../../assets/screenshots/fa/settings-proxy.png" width="100%" alt="تنظیمات پروکسی"></picture>
</p>

## بازیابی‌ای که لازم نیست به آن فکر کنید

| وضعیت | کاری که Clash#&lrm; می‌کند |
| :--- | :--- |
| از برنامه خارج می‌شوید | هسته را متوقف و پروکسی سیستمی را که متعلق به Clash#&lrm; است بازمی‌گرداند (قابل تنظیم). |
| برنامه از کار می‌افتد | فرایند بازیابی بی‌درنگ پروکسی سیستم را بازمی‌گرداند. |
| Windows زودتر خاموش می‌شود | تنظیم باقی‌مانده در راه‌اندازی بعدی، یا اگر پاک‌سازی راه‌اندازی ثبت شده باشد هنگام ورود، شناسایی و پاک می‌شود. |
| هسته به‌طور غیرمنتظره متوقف می‌شود | به شما اعلان داده می‌شود و سرویس در چارچوب یک سقف تلاش، هسته را دوباره راه‌اندازی می‌کند. |
| تصاحب قابل تأیید نیست | تغییر ناموفق به‌جای آنکه اعمال‌شده فرض شود نگه داشته و گزارش می‌شود؛ کنش بعدی شما آن را حل می‌کند. |

## بررسی‌های راه‌اندازی و اصلاح بومی

پیش از شروع حالت پروکسی، Clash#&lrm; وجود فرایند خارجی mihomo، درگاه اشغال‌شده، پروکسی دستی Windows و دیگر آداپتورهای TUN یا VPN را بررسی می‌کند و برای مواردی که به‌طور ایمن قابل رسیدگی‌اند اصلاح پیشنهاد می‌دهد. **تنظیمات › یکپارچگی با Windows** برای WSL، ترمینال‌ها و برنامه‌های Microsoft Store که پروکسی سیستم را نمی‌خوانند جداگانه عیب‌یابی می‌کند و برای هر کدام اصلاح را اعمال یا بازمی‌گرداند.

ابتدا وضعیت اشتراک، سرویس، بازیابی هنگام ورود و تنظیمات باقی‌ماندهٔ پروکسی را در گزارش راه‌اندازی ببینید. اگر تنها یک دسته از برنامه‌ها مشکل اتصال دارند، در بخش یکپارچگی ویندوز گزینهٔ مربوط به آن‌ها را بررسی کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/guide.night.webp"><img src="../../assets/guide/fa/guide.day.webp" width="100%" alt="نتیجهٔ چهار بررسی هنگام راه‌اندازی"></picture>
</p>

اصلاح تنظیمات ترمینال استثناهای فعلی `NO_PROXY` را حفظ می‌کند. مقدار `*` همهٔ نشانی‌ها را از پروکسی مستثنا می‌کند. پس از تغییرات، ترمینال را دوباره باز کنید. اتصال به پروکسی محلی در WSL 1 و حالت شبکهٔ آینه‌ای پشتیبانی می‌شود. در حالت NAT یا وقتی حالت شبکه تشخیص داده نشود، تنظیمات پل دست‌نخورده می‌ماند.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/bridge.night.webp"><img src="../../assets/guide/fa/bridge.day.webp" width="100%" alt="گزینه‌های تعمیر شبکه در ویندوز"></picture>
</p>

<details>
<summary>نمایش پنجره‌های کامل</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/settings-startup.night.webp"><img src="../../assets/screenshots/fa/settings-startup.png" width="100%" alt="تنظیمات راه‌اندازی"></picture>
</p>

</details>

[پرسش‌های متداول](./faq.md)

---

[اعلان‌ها و سینی سیستم](./desktop.md) · [راهنمای کاربر](./README.md) · [ظاهر و زبان‌ها](./appearance.md)

<div align="center" dir="ltr">

[English](../en/network.md) · [简体中文](../zh-Hans/network.md) · [繁體中文](../zh-Hant/network.md) · [한국어](../ko/network.md) · [Русский](../ru/network.md) · **فارسی**

</div>

</div>
