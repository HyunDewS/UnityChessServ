"""
테스트용 게임 클라이언트. 실제 Unity 클라이언트와 같은 바이너리 패킷 형식을 쓴다.
[전체 길이 4B][헤더 4B][필드...] · int 4B 리틀 엔디언 · bool 1B · string 길이 4B + UTF-8
"""
import socket, struct, threading, queue, time
H=dict(RoomListResult=20,CreateRoomResult=21,JoinRoomResult=22,RoomStateResult=23,LeaveRoomResult=24,GameStartResult=25,MoveResult=30,GameEndResult=31,GameSyncResult=32,LoginResult=3,ClientConnected=1,UserStatsResult=40,ClockSyncResult=33,GameResumeResult=26,DrawOfferResult=34,OpponentConnectionResult=35,GameHistoryResult=41)
HN={v:k for k,v in H.items()}
class R:
    def __init__(s,d): s.d=d; s.i=0
    def int(s): v=struct.unpack_from('<i',s.d,s.i)[0]; s.i+=4; return v
    def bool(s): v=s.d[s.i]!=0; s.i+=1; return v
    def str(s):
        n=s.int(); v=s.d[s.i:s.i+n].decode() if n>0 else ''; s.i+=max(n,0); return v
class C:
    def __init__(s,name):
        s.name=name; s.sock=socket.create_connection(('127.0.0.1',8080)); s.q=queue.Queue(); s.buf=b''
        threading.Thread(target=s._rx,daemon=True).start()
    def _rx(s):
        try:
            while True:
                d=s.sock.recv(65536)
                if not d: break
                s.buf+=d
                while len(s.buf)>=4:
                    L=struct.unpack_from('<i',s.buf,0)[0]
                    if len(s.buf)<L: break
                    pkt=s.buf[4:L]; s.buf=s.buf[L:]
                    r=R(pkt); h=r.int(); s.q.put((HN.get(h,h),r))
        except OSError: pass
    def send(s,h,*fields):
        p=struct.pack('<i',h)
        for kind,v in fields:
            if kind=='i': p+=struct.pack('<i',v)
            elif kind=='b': p+=bytes([1 if v else 0])
            elif kind=='s': e=v.encode(); p+=struct.pack('<i',len(e))+e
        s.sock.sendall(struct.pack('<i',len(p)+4)+p)
    def expect(s,name,timeout=3):
        end=time.time()+timeout
        while True:
            try: h,r=s.q.get(timeout=max(0.01,end-time.time()))
            except queue.Empty: raise AssertionError(f'{s.name}: {name} 미수신')
            if h==name: return r
            if h=='UserStatsResult' and name!='UserStatsResult':
                s.last_stats=(r.int(),r.int(),r.int(),r.int()); continue
            if h in ('RoomListResult','ClientConnected',103,9): continue  # 부수 패킷은 건너뜀
            raise AssertionError(f'{s.name}: {name} 기대, {h} 수신')
    def none(s,name,wait=0.6):
        time.sleep(wait); items=[]
        while not s.q.empty(): items.append(s.q.get()[0])
        assert name not in items, f'{s.name}: {name} 받으면 안 됨 {items}'
        return items
    def drain(s):
        time.sleep(0.3)
        while not s.q.empty(): s.q.get()
    def login(s,uid,pw='pw'):
        s.send(3,('s',uid),('s',pw)); r=s.expect('LoginResult'); ok=r.bool()
        return ok, (r.str() if ok else r.str())
    def roomlist(s):
        r=s.expect('RoomListResult'); n=r.int()
        return [dict(id=r.int(),title=r.str(),priv=r.bool(),host=r.str(),count=r.int(),playing=r.bool(),base=r.int(),inc=r.int()) for _ in range(n)]
    def roomstate(s):
        r=s.expect('RoomStateResult'); d=dict(id=r.int(),title=r.str(),priv=r.bool(),playing=r.bool(),base=r.int(),inc=r.int()); n=r.int()
        d['players']=[dict(nick=r.str(),elo=r.int(),host=r.bool(),ready=r.bool(),me=r.bool()) for _ in range(n)]; return d
    def result(s,name): r=s.expect(name); return r.bool(), r.str()
    def gamestart(s):
        r=s.expect('GameStartResult'); return dict(color=r.int(),white=r.str(),welo=r.int(),black=r.str(),belo=r.int(),base=r.int(),inc=r.int())
    def move(s,uci,promo=0):
        f=lambda c: (ord(c[0])-97, int(c[1])-1)
        a=f(uci[:2]); b=f(uci[2:4]); s.send(30,('i',a[0]),('i',a[1]),('i',b[0]),('i',b[1]),('i',promo))
    def gotmove(s):
        r=s.expect('MoveResult'); v=[r.int() for _ in range(5)]
        return f"{chr(97+v[0])}{v[1]+1}{chr(97+v[2])}{v[3]+1}"
    def gameend(s, full=False):
        r=s.expect('GameEndResult'); v=(r.int(),r.int(),r.int()); x=(r.bool(),r.int(),r.int())
        return (v,x) if full else v
    def stats(s):
        if getattr(s,'last_stats',None): v=s.last_stats; s.last_stats=None; return v
        r=s.expect('UserStatsResult'); return (r.int(),r.int(),r.int(),r.int())

    def clock(s, timeout=3):
        r=s.expect('ClockSyncResult', timeout); return (r.int(), r.int(), r.int())

    def draw(s):
        return s.expect('DrawOfferResult').int()
    def opp_conn(s):
        r=s.expect('OpponentConnectionResult'); return (r.bool(), r.int())
    def resume(s):
        r=s.expect('GameResumeResult'); d=dict(color=r.int(),white=r.str(),welo=r.int(),black=r.str(),belo=r.int(),base=r.int(),inc=r.int()); n=r.int()
        d['moves']=[f"{chr(97+a)}{b+1}{chr(97+c_)}{d_+1}" for a,b,c_,d_,_ in [[r.int() for _ in range(5)] for _ in range(n)]]; return d
    def history(s):
        r=s.expect('GameHistoryResult'); ok=r.bool(); n=r.int()
        return ok,[dict(id=r.int(),opp=r.str(),color=r.int(),outcome=r.int(),reason=r.str(),before=r.int(),after=r.int(),at=r.str(),moves=r.str()) for _ in range(n)]
    def kill(s):
        import socket as _s
        try: s.sock.shutdown(_s.SHUT_RDWR)
        except OSError: pass
        s.sock.close()
