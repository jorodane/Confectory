"""Two independent game clients and a dedicated local server. No external traffic."""
from contextlib import ExitStack
from pathlib import Path
from tempfile import TemporaryDirectory
import hashlib,json,os,secrets,selectors,socket,ssl,subprocess as sp,sys,threading,time

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest() if path.exists() else "missing"

class Peer:
    def __init__(self,role,options=None,refuse=False,ttl=60):
        cmd=['dotnet',app,'--local-'+role]
        if options:
            cmd.append(str(ttl))
        env=os.environ.copy()
        if options:
            env.update(CONFECTORY_RUNTIME_CHECKPOINT_ROOT=str(root),CONFECTORY_RUNTIME_CHECKPOINT_ID=project)
        self.p=sp.Popen(cmd,stdin=sp.PIPE,stdout=sp.PIPE,stderr=sp.DEVNULL,text=True,env=env)
        stack.callback(self.kill)
        if options:
            self.send(options)
        if refuse:
            assert self.read()=='refused' and self.p.wait(timeout=10)==2
        else:
            assert self.read()==role
            if role=='host':
                initial=self.ask('status')
                assert not initial['open'] and initial['route']['port']==0 and self.ask('invite',id='never')=='refused'
                assert self.ask('open',version=initial['version'])['open']
                assert self.ask('open',version=initial['version'])=='refused'
    def kill(self):
        if self.p.poll() is None:
            self.p.kill()
        self.p.wait(timeout=10)
    def send(self,value):
        self.p.stdin.write(json.dumps(value)+'\n')
        self.p.stdin.flush()
    def read(self):
        with selectors.DefaultSelector() as sel:
            sel.register(self.p.stdout,selectors.EVENT_READ)
            assert sel.select(18),'process response timeout'
        s=self.p.stdout.readline().strip()
        assert s,'no process response'
        return json.loads(s) if s.startswith('{') else s
    def ask(self,op,**args):
        self.send(dict(op=op,**args))
        if op=='stop':
            assert self.p.wait(timeout=10)==0
            return
        return self.read()
    def join(self,who,ticket):
        return self.ask('join',id=who,endpoint=ticket)
    def move(self,value):
        return self.ask('input',input=value)

def certificate(name,ip=None):
    cert=root/(name+'.pem')
    key=root/(name+'.key')
    sp.run(['openssl','req','-x509','-newkey','ec','-pkeyopt','ec_paramgen_curve:P-256','-nodes',
            *(["-addext","subjectAltName=IP:"+ip] if ip else []),'-subj','/CN=localhost' ,'-days','2','-keyout',str(key),'-out',str(cert)],check=True,stderr=sp.DEVNULL)
    return dict(certificate=cert.read_text(),privateKey=key.read_text())

def host(slot='demo',ttl=60,refuse=False,**opts):
    cfg=dict(identity,slot=slot,contract='lab-1',expected=digest(root/('slot-'+slot+'.json')),resumeSeconds=600,storageKey=key)
    cfg.update(opts)
    return Peer('host',cfg,refuse,ttl)

def substitute(ticket,server):
    # Only transport coordinates change. Session and pin stay in the credential.
    route=server.ask('route')
    assert 'proof' not in route and 'secret' not in route
    return dict(ticket,room=route['room'],port=route['port'])

def wrong_identity(ticket):
    # A different self-signed server at the new local port must not receive a hello.
    ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.num_tickets=0
    ctx.load_cert_chain(root/'other.pem',root/'other.key')
    with socket.socket() as srv:
        srv.bind(('127.0.0.1',0))
        srv.listen(1)
        srv.settimeout(6)
        seen=[]
        def accept():
            stream,_=srv.accept()
            with stream:
                stream.settimeout(5)
                try:
                    with ctx.wrap_socket(stream,server_side=True) as tls:
                        seen.append(tls.recv(1))
                except (ssl.SSLError,ConnectionResetError,BrokenPipeError):
                    seen.append(b'')
        worker=threading.Thread(target=accept)
        worker.start()
        assert a.join('A',dict(ticket,port=srv.getsockname()[1]))=='refused'
        worker.join(8)
        assert seen==[b'']

