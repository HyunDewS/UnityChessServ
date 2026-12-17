using UnityChessServ.DataBase;
using UnityChessServ.Network;
using UnityChessServ.Network.Handler;
using UnityChessServ.Network.Server;
using UnityChessServ.Util;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace UnityChessServ.Network.Client
{
    class GameClient
    {
        //통신 관련 정보
        public TcpClient socket;
        public NetworkStream stream;
        public byte[] _receiveBuffer;
        public IServer server;
        public long lastPingTime;
        public bool isAlive;
        public bool isAllow;
        private System.Timers.Timer _loginTimer;
        private List<byte> _accumulatedBuffer = new List<byte>();
        private readonly object _bufferLock = new object();
        private readonly object _sendLock = new object(); // 여러 스레드(방 브로드캐스트 등)가 동시에 보내도 패킷이 섞이지 않게

        public string id;
        public string nick;
        public string context;
        public int eloRating;
        public int winCount = 0;
        public int loseCount = 0;
        public int drawCount = 0;

        public DateTime startTime;
        public DateTime endTime;
        public static List<string> timeStempList = new List<string>();
        public string userIP;

        private object lockObject = new object();
        private object serverHandlerLockObject = new object();
        private CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private CancellationToken cancellationToken;

        /// <summary>
        /// 클라이언트 접속 시 새 클래스 선언
        /// </summary>
        /// <param name="socket"></param>
        public GameClient(TcpClient client, NetworkStream networkStream)
        {
            this.socket = client;
            this.stream = networkStream;
            this._receiveBuffer = new byte[ServerSocket.PACKET_MAX_SIZE];

            Initialization();
        }

        public void StartReceiving()
        {
            stream.BeginRead(_receiveBuffer, 0, _receiveBuffer.Length, UserPacketReceived, null);
        }

        public void StartLoginTimeout(double seconds = 30.0)
        {
            _loginTimer = new System.Timers.Timer(seconds * 1000);
            _loginTimer.Elapsed += (sender, e) => {
                if (string.IsNullOrEmpty(this.id))
                {
                    LogSystem.LogWrite($"[보안] {this.userIP} : 로그인 시간 초과로 연결 해제.");
                    this.Disconnect();
                }
                _loginTimer.Stop();
                _loginTimer.Dispose();
            };
            _loginTimer.AutoReset = false; // 한 번만 실행
            _loginTimer.Start();
        }

        // LoginHandler에서 로그인 성공 시 이 메서드를 호출해줘야 합니다.
        public void StopLoginTimer()
        {
            if (_loginTimer != null)
            {
                _loginTimer.Stop();
                _loginTimer.Dispose();
                _loginTimer = null;
            }
        }

        /// <summary>
        /// 소켓을 통해 패킷을 수신 받으면, 헤더를 파싱하여 패킷별로 분류함.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void UserPacketReceived(IAsyncResult result)
        {
            try
            {
                if (socket == null || !socket.Connected) return;

                int size = stream.EndRead(result);

                // [비정상 종료 감지 1] 받은 사이즈가 0이면 상대방이 소켓을 닫은 것임
                if (size <= 0)
                {
                    LogSystem.LogWrite($"[접속 해제] {id} 유저가 정상 또는 비정상적으로 종료되었습니다.");
                    Disconnect();
                    return;
                }

                if (size > 0)
                {
                    lock (_bufferLock)
                    {
                        // 받은 데이터를 누적 버퍼에 추가
                        byte[] temp = new byte[size];
                        Array.Copy(this._receiveBuffer, 0, temp, 0, size);
                        // 일단 누적함에 담기
                        _accumulatedBuffer.AddRange(temp);
                        Console.WriteLine("받은 원본 데이터: " + BitConverter.ToString(temp));

                        // 누적된 데이터에서 완성된 패킷이 있는지 계속 확인 (루프)
                        while (_accumulatedBuffer.Count >= 4)
                        {
                            // 패킷의 전체 길이를 확인
                            int packetLength = BitConverter.ToInt32(_accumulatedBuffer.GetRange(0, 4).ToArray(), 0);

                            // 보안 체크 : 패킷 길이가 너무 비정상적이면 연결 끊기
                            if (packetLength <= 0 || packetLength > ServerSocket.PACKET_MAX_SIZE)
                            {
                                LogSystem.LogWrite($"[경고] 비정상 패킷 길이({packetLength}). 연결 해제.");
                                Disconnect();
                                return;
                            }

                            // 아직 전체 패킷이 다 안 왔다면 다음 수신을 기다림
                            if (_accumulatedBuffer.Count < packetLength)
                            {
                                break;
                            }

                            // 완벽한 하나의 패킷이 모였다면 추출
                            byte[] completePacket = _accumulatedBuffer.GetRange(0, packetLength).ToArray();
                            _accumulatedBuffer.RemoveRange(0, packetLength); // 사용한 데이터는 삭제

                            // 추출 후 남은 버퍼 크기 로그 찍기
                            Console.WriteLine($"[서버 루프] 패킷 추출 완료(길이:{packetLength}). 남은 버퍼 바이트: {_accumulatedBuffer.Count}");

                            // 길이 4바이트를 제외한 순수 데이터만 핸들러로 전달
                            byte[] actualData = new byte[completePacket.Length - 4];
                            Array.Copy(completePacket, 4, actualData, 0, actualData.Length);

                            // 패킷 처리 (기존 로직 연결)
                            PacketUtil pUtil = new PacketUtil(actualData);
                            ServerHandler.HandlePacket(this, pUtil);
                        }
                    }

                    // [수정] 현재 스트림이 사용 가능한 상태이고 소켓이 연결되어 있을 때만 BeginRead 호출
                    if (this.socket != null && this.socket.Connected && stream != null && stream.CanRead)
                    {
                        stream.BeginRead(this._receiveBuffer, 0, this._receiveBuffer.Length, UserPacketReceived, null);
                    }
                }
            }
            catch (SocketException ex)
            {
                // [비정상 종료 감지 2] 강제 종료 등으로 소켓이 파괴된 경우
                LogSystem.LogWrite($"[소켓 에러] {id} 유저와 연결이 강제로 끊겼습니다: {ex.Message}");
                Disconnect();
            }
            catch (ObjectDisposedException)
            {
                // 스트림이 이미 닫힌 경우 조용히 넘어감
                Disconnect();
            }
            catch (Exception ex)
            {
                LogSystem.LogWrite("수신 에러: " + ex.Message);
                Disconnect();
            }
        }

        /// <summary>
        /// 가공된 패킷을 클라이언트로 송신하는 함수.
        /// </summary>
        /// <param name="pUtil"></param>
        public void Send(PacketUtil pUtil)
        {
            try
            {
                SendHandler header = GetHeader(ServerHandler.GetInt(pUtil.GetBytes()));
                byte[] data = pUtil.GetSendData();
                // BeginWrite를 겹쳐 호출하면 한 스트림에 두 패킷이 섞일 수 있어 동기 Write + lock으로 순서를 보장
                lock (_sendLock)
                {
                    stream.Write(data, 0, data.Length);
                }
                LogSystem.LogWrite($"header - {header}");
            }
            catch (IOException ex)
            {
                if (ex.InnerException is SocketException timeOutEX && timeOutEX.SocketErrorCode == SocketError.TimedOut)
                {
                    LogSystem.LogWrite($"Catch Connection timed out: {ex.Message}", LogType.Warning);
                    Disconnect();
                }
                else if (ex.InnerException is SocketException resetEX && resetEX.SocketErrorCode == SocketError.ConnectionReset)
                {
                    LogSystem.LogWrite($"Catch Connection Reset by Peer: {ex.Message}", LogType.Warning);
                    Disconnect();
                }
                else
                {
                    LogSystem.LogWrite($"Catch IOException: {ex.Message}", LogType.Error);
                    // 끊긴 상대에게 쓰다 실패한 경우. 예전 Reconnect()는 서버가 자기 자신(0.0.0.0:8080)에 새로 접속해
                    // 유령 연결을 만들었기 때문에 연결 정리만 한다.
                    Disconnect();
                }
            }
            catch (SocketException ex)
            {
                LogSystem.LogWrite($"Catch SocketException: {ex.Message}", LogType.Error);
                Disconnect();
            }
            catch
            {
                if (socket.Connected)
                {
                    //socket.Shutdown(SocketShutdown.Both);
                    socket.Dispose();
                    socket.Close();
                }
            }
        }

        public void Reconnect()
        {
            try
            {
                if (socket != null)
                {
                    socket.Close();
                }

                socket = new TcpClient(IPAddress.Any.ToString(), ServerSocket.Port);
                stream = socket.GetStream();
            }
            catch (Exception ex)
            {
                LogSystem.LogWrite($"Failed to reconnect: {ex.Message}");
                Disconnect(true);
            }
        }

        public void SendCallback(IAsyncResult result)
        {
            try
            {
                stream.EndWrite(result);
            }
            catch (IOException ex)
            {
                LogSystem.LogWrite(ex.ToString(), LogType.Error);
                Disconnect();
            }
            catch (SocketException ex)
            {
                LogSystem.LogWrite(ex.ToString(), LogType.Error);
                Disconnect();
            }
            catch (Exception ex)
            {
                LogSystem.LogWrite(ex.ToString(), LogType.Fatal);
            }
        }

        /// <summary>                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                           
        /// 파싱한 헤더를 Enum에서 찾아서 리턴
        /// </summary>
        /// <param name="header"></param>
        /// <returns></returns>
        public static SendHandler GetHeader(int header)
        {
            foreach (SendHandler h in Enum.GetValues(typeof(SendHandler)))
            {
                if (((int)h) == header)
                {
                    return h;
                }
            }
            return SendHandler.Null;
        }

        /// <summary>
        /// 유저 서버 접속 시 정상 접속 검증 체크 함수
        /// </summary>
        private void Initialization()
        {
            IPEndPoint remoteAddr = (IPEndPoint)socket.Client.RemoteEndPoint;
            LogSystem.LogWrite("/" + remoteAddr.Address.ToString() + "에서 새 유저가 서버에 접속을 시도했습니다.");
            userIP = remoteAddr.Address.ToString();

            var pUtil = new PacketUtil(SendHandler.ClientConnected);
            pUtil.SetBool(true);

            Send(pUtil);

            // TCP Keep-Alive 설정
            // 클라이언트로부터 데이터가 없더라도 시스템이 5초마다 생존 확인 패킷을 보냄
            socket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);

            isAlive = true;
        }

        //public void OnDisconnect()
        //{
        //    if (!string.IsNullOrEmpty(this.id))
        //    {
        //        Console.WriteLine($"[비정상 단절 감지] 유저 {this.id}의 소켓이 끊겼습니다. 강제 로그아웃 루틴을 실행합니다.");

        //        // 정상 패킷을 못 보내고 튕겼어도 서버가 대신 스프링에 오프라인 신호를 보냄
        //        LoginHandler.ClientLogOutRequest(this.id);
        //    }
        //}

        /// <summary>
        /// 유저 접속 해제
        /// </summary>
        public void Disconnect(bool closed = false, bool stop = false)
        {
            // 중복 호출 방지: 이미 종료 프로세스가 진행 중이면 리턴
            if (!isAlive) return;
            isAlive = false;

            try
            {
                // 0. 방/로비에서 정리 (대국 중이었다면 상대 승리 처리)
                UnityChessServ.Network.Rooms.RoomManager.OnClientDisconnected(this);

                // 1. 비동기 작업 취소
                cancellationTokenSource?.Cancel();

                // 2. 다른 유저들에게 퇴장 알림 (id와 server가 유효할 때만)
                if (!string.IsNullOrEmpty(id) && server != null)
                {
                    var sendUtil = new PacketUtil(SendHandler.LeaveSceneResult);
                    sendUtil.SetString(id);
                    server.BroadcastMessage(sendUtil, this, false);

                    // 리스트 안전하게 제거
                    lock (GameUtil.playerList)
                    {
                        GameUtil.playerList.RemoveAll(target => target == this);
                    }
                }

                // 3. 클라이언트 관리 리스트에서 제거
                if (!string.IsNullOrEmpty(id))
                {
                    lock (GameUtil.clientList)
                    {
                        if (GameUtil.clientList.ContainsKey(id) && GameUtil.clientList[id] == this)
                        {
                            GameUtil.clientList.Remove(id);
                        }
                    }
                }

                // 4. 서버 내부 리스트에서 유저 제거
                server?.RemoveUser(this);

                // 5. 종료 로그 및 안내 메시지 송신
                if (!closed)
                {
                    // socket.Client가 null인지 확인 (이미 끊긴 경우 대비)
                    if (socket?.Client != null && socket.Client.Connected)
                    {
                        try
                        {
                            IPEndPoint remoteAddr = (IPEndPoint)socket.Client.RemoteEndPoint;
                            LogSystem.LogWrite($"/{remoteAddr.Address} IP의 {id} 유저가 접속을 종료했습니다.");
                        }
                        catch
                        {
                            LogSystem.LogWrite($"ID: {id} 유저가 접속을 종료했습니다. (IP 확인 불가)");
                        }

                        if (stop)
                        {
                            var pUtil = new PacketUtil(SendHandler.ClientConnected);
                            pUtil.SetBool(false);
                            Send(pUtil); // 클라이언트에게 연결 끊김 알림
                        }
                    }
                }
            }
            catch (Exception e)
            {
                LogSystem.LogWrite($"Error during disconnection (ID: {id}): {e.Message}", LogType.Error);
            }
            finally
            {
                // 6. 자원 해제 (가장 중요)
                if (!string.IsNullOrEmpty(id))
                {
                    endTime = DateTime.Now;
                    LogSystem.LogWrite($"/{userIP} {id}, {nick}은 {(endTime - startTime)} 동안 있었습니다.");
                    timeStempList.Add($"/{userIP} {id}, {nick}은 {(endTime - startTime)} 동안 있었습니다.");
                }

                try
                {
                    // 스트림과 소켓을 순서대로 닫음
                    stream?.Dispose();
                    stream?.Close();

                    if (socket != null)
                    {
                        socket.Close();
                        socket.Dispose();
                    }
                }
                catch
                {
                    // 해제 중 발생하는 에러는 무시
                }

                lock (GameUtil.playerList)
                {
                    GameUtil.playerList.Remove(this);
                }
            }
        }

        public static List<string> GetAndClearTimeStempList()
        {
            List<string> tempList = new List<string>(timeStempList);
            timeStempList.Clear();
            return tempList;
        }
    }
}
