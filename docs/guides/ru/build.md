[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Сборка из исходного кода

Текущее состояние реализации, проверка кандидатов и план разработки описаны в [документации разработки](../../README.md).

Для сборки требуются Windows x64, PowerShell 7 и версия .NET SDK, указанная в [`global.json`](../../../global.json).

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

Сборка пакета установщика описана в [Installer/README.md](../../../ClashSharp/Installer/README.md) (на китайском языке).

<details>
<summary><b>Структура репозитория</b></summary>
<br />

| Путь | Содержимое |
| :--- | :--- |
| `ClashSharp/ClashSharp` | Приложение WinUI 3 |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | Модель предметной области, логика приложения, адаптеры Windows и хранилища |
| `ClashSharp/ClashSharp.MihomoService` | Служба Windows, запускающая ядро для прозрачного прокси |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | Процесс восстановления системного прокси после аварийного завершения |
| `ClashSharp/ClashSharp.Installer*` | Установщик на WPF и логика его транзакций |
| `ClashSharp/SandboxTest` | Проверки пакета в Windows Sandbox |
| `docs/` | Проектные и рабочие записи (на китайском языке) |

</details>

Соглашения о коде описаны в [CodingStyle.md](../../../CodingStyle.md).

---

[Частые вопросы](./faq.md) · [Руководство](./README.md)

<div align="center" dir="ltr">

[English](../en/build.md) · [简体中文](../zh-Hans/build.md) · [繁體中文](../zh-Hant/build.md) · [한국어](../ko/build.md) · **Русский** · [فارسی](../fa/build.md)

</div>
