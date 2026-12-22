[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 중국 본토 특화 기능

중국 본토에서 Clash#를 사용하는 사람을 위한 선택적 표시 규범으로, **설정 › 중국 본토 특화 기능**에 있다. 인터페이스에 표시되는 내용만 바꾸며, 프로필, 로그, 검색, 복사한 텍스트, 내보낸 데이터는 변경하지 않는다. 이 기능은 네트워크 접근을 차단하지 않는다.

‘내장 심의 필터’에서 규범의 범위를 고르며, 뒤의 선택지는 앞의 선택지를 모두 포함한다.

| 선택지 | 인터페이스에 표시되는 내용 |
| :--- | :--- |
| **국기 대체만** | 대만이 중화인민공화국 국기로 표시되며, 홍콩과 마카오는 각자의 지역 깃발을 유지한다. |
| **국기 대체와 텍스트 보완만** | 지역 이름도 같은 규범을 따른다. 예: ‘중국 홍콩’, ‘중국 마카오’, ‘중국 타이완’. |
| **국기 대체, 텍스트 보완, 키워드 필터링** | 민감한 중국어 용어의 짧은 목록도 표시되는 텍스트에서 가려진다. |

기본값은 설치할 때 정해진다. 설치 프로그램은 Windows의 국가 또는 지역 설정에 따라 중국 본토이면 **국기 대체와 텍스트 보완만**, 그 밖의 지역이면 **사용 안 함**을 선택한다. 설치 옵션에서 Windows 지역 설정을 따르지 않도록 선택한 경우에도 사용 안 함이다. 이후 언제든지 여기에서 바꿀 수 있다.

별도의 스위치 ‘화면 텍스트에서 지정된 URL 가리기’는 내장 목록에 있는 주소도 가린다. 기본값은 꺼짐이다. 가려진 주소에도 정상적으로 접속할 수 있다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/region.night.webp"><img src="../../assets/guide/ko/region.day.webp" width="100%" alt="지역 이름과 국기 표시 방식 선택"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/settings-china.night.webp"><img src="../../assets/screenshots/ko/settings-china.png" width="100%" alt="중국 본토 특화 기능 설정"></picture>
</p>

## 표시와 데이터

이 기능은 저장된 데이터가 아니라 화면에 표시하기 직전의 텍스트를 처리한다. 그 결과는 다음과 같다.

- 검색은 원문을 기준으로 한다. 화면에 지역 이름이 보완되어 표시되어도 프로필에 있는 원래 이름으로 찾을 수 있다.
- 복사하거나 내보내면 원문을 얻으므로 다른 클라이언트에서 그대로 사용할 수 있다.
- 로그에는 원문이 남아 문제를 찾는 데 영향을 주지 않는다.
- 기능을 끄면 화면이 원래대로 돌아간다. 복원할 데이터가 없다.

노드 이름이나 깃발이 제공업체에서 받은 것과 다르면 구독을 의심하기 전에 먼저 이 설정을 확인한다.

인터페이스 언어와 테마에 관한 자세한 내용은 [모양과 언어](./appearance.md)를 참고한다.

지역 표시가 다른 경우 등에 관한 자세한 내용은 [자주 묻는 질문](./faq.md)을 참고한다.

---

[트리거](./triggers.md) · [사용 안내서](./README.md) · [백업, 로그 및 통계](./data.md)

<div align="center" dir="ltr">

[English](../en/regions.md) · [简体中文](../zh-Hans/regions.md) · [繁體中文](../zh-Hant/regions.md) · **한국어** · [Русский](../ru/regions.md) · [فارسی](../fa/regions.md)

</div>
