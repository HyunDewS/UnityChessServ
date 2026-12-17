"""
UnityChessServ 통합 시나리오 테스트.

실제 게임 서버에 테스트 클라이언트 여러 개로 접속해 로비, 방, 대국, 시계, 무승부, 재접속, 전적까지
순서대로 확인한다. Spring API 대신 fake_spring.py를 쓴다.
직접 실행하지 말고 run_integration.py로 실행한다 (서버와 가짜 Spring을 함께 띄우고 정리함).
"""
import json, sys, time
from client import C
passed=0
def ok(cond,msg):
    global passed
    assert cond, msg; passed+=1; print('OK ',msg)
A=C('A'); B=C('B'); A.expect('ClientConnected'); B.expect('ClientConnected')
ok(A.login('alice')[0] and B.login('bob')[0], '두 명 로그인')
A.send(20); ok(A.roomlist()==[], 'A 로비 입장, 빈 목록'); B.send(20); ok(B.roomlist()==[], 'B 로비 입장')
A.send(21,('s','  '),('b',False),('s','')); ok(A.result('CreateRoomResult')==(False,'방 제목을 입력하세요.'), '빈 제목 거부')
A.send(21,('s','테스트방'),('b',True),('s','1234')); ok(A.result('CreateRoomResult')[0], '비공개 방 생성')
st=A.roomstate(); ok(st['title']=='테스트방' and st['priv'] and len(st['players'])==1 and st['players'][0]['host'] and st['players'][0]['me'], f'A 대기실 상태 {st}')
lst=B.roomlist(); ok(len(lst)==1 and lst[0]['priv'] and lst[0]['count']==1 and lst[0]['host']=='닉_alice', f'B에게 방 목록 자동 갱신 {lst}')
rid=lst[0]['id']
B.send(22,('i',rid),('s','0000')); ok(B.result('JoinRoomResult')==(False,'비밀번호가 맞지 않습니다.'), '틀린 비밀번호 거부')
B.send(22,('i',rid),('s','1234')); ok(B.result('JoinRoomResult')[0], '맞는 비밀번호로 입장')
sa=A.roomstate(); sb=B.roomstate()
ok(len(sa['players'])==2 and [p['me'] for p in sa['players']]==[True,False] and [p['me'] for p in sb['players']]==[False,True], '양쪽 대기실 상태, 나 자신 표시')
A.send(25); A.none('GameStartResult'); B.none('GameStartResult'); ok(True,'게스트 준비 전 시작 무시')
B.send(24,('b',True)); sa=A.roomstate(); B.roomstate(); ok(sa['players'][1]['ready'], '게스트 준비 → 호스트에게 표시')
B.send(25); B.none('GameStartResult'); ok(True,'게스트의 시작 요청 무시')
def start():
    A.send(25); ga=A.gamestart(); gb=B.gamestart()
    assert {ga['color'],gb['color']}=={1,2}
    W,Bk=(A,B) if ga['color']==1 else (B,A)
    return W,Bk,ga
W,K,ga=start(); ok(True, f"대국 시작, 색 배정 백={ga['white']} 흑={ga['black']}")
W.move('e2e4'); ok(K.gotmove()=='e2e4','백 e4 → 흑에게 전달')
W.move('d2d4'); r=W.expect('GameSyncResult'); ok(r.int()==1, '차례 아닌 수 거부 → 기보 1수로 재동기화')
K.move('e7e4'); r=K.expect('GameSyncResult'); ok(r.int()==1, '불법수 거부 → 재동기화')
for mw,mb in [(None,'e7e5'),('f1c4','b8c6'),('d1h5','g8f6')]:
    if mw: W.move(mw); assert W is not None and K.gotmove()==mw
    K.move(mb); assert W.gotmove()==mb
