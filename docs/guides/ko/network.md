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

## 시스템 프록시와 투명 프록시

두 방식의 차이는 트래픽의 경로를 누가 정하느냐에 있다. 시스템 프록시는 Windows 프록시 설정에 주소를 기록하며, 이를 사용할지는 각 프로그램이 스스로 정한다. 투명 프록시는 가상 네트워크 어댑터를 만들고 라우팅을 인계한다. 프로그램이 협조할 필요도 없고, 알아차리지도 못한다.

| | 시스템 프록시 | 투명 프록시(TUN) |
| :--- | :--- | :--- |
| **적용 범위** | 브라우저처럼 시스템 프록시를 읽는 프로그램 | 컴퓨터 전체 |
| **코어가 실행되는 곳** | Clash#의 자식 프로세스 | Mihomo 서비스 |
| **로컬 혼합 포트** | `127.0.0.1:10000`에서 수신 대기 | 수신 대기하지 않음 |
| **DNS** | 시스템 이름 확인을 바꾸지 않음 | 53번 포트로 가는 쿼리를 코어가 처리 |
| **항상 우회** | `localhost`, `127.*`, `[::1]`, 점이 없는 로컬 이름 | 프로필의 규칙이 결정 |

> [!IMPORTANT]
> 투명 프록시가 실행 중일 때는 `127.0.0.1:10000`을 사용할 수 없다. 프로그램에 이 주소를 직접 입력했다면 직접 연결로 되돌리거나 투명 프록시를 끈다.

## Clash#가 덮어쓰는 프로필 항목

코어를 시작할 때 Clash#는 현재 프로필을 바탕으로 별도의 실행 구성을 만든다. 원본 파일은 바꾸지 않는다. 다음 항목은 앱이 정하며, 프로필에 있는 같은 설정은 적용되지 않는다.

| 항목 | 값 |
| :--- | :--- |
| `mode` | 선택한 모드를 따른다. 대기는 `direct`, 규칙 기반 인계는 `rule`, 전체 인계는 `global`이다. |
| `mixed-port` | **설정 › 프록시**에서 가져온다. |
| `allow-lan` · `bind-address` | 항상 `false`와 `127.0.0.1`이다. 로컬 네트워크의 다른 기기는 이 컴퓨터를 프록시로 사용할 수 없다. |
| `external-controller` · `secret` | 앱이 생성하며 이 컴퓨터에서만 접근할 수 있다. |
| `log-level` | 항상 `info`이다. |
| `tun` | 투명 프록시가 켜져 있을 때만 기록한다. |

투명 프록시는 비어 있는 DNS 설정에 `fake-ip` 모드와 기본 업스트림 등을 채우고 별도의 `dns.listen` 수신 설정을 제거한다. 시스템 프록시 모드에서는 DNS가 루프백 주소에서만 수신한다. 변경 사항은 실행 구성에만 적용된다.

## 신경 쓸 필요 없는 복구

| 상황 | Clash#가 하는 일 |
| :--- | :--- |
| 앱을 종료함 | 코어를 중지하고, Clash#가 소유한 시스템 프록시를 복원한다(설정 가능). |
| 앱이 충돌함 | 복구 프로세스가 즉시 시스템 프록시를 복원한다. |
| Windows가 먼저 종료됨 | 남은 설정을 다음 실행 때, 시작 시 정리를 등록했다면 로그인 시점에 감지하여 정리한다. |
| 코어가 예기치 않게 중지됨 | 알림이 표시되고, 서비스가 정해진 횟수 안에서 코어를 다시 시작한다. |
| 인계를 확인할 수 없음 | 실패한 변경은 적용된 것으로 간주하지 않고 보존하여 보고하며, 다음 동작에서 해결된다. |

복원하려면 어떤 값이 Clash#의 것인지 구분해야 한다. 인계하기 전에 Clash#는 프록시 주소, 예외 목록, 자동 구성 스크립트(PAC)를 포함한 Windows 프록시 설정의 원래 값을 기록하고, 이어서 자신이 쓴 값을 기록한다. 복원할 때는 항목별로 비교한다. Clash#가 쓴 값 그대로면 원래 값으로 되돌리고, 사용자나 다른 프로그램이 바꾼 값이면 건드리지 않는다.

앱이 실행되는 동안 별도의 복구 프로세스가 앱이 끝나기를 기다린다. 정상적으로 종료하면 복구 프로세스는 아무 일도 하지 않는다. 앱이 충돌하거나 강제로 종료되면 복구 프로세스가 설정을 복원한다. 로그아웃하거나 시스템을 종료할 때는 Windows가 두 프로세스를 모두 끝내므로, Clash#는 세션 종료 통지를 받는 즉시 복원한다. 이때 처리하지 못한 것은 로그인 시 복구 작업이나 다음 실행에서 처리한다.

