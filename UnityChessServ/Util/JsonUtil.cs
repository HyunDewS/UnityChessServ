using UnityChessServ.Network.Client;
using UnityChessServ.DataBase;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using UnityChessServ.Network;

namespace UnityChessServ.Util
{
    class JsonUtil
    {
        public static string IP = "http://localhost:8888/";
        Stream dataStream;
        public static int count = 0;
        public CookieContainer cookieContainer = new CookieContainer();

        /// <summary>
        /// VO 오브젝트들 Serialize 하여 Json 통신
        /// </summary>
        /// <param name="url"></param>
        /// <param name=""></param>
        /// <returns></returns>
        public JObject GetJsonRequest(string url, object jsonObj, GameClient client, string method)
        {
            var jsonData = new Dictionary<string, object>();
            string data = JsonConvert.SerializeObject(jsonObj);

            LogSystem.LogWrite("Json Paramter 값 : " + jsonObj.ToString(), LogType.Debug);

            return GetJsonRequest(url, client, method, data);
        }

        /// <summary>
        /// Key-Value 형식의 파라미터를 Json String으로 변환하여 통신
        /// </summary>
        /// <param name="url"></param>
        /// <param name="jsonData"></param>
        /// <returns></returns>
        public JObject GetJsonRequest(string url, Dictionary<string, object> jsonData, GameClient client, string method)
        {
            return GetJsonRequest(url, client, method, GetJsonString(jsonData));
        }

        /// <summary>
        /// 웹 서버와 Json 형식으로 통신하여 리턴값을 반환
        /// </summary>
        /// <param name="url"></param>
        /// <param name="jsonData"></param>
        /// <returns></returns>
        /// <summary>
        /// HTTP 오류 응답(4xx/5xx)의 JSON 본문을 읽는다. 응답 자체가 없으면(서버 꺼짐 등) null.
        /// </summary>
        private static JObject ReadErrorBody(WebException webEx)
        {
            if (webEx.Response is not HttpWebResponse errorResponse) return null;
            try
            {
                using (Stream stream = errorResponse.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream))
                {
                    string text = reader.ReadToEnd().Trim();
                    return text.StartsWith("{") ? JObject.Parse(text) : null;
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                errorResponse.Dispose();
            }
        }

