using UnityChessServ.Network.Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.Network.Server
{
    interface IServer
    {
        /// <summary>
        /// 접속 유저 리스트
        /// </summary>
        /// <returns></returns>
        public List<GameClient> GetUserList();

        /// <summary>
        /// 서버에 유저 등록
        /// </summary>
        /// <param name="target"></param>
        public void AddUser(GameClient target);

        /// <summary>
        /// 서버에서 유저 해제
        /// </summary>
        /// <param name="target"></param>
        public void RemoveUser(GameClient target);

        /// <summary>
        /// 서버에 유저 정보 있는지 체크
        /// </summary>
        /// <param name="ID"></param>
        /// <returns></returns>
        public bool IsUserContained(String ID);

        /// <summary>
        /// 서버 전체 대상에게 패킷 보내기
        /// </summary>
        /// <param name="client"></param>
        /// <param name="sendUtil"></param>
        /// <param name="broadcastMyself">본인 확인 true=본인, false=그외 다수</param>
        public void BroadcastMessage(PacketUtil sendUtil, GameClient client = null, bool broadcastMyself = true, bool isChat = false);
    }
}
