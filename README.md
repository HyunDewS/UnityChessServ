# UnityChessServ

[![Tests](https://github.com/HyunDewS/UnityChessServ/actions/workflows/tests.yml/badge.svg)](https://github.com/HyunDewS/UnityChessServ/actions/workflows/tests.yml)

[UnityChess](https://github.com/HyunDewS/UnityChess) 온라인 체스의 **실시간 게임 서버**입니다. C# `TcpListener`로 Unity 클라이언트와 바이너리 패킷을 주고받으며 로비, 방, 대국, 체스 시계, 재접속을 처리합니다.
계정과 대국 결과 저장, ELO 계산은 [Spring API](https://github.com/HyunDewS/UnityChessAPI)에 맡기고, 이 서버는 실시간 처리만 담당합니다.

시연 영상: https://youtu.be/aNNcYJQzadI

```mermaid
flowchart LR
    C["Unity 클라이언트"] <-- "TCP 8080<br/>바이너리 패킷" --> S["UnityChessServ"]
    S -- "HTTP 8888<br/>JSON + 사용자 JWT" --> A["Spring API"]
    A --> D[("PostgreSQL")]
```

## 맡은 일

- **접속과 인증:** 로그인/회원가입/로그아웃을 Spring API에 대신 요청하고, 로그인 때 받은 사용자 JWT를 세션에 보관해 이후 API 호출에 붙입니다. 같은 계정이 다시 로그인하면 이전 연결을 정리하고 새 연결로 바꿉니다.
- **로비와 방:** 방 목록을 로비 유저에게 변경될 때마다 푸시, 공개/비공개(비밀번호) 방, 준비와 시작, 호스트가 나가면 게스트에게 호스트 이전.
- **대국:** 클라이언트가 보낸 수를 규칙 엔진으로 다시 검증하고, 합법이면 양쪽에 전달, 아니면 거절하면서 현재 보드 상태를 다시 보냅니다. 색은 무작위 배정입니다.
- **체스 시계:** 무제한, 3분+2초, 5분, 10분, 15분+10초. 시간 초과는 패배, 단 상대에게 메이트할 기물이 없으면 무승부(FIDE).
- **대국 종료:** 체크메이트, 스테일메이트, 50수 규칙, 3회 반복, 기물 부족, 기권, 무승부 합의, 시간 초과, 대국 중 나가기. 결과를 Spring에 보내 ELO와 기보를 저장하고 양쪽에 결과와 ELO 변동을 알립니다.
- **재접속:** 대국 중 끊긴 쪽의 자리를 30초 동안 유지하고 상대에게 남은 시간을 알립니다. 다시 로그인하면 기보와 시계를 보내 같은 판으로 복귀시킵니다. 두 사람 모두 끊기면 먼저 끊긴 쪽이 패배합니다.
- **전적:** 사용자 JWT로 Spring의 대국 기록을 조회해 전달합니다.

## 구조

```
UnityChessServ/
├─ Chess/            규칙 엔진 (클라이언트와 같은 순수 C# 코드)
├─ Network/
│  ├─ ServerSocket.cs        접속 수락
│  ├─ Client/GameClient.cs   세션: 수신 버퍼 누적 · 패킷 분리 · 송신
│  ├─ ServerHandler.cs       헤더별 라우팅
│  ├─ Handler/               Login · Room · Scene 패킷 처리
│  ├─ Rooms/                 Room(방 · 대국 · 시계 상태), RoomManager(로비 · 방 · 대국 로직)
│  └─ Server/                씬 단위 유저 관리 (이전 버전 기능)
├─ DataBase/         Spring API와 주고받는 데이터 객체
└─ Util/             JSON/HTTP 통신, 로그, 메일 알림
```

## 설계

### 한 개의 락과 Outbox
방과 대국 상태는 `RoomManager`의 락 하나 안에서만 바꿉니다. 락 안에서는 보낼 패킷과 후속 작업(Spring 결과 보고 등)을 Outbox에 모아 두기만 하고, 실제 전송과 HTTP 호출은 락을 놓은 뒤에 합니다. 느린 I/O가 락을 붙잡지 않고 교착도 생기지 않습니다.

### 시계와 유예 타이머: 세대 번호
수를 둘 때마다 `System.Threading.Timer`를 다시 걸고 세대 번호를 붙입니다. 늦게 실행된 이전 타이머는 세대 번호가 달라 무시됩니다. 재접속 30초 유예 타이머도 같은 방식입니다.

### 패킷 프레이밍
```
[전체 길이 4B][헤더 4B][필드...]
int: 4B 리틀 엔디언 · bool: 1B · string: 길이 4B + UTF-8
```
TCP는 메시지 경계를 보장하지 않으므로, 받은 데이터를 누적 버퍼에 쌓고 길이만큼 모였을 때 한 패킷씩 잘라 처리합니다. 덜 온 패킷은 버퍼에 남겨 다음 수신을 기다립니다.

| 헤더 | 용도 |
| --- | --- |
| 1–10 | 접속, 로그인, 회원가입 (이전 버전의 씬 이동·채팅 포함) |
| 20–25 | 방 목록, 방 만들기/입장/나가기, 준비, 시작 |
| 26 | 재접속 시 대국 복귀 |
| 30–35 | 수, 기권, 무승부 제안/응답, 대국 종료, 시계 동기화, 상대 연결 상태 |
| 40–41 | 전적, 대국 기록 |
| 103 | 로그아웃 |

## 트러블슈팅

| 문제 | 원인 | 해결 |
| --- | --- | --- |
| 서버에 정체 모를 연결이 계속 생김 | 서버 쪽 세션의 `Reconnect()`가 서버 자신에게 접속 | 서버 쪽 재접속 호출 제거 |
| 동시에 보내는 패킷이 섞일 위험 | 여러 스레드가 같은 소켓에 `BeginWrite`를 겹쳐 호출할 수 있음 | 세션별 송신 락 안에서 순서대로 전송 |
| 같은 계정 재로그인 시 예외 | 유저 목록에 같은 키를 다시 추가 | 이전 세션에 종료를 알리고 정리한 뒤 새 세션으로 교체 |
| 브로드캐스트 중 `Collection was modified` | 순회하는 동안 다른 스레드가 유저 목록을 변경 | 복사본을 만들어 순회 |
| 비밀번호 오류를 "DB 통신 불가"로 안내 | Spring의 401 응답을 `HttpWebRequest`가 예외로 던짐 | 오류 응답 본문을 읽어 인증 실패와 장애를 구분 |
| 로그아웃이 403으로 실패 | Spring 호출에 사용자 JWT를 붙이지 않음 | 세션의 JWT를 `Authorization: Bearer`로 첨부 |
| 로그 파일이 `_001`~`_014`로 쪼개짐 | 로그를 남길 때마다 Serilog 로거를 새로 생성 | 로거를 프로세스당 한 번만 생성 |
| 로그에 평문 비밀번호 | 요청 객체를 그대로 로그로 출력 | `ToString()`에서 비밀번호 마스킹 |

## 실행

- .NET 10 SDK
- [Spring API](https://github.com/HyunDewS/UnityChessAPI)를 먼저 실행합니다 (`localhost:8888`). 주소는 `Util/JsonUtil.cs`의 `IP`입니다.
- `dotnet run --project UnityChessServ` → TCP `8080`
- 로그는 실행 폴더의 `Logs/`에 날짜별로 쌓입니다.

## 테스트

자세한 내용은 [Tests/README.md](Tests/README.md)에 있습니다.
GitHub Actions([`.github/workflows/tests.yml`](.github/workflows/tests.yml))가 `main`에 push하거나 PR을 올릴 때마다 두 테스트를 자동으로 실행합니다. 결과는 위 배지와 Actions 탭에서 볼 수 있습니다.

| 테스트 | 확인하는 것 | 실행 (저장소 최상위에서) |
| --- | --- | --- |
| 규칙 엔진 | perft(수 생성 개수), 특수 규칙, 무승부 규칙, 무작위 200판 기보 재생 · 50개 항목 | `dotnet run --project Tests/EngineTests` |
| 서버 통합 시나리오 | 가짜 Spring과 테스트 클라이언트로 로비·방·대국·시계·무승부·재접속·전적 · 76개 항목 | `python Tests/Integration/run_integration.py` |

통합 시나리오는 8080, 8888 포트를 쓰므로 실제 서버와 Spring을 끈 상태에서 실행합니다.

## 개선 방향

- `HttpWebRequest`를 `HttpClient`로 교체
- 이전 버전의 씬 서버(`Network/Server`) 정리
- 관전, 레이팅 기반 매칭
