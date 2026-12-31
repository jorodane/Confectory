import {downloadCharacter,readCharacterFile,downloadPart,readPartFile,CharacterPreview,poseOptions,VoxelPartEditor,wardrobeParts,wardrobeDraft,wardrobeSelection} from './voxel-character.js';

// The active result is just keyboard focus. Only activating a live result
// changes the fitting. The caller alone owns the draft and its save button.
function partPicker({anchor,label,choices,valid,wear,create,edit,closed}){
 const panel=document.createElement('dialog');
 panel.className='voxel-part-picker';
 panel.setAttribute('aria-label',label+' · 부품 선택');
 panel.innerHTML=`<input type="search" data-part-search placeholder="부품 검색" aria-label="부품 검색" autocomplete="off">
   <div class="voxel-part-picker-list" role="list"></div>
   <footer><button type="button" data-voxel-new>＋ 새로 만들기</button>
   <button type="button" data-picker-cancel>취소</button></footer>`;
 const search=panel.querySelector('input'),list=panel.querySelector('[role=list]');
 const add=panel.querySelector('[data-voxel-new]');
 add.disabled=!create;
 const events=new AbortController(),{signal}=events;
 let composing=false;
 function close(){
  if(signal.aborted)return;
  events.abort();panel.close();panel.remove();
  anchor.setAttribute('aria-expanded','false');
  closed();
  if(anchor.isConnected)anchor.focus({preventScroll:true});
 }
 function check(){
  if(signal.aborted)return false;
  if(valid())return true;
  close();return false;
 }
 function filter(){
  if(!check())return;
  const q=search.value.trim().toLocaleLowerCase();
  list.replaceChildren();
  for(const {id,name,title,personal} of choices){
   if(q&&(!id||!name.toLocaleLowerCase().includes(q)))continue;
   const row=document.createElement('div'),item=document.createElement('button');
   row.className='voxel-part-picker-row';row.setAttribute('role','listitem');
   item.type='button';item.dataset.partChoice=id;
   item.textContent=item.title=title;
   item.setAttribute('aria-pressed',String(id===anchor.value));
   item.onclick=()=>{
    if(composing||!list.contains(item)||!check())return;
    close();wear(id);
   };
   row.append(item);
   if(personal&&edit){
    const button=document.createElement('button');
    button.type='button';button.dataset.voxelEdit=anchor.dataset.wardrobeSlot;
    button.dataset.partId=id;button.textContent='편집';
    button.setAttribute('aria-label',title+' · 원본 편집');
    button.onclick=()=>{
     if(composing||!list.contains(button)||!check())return;
     close();edit(id);
    };
    row.append(button);
   }
   list.append(row);
  }
  if(!list.childElementCount){
   const empty=document.createElement('p');
   empty.setAttribute('role','status');empty.textContent='검색 결과가 없습니다.';
   list.append(empty);
  }
 }
 search.addEventListener('compositionstart',()=>{composing=true},{signal});
 search.addEventListener('compositionend',()=>{composing=false;filter()},{signal});
 search.oninput=filter;
 panel.oncancel=e=>{e.preventDefault();if(!composing)close()};
 panel.querySelector('[data-picker-cancel]').onclick=close;
 add.onclick=()=>{if(create&&check()){close();create()}};
 panel.onkeydown=e=>{
  e.stopPropagation();
  if(composing||e.isComposing||e.keyCode===229)return;
  if(e.key==='Escape'){e.preventDefault();close();return}
  if(e.key==='Tab'){
   const items=panel.querySelectorAll('input,button:enabled');
   const first=items[0],last=items[items.length-1];
   if(e.shiftKey?e.target===first:e.target===last){
    e.preventDefault();(e.shiftKey?last:first).focus();
   }
   return;
  }
  if(e.key==='Enter'&&(e.target===search||e.repeat)){e.preventDefault();return}
  if(e.target===search||!['ArrowDown','ArrowUp','Home','End'].includes(e.key))return;
  e.preventDefault();
  const items=[...list.querySelectorAll(e.target.matches('[data-voxel-edit]')?'[data-voxel-edit]':'[data-part-choice]')];
  if(!items.length)return;
  const i=items.indexOf(e.target),n=items.length;
  const next=e.key==='Home'?0:e.key==='End'?n-1:e.key==='ArrowDown'?(i+1)%n:i<=0?n-1:i-1;
  items[next].focus();
 };
 panel.onkeyup=e=>e.stopPropagation();
 // Native top layer keeps the underlying wardrobe and its Save button inert.
 const r=anchor.getBoundingClientRect(),width=Math.min(Math.max(280,r.width),innerWidth-20);
 const below=innerHeight-r.bottom-10,above=r.top-10;
 const height=Math.min(390,innerHeight-24,Math.max(180,below,above));
 const top=below>=Math.min(height,220)?r.bottom+4:Math.max(10,r.top-height-4);
 Object.assign(panel.style,{width:width+'px',maxHeight:height+'px',
  left:Math.max(10,Math.min(r.left,innerWidth-width-10))+'px',top:Math.min(top,innerHeight-height-10)+'px'});
 document.body.append(panel);anchor.setAttribute('aria-expanded','true');
 panel.showModal();filter();
 list.querySelector('[aria-pressed=true]')?.focus();
 panel.onclick=e=>{
  if(e.target!==panel)return;
  const rect=panel.getBoundingClientRect();
  if(e.clientX<rect.left||e.clientX>=rect.right||e.clientY<rect.top||e.clientY>=rect.bottom){
   e.preventDefault();close();
  }
 };
 window.addEventListener('resize',close,{signal});
 window.addEventListener('storage',check,{signal});
 document.addEventListener('scroll',e=>{if(!panel.contains(e.target))close()},{capture:true,signal});
 return close;
}

