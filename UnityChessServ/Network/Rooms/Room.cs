using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using UnityChessServ.Network.Client;

namespace UnityChessServ.Network.Rooms
{
    /// <summary>
    /// 1:1 체스 대국방. 호스트 1명 + 게스트 1명.
    /// 대국 중이면 Game이 존재하고, 서버가 이 Game으로 모든 수를 검증한다(클라이언트를 믿지 않음).
    /// 상태 변경은 RoomManager의 lock 안에서만 일어난다.
    /// </summary>
    class Room
    {
        public const int MaxPlayers = 2;

        public int Id { get; }
        public string Title { get; }
        public bool IsPrivate { get; }
        public string Password { get; }

        // 시간 제한 (BaseSeconds 0 = 무제한). 예: 300 + 0 = 5분, 180 + 2 = 3분 + 수당 2초
        public int BaseSeconds { get; }
        public int IncrementSeconds { get; }
        public bool IsTimed => BaseSeconds > 0;

        public GameClient Host { get; set; }
        public GameClient Guest { get; set; }
        public bool GuestReady { get; set; }

        // 대국 정보 (대국 중일 때만 유효)
        public ChessGame Game { get; set; }
        public GameClient White { get; set; }
        public GameClient Black { get; set; }

        // 체스 시계 (서버 기준). 백의 첫 수 이후부터 흐른다.
        public long WhiteMs;
        public long BlackMs;
        public bool ClockRunning;
        public long TurnStartedTicks;        // 현재 차례가 시작된 시각 (Stopwatch 틱)
        public int ClockGeneration;          // 예약된 타이머가 아직 유효한지 구분하는 번호
        public Timer ClockTimer;

        // 무승부 제안: 제안한 쪽 색 (None = 제안 없음). 거절당하면 한 수 더 두기 전까지 다시 제안할 수 없다.
        public PieceColor DrawOfferBy = PieceColor.None;
        public int WhiteOfferBlockedUntil = -1;   // 이 수 개수(MoveHistory.Count)를 넘어야 다시 제안 가능
        public int BlackOfferBlockedUntil = -1;

        // 재접속 유예: 대국 중 끊긴 사람의 자리를 잠시 지켜 둔다
        public GameClient AwayClient;
        public Timer GraceTimer;
        public int GraceGeneration;

        public bool IsPlaying => Game != null;
        public int PlayerCount => (Host != null ? 1 : 0) + (Guest != null ? 1 : 0);
        public bool IsFull => PlayerCount >= MaxPlayers;

        public Room(int id, string title, bool isPrivate, string password, GameClient host,
            int baseSeconds = 0, int incrementSeconds = 0)
        {
            Id = id;
            Title = title;
            IsPrivate = isPrivate;
            Password = password ?? "";
            Host = host;
            BaseSeconds = baseSeconds;
            IncrementSeconds = incrementSeconds;
        }

        /// <summary>
        /// 현재 차례가 시작된 뒤 흐른 시간(ms). 시계가 멈춰 있으면 0.
        /// </summary>
        public long ElapsedMs()
        {
            if (!ClockRunning) return 0;
            return (Stopwatch.GetTimestamp() - TurnStartedTicks) * 1000 / Stopwatch.Frequency;
        }

        /// <summary>
        /// 지금 시점의 남은 시간 (차례인 쪽은 흐른 시간을 뺀 값)
        /// </summary>
        public long RemainingMs(PieceColor color)
        {
            long ms = color == PieceColor.White ? WhiteMs : BlackMs;
            if (ClockRunning && Game != null && Game.SideToMove == color) ms -= ElapsedMs();
            return Math.Max(0, ms);
        }

        public bool CanOfferDraw(PieceColor color)
        {
            if (Game == null || DrawOfferBy != PieceColor.None) return false;
            int blockedUntil = color == PieceColor.White ? WhiteOfferBlockedUntil : BlackOfferBlockedUntil;
            return Game.MoveHistory.Count > blockedUntil;
        }

        public void BlockDrawOffer(PieceColor color)
        {
            if (color == PieceColor.White) WhiteOfferBlockedUntil = Game.MoveHistory.Count;
            else BlackOfferBlockedUntil = Game.MoveHistory.Count;
        }

        public void StopGrace()
        {
            GraceTimer?.Dispose();
            GraceTimer = null;
            GraceGeneration++;
        }

        /// <summary>
        /// 끊겼던 사람이 새 연결로 돌아왔을 때 자리(호스트/게스트, 백/흑)를 새 연결로 바꿔 끼운다
        /// </summary>
        public void ReplaceClient(GameClient oldClient, GameClient newClient)
        {
            if (Host == oldClient) Host = newClient;
            if (Guest == oldClient) Guest = newClient;
            if (White == oldClient) White = newClient;
            if (Black == oldClient) Black = newClient;
        }

        public void StopClock()
        {
            ClockTimer?.Dispose();
            ClockTimer = null;
            ClockRunning = false;
            ClockGeneration++;
        }

        public IEnumerable<GameClient> Players
        {
            get
            {
                if (Host != null) yield return Host;
                if (Guest != null) yield return Guest;
            }
        }

        public bool Contains(GameClient client) => client != null && (Host == client || Guest == client);

        public GameClient Opponent(GameClient client) => Host == client ? Guest : Host;

        public PieceColor ColorOf(GameClient client)
        {
            if (client == White) return PieceColor.White;
            if (client == Black) return PieceColor.Black;
            return PieceColor.None;
        }

        public GameClient ClientOf(PieceColor color) =>
            color == PieceColor.White ? White : color == PieceColor.Black ? Black : null;

        public void EndGame()
        {
            StopClock();
            DrawOfferBy = PieceColor.None;
            WhiteOfferBlockedUntil = BlackOfferBlockedUntil = -1;
            Game = null;
            White = null;
            Black = null;
            GuestReady = false; // 대국이 끝나면 다시 준비부터
        }
    }
}
