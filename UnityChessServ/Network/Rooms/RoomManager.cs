using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using Newtonsoft.Json.Linq;
using UnityChessServ.DataBase;
using UnityChessServ.Network.Client;
using UnityChessServ.Util;

namespace UnityChessServ.Network.Rooms
{
    /// <summary>
    /// 로비·대기실·대국 상태를 한곳에서 관리한다.
    ///
    /// 동시성: 클라이언트마다 수신 스레드가 따로 돌기 때문에 모든 상태 변경은 하나의 lock(_sync) 안에서 처리한다.
    /// 송신은 lock 안에서 바로 하지 않고 Outbox에 모았다가 lock을 푼 뒤 보낸다.
    /// (송신 실패 → Disconnect → 다시 RoomManager 진입 같은 재진입으로 컬렉션이 꼬이는 것을 막기 위해)
    ///
    /// 규칙
    /// - 로비: 로그인 후 방 목록을 요청한 유저. 방이 생기거나 바뀌면 로비 유저 전원에게 목록을 다시 보낸다.
    /// - 대기실: 게스트가 준비하면 호스트가 시작 가능. 호스트가 나가면 게스트가 호스트가 된다.
    /// - 대국: 색은 무작위. 모든 수를 서버의 ChessGame으로 검증. 대국 중 나가거나 끊기면 패배.
    /// - 대국 종료 후 두 사람 모두 대기실로 돌아가고 준비 상태는 풀린다.
    /// - 대국 결과는 Spring API로 보내 승/패/무와 ELO를 DB에 반영하고, 바뀐 값을 두 사람에게 알려 준다.
    ///   (HTTP 호출은 느릴 수 있어 lock 밖에서 처리)
    /// </summary>
    static class RoomManager
    {
        public enum EndReason
        {
            Rule = 0,         // 체크메이트, 스테일메이트, 무승부 규칙
            Resign = 1,       // 기권 버튼
            OpponentLeft = 2  // 대국 중 나가기 / 접속 끊김
        }

        private const int MaxTitleLength = 30;
        private const int MaxBaseSeconds = 3600;     // 시간 제한 최대 60분
        private const int MaxIncrementSeconds = 60;  // 수당 추가 시간 최대 60초
        public const int ReconnectGraceSeconds = 30; // 대국 중 끊겼을 때 자리를 지켜 주는 시간

        public enum DrawOfferKind
        {
            OfferedToYou = 0,   // 상대가 무승부를 제안함 → 수락/거절 창
            Declined = 1,       // 내 제안이 거절됨 (상대가 거절하거나 그냥 수를 둠)
            Sent = 2            // 내 제안이 상대에게 전달됨
        }

        private static readonly object _sync = new object();
        private static readonly Dictionary<int, Room> _rooms = new Dictionary<int, Room>();
        private static readonly Dictionary<GameClient, Room> _roomOf = new Dictionary<GameClient, Room>();
        private static readonly HashSet<GameClient> _lobby = new HashSet<GameClient>();
        private static int _nextRoomId = 1;

        /// <summary>
        /// lock 안에서 쌓아 두었다가 lock 밖에서 순서대로 실행하는 작업 목록 (패킷 송신, DB 반영 등)
        /// </summary>
        private class Outbox
        {
            private readonly List<Action> _steps = new List<Action>();

            public void Add(GameClient client, PacketUtil packet)
            {
                // 끊겨서 자리만 남아 있는 사람(재접속 대기)에게는 보내지 않는다
                if (client != null && client.isAlive) _steps.Add(() => SafeSend(client, packet));
            }

            /// <summary>
            /// lock 밖에서 해야 하는 느린 작업 (Spring API 호출 등)
            /// </summary>
            public void Defer(Action step) => _steps.Add(step);

            public void Flush()
            {
                foreach (var step in _steps)
                {
                    try { step(); }
                    catch (Exception e) { LogSystem.LogWrite($"[Room] 후처리 실패: {e.Message}", LogType.Error); }
                }
            }
        }

        private static void SafeSend(GameClient client, PacketUtil packet)
        {
            if (!client.isAlive) return;
            try { client.Send(packet); }
            catch (Exception e) { LogSystem.LogWrite($"[Room] 송신 실패 ({client.id}): {e.Message}", LogType.Warning); }
        }

