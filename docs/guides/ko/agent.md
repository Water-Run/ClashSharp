[Clash#](../../../README-ko.md) · [사용 안내서](./README.md)

# 동의 아래 연결하는 Agent (MCP)

로컬 MCP 서버는 Agent를 실제 상태, 설정, 프로필, 진단, 보관된 기록에 연결한다. 기본값은 꺼짐이며 루프백(`http://127.0.0.1:20000/mcp`)에서만 수신한다. 각 권한은 별도의 스위치이고, 프록시 제어에는 독립된 허가가 필요하며, Agent는 자신의 권한을 바꿀 수 없다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/ko/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/mcp.night.webp"><img src="../../assets/guide/ko/mcp.day.webp" width="100%" alt="MCP 서버 권한별 스위치"></picture>
</p>

1. **설정 › MCP 서버**에서 서버를 활성화하고 허용할 권한을 선택한다. 상태 읽기만 미리 선택되어 있다.
2. **변경 적용**을 선택하고 실제 상태가 **실행 중**인지 확인한다.
3. **클라이언트 구성 복사**로 엔드포인트와 인증 헤더를 Streamable HTTP를 지원하는 클라이언트에 설정한다. 복사한 내용은 Windows 클립보드 기록과 클라우드 동기화에서 제외된다.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/ko/settings-mcp.night.webp"><img src="../../assets/screenshots/ko/settings-mcp.png" width="100%" alt="MCP 서버 설정"></picture>
</p>

권한 조합과 문제 해결은 [연결 및 권한 가이드(영문)](../native-agent.md)를 참조한다.

---

[모양과 언어](./appearance.md) · [사용 안내서](./README.md) · [트리거](./triggers.md)

<div align="center" dir="ltr">

[English](../en/agent.md) · [简体中文](../zh-Hans/agent.md) · [繁體中文](../zh-Hant/agent.md) · **한국어** · [Русский](../ru/agent.md) · [فارسی](../fa/agent.md)

</div>