W.move('h5f7'); ok(K.gotmove()=='h5f7','Qxf7# 전달')
ea,xa=W.gameend(True); eb,xb=K.gameend(True); ok(ea==eb==(2,1,0), f'체크메이트 종료 (state 2, 백 승, 규칙) {ea}')
ok(xa==(True,1200,1216) and xb==(True,1200,1184), f'GameEnd에 ELO 변동 포함 백{xa} 흑{xb}')
ok(W.stats()==(1216,1,0,0) and K.stats()==(1184,0,1,0), '전적 패킷: 백 1승 1216 / 흑 1패 1184')
sa=A.roomstate(); sb=B.roomstate(); ok(not sa['playing'] and not sa['players'][1]['ready'], '대기실 복귀, 준비 해제')
elo={p['nick']:p['elo'] for p in sa['players']}; ok(sorted(elo.values())==[1184,1216], f'대기실 카드에 바뀐 ELO 반영 {elo}')
g=json.loads(open('games.log').read().splitlines()[0]); ok(g['endReason']=='CHECKMATE' and g['moves']=='e4 e5 Bc4 Nc6 Qh5 Nf6 Qxf7#', f'Spring에 사유/기보 전달 {g}')
B.send(24,('b',True)); A.roomstate(); B.roomstate()
W,K,_=start(); W.send(31); e1=W.gameend(); e2=K.gameend(); ok(e1==e2==(8,2,1), f'백 기권 → 흑 승 {e1}')
W.stats(); K.stats(); A.roomstate(); B.roomstate()
g=json.loads(open('games.log').read().splitlines()[1]); ok(g['result']=='BLACK_WIN' and g['endReason']=='RESIGN' and g['moves']=='', f'기권 기록 {g["result"]} {g["endReason"]}')
B.send(24,('b',True)); A.roomstate(); B.roomstate()
W,K,_=start(); W.move('e2e4'); K.gotmove()
import socket as _s; B.sock.shutdown(_s.SHUT_RDWR); B.sock.close(); time.sleep(0.5)
ok(A.opp_conn()==(False,30), '대국 중 게스트 끊김 → 30초 재접속 대기')
r=A.expect('GameEndResult', 35); e=(r.int(),r.int(),r.int()); x=(r.bool(),r.int(),r.int()); exp_winner=1 if W is A else 2
ok(e==(8,exp_winner,2) and x[0], f'30초 뒤 호스트 승 (사유 2), DB 반영 {e} {x}')
A.stats(); g=json.loads(open('games.log').read().splitlines()[2]); ok(g['endReason']=='OPPONENT_LEFT', '끊김 기록 OPPONENT_LEFT (끊긴 쪽 대신 접속 중인 호스트 토큰 사용)')
sa=A.roomstate(); ok(len(sa['players'])==1 and sa['players'][0]['host'], '방에 호스트만 남음')
B=C('B2'); B.expect('ClientConnected'); ok(B.login('bob')[0], 'bob 재접속 (끊김 후 중복 로그인 아님)')
B.send(20); lst=B.roomlist(); ok(len(lst)==1 and lst[0]['count']==1 and not lst[0]['playing'] and lst[0]['base']==0, f'목록에 1/2 대기 방 (무제한) {lst}')
B.send(22,('i',rid),('s','1234')); B.result('JoinRoomResult'); A.roomstate(); B.roomstate()
A.send(23); ok(A.expect('LeaveRoomResult').bool(), '호스트 나가기')
lstA=A.roomlist(); ok(len(lstA)==1 and lstA[0]['host']=='닉_bob', f'나간 호스트는 로비로, 목록에 bob이 호스트 {lstA}')
sb=B.roomstate(); ok(len(sb['players'])==1 and sb['players'][0]['host'] and sb['players'][0]['me'], '게스트가 호스트로 승계')
B.send(21,('s','x'),('b',False),('s','')); ok(B.result('CreateRoomResult')==(False,'이미 방에 들어가 있습니다.'),'방 안에서 방 만들기 거부')
B.send(23); B.expect('LeaveRoomResult'); ok(B.roomlist()==[], '마지막 사람이 나가면 방 삭제')
ok(A.roomlist()==[], '로비의 A에게도 삭제 반영')
A.send(21,('s','공개방'),('b',False),('s','')); A.result('CreateRoomResult'); A.roomstate(); B.roomlist()
B.send(22,('i',rid+1),('s','아무거나')); ok(B.result('JoinRoomResult')[0], '공개방은 비밀번호 무시')
A.roomstate(); B.roomstate(); B.send(24,('b',True)); A.roomstate(); B.roomstate()
W,K,_=start(); W.send(23); ok(W.expect('LeaveRoomResult').bool(), '대국 중 나가기')
e=K.gameend(); ok(e[0]==8 and e[2]==2 and e[1]==2, f'백이 나감 → 흑 승 {e}')
st=W.stats(); ok(st[2]>=1, f'나간 사람에게는 결과 팝업 없이 전적만 전달 {st}')
K.drain(); K.send(103); time.sleep(1.0)
log=open('spring.log').read(); ok('/api/users/logout Bearer tok-' in log, '로그아웃 요청에 JWT 헤더 포함')

