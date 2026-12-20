[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 백업, 로그 및 통계

**설정 › 데이터**는 Clash# 설정을 하나의 파일로 내보내며, 프록시 구성과 구독을 함께 포함할 수 있고, 다시 가져올 수 있다. 로그는 SQLite 데이터베이스로 따로 내보낸다. 트래픽, 연결, 노드 상태, 규칙 일치 통계는 프로필, 노드, 시간별로 로컬에 보관되며, 삭제하기 전에 정리 미리 보기를 제공한다. 개별 연결의 원본 기록은 90일간 보관한 뒤 자동으로 삭제하며, 전체·일별 트래픽과 프로필, 노드, 규칙별 통계는 직접 정리할 때까지 유지한다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/backup.night.webp"><img src="../../assets/guide/ko/backup.day.webp" width="100%" alt="내보낼 백업 범위 선택"></picture>
</p>

백업에 구독 주소와 인증 정보가 들어 있을 수 있으므로 안전하게 보관하세요. Clash#는 가져오기 확인을 요청하기 전에 파일 구조를 검사합니다. 시작할 때 실행 구성을 확인할 수 없다면 먼저 데이터를 백업하고 기존 데이터를 보존한 채 다시 시작하는 옵션을 선택하세요. 기존 폴더는 별도로 옮겨지고 기본 설정을 담은 새 폴더가 만들어집니다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/statistics.night.webp"><img src="../../assets/screenshots/ko/statistics.png" width="49%" alt="통계"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/settings-data.night.webp"><img src="../../assets/screenshots/ko/settings-data.png" width="49%" alt="데이터 설정"></picture>
</p>

---

[중국 본토 특화 기능](./regions.md) · [사용 안내서](./README.md) · [자주 묻는 질문](./faq.md)

<div align="center" dir="ltr">

[English](../en/data.md) · [简体中文](../zh-Hans/data.md) · [繁體中文](../zh-Hant/data.md) · **한국어** · [Русский](../ru/data.md) · [فارسی](../fa/data.md)

</div>
