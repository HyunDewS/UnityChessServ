using UnityChessServ.Network;
using UnityChessServ.DataBase;
using UnityChessServ.Network.Server;
using UnityChessServ.Network.Handler;
using UnityChessServ.Util;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityChessServ.Network.Client;
using UnityChessServ.Network.Rooms;
using System.Net;
using Microsoft.AspNetCore.Http;
using System.Net.WebSockets;
using Newtonsoft.Json;
using System.Text.Json.Nodes;

namespace UnityChessServ.Network.Handler
{
    class LoginHandler
    {
        public static LoginServer LoginServer = LoginServer.GetInstance();
        public static FirstSceneServer CampusWorldServer = FirstSceneServer.GetInstance();

        /// <summary>
		/// 클라이언트 로그인 시도 처리
		/// </summary>
		/// <param name="client"></param>
		/// <param name="pUtil"></param>
		public static void ClientLoginRequest(GameClient client, PacketUtil pUtil)
        {
            string id = pUtil.GetString();
            string pw = pUtil.GetString();

            var vo = new DataBaseVO.LoginUserVO
            {
                userId = id,
                password = pw,
            };

            JsonUtil jsonUtil = new JsonUtil();
            JObject obj = jsonUtil.GetJsonRequest("api/users/login", vo, client, "POST");

            if (obj != null && obj["success"] != null && (bool)obj["success"])
            {
                var response = obj["data"];
                string token = response["token"].ToString();

                // 같은 아이디가 이미 접속 중이면 새 로그인이 이전 접속을 대체한다.
                // (네트워크가 잠깐 끊겨 서버가 아직 이전 연결을 정리하지 못한 상태에서 재접속하는 경우 대비)
                // 이전 접속에는 "연결 종료(다른 곳에서 로그인)"를 알리고 끊는다 → 대국 중이었다면 재접속 대기로 전환
                GameClient previous = null;
                lock (GameUtil.clientList)
                {
                    if (GameUtil.clientList.TryGetValue(id, out var existing) && existing != client)
                        previous = existing;
                }
                if (previous != null)
                {
                    LogSystem.LogWrite($"[Proxy Login] 유저 {id} 새 접속으로 이전 접속 대체", LogType.Warning);
                    previous.Disconnect(false, true);
                }

                client.id = id;
                client.isAllow = true;
                client.StopLoginTimer();

                client.server = LoginServer;

                client.context = token;
                client.nick = response["nickname"].ToString();
                client.eloRating = (int)response["eloRating"];
                client.winCount = (int)response["winCount"];
                client.loseCount = (int)response["loseCount"];
                client.drawCount = (int)response["drawCount"];

                lock (GameUtil.clientList)
                {
                    GameUtil.clientList[client.id] = client;
                }
                LoginServer.AddUser(client);

                var sendUtil = new PacketUtil(SendHandler.LoginResult);
                sendUtil.SetBool(true);
                sendUtil.SetString(client.nick);
                sendUtil.SetInt(client.eloRating);
                sendUtil.SetInt(client.winCount);
                sendUtil.SetInt(client.loseCount);
                sendUtil.SetInt(client.drawCount);

                client.Send(sendUtil);
                client.startTime = DateTime.Now;

                LogSystem.LogWrite($"[Proxy Login] 유저 {id} 인증 완료 (JWT 수령)");

                // 끊겼던 대국이 있으면 바로 복귀 (로그인 결과 다음에 대국 복구 패킷이 간다)
                RoomManager.OnLogin(client);
            }
            else
            {
                var sendUtil = new PacketUtil(SendHandler.LoginResult);
                sendUtil.SetBool(false);
                sendUtil.SetString(obj == null ? "서버(DB)와 통신하지 못했습니다." : "아이디 또는 비밀번호를 확인하세요.");
                client.Send(sendUtil);

                LogSystem.LogWrite($"[Proxy Login] 유저 {id} 인증 실패", LogType.Error);
            }
        }

