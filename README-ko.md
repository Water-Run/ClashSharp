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
> Clash# 1.0.0은 출시 전 검증 단계에 있으며 아직 정식 버전이 없다. CI 산출물은 테스트용이다. 패키지 다운로드와 확인 절차는 [설치](./docs/guides/ko/installer.md)에서 설명한다.

Clash#는 [Mihomo](https://github.com/MetaCubeX/mihomo)로 트래픽을 라우팅한다. C#, .NET 10, WinUI 3로 개발한 앱을 MSIX 패키지로 배포하며 전용 설치 프로그램으로 설치, 복구, 업그레이드, 제거할 수 있다.

로컬 구독과 예제 노드를 사용했다. 그림을 클릭하면 해당 안내서가 열린다.

## [메인 컨트롤 타일](./docs/guides/ko/tiles.md)

노드 타일을 끌면 옆의 타일이 차례로 자리를 내준다.

<p align="center">
<a href="./docs/guides/ko/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/drag.night.webp"><img src="./docs/assets/guide/ko/drag.day.webp" width="100%" alt="노드 타일을 끌 때 옆 타일이 자리 이동"></picture></a>
</p>

타일 편집에서 DNS 모드를 선택하고 저장하면 메인 컨트롤에 추가된다.

<p align="center">
<a href="./docs/guides/ko/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/add.night.webp"><img src="./docs/assets/guide/ko/add.day.webp" width="100%" alt="타일 편집에서 DNS 모드를 선택하고 저장하면 메인 컨트롤에 추가된다."></picture></a>
</p>

연결 테스트 타일을 클릭해 세 사이트의 응답을 확인한다.

<p align="center">
<a href="./docs/guides/ko/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/action.night.webp"><img src="./docs/assets/guide/ko/action.day.webp" width="100%" alt="연결 테스트에서 세 사이트 모두 HTTP 200 응답"></picture></a>
</p>

투명 프록시를 켜거나 끄고 실행 상태를 확인한다.

<p align="center">
<a href="./docs/guides/ko/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/toggle.night.webp"><img src="./docs/assets/guide/ko/toggle.day.webp" width="100%" alt="투명 프록시 전환 및 실행 상태 확인"></picture></a>
</p>

**[타일 74개와 조작 방법, 레이아웃 템플릿 보기](./docs/guides/ko/tiles.md)**

## [구독, 프로필 및 노드](./docs/guides/ko/subscriptions.md)

구독을 가져온 뒤 현재 프로필을 설정하고 프록시 그룹에서 노드를 선택한다.

<p align="center">
<a href="./docs/guides/ko/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/select.night.webp"><img src="./docs/assets/guide/ko/select.day.webp" width="100%" alt="Atlas를 활성화하고 Singapore 01 선택"></picture></a>
</p>

**[구독 추가부터 노드 선택까지](./docs/guides/ko/subscriptions.md)**

## [알림과 시스템 트레이](./docs/guides/ko/desktop.md)

기본 창을 닫은 뒤에도 작업 표시줄 시계 옆 아이콘에서 상태를 확인하고 모드를 바꾸거나 창을 다시 열 수 있다.

<p align="center">
<a href="./docs/guides/ko/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/states.night.png"><img src="./docs/assets/guide/ko/states.day.png" width="100%" alt="인계 전 회색, 시스템 프록시 녹색, TUN 보라색"></picture></a>
</p>

<p align="center">
<a href="./docs/guides/ko/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/popups.night.webp"><img src="./docs/assets/guide/ko/popups.day.webp" width="100%" alt="시계 옆의 Clash# 아이콘에서 상태, 모드, 페이지 메뉴 열기"></picture></a>
</p>

**[트레이 메뉴, 아이콘 색상 및 알림 수준 보기](./docs/guides/ko/desktop.md)**

## [설치](./docs/guides/ko/installer.md)

Windows 11 x64에서 압축을 푼 폴더의 `Setup.exe`를 실행하고 설치를 마친 뒤 Clash#을 시작한다.

<p align="center">
<a href="./docs/guides/ko/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/ko/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/ko/install.night.webp"><img src="./docs/assets/guide/ko/install.day.webp" width="100%" alt="설치 관리자에서 Clash# 실행까지"></picture></a>
</p>

**[설치, 인증서 확인, 업데이트, 복구 및 제거 방법](./docs/guides/ko/installer.md)**

## [기타 기능](./docs/guides/ko/README.md)

| | |
| :--- | :--- |
| **[프록시 모드와 네트워크 복구](./docs/guides/ko/network.md)** | 시스템 프록시와 TUN, 충돌 검사, 복구, WSL과 터미널 및 Microsoft Store의 네트워크 진단. |
| **[모양과 언어](./docs/guides/ko/appearance.md)** | Windows 테마와 강조색을 따르며 인터페이스 언어 8개를 지원한다. |
| **[동의 아래 연결하는 Agent (MCP)](./docs/guides/ko/agent.md)** | 상태 읽기, 진단 및 제어 권한을 로컬 Agent에 개별로 부여한다. |
| **[트리거](./docs/guides/ko/triggers.md)** | 트래픽, 시간, 연결 수에 따라 동작을 자동으로 실행한다. |
| **[중국 본토 특화 기능](./docs/guides/ko/regions.md)** | 지역 이름과 국기, 텍스트 표시 방법을 선택한다. |
| **[백업, 로그 및 통계](./docs/guides/ko/data.md)** | 설정과 구독을 옮기고 트래픽, 연결 및 규칙 일치 기록을 확인한다. |

[자주 묻는 질문](./docs/guides/ko/faq.md) · [소스에서 빌드](./docs/guides/ko/build.md) · [사용 안내서](./docs/guides/ko/README.md)

## 라이선스

프록시 코어는 MetaCubeX의 [mihomo](https://github.com/MetaCubeX/mihomo)이며 GPL-3.0으로 배포된다. GeoIP와 GeoSite 데이터는 [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat)에서 제공된다.

Clash#는 [AGPL-3.0](./LICENSE) 라이선스로 공개된다.
