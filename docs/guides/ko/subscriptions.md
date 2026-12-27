[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 구독, 프로필 및 노드

구독에서 프로필을 가져오면 현재 프로필이 그룹과 규칙을 결정한다. 수동으로 선택한 노드는 해당 그룹을 통과하는 트래픽에만 적용된다.

## 시작하기

1. **프록시 › 링크**에서 구독을 추가한다. 다운로드와 검증 중에는 두 추가 버튼이 모두 비활성화된다. 실패하면 같은 링크에서 가져오기를 재시도할 수 있다.
2. **프록시 › 프로필**에서 가져온 프로필을 선택해 현재 프로필로 설정한다.
3. **메인 컨트롤**에서 **규칙 기반 인계**를 선택한다.
4. **프록시 › 노드**에서 노드를 선택한다. 선택 전에 지연 시간 측정을 실행할 수 있다.

**프로필** 또는 **링크**에 Clash, Clash Verge, Clash Nyanpasu의 `install-config` 링크를 붙여 넣을 수 있다. 처음 확인하면 구독 주소와 제안된 이름이 표시된다. 대상 사이트를 확인한 뒤 다시 눌러야 다운로드가 시작된다.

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

## 정책 그룹

규칙은 연결을 어느 정책 그룹에 맡길지 정하고, 그룹은 어떤 노드를 사용할지 정한다. 규칙은 위에서 아래로 비교하며 처음 일치한 곳에서 멈춘다. 따라서 순서는 내용만큼 중요하다.

| 유형 | 노드를 정하는 주체 |
| :--- | :--- |
| **수동 선택** | 사용자가 정한다. 선택은 프로필별로 저장되며 다시 시작해도 유지된다. |
| **지연 시간 검사** | 코어가 정기적으로 검사하여 지연 시간이 가장 짧은 노드를 사용한다. |
| **장애 조치** | 순서대로 사용할 수 있는 첫 번째 노드를 사용한다. |
| **부하 분산** | 연결을 여러 노드에 나눈다. |

**지연 시간 검사** 및 **장애 조치** 그룹에서 목록 옆의 압정 아이콘을 누르면 현재 노드가 고정된다. 빗금이 그어진 압정을 누르면 자동 선택이 재개된다. 노드를 사용할 수 없을 때는 고정한 노드와 실제 경로가 다를 수 있다.

코어가 실행 중이면 노드마다 `https://www.gstatic.com/generate_204`에 요청을 보내 HTTP 204 응답을 확인한다. 코어가 중지된 상태에서는 노드 서버까지의 TCP 연결 시간을 잰다. 각 요청의 제한 시간은 3초이며 한 노드가 시간 초과되어도 다른 결과는 유지된다. 특정 사이트에 접속할 수 있는지 확인하려면 메인 컨트롤에서 연결 테스트를 실행한다.

## 구독 다운로드 다시 시도

로컬 서버는 `Atlas` 구독의 첫 요청에 HTTP 503을 반환한다. 서버가 복구되면 기존 항목에서 **가져오기 재시도**를 누른다. 다운로드와 검증이 끝나면 프로필에 새 항목이 나타난다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/import.night.webp"><img src="../../assets/guide/ko/import.day.webp" width="100%" alt="구독 요청에서 503 응답 후 가져오기 성공"></picture>
</p>

링크 페이지에는 실패한 이유가 표시된다. 자주 나타나는 경우는 다음과 같다.

| 메시지 | 처리 방법 |
| :--- | :--- |
| 구독 서버가 접근을 거부함 | 링크, 권한, 구독 만료일을 확인한다. |
| 구독 링크가 만료되었거나 존재하지 않음 | 제공업체에서 새 링크를 받는다. |
| 구독 요청이 너무 많음 | 나중에 다시 시도한다. 업데이트 간격을 줄이면 오히려 나빠진다. |
| UTF-8로 읽을 수 없음 | 링크가 Clash / Mihomo 구성이 아니라 웹 페이지나 다른 형식을 반환했을 가능성이 크다. |
| 보안 연결을 설정할 수 없음 | 먼저 시스템 시간을 확인한다. 시간이 틀리면 인증서 검증에 실패한다. |

구독은 먼저 Windows 시스템 프록시로 내려받는다. 시스템 프록시가 이 컴퓨터를 가리키는데 연결을 거부하면 직접 연결로 다시 시도하므로, 코어가 실행 중이 아니어도 구독을 업데이트할 수 있다. 구독 하나의 크기는 최대 4 MB이다.

## 자동 업데이트와 버전 기록

‘자동 업데이트’와 ‘업데이트 간격’은 구독마다 따로 설정한다. 간격은 1시간에서 8760시간까지이다. 앱이 실행되는 동안 15분마다 업데이트할 때가 된 구독이 있는지 확인한다. 업데이트에 실패하면 5분 뒤에 다시 시도하고, 그 뒤로 간격을 두 배씩 늘려 최대 6시간까지 기다린다.

서버가 HTTP 429 또는 503 응답과 함께 유효한 `Retry-After` 값을 보내면 대기 시간이 최대 24시간까지 늘어날 수 있다. **링크**에 다음 자동 확인이 가능한 가장 이른 시각이 표시된다. 수동으로 다시 시도할 수도 있다.

적용될 설정이 이전과 같고 네트워크 상태가 확인되면 Clash#은 실행 중인 코어와 기존 연결을 유지한다. 다운로드가 불완전하거나 기본 프록시 경로가 사라지는 경우 이전 버전을 유지한다.

새 프로필은 먼저 내려받고 검증하며, 모두 통과해야 기존 프로필을 대체한다. 도중에 실패해도 사용 중인 프로필에는 영향이 없다. 프로필마다 최대 20개의 버전을 보관한다. 프로필 페이지에서 프로필 기록을 열고 노드 수와 규칙 수를 보고 구분하여 복원한다.

구독 링크가 없으면 파일에서 가져오거나 YAML 파일을 프로필 페이지로 끌어다 놓는다.

로컬 프로필에 `type: file`이 있으면 먼저 기본 YAML 파일을 선택한다. 참조하는 노드나 규칙 파일은 함께 선택하거나 **참조 파일 선택**을 눌러 폴더별로 추가할 수 있다. 기본 프로필을 포함해 파일은 최대 64개까지 선택할 수 있다. 선택한 파일만 읽으며 노드와 규칙은 프로필 안에 저장된다. 원격 구독은 로컬 제공자 파일을 읽을 수 없다.

투명 프록시를 사용할 때는 프로필을 적용할 때마다 앱이 HTTP로 노드 목록을 내려받아 검증한다. 공개 주소의 YAML 목록을 사용해야 한다. 전체 목록의 크기 제한은 4 MiB이며 다운로드 제한 시간은 총 30초다. 노드 페이지에서 HTTP 공급자를 하나씩 새로 고칠 수 있다. TUN을 사용하는 동안 앱에서 15분마다 업데이트할 공급자를 확인한다. 공급자의 `interval`은 초 단위이며, 생략하거나 0으로 지정하면 개별 자동 업데이트를 하지 않는다. 업데이트에 실패하면 이전 목록을 계속 사용한다. 암호화된 목록, 다른 형식 또는 전용 다운로드 프록시가 필요하면 시스템 프록시 모드를 사용한다.

## 다른 클라이언트에서 옮기기

다른 클라이언트에서 옮길 때는 기존 설정과 구독을 보관한다. 가져온 프로필을 확인한 뒤 이전 클라이언트를 종료하고 포트, 시스템 프록시와 TUN 상태를 다시 확인한다. 두 클라이언트가 동시에 트래픽을 처리하면 충돌할 수 있다.

## 일상적인 사용

Clash#는 시작할 때마다 시작 안내를 표시하여 구독, 투명 프록시 서비스, 시작 시 복원, 남은 프록시 설정의 점검 결과를 요약한다. 이 안내는 **설정 › 시작**에서 끌 수 있다.

로컬 혼합 포트의 기본값은 `10000`이며 HTTP와 SOCKS가 함께 사용한다. **설정 › 프록시**에서 바꿀 수 있다. 코어가 대기 상태이거나 시스템 프록시로 인계할 때는 시스템 프록시를 읽지 않는 프로그램이 `127.0.0.1:10000`을 직접 사용할 수 있다. 투명 프록시가 실행 중이면 이 포트는 수신 대기하지 않으며, 프로그램에 아무 설정도 필요하지 않다.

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

모드, 시스템 프록시, 투명 프록시에 관한 자세한 내용은 [프록시 모드와 네트워크 복구](./network.md)를 참고한다.

트래픽, 연결, 규칙 적중 기록에 관한 자세한 내용은 [백업, 로그 및 통계](./data.md)를 참고한다.

---

[설치, 업데이트 및 제거](./installer.md) · [사용 안내서](./README.md) · [메인 컨트롤 타일](./tiles.md)

<div align="center" dir="ltr">

[English](../en/subscriptions.md) · [简体中文](../zh-Hans/subscriptions.md) · [繁體中文](../zh-Hant/subscriptions.md) · **한국어** · [Русский](../ru/subscriptions.md) · [فارسی](../fa/subscriptions.md)

</div>
