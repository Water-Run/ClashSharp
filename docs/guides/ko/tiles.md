[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 메인 컨트롤 타일

메인 컨트롤에는 74개 타일 중 기본으로 12개가 표시된다. 코어 상태, 실시간 전송 속도, 누적 트래픽, 현재 노드, 지연 시간, 활성 연결, 구독 사용량과 만료일 등을 확인할 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/wall.night.webp"><img src="../../assets/guide/ko/wall.day.webp" width="100%" alt="기본 타일 12개"></picture>
</p>

속도 그래프에는 최근 측정값 60개가 표시된다. 이번 실행의 트래픽 타일을 옆에 두면 현재 속도와 실행 후 전송한 데이터 양을 함께 볼 수 있다. 구독 사용량은 구독 서버가 보내 온 정보를 기준으로 한다.

**정보** 타일을 누르면 세부 정보가 열린다. **동작** 타일로 연결을 테스트하거나 공인 IP를 조회하고 설정을 열 수 있다. **스위치**는 기능을 바로 켜고 끈다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/types.night.webp"><img src="../../assets/guide/ko/types.day.webp" width="100%" alt="정보, 동작, 스위치 타일 비교"></picture>
</p>

## 타일 이동

노드 타일을 누른 채 오른쪽으로 끌면 지연 시간과 활성 연결 타일이 차례로 자리를 내준다. 마우스 버튼을 놓으면 위치가 정해진다. 놓기 전에 <kbd>Esc</kbd>를 누르면 이동을 취소할 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/drag.night.webp"><img src="../../assets/guide/ko/drag.day.webp" width="100%" alt="노드 타일을 끌 때 옆 타일이 자리 이동"></picture>
</p>

## 타일 추가

**타일 편집**에서 `DNS`를 검색해 **DNS 모드**를 선택한 뒤 아래쪽의 **저장**을 누른다. 메인 컨트롤을 아래로 스크롤하면 마지막 줄에 열세 번째 타일이 보인다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/add.night.webp"><img src="../../assets/guide/ko/add.day.webp" width="100%" alt="타일 편집에서 DNS 모드를 선택하고 저장하면 메인 컨트롤에 추가된다."></picture>
</p>

## 세부 정보 보기와 연결 테스트

구독 사용량 타일을 클릭하면 사용량과 전체 한도, 남은 용량이 보인다. 여기에서 링크 페이지로 이동할 수 있다. 전송 속도와 세션 트래픽 타일은 통계로, 활성 연결은 연결로, DNS 모드는 프로필로 이어진다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/detail.night.webp"><img src="../../assets/guide/ko/detail.day.webp" width="100%" alt="구독 사용량 세부 정보에서 링크로 이동"></picture>
</p>

**연결 테스트**를 누르면 현재 네트워크 경로로 각 사이트를 확인한다. 예시에서는 Microsoft, GitHub, Baidu를 지정했다. 세 곳 모두 HTTP 200을 반환해 타일에 3/3이 표시된다. 결과를 클릭하면 해당 사이트만 다시 검사한다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/action.night.webp"><img src="../../assets/guide/ko/action.day.webp" width="100%" alt="연결 테스트에서 세 사이트 모두 HTTP 200 응답"></picture>
</p>

## 메인 컨트롤에서 기능 켜고 끄기

시스템 프록시 타일에는 현재 Windows 설정이 표시된다. 투명 프록시 타일은 클릭해서 켜거나 끌 수 있다. 변경 후에는 값 아래에 표시된 실행 상태로 적용 여부를 확인한다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/toggle.night.webp"><img src="../../assets/guide/ko/toggle.day.webp" width="100%" alt="투명 프록시 전환 및 실행 상태 확인"></picture>
</p>

시스템 프록시 상태와 스위치 8개를 세 줄로 배치했다. 연결 샘플링과 URL 텍스트 마스킹을 차례로 전환하면 타일의 글자와 배경색이 함께 바뀐다. 파란색은 Windows 강조색이다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/checks.night.webp"><img src="../../assets/guide/ko/checks.day.webp" width="100%" alt="연결 샘플링과 URL 텍스트 마스킹 전환"></picture>
</p>

## 고정 해제

지연 시간 타일을 마우스 오른쪽 단추로 클릭하고 **대시보드에서 고정 해제**를 선택한다. 다음 타일들이 빈자리를 채운다. 배치만 바뀌므로 타일 편집에서 다시 선택할 수 있다. 터치나 펜으로는 밀어서 스크롤하고 길게 눌러 메뉴를 연다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/unpin.night.webp"><img src="../../assets/guide/ko/unpin.day.webp" width="100%" alt="바로 가기 메뉴에서 지연 시간 타일 고정 해제"></picture>
</p>

## 타일 편집과 레이아웃

‘타일 편집’은 모든 타일을 보여 주는 네이티브 목록을 열며, 검색과 실시간 개수가 있다. 먼저 ‘레이아웃 템플릿’을 고른다. 기본, 확장, 간단히, 기술, 일반, 모든 타일 중에서 고르고, 원하는 타일을 켜거나 끄고, ‘모두 표시’와 ‘모두 숨기기’로 한꺼번에 바꾸거나 ‘추천 배치로 복원’으로 처음으로 돌아간다. ‘템플릿으로 저장’은 나만의 레이아웃을 보관하고, ‘선택한 템플릿 삭제’는 지우며, ‘기본 템플릿 복원’은 기본 제공 템플릿을 되살린다. 레이아웃과 템플릿은 내보내고 가져올 수 있는 설정에 포함된다.

**기술** 템플릿을 선택해 저장하면 타일이 21개로 늘어난다. 아래로 스크롤하면 나머지 항목이 보인다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/preset.night.webp"><img src="../../assets/guide/ko/preset.day.webp" width="100%" alt="타일 21개가 있는 기술 템플릿 적용"></picture>
</p>

여섯 가지 기본 제공 템플릿은 다음과 같다.

| 템플릿 | 타일 | 중점 |
| :--- | :--- | :--- |
| **기본** | 12 | 실시간 트래픽, 현재 노드, 구독, 인계 상태. |
| **확장** | 24 | 기본에 누적 트래픽, 공인 IP, 코어 상태, 노드 수와 규칙 수를 더한다. |
| **간단히** | 6 | 노드, 지연 시간, 프로필, 업로드·다운로드 속도, 구독 사용량. |
| **기술** | 21 | 코어, 서비스, 프록시 주소와 DNS 타일 6개. 문제를 찾을 때 적합하다. |
| **일반** | 12 | 연결 상태, 누적 트래픽, 구독, 앱 업데이트. |
| **모든 타일** | 74 | 전부 표시한다. |

템플릿은 최대 16개까지 저장할 수 있으며, 이름은 1자에서 40자까지이다.

기본 배치에 하나만 더할 수도 있다. `DNS`를 검색해 DNS 모드를 선택하면 개수가 12에서 13으로 바뀐다. **템플릿으로 저장**으로 이 조합에 `Work` 같은 이름을 붙인다. 메인 컨트롤에 적용하려면 편집기 아래의 **저장**을 누른다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/filter.night.webp"><img src="../../assets/guide/ko/filter.day.webp" width="100%" alt="DNS 모드 검색 및 템플릿 이름 입력"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/tiles-editor.night.webp"><img src="../../assets/screenshots/ko/tiles-editor.png" width="49%" alt="타일 편집기"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/tiles-technical.night.webp"><img src="../../assets/screenshots/ko/tiles-technical.png" width="49%" alt="기술 레이아웃"></picture>
</p>

<details>
<summary>타일 74개 모두 보기</summary>

스크롤하며 찍은 화면을 순서대로 연결했다. 속도와 메모리 사용량, 누적 트래픽은 각 구간을 캡처한 시점의 값이다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/grid.night.webp"><img src="../../assets/guide/ko/grid.day.webp" width="100%" alt="전송 속도, 연결, 구독, DNS, 알림 및 시스템 설정을 포함한 전체 타일"></picture>
</p>

</details>

트래픽, 연결, 통계 집계 방식에 관한 자세한 내용은 [백업, 로그 및 통계](./data.md)를 참고한다.

모드와 투명 프록시에 관한 자세한 내용은 [프록시 모드와 네트워크 복구](./network.md)를 참고한다.

---

[구독, 프로필 및 노드](./subscriptions.md) · [사용 안내서](./README.md) · [알림과 시스템 트레이](./desktop.md)

<div align="center" dir="ltr">

[English](../en/tiles.md) · [简体中文](../zh-Hans/tiles.md) · [繁體中文](../zh-Hant/tiles.md) · **한국어** · [Русский](../ru/tiles.md) · [فارسی](../fa/tiles.md)

</div>
