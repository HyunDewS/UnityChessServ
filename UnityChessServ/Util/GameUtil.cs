using UnityChessServ.Network.Client;
using UnityChessServ.Network.Server;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.Util
{
    class GameUtil
    {
        public static readonly DateTime jan1st1970 = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        //디버그용 동시접속자 숫자 계산
        public static List<GameClient> playerList = new List<GameClient>();
        //ip주소
        public static string ip;
        //하트비트 매직 넘버
        public const int MAGIC_NUM = 0x107;
        //클라이언트를 모아둔 Dictionary
        public static Dictionary<string, GameClient> clientList = new Dictionary<string, GameClient>();

        /// <summary>
		/// Java에 있는 그것
		/// </summary>
		/// <returns></returns>
		public static long CurrentTimeMillis()
        {
            return (long)(DateTime.UtcNow - jan1st1970).TotalMilliseconds;
        }

        /// <summary>
		/// 서버 이름에 따른 객체 반환
		/// </summary>
		/// <param name="name"></param>
		/// <returns></returns>
        public static IServer GetServerFromName(string name)
        {
            IServer server = null;
            switch (name)
            {
                case "FirstScene":
                    server = FirstSceneServer.GetInstance();
                    break;
                case "SecondScene":
                    server = SecondSceneServer.GetInstance();
                    break;
            }
            return server;
        }
    }
}
