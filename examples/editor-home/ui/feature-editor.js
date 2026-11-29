import {browserIconMarkup} from './browser-data.js';
import {openGlyphPopover} from './glyph-popover.js';
import {captureMixedCell} from './mixed-declaration.js';
// Original v508 feature frame over versioned, owned declaration draft contracts.
import {createFunctionPresentation,openFunctionSignatureEditor} from './element-functions.js';
import {createFeatureAuthoring} from './feature-authoring.js';
import {createElementAuthorSurface} from './element-author-surface.js';
export async function savePrimaryDescription(api,info,cells,owns){
  const applicable=()=>{const draft=api.current.draft,ids=draft?.creationReviewIds;
   return draft?.id===info.id&&!draft.reviewGroupKind&&(!ids?.length||
    ids.length===2&&ids.includes(info.id)&&ids.includes(api.current.namespace+'::ProjectManifest'));};
  if(!applicable()||cells.length!==1||cells[0][1].kind!=='description')return false;
  if(api.dirty||api.otherPending?.([info.id],{map:api.ownerInputs,cells}))throw Error('같은 기능의 미적용 입력을 먼저 처리해 주세요. 입력은 유지됩니다.');
  const [key,cell]=cells[0];
  const alive=()=>owns()&&applicable()&&api.ownerInputs.get(key)===cell;
  async function call(endpoint,input){
   for(let attempt=0;attempt<3;attempt++){
    await api.view.update();
    if(!alive())throw Error('저장 중 입력이 바뀌었습니다. 입력은 유지됩니다.');
    try{return await api.view.call(endpoint,input);}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}
   }
  }
  // Description does not require a slot inventory. Keep publication in
  // the ordinary Review flow, including creation groups.
  if(info.description!==cell.text||!info.descriptionDefined){
   if(cell.hash!==info.textHash||cell.revision!==info.revision)throw Error('기능 원본이 바뀌었습니다. 입력은 유지됩니다.');
   await call('editDescription',{id:info.id,revision:info.revision,hash:info.textHash,value:cell.text});
  }
  await call('saveDraft',{});
  if(!alive())throw Error('저장 중 입력이 바뀌었습니다. 입력은 유지됩니다.');
  api.ownerInputs.delete(key);
  api.persist();
  return true;
 }
