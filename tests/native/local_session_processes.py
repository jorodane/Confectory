import os,subprocess as sp,json,time,selectors,contextlib,sys
from pathlib import Path
from contextlib import ExitStack
with ExitStack() as pool:
 class Peer:
  def __init__(self,role,*args):
   self.p=sp.Popen(['dotnet',sys.argv[1],'--local-'+role,*args],stdin=sp.PIPE,stdout=sp.PIPE,stderr=sp.DEVNULL,text=True)
   pool.callback(self.finish)
   assert self.read()==role
   if role=='host':
    initial=self.ask('status')
    assert not initial['open'] and initial['route']['port']==0 and self.ask('invite',id='never')=='refused'
    assert self.ask('open',version=initial['version'])['open']
  def finish(self):
   if self.p.poll() is None:self.p.kill();self.p.wait()
  def read(self):
   with selectors.DefaultSelector() as x:
    x.register(self.p.stdout,selectors.EVENT_READ)
    if not x.select(20):raise Exception('response timeout')
   s=self.p.stdout.readline().strip()
   if not s:raise Exception('no response')
   return json.loads(s) if s[0]=='{' else s
  def ask(self,op,**kw):
   self.p.stdin.write(json.dumps(dict(op=op,**kw))+'\n');self.p.stdin.flush()
   if op=='stop':
    assert self.p.wait(timeout=10)==0
    return
   return self.read()
  def join(self,id,endpoint):
   return self.ask('join',id=id,endpoint=endpoint)
  def apply(self,value):
   return self.ask('input',input=value)
 h=Peer('host');a=Peer('client');b=Peer('client')
 print('three independent managed processes',h.p.pid,a.p.pid,b.p.pid)
 issue=lambda id:h.ask('invite',id=id)
 x=issue('A');y=issue('B')
 assert x['host']=='127.0.0.1' and x['kind']=='invite' and 'secret' not in x
 assert issue('A')=='refused'
 assert b.join('B',x)=='refused'
 r=a.join('A',x)
 assert r['kind']=='resume'
 assert b.join('A',x)=='refused' and b.join('A',r)=='refused' and b.join('B',r)=='refused'
 assert b.join('A',dict(r,kind='attach'))=='refused'
 s=b.join('B',y)
 assert s['kind']=='resume'
 print('duplicate invite, wrong identity, replay, active resume, operation substitution refused')
 for i in range(8):
  left=a.apply('right');right=b.apply('left')
  assert left['changed']=='A' and right['changed']=='B' and left['revision']==2*i+1 and right['revision']==2*i+2
  assert 'positions' not in left and 'positions' not in right and left['position']==2*(i+1) and right['position']==-2*(i+1)
 assert a.apply('observe')['positions']=={'A':16,'B':-16}
 print('16 ordered deltas, authoritative position snapshot A=16 B=-16')
 first=a.p.pid
 a.p.kill();a.p.wait()
 for _ in range(60):
  if b.apply('observe')['online']==1:break
  time.sleep(.05)
 else:raise AssertionError('EOF not observed')
 a=Peer('client');assert a.p.pid!=first
 assert a.join('A',x)=='refused' and a.join('B',r)=='refused'
 r2=a.join('A',r)
 assert r2['proof']!=r['proof'] and a.apply('observe')['position']==16
 assert a.ask('leave')=='left' and a.join('A',r)=='refused'
 r3=a.join('A',r2)
 assert a.apply('left')['revision']==17 and b.apply('observe')['positions']=={'A':14,'B':-16}
 print('client crash, fresh process',a.p.pid,'reconnect and rotation, stale generation refused')
 assert h.ask('revoke',id='A')=='revoked'
 assert issue('A')=='refused'
 assert a.apply('right')=='refused'
 assert a.ask('leave')=='left' and a.join('A',r3)=='refused'
 assert b.apply('observe')['positions']['A']==14
 z=issue('C');assert h.ask('revoke',id='C')=='revoked' and a.join('C',z)=='refused'
 print('active participant and pending invitation revoked, independent peer unaffected')
 h.ask('stop')
 assert b.apply('right')=='refused'
 assert b.ask('leave')=='left'
 h=Peer('host','1');expired=h.ask('invite',id='B')
 time.sleep(1.1);assert b.join('B',expired)=='refused'
 print('expired one-second ticket refused')
 fresh=h.ask('invite',id='B')
 assert b.join('B',dict(s,room=fresh['room'],port=fresh['port']))=='refused'
 assert b.join('B',fresh)['kind']=='resume'
 assert b.apply('observe')['position']==0
 for p in (a,b,h):p.ask('stop')
 print('host exit with live socket, previous proof rejected in another room, clean exit')
