// Only the current visible, approved native execution owns these transient
// output projections. No image/audio bytes or playback state are persisted.
let runOutput=null,stoppingOutput=null;
// Both Play and the editor preview use a centered, borderless surface.
// CSS pointer coordinates and getBoundingClientRect share a unit. DPR is
// deliberately not applied twice. The physical frame remains RGBA pixels.
function surfaceFit(canvas){
  let {left,top,width,height}=canvas.getBoundingClientRect();
  if(!(width>0&&height>0&&canvas.width&&canvas.height))return null;
  if(getComputedStyle(canvas).objectFit==='contain'){
    const scale=Math.min(width/canvas.width,height/canvas.height);
    left+=(width-canvas.width*scale)/2;top+=(height-canvas.height*scale)/2;
    width=canvas.width*scale;height=canvas.height*scale;
  }
  return {left,top,width,height};
}
// A job belongs to this browser only. Retain its view across a hidden
// tab, never carry switches into the next job or any project record.
const runViews=new WeakMap();
const runPreviewResolutions=[
 ['PC · 가로',[['640x360','640 × 360'],['1280x720','HD · 1280 × 720'],['1920x1080','FHD · 1920 × 1080'],['2560x1440','QHD / 2K · 2560 × 1440'],['3840x2160','4K UHD · 3840 × 2160'],['1024x768','4:3 · 1024 × 768']]],
 ['시네마',[['2048x1080','DCI 2K · 2048 × 1080'],['4096x2160','DCI 4K · 4096 × 2160']]],
 ['휴대폰 · 세로',[['720x1280','HD · 720 × 1280'],['1080x1920','FHD · 1080 × 1920'],['1080x2340','FHD+ · 1080 × 2340'],['1080x2400','FHD+ · 1080 × 2400'],['1179x2556','1179 × 2556'],['1290x2796','1290 × 2796'],['1440x3200','QHD+ · 1440 × 3200']]]
];
function validRunSize(profile,width,height){
  return Number.isInteger(width)&&Number.isInteger(height)&&width>=240&&height>=240&&
    width<=profile.max&&height<=profile.max&&width*height<=(profile.maxPixels??262144);
}
function runSizeControls(menu){
  const box=$('run-size-controls');
  box.innerHTML=`
    <select aria-label="해상도" data-run-resolution></select>
    <button type="button" data-run-preset-remove hidden>등록 삭제</button>
    <form hidden>
      <div><label>너비 <input id="run-width" type="number" min="240" required></label>
        <label>높이 <input id="run-height" type="number" min="240" required></label>
        <button id="run-resize" type="submit">적용</button></div>
      <div><label>등록할 이름 <input data-run-preset-name maxlength="40" autocomplete="off"></label>
        <button type="button" data-run-preset-save>등록</button></div>
      <small>등록한 해상도는 이 프로젝트에서 다시 선택할 수 있습니다.</small>
    </form>
    <small id="run-size-status"></small><small data-run-preset-feedback role="status"></small>`;
  const find=s=>box.querySelector(s),select=find('select'),form=find('form'),name=find('[data-run-preset-name]'),
    save=find('[data-run-preset-save]'),remove=find('[data-run-preset-remove]'),feedback=find('[role=status]'),
    width=$('run-width'),height=$('run-height'),apply=$('run-resize');
  function visibility(){
    form.hidden=select.value!=='custom';
    remove.hidden=!select.value.startsWith('preset:');
  }
  function list(state){
    const view=state.view,profile=state.resize;
    if(!profile)return;
    select.replaceChildren();
    function option(parent,key,label,w,h){
      const entry=new Option(label,key);
      if(w){
        entry.dataset.width=w;entry.dataset.height=h;
        entry.disabled=!validRunSize(profile,w,h);
      }
      parent.append(entry);
    }
    function group(label){
      const node=document.createElement('optgroup');node.label=label;select.append(node);return node;
    }
    option(select,'auto','창에 맞춤',view.width,view.height);
    for(const [title,choices] of runPreviewResolutions){
      const parent=group(title);
      for(const [key,label] of choices)option(parent,key,label,...key.split('x').map(Number));
    }
    if(view.presets?.length){
      const saved=group('등록한 해상도');
      for(const item of view.presets)option(saved,'preset:'+item.id,item.name+' · '+item.width+' × '+item.height,item.width,item.height);
    }
    option(select,'custom','직접 입력 · 새로 등록');
    select.value=view.choice;
    if(!select.value)select.value=view.choice='custom';
    visibility();
  }
  function enable(state){
    const r=state.resize;
    const busy=!r||state.resizeSending||state.editingPreset||r.ack!==r.sequence||r.sequence>=64;
    apply.disabled=save.disabled=select.disabled=busy;
    remove.disabled=!!state.editingPreset;
    width.disabled=height.disabled=name.disabled=!!state.editingPreset;
  }
  async function change(state,choice,w,h){
    const r=state.resize;
    if(!r||!validRunSize(r,w,h)){
      feedback.textContent='지원하는 해상도 범위를 확인하세요.';return;
    }
    const old=state.view.choice;
    state.view.choice=choice;select.value=choice;visibility();
    width.value=w;height.value=h;
    if(w===r.width&&h===r.height)return;
    try{await resizeRun(state,r,w,h)}
    catch(error){
      if(outputCurrent(state)){
        select.value=state.view.choice=old;visibility();feedback.textContent=error.message;
      }
    }
  }
  async function edit(state,operation){
    if(!state||state.editingPreset)return;
    const serial=state.listSerial=(state.listSerial||0)+1,writing=operation.action!=='list';
    if(writing){state.editingPreset=true;enable(state)}
    try{
      const result=await request(outputApi+'/run-presets',{...operation,project:state.project},state.abort.signal);
      if(!outputCurrent(state)||state.listSerial!==serial)return;
      state.view.presets=result.items;
      list(state);
      if(result.selected){
        name.value='';
        await change(state,'preset:'+result.selected,operation.width,operation.height);
      }
    }catch(error){
      if(outputCurrent(state)&&state.listSerial===serial){
        feedback.textContent=error.message;
        if(operation.action==='add'){name.disabled=false;name.focus()}
      }
    }finally{
      if(writing&&outputCurrent(state)){state.editingPreset=false;enable(state)}
    }
  }
  menu.addEventListener('toggle',()=>{
    if(menu.matches(':popover-open')&&runOutput?.resize)edit(runOutput,{action:'list'});
  });
  select.onchange=()=>{
    feedback.textContent='';
    const state=runOutput,entry=select.selectedOptions[0];
    if(!state?.resize||select.disabled||!entry||entry.disabled)return;
    if(select.value==='custom'){
      state.view.choice='custom';visibility();
      width.value=Math.max(240,state.resize.width);height.value=Math.max(240,state.resize.height);
    }else change(state,select.value,+entry.dataset.width,+entry.dataset.height);
  };
  form.onsubmit=e=>{
    e.preventDefault();feedback.textContent='';
    if(!apply.disabled)change(runOutput,'custom',width.valueAsNumber,height.valueAsNumber);
  };
  name.oninput=()=>feedback.textContent='';
  save.onclick=()=>{
    feedback.textContent='';
    if(!form.reportValidity())return;
    if(!name.value.trim()){feedback.textContent='등록할 해상도 이름을 입력해 주십시오.';name.focus();return}
    if(!validRunSize(runOutput.resize,width.valueAsNumber,height.valueAsNumber)){
      feedback.textContent='지원하는 해상도 범위를 확인하세요.';return;
    }
    edit(runOutput,{action:'add',name:name.value.trim(),width:width.valueAsNumber,height:height.valueAsNumber});
  };
  remove.onclick=()=>edit(runOutput,{action:'delete',id:select.value.slice(7)});
  return state=>{
    const r=state.resize,view=state.view;
    if(view.publisher!==r.publisher){
      // Fit the original game surface in CSS. Never send a resize on
      // launch, reattach, list refresh or removal.
      Object.assign(view,{publisher:r.publisher,width:r.width,height:r.height,choice:'auto'});
    }
    if(state.sizeReady!==r.publisher){
      state.sizeReady=r.publisher;name.value=feedback.textContent='';
      list(state);
      if(menu.matches(':popover-open'))edit(state,{action:'list'});
    }
    enable(state);
  };
}
function runDeveloperMenu(){
  const menu=document.createElement('section'),button=document.createElement('button');
  button.type='button';button.dataset.runDeveloper='';button.textContent='개발 ▾';
  button.setAttribute('aria-haspopup','dialog');
  menu.popover='auto';menu.id='run-development';menu.setAttribute('role','dialog');
  menu.setAttribute('aria-label','실행 개발 메뉴');
  menu.innerHTML=`<div><strong>개발 메뉴</strong><button type="button">닫기</button></div>
    <fieldset><legend>해상도</legend></fieldset>
    <fieldset><legend>디버깅</legend>
      <label><input type="checkbox" data-run-debug="bounds"> 요소 경계 표시</label>
      <label><input type="checkbox" data-run-debug="grid"> 그리드 표시</label>
    </fieldset>`;
  const style=document.createElement('style');
  style.textContent=`
    #run-development{box-sizing:border-box;position:fixed;inset:auto;margin:0;padding:1rem;color:#eef5ff;
      background:#141f2b;border:1px solid #486272;border-radius:.8rem;width:min(23rem,96vw);
      max-height:94dvh;overflow:auto;overflow-wrap:anywhere;box-shadow:0 8px 30px #0007}
    #run-development>div{display:flex;align-items:center;justify-content:space-between}
    #run-development fieldset{min-width:0;border:1px solid #455769;margin:.7rem 0 0;padding:.65rem;border-radius:.5rem}
    #run-development #run-audio-status{display:block;margin-top:.5rem;color:#bfd1df;font-size:.87em}
    #run-development label,#run-development small{display:block;margin:.35em 0}
    #run-development input[type=checkbox]{width:auto;accent-color:#91e5d2}
    #run-development #run-size-controls:not([hidden]){display:flex;flex-wrap:wrap;gap:.4em;align-items:center}
    #run-development select,#run-development form{width:100%;min-width:0}
    #run-development form>div{display:flex;gap:.4rem;align-items:end;flex-wrap:wrap}
    #run-development form label{flex:1;min-width:5rem;margin:0}
    #run-development form input{box-sizing:border-box;width:100%}
    #run-development [role=status]{color:#ffdba3}
    .run-guides{position:absolute;overflow:hidden;pointer-events:none}
    .run-guides.grid{background-image:linear-gradient(to right,#91e5d22e 1px,transparent 1px),
      linear-gradient(to bottom,#91e5d22e 1px,transparent 1px);background-size:10% 10%}
    .run-guides>i{position:absolute;outline:1px dashed #ffdba3;outline-offset:-1px}`;
  document.head.append(style);
  const resolution=menu.querySelector('fieldset');
  resolution.append($('run-surface-status'),$('run-fit'),$('run-size-controls'));
  menu.append($('run-audio-status'));
  $('frame-step').after(button);document.body.append(menu);
  button.popoverTargetElement=menu;
  button.setAttribute('aria-controls',menu.id);
  function position(){
    if(!menu.matches(':popover-open'))return;
    const r=button.getBoundingClientRect();
    menu.style.left=Math.max(4,Math.min(innerWidth-menu.offsetWidth-4,r.right-menu.offsetWidth))+'px';
    menu.style.top=Math.max(4,Math.min(innerHeight-menu.offsetHeight-4,r.bottom+6))+'px';
  }
  menu.addEventListener('toggle',position);
  new ResizeObserver(position).observe(menu);
  window.addEventListener('resize',position);
  menu.onkeydown=e=>e.stopPropagation();
  menu.querySelector('button').onclick=()=>{
    menu.hidePopover();
    (outputApi==='/play'?$('run-surface'):button).focus({preventScroll:true});
  };
  const layer=document.createElement('div');
  layer.className='run-guides';layer.hidden=true;layer.setAttribute('aria-hidden','true');
  $('run-surface').after(layer);
  return {button,menu,layer,size:runSizeControls(menu)};
}
const developerView=runDeveloperMenu();
function watchRunGuides(state,editor,job){
  const {button,menu,layer}=developerView,canvas=$('run-surface');
  // Home replaces job receipt objects on each refresh. Keep a single
  // preference record per local editor, scoped to its active job ID.
  let options=runViews.get(editor);
  if(options?.job!==job.id){
    options={job:job.id,grid:false,bounds:false};
    runViews.set(editor,options);
  }
  state.view=options;
  button.hidden=!!job.frame.privateTransfer;
  const boxes=menu.querySelector('[data-run-debug=bounds]');
  function draw(){
    const rects=state.guideRects;
    boxes.disabled=!rects;
    boxes.parentElement.title=rects?'':'이 화면에서 제공하는 요소 경계가 없습니다.';
    layer.replaceChildren();
    layer.classList.toggle('grid',options.grid);
    if(!button.hidden&&options.bounds&&rects){
      for(let i=0;i<rects.length;i+=4){
        const mark=document.createElement('i');
        const [x,y,w,h]=rects.slice(i,i+4);
        Object.assign(mark.style,{left:x*100/canvas.width+'%',top:y*100/canvas.height+'%',
          width:w*100/canvas.width+'%',height:h*100/canvas.height+'%'});
        layer.append(mark);
      }
    }
    layer.hidden=button.hidden||canvas.hidden||(!options.grid&&!layer.childElementCount);
    if(!layer.hidden)state.updateFit();
  }
  for(const input of menu.querySelectorAll('[data-run-debug]')){
    const key=input.dataset.runDebug;
    input.checked=options[key];
    input.addEventListener('change',()=>{options[key]=input.checked;draw()},{signal:state.abort.signal});
  }
  let signature;
  state.showGuides=(bounds,resized=false)=>{
    const rects=bounds?.space==='rgba8-pixels-v1'?bounds.rectangles:null;
    const next=rects?.join(',')??null;
    if(next===signature&&!resized)return;
    signature=next;state.guideRects=rects;draw();
  };
  state.abort.signal.addEventListener('abort',()=>{
    menu.hidePopover();button.hidden=layer.hidden=true;layer.replaceChildren();
  },{once:true});
  draw();
}
function watchSurfaceFit(state){
  const canvas=$('run-surface'),status=$('run-fit');
  if(!status)return;
  function update(){
    if(!outputCurrent(state))return;
    const fit=surfaceFit(canvas);
    if(!fit||canvas.hidden){status.textContent='';return}
    const {layer}=developerView;
    if(!layer.hidden){
      const parent=canvas.parentElement.getBoundingClientRect();
      Object.assign(layer.style,{left:fit.left-parent.left+'px',top:fit.top-parent.top+'px',
        width:fit.width+'px',height:fit.height+'px'});
    }
    const gcd=(x,y)=>y?gcd(y,x%y):x,g=gcd(canvas.width,canvas.height);
    const text=canvas.width/g+':'+canvas.height/g+' · '+Number((100*fit.width/canvas.width).toFixed(2))+'% · '+
      Math.round(fit.width)+' × '+Math.round(fit.height)+' CSS px';
    if(status.textContent!==text)status.textContent=text;
  }
  const observer=new ResizeObserver(update);
  observer.observe(canvas);
  window.addEventListener('resize',update,{signal:state.abort.signal});
  state.updateFit=update;
  state.abort.signal.addEventListener('abort',()=>{observer.disconnect();status.textContent=''},{once:true});
}
function clearRunOutput(){
  const old=runOutput;runOutput=null;
  if(old){old.abort.abort();clearTimeout(old.timer);clearTimeout(old.audioTimer);stopRunAudio(old)}
  $('run-caption-options').hidden=true;
  const canvas=$('run-surface');canvas.width=0;canvas.height=0;canvas.hidden=true;
  $('run-surface-status').textContent='';$('run-audio-status').textContent='';
  $('run-size-controls').hidden=true;$('run-size-status').textContent='';
  $('run-audio-toggle').disabled=true;$('run-audio-toggle').textContent='소리 켜기';
}
function stopQueue(state){
  cancelAnimationFrame(state.captionFrame);state.captionFrame=0;state.captionBlocks=[];
  $('run-captions').hidden=true;$('run-captions').textContent='';
  for(const source of state.sources){try{source.stop()}catch{}source.disconnect()}
  state.sources.clear();state.next=0;
}
function notifyGameAudio(state,active){
  editors.get(state.project)?.frame?.contentWindow?.postMessage({kind:'home-game-audio',id:state.project,active},location.origin);
}
function stopRunAudio(state){
  if(state.context)notifyGameAudio(state,false);
  state.audioGeneration++;stopQueue(state);
  const context=state.context;state.context=null;state.audioSwitch=false;state.audioCursor='';
  if(context)context.close().catch(()=>{});
}
function syncRunOutput(editor,job){
  const outputHidden=!!editor.outputHidden;
  $('run-output-content').hidden=outputHidden;$('run-output-toggle').textContent=outputHidden?'화면 펼치기':'화면 접기';
  const active=job?.kind==='frame'&&job.state==='running'&&job.id!==stoppingOutput&&job.frame?.connected&&!document.hidden&&!outputHidden;
  if(!active){if(runOutput)clearRunOutput();return}
  const key=editor.id+':'+job.id+':'+job.frame.epoch;
  if(runOutput?.key===key){
    if(job.frame.video&&!runOutput.video){runOutput.video=true;clearTimeout(runOutput.timer)}
    return;
  }
  clearRunOutput();
  const state=runOutput={key,video:!!job.frame.video,project:editor.id,job:job.id,epoch:job.frame.epoch,abort:new AbortController(),timer:null,
    keyboard:PressInput.keyboardState(),padHeld:new Set(),padHint:"",inputs:[],sending:false,inputWarning:"",surfaceCursor:'',audioCursor:'',audioGeneration:0,context:null,sources:new Set(),captionBlocks:[],next:0,
    samplesScheduled:0,chunksScheduled:0,audioAvailable:false,lastSurface:0,audioProbe:0,surfaceProbe:0,resize:null,resizeSending:false,resizeBasis:null,displayedParts:0};
  // A partial pointer gesture and waiting presses belong only to this focused
  // output session. An already submitted command can finish, never be replayed.
  state.cancelInputs=()=>{state.inputs.length=0;state.keyboard.clear();state.resetPad?.();state.cancelTap?.();showHeld(state)};
  state.abort.signal.addEventListener('abort',state.cancelInputs,{once:true});
  for(const target of [window,$('run-surface')])target.addEventListener('blur',state.cancelInputs,{signal:state.abort.signal});
  watchSurfaceFit(state);watchRunGuides(state,editor,job);
  if(!state.video)pollRunOutput(state);
  pollRunAudio(state);
}
function outputCurrent(state){return runOutput===state&&!state.abort.signal.aborted}
async function outputPacket(state,kind,cursor){
  const query=new URLSearchParams({job:state.job,epoch:state.epoch,cursor});
  // Use the owning document's authenticated reader. The desktop Home
  // additionally binds reads to the launched window. Play has its own API.
  return request(outputApi+'/'+kind+'?'+query,undefined,state.abort.signal);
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
  // A surface poll may already have been in flight when the host
  // accepted a new size. Old pixels must not re-enable another command.
  if(state.resize?.publisher===packet.runtime&&resize&&resize.sequence<state.resize.sequence)return;
  state.resize=resize?{...resize,publisher:packet.runtime}:null;
  $('run-size-controls').hidden=!resize;
  if(!resize)return;
  const basis=packet.runtime+':'+resize.sequence;
  if(state.resizeBasis!==basis){
    state.resizeBasis=basis;
    $('run-width').value=String(Math.max(240,resize.width));$('run-height').value=String(Math.max(240,resize.height));
  }
  $('run-width').max=$('run-height').max=resize.max;
  developerView.size(state);
  $('run-size-status').textContent=resize.ack!==resize.sequence?'해상도 변경 중…':
    '한 변 최대 '+resize.max+' px · 총 '+(resize.maxPixels??262144).toLocaleString('ko-KR')+' 픽셀';
}
function clearSurface(state,reason){
  state.cancelTap?.();state.tapImage=null;state.surfaceCursor='';state.resize=null;state.resizeBasis=null;state.displayedParts=0;
  $('run-caption-options').hidden=true;
  const canvas=$('run-surface');canvas.width=0;canvas.height=0;canvas.hidden=true;
  state.showGuides(null,true);state.updateFit?.();$('run-size-controls').hidden=true;$('run-surface-status').textContent=reason;
}
async function drawRunSurface(state,packet,raw){
  if(!outputCurrent(state)||state.video!==!!raw)return;
  const canvas=$('run-surface'),label=$('run-surface-status');
  if(!packet.available){
    // The owner's gate is shared with input and audio. A missed read says
    // nothing about the displayed frame. Hiding its canvas would blur it
    // and discard queued edges. Only an actual loss invalidates the surface.
    if(packet.reason==='busy'){
      if(performance.now()-state.lastSurface>=750)label.textContent='busy';
      return;
    }
    state.surfaceProbe=performance.now()+500;clearSurface(state,packet.reason);return;
  }
  const max=packet.resize?.max??640,pixels=packet.resize?.maxPixels??262144;
  if(![[512,262144],[640,262144],[1280,921600],[1920,2073600],[2560,3686400],[4096,8847360],[8192,8847360]].some(p=>p[0]===max&&p[1]===pixels)||
     !Number.isInteger(packet.width)||!Number.isInteger(packet.height)||packet.width<1||packet.height<1||packet.width>max||packet.height>max||
     packet.width*packet.height>pixels||packet.format!=='rgba8')throw Error('Surface shape');
  if(!packet.unchanged){
    const total=packet.width*packet.height*4;let bytes;
    if(raw){
      if(packet.encoding!=='rgba8-binary-v1'||raw.length!==total)throw Error('Play frame shape');
      bytes=raw;state.displayedParts=1;
    }else if(packet.encoding==='base64url-parts-v1'){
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
    if(!outputCurrent(state)||state.video!==!!raw)return;
    const changed=canvas.hidden||canvas.width!==packet.width||canvas.height!==packet.height;
    if(canvas.width!==packet.width||canvas.height!==packet.height){canvas.width=packet.width;canvas.height=packet.height}
    canvas.getContext('2d').putImageData(new ImageData(new Uint8ClampedArray(bytes.buffer,bytes.byteOffset,bytes.byteLength),packet.width,packet.height),0,0);
    canvas.hidden=false;
    state.showGuides(packet.bounds,changed);
    if(changed)state.updateFit?.();
  }else if(state.surfaceCursor!==packet.cursor||canvas.hidden||packet.encoding!=='base64url')throw Error('Unknown unchanged output');
  state.tapImage={publisher:packet.runtime,layout:packet.inputLayout??null,sha256:packet.sha256,resize:packet.resize?.sequence??0,width:packet.width,height:packet.height};
  state.surfaceCursor=packet.cursor;state.lastSurface=performance.now();
  const rate=packet.renderRate;
  label.textContent=packet.width+' × '+packet.height+
    (rate?.ready?' · '+(Number(rate.frames)*1000/rate.windowMs).toFixed(1)+' 프레임/초':'');
  renderRunSize(state,packet);
}
async function resizeRun(state,observed,width,height){
  if(!outputCurrent(state)||state.resizeSending||observed.ack!==observed.sequence||observed.sequence>=64)
    throw Error('해상도 변경을 완료한 뒤 다시 선택하세요.');
  state.cancelInputs();state.resizeSending=true;developerView.size(state);
  try{
    const command=crypto.randomUUID().replaceAll('-','');
    const result=await request(outputApi+'/surface/resize',{job:state.job,epoch:state.epoch,publisher:observed.publisher,command,sequence:observed.sequence,width,height});
    if(!outputCurrent(state))return;
    if(!result.accepted||result.publisher!==observed.publisher||result.command!==command||
        result.sequence!==observed.sequence+1||result.width!==width||result.height!==height)
      throw Error('해상도 변경 요청을 확인하지 못했습니다.');
    // Paused video may send nothing until Step. Keep the last actual
    // acknowledgement, even when we know the next command was accepted.
    // Never replace a newer frame that arrived before the HTTP response.
    if(state.resize?.publisher===observed.publisher&&state.resize.sequence===observed.sequence){
      state.resize={...observed,command,sequence:result.sequence,width,height};
      $('run-size-status').textContent='해상도 변경 중…';
    }
  }catch(error){
    if(state.resize?.publisher===observed.publisher&&state.resize.sequence===observed.sequence)state.resize=null;
    throw error;
  }finally{
    state.resizeSending=false;
    if(outputCurrent(state)&&state.resize)developerView.size(state);
  }
}
// Match the block being heard, not the poll or render frame. The native
// publisher owns cue order, clipping, speaker label and replacement origin.
function displayRunCaptions(state){
  if(!outputCurrent(state)||!state.context)return;
  const now=state.context.currentTime,queue=state.captionBlocks;
  while(queue.length&&queue[0].until<=now)queue.shift();
  const block=queue[0],output=$('run-captions'),mode=$('run-caption-mode').value;
  let text='';
  if(block&&now>=block.start&&mode!=='off'){
    const index=(block.offset+Math.floor((now-block.start)*16000))%block.frames;
    text=block.lines.filter(c=>(mode==='both'||mode===c.track)&&index>=c.start&&index<c.end).map(c=>c.text).join(' · ');
  }
  if(output.textContent!==text)output.textContent=text;
  output.hidden=!text;
  state.captionFrame=block?requestAnimationFrame(()=>displayRunCaptions(state)):0;
}
$('run-caption-mode').onchange=()=>{
  if(!runOutput?.context)return;
  cancelAnimationFrame(runOutput.captionFrame);displayRunCaptions(runOutput);
};
async function consumeRunAudio(state,packet,generation){
  if(!outputCurrent(state)||generation!==state.audioGeneration)return;
  const label=$('run-audio-status'),toggle=$('run-audio-toggle');
  if(!packet.available){
    if(packet.reason==='busy')return;
    stopRunAudio(state);state.audioAvailable=false;toggle.disabled=true;toggle.textContent='소리 켜기';label.textContent=outputApi==='/play'?'소리 출력 없음':packet.reason;return;
  }
  state.audioAvailable=true;toggle.disabled=false;
  const context=state.context;
  if(!context){label.textContent='소리 꺼짐 · PCM16 · 16 kHz · 모노';return}
  if(packet.reset){stopQueue(state);state.audioCursor=packet.cursor;label.textContent='Audio On · '+packet.reason;return}
  const decoded=[];
  for(const chunk of packet.chunks){
    const raw=await verifiedBytes(chunk.pcm,chunk.samples*2,chunk.sha256);
    if(!outputCurrent(state)||generation!==state.audioGeneration||context!==state.context)return;
    // A replacement may share a read with the old clip's tail. Validate
    // everything, but start only the latest clip in this packet.
    if(chunk.replace)decoded.length=0;
    decoded.push([chunk.samples,raw,chunk.start]);
  }
  if(!outputCurrent(state)||generation!==state.audioGeneration||context!==state.context)return;
  if(packet.chunks.some(chunk=>chunk.replace))stopQueue(state);
  // Drop excessive backlog, never synthesize silence or replay retained data.
  const total=decoded.reduce((n,c)=>n+c[0],0),now=context.currentTime;
  if(total>12000||Math.max(0,state.next-now)+total/16000>.75){
    stopQueue(state);state.audioCursor=packet.cursor;label.textContent='Audio On · backlog skipped';return;
  }
  if(context.state!=='running'){stopRunAudio(state);toggle.textContent='소리 켜기';label.textContent='Audio suspended · explicit On required';return}
  for(const [count,raw,position] of decoded){
    const buffer=context.createBuffer(1,count,16000),data=buffer.getChannelData(0),view=new DataView(raw.buffer);
    for(let i=0;i<count;i++)data[i]=view.getInt16(i*2,true)/32768;
    const source=context.createBufferSource();source.buffer=buffer;source.connect(context.destination);
    state.sources.add(source);source.onended=()=>{state.sources.delete(source);source.disconnect()};
    const start=Math.max(context.currentTime,state.next);source.start(start);state.next=start+count/16000;
    if(packet.captions){
      const {origin,frames,lines}=packet.captions;
      const offset=Number((BigInt(position)-BigInt(origin))%BigInt(frames));
      state.captionBlocks.push({start,until:state.next,offset,frames,lines});
      $('run-caption-options').hidden=false;
      if(!state.captionFrame)displayRunCaptions(state);
    }
    state.samplesScheduled+=count;state.chunksScheduled++;
  }
  state.audioCursor=packet.cursor;label.textContent='소리 켜짐 · PCM16 · 16 kHz · 모노';
}
// Ask for a fresh frame on commit without overlapping surface transfers.
function requestRunPaint(state){
  if(state.video)return;
  if(state.painting){state.paintAgain=true;return}
  clearTimeout(state.timer);pollRunOutput(state);
}
async function pollRunOutput(state){
  state.painting=true;state.paintAgain=false;
  try{
    if(performance.now()>=state.surfaceProbe)await drawRunSurface(state,await outputPacket(state,'surface',state.surfaceCursor));
  }catch(error){
    if(outputCurrent(state)&&!state.video){clearSurface(state,'Output unavailable: '+String(error.message).slice(0,96));state.surfaceProbe=performance.now()+500}
  }finally{state.painting=false;if(outputCurrent(state)&&!state.video)state.timer=setTimeout(()=>pollRunOutput(state),state.paintAgain?0:100)}
}
async function pollRunAudio(state){
  try{
    if(!state.audioPaused&&!state.audioSwitch&&(state.context||performance.now()>=state.audioProbe)){
      const generation=state.audioGeneration,cursor=state.context?state.audioCursor:'';
      state.audioProbe=performance.now()+1000;
      await consumeRunAudio(state,await outputPacket(state,'audio',cursor),generation);
    }
  }catch(error){
    if(outputCurrent(state)){
      stopRunAudio(state);$('run-audio-toggle').textContent='소리 켜기';$('run-audio-status').textContent='Output unavailable · explicit On required';
    }
  }finally{
    // Stay below a 75 ms publication interval while a clip is audible.
    // A busy read never advances the cursor. Keep idle polling inexpensive.
    if(outputCurrent(state))state.audioTimer=setTimeout(()=>pollRunAudio(state),state.context&&state.sources.size?40:100);
  }
}
$('run-audio-toggle').onclick=async()=>{
  const state=runOutput;if(!state?.audioAvailable)return;
  if(state.context){stopRunAudio(state);$('run-audio-toggle').textContent='소리 켜기';return}
  if(state.audioPaused)return;
  try{
    const context=new AudioContext(),generation=++state.audioGeneration;state.context=context;notifyGameAudio(state,true);state.audioCursor='';state.next=0;
    await context.resume();
    if(!outputCurrent(state)||generation!==state.audioGeneration||state.context!==context){context.close().catch(()=>{});return}
    $('run-audio-toggle').textContent='소리 끄기';
  }catch{stopRunAudio(state);$('run-audio-toggle').textContent='소리 켜기'}
};
$('run-output-toggle').onclick=()=>{
  const editor=editors.get(selected);if(!editor)return;editor.outputHidden=!editor.outputHidden;
  if(editor.outputHidden)clearRunOutput();renderProject(editor);
};
document.addEventListener('visibilitychange',()=>{if(document.hidden)clearRunOutput();else if(selected&&editors.has(selected))renderProject(editors.get(selected))});
window.addEventListener('pagehide',clearRunOutput);

// Both viewports issue commands against the last observed owner. Play
// has no detach/reconnect authority. The shared scene in Home can also
// intentionally step a queued input while paused.
function renderFrameControls(editor,job){
  const f=job.frame,paused=f?.mode==='paused',play=outputApi==='/play';
  const ready=job.state==='running'&&f?.connected&&!f.pending&&!editor.frameSending&&
    (!play||!f.privateTransfer&&!f.inputPending&&!runOutput?.sending&&!runOutput?.awaitObservation);
  $('frame-pause').hidden=paused;
  $('frame-resume').hidden=!paused;
  $('frame-pause').disabled=!ready||f.mode!=='running';
  $('frame-resume').disabled=!ready||!paused;
  $('frame-step').disabled=!ready||!paused&&(!play||f.mode!=='running');
  for(const op of ['pause','step','resume'])$('frame-'+op).onclick=()=>sendFrame(editor,job.id,op);
  if(runOutput?.job===job.id)syncFrameAudio(runOutput,paused);
}
function syncFrameAudio(state,paused){
  if(!!state.audioPaused===paused)return;
  state.audioPaused=paused;
  const context=state.context;
  if(!context)return;
  // Freeze already queued PCM and caption times at the same audio clock.
  // Do not recreate an AudioContext or reset a confirmed stream on Step.
  const generation=++state.audioGeneration;
  state.audioSwitch=true;
  (paused?context.suspend():context.resume()).then(()=>{
    if(outputCurrent(state)&&generation===state.audioGeneration)state.audioSwitch=false;
  },()=>{
    if(outputCurrent(state)&&generation===state.audioGeneration)stopRunAudio(state);
  });
}
async function sendFrame(editor,id,operation){
  const job=editor.jobs.find(item=>item.id===id),receipt=job?.frame;
  if(!job||job.state!=='running'||!receipt||editor.frameSending)return;
  if(outputApi==='/play'&&(receipt.pending||receipt.inputPending||runOutput?.sending||runOutput?.awaitObservation))return;
  if(runOutput?.job===id)runOutput.cancelInputs();
  editor.frameSending=true;editor.frameCommandError=null;editor.jobEpoch++;renderProject(editor);
  try{
    const result=await request(outputApi+'/frame',{job:id,operation,epoch:receipt.epoch,sequence:receipt.sequence,ack:receipt.ack});
    if(editor.jobs.includes(job))job.frame=result;
    if(!result.connected&&operation!=='disconnect')editor.frameCommandError={id,message:'명령 확인 불가 · 현재 상태를 확인하세요 (자동 재전송 없음)'};
  }catch(error){editor.frameCommandError={id,message:error.message+' · 현재 상태 확인 후 직접 다시 선택하세요'};if(outputApi==='/home'&&selected===editor.id)status(error.message)}
  finally{editor.jobEpoch++;editor.frameSending=false;renderProject(editor)}
}
function runInputEnabled(editor,job){
  const f=job?.frame;
  return !editor.frameSending&&job?.state==='running'&&f?.connected&&f.inputEnabled&&!f.pending&&f.mode==='running';
}
// Highlight the existing labels in place. An input indicator is physical
// state, independent of queue acceptance, rendering and native receipts.
function showHeld(state){
  if(!outputCurrent(state))return;
  const held=new Set([...state.keyboard.routes(),...state.padHeld]);
  if(state.mouseRoute)held.add(state.mouseRoute);
  for(const item of $('run-keys').querySelectorAll('[data-route]')){
    const active=held.has(item.dataset.route);
    item.toggleAttribute('data-held',active);
    item.style.backgroundColor=active?'#09634d':'';
    item.style.color=active?'#fff':'';
    item.style.textDecoration=active?'underline':'';
    item.title=active?'누르는 중':'';
  }
}
function showInputReceipt(job){
  const f=job.frame,state=runOutput,warning=state.inputWarning;
  const list=$('run-keys'),signature=JSON.stringify([f.tapEnabled,job.gameKeys,job.gameLayouts]);
  if(state.keyLabels!==signature){
    state.keyLabels=signature;
    list.replaceChildren(f.tapEnabled?'실행 화면의 버튼 클릭·탭 또는 키 입력 · ':'실행 화면에 초점을 둔 뒤 누르세요 · ');
    for(const [i,key] of job.gameKeys.entries()){
      const label=document.createElement('span');label.dataset.route=key;
      label.textContent=PressInput.label(key,job.gameLayouts?.[key]);
      if(i)list.append(' / ');
      list.append(label);
    }
    state.receipt=document.createTextNode('');list.append(state.receipt);
    showHeld(state);
  }
  state.receipt.data=(warning?' · '+warning:'')+' · 입력 '+f.inputAck+state.padHint;
}
function queueRunInput(editor,job,key,tap=null){
  const state=runOutput;
  if(state?.job!==job.id||state.epoch!==job.frame.epoch||!runInputEnabled(editor,job)||state.resizeSending)return;
  // One cooperative owner slot and bounded bursts of discrete edges. Never evict older
  // events, expand held keys or send a queued input to a replacement game.
  if(state.inputs.length>=128){state.inputWarning='입력 대기열이 가득 차 새 입력을 받지 못했습니다';showInputReceipt(job);return}
  state.inputs.push(tap?{tap}:{key});
  drainRunInput(state,editor);
}
async function drainRunInput(state,editor){
  if(state.sending||!state.inputs.length||!outputCurrent(state))return;
  const current=()=>editor.jobs.find(j=>j.id===state.job);
  const job=current(),f=job?.frame;
  if(!runInputEnabled(editor,job)||f.epoch!==state.epoch||selected!==state.project||document.hidden||
     !document.hasFocus()||document.activeElement!==$('run-surface')){state.cancelInputs();return}
  if(state.awaitObservation||f.inputPending)return; // Slow owner: resume on the next observed receipt.
  const event=state.inputs.shift(),seq=f.inputSequence;
  state.sending=true;editor.jobEpoch++;
  try{
    const result=await request(outputApi+'/scene-input',{job:state.job,epoch:state.epoch,sequence:seq,ack:f.inputAck,...event});
    if(!outputCurrent(state)||current()?.frame?.epoch!==state.epoch)return;
    if(result.epoch!==state.epoch||!result.connected||result.inputSequence!==seq+1||
        (!result.inputPending&&(result.inputAck!==seq+1||result.inputOutcome!=='applied')))
      throw Error('입력 완료를 확인할 수 없습니다');
    current().frame=result;
    if(!result.inputPending)requestRunPaint(state);
  }catch(error){
    // On an uncertain commit, only observe. No duplicate delivery.
    if(outputCurrent(state)){
      state.cancelInputs();state.inputWarning=error.message;
      state.awaitObservation=true;
    }
  }finally{
    editor.jobEpoch++;state.sending=false;
    if(outputCurrent(state)&&current()){
      showInputReceipt(current());
      if(!state.awaitObservation)drainRunInput(state,editor);
    }
  }
}

// Never hit-test the editor DOM. The native owner receives one completed pair
// in the displayed RGBA coordinate space and resolves the control itself.
function configureRunTap(job,send){
  const state=runOutput;
  if(!state||state.job!==job?.id)return;
  state.scrollEnabled=job.frame?.scrollEnabled===true;
  const active=job.frame?.mode==='running'&&!job.frame.pending?send:null;
  state.tapSend=job.frame?.tapEnabled?active:null;
  state.mouseKeys=active?job.gameKeys.filter(PressInput.isMouse):[];
  state.mouseSend=state.mouseKeys.length?active:null;
  if(state.cancelTap){if(!state.tapSend&&!state.mouseSend)state.cancelTap();return}
  if(!state.tapSend&&!state.mouseSend)return;
  const canvas=$('run-surface'),options={signal:state.abort.signal};
  const touchAction=canvas.style.touchAction;
  let down=null,ownedButton=null;
  function cancel(){
    const prev=down;down=null;ownedButton=null;
    if(state.mouseRoute){state.mouseRoute=null;showHeld(state)}
    if(prev&&canvas.hasPointerCapture(prev.id))canvas.releasePointerCapture(prev.id);
  }
  state.cancelTap=cancel;canvas.style.touchAction='none';
  options.signal.addEventListener('abort',()=>{cancel();canvas.style.touchAction=touchAction},{once:true});
  // Both outputs use an unpadded, borderless canvas. Home uses centered
  // object-fit:contain. Ignore the letterbox, including the far edges.
  function point(e){
    const image=state.tapImage,resize=state.resize;
    if((!state.tapSend&&!state.mouseSend)||!outputCurrent(state)||!image||canvas.hidden||!state.surfaceCursor||
        document.hidden||!document.hasFocus()||state.resizeSending||resize&&resize.sequence!==resize.ack)return;
    const fit=surfaceFit(canvas);
    if(!fit||image.width!==canvas.width||image.height!==canvas.height)return;
    const {left,top,width,height}=fit;
    if(e.clientX<left||e.clientY<top||e.clientX>=left+width||e.clientY>=top+height)return;
    const x=Math.floor((e.clientX-left)*image.width/width),y=Math.floor((e.clientY-top)*image.height/height);
    if(x<0||y<0||x>=image.width||y>=image.height)return;
    return {image,x,y,scaleX:image.width/width,scaleY:image.height/height,basis:JSON.stringify([image.publisher,image.resize,image.width,image.height,image.layout||image.sha256,left,top,width,height])};
  }
  canvas.addEventListener('wheel',e=>{
    if(!state.tapSend||!state.scrollEnabled||down||e.ctrlKey||e.metaKey||!e.deltaX&&!e.deltaY)return;
    const hit=point(e);if(!hit)return;
    e.preventDefault();canvas.focus({preventScroll:true});
    if(document.activeElement!==canvas)return;
    const {image,x,y,scaleX,scaleY}=hit;
    const amount=(n,scale)=>Math.min(16384,Math.max(-16384,Math.round(n*
      (e.deltaMode===2?Math.max(image.width,image.height):e.deltaMode===1?16:scale))));
    const shift=e.shiftKey&&!e.deltaX;
    const wheelX=amount(shift?e.deltaY:e.deltaX,scaleX),wheelY=amount(shift?0:e.deltaY,scaleY);
    if(wheelX||wheelY)state.tapSend({...image,x,y,upX:x,upY:y,wheelX,wheelY});
  },{...options,passive:false});
  // Chromium may emit contextmenu on either edge. Suppress only a
  // mouse gesture this canvas claimed, never keyboard menus or other UI.
  for(const type of ['contextmenu','auxclick'])canvas.addEventListener(type,e=>{
    if(e.button===ownedButton&&(!e.pointerType||e.pointerType==='mouse')){
      e.preventDefault();e.stopPropagation();
    }
  },options);
  canvas.addEventListener('pointerdown',e=>{
    ownedButton=null;
    if(down||!e.isPrimary){cancel();return}
    if(!['mouse','touch'].includes(e.pointerType))return;
    const chord=e.pointerType==='mouse'?PressInput.fromMouse(e):'';
    const route=chord&&state.mouseKeys.find(key=>PressInput.physical(key)===chord);
    if(!route&&(e.button!==0||!state.tapSend))return;
    const hit=point(e);if(!hit)return;
    canvas.focus({preventScroll:true});
    if(document.activeElement!==canvas)return;
    canvas.setPointerCapture(e.pointerId);
    down={...hit,id:e.pointerId,button:e.button,route};e.preventDefault();
    if(route){
      ownedButton=e.button;state.mouseRoute=route;showHeld(state);
      if(PressInput.phase(route)==='pressed')state.mouseSend(null,route);
    }
  },options);
  // The native scroll gesture starts at five image pixels. A release
  // action that crossed this boundary cannot turn back into a click.
  function dragged(start,end){
    return end?.basis!==start.basis||Math.hypot(end.x-start.x,end.y-start.y)>=5;
  }
  canvas.addEventListener('pointermove',e=>{
    if(!down||down.dragged||e.pointerId!==down.id||(!down.route&&!state.scrollEnabled))return;
    if((down.route&&e.button!==-1)||dragged(down,point(e)))down.dragged=true;
  },options);
  canvas.addEventListener('pointerup',e=>{
    if(!down||e.pointerId!==down.id)return;
    const start=down,end=point(e),held=canvas.hasPointerCapture(e.pointerId);
    // Browser history is decided on pointerup, even for a discarded drag.
    if(start.route&&start.button===e.button)e.preventDefault();
    cancel();
    if(!held||e.button!==start.button||!e.isPrimary||document.activeElement!==canvas||end?.basis!==start.basis)return;
    e.preventDefault();
    if(start.route){
      ownedButton=e.button;
      if(!start.dragged&&!dragged(start,end)&&PressInput.phase(start.route)==='released'&&state.mouseKeys.includes(start.route))
        state.mouseSend(null,start.route);
      return;
    }
    // The completed pair cannot describe a drag that returned to its
    // origin. It has no displacement left to scroll, but is never a tap.
    if(state.scrollEnabled&&start.dragged&&!dragged(start,end))return;
    state.tapSend?.({...start.image,x:start.x,y:start.y,upX:end.x,upY:end.y});
  },options);
  for(const name of ['pointercancel','lostpointercapture'])canvas.addEventListener(name,e=>{if(e.pointerId===down?.id)cancel()},options);
  canvas.addEventListener('blur',cancel,options);window.addEventListener('blur',cancel,options);
}

// Poll only a focused surface with approved button routes. Device identity
// and sampled levels are local, and never become FrameControl messages.
function watchGamepad(state,editor,keys){
  const routes=keys.filter(PressInput.isPad).map(key=>({
    key,index:PressInput.padCodes.indexOf(PressInput.physical(key)),phase:PressInput.phase(key)
  }));
  const signal=state.abort.signal,surface=$('run-surface');
  let tick,source=null,previous=new Map();
  function reset(){
    source=null;previous.clear();
    if(state.padHeld.size){state.padHeld.clear();showHeld(state)}
  }
  state.resetPad=reset;
  function sample(){
    if(!outputCurrent(state))return;
    tick=requestAnimationFrame(sample);
    const job=editor.jobs.find(j=>j.id===state.job);
    if(editor.id!==selected||!state.surfaceCursor||state.resizeSending||document.hidden||
       !document.hasFocus()||document.activeElement!==surface||!runInputEnabled(editor,job)||
       job.frame.epoch!==state.epoch){reset();return}
    let pads;
    try{pads=Array.from(navigator.getGamepads()).filter(p=>p?.connected)}
    catch{pads=[]}
    const pad=pads.length===1&&pads[0].mapping==='standard'?pads[0]:null;
    const hint=!pad?' · 표준 게임패드 한 대 필요':'';
    if(state.padHint!==hint){state.padHint=hint;showInputReceipt(job)}
    if(!pad){reset();return}
    // Neither reconnecting with a button down nor resuming a hidden game
    // implies a press. A missing button cannot complete an earlier gesture.
    if(source?.index!==pad.index||source.id!==pad.id){
      reset();source={index:pad.index,id:pad.id};
    }
    let changed=false;
    for(const {key,index,phase} of routes){
      const axis=index-17,value=axis<0?null:pad.axes[Math.floor(axis/2)];
      const button=axis<0?pad.buttons[index]:Number.isFinite(value)?{value:axis%2?value:-value}:null,was=previous.get(key);
      if(!button){
        previous.delete(key);
        if(state.padHeld.delete(key))changed=true;
        continue;
      }
      const down=PressInput.padDown(button,was);
      if(down===was)continue;
      previous.set(key,down);
      if(was===undefined)continue;
      if(down){
        state.padHeld.add(key);changed=true;
        if(phase==='pressed')queueRunInput(editor,job,key);
      }else if(state.padHeld.delete(key)){
        changed=true;
        if(phase==='released')queueRunInput(editor,job,key);
      }
    }
    if(changed)showHeld(state);
  }
  window.addEventListener('gamepaddisconnected',reset,{signal});
  signal.addEventListener('abort',()=>cancelAnimationFrame(tick),{once:true});
  tick=requestAnimationFrame(sample);
}
// Both preview and standalone Play use the exact same focus, chord and
// capture rules. The active document supplies its own transport and session.
// Held is a level sampled only with available transport capacity. Never
// enqueue timer debt behind an edge. A delivered event cannot be recalled.
function watchHeld(state,editor){
  let cursor=0;
  function sample(){
    if(!outputCurrent(state))return;
    state.heldTick=requestAnimationFrame(sample);
    if(state.sending||state.inputs.length||state.awaitObservation||state.resizeSending||
       document.hidden||!document.hasFocus()||document.activeElement!==$('run-surface'))return;
    const job=editor.jobs.find(j=>j.id===state.job);
    if(!job||!runInputEnabled(editor,job)||job.frame.inputPending||job.frame.epoch!==state.epoch)return;
    const active=[...state.keyboard.routes(),state.mouseRoute,...state.padHeld]
      .filter(key=>PressInput.phase(key)==='held'&&job.gameKeys.includes(key));
    if(active.length)queueRunInput(editor,job,active[cursor++%active.length]);
  }
  state.heldTick=requestAnimationFrame(sample);
  state.abort.signal.addEventListener('abort',()=>cancelAnimationFrame(state.heldTick),{once:true});
}
function configureGameInput(editor,job){
  const surface=$('run-surface'),actions=$('run-actions');
  const game=Array.isArray(job?.gameKeys)&&(job.gameKeys.length||job.frame?.tapEnabled)&&job.frame?.inputEnabled&&runOutput?.job===job.id;
  actions.hidden=!game;surface.tabIndex=game?0:-1;
  configureRunTap(job,game?(tap,key=null)=>{
    if(!document.hidden&&editor.id===selected&&runOutput?.job===job.id)queueRunInput(editor,job,key,tap);
  }:null);
  if(game){
    if(!runInputEnabled(editor,job))runOutput.cancelInputs();
    else drainRunInput(runOutput,editor);
    showInputReceipt(job);
  }
  const state=runOutput;
  const accepts=e=>e.target===surface&&document.activeElement===surface&&document.hasFocus()&&!document.hidden&&
    editor.id===selected&&runOutput===state&&state.surfaceCursor&&!state.resizeSending&&runInputEnabled(editor,job);
  if(!game)state?.cancelInputs();
  else if(!state.resetPad&&job.gameKeys.some(PressInput.isPad))watchGamepad(state,editor,job.gameKeys);
  if(game&&!state.heldTick&&job.gameKeys.some(key=>PressInput.phase(key)==='held'))watchHeld(state,editor);
  surface.onkeydown=game?e=>{
    if(!accepts(e))return;
    const key=PressInput.fromEvent(e);
    if(!key)return;
    const release=PressInput.route(key,'released');
    const held=PressInput.route(key,'held');
    const route=job.gameKeys.includes(release)?release:job.gameKeys.includes(held)?held:job.gameKeys.includes(key)?key:null;
    if(!route&&!state.keyboard.has(e.code))return;
    e.preventDefault();e.stopPropagation();
    if(!state.keyboard.down(e,route))return;
    if(route===key)queueRunInput(editor,job,key);
    showHeld(state);
  }:null;
  surface.onkeyup=game?e=>{
    const route=state.keyboard.up(e.code);
    if(!route)return;
    showHeld(state);
    if(PressInput.phase(route)!=='released'||!accepts(e)||!PressInput.fromEvent(e)||!job.gameKeys.includes(route))return;
    e.preventDefault();e.stopPropagation();
    queueRunInput(editor,job,route);
  }:null;
}