투명 프록시의 코어가 예기치 않게 중지되면 서비스는 0.25초, 1초, 3초를 차례로 기다린 뒤 한 번씩 다시 시작한다. 세 번을 모두 쓰면 재시도를 멈추고 실패를 보고하며, 끝없이 반복하지 않는다.

## 시작 점검과 네이티브 보정

프록시 모드를 시작하기 전에 Clash#는 외부 mihomo 프로세스, 사용 중인 포트, Windows 수동 프록시, 다른 TUN·VPN 어댑터를 점검하고, 안전하게 처리할 수 있는 항목에는 수정을 제공한다. **설정 › Windows 통합**는 시스템 프록시를 읽지 않는 WSL, 터미널, Microsoft Store 앱을 각각 진단하고, 항목별로 보정을 적용하거나 되돌린다.

| 점검 결과 | 사용할 수 있는 동작 |
| :--- | :--- |
| 다른 mihomo 코어가 실행 중입니다 | **프로세스 끝내기**. 그 코어를 사용하는 연결이 끊기므로, 가능하면 원래 클라이언트에서 정상적으로 종료한다. |
| 프록시 포트가 사용 중입니다 | **다시 확인**. 먼저 포트를 사용하는 프로그램을 닫거나 **설정 › 프록시**에서 포트를 바꾼다. |
| Windows 수동 프록시가 켜져 있습니다 | **프록시 끄기**. |
| 다른 TUN 또는 VPN 어댑터가 있습니다 | 알리기만 한다. 끌지는 사용자가 정하며, Clash#는 이 어댑터를 건드리지 않는다. |

시작 점검에서 구독과 서비스, 로그인 시 복구와 남아 있는 프록시 설정을 확인한다. 특정 종류의 앱에서만 연결 문제가 생기면 Windows 통합에서 해당 항목을 점검한다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/guide.night.webp"><img src="../../assets/guide/ko/guide.day.webp" width="100%" alt="시작할 때 확인하는 네 항목"></picture>
</p>

터미널 설정을 수정해도 기존 `NO_PROXY` 예외는 유지됩니다. `*`가 있으면 모든 주소가 프록시를 우회합니다. 변경 후 터미널을 다시 여세요. 로컬 프록시 연결은 WSL 1과 미러링 네트워크에서 지원됩니다. NAT를 감지하거나 네트워크 모드를 확인할 수 없으면 연결 설정을 그대로 둡니다.

| 대상 | 보정을 적용할 때 바뀌는 것 |
| :--- | :--- |
| **터미널** | 현재 사용자의 `HTTP_PROXY`, `HTTPS_PROXY`, `ALL_PROXY`를 로컬 혼합 포트로 설정하고, `NO_PROXY`에 로컬 주소를 추가한다. |
| **WSL** | 위 변수에 더해 `WSLENV`를 기록하여 Linux 환경으로 전달한다. |
| **Microsoft Store** | 스토어 앱에 루프백 예외를 추가한다. 스토어에만 적용되며 다른 앱은 허용하지 않는다. |

보정을 되돌리면 각 변수는 적용하기 전의 값으로 돌아간다. 투명 프록시가 켜져 있으면 터미널과 WSL 보정은 필요하지 않다. 이때 적용을 누르면 이전에 기록한 환경 변수를 제거한다. 그 변수가 가리키는 포트가 더는 수신 대기하지 않기 때문이다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/bridge.night.webp"><img src="../../assets/guide/ko/bridge.day.webp" width="100%" alt="Windows 통합의 네트워크 복구 항목"></picture>
</p>

<details>
<summary>전체 창 보기</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/settings-startup.night.webp"><img src="../../assets/screenshots/ko/settings-startup.png" width="100%" alt="시작 설정"></picture>
</p>

</details>

트레이 색상과 알림 단계에 관한 자세한 내용은 [알림과 시스템 트레이](./desktop.md)를 참고한다.

충돌, 남아 있는 프록시 설정, 호환되지 않는 프로필의 처리 방법에 관한 자세한 내용은 [자주 묻는 질문](./faq.md)을 참고한다.

---

[알림과 시스템 트레이](./desktop.md) · [사용 안내서](./README.md) · [모양과 언어](./appearance.md)

<div align="center" dir="ltr">

[English](../en/network.md) · [简体中文](../zh-Hans/network.md) · [繁體中文](../zh-Hant/network.md) · **한국어** · [Русский](../ru/network.md) · [فارسی](../fa/network.md)

</div>