        public JObject GetJsonRequest(string url, GameClient client, string method, string jsonData = "")
        {
            byte[] postData = Encoding.UTF8.GetBytes(jsonData);

            if (method == "GET")
            {
                jsonData = "";
            }

            HttpWebRequest webRequest = (HttpWebRequest)WebRequest.Create(IP + url);
            webRequest.Method = method;
            webRequest.Timeout = 30 * 1000;
            webRequest.ContentType = "Application/JSON; charset=UTF-8";
            webRequest.KeepAlive = true;
            webRequest.CookieContainer = cookieContainer;
            webRequest.Headers["X-Requested-With"] = "XMLHttpRequest";

            // 로그인 때 받은 JWT를 붙여야 Spring의 인증이 필요한 API(로그아웃, 전적 갱신 등)가 403 없이 통과한다
            if (client != null && !string.IsNullOrEmpty(client.context))
            {
                webRequest.Headers["Authorization"] = "Bearer " + client.context;
            }

            if (method == "POST" || method == "PUT")
            {
                dataStream = webRequest.GetRequestStream();
                dataStream.Write(postData, 0, postData.Length);
                dataStream.Flush();
            }
            else if (method == "GET")
            {

            }

            try
            {
                HttpWebResponse res = (HttpWebResponse)webRequest.GetResponse();

                try
                {
                    HttpStatusCode status = res.StatusCode;

                    StringBuilder str = new StringBuilder("Json 통신을 시도합니다.\n");
                    str.AppendLine(string.Format("통신 시도 Url : {0} | 통신 상태 : {1}", url, status));
                    LogSystem.LogWrite(str.ToString(), LogType.Debug);
                    using (Stream resStream = res.GetResponseStream())
                    {
                        using (StreamReader streamReader = new StreamReader(resStream))
                        {
                            string responseText = streamReader.ReadToEnd();

                            if (responseText.Contains("<html>") || responseText.Contains("<body>") || responseText.Contains("<head>") || responseText.Contains("<!DOCTYPE html>"))
                            {
                                return null;
                            }
                            else
                            {
                                JObject obj = JObject.Parse(responseText);
                                str = new StringBuilder("Json 통신 응답 결과입니다.\n");
                                str.AppendLine(ShowJsonData(obj));

                                LogSystem.LogWrite(str.ToString(), LogType.Debug);
                                foreach (Cookie cookie in res.Cookies)
                                {
                                    cookieContainer.Add(cookie);
                                }
                                return obj;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogSystem.LogWrite("check in ex!");
                    LogSystem.LogWrite(client.id + " ---" + ex.Message, LogType.Error);
                    return null;
                }
                finally
                {
                    if (res != null && url.Contains("logout"))
                    {
                        ((IDisposable)res).Dispose();
                        cookieContainer = new CookieContainer();
                    }
                }
            }
            catch (Exception e)
            {
                LogSystem.LogWrite("check out ex!");
                if (e is WebException webEx)
                {
                    LogSystem.LogWrite(client?.id + " ---" + e.Message, LogType.Warning);

                    // 401/400/403 같은 오류 응답도 Spring은 {"success":false,"message":...} JSON을 보낸다.
                    // 본문을 읽어서 돌려줘야 "비밀번호 틀림"과 "Spring 연결 실패(본문 없음)"를 구분할 수 있다.
                    JObject errorBody = ReadErrorBody(webEx);
                    if (errorBody != null)
                    {
                        LogSystem.LogWrite("Json 오류 응답 결과입니다.\n" + ShowJsonData(errorBody), LogType.Debug);
                        return errorBody;
                    }
                    return null;
                }
                LogSystem.LogWrite(client.id + " ---" + e.Message, LogType.Error);
                return null;
            }
            finally
            {
                if (method == "POST")
                {
                    dataStream.Dispose();
                    dataStream.Close();
                }
                else if (method == "GET")
                {

                }
            }
        }

        /// <summary>
        /// JSon 요청 시 필요한 파라미터를 string 형식으로 변환
        /// </summary>
        /// <param name="jsonData"></param>
        /// <returns></returns>
        public string GetJsonString(Dictionary<string, object> jsonData)
        {
            if (jsonData == null || jsonData.Count <= 0)
            {
                return "";
            }

            StringBuilder str = new StringBuilder("{");

            KeyValuePair<string, object> lastData = jsonData.Last();

            foreach (KeyValuePair<string, object> data in jsonData)
            {
                str.Append('"');
                str.Append(data.Key);
                str.Append('"');
                str.Append(':');

                if (data.Value.GetType() == typeof(Dictionary<string, object>))
                {
                    Dictionary<string, object> arr = (Dictionary<string, object>)data.Value;
                    KeyValuePair<string, object> aLast = arr.Last();
                    str.Append('[');
                    foreach (KeyValuePair<string, object> pair in arr)
                    {
                        str.Append('"');
                        str.Append(pair.Key);
                        str.Append('"');
                        str.Append(':');

                        str.Append('"');
                        str.Append(pair.Value);
                        str.Append('"');

                        if (!pair.Equals(aLast))
                        {
                            str.Append(',');
                        }
                        else
                        {
                            str.Append(']');
                        }
                    }

                    if (!data.Equals(lastData))
                    {
                        str.Append(',');
                    }
                    else
                    {
                        str.Append('}');
                    }
                }
                else
                {
                    str.Append('"');
                    str.Append(data.Value);
                    str.Append('"');

                    if (!data.Equals(lastData))
                    {
                        str.Append(',');
                    }
                    else
                    {
                        str.Append('}');
                    }
                }
            }

            LogSystem.LogWrite("Json Paramter 값 : " + str.ToString(), LogType.Debug);
            return str.ToString();
        }

        /// <summary>
        /// Json 요청에서 받은 ResponseData를 String 형식으로 변환
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
        public string ShowJsonData(JObject obj)
        {
            StringBuilder str = new StringBuilder();
            str.AppendLine("{");
            foreach (KeyValuePair<string, JToken> token in obj)
            {
                str.Append("    \"" + token.Key + "\": ");
                if (token.Value.GetType() == typeof(JArray))
                {
                    str.AppendLine("JSON 배열 시작");
                    JArray array = (JArray)token.Value;
                    foreach (var pObj in array.Children<JObject>())
                    {
                        foreach (var prop in pObj.Properties())
                        {
                            str.AppendLine("키 : " + prop.Name + " | 값 : " + prop.Value);
                        }

                    }
                    str.AppendLine("JSON 배열 종료");
                }
                else if (token.Value.GetType() == typeof(JObject))
                {
                    str.AppendLine("{");
                    JObject array = (JObject)token.Value;
                    foreach (var prop in array.Children<JProperty>())
                    {
                        str.Append("      \"");
                        str.Append(prop.Name);
                        str.Append("\": ");
                        str.Append("\"");
                        str.Append(prop.Value);
                        str.AppendLine("\",");
                    }
                    str.AppendLine("    }");
                }
                else
                {
                    str.AppendLine("\"" + token.Value + "\",");
                }
            }
            str.AppendLine("}");
            return str.ToString();
        }

        /// <summary>
        /// 응답받은 Json 데이터 중 필요한 데이터를 Array에서 Key를 통해 찾아냄.
        /// </summary>
        /// <param name="array"></param>
        /// <param name="key"></param>
        /// <returns></returns>
        public string GetJsonArrayData(JArray array, string key)
        {
            foreach (var pObj in array.Children<JObject>())
            {
                foreach (var prop in pObj.Properties())
                {
                    if (prop.Name.Equals(key))
                    {
                        return prop.Value.ToString();
                    }
                }
            }
            return null;
        }
    }
}
