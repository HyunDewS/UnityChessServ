using UnityChessServ.Network.Client;
using UnityChessServ.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Http;
using System.IO;

namespace UnityChessServ.Network
{
    class ServerSocket : Socket
    {
        public static ServerSocket Instance;
        public const int PACKET_MAX_SIZE = 0x4000;
        public const short Port = 8080;
        //public static byte[] Buffer = new byte[PACKET_MAX_SIZE];
        public TcpListener listener;

        /// <summary>
        /// 게임 서버 소켓 Initialize, 아이피 및 포트를 설정하여 소켓 오픈
        /// </summary>
        public ServerSocket() : base(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
        {
            listener = new TcpListener(IPAddress.Any, Port);
            listener.Start();

            listener.BeginAcceptTcpClient(Accept, this);

            LogSystem.LogWrite("서버를 " + Port + " 포트에서 연결합니다.");
        }       

        /// <summary>
        /// 유저 접속 시 발동되는 이벤트 함수 설정
        /// </summary>
        /// <param name="result"></param>
        private void Accept(IAsyncResult result)
        {
            TcpClient client = null;
            try
            {
                client = listener.EndAcceptTcpClient(result);
                NetworkStream stream = client.GetStream();

                GameClient newClient = new GameClient(client, stream);
                newClient.userIP = client.Client.RemoteEndPoint.ToString();

                GameUtil.playerList.Add(newClient);

                newClient.StartReceiving();

                LogSystem.LogWrite(newClient.userIP + "접속 성공");
            }
            catch (Exception ex)
            {
                LogSystem.LogWrite("Accept Error : " + ex.ToString(), LogType.Error);
                Close();
            }
            finally
            {
                listener.BeginAcceptTcpClient(Accept, this);
            }
        }

        /// <summary>
        /// 싱글톤으로 게임 서버 소켓을 생성
        /// </summary>
        /// <returns></returns>
        public static ServerSocket GetInstance()
        {
            if (Instance == null)
            {
                Instance = new ServerSocket();
            }
            return Instance;
        }
    }
}
