"""Exercise real Linux server crashes at each file publication boundary."""
from contextlib import ExitStack,contextmanager
from pathlib import Path
from tempfile import TemporaryDirectory
import fcntl,hashlib,json,os,secrets,selectors,subprocess as sp,sys,time

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def wait(predicate):
    until=time.monotonic()+4
    while not predicate():
        assert time.monotonic()<until,'transaction barrier'
        time.sleep(.005)

@contextmanager
def blocked(folder):
    # Real FileStream.Commit lock in our temporary fixture only.
    with (folder/'.confectory'/'source-transaction.lock').open('r+b') as lock:
        fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        yield

class Process:
    def __init__(self,options=None,refuse=False,private=None,defer=False):
        env=os.environ.copy()
        role='host' if options else 'client'
        if options:
            env.update(CONFECTORY_RUNTIME_CHECKPOINT_ROOT=str(data),CONFECTORY_RUNTIME_CHECKPOINT_ID=identity)
            if private:
                env.update(CONFECTORY_SESSION_ANCHOR_ROOT=str(private))
        self.p=sp.Popen(['dotnet',app,'--local-'+role],stdin=sp.PIPE,stdout=sp.PIPE,stderr=sp.DEVNULL,text=True,env=env)
        stack.callback(self.kill)
        if options:
            self.send(options)
        if defer:return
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
        with selectors.DefaultSelector() as events:
            events.register(self.p.stdout,selectors.EVENT_READ)
            assert events.select(15),'server response timeout'
        line=self.p.stdout.readline().strip()
        assert line
        return json.loads(line) if line[0]=='{' else line
    def ask(self,op,**args):
        self.send(dict(op=op,**args))
        if op=='stop':
            assert self.p.wait(timeout=10)==0
        else:
            return self.read()
    def join(self,name,ticket):
        return self.ask('join',id=name,endpoint=ticket,route=host.ask('route'))
    def move(self,value):
        return self.ask('input',input=value)

def open_room(mode='open',refuse=False,private=None,**extra):
    options=dict(cfg,anchorMode=mode,**extra)
    return Process(options,refuse,private or anchors)

def image():
    return json.loads(slot.read_bytes())

def mark():
    return json.loads(record.read_bytes())

def checked():
    row=mark()
    assert row['active']==digest(slot)==host.ask('cursor') and row['pending']==''
    assert row['number']==image()['generation']
    return row['number']

def restore(revision):
    global host,x,y
    host=open_room()
    checked()
    x=a.join('A',x)
    y=b.join('B',y)
    assert x['kind']==y['kind']=='resume'
    assert a.move('observe')['revision']==revision
    assert b.move('observe')['online']==2
    print('restored',host.p.pid,'application revision',revision,'storage generation',checked())

def vanish():
    host.kill()
    assert a.read()=='refused'
    a.ask('leave')
    b.ask('leave')

