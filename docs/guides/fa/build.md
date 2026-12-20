<div dir="rtl">

[Clash#](../../../README-fa.md) · [راهنمای کاربر](./README.md)

# ساخت از کد منبع

وضعیت فعلی پیاده‌سازی، اعتبارسنجی نامزدها و برنامهٔ توسعه در [مستندات توسعه](../../README.md) آمده است.

ساخت به Windows x64،‏ PowerShell 7 و نسخه‌ای از .NET SDK که در [`global.json`](../../../global.json) مشخص شده نیاز دارد.

<div dir="ltr">

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

</div>

مراحل ساخت بستهٔ نصب در [Installer/README.md](../../../ClashSharp/Installer/README.md) (به زبان چینی) شرح داده شده است.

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

قراردادهای کدنویسی در [CodingStyle.md](../../../CodingStyle.md) آمده است.

---

[پرسش‌های متداول](./faq.md) · [راهنمای کاربر](./README.md)

<div align="center" dir="ltr">

[English](../en/build.md) · [简体中文](../zh-Hans/build.md) · [繁體中文](../zh-Hant/build.md) · [한국어](../ko/build.md) · [Русский](../ru/build.md) · **فارسی**

</div>

</div>
