<div dir="rtl">

[Clash#](../../../README-fa.md) · [راهنمای کاربر](./README.md)

# اشتراک، پیکربندی و گره‌ها

اشتراک منبع دریافت پیکربندی است. گروه‌ها و قوانین را پیکربندی جاری تعیین می‌کند. انتخاب دستی گره فقط روی ترافیکی اثر می‌گذارد که از آن گروه می‌گذرد.

## شروع کار

1. در **پروکسی‌ها › پیوندها** اشتراک را اضافه کنید. هنگام دریافت و بررسی پیکربندی، هر دو دکمهٔ افزودن غیرفعال‌اند. اگر دریافت ناموفق بود، ورود را با همان پیوند دوباره امتحان کنید.
2. در **پروکسی‌ها › پیکربندی‌ها** پیکربندی واردشده را انتخاب و به‌عنوان پیکربندی جاری تنظیم کنید.
3. در **کنترل اصلی**، حالت **تصاحب بر اساس قانون** انتخاب می‌شود.
4. در **پروکسی‌ها › گره‌ها** گره انتخاب می‌شود؛ پیش از آن می‌توان آزمون تأخیر را اجرا کرد.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/links.night.webp"><img src="../../assets/screenshots/fa/links.png" width="49%" alt="پیوندهای اشتراک"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/profiles.night.webp"><img src="../../assets/screenshots/fa/profiles.png" width="49%" alt="پیکربندی‌ها"></picture>
</p>

## از پیکربندی تا گره

پیکربندی `Atlas` را فعال کنید. در صفحهٔ گره‌ها، از گروه دارای انتخاب دستی، `Singapore 01` را برگزینید. اگر اتصال همچنان از گره دیگری می‌گذرد، ترتیب تطبیق قوانین را بررسی کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/select.night.webp"><img src="../../assets/guide/fa/select.day.webp" width="100%" alt="فعال کردن Atlas و انتخاب Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/nodes.night.webp"><img src="../../assets/screenshots/fa/nodes.png" width="49%" alt="گره‌ها"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/rules.night.webp"><img src="../../assets/screenshots/fa/rules.png" width="49%" alt="قوانین"></picture>
</p>

## تلاش دوباره پس از خطای دریافت

سرور محلی در اولین درخواست اشتراک `Atlas` پاسخ HTTP 503 می‌دهد. پس از بازگشت سرور، در همان ردیف **تلاش دوباره برای وارد کردن** را بزنید. پس از دریافت و اعتبارسنجی، پیکربندی در بخش پیکربندی‌ها دیده می‌شود.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/fa/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/import.night.webp"><img src="../../assets/guide/fa/import.day.webp" width="100%" alt="دریافت موفق اشتراک پس از پاسخ ۵۰۳"></picture>
</p>

هنگام مهاجرت، نسخه‌ای از اشتراک‌ها و تنظیمات قبلی را نگه دارید. پس از بررسی پیکربندی جدید، از برنامهٔ قبلی خارج شوید و درگاه، پروکسی سیستم و وضعیت TUN را دوباره بررسی کنید. کنترل هم‌زمان ترافیک توسط دو برنامه ممکن است تداخل ایجاد کند.

‏Clash#&lrm; در هر بار راه‌اندازی راهنمایی نمایش می‌دهد که نتایج بررسی اشتراک، سرویس پروکسی شفاف، بازیابی هنگام راه‌اندازی و تنظیمات باقی‌ماندهٔ پروکسی را خلاصه می‌کند. این راهنما در **تنظیمات › راه‌اندازی** غیرفعال می‌شود.

درگاه ترکیبی محلی به‌طور پیش‌فرض `10000` است و HTTP و SOCKS را با هم پوشش می‌دهد. برنامه‌هایی که پروکسی سیستم را نمی‌خوانند می‌توانند مستقیماً از `127.0.0.1:10000` استفاده کنند. درگاه در **تنظیمات › پروکسی** تغییر می‌کند.

با بستن پنجرهٔ اصلی، Clash#&lrm; به‌طور پیش‌فرض به سینی کوچک می‌شود و به کار ادامه می‌دهد. برای خروج، گزینهٔ «خروج ایمن» در منوی سینی در نظر گرفته شده است؛ هنگام خروج، به‌طور پیش‌فرض هسته متوقف و پروکسی سیستم بازگردانده می‌شود.

وقتی نشانگر رنگی روشن است، وضعیت نماد را در زیرمنوی «وضعیت» بررسی کنید.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/tray-menu.night.webp"><img src="../../assets/screenshots/fa/tray-menu.png" width="760" alt="منوی سینی"></picture>
</p>

## صفحه‌ها

| صفحه | کاربرد |
| :--- | :--- |
| **کنترل اصلی** | تغییر حالت؛ کاشی‌ها وضعیت هسته، سرعت، ترافیک، تأخیر، مصرف اشتراک، IP عمومی و موارد دیگر را نشان می‌دهند. |
| **پروکسی‌ها** | گره‌ها، پیکربندی‌ها (همراه با تاریخچهٔ نسخه‌ها)، پیوندهای اشتراک و قوانین. |
| **محرک‌ها** | وظایف خودکارسازی که از بالا به پایین ارزیابی می‌شوند. |
| **اتصالات** | اتصال‌های فعال همراه با فرایند، قانون منطبق و مسیر پروکسی. |
| **آمار** | جمع‌های بلندمدت به تفکیک پیکربندی، گره و زمان؛ گزارش‌های سیستم نیز از این صفحه باز می‌شوند. |
| **تنظیمات** | زبان و ظاهر، راه‌اندازی، پروکسی، یکپارچگی با Windows، سرور MCP و مجوزها، اعلان‌ها، سینی، قابلیت‌های چین قاره‌ای و پشتیبان‌گیری از داده. |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/connections.night.webp"><img src="../../assets/screenshots/fa/connections.png" width="49%" alt="اتصالات"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/fa/about.night.webp"><img src="../../assets/screenshots/fa/about.png" width="49%" alt="اطلاعات و نسخهٔ برنامه"></picture>
</p>

---

[نصب، به‌روزرسانی و حذف](./installer.md) · [راهنمای کاربر](./README.md) · [کاشی‌های داشبورد](./tiles.md)

<div align="center" dir="ltr">

[English](../en/subscriptions.md) · [简体中文](../zh-Hans/subscriptions.md) · [繁體中文](../zh-Hant/subscriptions.md) · [한국어](../ko/subscriptions.md) · [Русский](../ru/subscriptions.md) · **فارسی**

</div>

</div>
