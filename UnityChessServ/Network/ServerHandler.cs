using UnityChessServ.Network.Server;
using UnityChessServ.Network.Handler;
using UnityChessServ.Network.Client;
using UnityChessServ.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.Network
{
    class ServerHandler
    {
        // 헤더 읽는 메모리 캐싱
        private static readonly ReceiveHandler[] ReceiveHandlers = (ReceiveHandler[])Enum.GetValues(typeof(ReceiveHandler));

        public static void HandlePacket(GameClient client, PacketUtil pUtil)
        {
            int h = pUtil.GetInt();
            var header = GetHeader(h);

            if (header == ReceiveHandler.Null)
            { 
                // 헤더가 0(Null)으로 읽히는 경우
                Console.WriteLine("비정상 패킷(Null) 송신. 강제 종료합니다.");
            }

            if (string.IsNullOrEmpty(client.id))
            {
                bool isInitialPacket = (header == ReceiveHandler.LoginRequest || header == ReceiveHandler.RegisterRequest);

                if(!isInitialPacket)
                {
                    LogSystem.LogWrite($"[보안 경고] 미인증 유저({client.userIP})가 비정상 패킷({header}) 송신. 강제 종료합니다.");
                    client.Disconnect();
                    return;
                }
            }

            switch (header)
            {
                case ReceiveHandler.ClientClosed:
                    client.Disconnect();
                    break;
                case ReceiveHandler.LogOutRequest:
                    LoginHandler.ClientLogOutRequest(client, pUtil);
                    break;
                case ReceiveHandler.LoginRequest:
                    LoginHandler.ClientLoginRequest(client, pUtil);
                    break;
                case ReceiveHandler.RegisterRequest:
                    LoginHandler.ClientRegisterRequest(client, pUtil);
                    break;
                case ReceiveHandler.EnterSceneRequest:
                    SceneHandler.EnterSceneRequest(client, pUtil);
                    break;
                case ReceiveHandler.UserChatRequest:
                    SceneHandler.UserChatRequest(client, pUtil);
                    break;
                case ReceiveHandler.LeaveSceneRequest:
                    SceneHandler.LeaveSceneRequest(client, pUtil);
                    break;
                case ReceiveHandler.WarpSceneRequest:
                    SceneHandler.WarpSceneRequest(client, pUtil);
                    break;

                // 로비 / 방
                case ReceiveHandler.RoomListRequest:
                    RoomHandler.RoomListRequest(client, pUtil);
                    break;
                case ReceiveHandler.CreateRoomRequest:
                    RoomHandler.CreateRoomRequest(client, pUtil);
                    break;
                case ReceiveHandler.JoinRoomRequest:
                    RoomHandler.JoinRoomRequest(client, pUtil);
                    break;
                case ReceiveHandler.LeaveRoomRequest:
                    RoomHandler.LeaveRoomRequest(client, pUtil);
                    break;
                case ReceiveHandler.ReadyRequest:
                    RoomHandler.ReadyRequest(client, pUtil);
                    break;
                case ReceiveHandler.StartGameRequest:
                    RoomHandler.StartGameRequest(client, pUtil);
                    break;

                // 대국
                case ReceiveHandler.MoveRequest:
                    RoomHandler.MoveRequest(client, pUtil);
                    break;
                case ReceiveHandler.ResignRequest:
                    RoomHandler.ResignRequest(client, pUtil);
                    break;
                case ReceiveHandler.DrawOfferRequest:
                    RoomHandler.DrawOfferRequest(client, pUtil);
                    break;
                case ReceiveHandler.DrawResponseRequest:
                    RoomHandler.DrawResponseRequest(client, pUtil);
                    break;

                // 전적
                case ReceiveHandler.GameHistoryRequest:
                    RoomHandler.GameHistoryRequest(client, pUtil);
                    break;
                default:
                    LogSystem.LogWrite("아직 지정되지 않은 헤더입니다" + "[" + h + " | " + header + "]");
                    //LoginHandler.CheckBuildRequest(client, pUtil);
                    break;
            }
        }

        /// <summary>
        /// 파싱한 헤더를 Enum에서 찾아서 리턴
        /// </summary>
        /// <param name="header"></param>
        /// <returns></returns>
        public static ReceiveHandler GetHeader(int header)
        {
            foreach (ReceiveHandler h in ReceiveHandlers)
            {
                if ((int)h == header) return h;
            }
            return ReceiveHandler.Null;
        }

        /// <summary>
        /// 헤더 파싱 용 Little-Endian Int
        /// </summary>
        /// <param name="byteCode"></param>
        /// <returns></returns>
        public static int GetInt(byte[] byteCode)
        {
            int a1 = (byteCode[0] << 0);
            int a2 = (byteCode[1] << 8);
            int a3 = (byteCode[2] << 16);
            int a4 = (byteCode[3] << 24);
            return a1 + a2 + a3 + a4;
        }
    }
}
