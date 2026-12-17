using UnityChessServ.DataBase;
using UnityChessServ.Network.Client;
using UnityChessServ.Network.Server;
using UnityChessServ.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Org.BouncyCastle.Tsp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.Network.Handler
{
    class SceneHandler
    {
        public static int targetNum = 0;

        /// <summary>
		/// 접속한 씬의 플레이어 리스트 로딩
		/// </summary>
		/// <param name="client"></param>
		/// <param name="pUtil"></param>
		public static void EnterSceneRequest(GameClient client, PacketUtil pUtil)
        {
            var serverName = pUtil.GetString();
            var server = GameUtil.GetServerFromName(serverName);

            /////////////////////////////////////////////////////////////////////////
            LogSystem.LogWrite("/" + serverName + "서버에 접속했습니다." + client.id);

            client.server = server;

            //자신의 정보를 다른 대상들에게 전달
            var sendUtil = new PacketUtil(SendHandler.EnterSceneResult);
            sendUtil.SetString(client.id);
            sendUtil.SetString(client.nick);

            Console.WriteLine($"server - {client.server}");
            server.AddUser(client);
            client.server.BroadcastMessage(sendUtil, client, false);

            ///////////////////////////////////////////////////////////


            //다른 대상들의 정보 불러오기
            sendUtil = new PacketUtil(SendHandler.PlayerListResult);
                
            sendUtil.SetInt(client.server.GetUserList().Count - 1);
            foreach (var target in client.server.GetUserList())
            {
                if (target != client)
                {
                    sendUtil.SetString(target.id);
                    sendUtil.SetString(target.nick);
                }
            }
            client.Send(sendUtil);
        }

        /// <summary>
		/// 접속한 씬에서 나가는 함수
		/// </summary>
		/// <param name="client"></param>
		public static void LeaveSceneRequest(GameClient client, PacketUtil pUtil)
        {
            if (client.server == null) //자기
            {
                LogSystem.LogWrite("client.server = " + client.server);
                //client.Disconnect();
            }
            else if (client.id != null && client.server != null) //다른 사람들
            {
                LogSystem.LogWrite($"client.server.LeaveScene - {client.server}");
                //해당 씬에 접속중인 사람들에게 내 정보 삭제 요청
                var sendUtil = new PacketUtil(SendHandler.LeaveSceneResult);
                sendUtil.SetString(client.id);
                client.server.BroadcastMessage(sendUtil, client, false);

                //서버 해제
                client.server.RemoveUser(client);
                client.server = null;
            }
        }

        /// <summary>
		/// 유저 채팅 정보 전달
		/// </summary>
		/// <param name="client"></param>
		/// <param name="pUtil"></param>
		public static void UserChatRequest(GameClient client, PacketUtil pUtil)
        {
            string id = pUtil.GetString();
            string text = pUtil.GetString();

            if (text.EndsWith("동시접속자"))
            {
                System.Console.WriteLine("현재 동시 접속자 수는 {0}명 입니다.", GameUtil.playerList.Count);
            }

            if (client.server.IsUserContained(id))
            {
                var sendUtil = new PacketUtil(SendHandler.UserChatResult);
                sendUtil.SetString(text);
                client.server.BroadcastMessage(sendUtil, client, false, true);
            }
        }

        /// <summary>
        /// 씬 간 워프 함수
        /// </summary>
        /// <param name="client"></param>
        /// <param name="pUtil"></param>
        public static void WarpSceneRequest(GameClient client, PacketUtil pUtil)
        {
            bool bEnter = true;

            //1. 간단한 검증 체크
            if (pUtil.GetString() != client.id)
            {
                bEnter = false;
            }

            try
            {
                if (bEnter)
                {
                    //로그인 서버의 경우 그냥 삭제 한 후 바로 끝내버림
                    if (client.server is LoginServer)
                    {
                        client.server.RemoveUser(client);

                        return;
                    }

                    var beforeSceneName = pUtil.GetString();
                    var newSceneName = pUtil.GetString();



                    //3. 성공 시 새 서버 로그인 보내기
                    if (bEnter)
                    {


                    }

                    //4. 성공 시 현재 서버에서 캐릭터 삭제
                    if (bEnter)
                    {
                        //현재 씬에서 삭제 요청
                        var sUtil = new PacketUtil(SendHandler.LeaveSceneResult);
                        sUtil.SetString(client.id);
                        client.server.BroadcastMessage(sUtil, client, false);

                        client.server.RemoveUser(client);

                        LogSystem.LogWrite(newSceneName + " 씬으로 워프를 시도합니다." +   client.id);
                    }
                }
            }
            finally
            {
                var sendUtil = new PacketUtil(SendHandler.WarpSceneResult);
                sendUtil.SetBool(bEnter);

                client.Send(sendUtil);
            }
        }
    }
}