app=str(Path(sys.argv[1]).resolve())
with ExitStack() as stack:
    tmp=Path(stack.enter_context(TemporaryDirectory(prefix='독립 전용 서버 ')))
    data=tmp/'game';anchors=tmp/'trusted'
    data.mkdir(mode=0o700);anchors.mkdir(mode=0o700)
    slot=data/'slot-test.json';record=anchors/'session-test.json'
    key=tmp/'server.key';cert=tmp/'server.pem'
    sp.run(['openssl','req','-x509','-newkey','ec','-pkeyopt','ec_paramgen_curve:P-256','-nodes',
            '-subj','/CN=localhost','-days','2','-keyout',str(key),'-out',str(cert)],check=True,stderr=sp.DEVNULL)
    identity=secrets.token_hex(32)
    cfg=dict(slot='test',contract='lab-1',storageKey=secrets.token_hex(32),anchorKey=secrets.token_hex(32),
             resumeSeconds=600,certificate=cert.read_text(),privateKey=key.read_text())
    open_room(refuse=True)
    open_room('create',True,private=data)
    open_room('create',True,anchorKey=cfg['storageKey'])
    # Interrupt the very first publication while the prior record is empty.
    (data/'.confectory').mkdir()
    (data/'.confectory'/'source-transaction.lock').touch()
    with blocked(data):
        startup=Process(dict(cfg,anchorMode='create'),private=anchors,defer=True)
        wait(lambda:record.exists() and bool(mark()['pending']))
        assert mark()['number']==0 and mark()['active']=='missing' and not slot.exists()
        startup.kill()
    open_room('create',True)
    host=open_room()
    print('interrupted explicit create recovered under authenticated pending record')
    assert checked()==1
    open_room(refuse=True)
    a,b=Process(),Process()
    print('created',host.p.pid,'clients',a.p.pid,b.p.pid)
    x=a.ask('join',id='A',endpoint=host.ask('invite',id='A'))
    y=b.ask('join',id='B',endpoint=host.ask('invite',id='B'))
    assert x['kind']==y['kind']=='resume'
    assert a.move('right')['revision']==1
    earlier=slot.read_bytes(),record.read_bytes()
    assert b.move('left')['revision']==2
    assert checked()==5
    assert set(mark())=={'version','number','active','pending','tag'}
    assert a.move('observe')['positions']==dict(A=2,B=-2) and checked()==5
    host.ask('stop')
    a.ask('leave');b.ask('leave')
    confirmed=slot.read_bytes(),record.read_bytes()
    legacy={k:v for k,v in cfg.items() if k!='anchorKey'}
    Process(dict(legacy,expected=digest(slot)),refuse=True)
    assert not any(secret.encode() in raw for raw in confirmed for secret in
                   [cfg['anchorKey'],cfg['storageKey'],'PRIVATE KEY',x['proof'],y['proof']])
    for f,old in zip((slot,record),earlier):
        good=f.read_bytes()
        for value in (old,None,good.replace(b'"version":1',b'"version":2',1)):
            if value is None:
                f.unlink()
            else:
                assert value!=good
                f.write_bytes(value)
            open_room(refuse=True)
            open_room('create',True)
            assert (f.read_bytes() if f.exists() else None)==value
            f.write_bytes(good)
    open_room(refuse=True,anchorKey=secrets.token_hex(32))
    open_room(refuse=True,expected='0'*64)
    linked=tmp/'alias';linked.symlink_to(anchors,target_is_directory=True)
    open_room(refuse=True,private=linked)
    assert confirmed==(slot.read_bytes(),record.read_bytes())
    print('prior valid image or anchor, missing or altered records, wrong key, external conflict, alias refused')
    # The outside cursor detects a paired rollback that two local files alone cannot.
    for f,value in zip((slot,record),earlier):
        f.write_bytes(value)
    open_room(refuse=True,expected=hashlib.sha256(confirmed[0]).hexdigest())
    for f,value in zip((slot,record),confirmed):
        f.write_bytes(value)
    print('paired rollback refused only with independent newer digest supplied')
    restore(2)
    last=checked()
    with blocked(data):
        a.send(dict(op='input',input='right'))
        wait(lambda:bool(mark()['pending']))
        assert mark()['active']==digest(slot)
        vanish()
    restore(2)
    assert checked()==last+2 and b.move('observe')['positions']==dict(A=2,B=-2)
    print('killed after intent before game write, old generation recovered')
    last=checked()
    with ExitStack() as leases:
        with blocked(data):
            a.send(dict(op='input',input='right'))
            wait(lambda:bool(mark()['pending']))
            leases.enter_context(blocked(anchors))
        wait(lambda:mark()['pending']==digest(slot))
        assert image()['generation']==last+1
        vanish()
    prepared=slot.read_bytes(),record.read_bytes()
    slot.write_bytes(earlier[0])
    open_room(refuse=True)
    assert record.read_bytes()==prepared[1] and slot.read_bytes()==earlier[0]
    slot.write_bytes(prepared[0])
    restore(3)
    assert checked()==last+3 and b.move('observe')['positions']==dict(A=4,B=-2)
    print('killed after game replacement before host confirmation, exactly planned generation recovered')
    good=record.read_bytes()
    old=slot.read_bytes()
    record.write_bytes(earlier[1])
    assert a.move('right')=='refused' and host.ask('invite',id='C')=='refused'
    assert old==slot.read_bytes() and record.read_bytes()==earlier[1]
    host.ask('stop');a.ask('leave');b.ask('leave')
    record.write_bytes(good)
    restore(3)
    assert host.ask('revoke',id='A')=='revoked'
    checked()
    host.kill()
    a.ask('leave');b.ask('leave')
    host=open_room()
    assert a.join('A',x)=='refused' and b.join('B',y)['kind']=='resume'
    assert b.move('left')['revision']==4
    assert b.move('observe')['positions']==dict(A=4,B=-4)
    checked()
    for peer in (a,b,host):
        peer.ask('stop')
    print('live cursor replacement fenced, revocation survived restart, two independent peers PASS')