        /// <summary>
        /// 대국이 끝난 순간의 정보. 방은 바로 다음 판을 준비할 수 있게 초기화되므로 결과 처리에 필요한 값을 따로 담아 둔다.
        /// </summary>
        private class GameReport
        {
            public Room Room;
            public GameClient White, Black, Exclude;
            public GameState State;
            public PieceColor Winner;
            public EndReason Reason;
            public string Moves;
        }

        #region 로비

        /// <summary>
        /// 로비 입장(방 목록 요청). 방에 들어가 있지 않으면 로비 구독자로 등록한다.
        /// </summary>
        public static void EnterLobby(GameClient client)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                if (!_roomOf.ContainsKey(client)) _lobby.Add(client);
                outbox.Add(client, BuildRoomList());
            }
            outbox.Flush();
        }

        public static void CreateRoom(GameClient client, string title, bool isPrivate, string password,
            int baseSeconds = 0, int incrementSeconds = 0)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                title = (title ?? "").Trim();
                string error = null;
                if (_roomOf.ContainsKey(client)) error = "이미 방에 들어가 있습니다.";
                else if (title.Length == 0) error = "방 제목을 입력하세요.";
                else if (title.Length > MaxTitleLength) error = $"방 제목은 {MaxTitleLength}자 이하로 입력하세요.";

                if (error != null)
                {
                    outbox.Add(client, BuildResult(SendHandler.CreateRoomResult, false, error));
                }
                else
                {
                    baseSeconds = Math.Clamp(baseSeconds, 0, MaxBaseSeconds);
                    incrementSeconds = baseSeconds == 0 ? 0 : Math.Clamp(incrementSeconds, 0, MaxIncrementSeconds);
                    var room = new Room(_nextRoomId++, title, isPrivate, isPrivate ? password : "", client,
                        baseSeconds, incrementSeconds);
                    _rooms.Add(room.Id, room);
                    _roomOf[client] = room;
                    _lobby.Remove(client);

                    LogSystem.LogWrite($"[Room] {client.id}가 {room.Id}번 방 생성 ({room.Title}, 비공개:{room.IsPrivate}, 시간:{room.BaseSeconds}+{room.IncrementSeconds})");
                    outbox.Add(client, BuildResult(SendHandler.CreateRoomResult, true, ""));
                    outbox.Add(client, BuildRoomState(room, client));
                    BroadcastRoomList(outbox);
                }
            }
            outbox.Flush();
        }

        public static void JoinRoom(GameClient client, int roomId, string password)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                string error = null;
                _rooms.TryGetValue(roomId, out Room room);

                if (_roomOf.ContainsKey(client)) error = "이미 방에 들어가 있습니다.";
                else if (room == null) error = "방이 없어졌습니다.";
                else if (room.IsPlaying) error = "이미 대국 중인 방입니다.";
                else if (room.IsFull) error = "방이 가득 찼습니다.";
                else if (room.IsPrivate && room.Password != (password ?? "")) error = "비밀번호가 맞지 않습니다.";

                if (error != null)
                {
                    outbox.Add(client, BuildResult(SendHandler.JoinRoomResult, false, error));
                }
                else
                {
                    room.Guest = client;
                    room.GuestReady = false;
                    _roomOf[client] = room;
                    _lobby.Remove(client);

                    LogSystem.LogWrite($"[Room] {client.id}가 {room.Id}번 방 입장");
                    outbox.Add(client, BuildResult(SendHandler.JoinRoomResult, true, ""));
                    SendRoomState(room, outbox);
                    BroadcastRoomList(outbox);
                }
            }
            outbox.Flush();
        }

        /// <summary>
        /// 대기실(또는 대국)에서 나가 로비로 돌아간다. 대국 중이면 패배 처리.
        /// </summary>
        public static void LeaveRoom(GameClient client)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                RemoveFromRoom(client, outbox);
                _lobby.Add(client);

                var result = new PacketUtil(SendHandler.LeaveRoomResult);
                result.SetBool(true);
                outbox.Add(client, result);
                outbox.Add(client, BuildRoomList());
            }
            outbox.Flush();
        }

        /// <summary>
        /// 접속이 끊긴 유저 정리 (GameClient.Disconnect에서 호출).
        /// 대국 중이면 바로 패배시키지 않고 30초 동안 자리를 지킨다(그 안에 다시 로그인하면 이어서 둠).
        /// </summary>
        public static void OnClientDisconnected(GameClient client)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                _lobby.Remove(client);

                if (_roomOf.TryGetValue(client, out Room room) && room.IsPlaying && !string.IsNullOrEmpty(client.id))
                {
                    if (room.AwayClient != null && room.AwayClient != client)
                    {
                        // 두 사람 모두 끊김 → 먼저 끊긴 쪽 패배로 정리
                        GameClient first = room.AwayClient;
                        room.AwayClient = null;
                        room.StopGrace();
                        RemoveFromRoom(first, outbox);
                        RemoveFromRoom(client, outbox);
                    }
                    else
                    {
                        room.AwayClient = client;
                        room.StopGrace();
                        int generation = room.GraceGeneration;
                        room.GraceTimer = new Timer(_ => OnGraceExpired(room, generation), null,
                            ReconnectGraceSeconds * 1000, Timeout.Infinite);

                        LogSystem.LogWrite($"[Game] {client.id} 연결 끊김 - {ReconnectGraceSeconds}초 동안 재접속 대기 ({room.Id}번 방)");
                        outbox.Add(room.Opponent(client), BuildOpponentConnection(false, ReconnectGraceSeconds));
                    }
                }
                else
                {
                    RemoveFromRoom(client, outbox);
                }
            }
            outbox.Flush();
        }

        /// <summary>
        /// 재접속 유예 시간이 끝남 → 끊긴 쪽 패배
        /// </summary>
        private static void OnGraceExpired(Room room, int generation)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                if (room.GraceGeneration != generation || room.AwayClient == null) return;

                GameClient away = room.AwayClient;
                room.AwayClient = null;
                room.StopGrace();
                LogSystem.LogWrite($"[Game] {away.id} 재접속 시간 초과 ({room.Id}번 방)");
                RemoveFromRoom(away, outbox);
            }
            outbox.Flush();
        }

        /// <summary>
        /// 로그인 직후 호출: 재접속을 기다리던 대국이 있으면 새 연결로 자리를 넘기고 대국 화면을 복구시킨다.
        /// </summary>
        public static bool OnLogin(GameClient client)
        {
            var outbox = new Outbox();
            bool resumed = false;
            lock (_sync)
            {
                Room room = _rooms.Values.FirstOrDefault(r =>
                    r.IsPlaying && r.AwayClient != null && r.AwayClient.id == client.id);

                if (room != null)
                {
                    GameClient old = room.AwayClient;
                    room.AwayClient = null;
                    room.StopGrace();
                    room.ReplaceClient(old, client);
                    _roomOf.Remove(old);
                    _roomOf[client] = room;
                    _lobby.Remove(client);
                    resumed = true;

                    LogSystem.LogWrite($"[Game] {client.id} 재접속 - {room.Id}번 방 대국 복귀");
                    PieceColor color = room.ColorOf(client);
                    outbox.Add(client, BuildGameResume(room, color));
                    if (room.IsTimed) outbox.Add(client, BuildClockSync(room));
                    outbox.Add(client, BuildRoomState(room, client));
                    if (room.DrawOfferBy == color.Opposite())
                        outbox.Add(client, BuildDrawOffer(DrawOfferKind.OfferedToYou));
                    outbox.Add(room.Opponent(client), BuildOpponentConnection(true, 0));
                }
            }
            outbox.Flush();
            return resumed;
        }

        #endregion

        #region 대기실

        public static void SetReady(GameClient client, bool ready)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                if (_roomOf.TryGetValue(client, out Room room) && room.Guest == client && !room.IsPlaying)
                {
                    room.GuestReady = ready;
                    SendRoomState(room, outbox);
                }
            }
            outbox.Flush();
        }

        public static void StartGame(GameClient client)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                if (!_roomOf.TryGetValue(client, out Room room) || room.Host != client || room.IsPlaying ||
                    room.Guest == null || !room.GuestReady)
                {
                    LogSystem.LogWrite($"[Room] {client.id}의 시작 요청 거부 (조건 불충족)", LogType.Warning);
                }
                else
                {
                    // 색 무작위 배정
                    bool hostIsWhite = Random.Shared.Next(2) == 0;
                    room.White = hostIsWhite ? room.Host : room.Guest;
                    room.Black = hostIsWhite ? room.Guest : room.Host;
                    room.Game = new ChessGame();

                    // 시계 준비: 양쪽 같은 시간, 백의 첫 수 전에는 멈춰 있음
                    room.StopClock();
                    room.WhiteMs = room.BlackMs = room.BaseSeconds * 1000L;

                    LogSystem.LogWrite($"[Game] {room.Id}번 방 대국 시작 (백 {room.White.id} / 흑 {room.Black.id})");
                    outbox.Add(room.White, BuildGameStart(room, PieceColor.White));
                    outbox.Add(room.Black, BuildGameStart(room, PieceColor.Black));
                    if (room.IsTimed)
                    {
                        var clock = BuildClockSync(room);
                        outbox.Add(room.White, clock);
                        outbox.Add(room.Black, clock);
                    }
                    BroadcastRoomList(outbox);
                }
            }
            outbox.Flush();
        }

        #endregion

        #region 대국

        public static void MakeMove(GameClient client, Position from, Position to, PieceType promotion)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                MakeMoveLocked(client, from, to, promotion, outbox);
            }
            outbox.Flush();
        }

        private static void MakeMoveLocked(GameClient client, Position from, Position to, PieceType promotion, Outbox outbox)
        {
            if (!_roomOf.TryGetValue(client, out Room room) || !room.IsPlaying) return;

            ChessGame game = room.Game;
            bool myTurn = room.ColorOf(client) == game.SideToMove;

            // 시간이 이미 다 된 뒤에 도착한 수는 받지 않고 시간패 처리
            if (myTurn && room.IsTimed && room.ClockRunning && room.RemainingMs(game.SideToMove) <= 0)
            {
                TimeOutLocked(room, outbox);
                return;
            }

            PieceColor mover = game.SideToMove;
            long elapsed = room.ElapsedMs();
            bool valid = from.IsValid && to.IsValid && myTurn && game.TryMakeMove(from, to, promotion, out _);

            if (!valid)
            {
                // 클라이언트 화면이 서버와 어긋난 것 → 서버 기보로 다시 맞춰 준다
                LogSystem.LogWrite($"[Game] {client.id}의 수 거부 {from}->{to} (차례:{myTurn})", LogType.Warning);
                outbox.Add(client, BuildGameSync(game));
            }
            else
            {
                outbox.Add(room.Opponent(client), BuildMove(from, to, promotion));

                // 제안을 받은 쪽이 대답 대신 수를 두면 거절로 본다
                if (room.DrawOfferBy != PieceColor.None && room.DrawOfferBy != mover)
                    DeclineDrawOffer(room, outbox);

                if (room.IsTimed) AdvanceClock(room, mover, elapsed, outbox);

                if (game.IsGameOver)
                    FinishGame(room, game.State, game.Winner, EndReason.Rule, null, outbox);
            }
        }

        /// <summary>
        /// 무승부 제안. 이미 제안이 걸려 있거나, 거절당한 뒤 아직 수를 두지 않았으면 무시.
        /// </summary>
        public static void OfferDraw(GameClient client)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                if (!_roomOf.TryGetValue(client, out Room room) || !room.IsPlaying) return;
                PieceColor color = room.ColorOf(client);
                if (!room.CanOfferDraw(color)) return;

                room.DrawOfferBy = color;
                LogSystem.LogWrite($"[Game] {room.Id}번 방 {color} 무승부 제안");
                outbox.Add(room.Opponent(client), BuildDrawOffer(DrawOfferKind.OfferedToYou));
                outbox.Add(client, BuildDrawOffer(DrawOfferKind.Sent));
            }
            outbox.Flush();
        }

        /// <summary>
        /// 무승부 제안에 대한 응답 (상대가 제안한 경우에만 유효)
        /// </summary>
        public static void RespondDraw(GameClient client, bool accept)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                if (!_roomOf.TryGetValue(client, out Room room) || !room.IsPlaying) return;
                PieceColor color = room.ColorOf(client);
                if (room.DrawOfferBy != color.Opposite()) return;

                if (accept)
                {
                    room.Game.AgreeDraw();
                    FinishGame(room, GameState.DrawByAgreement, PieceColor.None, EndReason.Rule, null, outbox);
                }
                else
                {
                    DeclineDrawOffer(room, outbox);
                }
            }
            outbox.Flush();
        }

        private static void DeclineDrawOffer(Room room, Outbox outbox)
        {
            PieceColor offerer = room.DrawOfferBy;
            room.DrawOfferBy = PieceColor.None;
            room.BlockDrawOffer(offerer);
            outbox.Add(room.ClientOf(offerer), BuildDrawOffer(DrawOfferKind.Declined));
        }

        public static void Resign(GameClient client)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                if (!_roomOf.TryGetValue(client, out Room room) || !room.IsPlaying) return;

                PieceColor color = room.ColorOf(client);
                room.Game.Resign(color);
                FinishGame(room, GameState.Resigned, color.Opposite(), EndReason.Resign, null, outbox);
            }
            outbox.Flush();
        }

        #region 체스 시계

        /// <summary>
        /// 수가 확정된 뒤 시계 처리: 둔 쪽 시간 차감 + 증가 시간, 상대 시계 시작, 시간 초과 타이머 예약, 양쪽에 동기화
        /// </summary>
        private static void AdvanceClock(Room room, PieceColor mover, long elapsed, Outbox outbox)
        {
            if (room.ClockRunning)
            {
                long inc = room.IncrementSeconds * 1000L;
                if (mover == PieceColor.White) room.WhiteMs = room.WhiteMs - elapsed + inc;
                else room.BlackMs = room.BlackMs - elapsed + inc;
            }

            // 백의 첫 수가 끝나면 그때부터 시계가 흐른다 (대국 화면 로딩 시간이 깎이지 않게)
            room.ClockRunning = true;
            room.TurnStartedTicks = Stopwatch.GetTimestamp();

            if (!room.Game.IsGameOver) ScheduleClockTimer(room);

            var clock = BuildClockSync(room);
            outbox.Add(room.White, clock);
            outbox.Add(room.Black, clock);
        }

        /// <summary>
        /// 차례인 쪽의 남은 시간이 다 되는 순간에 깨어나는 타이머. 이전 예약은 번호(ClockGeneration)로 무효화한다.
        /// </summary>
        private static void ScheduleClockTimer(Room room)
        {
            room.ClockTimer?.Dispose();
            int generation = ++room.ClockGeneration;
            long dueMs = room.RemainingMs(room.Game.SideToMove) + 20; // 약간 늦게 깨워 경계값 문제 방지
            room.ClockTimer = new Timer(_ => OnClockExpired(room, generation), null, dueMs, Timeout.Infinite);
        }

        private static void OnClockExpired(Room room, int generation)
        {
            var outbox = new Outbox();
            lock (_sync)
            {
                // 그사이 수가 두어졌거나 대국이 끝났으면 무시
                if (room.ClockGeneration != generation || !room.IsPlaying || !room.ClockRunning) return;

                if (room.RemainingMs(room.Game.SideToMove) > 0)
                    ScheduleClockTimer(room); // 타이머가 조금 일찍 깨어난 경우 다시 예약
                else
                    TimeOutLocked(room, outbox);
            }
            outbox.Flush();
        }

        /// <summary>
        /// (lock 안) 차례인 쪽 시간 초과 처리. 상대에게 체크메이트할 기물이 없으면 무승부.
        /// </summary>
        private static void TimeOutLocked(Room room, Outbox outbox)
        {
            PieceColor loser = room.Game.SideToMove;
            if (loser == PieceColor.White) room.WhiteMs = 0; else room.BlackMs = 0;
            room.ClockRunning = false;
            room.Game.TimeOut(loser);

            LogSystem.LogWrite($"[Game] {room.Id}번 방 {loser} 시간 초과");
            var clock = BuildClockSync(room);
            outbox.Add(room.White, clock);
            outbox.Add(room.Black, clock);
            FinishGame(room, room.Game.State, room.Game.Winner, EndReason.Rule, null, outbox);
        }

        #endregion

        /// <summary>
        /// 대국 종료: 방을 대기 상태로 되돌리고, lock 밖에서 DB 반영 → 결과 통지 → 대기실 상태 갱신
        /// </summary>
        private static void FinishGame(Room room, GameState state, PieceColor winner, EndReason reason,
            GameClient exclude, Outbox outbox, bool refreshRoom = true)
        {
            LogSystem.LogWrite($"[Game] {room.Id}번 방 대국 종료: {state}, 승자 {winner}, 사유 {reason}");

            var report = new GameReport
            {
                Room = room,
                White = room.White,
                Black = room.Black,
                Exclude = exclude,
                State = state,
                Winner = winner,
                Reason = reason,
                Moves = string.Join(" ", room.Game.SanHistory)
            };

            // 재접속을 기다리던 사람이 있으면 대국이 끝난 뒤 방에서 정리
            GameClient away = room.AwayClient;
            room.AwayClient = null;
            room.StopGrace();

            room.EndGame();
            // 나가는 경우엔 RemoveFromRoom이 인원 정리 후 목록을 보낸다
            if (refreshRoom) BroadcastRoomList(outbox);

            outbox.Defer(() => ReportResult(report));

            if (away != null && away != exclude) RemoveFromRoom(away, outbox);
        }

        /// <summary>
        /// (lock 밖) Spring에 결과를 보내 전적과 ELO를 반영하고, 두 사람에게 결과와 바뀐 전적을 알린다.
        /// DB 반영에 실패해도 대국 결과 자체는 그대로 알려 준다(ELO 변동 없음으로 표시).
        /// </summary>
        private static void ReportResult(GameReport report)
        {
            GameClient white = report.White, black = report.Black;
            int whiteBefore = white.eloRating, blackBefore = black.eloRating;

            var vo = new DataBaseVO.GameResultVO
            {
                whiteUserId = white.id,
                blackUserId = black.id,
                result = report.Winner == PieceColor.White ? "WHITE_WIN"
                       : report.Winner == PieceColor.Black ? "BLACK_WIN" : "DRAW",
                endReason = EndReasonCode(report),
                moves = report.Moves
            };

            // Spring은 JWT 주인이 대국 참가자인지 확인한다. 접속 중인 참가자의 토큰을 우선 사용
            GameClient caller = HasToken(white) && white.isAlive ? white
                              : HasToken(black) && black.isAlive ? black
                              : HasToken(white) ? white : black;

            JObject response = null;
            try
            {
                response = new JsonUtil().GetJsonRequest("api/games/result", vo, caller, "POST");
            }
            catch (Exception e)
            {
                LogSystem.LogWrite($"[Game] 결과 반영 요청 실패: {e.Message}", LogType.Error);
            }

            bool applied = response != null && response["success"] != null && (bool)response["success"]
                           && response["data"] is JObject;
            if (applied)
            {
                ApplyStats(white, response["data"]["white"]);
                ApplyStats(black, response["data"]["black"]);
                LogSystem.LogWrite($"[Game] 결과 반영 완료 - {white.id} {whiteBefore}→{white.eloRating}, {black.id} {blackBefore}→{black.eloRating}");
            }
            else
            {
                LogSystem.LogWrite($"[Game] 결과가 DB에 반영되지 않았습니다 ({vo})", LogType.Warning);
            }

            Notify(report, white, whiteBefore, applied);
            Notify(report, black, blackBefore, applied);

            // 대기실 카드에 바뀐 ELO가 보이도록 최신 상태를 다시 보냄
            var outbox = new Outbox();
            lock (_sync)
            {
                if (_rooms.ContainsKey(report.Room.Id)) SendRoomState(report.Room, outbox);
            }
            outbox.Flush();
        }

        private static void Notify(GameReport report, GameClient client, int eloBefore, bool applied)
        {
            if (client == null || !client.isAlive) return;

            // 스스로 나간 사람은 이미 로비로 갔으므로 결과 팝업용 패킷은 보내지 않는다(전적만 갱신)
            if (client != report.Exclude)
            {
                var end = new PacketUtil(SendHandler.GameEndResult);
                end.SetInt((int)report.State);
                end.SetInt((int)report.Winner);
                end.SetInt((int)report.Reason);
                end.SetBool(applied);
                end.SetInt(eloBefore);
                end.SetInt(client.eloRating);
                SafeSend(client, end);
            }

            if (applied)
            {
                var stats = new PacketUtil(SendHandler.UserStatsResult);
                stats.SetInt(client.eloRating);
                stats.SetInt(client.winCount);
                stats.SetInt(client.loseCount);
                stats.SetInt(client.drawCount);
                SafeSend(client, stats);
            }
        }

        private static bool HasToken(GameClient c) => c != null && !string.IsNullOrEmpty(c.context);

        private static void ApplyStats(GameClient client, JToken player)
        {
            if (client == null || player == null) return;
            client.eloRating = (int)player["eloAfter"];
            client.winCount = (int)player["winCount"];
            client.loseCount = (int)player["loseCount"];
            client.drawCount = (int)player["drawCount"];
        }

        private static string EndReasonCode(GameReport report)
        {
            if (report.Reason == EndReason.Resign) return "RESIGN";
            if (report.Reason == EndReason.OpponentLeft) return "OPPONENT_LEFT";
            return report.State switch
            {
                GameState.Checkmate => "CHECKMATE",
                GameState.Stalemate => "STALEMATE",
                GameState.DrawByFiftyMoveRule => "FIFTY_MOVE",
                GameState.DrawByInsufficientMaterial => "INSUFFICIENT_MATERIAL",
                GameState.DrawByRepetition => "REPETITION",
                GameState.DrawByAgreement => "AGREEMENT",
                GameState.TimeForfeit => "TIMEOUT",
                GameState.DrawByTimeoutVsInsufficientMaterial => "TIMEOUT_INSUFFICIENT_MATERIAL",
                _ => report.State.ToString().ToUpperInvariant()
            };
        }

        #endregion

        #region 내부 처리

        /// <summary>
        /// 유저를 방에서 뺀다. 대국 중이면 상대 승리, 호스트였으면 게스트가 호스트가 되고, 아무도 없으면 방 삭제.
        /// </summary>
        private static void RemoveFromRoom(GameClient client, Outbox outbox)
        {
            if (!_roomOf.TryGetValue(client, out Room room)) return;

            bool wasPlaying = room.IsPlaying;
            if (wasPlaying)
            {
                PieceColor color = room.ColorOf(client);
                room.Game.Resign(color);
                FinishGame(room, GameState.Resigned, color.Opposite(), EndReason.OpponentLeft, client, outbox,
                    refreshRoom: false);
            }

            if (room.Host == client)
            {
                room.Host = room.Guest; // 게스트가 있으면 호스트 승계
                room.Guest = null;
            }
            else if (room.Guest == client)
            {
                room.Guest = null;
            }
            room.GuestReady = false;
            _roomOf.Remove(client);

            if (room.PlayerCount == 0)
            {
                _rooms.Remove(room.Id);
                LogSystem.LogWrite($"[Room] {room.Id}번 방 삭제 (인원 없음)");
            }
            else
            {
                LogSystem.LogWrite($"[Room] {client.id}가 {room.Id}번 방에서 나감 (호스트: {room.Host.id})");
                // 대국 중이었다면 결과 반영(ReportResult) 뒤에 최신 ELO로 한 번만 보낸다
                if (!wasPlaying) SendRoomState(room, outbox);
            }
            BroadcastRoomList(outbox);
        }

        private static void SendRoomState(Room room, Outbox outbox)
        {
            foreach (var p in room.Players)
                outbox.Add(p, BuildRoomState(room, p));
        }

        private static void BroadcastRoomList(Outbox outbox)
        {
            var packet = BuildRoomList();
            foreach (var c in _lobby)
                outbox.Add(c, packet);
        }

        #endregion

        #region 패킷 생성

        private static PacketUtil BuildRoomList()
        {
            var p = new PacketUtil(SendHandler.RoomListResult);
            var rooms = _rooms.Values.OrderBy(r => r.Id).ToList();
            p.SetInt(rooms.Count);
            foreach (var r in rooms)
            {
                p.SetInt(r.Id);
                p.SetString(r.Title);
                p.SetBool(r.IsPrivate);
                p.SetString(r.Host?.nick ?? "");
                p.SetInt(r.PlayerCount);
                p.SetBool(r.IsPlaying);
                p.SetInt(r.BaseSeconds);
                p.SetInt(r.IncrementSeconds);
            }
            return p;
        }

        /// <summary>
        /// 대기실 상태. 받는 사람마다 "나 자신" 표시가 달라서 수신자별로 만든다.
        /// </summary>
        private static PacketUtil BuildRoomState(Room room, GameClient recipient)
        {
            var p = new PacketUtil(SendHandler.RoomStateResult);
            p.SetInt(room.Id);
            p.SetString(room.Title);
            p.SetBool(room.IsPrivate);
            p.SetBool(room.IsPlaying);
            p.SetInt(room.BaseSeconds);
            p.SetInt(room.IncrementSeconds);

            var players = room.Players.ToList();
            p.SetInt(players.Count);
            foreach (var c in players)
            {
                p.SetString(c.nick ?? c.id);
                p.SetInt(c.eloRating);
                p.SetBool(c == room.Host);
                p.SetBool(c == room.Guest && room.GuestReady);
                p.SetBool(c == recipient);
            }
            return p;
        }

        private static PacketUtil BuildGameStart(Room room, PieceColor myColor)
        {
            var p = new PacketUtil(SendHandler.GameStartResult);
            p.SetInt((int)myColor);
            p.SetString(room.White.nick ?? room.White.id);
            p.SetInt(room.White.eloRating);
            p.SetString(room.Black.nick ?? room.Black.id);
            p.SetInt(room.Black.eloRating);
            p.SetInt(room.BaseSeconds);
            p.SetInt(room.IncrementSeconds);
            return p;
        }

        /// <summary>
        /// 재접속한 사람에게 진행 중인 대국 전체를 보낸다 (GameStart 정보 + 지금까지의 수)
        /// </summary>
        private static PacketUtil BuildGameResume(Room room, PieceColor myColor)
        {
            var p = new PacketUtil(SendHandler.GameResumeResult);
            p.SetInt((int)myColor);
            p.SetString(room.White.nick ?? room.White.id);
            p.SetInt(room.White.eloRating);
            p.SetString(room.Black.nick ?? room.Black.id);
            p.SetInt(room.Black.eloRating);
            p.SetInt(room.BaseSeconds);
            p.SetInt(room.IncrementSeconds);
            p.SetInt(room.Game.MoveHistory.Count);
            foreach (var m in room.Game.MoveHistory)
                WriteMove(p, m.From, m.To, m.Flag == MoveFlag.Promotion ? m.PromotionType : PieceType.None);
            return p;
        }

        private static PacketUtil BuildDrawOffer(DrawOfferKind kind)
        {
            var p = new PacketUtil(SendHandler.DrawOfferResult);
            p.SetInt((int)kind);
            return p;
        }

        private static PacketUtil BuildOpponentConnection(bool connected, int graceSeconds)
        {
            var p = new PacketUtil(SendHandler.OpponentConnectionResult);
            p.SetBool(connected);
            p.SetInt(graceSeconds);
            return p;
        }

        /// <summary>
        /// 시계 동기화: 지금 시점의 양쪽 남은 시간 + 흐르고 있는 쪽 (멈춰 있으면 None)
        /// </summary>
        private static PacketUtil BuildClockSync(Room room)
        {
            var p = new PacketUtil(SendHandler.ClockSyncResult);
            p.SetInt((int)room.RemainingMs(PieceColor.White));
            p.SetInt((int)room.RemainingMs(PieceColor.Black));
            bool running = room.ClockRunning && room.Game != null && !room.Game.IsGameOver;
            p.SetInt((int)(running ? room.Game.SideToMove : PieceColor.None));
            return p;
        }

        private static PacketUtil BuildMove(Position from, Position to, PieceType promotion)
        {
            var p = new PacketUtil(SendHandler.MoveResult);
            WriteMove(p, from, to, promotion);
            return p;
        }

        private static PacketUtil BuildGameSync(ChessGame game)
        {
            var p = new PacketUtil(SendHandler.GameSyncResult);
            p.SetInt(game.MoveHistory.Count);
            foreach (var m in game.MoveHistory)
                WriteMove(p, m.From, m.To, m.Flag == MoveFlag.Promotion ? m.PromotionType : PieceType.None);
            return p;
        }

        private static void WriteMove(PacketUtil p, Position from, Position to, PieceType promotion)
        {
            p.SetInt(from.File);
            p.SetInt(from.Rank);
            p.SetInt(to.File);
            p.SetInt(to.Rank);
            p.SetInt((int)promotion);
        }

        private static PacketUtil BuildResult(SendHandler header, bool success, string message)
        {
            var p = new PacketUtil(header);
            p.SetBool(success);
            p.SetString(message);
            return p;
        }

        #endregion
    }
}
