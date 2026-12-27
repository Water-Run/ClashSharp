[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 설치, 업데이트 및 제거

**시스템 요구 사항**: Windows 11 x64, 또는 데스크톱 환경을 포함한 Windows Server 2025.

Clash# 1.0.0은 독립 실행형 설치 프로그램으로만 배포한다. 시스템 프록시를 지원하며 필요에 따라 투명 프록시(TUN) 서비스를 설치할 수 있다. 업데이트, 복구, 제거에 `Setup.exe`를 다시 사용하므로 압축을 푼 폴더 전체를 보관한다.

정식 버전이 나오면 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases)에 Windows x64 ZIP 파일, `SHA256SUMS.txt`와 릴리스 정보가 함께 게시된다.

## 실행 전 패키지 확인

1. 같은 버전의 `ClashSharp-1.0.0-win-x64.zip`과 `SHA256SUMS.txt`를 다운로드하고 [해시와 서명을 확인한다](../../../SECURITY.md#verifying-a-download).
2. ZIP 전체를 로컬 폴더에 풀고 `Setup.exe`, `payload` 및 나머지 파일을 함께 둔다. Clash#를 사용할 계정으로 `Setup.exe`를 실행한다. .NET은 따로 설치할 필요가 없다.
3. 설치 옵션을 선택하고 관리자 권한 요청을 확인한다. Clash# 인증서가 없는 컴퓨터에서는 설치 프로그램이 Windows의 신뢰할 수 있는 사용자(Trusted People) 저장소에 필요한 인증서를 추가한다.

장기 자체 서명 인증서를 사용하므로 처음 실행할 때 알 수 없는 게시자 또는 SmartScreen 안내가 표시될 수 있다. 서명이 없거나 해시가 일치하지 않거나 게시자를 확인할 수 없는 경우 설치를 중단한다. 루트 인증 기관에 인증서를 직접 추가할 필요가 없다.

## 설치와 첫 실행

`Setup.exe`는 현재 Windows 계정에 앱을 설치하며 컴퓨터 전체에 적용되는 구성 요소를 설정할 때 관리자 권한을 요청한다. 설치 프로그램은 8개 언어를 지원하며 작업을 시작하기 전 오른쪽 위에서 언어를 바꿀 수 있다.

압축을 모두 푼 폴더에서 설치 관리자를 실행한다. 옵션을 확인한 뒤 설치를 마치면 완료 화면에서 Clash#을 실행할 수 있다. 격리된 환경에서 서명된 테스트 패키지로 촬영했으며 대기 시간 일부를 줄였다. 첫 실행 언어는 설치할 때 고른 환경 설정에 따라 달라진다. 마지막 화면은 앱을 한국어로 전환한 뒤 촬영했다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/entry.night.webp"><img src="../../assets/guide/ko/entry.day.webp" width="49%" alt="Windows 바탕 화면의 설치 옵션"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/finished.night.webp"><img src="../../assets/guide/ko/finished.day.webp" width="49%" alt="설치 후 앱 실행 버튼"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/install.night.webp"><img src="../../assets/guide/ko/install.day.webp" width="100%" alt="설치 관리자에서 Clash# 실행까지"></picture>
</p>

<details>
<summary>전체 창 보기</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/installer.night.webp"><img src="../../assets/screenshots/ko/installer.png" width="100%" alt="최초 설치"></picture>
</p>

## 설치 프로그램이 하는 일

| 구성 요소 | 위치와 범위 |
| :--- | :--- |
| **Clash# 앱** | MSIX 패키지로 현재 Windows 계정에 설치되며 Windows가 관리한다. |
| **Mihomo 서비스** | 컴퓨터 전체에 설치되며 투명 프록시에 사용한다. 설치 옵션에서 제외할 수 있고, 그러면 시스템 프록시로만 인계할 수 있다. |
| **패키지 인증서** | ‘신뢰할 수 있는 사용자’에 추가된다. 신뢰할 수 있는 루트 인증 기관에는 아무것도 쓰지 않는다. |
| **바로 가기와 시작 항목** | 바탕 화면 바로 가기, 로그인 시 실행, 로그인 시 프록시 복구는 모두 선택 사항이다. |

서비스는 한 번에 하나의 Windows 계정만 사용할 수 있다. 컴퓨터의 다른 계정이 Clash#를 설치한 적이 있으면 설치 프로그램에서 서비스를 현재 계정으로 전환할 수 있다. 원래 계정의 앱과 프로필은 남지만 이 서비스를 계속 사용할 수는 없다.

</details>

## 독립 설치 관리자

설치, 복구, 제거는 모두 진행 상황을 기록한다. 정전이나 강제 종료 뒤에는 같은 설치 프로그램을 다시 연다. 먼저 현재 상태를 확인한 다음 계속할 수 있게 한다. 그 전까지 Clash#는 코어와 투명 프록시를 시작하지 않는다.

설치 프로그램은 버전을 낮추지 않는다. 설치된 버전이 패키지보다 새것이면 제거하거나, 같은 버전 또는 더 새로운 패키지로 복구해야 한다.

압축을 푼 폴더 전체를 보관한다. 앱을 종료한 후 `Setup.exe`를 다시 실행하면 복구하거나 제거할 수 있다. 업데이트할 때는 새 버전의 설치 프로그램을 실행한다. 작업이 중단되면 같은 설치 프로그램에서 이어서 진행한다.

**업데이트** — 새 버전 폴더의 설치 관리자를 열어 현재 버전과 대상 버전을 확인한다. 내부 빌드 `1.0.0.0`에서 `1.0.0.1`로 업데이트하는 과정을 재현했다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/upgrade.night.webp"><img src="../../assets/guide/ko/upgrade.day.webp" width="100%" alt="새 테스트 패키지로 업데이트 재현"></picture>
</p>

**복구** — Clash#을 종료한 뒤 현재 버전의 설치 관리자를 다시 열어 복구를 선택한다. 복구가 끝나면 같은 창에서 앱을 다시 실행할 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/repair.night.webp"><img src="../../assets/guide/ko/repair.day.webp" width="100%" alt="현재 버전 설치 관리자로 복구"></picture>
</p>

**제거하기 전에** **설정 › 데이터**에서 필요한 내용을 내보내고 트레이 메뉴에서 안전하게 종료한다. 기본적으로 설치 프로그램이 추가한 인증서 중 더 이상 사용하지 않는 인증서를 삭제한다. 이 옵션을 끄면 Windows는 해당 인증서를 계속 신뢰하고 이후 재설치 시 기존 인증서로 처리한다.

**설정 › Windows 통합**에서 적용한 WSL, 터미널, Microsoft Store 보정도 먼저 되돌린다. 되돌렸는지 확인할 수 없으면 설치 프로그램은 제거를 중단한다. 존재하지 않는 프록시를 가리키는 환경 변수가 남지 않게 하기 위해서이다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/maintenance.night.webp"><img src="../../assets/screenshots/ko/maintenance.png" width="100%" alt="유지 관리 및 인증서 삭제 옵션"></picture>
</p>

인증서 제거 옵션을 껐다가 다시 켠 뒤 제거하는 과정이다. 설치 관리자가 직접 추가한 인증서 중 더 이상 쓰지 않는 것만 제거한다.

현재 설치 프로그램은 제거 전에 데이터를 내보내도록 안내한다. 이전 화면으로 돌아가거나 제거를 확인할 수 있다. 아래 영상은 이 단계가 추가되기 전에 녹화했다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/remove.night.webp"><img src="../../assets/guide/ko/remove.day.webp" width="100%" alt="인증서 제거 옵션을 껐다가 다시 켜고 기본값으로 제거"></picture>
</p>

> [!WARNING]
> 독립 실행형 버전은 `Setup.exe`로 제거한다. Windows의 ‘설정 › 앱’에서 앱 패키지만 제거하면 Mihomo 서비스 등 시스템 구성 요소가 남을 수 있다.

Windows에서 설치나 업데이트가 중단되면 진행 중인 앱 작업이 끝날 때까지 기다린다. 원래 폴더에서 같은 `Setup.exe`를 다시 실행하고 안내에 따라 계속한다. 다시 실패하면 진단 코드를 보관한다. 공유 런타임이나 설치 기록을 직접 삭제하지 않는다.

다운로드 출처와 인증서 지문을 확인하는 방법에 관한 자세한 내용은 [보안 안내](../../../SECURITY.md#verifying-a-download)(영어)를 참고한다.

처음 실행한 뒤 구독을 추가하는 방법에 관한 자세한 내용은 [구독, 프로필 및 노드](./subscriptions.md)를 참고한다.

---

[사용 안내서](./README.md) · [구독, 프로필 및 노드](./subscriptions.md)

<div align="center" dir="ltr">

[English](../en/installer.md) · [简体中文](../zh-Hans/installer.md) · [繁體中文](../zh-Hant/installer.md) · **한국어** · [Русский](../ru/installer.md) · [فارسی](../fa/installer.md)

</div>
