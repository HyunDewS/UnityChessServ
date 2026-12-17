using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.DataBase
{
    public class DataBaseVO
    {
        public class LoginUserVO                            // POST메서드로 webrequest할 때 사용되는 클래스
        {
            public string userId { get; set; }
            public string password { get; set; }
            public override string ToString()
            {
                return "LoginUserVO [userID = " + userId + ", userPW = ****]"; // 비밀번호는 로그에 남기지 않음
            }
        }

        public class RegisterUserVO
        {
            public string userId { get; set; }
            public string password { get; set; }
            public string nickname { get; set; }

            public override string ToString()
            {
                return $"RegisterUserVO [userId={userId}, nickname={nickname}]";
            }
        }

        public class LogoutVO
        {
            public string userId { get; set; }

            public override string ToString()
            {
                return $"LogoutVO [userId={userId}]";
            }
        }

        public class GameResultVO                           // 대국 종료 시 Spring에 결과 반영 요청
        {
            public string whiteUserId { get; set; }
            public string blackUserId { get; set; }
            public string result { get; set; }      // WHITE_WIN, BLACK_WIN, DRAW
            public string endReason { get; set; }   // CHECKMATE, RESIGN, OPPONENT_LEFT ...
            public string moves { get; set; }       // SAN 기보 (공백 구분)

            public override string ToString()
            {
                return $"GameResultVO [white={whiteUserId}, black={blackUserId}, result={result}, reason={endReason}]";
            }
        }

        public class GetVO                                  // GET메서드로 webrequest할 때 사용되는 클래스
        {
            public override string ToString()
            {
                return "GET Method.";
            }
        }
    }
}
