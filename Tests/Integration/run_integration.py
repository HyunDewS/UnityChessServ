"""
통합 테스트 실행기.

1. 게임 서버를 빌드한다.
2. 임시 폴더에서 가짜 Spring(8888)과 게임 서버(8080)를 띄운다.
3. scenario.py를 실행한다. 재접속 30초 유예를 실제로 기다리는 항목이 있어 1~2분 걸린다.
4. 끝나면 두 프로세스를 정리하고, 실패하면 종료 코드 1을 돌려준다.

실행 (저장소 최상위에서):
    python Tests/Integration/run_integration.py

8080, 8888 포트를 쓰므로 실제 게임 서버와 Spring은 꺼 두고 실행한다.
"""
import argparse
import os
import shlex
import socket
import subprocess
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
PROJECT = os.path.join(REPO, "UnityChessServ", "UnityChessServ.csproj")


def wait_port(port, timeout):
    end = time.time() + timeout
    while time.time() < end:
        try:
            with socket.create_connection(("127.0.0.1", port), timeout=0.5):
                return True
        except OSError:
            time.sleep(0.3)
    return False


def port_in_use(port):
    try:
        with socket.create_connection(("127.0.0.1", port), timeout=0.3):
            return True
    except OSError:
        return False


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--server-cmd", help="서버 실행 명령을 직접 지정 (기본: dotnet run --project ...)")
    args = ap.parse_args()

    for port in (8080, 8888):
        if port_in_use(port):
            print(f"{port} 포트가 이미 사용 중입니다. 실행 중인 게임 서버나 Spring을 끄고 다시 실행하세요.")
            return 1

    env = dict(os.environ, PYTHONIOENCODING="utf-8")
    if args.server_cmd:
        server_cmd = shlex.split(args.server_cmd)
    else:
        print("게임 서버 빌드 중...")
        if subprocess.run(["dotnet", "build", PROJECT, "-v", "q", "-nologo"]).returncode != 0:
            print("빌드 실패")
            return 1
        server_cmd = ["dotnet", "run", "--no-build", "--project", PROJECT]

    work = tempfile.mkdtemp(prefix="unitychess_itest_")
    print(f"작업 폴더: {work}")
    procs = []
    try:
        spring = subprocess.Popen([sys.executable, os.path.join(HERE, "fake_spring.py")], cwd=work, env=env,
                                  stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)
        procs.append(spring)
        if not wait_port(8888, 10):
            print("가짜 Spring이 시작되지 않았습니다.")
            return 1

        # 서버는 콘솔 입력을 기다리므로 stdin을 열어 둔 채로 실행한다
        server_log = open(os.path.join(work, "server.out"), "w", encoding="utf-8")
        server = subprocess.Popen(server_cmd, cwd=work, env=env, stdin=subprocess.PIPE,
                                  stdout=server_log, stderr=subprocess.STDOUT)
        procs.append(server)
        if not wait_port(8080, 60):
            print("게임 서버가 시작되지 않았습니다. server.out을 확인하세요.")
            return 1
        # 접속 확인용으로 열었다 닫은 연결이 정리될 시간을 둔다
        time.sleep(1.0)

        print("시나리오 실행 (1~2분)...")
        result = subprocess.run([sys.executable, os.path.join(HERE, "scenario.py")], cwd=work, env=env)
        print("성공" if result.returncode == 0 else f"실패 (서버 로그: {os.path.join(work, 'server.out')})")
        return result.returncode
    finally:
        for p in procs:
            if p.poll() is None:
                p.terminate()
                try:
                    p.wait(5)
                except subprocess.TimeoutExpired:
                    p.kill()


if __name__ == "__main__":
    sys.exit(main())
