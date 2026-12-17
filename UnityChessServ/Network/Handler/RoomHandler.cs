using System;
using Newtonsoft.Json.Linq;
using UnityChessServ.Network.Client;
using UnityChessServ.Network.Rooms;
using UnityChessServ.Util;

namespace UnityChessServ.Network.Handler
{
    /// <summary>
    /// 로비·방·대국 패킷을 읽어서 RoomManager로 넘긴다. (패킷 해석만 담당, 규칙은 RoomManager)
    /// </summary>
    class RoomHandler
    {
        public static void RoomListRequest(GameClient client, PacketUtil pUtil)
        {
            RoomManager.EnterLobby(client);
        }

        public static void CreateRoomRequest(GameClient client, PacketUtil pUtil)
        {
            string title = pUtil.GetString();
            bool isPrivate = pUtil.GetBool();
            string password = pUtil.GetString();
            int baseSeconds = pUtil.GetInt();       // 0 = 무제한
            int incrementSeconds = pUtil.GetInt();
            RoomManager.CreateRoom(client, title, isPrivate, password, baseSeconds, incrementSeconds);
        }

        public static void JoinRoomRequest(GameClient client, PacketUtil pUtil)
        {
            int roomId = pUtil.GetInt();
            string password = pUtil.GetString();
            RoomManager.JoinRoom(client, roomId, password);
        }

        public static void LeaveRoomRequest(GameClient client, PacketUtil pUtil)
        {
            RoomManager.LeaveRoom(client);
        }

        public static void ReadyRequest(GameClient client, PacketUtil pUtil)
        {
            bool ready = pUtil.GetBool();
            RoomManager.SetReady(client, ready);
        }

        public static void StartGameRequest(GameClient client, PacketUtil pUtil)
        {
            RoomManager.StartGame(client);
        }

        public static void MoveRequest(GameClient client, PacketUtil pUtil)
        {
            var from = new Position(pUtil.GetInt(), pUtil.GetInt());
            var to = new Position(pUtil.GetInt(), pUtil.GetInt());
            var promotion = (PieceType)pUtil.GetInt();
            RoomManager.MakeMove(client, from, to, promotion);
        }

        public static void ResignRequest(GameClient client, PacketUtil pUtil)
        {
            RoomManager.Resign(client);
        }

        public static void DrawOfferRequest(GameClient client, PacketUtil pUtil)
        {
            RoomManager.OfferDraw(client);
        }

        public static void DrawResponseRequest(GameClient client, PacketUtil pUtil)
        {
            bool accept = pUtil.GetBool();
            RoomManager.RespondDraw(client, accept);
        }

        /// <summary>
        /// 내 전적 조회: Spring의 GET /api/games/history를 이 유저의 JWT로 호출해서 그대로 전달
        /// (방 상태와 무관해서 RoomManager lock 없이 수신 스레드에서 바로 처리)
        /// </summary>
        public static void GameHistoryRequest(GameClient client, PacketUtil pUtil)
        {
            int limit = Math.Clamp(pUtil.GetInt(), 1, 50);

            JObject response = null;
            try
            {
                response = new JsonUtil().GetJsonRequest($"api/games/history?limit={limit}", client, "GET");
            }
            catch (Exception e)
            {
                LogSystem.LogWrite($"[History] {client.id} 전적 조회 실패: {e.Message}", LogType.Error);
            }

            var items = response != null && response["success"] != null && (bool)response["success"]
                ? response["data"] as JArray
                : null;

            var p = new PacketUtil(SendHandler.GameHistoryResult);
            p.SetBool(items != null);
            p.SetInt(items?.Count ?? 0);
            if (items != null)
            {
                foreach (var it in items)
                {
                    string outcome = (string)it["outcome"];
                    p.SetInt((int)it["gameId"]);
                    p.SetString((string)it["opponentNickname"]);
                    p.SetInt((string)it["myColor"] == "WHITE" ? (int)PieceColor.White : (int)PieceColor.Black);
                    p.SetInt(outcome == "WIN" ? 0 : outcome == "LOSE" ? 1 : 2);
                    p.SetString((string)it["endReason"]);
                    p.SetInt((int)it["eloBefore"]);
                    p.SetInt((int)it["eloAfter"]);
                    p.SetString((string)it["playedAt"]);
                    p.SetString((string)it["moves"]);
                }
            }
            client.Send(p);
        }
    }
}
