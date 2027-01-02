'use strict';
// Isolated Play document. The shared surface/input code only sees this
// execution's session and the same-origin Play API, never a Home credential.
const $=id=>document.getElementById(id),outputApi='/play',selected='play';
const job={id:selected,kind:'frame',state:'running'},player={id:selected,jobs:[job],jobEpoch:0};
const editors=new Map([[selected,player]]);
let homeToken='',ended=false,socket,focused=false;
const canvas=$('run-surface'),listen=$('listen'),guide=$('guide');
async function request(path,body,signal){
  const options={signal,cache:'no-store',headers:{Authorization:'Bearer '+homeToken}};
  if(body!==undefined){
    options.method='POST';options.headers['Content-Type']='application/json';
    options.body=JSON.stringify(body);
  }
  const result=await fetch(path,options);
  if(!result.ok){
    const reason=path==='/play/run-presets'?await result.json().catch(()=>null):null;
    throw Error(reason?.error||'게임 요청 거부 '+result.status);
  }
  return result.json();
}
// One verified latest image, independent of input receipts. A new frame
// may supersede an unpainted one. Never queue a history of stale bitmaps.
let video;
function failVideo(){if(!ended)finish('게임 화면 연결이 종료됐습니다.')}
// Stop tears down two sockets. Whichever closes first owns the normal
// shutdown. Explicit protocol and verification failures keep their error UI.
function transportClosed(){
  if(ended)return;
  const active=!!homeToken;
  finish(active?'게임이 종료됐습니다.':'실행 연결이 만료됐습니다.');
  if(active)window.close();
}
function startVideo(){
  if(video)return;
  video=new WebSocket('ws://'+location.host+'/video');
  video.binaryType='arraybuffer';
  video.onopen=()=>video.send(homeToken);
  video.onclose=transportClosed;
  video.onmessage=async e=>{
    try{
      const bytes=e.data;
      if(!(bytes instanceof ArrayBuffer)||bytes.byteLength>35389440+8196)throw Error('Packet budget');
      const n=new DataView(bytes).getUint32(0,true);
      if(!n||n>8192)throw Error('Metadata budget');
      const frame=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(new Uint8Array(bytes,4,n)));
      const raw=new Uint8Array(bytes,4+n),state=runOutput;
      if(state?.video&&!document.hidden){
        await verifyDigest(raw,frame.sha256);
        if(outputCurrent(state)){
          // Native Complete already paces delivery. Submit verified pixels
          // immediately and let the compositor present on its own refresh.
          // Credit after upload keeps at most one image in this client.
          await drawRunSurface(state,frame,raw);
        }
      }
      if(!ended)video.send(new Uint8Array([1]));
    }catch{failVideo()}
  };
}
function renderProject(){
  if(ended||!job.frame||job.frame.frame==="0"&&!job.frame.video)return;
  syncRunOutput(player,job);
  if(runOutput?.video)startVideo();
  configureGameInput(player,job);
  const frame=job.frame,paused=frame.mode==='paused',busy=player.frameSending||frame.pending;
  $('play-controls').hidden=!!frame.privateTransfer||!frame.available;
  renderFrameControls(player,job);
  const ready=!!(runOutput?.surfaceCursor&&frame.connected&&!busy&&frame.mode==='running');
  listen.disabled=!(ready&&runOutput.audioAvailable);
  listen.textContent=runOutput?.context?'소리 끄기':'소리 켜기';
  if(paused)focused=false;
  if(ready&&!focused){focused=true;canvas.focus({preventScroll:true})}
  guide.textContent=player.frameCommandError?.message||(busy?'재생 상태 확인 중…':
    paused&&frame.connected?'일시 정지 · '+frame.frame+' 프레임':!ready?'게임 연결 중…':document.activeElement!==canvas?'화면을 눌러 조작하세요':
    runOutput.context&&!runOutput.audioCursor?'소리 준비 중…':'게임 실행 중');
}
function finish(message){
  if(ended)return;
  ended=true;video?.close();homeToken='';editors.clear();clearRunOutput();socket?.close();
  $('run-output-content').hidden=true;$('play-controls').hidden=true;listen.disabled=true;
  guide.textContent=message;
}
listen.onclick=async()=>{
  if(ended||listen.disabled)return;
  await $('run-audio-toggle').onclick();
  if(!ended){canvas.focus({preventScroll:true});renderProject()}
};
$('quit').onclick=()=>{finish('게임이 종료됐습니다.');window.close()};
window.addEventListener('pagehide',()=>finish('게임이 종료됐습니다.'));
window.addEventListener('DOMContentLoaded',()=>{
  let ticket=location.hash.slice(1);
  history.replaceState(null,'','/');
  if(!/^[a-f0-9]{64}$/.test(ticket)){finish('유효한 실행 요청이 없습니다.');return}
  socket=new WebSocket('ws://'+location.host+'/session');
  socket.onopen=()=>{socket.send(ticket);ticket=''};
  socket.onmessage=e=>{
    if(ended)return;
    const {frame,keys,layouts,token}=JSON.parse(e.data);
    if(homeToken&&homeToken!==token||job.frame?.epoch&&job.frame.epoch!==frame.epoch){finish('실행 세션이 변경됐습니다.');return}
    homeToken=token;job.gameKeys=keys;job.gameLayouts=layouts;
    // A periodic observation must not roll back an acknowledgement or
    // race an in-flight response. Uncertain requests are never replayed.
    if(player.frameSending||runOutput?.sending||job.frame&&(frame.inputSequence<job.frame.inputSequence||
      frame.inputAck<job.frame.inputAck||frame.ack<job.frame.ack||BigInt(frame.frame)<BigInt(job.frame.frame)))return;
    $('transfer-open').hidden=!frame.privateTransfer;
    if(!frame.privateTransfer&&$('transfer').open)$('transfer').close();
    job.frame=frame;
    if(runOutput)runOutput.awaitObservation=false;
    renderProject();
  };
  socket.onclose=transportClosed;
});


