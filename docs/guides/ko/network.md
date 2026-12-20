[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 프록시 모드와 네트워크 복구

## 모드

Clash#는 각 모드를 네트워크에 미치는 작용에 따라 명명한다.

| Clash# | 일반적인 이름 | 동작 |
| :--- | :--- | :--- |
| **사용 안 함** | 끄기 | 코어를 중지하고 시스템 프록시를 복원한다. |
| **대기** | 직접 연결 | 코어는 실행되며, 트래픽은 기본적으로 직접 연결된다. |
| **규칙 기반 인계** | 규칙 | 프로필의 규칙에 따라 트래픽을 분류한다. |
| **전체 인계** | 전역 | 모든 트래픽이 선택한 프록시를 거친다. |

투명 프록시(TUN)는 **설정 › 프록시**의 ‘투명 프록시’로 제어하며, 기본값은 켜짐이다. 켜져 있고 Mihomo 서비스를 사용할 수 있으면 인계는 TUN을 통해 이루어지며, 시스템 프록시를 읽지 않는 프로그램도 그 대상이 된다. Mihomo 서비스가 배포되지 않은 경우 인계는 Windows 시스템 프록시를 통해 이루어진다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/mode.night.webp"><img src="../../assets/guide/ko/mode.day.webp" width="100%" alt="대기에서 규칙 기반 인계로 전환 후 코어와 시스템 프록시 확인"></picture>
</p>

> [!CAUTION]
> 투명 프록시는 컴퓨터 전체의 라우팅과 DNS를 인계한다. Clash#는 ‘컴퓨터 한 대, 대화형 사용자 한 명’을 전제로 설계되었으며, 사용자 세션 간 트래픽 격리를 제공하지 않는다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/settings-proxy.night.webp"><img src="../../assets/screenshots/ko/settings-proxy.png" width="100%" alt="프록시 설정"></picture>
</p>

## 신경 쓸 필요 없는 복구

| 상황 | Clash#가 하는 일 |
| :--- | :--- |
| 앱을 종료함 | 코어를 중지하고, Clash#가 소유한 시스템 프록시를 복원한다(설정 가능). |
| 앱이 충돌함 | 복구 프로세스가 즉시 시스템 프록시를 복원한다. |
| Windows가 먼저 종료됨 | 남은 설정을 다음 실행 때, 시작 시 정리를 등록했다면 로그인 시점에 감지하여 정리한다. |
| 코어가 예기치 않게 중지됨 | 알림이 표시되고, 서비스가 정해진 횟수 안에서 코어를 다시 시작한다. |
| 인계를 확인할 수 없음 | 실패한 변경은 적용된 것으로 간주하지 않고 보존하여 보고하며, 다음 동작에서 해결된다. |

## 시작 점검과 네이티브 보정

프록시 모드를 시작하기 전에 Clash#는 외부 mihomo 프로세스, 사용 중인 포트, Windows 수동 프록시, 다른 TUN·VPN 어댑터를 점검하고, 안전하게 처리할 수 있는 항목에는 수정을 제공한다. **설정 › Windows 통합**는 시스템 프록시를 읽지 않는 WSL, 터미널, Microsoft Store 앱을 각각 진단하고, 항목별로 보정을 적용하거나 되돌린다.

시작 점검에서 구독과 서비스, 로그인 시 복구와 남아 있는 프록시 설정을 확인한다. 특정 종류의 앱에서만 연결 문제가 생기면 Windows 통합에서 해당 항목을 점검한다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/guide.night.webp"><img src="../../assets/guide/ko/guide.day.webp" width="100%" alt="시작할 때 확인하는 네 항목"></picture>
</p>

터미널 설정을 수정해도 기존 `NO_PROXY` 예외는 유지됩니다. `*`가 있으면 모든 주소가 프록시를 우회합니다. 변경 후 터미널을 다시 여세요. 로컬 프록시 연결은 WSL 1과 미러링 네트워크에서 지원됩니다. NAT를 감지하거나 네트워크 모드를 확인할 수 없으면 연결 설정을 그대로 둡니다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/bridge.night.webp"><img src="../../assets/guide/ko/bridge.day.webp" width="100%" alt="Windows 통합의 네트워크 복구 항목"></picture>
</p>

<details>
<summary>전체 창 보기</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/settings-startup.night.webp"><img src="../../assets/screenshots/ko/settings-startup.png" width="100%" alt="시작 설정"></picture>
</p>

</details>

[자주 묻는 질문](./faq.md)

---

[알림과 시스템 트레이](./desktop.md) · [사용 안내서](./README.md) · [모양과 언어](./appearance.md)

<div align="center" dir="ltr">

[English](../en/network.md) · [简体中文](../zh-Hans/network.md) · [繁體中文](../zh-Hant/network.md) · **한국어** · [Русский](../ru/network.md) · [فارسی](../fa/network.md)

</div>
