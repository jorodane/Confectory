// Only the current visible, approved native execution owns these transient
// output projections. No image/audio bytes or playback state are persisted.
let runOutput=null,stoppingOutput=null;
function clearRunOutput(){
  const old=runOutput;runOutput=null;
  if(old){old.abort.abort();clearTimeout(old.timer);clearTimeout(old.audioTimer);stopRunAudio(old)}
  const canvas=$('run-surface');canvas.width=0;canvas.height=0;canvas.hidden=true;
  $('run-surface-status').textContent='';$('run-audio-status').textContent='';
  $('run-size-controls').hidden=true;$('run-size-status').textContent='';
  $('run-audio-toggle').disabled=true;$('run-audio-toggle').textContent='Audio Off';
}
function stopQueue(state){
  for(const source of state.sources){try{source.stop()}catch{}source.disconnect()}
  state.sources.clear();state.next=0;
}
function stopRunAudio(state){
  state.audioGeneration++;stopQueue(state);
  const context=state.context;state.context=null;state.audioCursor='';
  if(context)context.close().catch(()=>{});
}
function syncRunOutput(editor,job){
  const outputHidden=!!editor.outputHidden;
  $('run-output-content').hidden=outputHidden;$('run-output-toggle').textContent=outputHidden?'Show output':'Hide output';
  const active=job?.kind==='frame'&&job.state==='running'&&job.id!==stoppingOutput&&job.frame?.connected&&!document.hidden&&!outputHidden;
  if(!active){if(runOutput)clearRunOutput();return}
  const key=editor.id+':'+job.id+':'+job.frame.epoch;
  if(runOutput?.key===key)return;
  clearRunOutput();
  const state=runOutput={key,job:job.id,epoch:job.frame.epoch,abort:new AbortController(),timer:null,
    surfaceCursor:'',audioCursor:'',audioGeneration:0,context:null,sources:new Set(),next:0,
    samplesScheduled:0,chunksScheduled:0,audioAvailable:false,lastSurface:0,audioProbe:0,surfaceProbe:0,resize:null,resizeSending:false,resizeBasis:null,displayedParts:0};
  pollRunOutput(state);pollRunAudio(state);
}
function outputCurrent(state){return runOutput===state&&!state.abort.signal.aborted}
async function outputPacket(state,kind,cursor){
  const query=new URLSearchParams({job:state.job,epoch:state.epoch,cursor});
  const response=await fetch('/home/'+kind+'?'+query,{headers:{Authorization:'Bearer '+homeToken},cache:'no-store',signal:state.abort.signal});
  if(!response.ok)throw Error('Output unavailable '+response.status);
  return response.json();
}
function decodeBytes(encoded,length){
  if(typeof encoded!=='string'||encoded.length!==Math.ceil(length*8/6)||!/^[A-Za-z0-9_-]+$/.test(encoded))throw Error('Output encoding');
  const raw=atob(encoded.replaceAll('-','+').replaceAll('_','/')+'='.repeat((4-encoded.length%4)%4));
  if(raw.length!==length||btoa(raw).replace(/=+$/,'').replaceAll('+','-').replaceAll('/','_')!==encoded)throw Error('Output length');
  const data=new Uint8Array(length);for(let i=0;i<length;i++)data[i]=raw.charCodeAt(i);return data;
}
async function verifyDigest(data,sha){
  if(!/^[a-f0-9]{64}$/.test(sha))throw Error('Output digest shape');
  const hash=new Uint8Array(await crypto.subtle.digest('SHA-256',data));
  if(Array.from(hash,x=>x.toString(16).padStart(2,'0')).join('')!==sha)throw Error('Output digest');
}
async function verifiedBytes(encoded,length,sha){
  const data=decodeBytes(encoded,length);await verifyDigest(data,sha);return data;
}
function renderRunSize(state,packet){
  const resize=packet.resize;
  state.resize=resize?{...resize,publisher:packet.runtime}:null;
  $('run-size-controls').hidden=!resize;
  if(!resize)return;
  const basis=packet.runtime+':'+resize.sequence;
  if(state.resizeBasis!==basis){
    state.resizeBasis=basis;
    $('run-width').value=String(Math.max(240,resize.width));$('run-height').value=String(Math.max(240,resize.height));
  }
  $('run-width').max=$('run-height').max=resize.max;
  $('run-resize').disabled=state.resizeSending||resize.ack!==resize.sequence||resize.sequence>=64;
  $('run-size-status').textContent='Max '+resize.max+' / '+(resize.maxPixels??262144)+' pixels · ack '+resize.ack+'/'+resize.sequence+
    (resize.ack!==resize.sequence?' · waiting for actual Present':'');
}
function clearSurface(state,reason){
  state.surfaceCursor='';state.resize=null;state.resizeBasis=null;state.displayedParts=0;
  const canvas=$('run-surface');canvas.width=0;canvas.height=0;canvas.hidden=true;
  $('run-size-controls').hidden=true;$('run-surface-status').textContent=reason;
}
async function drawRunSurface(state,packet){
  if(!outputCurrent(state))return;
  const canvas=$('run-surface'),label=$('run-surface-status');
  if(!packet.available){
    if(packet.reason==='busy'&&performance.now()-state.lastSurface<750)return;
    state.surfaceProbe=performance.now()+500;clearSurface(state,packet.reason);return;
  }
  const max=packet.resize?.max??640,pixels=packet.resize?.maxPixels??262144;
  if(![[512,262144],[640,262144],[1280,921600],[1920,2073600],[2560,3686400],[4096,8847360],[8192,8847360]].some(p=>p[0]===max&&p[1]===pixels)||
     !Number.isInteger(packet.width)||!Number.isInteger(packet.height)||packet.width<1||packet.height<1||packet.width>max||packet.height>max||
     packet.width*packet.height>pixels||packet.format!=='rgba8')throw Error('Surface shape');
  if(!packet.unchanged){
    const total=packet.width*packet.height*4;let bytes;
    if(packet.encoding==='base64url-parts-v1'){
      const size=786432,parts=Math.ceil(total/size);
      if(total<=1048576||parts>45||packet.parts!==parts||packet.part!==0||!/^[a-f0-9]{32}$/.test(packet.transfer))throw Error('Surface multipart shape');
      bytes=new Uint8Array(total);
      const metadata=p=>{const {pixels,part,...rest}=p;return JSON.stringify(rest)};
      const expected=metadata(packet);
      for(let part=0;part<parts;part++){
        if(!outputCurrent(state))return;
        let piece=packet;
        if(part>0){
          // A concurrent frame status observation may briefly own the pipe lock.
          // Retry only a read of the same verified transfer, never a command.
          for(let retry=0;retry<8;retry++){
            piece=await outputPacket(state,'surface','slice:'+packet.transfer+':'+part);
            if(piece.reason!=='busy')break;
            await new Promise(resolve=>setTimeout(resolve,15));
            if(!outputCurrent(state))return;
          }
        }
        if(piece.part!==part||metadata(piece)!==expected)throw Error('Mixed surface transfer');
        const offset=part*size;bytes.set(decodeBytes(piece.pixels,Math.min(size,total-offset)),offset);
      }
      await verifyDigest(bytes,packet.sha256);
      state.displayedParts=parts;
    }else{
      if(packet.encoding!=='base64url'||total>1048576)throw Error('Surface packet shape');
      bytes=await verifiedBytes(packet.pixels,total,packet.sha256);state.displayedParts=1;
    }
    if(!outputCurrent(state))return;
    if(canvas.width!==packet.width||canvas.height!==packet.height){canvas.width=packet.width;canvas.height=packet.height}
    canvas.getContext('2d').putImageData(new ImageData(new Uint8ClampedArray(bytes.buffer,bytes.byteOffset,bytes.byteLength),packet.width,packet.height),0,0);
    canvas.hidden=false;
  }else if(state.surfaceCursor!==packet.cursor||canvas.hidden||packet.encoding!=='base64url')throw Error('Unknown unchanged output');
  state.surfaceCursor=packet.cursor;state.lastSurface=performance.now();
  const rate=packet.renderRate;
  label.textContent=packet.width+' × '+packet.height+' · '+packet.revision+
    (rate?.ready?' · '+(Number(rate.frames)*1000/rate.windowMs).toFixed(1)+' Present/s':'');
  renderRunSize(state,packet);
}
$('run-resize').onclick=async()=>{
  const state=runOutput,observed=state?.resize;
  if(!observed||state.resizeSending||observed.ack!==observed.sequence||observed.sequence>=64)return;
  const width=Number($('run-width').value),height=Number($('run-height').value);
  if(!Number.isInteger(width)||!Number.isInteger(height)||width<240||height<240||width>observed.max||height>observed.max||width*height>(observed.maxPixels??262144)){
    $('run-size-status').textContent='Size exceeds the observed profile';return;
  }
  state.resizeSending=true;$('run-resize').disabled=true;
  try{
    const command=crypto.randomUUID().replaceAll('-','');
    const result=await request('/home/surface/resize',{job:state.job,epoch:state.epoch,publisher:observed.publisher,command,sequence:observed.sequence,width,height});
    if(!outputCurrent(state))return;
    if(!result.accepted||result.command!==command||result.sequence!==observed.sequence+1)throw Error('Size acceptance differs');
    $('run-size-status').textContent='Request accepted · waiting for actual Present';
  }catch(error){if(outputCurrent(state))$('run-size-status').textContent=error.message}
  finally{
    // No automatic replay. Wait for a fresh observation before enabling again.
    state.resizeSending=false;state.resize=null;
  }
};
async function consumeRunAudio(state,packet,generation){
  if(!outputCurrent(state)||generation!==state.audioGeneration)return;
  const label=$('run-audio-status'),toggle=$('run-audio-toggle');
  if(!packet.available){
    if(packet.reason==='busy')return;
    stopRunAudio(state);state.audioAvailable=false;toggle.disabled=true;toggle.textContent='Audio Off';label.textContent=packet.reason;return;
  }
  state.audioAvailable=true;toggle.disabled=false;
  const context=state.context;
  if(!context){label.textContent='PCM16 · 16 kHz · mono · Off';return}
  if(packet.reset){stopQueue(state);state.audioCursor=packet.cursor;label.textContent='Audio On · '+packet.reason;return}
  const decoded=[];
  for(const chunk of packet.chunks){
    const raw=await verifiedBytes(chunk.pcm,chunk.samples*2,chunk.sha256);
    if(!outputCurrent(state)||generation!==state.audioGeneration||context!==state.context)return;
    decoded.push([chunk.samples,raw]);
  }
  if(!outputCurrent(state)||generation!==state.audioGeneration||context!==state.context)return;
  // Drop excessive backlog, never synthesize silence or replay retained data.
  const total=decoded.reduce((n,c)=>n+c[0],0),now=context.currentTime;
  if(total>12000||Math.max(0,state.next-now)+total/16000>.75){
    stopQueue(state);state.audioCursor=packet.cursor;label.textContent='Audio On · backlog skipped';return;
  }
  if(context.state!=='running'){stopRunAudio(state);toggle.textContent='Audio Off';label.textContent='Audio suspended · explicit On required';return}
  for(const [count,raw] of decoded){
    const buffer=context.createBuffer(1,count,16000),data=buffer.getChannelData(0),view=new DataView(raw.buffer);
    for(let i=0;i<count;i++)data[i]=view.getInt16(i*2,true)/32768;
    const source=context.createBufferSource();source.buffer=buffer;source.connect(context.destination);
    state.sources.add(source);source.onended=()=>{state.sources.delete(source);source.disconnect()};
    const start=Math.max(context.currentTime,state.next);source.start(start);state.next=start+count/16000;
    state.samplesScheduled+=count;state.chunksScheduled++;
  }
  state.audioCursor=packet.cursor;label.textContent='Audio On · '+state.samplesScheduled+' samples';
}
async function pollRunOutput(state){
  try{
    if(performance.now()>=state.surfaceProbe)await drawRunSurface(state,await outputPacket(state,'surface',state.surfaceCursor));
  }catch(error){
    if(outputCurrent(state)){clearSurface(state,'Output unavailable: '+String(error.message).slice(0,96));state.surfaceProbe=performance.now()+500}
  }finally{if(outputCurrent(state))state.timer=setTimeout(()=>pollRunOutput(state),100)}
}
async function pollRunAudio(state){
  try{
    if(state.context||performance.now()>=state.audioProbe){
      const generation=state.audioGeneration,cursor=state.context?state.audioCursor:'';
      state.audioProbe=performance.now()+1000;
      await consumeRunAudio(state,await outputPacket(state,'audio',cursor),generation);
    }
  }catch(error){
    if(outputCurrent(state)){
      stopRunAudio(state);$('run-audio-toggle').textContent='Audio Off';$('run-audio-status').textContent='Output unavailable · explicit On required';
    }
  }finally{if(outputCurrent(state))state.audioTimer=setTimeout(()=>pollRunAudio(state),100)}
}
$('run-audio-toggle').onclick=async()=>{
  const state=runOutput;if(!state?.audioAvailable)return;
  if(state.context){stopRunAudio(state);$('run-audio-toggle').textContent='Audio Off';return}
  try{
    const context=new AudioContext(),generation=++state.audioGeneration;state.context=context;state.audioCursor='';state.next=0;
    await context.resume();
    if(!outputCurrent(state)||generation!==state.audioGeneration||state.context!==context){context.close().catch(()=>{});return}
    $('run-audio-toggle').textContent='Audio On';
  }catch{stopRunAudio(state);$('run-audio-toggle').textContent='Audio Off'}
};
$('run-output-toggle').onclick=()=>{
  const editor=editors.get(selected);if(!editor)return;editor.outputHidden=!editor.outputHidden;
  if(editor.outputHidden)clearRunOutput();renderProject(editor);
};
document.addEventListener('visibilitychange',()=>{if(document.hidden)clearRunOutput();else if(selected&&editors.has(selected))renderProject(editors.get(selected))});
window.addEventListener('pagehide',clearRunOutput);