// Exchange only on explicit interaction with this Play window. No packet in
// metadata, video, game input history, URLs, persistent storage or console.
(()=>{
 const dlg=$('transfer'),field=$('transfer-input'),notice=$('transfer-message');
 let busy=false,version=0;
 const messages={offer:'5분 안에 한 번만 사용할 수 있습니다. 해당 참가자에게만 비공개로 전달하세요.',
    withdrawn:'초대를 회수했습니다.',spent:'더 이상 유효한 초대가 없습니다.',ready:'호스트가 보낸 초대장을 붙여넣으세요.',
    busy:'연결 상태를 확인하고 있습니다.',joined:'참가했습니다.',paused:'이 실행 창에서 재접속할 수 있습니다.',
    unavailable:'서버에 연결할 수 없습니다. 방이 열려 있는지 확인하세요.',invalid:'게임 초대장을 다시 복사하세요.',
    identity:'서버 인증서가 다릅니다.',address:'이 컴퓨터에서 사용할 수 없는 서버 주소입니다.',
    expired:'초대가 만료되었습니다.',scope:'초대 대상이나 방이 다릅니다.',refused:'이미 사용했거나 회수된 초대입니다. 방을 확인하세요.'};
 async function act(verb){
   if(busy||ended||!dlg.open)return;
   busy=true;const n=version,data=verb==='join'?field.value.trim():'';
   // Repeated invitations can produce the very same rejection. Retire
   // the previous result synchronously, before the next network turn.
   if(verb==='join'){
     field.value='';notice.textContent=messages.busy;
     field.readOnly=true;$('transfer-join').disabled=true;
   }
   try{
     const result=await request('/play/private-transfer',{verb,data,epoch:job.frame.epoch});
     if(n!==version||!dlg.open)return;
     const {state,host,port,fingerprint,room,participant}=result;
     $('transfer-who').textContent=room+' · '+participant+' · 이 컴퓨터 TLS'+(host?' '+host+':'+port+' · '+fingerprint:'');
     notice.textContent=messages[state]||'상태를 확인하세요.';
     const input=['ready','identity','expired','scope','refused','invalid','address','unavailable'].includes(state);
     $('transfer-field').hidden=$('transfer-join').hidden=!input;
     $('transfer-copy').hidden=$('transfer-withdraw').hidden=state!=='offer';
     $('transfer-leave').hidden=state!=='joined';
     $('transfer-resume').hidden=state!=='paused';
     if(state==='busy')setTimeout(()=>{if(n===version)void act('status')},125);
     if(verb==='copy'&&result.packet){
       await navigator.clipboard.writeText(result.packet);
       if(n===version)notice.textContent='초대장을 복사했습니다. 전달 후 클립보드를 지워 주세요.';
     }
     if(input)field.focus();
   }catch{if(n===version)notice.textContent='요청을 확인할 수 없습니다. 입력이나 클립보드 권한을 확인하세요.'}
   finally{
     if(verb==='join'){field.readOnly=false;$('transfer-join').disabled=false}
     busy=false;
   }
 }
 $('transfer-open').onclick=e=>{
   if(!e.isTrusted||busy)return;
   // A new invitation may belong to another seat. Until the current
   // status arrives, no action from the last opening is actionable.
   version++;field.value='';$('transfer-who').textContent='';
   notice.textContent=messages.busy;
   for(const id of ['field','join','copy','withdraw','leave','resume'])$('transfer-'+id).hidden=true;
   dlg.showModal();void act('status')
 };
 $('transfer-close').onclick=()=>dlg.close();
 dlg.onclose=()=>{version++;field.value='';notice.textContent=$('transfer-who').textContent='';canvas.focus()};
 for(const verb of ['copy','withdraw','join','leave','resume'])$('transfer-'+verb).onclick=e=>{if(e.isTrusted)void act(verb)};
 field.onkeydown=e=>{if(e.isTrusted&&e.key==='Enter'){e.preventDefault();void act('join')}};
})();