        /// <summary>
        /// 클라이언트 회원가입 시도 처리
        /// </summary>
        /// <param name="client"></param>
        /// <param name="pUtil"></param>
        public static void ClientRegisterRequest(GameClient client, PacketUtil pUtil)
        {
            string id = pUtil.GetString();
            string pw = pUtil.GetString();
            string nick = pUtil.GetString();

            Console.WriteLine($"[회원가입 요청] ID: {id}, Nickname: {nick}");

            // 스프링 서버와 통신하기 위한 VO 객체 생성 및 세팅
            var vo = new DataBaseVO.RegisterUserVO
            {
                userId = id,
                password = pw,
                nickname = nick
            };

            // 이미 준비된 JsonUtil을 통해 스프링의 회원가입 API 엔드포인트 호출
            JsonUtil jsonUtil = new JsonUtil();
            // 스프링의 URL: /api/users/signup (POST 방식)
            JObject response = jsonUtil.GetJsonRequest("api/users/signup", vo, client, "POST");

            // 스프링의 APIResponse 분석
            if (response != null && response["success"] != null && (bool)response["success"])
            {
                LogSystem.LogWrite($"[회원가입 성공] 유저 {id}({nick}) 등록 완료.");

                // 유니티 클라이언트에 성공 바이너리 패킷 송신
                var sendUtil = new PacketUtil(SendHandler.RegisterResult);
                sendUtil.SetBool(true); // 성공코드전송

                client.Send(sendUtil);
            }
            else
            {
                // 실패 시 (스프링에서 IllegalStateException 등으로 "이미 사용 중인 아이디/닉네임입니다"가 터진 경우)
                string errorMessage = response != null && response["message"] != null
                                      ? response["message"].ToString()
                                      : "서버 오류로 인해 회원가입에 실패했습니다.";

                LogSystem.LogWrite($"[회원가입 실패] ID: {id} - 사유: {errorMessage}", LogType.Error);

                // 6. 유니티 클라이언트에 실패 바이너리 패킷 송신
                var sendUtil = new PacketUtil(SendHandler.RegisterResult);
                sendUtil.SetBool(false);
                // 클라이언트 화면에 "이미 사용 중인 닉네임입니다" 같은 텍스트를 띄울 수 있도록 에러 메시지도 패킷에 담아 보냅니다.
                sendUtil.SetString(errorMessage);

                client.Send(sendUtil);
            }
        }

        /// <summary>
        /// 클라이언트 로그아웃 시도 처리
        /// </summary>
        /// <param name="client"></param>
        /// <param name="pUtil"></param>
        public static void ClientLogOutRequest(GameClient client, PacketUtil pUtil)
        {
            // 로그인을 하지 않은 가입 전 유저라면 패스
            if (client == null || string.IsNullOrEmpty(client.id)) return;

            var vo = new DataBaseVO.LogoutVO()
            {
                userId = client.id
            };

            JsonUtil jsonUtil = new JsonUtil();

            JObject obj = jsonUtil.GetJsonRequest("api/users/logout", vo, client, "POST");

            if (obj != null && obj["success"] != null && (bool)obj["success"])
            {
                Console.WriteLine($"[로그아웃 완료] 유저 {client.id} 스프링 DB 상태 정상 변경 완료.");
            }
        }

        /// <summary>
        /// 빌드 버전 확인
        /// </summary>
        //public static void CheckBuildRequest(GameClient client, PacketUtil pUtil)
        //{
        //    try
        //    {
        //        string clientVersion = pUtil.GetString();
        //        var sendUtil = new PacketUtil(SendHandler.CheckBuildResult);

        //        if (clientVersion != client.buildVersion)
        //        {
        //            sendUtil.SetBool(false);
        //        }
        //        else if (clientVersion == client.buildVersion)
        //        {
        //            sendUtil.SetBool(true);
        //        }
        //        client.Send(sendUtil);
        //    }
        //    catch (NullReferenceException)
        //    {
        //        var sendUtil = new PacketUtil(SendHandler.CheckBuildResult);
        //        sendUtil.SetBool(false);
        //        client.Send(sendUtil);
        //    }
        //}
    }
}