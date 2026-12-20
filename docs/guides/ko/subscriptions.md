[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 구독, 프로필 및 노드

구독에서 프로필을 가져오면 현재 프로필이 그룹과 규칙을 결정한다. 수동으로 선택한 노드는 해당 그룹을 통과하는 트래픽에만 적용된다.

## 시작하기

1. **프록시 › 링크**에서 구독을 추가한다. 다운로드와 검증 중에는 두 추가 버튼이 모두 비활성화된다. 실패하면 같은 링크에서 가져오기를 재시도할 수 있다.
2. **프록시 › 프로필**에서 가져온 프로필을 선택해 현재 프로필로 설정한다.
3. **메인 컨트롤**에서 **규칙 기반 인계**를 선택한다.
4. **프록시 › 노드**에서 노드를 선택한다. 선택 전에 지연 시간 측정을 실행할 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/links.night.webp"><img src="../../assets/screenshots/ko/links.png" width="49%" alt="구독 링크"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/profiles.night.webp"><img src="../../assets/screenshots/ko/profiles.png" width="49%" alt="프로필"></picture>
</p>

## 프로필에서 노드로

`Atlas`를 현재 프로필로 설정하고 노드 페이지의 수동 선택 그룹에서 `Singapore 01`을 선택한다. 연결이 예상과 다른 노드를 지나면 규칙 페이지에서 적용 순서를 확인한다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/select.night.webp"><img src="../../assets/guide/ko/select.day.webp" width="100%" alt="Atlas를 활성화하고 Singapore 01 선택"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/nodes.night.webp"><img src="../../assets/screenshots/ko/nodes.png" width="49%" alt="노드"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/rules.night.webp"><img src="../../assets/screenshots/ko/rules.png" width="49%" alt="규칙"></picture>
</p>

## 구독 다운로드 다시 시도

로컬 서버는 `Atlas` 구독의 첫 요청에 HTTP 503을 반환한다. 서버가 복구되면 기존 항목에서 **가져오기 재시도**를 누른다. 다운로드와 검증이 끝나면 프로필에 새 항목이 나타난다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/import.night.webp"><img src="../../assets/guide/ko/import.day.webp" width="100%" alt="구독 요청에서 503 응답 후 가져오기 성공"></picture>
</p>

다른 클라이언트에서 옮길 때는 기존 설정과 구독을 보관한다. 가져온 프로필을 확인한 뒤 이전 클라이언트를 종료하고 포트, 시스템 프록시와 TUN 상태를 다시 확인한다. 두 클라이언트가 동시에 트래픽을 처리하면 충돌할 수 있다.

Clash#는 시작할 때마다 시작 안내를 표시하여 구독, 투명 프록시 서비스, 시작 시 복원, 남은 프록시 설정의 점검 결과를 요약한다. 이 안내는 **설정 › 시작**에서 끌 수 있다.

로컬 혼합 포트의 기본값은 `10000`이며, HTTP와 SOCKS가 함께 사용한다. 시스템 프록시를 읽지 않는 프로그램은 `127.0.0.1:10000`을 직접 사용할 수 있다. 포트는 **설정 › 프록시**에서 변경한다.

기본 창을 닫으면 Clash#는 기본적으로 트레이로 최소화되어 계속 실행된다. 종료에는 트레이 메뉴의 ‘안전하게 종료’를 사용한다. 종료 시에는 기본적으로 코어가 중지되고 시스템 프록시가 복원된다.

트레이 색상 표시를 켰다면 상태 메뉴에서 아이콘이 뜻하는 상태를 확인할 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/tray-menu.night.webp"><img src="../../assets/screenshots/ko/tray-menu.png" width="760" alt="트레이 메뉴"></picture>
</p>

## 페이지

| 페이지 | 용도 |
| :--- | :--- |
| **메인 컨트롤** | 모드 전환. 타일로 코어 상태, 속도, 트래픽, 지연 시간, 구독 사용량, 공인 IP 등을 표시한다. |
| **프록시** | 노드, 프로필(버전 기록 포함), 구독 링크, 규칙. |
| **트리거** | 자동화 작업. 위에서 아래로 순서대로 판단한다. |
| **연결** | 활성 연결과 각 연결의 프로세스, 일치한 규칙, 프록시 경로. |
| **통계** | 프로필, 노드, 시간별로 집계한 장기 통계. 시스템 로그도 여기에서 연다. |
| **설정** | 언어와 외관, 시작, 프록시, Windows 통합, MCP 서버와 권한, 알림, 트레이, 중국 본토 특화 기능, 데이터 백업. |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/connections.night.webp"><img src="../../assets/screenshots/ko/connections.png" width="49%" alt="연결"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/about.night.webp"><img src="../../assets/screenshots/ko/about.png" width="49%" alt="앱 정보와 버전"></picture>
</p>

---

[설치, 업데이트 및 제거](./installer.md) · [사용 안내서](./README.md) · [메인 컨트롤 타일](./tiles.md)

<div align="center" dir="ltr">

[English](../en/subscriptions.md) · [简体中文](../zh-Hans/subscriptions.md) · [繁體中文](../zh-Hant/subscriptions.md) · **한국어** · [Русский](../ru/subscriptions.md) · [فارسی](../fa/subscriptions.md)

</div>
