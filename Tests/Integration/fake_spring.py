"""
테스트용 가짜 Spring API (localhost:8888).
로그인(비밀번호 "pw"만 성공), 로그아웃(JWT 필요), 대국 결과 저장과 ELO 계산(K=32), 전적 조회를 흉내 낸다.
받은 대국 결과는 현재 폴더의 games.log, 요청 기록은 spring.log에 남겨 시나리오가 확인한다.
"""
import json, math
USERS={}
GAMES=[]
def user(uid): return USERS.setdefault(uid, dict(elo=1200,w=0,l=0,d=0))
def new_ratings(w,b,score):
    e=1/(1+10**((b-w)/400)); d=int(math.floor(32*(score-e)+0.5)) if 32*(score-e)>=0 else -int(math.floor(-32*(score-e)+0.5))
    return max(100,w+d), max(100,b-d)
from http.server import BaseHTTPRequestHandler, HTTPServer
class H(BaseHTTPRequestHandler):
    def do_POST(self):
        n=int(self.headers.get('Content-Length',0)); body=json.loads(self.rfile.read(n) or b'{}')
        if self.path.endswith('/login'):
            ok = body.get('password')=='pw'
            u=user(body.get('userId',''))
            resp={"success":ok,"message":"ok" if ok else "bad","data":{"token":"tok-"+body.get('userId',''),"nickname":"닉_"+body.get('userId',''),"eloRating":u['elo'],"winCount":u['w'],"loseCount":u['l'],"drawCount":u['d']} if ok else None}
            code=200 if ok else 401
        elif self.path.endswith('/logout'):
            auth=self.headers.get('Authorization','')
            code=200 if auth.startswith('Bearer ') else 403
            resp={"success":code==200,"message":"logout"}
        elif self.path.endswith('/api/games/result'):
            auth=self.headers.get('Authorization','')
            caller=auth[len('Bearer tok-'):] if auth.startswith('Bearer tok-') else None
            wid,bid=body['whiteUserId'],body['blackUserId']
            if caller is None: code=403; resp={}
            elif caller not in (wid,bid): code=403; resp={"success":False,"message":"참가자 아님","data":None}
            else:
                W,B=user(wid),user(bid); wb,bb=W['elo'],B['elo']
                r=body['result']; score={'WHITE_WIN':1.0,'BLACK_WIN':0.0,'DRAW':0.5}[r]
                W['elo'],B['elo']=new_ratings(wb,bb,score)
                if r=='WHITE_WIN': W['w']+=1; B['l']+=1
                elif r=='BLACK_WIN': B['w']+=1; W['l']+=1
                else: W['d']+=1; B['d']+=1
                body['_elo']={wid:(wb,W['elo']),bid:(bb,B['elo'])}
                GAMES.append(body); open('games.log','a').write(json.dumps({k:v for k,v in body.items() if k!='_elo'},ensure_ascii=False)+'\n')
                pr=lambda uid,u,before: {"userId":uid,"eloBefore":before,"eloAfter":u['elo'],"eloChange":u['elo']-before,"winCount":u['w'],"loseCount":u['l'],"drawCount":u['d']}
                code=200; resp={"success":True,"message":"ok","data":{"gameId":len(GAMES),"white":pr(wid,W,wb),"black":pr(bid,B,bb)}}
        else:
            code=404; resp={}
        data=json.dumps(resp,ensure_ascii=False).encode()
        self.send_response(code); self.send_header('Content-Type','application/json'); self.send_header('Content-Length',str(len(data))); self.end_headers(); self.wfile.write(data)
    def do_GET(self):
        auth=self.headers.get('Authorization','')
        caller=auth[len('Bearer tok-'):] if auth.startswith('Bearer tok-') else None
        if caller is None or not self.path.startswith('/api/games/history'):
            code=403; resp={}
        else:
            items=[]
            for gid,g in reversed(list(enumerate(GAMES,1))):
                if caller not in (g['whiteUserId'],g['blackUserId']): continue
                amw=g['whiteUserId']==caller; opp=g['blackUserId'] if amw else g['whiteUserId']
                r=g['result']; outcome='DRAW' if r=='DRAW' else ('WIN' if (r=='WHITE_WIN')==amw else 'LOSE')
                items.append({"gameId":gid,"opponentUserId":opp,"opponentNickname":"닉_"+opp,"myColor":"WHITE" if amw else "BLACK","outcome":outcome,"endReason":g['endReason'],"eloBefore":g['_elo'][caller][0],"eloAfter":g['_elo'][caller][1],"playedAt":"2026-12-16 07:00","moves":g['moves']})
            code=200; resp={"success":True,"message":"ok","data":items[:20]}
        data=json.dumps(resp,ensure_ascii=False).encode()
        self.send_response(code); self.send_header('Content-Type','application/json'); self.send_header('Content-Length',str(len(data))); self.end_headers(); self.wfile.write(data)
    def log_message(self,*a):
        open('spring.log','a').write(self.path+' '+str(self.headers.get('Authorization'))+'\n')
HTTPServer(('127.0.0.1',8888),H).serve_forever()
