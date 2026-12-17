using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.Network
{
    public enum ReceiveHandler
    {
        Null = -2,
        ClientClosed = 1,
        CheckBuildRequest = 2,
        LoginRequest = 3,
        RegisterRequest = 4,
        EnterSceneRequest = 5,
        UserChatRequest = 6,
        LeaveSceneRequest = 8,
        WarpSceneRequest = 9,

        // 로비 / 방
        RoomListRequest = 20,     // 로비 입장 + 방 목록 요청 (이후 변경 시 자동 수신)
        CreateRoomRequest = 21,   // string 제목, bool 비공개, string 비밀번호, int 기본 시간(초, 0=무제한), int 수당 추가(초)
        JoinRoomRequest = 22,     // int 방 번호, string 비밀번호
        LeaveRoomRequest = 23,    // 대기실/대국에서 나가기
        ReadyRequest = 24,        // bool 준비 여부 (게스트)
        StartGameRequest = 25,    // 호스트가 시작

        // 대국
        MoveRequest = 30,         // int fromFile, fromRank, toFile, toRank, promotion
        ResignRequest = 31,
        DrawOfferRequest = 32,    // 무승부 제안
        DrawResponseRequest = 33, // bool 수락 여부

        // 전적
        GameHistoryRequest = 40,  // int 개수

        Ping = 100,
        Paused = 101,
        LogOutRequest = 103,
    }

    public enum SendHandler
    {
        Null = -2,
        ClientConnected = 1,
        CheckBuildResult = 2,
        LoginResult = 3,
        RegisterResult = 4,
        EnterSceneResult = 5,
        PlayerListResult = 6,
        UserChatResult = 7,
        LeaveSceneResult = 9,
        WarpSceneResult = 10,

        // 로비 / 방
        RoomListResult = 20,      // int 개수, [int 번호, string 제목, bool 비공개, string 호스트, int 인원, bool 대국중, int 기본 시간, int 추가 시간]
        CreateRoomResult = 21,    // bool 성공, string 메시지
        JoinRoomResult = 22,      // bool 성공, string 메시지
        RoomStateResult = 23,     // 방 정보 + 플레이어(닉네임, ELO, 호스트, 준비, 나 자신 여부)
        LeaveRoomResult = 24,     // bool 성공

        // 대국
        GameResumeResult = 26,    // 재접속 복귀: GameStart 정보 + int 수 개수, [수 5개 int]
        GameStartResult = 25,     // int 내 색, string 백 닉네임, int 백 ELO, string 흑 닉네임, int 흑 ELO, int 기본 시간, int 추가 시간
        MoveResult = 30,          // 상대가 둔 수: int fromFile, fromRank, toFile, toRank, promotion
        GameEndResult = 31,       // int GameState, int 승자 색, int 사유(0 규칙, 1 기권, 2 상대 나감), bool ELO 반영, int 이전 ELO, int 이후 ELO
        GameSyncResult = 32,      // 수가 거부됐을 때 서버 기준 기보로 다시 맞춤: int 개수, [수 5개 int]
        ClockSyncResult = 33,     // 체스 시계: int 백 남은 ms, int 흑 남은 ms, int 흐르는 쪽 색(0 = 멈춤)
        DrawOfferResult = 34,     // int 종류(0 상대가 제안, 1 내 제안 거절됨, 2 내 제안 전달됨)
        OpponentConnectionResult = 35, // bool 상대 연결 여부, int 재접속 대기 초

        // 전적
        UserStatsResult = 40,     // 내 최신 전적: int ELO, int 승, int 패, int 무
        GameHistoryResult = 41,   // bool 성공, int 개수, [int 번호, string 상대, int 내 색, int 결과(0승 1패 2무), string 사유, int 전 ELO, int 후 ELO, string 날짜, string 기보]

        LogOutResult = 103,
    }
}
