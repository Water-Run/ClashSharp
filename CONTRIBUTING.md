# Contributing to Clash#

Thank you for helping. Bug reports, translation corrections and focused pull requests are all welcome. For a suspected vulnerability, follow [SECURITY.md](./SECURITY.md) instead of opening an issue.

## Before you start

- Search the existing issues first. For a larger change, open an issue to agree on the approach before writing code.
- Development happens on `main`. Fork the repository and open your pull request against `main`.
- By contributing, you agree that your contribution is licensed under the [AGPL-3.0](./LICENSE).

## Development environment

- Windows 11 x64, or Windows Server 2025 with Desktop Experience.
- The exact .NET SDK version in [`global.json`](./global.json). Roll-forward is disabled, so a different SDK version will not build the repository.
- PowerShell 7.4 or later, and Windows PowerShell 5.1. The repository scripts are verified under both editions.
- Git. Line endings are normalized to LF by [`.gitattributes`](./.gitattributes).

## Build and test

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
./Tools/Get-ReleaseInputs.ps1 -StageGeoData
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
dotnet test    ClashSharp/ClashSharp.Installer.Tests/ClashSharp.Installer.Tests.csproj -c Release -p:Platform=AnyCPU --no-build
dotnet test    ClashSharp/ClashSharp.Installer.Presentation.Tests/ClashSharp.Installer.Presentation.Tests.csproj -c Release -p:Platform=AnyCPU --no-build
dotnet test    ClashSharp/ClashSharp.Installer.Windows.Tests/ClashSharp.Installer.Windows.Tests.csproj -c Release -p:Platform=x64 --no-build
```

Release builds treat warnings as errors. The staging step verifies the offline GeoData before the build copies it into the native integration tests.

Before you open a pull request, also run:

```powershell
$env:Platform = 'x64'; dotnet format ClashSharp/ClashSharp.slnx --verify-no-changes --no-restore; Remove-Item Env:Platform
./eng/Test-PowerShellSyntax.ps1
```

[`.github/workflows/ci.yml`](./.github/workflows/ci.yml) is the complete list of checks a change must pass.

## Code guidelines

[CodingStyle.md](./CodingStyle.md) is authoritative. In short:

- Keep the layering: `Core` owns domain contracts, `Application` owns use cases and ports, `Infrastructure` implements those ports, view models depend on application-facing abstractions, and WinUI views only translate platform interaction into view-model commands. Only the composition roots assemble concrete adapters, and architecture tests enforce these boundaries.
- Every public member of a production project has English XML documentation; a missing comment is a build error.
- Interface text goes through the localization catalogs in all eight languages. Do not show exception messages to users.
- Background work has an owner, a cancellation token and an awaited shutdown. Do not use `async void` outside event handlers.
- Native imports of Windows system libraries are restricted to `System32`.
- Fix a bug together with a regression test that fails without the fix.

## Pull requests

- Keep each pull request focused on one change and explain what it changes and why.
- Describe how you verified it: the tests you ran and, for interface changes, screenshots in a light and a dark theme.
- Add user-visible changes to [CHANGELOG.md](./CHANGELOG.md) under the version in development.
- Do not commit secrets, signing material, subscription URLs or personal data. Test data must be synthetic.

Maintainers record implementation and validation status in the [development documentation](./docs/README.md). A merged pull request does not by itself make a feature part of a release.
