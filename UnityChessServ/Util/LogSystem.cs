using Serilog;
using Serilog.Events;
using Serilog.Sinks;
using System;
using System.Net;

namespace UnityChessServ.Util
{
    // 로그 종류
    public enum LogType
    {
        None = 0,
        Verbose = 1, // 설명
        Debug = 2, // 디버그
        Information = 3, // 정보
        Warning = 4, // 경고
        Error = 5, // 오류
        Fatal = 6 // 치명적인

    }
    public class LogSystem
    {
        // 디버그모드면 메일을 보내지 않음
        public static bool isDebugMode = GameUtil.ip == "운영서버.com" ? false : true;

        /// <summary>
        /// Log 파일 경로
        /// </summary>
        static string LogFilePath()
        {
            // 1. 현재 위치 경로
            string currentDirectoryPath = Environment.CurrentDirectory.ToString();
            // 2. Logs 디렉토리 경로
            string DirPath = System.IO.Path.Combine(currentDirectoryPath, "Logs");
            // 3. Log 파일 경로
            if (OperatingSystem.IsLinux())
            {
                return DirPath + @"/Log_.log";
            }
            else
            {
                return DirPath + @"\Log_.log";
            }
        }

        // 로거는 프로세스 전체에서 한 번만 만든다.
        // (예전에는 LogWrite 호출마다 새로 만들고 닫아서, 여러 스레드가 동시에 같은 파일을 열면
        //  파일이 잠겨 있다고 판단해 Log_날짜_001, _002 … 파일이 계속 새로 생겼다.)
        static readonly object initLock = new object();
        static bool initialized;

        static void EnsureLogger()
        {
            if (initialized) return;
            lock (initLock)
            {
                if (initialized) return;
                Log.Logger = new LoggerConfiguration()
                    .MinimumLevel.Verbose()                     // 로그 남기는 기준
                                                                // Verbose Debug Information Warning Error Fatal
                    .WriteTo.Console()                          // 콘솔 파일에도 로그 남기기
                    .WriteTo.File(
                        LogFilePath(),                          // 형식으로 로그 남김
                        rollingInterval: RollingInterval.Day,   // 하루 단위로 파일 분리
                        rollOnFileSizeLimit: true,              // 1GB를 넘을 때만 _001 … 로 분리
                        flushToDiskInterval: TimeSpan.FromSeconds(1)
                    )
                    .CreateLogger();
                // 서버 종료 시 남은 로그를 디스크에 기록
                AppDomain.CurrentDomain.ProcessExit += (s, e) => Log.CloseAndFlush();
                initialized = true;
            }
        }

        /// <summary>
        /// Log 파일에 기록
        /// </summary>
        public static void LogWrite(string log, LogType type = LogType.Information)
        {
            EnsureLogger();

            switch (type)
            {
                case LogType.Verbose:
                    Log.Verbose(log);
                    break;
                case LogType.Debug:
                    Log.Debug(log);
                    break;
                case LogType.Information:
                    Log.Information(log);
                    break;
                case LogType.Warning:
                    Log.Warning(log);
                    break;
                case LogType.Error:
                    Log.Error(log);
                    if (!isDebugMode)
                    {
                        if (!log.Contains("401"))
                        {
                            SMTPSystem.WriteToEmail("Error : " + log);
                        }
                    }
                    break;
                case LogType.Fatal:
                    Log.Fatal(log);
                    if (!isDebugMode)
                    {
                        SMTPSystem.WriteToEmail("Fatal : " + log);
                    }
                    break;
                default:
                    break;
            }
        }
    }
}
