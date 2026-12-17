using UnityChessServ.Network;
using UnityChessServ.Network.Client;
using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace UnityChessServ.Util
{
    public class Start
    {
        /// <summary>
        /// 서버를 실행하는 메인 함수
        /// </summary>
        /// <param name="args"></param>
        /// <returns></returns>
        public static void Main(string[] args)
        {
            // 현재 날짜와 시간 얻기
            DateTime currentTime = DateTime.Now;

            // 자정 계산
            DateTime midnight = currentTime.Date;

            // 다음날 자정
            DateTime tomorrow = midnight.AddDays(1);
            TimeSpan timeToMidnight = tomorrow - currentTime;

            // 메서드 실행을 위한 타이머 설정
            TimerCallback callback = new TimerCallback(SendMail);
            Timer timer = new Timer(callback, null, timeToMidnight, TimeSpan.FromDays(1));

            try
            {
                ServerSocket.GetInstance();

                while (Console.ReadLine() != null)
                {
                    timer.Dispose();

                    Thread.Sleep(1000);
                }
            }
            catch (Exception e)
            {
                LogSystem.LogWrite(e.Message, LogType.Error);
            }
        }

        static void SendMail(object state)
        {
            StringBuilder mail = new StringBuilder("");
            foreach (string timeStamp in GameClient.GetAndClearTimeStempList())
            {
                mail.Append(timeStamp + "\n");
            }
            SMTPSystem.WriteToEmailPlayer(mail.ToString());
            LogSystem.LogWrite("sendMail finish");
        }

        private static string GetPublicIP()
        {
            string publicIp = new WebClient().DownloadString("http://ipinfo.io/ip").Trim();

            //null경우 Get Internal IP를 가져오게 한다.
            if (String.IsNullOrWhiteSpace(publicIp))
            {
                publicIp = GetInternalIP();
            }

            return publicIp;
        }

        public static string GetInternalIP()
        {
            var host = Dns.GetHostEntry(Dns.GetHostName());

            foreach (var ip in host.AddressList)
            {
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    return ip.ToString();
                }
            }

            throw new Exception("IPv4 주소를 찾을 수 없습니다.");
        }
    }
}