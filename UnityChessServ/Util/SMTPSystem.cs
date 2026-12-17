using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.Util
{
    class SMTPSystem
    {
        public static void WriteToEmail(string message)
        {
            try
            {
                // Credential
                var credentials = new NetworkCredential("보내는 이메일주소", "비밀번호");

                // Mail message
                var mail = new MailMessage()
                {
                    From = new MailAddress("보내는 이메일주소"),

                    Subject = "Server Have Error.",

                    Body = message
                };

                string[] address = { "받는 이메일주소1", "받는 이메일주소2", "받는 이메일주소3" };

                for (int i = 0; i < address.Length; i++)
                {
                    mail.To.Add(new MailAddress(address[i]));
                }

                // Smtp client
                var client = new SmtpClient()
                {
                    Port = 587,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false,
                    Host = "회사.smtp.주소",
                    EnableSsl = false,
                    Credentials = credentials
                };

                // Send it...         
                client.Send(mail);

            }
            catch (Exception ex)
            {
                Console.ReadKey();

                return;
            }

            Console.ReadKey();
        }

        public static void WriteToEmailPlayer(string message)
        {
            try
            {
                // Credential
                var credentials = new NetworkCredential("보내는 이메일주소", "비밀번호");

                // Mail message
                var mail = new MailMessage()
                {
                    From = new MailAddress("보내는 이메일주소"),

                    Subject = "Server Live User.",

                    Body = message
                };

                mail.To.Add(new MailAddress("받는 이메일주소"));

                // Smtp client
                var client = new SmtpClient()
                {
                    Port = 587,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false,
                    Host = "회사.smtp.주소",
                    EnableSsl = false,
                    Credentials = credentials
                };

                // Send it...         
                client.Send(mail);
            }
            catch (Exception ex)
            {
                Console.ReadKey();

                return;
            }

            Console.ReadKey();
        }
    }
}