export function createFeatureEditors(api,resetDeclarationHeader){
 const {$,$$,esc,inputs}=api,short=id=>id?.split('::').at(-1)||'Root';
 const author=createFeatureAuthoring(api),moduleAuthors=new Map();
 function moduleAuthor({slot,id,mode='properties'}){const scope=api.current.projectId,row=api.current.editorViews?.find(r=>r.view===slot&&r.id===id&&r.mode===mode),key=scope+'|'+slot+'|'+id+'|'+mode+'|'+(row?.authorBinding||'restore');if(!moduleAuthors.has(key))moduleAuthors.set(key,createFeatureAuthoring(createElementAuthorSurface(api,{scope,slot,id,mode})));return moduleAuthors.get(key);}
 function activeAuthor(meta){return meta?.moduleAuthor?moduleAuthor({slot:meta.authorView,id:meta.slotOwner}):author;}
 const presentation=createFunctionPresentation({$,$$,esc,name:short});
 const cacheKey=(scope,id)=>scope+'|primary|'+id,pending=(scope,id)=>inputs.get(cacheKey(scope,id))||{};
 const label=t=>({long:'정수',int:'정수',double:'실수',float:'실수',bool:'조건',string:'글자',void:'없음'})[t.replace(/\[\]$/,'')]||short(t);
 const display=t=>label(t)+(t.endsWith('[]')?' 여러 개':'');
 function record(scope,info,section,value){const key=cacheKey(scope,info.id),cache=pending(scope,info.id),prior=cache[section];cache[section]={revision:prior?.revision??info.revision,hash:prior?.hash??info.textHash,value:structuredClone(value)};inputs.set(key,cache);api.persist();return cache[section];}
 function signature(info,scope){const value=pending(scope,info.id).signature?.value||info.signature;return {args:(value?.args||value?.Args||[]).map(a=>({name:a.name??a.Name,type:a.type??a.Type,...((a.mode??a.Mode)?{mode:a.mode??a.Mode}:{})})),return:value?.return??value?.Return??'void'};}
 const argumentText=names=>JSON.stringify(Object.fromEntries(Object.entries(names).sort(([a],[b])=>a<b?-1:a>b?1:0)));
 function argumentNames(scope,info){const text=api.ownerInputs.get(ownerPrefix(scope,info.id)+'function-argument-names')?.text??info.values?.editorArgumentNames??'{}';if(typeof text!=='string'||text.length>65536)throw Error('핀 표시명 원본을 확인해 주세요.');const names=JSON.parse(text);const args=(info.signature?.args||info.signature?.Args||[]).map(a=>a.name??a.Name);if(!names||typeof names!=='object'||Array.isArray(names)||Object.keys(names).length>64||Object.entries(names).some(([key,value])=>!args.includes(key)||typeof value!=='string'||!value||value.length>60||value!==value.trim()||/\p{Cc}/u.test(value)))throw Error('핀 표시명 원본을 확인해 주세요.');return names;}
 function returnName(scope,info){const value=api.ownerInputs.get(ownerPrefix(scope,info.id)+'function-return-name')?.text??info.values?.editorReturnName;return typeof value==='string'&&value.length>=1&&value.length<=60&&value===value.trim()&&!/\p{Cc}/u.test(value)?value:'결과';}
 const ownerPrefix=(scope,id)=>scope+'|'+id+'|element|',ownerCells=(scope,id)=>[...api.ownerInputs].filter(([key])=>key.startsWith(ownerPrefix(scope,id))),ownerMode=(scope,id)=>ownerCells(scope,id).length>0||author.hasOwnerAttempt(id);
 const metaSnapshot=(scope,id)=>({cells:structuredClone(ownerCells(scope,id)),legacy:structuredClone(inputs.get(cacheKey(scope,id)))});
 function restoreMeta(scope,id,saved,expected){const same=(a,b)=>JSON.stringify(a)===JSON.stringify(b),from=new Map(expected.cells),to=new Map(saved.cells),changed=[...new Set([...from.keys(),...to.keys()])].filter(key=>!same(from.get(key),to.get(key))),legacyChanged=!same(saved.legacy,expected.legacy);if(changed.some(key=>!key.startsWith(ownerPrefix(scope,id))||!same(api.ownerInputs.get(key),from.get(key)))||legacyChanged&&!same(inputs.get(cacheKey(scope,id)),expected.legacy))throw Error('이후 입력이 바뀌었어요. 현재 입력은 유지됩니다.');for(const key of changed)if(to.has(key))api.ownerInputs.set(key,to.get(key));else api.ownerInputs.delete(key);if(legacyChanged){if(saved.legacy)inputs.set(cacheKey(scope,id),saved.legacy);else inputs.delete(cacheKey(scope,id));}api.persist();}
 function metaRecord(scope,info,kind,text){const key=ownerPrefix(scope,info.id)+kind,prior=api.ownerInputs.get(key);api.ownerInputs.set(key,{kind,text,revision:prior?.revision??info.revision,hash:prior?.hash??info.textHash});api.persist();}
 async function savePresentation(w,info,owns,complete=false){
  if(Object.keys(pending(w.featureScope,info.id)).length)throw Error('다른 기능 입력을 먼저 확인해 주십시오. 입력은 유지됩니다.');
  let recovered=false;if(author.hasOwnerAttempt(info.id)){const result=await author.recoverOwnerEditsInWork(info.id,owns);recovered=result?.settled===true;}
  if(!recovered){
   const cells=ownerCells(w.featureScope,info.id);
   if(!cells.length)throw Error('저장할 표시 입력을 확인해 주십시오.');
   if(author.hasOwnerAttempt(info.id)||!await savePrimaryDescription(api,info,cells,owns)){
    if(cells.some(([,v])=>!['icon','description','function-argument-names','function-return-name'].includes(v.kind)||v.hash!==info.textHash))throw Error('기능 원본이 바뀌었습니다. 입력은 유지됩니다.');
    await author.saveOwnerEditsInWork(info.id,{request:{id:info.id,hash:info.textHash,changes:cells.map(([,value])=>captureMixedCell(value,info,api.valueJson))},cells},owns);
   }
  }
  await rpc('inspectDeclaration',{id:info.id},owns);w.featureMetaUndo=[];w.featureMetaRedo=[];show(api.current.declaration,true);if(ownerCells(w.featureScope,info.id).length)throw Error('저장 후 새 입력은 보존했습니다. 새 저장으로 확인해 주십시오.');
  if(complete)for(let attempt=0;attempt<3;attempt++){await api.view.update();if(!owns())throw Error('기능 편집 대상이 바뀌었습니다.');try{await api.reviewPrepared(info.id);break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}
 }
 const descriptionOnly=(scope,id)=>{const cells=Object.entries(pending(scope,id)),value=cells[0]?.[1]?.value;return cells.length===1&&cells[0][0]==='properties'&&value&&typeof value.description==='string'&&Object.keys(value).length===1;};
 function adoptDescription(w,info){
  const scope=w.featureScope,cache=pending(scope,info.id),cell=cache.properties;
  if(!descriptionOnly(scope,info.id)||ownerMode(scope,info.id))throw Error('다른 기능 입력을 먼저 확인해 주십시오. 입력은 유지됩니다.');
  if(api.dirty)throw Error('소스의 미적용 입력을 먼저 처리해 주십시오.');
  if(cell.revision!==info.revision||cell.hash!==info.textHash)throw Error('기능 원본이 바뀌었습니다. 입력은 유지됩니다.');
  api.ownerInputs.set(ownerPrefix(scope,info.id)+'description',{kind:'description',text:cell.value.description,revision:cell.revision,hash:cell.hash});
  delete cache.properties;if(!Object.keys(cache).length)inputs.delete(cacheKey(scope,info.id));api.persist();
 }
 function reset(w){if(!w?.featureHeader)return;w.featureClose?.();presentation.cleanup(w);for(const b of $$('[data-feature-action]',w.el))b.remove();const row=$(':scope>.object-header>.row',w.el);if(row)w.featureHeader.append(row);w.el.querySelector(':scope>.object-header')?.replaceWith(w.featureHeader);w.featureHeader=null;w.featureStamp=null;w.featureGeneration=(w.featureGeneration||0)+1;w.el.classList.remove('object-editor','feature-object-editor');api.setupWindowDrag?.(w);}
 function fail(w,error){const target=$('[data-feature-error]',w.body);if(target)target.textContent=error.message||String(error);}
 async function rpc(endpoint,payload,owns){for(let n=0;n<3;n++){if(!owns())throw Error('기능 편집 대상이 바뀌었습니다. 입력은 유지됩니다.');await api.view.update();if(!owns())throw Error('기능 편집 대상이 바뀌었습니다. 입력은 유지됩니다.');try{return await api.view.call(endpoint,payload);}catch(e){if(e.message!=='stale_revision'||n===2)throw e;}}}
 function editSignature(w,info,anchor){
  w.featureClose?.();const attempt=author.hasOwnerAttempt(info.id),scope=w.featureScope,generation=w.featureGeneration,before={signature:pending(scope,info.id).signature,properties:pending(scope,info.id).properties},contract=signature(info,scope),cells=ownerCells(scope,info.id),labels=argumentNames(scope,info),initialReturnName=returnName(scope,info),initialDescription=api.ownerInputs.get(ownerPrefix(scope,info.id)+'description')?.text??before.properties?.value?.description??info.description??'';
  const owns=()=>api.current.projectId===scope&&api.windows.get(w.key)===w&&w.featureGeneration===generation&&w.meta.id===info.id&&w.el.isConnected&&!w.el.hidden&&anchor.isConnected;
  w.featureClose=openFunctionSignatureEditor({api,w,anchor,title:short(info.id),contract,initialDescription,initialArgumentNames:before.signature?undefined:labels,initialReturnName:before.signature?undefined:initialReturnName,owns,commit(next,description,mapping,returnName,nativeTypes,names){
   const now=pending(scope,info.id),current=ownerCells(scope,info.id);if(now.signature!==before.signature||now.properties!==before.properties||current.length!==cells.length||cells.some(([key,value])=>api.ownerInputs.get(key)!==value))throw Error('다른 입력이 바뀌었습니다. 창을 닫고 다시 확인해 주세요.');
   const changed=JSON.stringify(next)!==JSON.stringify(contract),named=names!==undefined&&argumentText(names)!==argumentText(labels),returned=returnName!==undefined&&returnName!==initialReturnName;
   if(changed&&(named||returned||cells.length||attempt))throw Error('표시 편집과 native 계약 변경은 각각 저장해 주세요. 현재 입력은 유지됩니다.');
   if(changed&&Object.keys(labels).some(name=>!next.args.some(arg=>arg.name===name)))throw Error('해당 인자의 표시 이름을 먼저 초기화하고 저장한 뒤 native 계약을 변경해 주세요. 입력은 유지됩니다.');
   if(named||returned||cells.length){
    if(before.signature||Object.keys(now).some(key=>key!=='properties')||before.properties&&Object.keys(before.properties.value).some(key=>key!=='description'))throw Error('기존 계약 입력을 먼저 확인해 주세요. 입력은 유지됩니다.');
    const snapshot=metaSnapshot(scope,info.id);if(before.properties){metaRecord(scope,info,'description',before.properties.value.description);delete now.properties;if(!Object.keys(now).length)inputs.delete(cacheKey(scope,info.id));}
    if(named)metaRecord(scope,info,'function-argument-names',argumentText(names));if(returned)metaRecord(scope,info,'function-return-name',returnName);if(description!==initialDescription)metaRecord(scope,info,'description',description);
    w.featureMetaUndo??=[];w.featureMetaUndo.push({before:snapshot,after:metaSnapshot(scope,info.id)});w.featureMetaRedo=[];api.persist();show(info,true);return;
   }
   if(changed)record(scope,info,'signature',next);if(description!==initialDescription)record(scope,info,'properties',{...(before.properties?.value||{}),description});show(info,true);
  }});
 }

 function show(info,force=false){
  if(!info||info.kind!=='function')return;
  const scope=api.current.projectId,key=cacheKey(scope,info.id),stamp=JSON.stringify(info),old=api.windows.get('declaration');
  if(old?.featureScope===scope&&old.featureStamp===stamp&&!force)return old;
  const w=api.openWindow('declaration',short(info.id),460,510,{refresh:!!old});
  // Opening can recover a detached window with another declaration's header.
  resetDeclarationHeader(w);
  delete w.meta.declarationStamp;
  w.featureClose?.();w.elementClosePopover?.();w.featureGlyphEvents?.abort();presentation.cleanup(w);
  if(w.featureScope!==scope||w.meta.id!==info.id){w.featureGeneration=(w.featureGeneration||0)+1;w.featureMetaUndo=[];w.featureMetaRedo=[];}
  w.featureScope=scope;w.meta.id=info.id;w.title=short(info.id);w.el.setAttribute('aria-label',w.title);w.featureStamp=stamp;w.el.classList.add('object-editor','feature-object-editor');
  if(!w.featureHeader){w.featureHeader=w.el.querySelector(':scope>.window-title');const header=document.createElement('div');header.className='object-header window-title has-object-parent';header.innerHTML='<div class="object-icon-control"><span class="obj-icon">◇</span><button class="object-icon-edit" type="button" aria-label="아이콘 편집">편집</button></div><div class="object-title-info"></div>';header.append(w.featureHeader.querySelector('.row'));w.featureHeader.replaceWith(header);api.setupWindowDrag?.(w);}
  $('.object-title-info',w.el).innerHTML='<div class="object-parent-reference"><small>부모</small><button type="button" class="'+(info.parent?'object-parent-open':'object-parent-empty')+'">'+(info.parent?'<span aria-hidden="true">◇</span><strong>'+esc(short(info.parent))+'</strong>':'Root')+'</button><button type="button" class="object-parent-change" aria-label="부모 변경">↔</button></div><div class="object-title-name-line"><h2 class="object-title-name">'+esc(short(info.id))+'</h2><button type="button" class="object-info-button" aria-label="객체 정보"><svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="4" r="1" fill="currentColor"/><path d="M8 7v5" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/></svg></button></div>';
  $('.object-icon-control>.obj-icon',w.el).innerHTML=browserIconMarkup({kind:'function',icon:api.ownerInputs.get(ownerPrefix(scope,info.id)+'icon')?.text??info.values?.editorIcon??'◇'},esc);
  const names=argumentNames(scope,info),pin=arg=>({...arg,name:Object.hasOwn(names,arg.name)?names[arg.name]:arg.name}),sig=signature(info,scope),method={description:api.ownerInputs.get(ownerPrefix(scope,info.id)+'description')?.text??pending(scope,info.id).properties?.value?.description??info.description??'',inputs:sig.args.filter(a=>a.mode!=='out').map(pin),outputs:[...sig.args.filter(a=>['out','ref'].includes(a.mode)).map(pin),...(sig.return==='void'?[]:[{name:returnName(scope,info),type:sig.return}])]};w.body.innerHTML='<div class="window-content"><section class="object-schema feature-definition standalone-feature-definition">'+presentation.functionFlowMarkup(method,{objectId:info.id})+presentation.functionWritingActionsMarkup({})+'<div data-registered-provider-list>'+((info.relations?.edges||[]).filter(row=>row.role==='provide'&&row.function!==info.id).map(row=>'<p class="small">'+esc(row.function)+' → '+esc(row.target)+'</p>').join(''))+'</div><button type="button" class="secondary" data-operation data-registered-provider>등록 팩 구현 지정</button><div data-owned-object-use-list>'+((info.relations?.edges||[]).filter(row=>row.role==='use'&&row.kind==='object').map(row=>'<p class="small">'+esc(row.target)+'</p>').join(''))+'</div><button type="button" class="secondary" data-operation data-owned-object-use>프로젝트 객체 참조</button></section><p class="property-error" data-feature-error role="alert"></p></div>';
  const generation=w.featureGeneration,owns=()=>api.current.projectId===scope&&api.windows.get(w.key)===w&&w.featureGeneration===generation&&w.meta.id===info.id&&api.current.draft?.id===info.id;
  $('[data-owned-object-use]',w.body).onclick=async()=>{
   await api.whenIdle?.();if(!owns()||api.dirty||Object.keys(pending(scope,info.id)).length||ownerMode(scope,info.id))return api.toast('기존 기능 입력을 먼저 저장하거나 취소해 주세요.');
   api.modal('프로젝트 객체 참조','<form><label>객체 ID<input data-owned-object-id required placeholder="Project::Object"></label><p class="small">확정된 직접 소유 객체를 이 기능의 참조로 연결합니다. 기존 원본은 확정 전까지 변경되지 않습니다.</p><p role="alert" data-owned-object-error></p><button type="submit" data-owned-object-apply>초안에 연결</button></form>',(root,close)=>{
    $('form',root).onsubmit=e=>{e.preventDefault();const objectId=$('[data-owned-object-id]',root).value.trim(),alive=()=>owns()&&root.isConnected;
     api.work(async()=>{try{if(!alive()||api.dirty||Object.keys(pending(scope,info.id)).length||ownerMode(scope,info.id))throw Error('기능 입력이 바뀌었습니다.');await rpc('editDeclaration',{id:info.id,revision:info.revision,hash:info.textHash,edit:{action:'owned-function-object-use',objectId}},alive);if(!alive())return;close();await rpc('inspectDeclaration',{id:info.id},owns);show(api.current.declaration,true);}catch(error){if(root.isConnected)$('[data-owned-object-error]',root).textContent=error.message;throw error;}},'');
    };
   });
  };
  $('[data-registered-provider]',w.body).onclick=async()=>{
   await api.whenIdle?.();
   if(!owns()||api.dirty||Object.keys(pending(scope,info.id)).length||ownerMode(scope,info.id))return api.toast('기존 기능 입력을 먼저 저장하거나 취소해 주세요.');
   api.modal('등록 팩 구현 지정','<form><label>기능 ID<input data-provider-function required placeholder="Pack::Function"></label><label>구현 ID<input data-provider-implementation required placeholder="Pack::Implementation"></label><p class="small">직접 연결된 팩의 정확한 기능과 구현 ID를 지정합니다. 확정 전에는 초안만 변경합니다.</p><p role="alert" data-provider-error></p><button type="submit" data-provider-apply>초안에 지정</button></form>',root=>{
    $('form',root).onsubmit=e=>{e.preventDefault();const functionId=$('[data-provider-function]',root).value.trim(),implementation=$('[data-provider-implementation]',root).value.trim();const alive=()=>owns()&&root.isConnected;
     api.work(async()=>{try{if(!alive()||api.dirty||Object.keys(pending(scope,info.id)).length||ownerMode(scope,info.id))throw Error('기능 입력이 바뀌었습니다.');await rpc('editDeclaration',{id:info.id,revision:info.revision,hash:info.textHash,edit:{action:'registered-function-provider',function:functionId,implementation}},alive);if(!alive())return;$('[data-close]',root).click();await rpc('inspectDeclaration',{id:info.id},owns);show(api.current.declaration,true);}catch(error){if(root.isConnected)$('[data-provider-error]',root).textContent=error.message;throw error;}},'');
    };
   });
  };
  const description=$('[data-inline-description]',w.body);description.oninput=()=>{if(!owns())return;if(ownerMode(scope,info.id))metaRecord(scope,info,'description',description.value);else record(scope,info,'properties',{...(pending(scope,info.id).properties?.value||{}),description:description.value});};presentation.setupFunctionNodeDescriptions(w,w.body);presentation.bindFunctionOutputPins(w,w.body);
  $('.object-info-button',w.el).onclick=e=>editSignature(w,info,e.currentTarget);for(const col of $$('[data-pin-side]',w.body)){col.tabIndex=0;col.onclick=()=>editSignature(w,info,col);col.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();editSignature(w,info,col);}};}
  const unsupported=()=>api.toast('이 편집 동작은 아직 연결되지 않았어요. 기존 구현과 입력은 유지됩니다.');$('.object-parent-change',w.el).onclick=unsupported;$('.object-icon-edit',w.el).onclick=e=>{if(!owns()||api.busy&&!author.hasOwnerAttempt(info.id))return;if(pending(scope,info.id).signature)return api.toast('기존 함수 계약 입력을 먼저 확인해 주세요. 입력은 유지됩니다.');openGlyphPopover({api,w,anchor:e.currentTarget,title:short(info.id),allowImage:true,value:api.ownerInputs.get(ownerPrefix(scope,info.id)+'icon')?.text??info.values?.editorIcon??'◇',alive:()=>owns()&&!w.el.hidden,onApply:text=>{const before=metaSnapshot(scope,info.id),legacy=pending(scope,info.id);if(legacy.properties){if(Object.keys(legacy.properties.value).some(key=>key!=='description'))return fail(w,Error('이전 입력을 먼저 확인해 주세요.'));metaRecord(scope,info,'description',legacy.properties.value.description);delete legacy.properties;if(!Object.keys(legacy).length)inputs.delete(key);}metaRecord(scope,info,'icon',text);w.featureMetaUndo??=[];w.featureMetaUndo.push({before,after:metaSnapshot(scope,info.id)});w.featureMetaRedo=[];show(info,true);queueMicrotask(()=>$('.object-icon-edit',w.el)?.focus({preventScroll:true}));}});};
  const glyphEvents=new AbortController();w.featureGlyphEvents=glyphEvents;w.el.addEventListener('keydown',e=>{if(!owns()||api.busy||!(e.ctrlKey||e.metaKey)||!['z','y'].includes(e.key.toLowerCase())||e.target.closest('input,textarea,[role=dialog]'))return;const redo=e.key.toLowerCase()==='y'||e.shiftKey,from=redo?w.featureMetaRedo:w.featureMetaUndo,to=redo?(w.featureMetaUndo??=[]):(w.featureMetaRedo??=[]),step=from?.at(-1);if(!step)return;e.preventDefault();e.stopImmediatePropagation();if(author.hasOwnerAttempt(info.id))return api.toast('저장 결과를 먼저 확인해 주세요. 입력은 유지됩니다.');try{restoreMeta(scope,info.id,redo?step.after:step.before,redo?step.before:step.after);}catch(error){return api.toast(error.message);}from.pop();to.push(step);show(info,true);$('.object-icon-edit',w.el)?.focus({preventScroll:true});},{capture:true,signal:glyphEvents.signal});for(const b of $$('[data-function-write-description],[data-function-write-direct]',w.body)){b.dataset.operation='feature-author-open';b.onclick=()=>beginAuthor(w,info);}$('.object-parent-open',w.el)?.addEventListener('click',()=>api.reference(info,info.parent));
  for(const b of $$('[data-feature-action]',w.el))b.remove();for(const [action,text] of [['discard','변경 취소'],['save','임시 저장'],['confirm','확정']]){const b=document.createElement('button');b.type='button';b.className='secondary window-commit-action';b.dataset.featureAction=action;b.dataset.operation='feature-'+action;b.setAttribute('data-'+action,'');b.textContent=text;$('.row',w.el).insertBefore(b,$('[data-fold]',w.el));b.onclick=()=>{
   const sections=Object.entries(pending(scope,info.id)),snapshot=Object.fromEntries(sections.map(([k,v])=>[k,structuredClone(v)]));
   api.work(async()=>{try{if(!owns())throw Error('기능 편집 대상이 바뀌었습니다.');if(action!=='discard'&&!ownerMode(scope,info.id)&&descriptionOnly(scope,info.id))adoptDescription(w,info);if(ownerMode(scope,info.id)){if(action==='discard'){await author.discardOwnerAttemptInWork(info.id,owns);const status=await rpc('browserDrafts',{action:'status',ids:[info.id]},owns);if(status.unsaved)await rpc('browserDrafts',{action:'discard',ids:status.ids,revisions:status.rows.map(r=>r.revision),hashes:status.rows.map(r=>r.hash),checkpointHash:status.checkpointHash,ownerHash:status.ownerHash},owns);for(const [key] of ownerCells(scope,info.id))api.ownerInputs.delete(key);api.persist();w.featureMetaUndo=[];w.featureMetaRedo=[];await rpc('inspectDeclaration',{id:info.id},owns);show(api.current.declaration,true);}else await savePresentation(w,info,owns,action==='confirm');return;}if(sections.some(([k,v])=>!['signature','properties'].includes(k)||k==='properties'&&Object.keys(v.value).some(k=>k!=='description')))throw Error('이전 편집창의 입력은 보존되어 있어요. 해당 내용을 먼저 확인해 주세요.');
    if(action==='discard'){const status=await rpc('browserDrafts',{action:'status',ids:[info.id]},owns);if(!status.ids?.includes(info.id)||status.rows?.find(row=>row.id===info.id)?.revision!==info.revision||status.rows?.find(row=>row.id===info.id)?.hash!==info.textHash)throw Error('기능의 변경 상태가 바뀌었습니다. 입력은 유지됩니다.');if(status.unsaved)await rpc('browserDrafts',{action:'discard',ids:status.ids,revisions:status.rows.map(r=>r.revision),hashes:status.rows.map(r=>r.hash),checkpointHash:status.checkpointHash,ownerHash:status.ownerHash},owns);}
    else{if(sections.some(([,v])=>v.revision!==info.revision||v.hash!==info.textHash))throw Error('기능 계약이 바뀌었습니다. 입력은 유지됩니다.');if(api.dirty)throw Error('소스의 미적용 입력을 먼저 처리해 주십시오.');const edit={};if(snapshot.signature)edit.signature=snapshot.signature.value;if(snapshot.properties)edit.description=snapshot.properties.value.description;if(Object.keys(edit).length)await rpc('editFunctionContract',{id:info.id,revision:info.revision,hash:info.textHash,edit},owns);}
    for(const [section,value] of sections)if(pending(scope,info.id)[section]===value)delete pending(scope,info.id)[section];if(!Object.keys(pending(scope,info.id)).length)inputs.delete(key);api.persist();if(action!=='discard'){if(Object.keys(pending(scope,info.id)).length)throw Error('저장 중 새 입력이 생겼습니다. 입력은 유지됩니다.');if(action==='save')await rpc('saveDraft',{},owns);else{for(let attempt=0;attempt<3;attempt++){await api.view.update();if(!owns())throw Error('기능 편집 대상이 바뀌었습니다.');try{await api.reviewPrepared(info.id);break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}return;}}await rpc('inspectDeclaration',{id:info.id},owns);show(api.current.declaration,true);
   }catch(error){if(owns())fail(w,error);throw error;}},'');
  };}api.controls();return w;
 }
 function beginAuthor(w,info){if(ownerMode(w.featureScope,info.id)||descriptionOnly(w.featureScope,info.id)){const scope=w.featureScope,alive=()=>api.current.projectId===scope&&api.windows.get(w.key)===w&&w.meta.id===info.id&&api.current.draft?.id===info.id;return api.work(async()=>{if(!alive())throw Error('기능 편집 대상이 바뀌었습니다. 입력은 유지됩니다.');if(!ownerMode(scope,info.id))adoptDescription(w,info);await savePresentation(w,info,alive);await author.openInWork(api.current.declaration);},'');}const scope=w.featureScope,sections=Object.entries(pending(scope,info.id)),snapshot=Object.fromEntries(sections.map(([k,v])=>[k,structuredClone(v)])),alive=()=>api.current.projectId===scope&&api.windows.get(w.key)===w&&w.meta.id===info.id&&api.current.draft?.id===info.id;
  return api.work(async()=>{if(sections.some(([k,v])=>!['signature','properties'].includes(k)||k==='properties'&&Object.keys(v.value).some(k=>k!=='description')||v.revision!==info.revision||v.hash!==info.textHash))throw Error('이전 입력이나 기능 계약이 바뀌었습니다. 입력은 유지됩니다.');if(api.dirty)throw Error('미적용 소스 입력을 먼저 처리해 주십시오.');const edit={};if(snapshot.signature)edit.signature=snapshot.signature.value;if(snapshot.properties)edit.description=snapshot.properties.value.description;if(Object.keys(edit).length){await rpc('editFunctionContract',{id:info.id,revision:info.revision,hash:info.textHash,edit},alive);for(const [k,v] of sections)if(pending(scope,info.id)[k]===v)delete pending(scope,info.id)[k];if(!Object.keys(pending(scope,info.id)).length)inputs.delete(cacheKey(scope,info.id));api.persist();}if(Object.keys(pending(scope,info.id)).length)throw Error('새 입력은 유지됩니다. 현재 입력을 저장한 뒤 다시 열어 주세요.');await rpc('inspectDeclaration',{id:info.id},alive);await author.openInWork(api.current.declaration);},'');
 }
 function restoreAuthor(meta){const chosen=activeAuthor(meta),w=chosen.loading({id:meta.id});Object.assign(w.meta,meta);const scope=api.current.projectId,generation=w.authorGeneration,valid=()=>api.current.projectId===scope&&api.windows.get(w.key)===w&&w.el.isConnected&&w.authorGeneration===generation&&w.meta.id===meta.id&&w.meta.slotOwner===meta.slotOwner&&w.meta.slotImplementation===meta.slotImplementation;setTimeout(async()=>{for(let attempt=0;attempt<3;attempt++){await api.whenIdle();if(!valid())return;let started=false;await api.work(async()=>{started=true;if(!valid())return;const passive={};w.authorPassiveRestore=passive;try{return await chosen.restoreInWork(meta);}finally{if(w.authorPassiveRestore===passive)delete w.authorPassiveRestore;}},'');if(started)return;}if(valid())chosen.failure(w,Error('다른 작업이 진행 중이에요. 편집창을 다시 열어 주세요. 입력은 유지됩니다.'));},0);return w;}
 function create(){
  const scope=api.current.projectId,namespace=api.current.namespace;
  api.modal('새 기능 만들기','<form><div class="field"><label>이름</label><input id="object-name" required maxlength="60" placeholder="Namespace.Name"></div><p class="small">소유 팩 · ProjectPack</p><div class="actions"><button class="primary" data-operation type="submit">생성</button></div></form>',(root,close)=>{
   $('form',root).onsubmit=e=>{e.preventDefault();const name=$('#object-name',root).value.trim(),alive=()=>api.current.projectId===scope&&api.current.namespace===namespace&&root.isConnected;
    api.work(async()=>{if(!alive())throw Error('기능을 만들 프로젝트가 바뀌었습니다.');if(!/^[A-Za-z_][A-Za-z0-9_]*$/.test(name))throw Error('기능 이름은 영문·숫자·밑줄로 입력해 주세요.');const id=namespace+'::'+name;await rpc('createDeclaration',{kind:'function',id},alive);const visible=root.isConnected;close();if(!visible||api.current.projectId!==scope)return false;await rpc('inspectDeclaration',{id},()=>api.current.projectId===scope&&api.current.draft?.id===id);const w=show(api.current.declaration,true);if(w)api.focus(w);},'기능 초안을 만들었습니다. 최종 반영은 별도 확정이 필요합니다.');
   };
  });
 }
 return {openAuthorInWork:author.openInWork,editInformationBodies:author.editInformationBodies,recoverOwnerEditsInWork:author.recoverOwnerEditsInWork,saveOwnerEditsInWork:author.saveOwnerEditsInWork,hasOwnerAttempt:author.hasOwnerAttempt,discardOwnerAttemptInWork:author.discardOwnerAttemptInWork,show,reset,create,restoreAuthor,moduleAuthor,afterAuthorConfirm:(...args)=>activeAuthor(api.windows.get('blueprint')?.meta).afterOwnConfirm(...args),openSlotInWork:author.openSlotInWork,openCopyInWork:author.openCopyInWork,copyDrafts:author.copyDrafts,copyDiscardSnapshot:author.copyDiscardSnapshot,validateCopyDiscard:author.validateCopyDiscard,discardCopies:author.discardCopies,discardCopiesInWork:author.discardCopiesInWork,saveCopiesInWork:author.saveCopiesInWork,recoverCopiesInWork:author.recoverCopiesInWork,hasCopyAttempt:author.hasCopyAttempt};
}
