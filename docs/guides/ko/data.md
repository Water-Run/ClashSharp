[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 백업, 로그 및 통계

## 백업과 복원

**설정 › 데이터**에서는 세 가지 범위로 내보낼 수 있다.

| 범위 | 내용 | 가져오기 |
| :--- | :--- | :--- |
| **Clash# 설정만** | 앱 설정, 표시 기본 설정, 프록시 동작, 타일 배치. | 가능 |
| **Clash# 설정과 프록시 구성** | 위 항목에 구독 목록, 프로필, provider 파일을 더한다. | 가능 |
| **시스템 로그 SQLite** | 로그 데이터베이스. `sqlite3` 같은 도구로 본다. | 불가 |

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/backup.night.webp"><img src="../../assets/guide/ko/backup.day.webp" width="100%" alt="내보낼 백업 범위 선택"></picture>
</p>

백업에 구독 주소와 인증 정보가 들어 있을 수 있으므로 안전하게 보관하세요. Clash#는 가져오기 확인을 요청하기 전에 파일 구조를 검사합니다. 시작할 때 실행 구성을 확인할 수 없다면 먼저 데이터를 백업하고 기존 데이터를 보존한 채 다시 시작하는 옵션을 선택하세요. 기존 폴더는 별도로 옮겨지고 기본 설정을 담은 새 폴더가 만들어집니다.

먼저 현재 상태를 내보낸다. 설정만 가져오면 기존 구독과 프로필이 유지된다. 프록시 구성을 포함한 백업을 가져오면 구독, 프로필, 기록 전체가 교체되며 백업 이후 추가한 항목은 남지 않는다. 백업에는 트리거, 통계, MCP 서버의 스위치·권한·토큰이 포함되지 않는다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/statistics.night.webp"><img src="../../assets/screenshots/ko/statistics.png" width="49%" alt="통계"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/settings-data.night.webp"><img src="../../assets/screenshots/ko/settings-data.png" width="49%" alt="데이터 설정"></picture>
</p>

## 통계의 출처

백그라운드 연결 샘플링은 기본적으로 켜져 있으며, 30초마다 코어의 활성 연결을 읽어 로컬 데이터베이스에 기록한다. 간격은 **설정 › 프록시**에서 3초에서 300초까지 설정할 수 있다.

샘플링이므로 연결과 규칙 기록은 근삿값이다. 두 번의 샘플링 사이에 시작하고 끝난 연결은 기록이 남지 않으며, 규칙 적중 횟수는 실제로 일치한 횟수가 아니라 샘플링된 횟수이다. 간격을 줄이면 기록은 세밀해지지만 데이터베이스가 더 빨리 커진다. 샘플링을 끄면 새로운 연결, 트래픽, 규칙 기록을 남기지 않는다.

| 데이터 | 보관 기간 |
| :--- | :--- |
| 개별 연결 기록 | 90일, 이후 자동 삭제 |
| 총 트래픽, 일별 트래픽, 프로필·노드·규칙별 합계 | 직접 정리할 때까지 |

모든 기록은 이 컴퓨터에만 저장된다.

## 로컬 기록 정리

시스템 로그 페이지에서 정리하며, 실행하기 전에 정리될 항목 수를 보여 준다.

| 방식 | 작용 |
| :--- | :--- |
| **날짜 기준 정리** | 지정한 일수보다 오래된 로그, 연결, 트래픽 스냅숏, 노드 상태, 규칙 적중 기록을 삭제한다. 1일에서 3650일까지 설정할 수 있다. |
| **크기 기준 정리** | 가장 오래된 기록부터 삭제하고 데이터베이스를 압축하여 목표 크기 아래로 줄이려 한다. |
| **개수 기준 정리** | 로그 개수만 제한하며 통계에는 영향이 없다. |
| **모두 정리** | 위의 기록을 모두 삭제한다. |

## 설정 복원과 데이터 지우기

**모든 설정 복원**은 설정만 기본값으로 되돌린다. 프로필, 구독, 트리거, 로그, 통계는 유지된다.

**모든 데이터 지우기**는 위의 내용을 모두 삭제하고 앱을 다시 시작하며 되돌릴 수 없다. 보관할 내용은 먼저 내보낸다.

프로필 버전 기록에 관한 자세한 내용은 [구독, 프로필 및 노드](./subscriptions.md)를 참고한다.

제거하기 전에 보관할 내용에 관한 자세한 내용은 [설치, 업데이트 및 제거](./installer.md)를 참고한다.

---

[중국 본토 특화 기능](./regions.md) · [사용 안내서](./README.md) · [자주 묻는 질문](./faq.md)

<div align="center" dir="ltr">

[English](../en/data.md) · [简体中文](../zh-Hans/data.md) · [繁體中文](../zh-Hant/data.md) · **한국어** · [Русский](../ru/data.md) · [فارسی](../fa/data.md)

</div>
