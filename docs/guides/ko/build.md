[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 소스에서 빌드

현재 구현 상태, 후보 검증, 개발 계획은 [개발 문서](../../README.md)를 참조한다.

Windows x64, PowerShell 7, 그리고 [`global.json`](../../../global.json)에 지정된 버전의 .NET SDK가 필요하다.

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
./Tools/Get-ReleaseInputs.ps1 -StageGeoData
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

`--locked-mode`는 종속성이 저장소의 잠금 파일과 정확히 일치할 것을 요구한다. 다르면 오류를 내며 스스로 업데이트하지 않는다. 솔루션은 x64만 대상으로 하므로 빌드와 테스트에 모두 `-p:Platform=x64`를 지정한다.

설치 패키지 빌드 절차는 [Installer/README.md](../../../ClashSharp/Installer/README.md)(중국어)에 있다.

개발용 설치 패키지는 `ClashSharp/Installer/build.ps1 -Development`로 만든다. 현재 사용자의 인증서 저장소에 개발용 서명 인증서를 만들기 때문에 CI나 격리된 빌드 컴퓨터에서 실행하는 것이 좋다. 결과물에는 `Development-Unsigned`가 표시되며, 테스트용이므로 정식 버전으로 배포해서는 안 된다.

<details>
<summary><b>저장소 구성</b></summary>
<br />

| 경로 | 내용 |
| :--- | :--- |
| `ClashSharp/ClashSharp` | WinUI 3 본 프로그램 |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | 도메인 모델, 애플리케이션 로직, Windows 및 저장소 어댑터 |
| `ClashSharp/ClashSharp.MihomoService` | 투명 프록시용 코어를 실행하는 Windows 서비스 |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | 비정상 종료 후 시스템 프록시를 복원하는 복구 프로세스 |
| `ClashSharp/ClashSharp.Installer*` | WPF 설치 프로그램과 트랜잭션 로직 |
| `ClashSharp/SandboxTest` | Windows 샌드박스 기반 설치 패키지 스모크 테스트 |
| `docs/` | 설계 기록과 개발 기록(중국어) |

</details>

코딩 규칙은 [CodingStyle.md](../../../CodingStyle.md)에 있다.

개발에 참여하고 변경 사항을 제출하는 방법에 관한 자세한 내용은 [CONTRIBUTING.md](../../../CONTRIBUTING.md)를 참고한다.

정식 릴리스 절차에 관한 자세한 내용은 [릴리스 절차](../release.md)(중국어)를 참고한다.

---

[자주 묻는 질문](./faq.md) · [사용 안내서](./README.md)

<div align="center" dir="ltr">

[English](../en/build.md) · [简体中文](../zh-Hans/build.md) · [繁體中文](../zh-Hant/build.md) · **한국어** · [Русский](../ru/build.md) · [فارسی](../fa/build.md)

</div>