app=str(Path(sys.argv[1]).resolve())
with ExitStack() as stack:
    root=Path(stack.enter_context(TemporaryDirectory(prefix='서버 전용 ')))
    file=root/'slot-demo.json'
    project=secrets.token_hex(32)
    key=secrets.token_hex(32)
    identity=certificate('host')
    other=certificate('other')
    h=host()
    a,b=Peer('client'),Peer('client')
    print('server and clients',h.p.pid,a.p.pid,b.p.pid)
    first=file.read_bytes()
    host(refuse=True)
    x=h.ask('invite',id='A')
    y=h.ask('invite',id='B')
    assert file.read_bytes()==first
    assert a.join('A',dict(x,pin='F'*64))=='refused'
    assert a.join('A',{k:v for k,v in x.items() if k not in ('pin','scope')})=='refused'
    wrong_identity(x)
    assert a.join('B',x)=='refused'
    r=a.join('A',x)
    assert r['kind']=='resume'
    assert b.join('A',x)=='refused' and b.join('A',r)=='refused'
    s=b.join('B',y)
    assert s['kind']=='resume'
    print('one owner, pinned TLS, substitute host (zero application bytes), wrong id, downgrade, duplicate and replay rejected')
    for i in range(4):
        assert a.move('right')['revision']==i*2+1
        assert b.move('left')['revision']==i*2+2
    before=file.read_bytes()
    assert a.move('observe')['positions']=={'A':8,'B':-8}
    assert a.move('bogus')['state']=='error' and before==file.read_bytes()
    pending=h.ask('invite',id='C')
    for value in [key,identity['privateKey'],'PRIVATE KEY','online']+[v['proof'].split('.')[-1] for v in [pending,r,s,x,y]]:
        assert value.encode() not in before
    h.ask('stop')
    assert a.move('observe')=='refused'
    a.ask('leave');b.ask('leave')
    for bad in [dict(expected='missing'),dict(storageKey=secrets.token_hex(32)),other,dict(contract='new'),dict(resumeSeconds=7)]:
        host(refuse=True,**bad)
    assert before==file.read_bytes()
    file.write_bytes(before.replace(b'revision',b'revisioN',1))
    assert file.read_bytes()!=before
    host(refuse=True)
    file.write_bytes(before)
    print('8 confirmed deltas, no plaintext credentials or live sockets stored, wrong server, contract, MAC, policy and create-over-existing refused')
    h=host()
    print('clean restart',h.p.pid)
    assert a.join('C',substitute(pending,h))=='refused'
    assert a.join('B',substitute(r,h))=='refused'
    k=host('second')
    assert a.join('A',substitute(r,k))=='refused'
    assert a.ask('join',id='A',endpoint=r,route=k.ask('route'))=='refused'
    k.ask('stop')
    r2=a.ask('join',id='A',endpoint=r,route=h.ask('route'))
    assert r2['proof']!=r['proof']
    assert a.move('observe')==dict(state='active',revision=8,position=8,positions={'A':8,'B':-8},online=1)
    assert a.ask('leave')=='left' and a.join('A',substitute(r,h))=='refused'
    r3=a.join('A',r2);assert r3['kind']=='resume'
    s2=b.ask('join',id='B',endpoint=s,route=h.ask('route'))
    assert b.move('observe')['online']==2
    assert h.ask('revoke',id='A')=='revoked' and a.move('right')=='refused'
    a.ask('leave')
    assert b.move('left')['revision']==9
    anchor=h.ask("cursor");assert anchor==digest(file)
    h.kill()
    b.ask('leave')
    current=file.read_bytes()
    file.write_bytes(before)
    host(refuse=True,expected=anchor)
    file.write_bytes(current)
    h=host(expected=anchor)
    assert h.ask('invite',id='A')=='refused'
    assert a.join('A',substitute(r3,h))=='refused'
    s3=b.join('B',substitute(s2,h));assert s3['kind']=='resume'
    assert b.move('observe')['positions']=={'A':8,'B':-10}
    rotated=file.read_bytes();cursor=h.ask("cursor");assert cursor==digest(file) and cursor!=anchor
    print('abrupt exit, restart',h.p.pid,'stale cursor, revoked identity and stale resume refused, revision 9 restored')
    file.write_bytes(before)
    assert b.move('left')=='refused'
    assert h.ask('invite',id='D')=='refused' and file.read_bytes()==before
    h.ask("stop");b.ask("leave")
    file.write_bytes(current)
    host(refuse=True,expected=cursor)
    file.write_bytes(rotated)
    h=host(expected=cursor)
    assert b.join('B',substitute(s2,h))=='refused'
    assert b.join('B',substitute(s3,h))['kind']=='resume' and b.move('observe')['revision']==9
    b.ask('leave')
    h.ask('stop')
    print('external replacement before CAS fenced server, unconfirmed result withheld, old image untouched')
    h=host('short',resumeSeconds=1,ttl=1)
    c=h.ask('invite',id='C')
    t=a.join('X',h.ask('invite',id='X'))
    assert t['kind']=='resume'
    time.sleep(1.2)
    assert b.join('C',c)=='refused'
    assert a.ask('leave')=='left'
    h.ask('stop')
    h=host('short',resumeSeconds=1)
    assert a.join('X',substitute(t,h))=='refused' and h.ask('invite',id='X')=='refused'
    h.ask('stop')
    print('invite and resume expiry, no reassignment')
    h=host('race')
    invitation=h.ask('invite',id='member')
    for who in [a,b]:
        who.send(dict(op='join',id='member',endpoint=invitation))
    replies=[a.read(),b.read()]
    assert replies.count('refused')==1
    winner=1-replies.index('refused')
    assert [a,b][winner].ask('leave')=='left'
    old=replies[winner]
    assert old['kind']=='resume'
    for who in [b,a]:
        who.send(dict(op='join',id='member',endpoint=old))
    replies=[a.read(),b.read()]
    assert replies.count('refused')==1
    winner=1-replies.index('refused')
    assert [a,b][winner].move('right')['revision']==1
    assert [a,b][winner].ask('leave')=='left'
    assert a.join('member',old)=='refused'
    print('competing invitation and resume consumers: one winner each, one committed mutation')
    h.ask('stop')
    h=host('doors')
    before=h.ask('status')
    x=h.ask('invite',id='A')
    assert a.join('A',dict(x,host='::1'))=='refused'
    rx=a.join('A',x)
    ry=b.join('B',h.ask('invite',id='B'))
    assert a.move('right')['revision']==1 and b.move('left')['revision']==2
    unused=h.ask('invite',id='C')
    assert a.ask('close',version=before['version'])=='refused'
    closed=h.ask('close',version=before['version'])
    assert not closed['open'] and closed['route']['port']==0
    assert h.ask('invite',id='C')==h.ask('renew',id='A')=='refused'
    assert h.ask('open',version=before['version'])=='refused'
    assert a.move('right')==b.move('left')=='refused'
    assert a.ask('leave')==b.ask('leave')=='left'
    with socket.socket() as probe:
        probe.settimeout(2)
        assert probe.connect_ex(('127.0.0.1',x['port']))!=0
    opened=h.ask('open',version=closed['version'])
    assert opened['open'] and h.ask('close',version=before['version'])=='refused'
    assert a.join('C',substitute(unused,h))=='refused'
    assert a.join('A',substitute(rx,h))==b.join('B',substitute(ry,h))=='refused'
    assert h.ask('invite',id='A')=='refused'
    again=h.ask('renew',id='A')
    assert a.join('A',again)['kind']=='resume' and b.join('A',again)=='refused'
    assert b.join('B',h.ask('renew',id='B'))['kind']=='resume'
    assert a.move('observe')['positions']=={'A':2,'B':-2} and b.move('right')['revision']==3
    assert not h.ask('close',version=opened['version'])['open']
    h.ask('stop')
    a.ask('leave');b.ask('leave')
    h=host('doors')
    assert a.join('A',substitute(rx,h))=='refused'
    assert a.join('A',h.ask('renew',id='A'))['kind']=='resume'
    assert a.move('observe')['positions']=={'A':2,'B':0}
    assert a.ask('leave')=='left'
    h.ask('stop')
    print('PASS closed by default, host-only close drops two sockets and stops listener, stale generations refused, explicit reinvites and restart preserve authored state')
    alt=certificate('alternate','127.0.0.2,IP:127.0.0.4')
    # Invalid binds must fail before storage creation and before listen.
    for address in ['127.0.0.1','::1','0.0.0.0','127.2','localhost','127.0.0.3','224.0.0.1']:
        host('badaddress',refuse=True,address=address,**alt)
    assert not (root/'slot-badaddress.json').exists()
    h=host('alternate',address='127.0.0.2',**alt)
    t=h.ask('invite',id='A')
    assert t['host']=='127.0.0.2' and t['proof'].startswith('tls2.127.0.0.2.')
    assert a.join('A',dict(t,host='127.0.0.1'))=='refused'
    assert a.join('A',dict(t,scope='0'*64))=='refused'
    prior=a.join('A',t)
    assert b.join('B',h.ask('invite',id='B'))['kind']=='resume'
    assert a.move('left')['revision']==1 and b.move('right')['revision']==2
    h.ask('stop');a.ask('leave');b.ask('leave')
    # Even another IP listed in this very same leaf cannot adopt the existing slot.
    before=(root/'slot-alternate.json').read_bytes()
    host('alternate',refuse=True,address='127.0.0.4',**alt)
    assert (root/'slot-alternate.json').read_bytes()==before
    print('PASS another SAN in the same certificate cannot adopt the saved host identity')
    h=host('alternate',address='127.0.0.2',**alt)
    assert a.ask('join',id='A',endpoint=prior,route=dict(h.ask('route'),host='127.0.0.1'))=='refused'
    assert a.ask('join',id='A',endpoint=prior,route=h.ask('route'))['kind']=='resume'
    assert a.move('observe')['positions']=={'A':-2,'B':2}
    assert a.ask('leave')=='left'
    assert h.ask('close',version=h.ask('status')['version'])['open']==False
    h.ask('stop')
    print('PASS TLS 127.0.0.2 two peers, IP SAN, stale route and scope refused, restart and rebind')
    # A private slot cannot be redirected to another project or another file.
    race=root/'slot-race.json'
    old_project=project
    project=secrets.token_hex(32)
    host('race',refuse=True)
    project=old_project
    linked=root/'slot-linked.json'
    linked.symlink_to(race)
    data=race.read_bytes()
    host('linked',refuse=True)
    assert data==race.read_bytes()
    print('project mismatch and slot symlink rejected')
    for peer in [a,b]:
        peer.ask('stop')
    print('clean shutdown PASS')