# ===== 체스 시계 =====
X=C('X'); Y=C('Y'); X.expect('ClientConnected'); Y.expect('ClientConnected'); X.login('carol'); Y.login('dave')
X.send(20); X.roomlist(); Y.send(20); Y.roomlist()
X.send(21,('s','시계방'),('b',False),('s',''),('i',2),('i',1)); X.result('CreateRoomResult'); st=X.roomstate()
ok(st['base']==2 and st['inc']==1, f'시간 설정 방 생성 (2초+1초) {st["base"]}+{st["inc"]}')
lst=Y.roomlist(); room=[r for r in lst if r['title']=='시계방'][0]; ok(room['base']==2 and room['inc']==1, '방 목록에 시간 표시')
Y.send(22,('i',room['id']),('s','')); Y.result('JoinRoomResult'); X.roomstate(); Y.roomstate()
Y.send(24,('b',True)); X.roomstate(); Y.roomstate()
X.send(25); gx=X.gamestart(); gy=Y.gamestart(); ok(gx['base']==2 and gx['inc']==1, 'GameStart에 시간 설정 포함')
cx=X.clock(); cy=Y.clock(); ok(cx==cy==(2000,2000,0), f'시작 시 시계 정지 상태 {cx}')
WW,BB=(X,Y) if gx['color']==1 else (Y,X)
time.sleep(0.8); WW.move('e2e4'); BB.gotmove()
c1=WW.clock(); BB.clock(); ok(c1[0]==2000 and c1[1]>=1950 and c1[2]==2, f'백 첫 수는 시간 차감 없음, 이제 흑 시계 동작 {c1}')
time.sleep(0.5); BB.move('e7e5'); WW.gotmove()
c2=BB.clock(); WW.clock(); ok(2350<=c2[1]<=2550 and c2[0]==2000 and c2[2]==1, f'흑 0.5초 사용 + 증가 1초 → 약 2500ms, 백 시계 동작 {c2}')
t0=time.time()
cfin=WW.clock(4); e,x=WW.gameend(True); BB.clock(); e2=BB.gameend()
ok(cfin[0]==0 and cfin[2]==0, f'백 시간 0으로 정지 {cfin}')
ok(e==e2==(9,2,0) and 1.6<=time.time()-t0<=2.8, f'백 시간 초과 → 흑 승 (TimeForfeit) {e} {time.time()-t0:.2f}s')
g=json.loads(open('games.log').read().splitlines()[-1]); ok(g['endReason']=='TIMEOUT' and g['result']=='BLACK_WIN', f'Spring에 TIMEOUT 기록 {g["endReason"]}')
s1=X.roomstate(); ok(not s1['playing'], '시간패 후 대기실 복귀')
# 늦게 도착한 수는 시간패로 처리 (서버 타이머보다 먼저 도착하는 경우는 드물지만 방어 코드 확인)

# ===== 무승부 제안 =====
P=C('P'); Q=C('Q'); P.expect('ClientConnected'); Q.expect('ClientConnected'); P.login('erin'); Q.login('frank')
P.send(20); P.roomlist(); Q.send(20); Q.roomlist()
P.send(21,('s','무승부방'),('b',False),('s',''),('i',0),('i',0)); P.result('CreateRoomResult'); P.roomstate()
rid2=[r for r in Q.roomlist() if r['title']=='무승부방'][0]['id']
Q.send(22,('i',rid2),('s','')); Q.result('JoinRoomResult'); P.roomstate(); Q.roomstate(); Q.send(24,('b',True)); P.roomstate(); Q.roomstate()
def start2():
    P.send(25); gp=P.gamestart(); gq=Q.gamestart()
    return ((P,Q) if gp['color']==1 else (Q,P))
