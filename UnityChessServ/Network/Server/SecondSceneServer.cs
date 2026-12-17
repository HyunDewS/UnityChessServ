using UnityChessServ.Network.Client;
using UnityChessServ.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.Network.Server
{
    class SecondSceneServer : IServer
    {
        //싱글톤 서버 인스턴스
        public static SecondSceneServer Instance;
        //유저 정보
        public static List<GameClient> userList = new List<GameClient>();
        //유저 정보 락
        public object LockObj = new object();

        /// <summary>
        /// 싱글톤 형식으로 외부 서버 생성
        /// </summary>
        /// <returns></returns>
        public static SecondSceneServer GetInstance()
        {
            if (Instance == null)
            {
                Instance = new SecondSceneServer();
            }
            return Instance;
        }

        /// <summary>
        /// 접속 유저 리스트
        /// </summary>
        /// <returns></returns>
        public List<GameClient> GetUserList()
        {
            return userList;
        }

        /// <summary>
        /// 외부 서버에 유저 등록
        /// </summary>
        /// <param name="target"></param>
        public void AddUser(GameClient target)
        {
            lock (LockObj)
            {
                if (!IsUserContained(target.id))
                {
                    userList.Add(target);
                }
            }
        }

        /// <summary>
        /// 외부 서버에서 유저 해제
        /// </summary>
        /// <param name="target"></param>
        public void RemoveUser(GameClient target)
        {
            lock (LockObj)
            {
                if (IsUserContained(target.id))
                {
                    userList.Remove(target);
                }
            }
        }

        /// <summary>
        /// 외부 서버에 유저 정보 있는지 체크
        /// </summary>
        /// <param name="ID"></param>
        /// <returns></returns>
        public bool IsUserContained(String id)
        {
            bool find = false;
            lock (LockObj)
            {
                find = userList.Find(client => client.id == id) != null;
            }

            return find;
        }

        /// <summary>
        /// 전체 대상에게 패킷 보내기
        /// </summary>
        /// <param name="client"></param>
        /// <param name="sendUtil"></param>
        /// <param name="broadcastMyself"></param>
        public void BroadcastMessage(PacketUtil sendUtil, GameClient client, bool broadcastMyself, bool isChat)
        {
            // 보내다 실패하면 그 유저가 Disconnect → RemoveUser로 목록에서 빠지므로,
            // 목록을 복사해 두고 lock 밖에서 보낸다 (순회 중 목록 변경 예외 방지)
            List<GameClient> targets;
            lock (LockObj)
            {
                targets = new List<GameClient>(userList);
            }
            {
                foreach (GameClient target in targets)
                {
                    if (broadcastMyself || client != target)
                    {
                        target.Send(sendUtil);
                        if (isChat)
                        {
                            LogSystem.LogWrite($"To.{target.id}, From.{client.id}");
                        }
                    }
                }
            }
        }
    }
}
