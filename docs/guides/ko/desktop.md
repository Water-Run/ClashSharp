[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 알림과 시스템 트레이

기본 창을 닫은 뒤에도 작업 표시줄 시계 옆 아이콘에서 상태를 확인하고 모드를 바꾸거나 창을 다시 열 수 있다.

## 알림 영역

작업 표시줄 시계 옆의 Clash# 아이콘을 마우스 오른쪽 단추로 클릭해 상태, 모드, 페이지 메뉴를 연다. 아이콘이 숨겨져 있으면 먼저 위쪽 화살표를 누른다. Windows가 그리는 메뉴는 어두운 바탕 화면에서도 밝게 표시될 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/popups.night.webp"><img src="../../assets/guide/ko/popups.day.webp" width="100%" alt="시계 옆의 Clash# 아이콘에서 상태, 모드, 페이지 메뉴 열기"></picture>
</p>

**설정 › 작업 표시줄 트레이**에서 ‘트레이 색상 상태 표시 사용’을 켜면 아이콘 색으로 현재 상태를 알 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/states.night.png"><img src="../../assets/guide/ko/states.day.png" width="100%" alt="인계 전 회색, 시스템 프록시 녹색, TUN 보라색"></picture>
</p>

TUN이 작동 중이면 보라색이 우선한다. 현재 상태를 확인할 수 없을 때도 회색이 표시된다. 상태 메뉴에서 모드와 트래픽을 확인할 수 있다.

<table>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="회색 트레이 아이콘" /></td><td><strong>사용 안 함 또는 대기</strong><br>코어와 모드를 확인한다. 대기 중에도 코어는 실행될 수 있다.</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="초록색 트레이 아이콘" /></td><td><strong>시스템 프록시</strong><br>Windows 시스템 프록시가 동작한다. 자체 프록시 설정을 쓰는 앱은 별도 설정이 필요할 수 있다.</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="보라색 트레이 아이콘" /></td><td><strong>투명 프록시</strong><br>TUN이 동작한다. 투명 프록시 타일에서 실행 상태를 확인한다.</td></tr>
</table>

모드 메뉴에서 경로를 바꾸거나 페이지 메뉴에서 원하는 화면으로 이동한다. 자주 쓰는 명령은 메뉴 위쪽에 배치할 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/traysettings.night.webp"><img src="../../assets/guide/ko/traysettings.day.webp" width="100%" alt="트레이 메뉴 항목과 순서 편집"></picture>
</p>

트레이 메뉴에는 상태, 모드 전환, 페이지 이동, 투명 프록시, 설정, 안전하게 종료의 여섯 가지 기능이 있으며 기본적으로 모두 표시된다. ‘표시할 기능’에서 선택을 해제하면 숨길 수 있고, 하나 이상은 남겨야 한다. 옵션을 마우스 오른쪽 단추로 클릭하거나 <kbd>Shift</kbd>+<kbd>F10</kbd>을 누르면 순서를 바꿀 수 있다.

기본 설정에서는 창을 닫아도 코어가 계속 실행된다. 작업 표시줄의 숨겨진 아이콘을 열고 Clash#을 두 번 클릭하면 창이 다시 나타난다. 프로그램을 끝내려면 **안전하게 종료**를 선택한다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/return.night.webp"><img src="../../assets/guide/ko/return.day.webp" width="100%" alt="창을 닫고 알림 영역에서 다시 열기"></picture>
</p>

닫기 단추의 동작은 **설정 › 작업 표시줄 트레이**의 ‘기본 창 닫기’에서 정한다.

| 옵션 | 동작 |
| :--- | :--- |
| **트레이로 최소화** | 기본값. 창만 닫히고 프록시는 계속 실행된다. |
| **종료 전 확인** | 확인한 뒤 종료한다. |
| **바로 종료** | 묻지 않고 즉시 종료한다. |

시스템 프록시는 앱이 종료되면 작동하지 않는다. 어떤 옵션을 선택하든 종료할 때는 먼저 코어를 중지하고 시스템 프록시를 복원한다. ‘종료 시 시스템 프록시 복원’을 끈 경우는 예외이다.

## 알림

알림은 Windows를 통해 전송된다. 배너와 알림 센터의 표시 방식은 Windows 설정을 따른다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/toast.night.webp"><img src="../../assets/screenshots/ko/toast.png" width="498" alt="Clash#가 보낸 Windows 알림"></picture>
</p>

Clash#는 무엇이 바뀌었는지, 어떤 대상에 관한 것인지, 다음에 무엇을 하면 되는지를 알려 주고, 그 밖에는 조용히 있는다. ‘시스템 알림 사용’이 전체 스위치이며, 단계로 알림의 양을 정한다.

| 단계 | 알림을 받는 경우 |
| :--- | :--- |
| **중대한 문제만** | 코어가 예기치 않게 중지됨, 투명 프록시 서비스를 사용할 수 없게 됨, 인계를 적용하거나 확인하지 못함, 시작 점검에서 조치가 필요함, 현재 구독이 만료되었거나 데이터를 모두 사용함. |
| **기본** | 위 항목에 더해 모드와 투명 프록시 변경, 프로필·노드 선택, 가져오기·업데이트 실패, 테스트 시간 초과, 트리거 메시지, 3일 안에 만료되거나 데이터를 90% 사용한 현재 구독. |
| **더 많이** | 위 항목에 더해 가져오기·업데이트·내보내기·설정 저장 성공. |

구독 알림은 단계마다 한 번만 보내며, 갱신하거나 데이터가 초기화되면 다시 시작한다. 실패 알림에는 페이지에 표시되는 것과 같은 원인과 지원 코드가 들어 있어, 창을 열지 않고도 이유를 알 수 있다. 수동적인 점검, 취소된 동작, 샘플링은 알리지 않는다.

Clash#가 앞에 표시되어 있을 때는 중요한 결과를 창 안에 표시하고 Windows 알림을 다시 보내지 않는다. 그래서 같은 동작이라도 그때 창이 보였는지에 따라 알림이 오기도 하고 오지 않기도 한다.

알림이 전혀 오지 않으면 세 곳을 차례로 확인한다. Clash#의 ‘시스템 알림 사용’, Windows **설정 › 시스템 › 알림**의 Clash# 스위치, 그리고 Windows의 방해 금지와 집중 모드이다. 뒤의 두 가지는 Windows가 관리하며, Clash#는 이를 우회하지 않는다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/notify.night.webp"><img src="../../assets/guide/ko/notify.day.webp" width="100%" alt="알림 수준 선택 및 내용 펼치기"></picture>
</p>

<details>
<summary>전체 창 보기</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/settings-notifications.night.webp"><img src="../../assets/screenshots/ko/settings-notifications.png" width="100%" alt="알림 설정"></picture>
</p>

</details>

## 설계된 대로 사용하는 Windows 메커니즘

| Windows 메커니즘 | Clash#가 하는 일 |
| :--- | :--- |
| **Fluent 디자인과 소재** | 네이티브 WinUI 3 컨트롤과 Fluent 아이콘. 시스템의 밝은/어두운 테마, 시스템 강조 색, 고대비 테마, 텍스트 크기 조정을 따른다. |
| **알림** | 전체 스위치와 세 단계를 갖춘 실제 Windows 알림이며, 클릭하면 앱으로 돌아온다. Windows 자체의 권한과 집중 모드 설정이 항상 우선한다. |
| **알림 영역** | 현재 상태를 색으로 나타내는 트레이 아이콘과 자주 쓰는 동작의 메뉴. |
| **시작 프로그램** | 로그인 시 실행은 Windows의 시작 등록을 사용한다. 별도의 로그인 시 정리 작업은 앱을 기다리지 않고 프록시를 복원할 수 있다. |
| **서비스** | 투명 프록시는 서비스 제어 관리자가 관리하는 Windows 서비스에서 실행되며, 코어를 감독하고 자동으로 다시 시작한다. |
| **자격 증명 보호** | Agent 액세스 토큰은 Windows 데이터 보호(DPAPI)로 암호화하여 저장하며, 현재 Windows 계정만 복호화할 수 있다. |
| **프로세스 수명** | 자식 프로세스는 작업 개체에 속하므로, 앱이 종료된 뒤 코어가 남지 않는다. |
| **Windows 프록시 설정** | 시스템 프록시를 인계하고, 바꾸었던 값을 그대로 되돌려 놓는다. |
| **MSIX 패키징** | 앱 ID, 사용자별 등록 및 시작 메뉴 항목을 제공한다. |
| **언어** | 즉시 전환되는 여덟 가지 인터페이스 언어이며, 오른쪽에서 왼쪽으로 쓰는 페르시아어도 포함한다. |

시스템 프록시, 투명 프록시, 복구 과정에 관한 자세한 내용은 [프록시 모드와 네트워크 복구](./network.md)를 참고한다.

조건에 따라 알림을 자동으로 보내는 방법에 관한 자세한 내용은 [트리거](./triggers.md)를 참고한다.

---

[메인 컨트롤 타일](./tiles.md) · [사용 안내서](./README.md) · [프록시 모드와 네트워크 복구](./network.md)

<div align="center" dir="ltr">

[English](../en/desktop.md) · [简体中文](../zh-Hans/desktop.md) · [繁體中文](../zh-Hant/desktop.md) · **한국어** · [Русский](../ru/desktop.md) · [فارسی](../fa/desktop.md)

</div>
