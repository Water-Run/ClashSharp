<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**Windows용 네이티브 Mihomo 프록시 클라이언트**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](./docs/guides/ko/installer.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · [简体中文](./README-zh.md) · [繁體中文](./README-zh-Hant.md) · **한국어** · [Русский](./README-ru.md) · [فارسی](./README-fa.md)

[설치](./docs/guides/ko/installer.md) · [시작하기](./docs/guides/ko/subscriptions.md) · [사용 안내서](./docs/guides/ko/README.md) · [자주 묻는 질문](./docs/guides/ko/faq.md) · [소스에서 빌드](./docs/guides/ko/build.md)

<a href="./docs/guides/ko/README.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/home.night.webp"><img src="./docs/assets/guide/ko/home.day.webp" width="100%" alt="Windows 11 바탕 화면 가운데에 놓인 Clash# 메인 컨트롤"></picture></a>

</div>

> [!IMPORTANT]
> Clash# 1.0.0은 아직 정식 출시 전이다. 첫 정식 버전은 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases)에서 독립 실행형 설치 프로그램으로만 배포한다. CI 빌드는 테스트용이다. 다운로드와 검증 방법은 [설치 안내서](./docs/guides/ko/installer.md)를 참조한다.

Clash#는 Windows용 프록시 클라이언트이며, [Mihomo](https://github.com/MetaCubeX/mihomo)로 프록시 트래픽을 처리한다.

## Windows 네이티브

Clash#는 Windows 네이티브 앱이다. C#, .NET 10, WinUI 3로 개발하고 Fluent 디자인을 따르며 MSIX로 패키징한다. 기능도 상당수가 Windows에 맞추어 설계되었다.

- Windows 빠른 설정과 비슷한 타일로 상태와 자주 쓰는 동작을 표시하는 메인 컨트롤
- 알림 영역의 아이콘과 메뉴, Windows 시스템 알림
- 시작 시 프록시 충돌 점검. 종료, 충돌, 시스템 종료 시 시스템 프록시를 복원하여 다시 켠 뒤 인터넷이 끊기는 문제를 방지
- WSL, 터미널, Microsoft Store의 네트워크 진단과 보정
- Windows 서비스로 실행되는 투명 프록시(TUN)
- 설치, 업데이트, 복구, 제거를 맡는 별도의 설치 프로그램

아래 화면은 Windows 11에서 녹화했으며 구독과 노드는 데모 데이터이다. 화면을 클릭하면 해당 안내서가 열린다.

## 인터페이스

### 테마와 강조 색

창에는 Mica 소재를 사용하고, 컨트롤과 아이콘은 WinUI 3와 Fluent의 것을 쓴다. 밝은 테마와 어두운 테마는 기본적으로 Windows를 따르며, **설정**에서 하나로 고정할 수 있다. 고대비 테마와 텍스트 크기 조정도 적용된다.

<p align="center">
<a href="./docs/guides/ko/appearance.md"><picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/theme.still.webp"><img src="./docs/assets/guide/ko/theme.webp" width="100%" alt="테마 전환 후 시스템 설정으로 복귀"></picture></a>
</p>

강조 색은 시스템 설정을 따르거나 색 선택기로 지정한다. 선택 표시, 스위치, 타일에 같은 색이 쓰인다.

<p align="center">
<a href="./docs/guides/ko/appearance.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/accent.night.webp"><img src="./docs/assets/guide/ko/accent.day.webp" width="100%" alt="사용자 지정 강조색 선택기"></picture></a>
</p>

인터페이스 언어는 여덟 가지이며 바꾸면 바로 적용된다. 페르시아어에서는 페이지, 대화 상자, 트레이 메뉴가 오른쪽에서 왼쪽으로 배치된다.

테마, 언어, 단위에 관한 자세한 내용은 [모양과 언어](./docs/guides/ko/appearance.md)를 참고한다.

### 타일

메인 컨트롤의 타일은 정보, 동작, 스위치의 세 종류이다. 74개 가운데 12개가 기본으로 표시되며, 실시간 속도, 현재 노드, 구독 사용량, 시스템 프록시 상태, DNS 모드 등이 있다.

타일을 끌면 순서가 바뀌고 옆의 타일이 차례로 자리를 내준다. 마우스 단추를 놓기 전에 <kbd>Esc</kbd>를 누르면 취소된다.

<p align="center">
<a href="./docs/guides/ko/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/drag.night.webp"><img src="./docs/assets/guide/ko/drag.day.webp" width="100%" alt="노드 타일을 끌 때 옆 타일이 자리 이동"></picture></a>
</p>

스위치 타일은 클릭하면 전환된다. 예를 들어 ‘투명 프록시’를 클릭하면 타일이 강조 색으로 바뀌고, 아래의 실행 상태에서 설정이 실제로 적용되었는지 확인할 수 있다.

<p align="center">
<a href="./docs/guides/ko/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/toggle.night.webp"><img src="./docs/assets/guide/ko/toggle.day.webp" width="100%" alt="투명 프록시 전환 및 실행 상태 확인"></picture></a>
</p>

‘타일 편집’에서 타일을 검색해 선택하거나 레이아웃 템플릿을 고른다. 필요 없는 타일은 메인 컨트롤에서 마우스 오른쪽 단추로 클릭해 고정을 해제할 수도 있다.

<p align="center">
<a href="./docs/guides/ko/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/add.night.webp"><img src="./docs/assets/guide/ko/add.day.webp" width="100%" alt="타일 편집에서 DNS 모드를 선택하고 저장하면 메인 컨트롤에 추가된다."></picture></a>
</p>

타일과 배치 템플릿에 관한 자세한 내용은 [메인 컨트롤 타일](./docs/guides/ko/tiles.md)을 참고한다.

### 알림 영역

기본 창을 닫으면 Clash#는 기본적으로 알림 영역으로 들어가고 코어는 계속 실행된다. 아이콘을 두 번 클릭하면 창이 다시 나타난다. 실행을 끝내려면 메뉴에서 ‘안전하게 종료’를 선택한다.

<p align="center">
<a href="./docs/guides/ko/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/return.night.webp"><img src="./docs/assets/guide/ko/return.day.webp" width="100%" alt="창을 닫고 알림 영역에서 다시 열기"></picture></a>
</p>

아이콘 색은 현재의 인계 방식을 나타낸다. 회색은 사용 안 함 또는 대기, 초록색은 시스템 프록시, 보라색은 투명 프록시이다. 실행 상태를 확인할 수 없을 때도 회색으로 표시된다.

<p align="center">
<a href="./docs/guides/ko/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/states.night.png"><img src="./docs/assets/guide/ko/states.day.png" width="100%" alt="인계 전 회색, 시스템 프록시 녹색, TUN 보라색"></picture></a>
</p>

오른쪽 클릭 메뉴는 Windows가 그린다. 상태 확인, 모드 전환, 페이지 이동, 투명 프록시 전환을 할 수 있다. 메뉴 항목과 순서는 **설정 › 작업 표시줄 트레이**에서 조정한다.

<p align="center">
<a href="./docs/guides/ko/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/popups.night.webp"><img src="./docs/assets/guide/ko/popups.day.webp" width="100%" alt="시계 옆의 Clash# 아이콘에서 상태, 모드, 페이지 메뉴 열기"></picture></a>
</p>

### 알림

알림은 Windows를 통해 전송되며 시스템의 알림 권한과 집중 모드 설정을 따른다. 클릭하면 Clash#로 돌아온다.

<p align="center">
<a href="./docs/guides/ko/desktop.md"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/toast.night.webp"><img src="./docs/assets/screenshots/ko/toast.png" width="498" alt="Clash#가 보낸 Windows 알림"></picture></a>
</p>

‘시스템 알림 사용’이 전체 스위치이고, 단계가 알림의 범위를 정한다.

| 단계 | 알림 내용 |
| :--- | :--- |
| **중대한 문제만** | 코어의 예기치 않은 중지, 투명 프록시 서비스 사용 불가, 인계 실패, 조치가 필요한 시작 점검, 현재 구독의 만료 또는 데이터 소진. |
| **기본** | 추가로 모드 변경, 프로필과 노드 선택, 가져오기·업데이트 실패, 트리거 메시지, 3일 안에 만료되거나 데이터를 90% 사용한 현재 구독. |
| **더 많이** | 추가로 가져오기·업데이트·내보내기·설정 저장 성공. |

트레이와 알림 단계에 관한 자세한 내용은 [알림과 시스템 트레이](./docs/guides/ko/desktop.md)를 참고한다.

## 네트워크 인계

### 모드

Clash#의 모드 이름은 네트워크에 미치는 작용을 나타낸다. 일반적인 이름과의 대응은 다음과 같다.

| Clash# | 일반적인 이름 | 동작 |
| :--- | :--- | :--- |
| **사용 안 함** | 끄기 | 코어를 중지하고 시스템 프록시를 복원한다. |
| **대기** | 직접 연결 | 코어는 실행되며, 트래픽은 기본적으로 직접 연결된다. |
| **규칙 기반 인계** | 규칙 | 프로필의 규칙에 따라 트래픽을 분류한다. |
| **전체 인계** | 전역 | 모든 트래픽이 선택한 프록시를 거친다. |

<p align="center">
<a href="./docs/guides/ko/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/mode.night.webp"><img src="./docs/assets/guide/ko/mode.day.webp" width="100%" alt="대기에서 규칙 기반 인계로 전환 후 코어와 시스템 프록시 확인"></picture></a>
</p>

인계는 투명 프록시 또는 Windows 시스템 프록시로 이루어진다. 투명 프록시는 TUN 모드이다. Windows 서비스에서 실행되고 기본으로 켜져 있으며, 시스템 프록시를 읽지 않는 프로그램도 인계한다. 서비스가 배포되지 않았으면 시스템 프록시를 사용한다.

> [!CAUTION]
> 투명 프록시는 컴퓨터 전체의 라우팅과 DNS를 인계한다. Clash#는 컴퓨터 한 대, 대화형 사용자 한 명을 전제로 설계되었으며 사용자 세션 간 트래픽을 격리하지 않는다.

### 시스템 프록시 복원

시스템 프록시를 쓰는 클라이언트가 정상적으로 종료되지 않으면 Windows의 프록시 설정은 아무 프로그램도 수신하지 않는 로컬 포트를 계속 가리킨다. 컴퓨터를 다시 켠 뒤 인터넷에 연결되지 않는 것이 흔한 증상이다. Clash#는 인계하기 전에 원래 설정을 기록하고 다음과 같은 경우에 복원한다.

| 상황 | 처리 |
| :--- | :--- |
| Clash# 종료 | 코어를 중지하고 시스템 프록시를 복원한다. |
| Clash#의 충돌 또는 강제 종료 | 별도의 복구 프로세스가 곧바로 복원한다. |
| Windows 종료, 다시 시작, 로그아웃 | 세션이 끝날 때 복원한다. |
| 정전 등으로 복원하지 못한 경우 | Windows에 로그인할 때 ‘로그인 시 프록시 복구’가 정리하며, Clash#를 실행할 필요가 없다. 등록하지 않았다면 다음에 Clash#를 시작할 때 정리한다. |

Clash#가 기록한 값이 그대로 남아 있는 항목만 복원한다. 그사이 다른 프로그램이 바꾼 프록시 설정은 유지된다. 종료와 시스템 종료 시의 복원은 ‘종료 시 시스템 프록시 복원’에서 끌 수 있다.

### 시작 점검

프록시를 시작하기 전에 Clash#는 외부 mihomo 프로세스, 사용 중인 포트, Windows 수동 프록시, 다른 TUN 또는 VPN 어댑터를 점검하고, 안전하게 처리할 수 있는 항목에는 수정을 제공한다. TUN과 VPN 어댑터는 알려 주기만 하고 비활성화하지 않는다.

시작 후의 안내에는 구독, 투명 프록시 서비스, 로그인 시 프록시 복구, 남은 프록시 설정의 상태가 정리되어 있다.

<p align="center">
<a href="./docs/guides/ko/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/guide.night.webp"><img src="./docs/assets/guide/ko/guide.day.webp" width="100%" alt="시작할 때 확인하는 네 항목"></picture></a>
</p>

### WSL, 터미널, Microsoft Store

이 프로그램들은 Windows 시스템 프록시를 자동으로 사용하지 않는다. **설정 › Windows 통합**에서 각각 진단하고, 보정을 적용하거나 되돌릴 수 있다.

<p align="center">
<a href="./docs/guides/ko/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/bridge.night.webp"><img src="./docs/assets/guide/ko/bridge.day.webp" width="100%" alt="Windows 통합의 네트워크 복구 항목"></picture></a>
</p>

| 대상 | 보정 | 설명 |
| :--- | :--- | :--- |
| **터미널** | 현재 사용자의 `HTTP_PROXY`, `HTTPS_PROXY`, `ALL_PROXY`, `NO_PROXY`를 설정한다. | `NO_PROXY`의 기존 예외는 유지된다. 터미널을 다시 열면 적용된다. |
| **WSL** | 같은 변수를 설정하고 `WSLENV`를 통해 WSL에 전달한다. | WSL 1과 미러링 네트워크를 쓰는 WSL 2를 지원한다. NAT를 감지하면 변경하지 않는다. |
| **Microsoft Store** | 로컬 프록시에 접근할 수 있도록 루프백 예외를 추가한다. | Microsoft Store에만 적용되며 다른 앱에는 영향이 없다. |

투명 프록시가 켜져 있으면 터미널과 WSL은 보정할 필요가 없다.

시스템 프록시, 투명 프록시, 복구 과정에 관한 자세한 내용은 [프록시 모드와 네트워크 복구](./docs/guides/ko/network.md)를 참고한다.

### 사용하는 Windows 메커니즘

| 메커니즘 | 용도 |
| :--- | :--- |
| **Windows 서비스** | 투명 프록시를 실행하고 코어를 감독하며, 정해진 횟수 안에서 자동으로 다시 시작한다. |
| **시작 작업** | ‘로그인 시 시작’과 ‘로그인 시 프록시 복구’를 따로 등록하며 서로 의존하지 않는다. |
| **작업 개체** | 코어는 자신을 소유한 프로세스와 함께 종료되어 백그라운드에 남지 않는다. |
| **데이터 보호(DPAPI)** | MCP 액세스 토큰을 암호화하여 저장한다. |
| **클립보드 옵션** | 토큰이 든 MCP 구성을 복사할 때 클립보드 기록과 클라우드 동기화에서 제외한다. |
| **MSIX** | 앱 ID, 시작 메뉴 항목, 사용자별 등록을 제공한다. |

## 설치

Windows 11 x64 또는 데스크톱 환경이 포함된 Windows Server 2025가 필요하다. .NET은 미리 설치하지 않아도 된다.

1. 정식 버전이 나오면 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases)에서 패키지를 내려받고 [해시와 서명을 확인한다](./SECURITY.md#verifying-a-download).
2. ZIP 전체를 로컬 폴더에 풀고 Clash#를 사용할 계정으로 `Setup.exe`를 실행한다.
3. 설치 옵션을 선택하고 관리자 권한 요청을 확인한다.

<p align="center">
<a href="./docs/guides/ko/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/install.night.webp"><img src="./docs/assets/guide/ko/install.day.webp" width="100%" alt="설치 관리자에서 Clash# 실행까지"></picture></a>
</p>

패키지는 자체 서명 인증서를 사용하므로 처음 실행할 때 Windows가 알 수 없는 게시자 또는 SmartScreen 안내를 표시할 수 있다. 필요한 인증서는 설치 프로그램이 ‘신뢰할 수 있는 사용자’ 저장소에 추가하므로 직접 가져올 필요가 없다.

`Setup.exe`를 다시 실행하면 복구하거나 제거할 수 있고, 새 버전의 `Setup.exe`를 실행하면 업데이트된다. 기존 설정과 데이터는 업데이트 후에도 유지된다.

<p align="center">
<a href="./docs/guides/ko/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/upgrade.night.webp"><img src="./docs/assets/guide/ko/upgrade.day.webp" width="100%" alt="새 테스트 패키지로 업데이트 재현"></picture></a>
</p>

> [!WARNING]
> 제거는 `Setup.exe`로 해야 한다. Windows의 ‘설정 › 앱’에서만 제거하면 Mihomo 서비스 등 컴퓨터 수준의 리소스가 남는다.

설치, 업데이트, 제거에 관한 자세한 내용은 [설치, 업데이트 및 제거](./docs/guides/ko/installer.md)를 참고한다.

## 시작하기

Clash#를 사용하려면 Clash 구독이 필요하다.

1. **프록시 › 링크**에서 구독을 추가한다.
2. **프록시 › 프로필**에서 가져온 프로필을 선택하고 ‘현재로 설정’을 클릭한다.
3. **프록시 › 노드**에서 노드를 선택한다. 먼저 지연 시간을 측정할 수 있다.
4. **메인 컨트롤**에서 **규칙 기반 인계**를 선택한다.

<p align="center">
<a href="./docs/guides/ko/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/select.night.webp"><img src="./docs/assets/guide/ko/select.day.webp" width="100%" alt="Atlas를 활성화하고 Singapore 01 선택"></picture></a>
</p>

로컬 혼합 포트의 기본값은 `10000`이며 HTTP와 SOCKS가 함께 사용한다. **설정 › 프록시**에서 바꿀 수 있다.

구독, 정책 그룹, 자동 업데이트에 관한 자세한 내용은 [구독, 프로필 및 노드](./docs/guides/ko/subscriptions.md)를 참고한다.

## 기타 기능

| | |
| :--- | :--- |
| **[트리거](./docs/guides/ko/triggers.md)** | 트래픽, 시간, 연결 수 등의 조건이 충족되면 모드 전환이나 알림 보내기 같은 동작을 실행한다. |
| **[MCP 서버](./docs/guides/ko/agent.md)** | 로컬 Agent가 상태를 읽고 진단하며 프록시를 제어할 수 있게 한다. 기본값은 꺼짐이고 루프백 주소에서만 수신하며, 권한은 항목별로 부여한다. |
| **[백업, 로그, 통계](./docs/guides/ko/data.md)** | 설정과 구독을 가져오고 내보내며, 프로필, 노드, 시간별 트래픽 통계를 확인한다. |
| **[중국 본토 특화 기능](./docs/guides/ko/regions.md)** | 지역 이름과 깃발의 표시를 조정한다. 인터페이스에만 적용되며 프로필과 네트워크 접근에는 영향을 주지 않는다. |

각 기능에 관한 자세한 내용은 [사용 안내서](./docs/guides/ko/README.md)를, 문제가 생겼을 때는 [자주 묻는 질문](./docs/guides/ko/faq.md)을, 빌드에 관한 자세한 내용은 [소스에서 빌드](./docs/guides/ko/build.md)를 참고한다.

## 라이선스

프록시 코어는 MetaCubeX의 [mihomo](https://github.com/MetaCubeX/mihomo)이며 GPL-3.0으로 배포된다. GeoIP 및 ASN 데이터는 [DB-IP Lite](https://db-ip.com/db/lite.php)에서 제공하며 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)이 적용된다. GeoSite는 MIT 라이선스의 [v2fly/domain-list-community](https://github.com/v2fly/domain-list-community)를 사용한다.

Clash#는 [AGPL-3.0](./LICENSE) 라이선스로 공개된다.