// A personal part and a fitting are saved separately. Editing an existing
// part replaces a single library entry, never the outfits that refer to it.
export function createWardrobe({button,scope,identity,members,visible,canSave,changed,notify}){
 const V=globalThis.ConfectoryVoxelModel;
 const key=id=>'confectory-office-wardrobe-v1:'+JSON.stringify([scope,identity,id]);
 const partsKey='confectory-office-parts-v1:'+JSON.stringify([scope,identity]);
 let dialog,preview,selected,signature,editor,personal,closePicker;
 let wardrobeRevision=0;
 // Inspect only this viewer's saved outfits in this workspace. No roster
 // expansion: even a currently absent wearer keeps its stable part link.
 const outfitPrefix='confectory-office-wardrobe-v1:'+JSON.stringify([scope,identity]).slice(0,-1)+',';
 // Imported new parts and the one fitting that references them must
 // survive or fail as one setItem. Keep legacy per-member keys readable
 // unless this library already has a newer record (including a reset).
 function outfitRaw(id,parts){
  return parts.outfits?.has(id)?parts.outfits.get(id):localStorage.getItem(key(id));
 }
 function serialize(data,outfits){
  const raw=JSON.stringify(outfits?.size?{...data,outfits:[...outfits]}:data);
  if(raw.length>2000000)throw Error('library limit');
  return raw;
 }
 function checkWearers(id,assets){
  try{
   const refs=[],parts=library();
   if(parts.invalid)return null;
   const ids=new Set(parts.outfits.keys());
   for(let i=0;i<localStorage.length;i++){
    const k=localStorage.key(i);
    if(!k?.startsWith(outfitPrefix))continue;
    const helperId=JSON.parse(k.slice('confectory-office-wardrobe-v1:'.length))[2];
    if(typeof helperId!=='string'||k!==key(helperId))continue;
    ids.add(helperId);
   }
   for(const helperId of ids){
    const k=key(helperId),raw=outfitRaw(helperId,parts);
    if(raw===null)continue;
    if(!raw||raw.length>2048)return null;
    const value=JSON.parse(raw);
    if(!Object.values(value.equipment).includes(id))continue;
    if(!wardrobeParts({id:helperId},assets).resolve(value))return null;
    refs.push([k,raw]);
   }
   refs.sort(([a],[b])=>a<b?-1:a>b?1:0);
   return JSON.stringify(refs);
  }catch{return null}
 }

 const cache=new Map();
 function library(){
  let raw;
  try{raw=localStorage.getItem(partsKey)}catch{return {assets:[],invalid:true}}
  if(personal&&raw===personal.raw)return personal;
  let data;
  const outfits=new Map();
  try{
   if(raw===null)data={assets:[]};
   else if(raw.length<=2000000){
    const parsed=JSON.parse(raw);
    if(parsed?.outfits!==undefined){
     if(!Array.isArray(parsed.outfits))throw Error();
     for(const row of parsed.outfits){
      if(!Array.isArray(row)||row.length!==2||typeof row[0]!=='string'||outfits.has(row[0])||
         row[1]!==null&&(typeof row[1]!=='string'||row[1].length>2048))throw Error();
      outfits.set(row[0],row[1]);
     }
    }
    data=V.normalizeLibrary(parsed);
   }
  }catch{}
  const valid=data?.assets.every(a=>/^personal:[a-f0-9-]{36}$/.test(a.id));
  // A stable ID can now resolve to new geometry. Invalidate the rendered
  // cast without putting voxels in a Helper, its observation or outfit JSON.
  if(personal&&valid){
   const old=new Map(personal.assets.map(a=>[a.id,a]));
   if(data.assets.some(a=>old.has(a.id)&&V.assetSignature(old.get(a.id))!==V.assetSignature(a)))wardrobeRevision++;
  }
  personal={raw,outfits:valid?outfits:new Map(),assets:valid?data.assets:[],invalid:!valid};
  cache.clear();
  return personal;
 }
 function read(helper,parts){
  let raw;
  try{raw=outfitRaw(helper.id,parts)}catch{return {unavailable:true}}
  if(raw===null)return {raw};
  const known=cache.get(helper.id);
  if(known?.raw===raw&&known.parts===parts)return known;
  try{
   if(raw.length<=2048){
    const value=JSON.parse(raw);
    const {base,resolve}=wardrobeParts(helper,parts.assets);
    const config=resolve(value);
    if(config){
     const entry={raw,parts,value:wardrobeSelection(config,base)};
     cache.set(helper.id,entry);
     return entry;
    }
   }
  }catch{}
  return {raw,missing:true};
 }
 function project(source){
  const skins=Object.create(null),parts=library();
  for(const helper of source.helpers){
   const saved=read(helper,parts).value;
   if(saved)skins[helper.id]=saved;
  }
  return {...source,skins,wardrobeRevision};
 }
 function close(){
  if(!dialog)return;
  closePicker?.();editor?.close();editor=null;
  preview?.dispose();preview=null;selected=null;
  dialog.close();dialog.remove();dialog=null;
 }
 const roster=()=>visible()?members():[];
 const fingerprint=rows=>JSON.stringify(rows.map(h=>[h.id,h.title]));
 function refresh(){
  const rows=roster();
  button.disabled=!rows.length;
  button.title=rows.length?'이 브라우저의 도우미 외형':'관측 중인 도우미가 없습니다.';
  if(dialog&&signature!==fingerprint(rows))close();
  for(const id of cache.keys())if(!rows.some(h=>h.id===id))cache.delete(id);
 }
 function open(){
  const rows=roster();
  if(!rows.length||dialog)return;
  signature=fingerprint(rows);
  dialog=document.createElement('dialog');
  dialog.className='office-wardrobe';dialog.setAttribute('aria-label','도우미 옷장');
  dialog.innerHTML=`<header><strong>도우미 옷장</strong><button type="button" data-wardrobe-cancel>취소</button></header>
    <p>이 브라우저의 내 작업실에서만 도우미와 소속 Worker의 모습이 바뀝니다.</p>
    <div class="wardrobe-members"></div><section hidden>
    <div><div class="wardrobe-preview"></div>
    <div class="wardrobe-view">
      <button type="button" data-voxel-turn="0">앞</button>
      <button type="button" data-voxel-turn="${Math.PI}">뒤</button>
      <select data-voxel-pose aria-label="미리보기 동작">${poseOptions()}</select>
    </div></div><div>
      <div class="wardrobe-body">
       <label>체형<select data-voxel-model><option value="classic">기본</option><option value="slim">슬림</option></select></label>
       <label>피부<input type="color" data-voxel-body-color="skin"></label>
       <label>눈<input type="color" data-voxel-body-color="eyes"></label>
      </div>
      <div class="wardrobe-slots"></div>
      <button type="button" data-voxel-import>부품 파일 가져오기</button>
      <button type="button" data-character-import>외형 가져오기</button>
      <button type="button" data-character-export title="미리보기의 체형·색과 착용 부품만 파일에 담습니다.">외형 내보내기</button>
      <input type="file" data-character-file accept=".json,application/json" hidden>
      <input type="file" data-voxel-file accept=".json,application/json" hidden>
    </div></section>
    <p role="status"></p><footer hidden>
    <button type="button" data-wardrobe-undo disabled title="Ctrl/⌘ Z">↶ 되돌리기</button>
    <button type="button" data-wardrobe-redo disabled title="Ctrl/⌘ Shift Z">↷ 다시 실행</button>
    <button type="button" data-wardrobe-reset>기존 모습으로</button>
    <button type="button" data-wardrobe-save>내 화면에 저장</button></footer>`;
  const find=s=>dialog.querySelector(s);
  const status=message=>find('[role=status]').textContent=message;
  find('[data-wardrobe-cancel]').onclick=close;
  // The file input bubbles its own cancel when the OS chooser is dismissed.
  dialog.oncancel=e=>{if(e.target===dialog){e.preventDefault();close()}};
  dialog.onkeydown=e=>e.stopPropagation();
  for(const row of rows){
   const item=document.createElement('button');
   item.type='button';item.dataset.wardrobeMember=row.id;item.textContent=row.title;
   item.onclick=()=>choose(row);
   find('.wardrobe-members').append(item);
  }
  document.body.append(dialog);dialog.showModal();
  function choose(row){
   if(!dialog||selected||signature!==fingerprint(roster()))return;
   selected=row.id;
   let parts=library();
   const member={id:row.id,name:row.title},saved=read(member,parts);
   let {base,library:catalog,resolve}=wardrobeParts(member,parts.assets);
   const owner=dialog;
   let draft=saved.value;
   find('.wardrobe-members').textContent=row.title;
   find('section').hidden=false;
   const save=find('[data-wardrobe-save]'),reset=find('[data-wardrobe-reset]');
   const writable=canSave()&&!saved.unavailable;
   const fields=new Map();
   try{preview=new CharacterPreview(find('.wardrobe-preview'),member)}
   catch{status('3D 미리보기를 열 수 없습니다.');return}
   const model=find('[data-voxel-model]'),skin=find('[data-voxel-body-color=skin]'),eyes=find('[data-voxel-body-color=eyes]');
   // Never replace unresolved equipment with defaults on a body-only edit.
   const bodyInputs=[model,skin,eyes];
   const bodyLocked=()=>!writable||(saved.missing&&draft===undefined);
   function syncBody(){
    for(const input of bodyInputs)input.disabled=bodyLocked();
    model.value=draft?.model??base.model;
    const colors=draft?.colors??base.colors;
    skin.value=colors.skin;eyes.value=colors.eyes;
   }
   for(const input of bodyInputs){
    input.onchange=()=>{
     if(bodyLocked()){syncBody();return}
     change({version:1,source:'wardrobe',...draft,equipment:draft?.equipment??base.equipment,
      model:model.value,colors:{skin:skin.value,eyes:eyes.value}});
     syncBody();
    };
   }
   // An import belongs to its preview history entry, never to the live
   // library. Dropping a redo branch also releases its temporary voxels.
   const staged=new WeakMap();
   function choicesFor(value,assets=parts.assets){
    return wardrobeParts(member,[...assets,...(staged.get(value)??[])]);
   }
   function render(){
    ({library:catalog,resolve}=choicesFor(draft));
    syncBody();updateFileButton();
    const equipment=draft?.equipment??base.equipment;
    for(const [slot,input] of fields){
     input.value=equipment[slot]??'';
     input.closest('.wardrobe-row').querySelector('[data-export-part]').hidden=!parts.assets.some(a=>a.id===input.value);
     const title=options(slot).find(o=>o.id===input.value)?.title??'착용 안 함';
     input.firstElementChild.textContent=input.title=title;
     input.setAttribute('aria-label',V.labels[slot]+' · '+title);
    }
    preview.set(draft?resolve(draft):undefined);
    undo.disabled=!writable||!past.length;
    redo.disabled=!writable||!future.length;
    save.disabled=!writable||JSON.stringify(draft??null)===JSON.stringify(saved.value??null)&&!(saved.missing&&draft===null);
    reset.disabled=!writable||draft===null||!draft&&!saved.missing;
    status(!writable?'개인 저장을 사용할 수 없어 읽기 전용입니다.':
     saved.missing&&draft===undefined?'저장된 외형이나 부품을 찾을 수 없어 기존 모습으로 표시합니다. 체형과 색을 바꾸려면 먼저 기존 모습으로 초기화하세요.':
     !save.disabled?'미리보기 · 아직 저장하지 않았습니다.':draft?'저장된 모습':'기존 모습 · 부품을 선택하면 복셀 미리보기가 표시됩니다.');
   }
   const current=()=>dialog===owner&&selected===member.id&&writable&&canSave()&&signature===fingerprint(roster());
   function validCatalog(){
    if(!current())return false;
    if(library().raw===parts.raw)return true;
    status('개인 라이브러리가 바뀌었습니다. 옷장을 다시 열어 주세요.');
    return false;
   }
   // History stores only slot IDs and body settings. Never snapshot the personal
   // library, camera, project journal or a different Helper's draft here.
   const past=[],future=[];
   const undo=find('[data-wardrobe-undo]'),redo=find('[data-wardrobe-redo]');
   function change(next,incoming=staged.get(draft)){
    if(editor||closePicker||!validCatalog())return;
    if(next){
     const config=incoming?wardrobeParts(member,[...parts.assets,...incoming]).resolve(next):resolve(next);
     if(!config){status('체형과 착용 부품 또는 복셀 한도를 확인해 주세요.');return}
     next=wardrobeDraft(config,base);
     if(incoming?.length)staged.set(next,incoming);
    }
    if(JSON.stringify(next)===JSON.stringify(draft))return;
    past.push(draft);
    if(past.length>20)past.shift();
    future.length=0;
    draft=next;render();
   }
   function restore(backward){
    const from=backward?past:future,to=backward?future:past;
    if(editor||closePicker||!from.length||!validCatalog())return;
    const next=from.at(-1);
    if(next&&!choicesFor(next).resolve(next)){status('이전 착용 부품을 찾을 수 없습니다.');return}
    const focus=document.activeElement;
    to.push(draft);draft=from.pop();render();
    if((focus===undo||focus===redo)&&focus.disabled)(backward?redo:undo).focus({preventScroll:true});
   }
   undo.onclick=()=>restore(true);
   redo.onclick=()=>restore(false);
   dialog.addEventListener('keydown',e=>{
    if(e.defaultPrevented||e.isComposing||e.keyCode===229||e.altKey||
       !(e.ctrlKey||e.metaKey)||e.key.toLowerCase()!=='z'||
       e.target.closest('input,textarea,select,[contenteditable]'))return;
    e.preventDefault();restore(!e.shiftKey);
   });
   for(const face of dialog.querySelectorAll('[data-voxel-turn]')){
    face.onclick=()=>preview.turn(Number(face.dataset.voxelTurn));
   }
   find('[data-voxel-pose]').onchange=e=>{preview.pose=e.target.value};
   const file=find('[data-voxel-file]'),openFile=find('[data-voxel-import]');
   const outfit=find('[data-character-file]'),load=find('[data-character-import]'),downloadOutfit=find('[data-character-export]');
   let reading=false;
   const canImport=()=>!editor&&!closePicker&&!parts.invalid&&!bodyLocked()&&validCatalog();
   function updateFileButton(){
    openFile.disabled=load.disabled=reading||parts.invalid||bodyLocked();
    downloadOutfit.disabled=openFile.disabled||!draft;
   }
   downloadOutfit.onclick=()=>{
    if(draft&&!reading&&canImport())downloadCharacter(resolve(draft),member.name||'helper');
   };
   load.onclick=()=>{if(!reading&&canImport())outfit.click()};
   outfit.onchange=async()=>{
    const entry=outfit.files[0];
    outfit.value='';
    if(!entry||reading||!canImport())return;
    const start=draft;
    reading=true;updateFileButton();
    try{
     if(entry.size>1500000){status('복셀 파일은 1.5MB 이하로 선택하세요.');return}
     const bytes=await entry.arrayBuffer();
     if(!canImport())return;
     if(start!==draft){status('착용 선택이 바뀌었습니다. 파일을 다시 선택하세요.');return}
     const imported=readCharacterFile(bytes,member,parts.assets);
     if(!imported){status('완성 외형 파일의 형식·연결·부품 한도를 확인하세요.');return}
     change(imported.selection,imported.added);
     status(start===draft?'현재 모습과 같습니다.':'외형 미리보기 · 내 화면에 저장하면 착용한 새 부품만 함께 추가됩니다.');
    }catch{if(current())status('외형 파일을 읽을 수 없습니다.')}
    finally{reading=false;updateFileButton()}
   };
   openFile.onclick=()=>{if(!reading&&canImport())file.click()};
   file.onchange=async()=>{
    const entry=file.files[0];
    file.value='';
    if(!entry||reading||!canImport())return;
    const start=draft;
    reading=true;updateFileButton();
    try{
     if(entry.size>1500000){status('복셀 파일은 1.5MB 이하로 선택하세요.');return}
     const asset=readPartFile(await entry.arrayBuffer());
     if(!canImport())return;
     if(start!==draft){status('착용 선택이 바뀌었습니다. 파일을 다시 선택하세요.');return}
     if(!asset){status('올바른 Confectory 복셀 부품 파일을 선택하세요.');return}
     makePart(asset.slot,asset);
    }catch{if(current())status('부품 파일을 읽을 수 없습니다.')}
    finally{reading=false;updateFileButton()}
   };
   function makePart(slot,imported=null,editId=null){
    if(editor||!validCatalog()||parts.invalid)return;
    const config=draft?resolve(draft):base;
    const editing=editId!==null;
    const target=editing&&parts.assets.find(a=>a.id===editId&&a.slot===slot);
    const wearers=editing?checkWearers(editId,parts.assets):null;
    if(editing&&(!target||wearers===null||bodyLocked())){
     status('원본과 착용 연결을 확인할 수 없어 편집할 수 없습니다.');return;
    }
    const id=editing?editId:'personal:'+crypto.randomUUID();
    // v923 openItem(fresh): work on a new ID, starting with the fitted
    // geometry when available. VoxelPartEditor deep-copies before editing.
    const original=config.assets.find(a=>a.id===config.equipment[slot]);
    const name='새 '+V.labels[slot];
    const asset=editing?target:imported?{...imported,id}:original?{...original,id,name}:V.template(slot,{
     colors:config.colors,model:config.model,hairStyle:'short',outfit:'uniform',accessory:'cap'
    },id,name);
    const fitted={version:1,source:'wardrobe',...draft,equipment:{...config.equipment,[slot]:id}};
    preview.stop();
    try{
     editor=new VoxelPartEditor(dialog,{helper:member,config,asset,editing,valid:current,
      onSave:item=>{
       if(!current()||item.id!==id||item.slot!==slot)return false;
       // Keep ordering and every other asset intact. Catalog includes
       // built-in choices, so validate the combined limit as for creation.
       const candidate=assets=>editing?assets.map(a=>a.id===id?item:a):[...assets,item];
       const next=V.normalizeLibrary(candidate(parts.assets));
       if(!next||!V.normalizeLibrary(candidate(catalog.assets))){
        editor.status('부품 수 또는 전체 복셀 한도를 초과했습니다.');return false;
       }
       const updated=choicesFor(draft,next.assets);
       if(imported&&!updated.resolve(fitted)){
        editor.status('현재 착용 부품과 함께 적용할 수 없습니다.');return false;
       }
       if(editing){
        if(checkWearers(id,next.assets)!==wearers||
           [draft,...past,...future].some(value=>value?.equipment[slot]===id&&!choicesFor(value,next.assets).resolve(value))){
         editor.status('착용 연결이 바뀌었거나 함께 착용할 수 없습니다. 원본은 변경하지 않았습니다.');return false;
        }
       }
       let raw;
       try{
        raw=serialize(next,parts.outfits);
        if(localStorage.getItem(partsKey)!==parts.raw||(editing&&outfitRaw(member.id,parts)!==saved.raw)){
         editor.status('다른 창에서 라이브러리가 바뀌었습니다. 옷장을 다시 열어 주세요.');return false;
        }
        localStorage.setItem(partsKey,raw);
       }catch{editor.status('저장하지 못했습니다. 편집한 부품을 유지합니다.');return false}
       parts={...parts,raw,assets:next.assets};
       ({library:catalog,resolve}=updated);
       return true;
      },
      onClose:added=>{
       editor=null;preview.start();
       if(added&&editing){
        render();changed();
        status('개인 부품 원본을 저장했습니다. 이 부품을 착용한 모든 도우미의 내 화면에 반영됩니다.');
       }else if(added&&imported){
        change(fitted);
        status('새 부품을 내 라이브러리에 저장했습니다. 착용은 미리보기 중입니다.');
       }else if(added)status('내 라이브러리에 추가했습니다. '+V.labels[slot]+' 목록에서 선택하고 내 화면에 저장하세요.');
      }
     });
     if(imported)editor.status('가져온 부품입니다. 내 라이브러리에 저장하면 새 부품으로 추가하고 착용을 미리 봅니다.');
    }catch{preview.start();status('복셀 편집기를 열지 못했습니다.')}
   }
   function options(slot){
    const entries=[{id:'',name:'',title:'착용 안 함'}];
    for(const asset of catalog.assets)if(asset.slot===slot){
     const i=parts.assets.indexOf(asset);
     const title=i<0?(staged.get(draft)?.includes(asset)?'미리보기 · ':'')+asset.name:'내 부품 '+(i+1)+' · '+asset.name;
     entries.push({id:asset.id,name:asset.name,title,personal:i>=0});
    }
    return entries;
   }
   for(const slot of V.slots){
    const label=document.createElement('label'),field=document.createElement('button');
    label.textContent=V.labels[slot];label.append(field);field.dataset.wardrobeSlot=slot;
    field.type='button';field.disabled=!writable;field.className='voxel-part-combobox';
    field.setAttribute('aria-haspopup','dialog');field.setAttribute('aria-expanded','false');
    field.innerHTML='<span></span><span aria-hidden="true">⌄</span>';
    const row=document.createElement('div'),make=document.createElement('button');
    row.className='wardrobe-row';make.type='button';make.dataset.makePart=slot;
    make.textContent='제작';make.setAttribute('aria-label',V.labels[slot]+' 제작');
    make.disabled=!writable||parts.invalid;
    make.title='선택한 부품을 바탕으로 새로 만듭니다. 미착용 부위는 기본 모양으로 시작합니다.';
    if(parts.invalid)make.title='개인 라이브러리를 읽을 수 없어 새 부품을 추가할 수 없습니다.';
    make.onclick=()=>makePart(slot);
    const download=document.createElement('button');
    download.type='button';download.dataset.exportPart=slot;
    download.textContent='내보내기';
    download.setAttribute('aria-label',V.labels[slot]+' 부품 파일 내보내기');
    download.onclick=()=>{
     if(editor||closePicker||!validCatalog())return;
     const asset=parts.assets.find(a=>a.slot===slot&&a.id===draft?.equipment[slot]);
     if(asset)downloadPart(asset);
    };
    download.disabled=!writable;
    fields.set(slot,field);row.append(label,make,download);find('.wardrobe-slots').append(row);
    field.onclick=()=>{
     if(closePicker||editor||!validCatalog())return;
     closePicker=partPicker({
      anchor:field,label:V.labels[slot],choices:options(slot),valid:validCatalog,
      closed:()=>{closePicker=null},
      create:make.disabled?null:()=>makePart(slot),
      edit:make.disabled||bodyLocked()?null:id=>makePart(slot,null,id),
      wear:id=>{
       const next={version:1,source:'wardrobe',...draft,equipment:{...(draft?.equipment??base.equipment),[slot]:id||null}};
       change(next);
      }
     });
    };
   }
   find('footer').hidden=false;
   // Distinguish an untouched missing reference from a deliberate reset.
   reset.onclick=()=>change(saved.raw===null?undefined:null);
   save.onclick=()=>{
    if(editor||closePicker||!current()||save.disabled)return;
    if(draft&&!resolve(draft))return;
    try{
     if(outfitRaw(member.id,parts)!==saved.raw||localStorage.getItem(partsKey)!==parts.raw){status('다른 창에서 모습이 바뀌었습니다. 옷장을 다시 열어 주세요.');return}
     const added=(staged.get(draft)??[]).filter(a=>draft.equipment[a.slot]===a.id);
     if(added.length||parts.outfits?.has(member.id)){
      const next=V.normalizeLibrary([...parts.assets,...added]);
      if(!next||!V.normalizeLibrary(wardrobeParts(member,next.assets).library.assets)||
         draft&&!wardrobeParts(member,next.assets).resolve(draft))throw Error('invalid outfit');
      const outfits=new Map(parts.outfits);
      outfits.set(member.id,draft?JSON.stringify(draft):null);
      localStorage.setItem(partsKey,serialize(next,outfits));
     }else if(draft)localStorage.setItem(key(member.id),JSON.stringify(draft));
     else localStorage.removeItem(key(member.id));
    }catch{status('개인 외형을 저장하지 못했습니다. 미리보기를 유지합니다.');return}
    close();changed();notify('내 작업실에 외형을 저장했습니다.');
   };
   render();fields.get('hair').focus();
  }
 }
 button.onclick=open;
 return {project,refresh,close,dispose(){close();cache.clear();button.onclick=null;button.disabled=true}};
}
