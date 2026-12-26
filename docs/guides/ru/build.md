[Clash#](../../../README-ru.md) · [Руководство](./README.md)

# Сборка из исходного кода

Текущее состояние реализации, проверка кандидатов и план разработки описаны в [документации разработки](../../README.md).

Для сборки требуются Windows x64, PowerShell 7 и версия .NET SDK, указанная в [`global.json`](../../../global.json).

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
./Tools/Get-ReleaseInputs.ps1 -StageGeoData
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

Ключ `--locked-mode` требует, чтобы зависимости точно совпадали с файлами блокировки в репозитории. Любое расхождение вызывает ошибку, и ничего не обновляется само. Решение рассчитано только на x64, поэтому при сборке и тестировании указывайте `-p:Platform=x64`.

Сборка пакета установщика описана в [Installer/README.md](../../../ClashSharp/Installer/README.md) (на китайском языке).

Установщик для разработки создаёт команда `ClashSharp/Installer/build.ps1 -Development`. Она создаёт сертификат подписи для разработки в хранилище текущего пользователя, поэтому запускайте её в CI или на изолированном компьютере. Результат помечен как `Development-Unsigned`. Он предназначен только для тестирования, и распространять его как выпуск нельзя.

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

Подробнее об участии в разработке и отправке изменений см. в [CONTRIBUTING.md](../../../CONTRIBUTING.md).

Подробнее о подготовке выпуска см. в [описании процесса](../release.md) (на китайском языке).

---

[Частые вопросы](./faq.md) · [Руководство](./README.md)

<div align="center" dir="ltr">

[English](../en/build.md) · [简体中文](../zh-Hans/build.md) · [繁體中文](../zh-Hant/build.md) · [한국어](../ko/build.md) · **Русский** · [فارسی](../fa/build.md)

</div>
