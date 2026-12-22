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

## 권한

여덟 가지 권한은 서로 독립적이며 언제든지 조정할 수 있다. 변경 내용은 **변경 적용**을 누른 뒤에 적용된다. 이미 연결된 클라이언트도 다음 호출부터 새 권한으로 검사한다.

| 권한 | 허용하는 작업 |
| :--- | :--- |
| **상태 읽기** | 앱, 코어, 프록시의 현재 상태를 본다. 기본으로 선택되는 유일한 권한이다. |
| **구성 읽기** | 설정과 프로필 요약을 본다. 비밀번호 같은 민감한 내용은 포함하지 않는다. |
| **구성 수정** | 설정이나 프로필을 저장한다. 네트워크에 영향을 주는 변경에는 ‘프록시 상태 제어’도 필요하다. |
| **진단 읽기** | 이번 실행의 민감 정보를 가린 로그를 읽는다. |
| **기록 요약 읽기** | 프로필 버전, 로그 시각, 트래픽 합계를 본다. 로그 본문은 포함하지 않는다. |
| **기록 세부 정보 읽기** | 지정한 버전의 요약과 로그 본문을 읽는다. |
| **민감한 구성 읽기** | 원본 프로필을 읽는다. 비밀번호가 들어 있을 수 있다. 해당하는 읽기 권한도 함께 필요하다. |
| **프록시 상태 제어** | 모드를 전환하고, 프로필을 활성화하고, 노드를 선택한다. |

> [!CAUTION]
> ‘프록시 상태 제어’를 허용하기 전에 한 가지를 생각해 본다. Agent 자신도 이 프록시를 거쳐 인터넷에 연결하는 경우가 많다. Agent가 프록시를 끄고 나면 다시 켤 기회가 없을 수도 있다.

## 접근 제어

- 서버는 이 컴퓨터에서만 수신 대기한다. 로컬 네트워크의 다른 기기는 연결할 수 없다.
- 모든 요청에는 토큰이 있어야 한다. 토큰은 Windows 데이터 보호로 암호화하여 저장한다. 유출이 의심되면 **토큰 교체**를 누른다. 이전 토큰은 즉시 무효가 된다.
- Agent는 MCP 서버의 스위치와 권한을 바꿀 수 없으므로 스스로 권한을 추가할 수 없다.
- 서버는 Clash#가 종료되면 함께 중지된다. 트레이에 있을 때는 계속 작동한다.
- 내보낸 백업에는 MCP의 스위치, 권한, 토큰이 들어 있지 않다.

Agent는 `20000` 포트에 연결하고 프록시는 `10000` 포트를 사용한다. 용도가 다르므로 서로 바꾸어 쓸 수 없다.

권한 조합, 실패 후 재시도, 연결 문제에 관한 자세한 내용은 [Connect an Agent to Clash#](../native-agent.md)(영어)를 참고한다.

Agent 없이 자동화하는 방법에 관한 자세한 내용은 [트리거](./triggers.md)를 참고한다.

---

[모양과 언어](./appearance.md) · [사용 안내서](./README.md) · [트리거](./triggers.md)

<div align="center" dir="ltr">

[English](../en/agent.md) · [简体中文](../zh-Hans/agent.md) · [繁體中文](../zh-Hant/agent.md) · **한국어** · [Русский](../ru/agent.md) · [فارسی](../fa/agent.md)

</div>