W2,B2=start2()
W2.send(32); ok(W2.draw()==2 and B2.draw()==0, '무승부 제안 → 제안자에게 전달됨, 상대에게 제안 도착')
B2.send(33,('b',False)); ok(W2.draw()==1, '거절 → 제안자에게 거절 알림')
W2.send(32); W2.none('DrawOfferResult'); B2.none('DrawOfferResult'); ok(True,'거절 직후 다시 제안 불가 (한 수 더 둬야 함)')
W2.move('e2e4'); B2.gotmove(); W2.send(32); ok(W2.draw()==2 and B2.draw()==0, '한 수 둔 뒤 다시 제안 가능')
B2.move('e7e5'); W2.gotmove(); ok(W2.draw()==1, '제안 받은 쪽이 그냥 수를 두면 거절 처리')
B2.send(32); W2.draw(); B2.draw(); W2.send(33,('b',True))
e1=W2.gameend(); e2=B2.gameend(); ok(e1==e2==(7,0,0), f'수락 → 합의 무승부 {e1}')
g=json.loads(open('games.log').read().splitlines()[-1]); ok(g['result']=='DRAW' and g['endReason']=='AGREEMENT', f'Spring에 AGREEMENT 무승부 기록')
W2.stats(); B2.stats(); P.roomstate(); Q.roomstate()

# ===== 재접속 =====
Q.send(24,('b',True)); P.roomstate(); Q.roomstate()
W2,B2=start2(); W2.move('e2e4'); B2.gotmove()
black_id='frank' if B2 is Q else 'erin'; white_id='erin' if black_id=='frank' else 'frank'
B2.kill(); oc=W2.opp_conn(); ok(oc==(False,30), f'대국 중 끊김 → 상대에게 30초 대기 안내 {oc}')
W2.none('GameEndResult', 1.0); ok(True, '끊김 직후 바로 패배 처리하지 않음')
B3=C('B3'); B3.expect('ClientConnected'); ok(B3.login(black_id)[0], '끊긴 쪽 재로그인')
rs=B3.resume(); ok(rs['color']==2 and rs['moves']==['e2e4'], f'대국 복귀 패킷 (흑, 기보 1수) {rs["color"]} {rs["moves"]}')
B3.roomstate(); ok(W2.opp_conn()==(True,0), '상대에게 재접속 알림')
B3.move('e7e5'); ok(W2.gotmove()=='e7e5', '복귀 후 이어서 수 두기')

# ===== 같은 계정 새 로그인이 이전 접속 대체 =====
W3=C('W3'); W3.expect('ClientConnected'); ok(W3.login(white_id)[0], '같은 계정으로 새 로그인 허용')
r=W2.expect('ClientConnected'); ok(r.bool()==False, '이전 접속에 연결 종료(다른 곳에서 로그인) 알림')
rs=W3.resume(); ok(rs['color']==1 and rs['moves']==['e2e4','e7e5'], f'새 접속으로 대국 이어받음 {rs["moves"]}')
W3.roomstate(); ok(B3.opp_conn()==(False,30) and B3.opp_conn()==(True,0), '상대는 잠깐 끊김 → 복귀 알림을 받음')
W3.move('g1f3'); ok(B3.gotmove()=='g1f3', '새 접속으로 수 두기')

# ===== 재접속 유예 만료 =====
B3.kill(); W3.opp_conn(); t0=time.time()
r=W3.expect('GameEndResult', 35); e=(r.int(),r.int(),r.int())
ok(e==(8,1,2) and 29<=time.time()-t0<=33, f'30초 안에 안 돌아오면 패배 (사유: 나감) {e} {time.time()-t0:.1f}s')
W3.stats(); st=W3.roomstate(); ok(len(st['players'])==1 and st['players'][0]['me'], '끊긴 사람은 방에서 정리됨')
g=json.loads(open('games.log').read().splitlines()[-1]); ok(g['endReason']=='OPPONENT_LEFT' and g['moves']=='e4 e5 Nf3', f'Spring 기록 {g["endReason"]} {g["moves"]}')

# ===== 전적 조회 =====
W3.send(40,('i',10)); okh,items=W3.history()
ok(okh and len(items)==2 and items[0]['outcome']==0 and items[0]['reason']=='OPPONENT_LEFT' and items[0]['moves']=='e4 e5 Nf3', f'전적 조회 (최신순) {[(i["outcome"],i["reason"]) for i in items]}')
ok(items[1]['outcome']==2 and items[1]['reason']=='AGREEMENT' and items[0]['opp'].startswith('닉_'), '무승부 기록과 상대 닉네임')
print(f'\n{passed} checks passed')
