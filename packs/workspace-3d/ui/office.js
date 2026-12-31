import {FurnitureBuilder} from './office-furniture.js';
import * as THREE from './assets/three.module-0.160.1.js';
import {actorMethods} from './office-actors.js';
import {privatePresetKinds,checkpointOfficeLayout,fixedSeats,seatIssue,fixedSeatId,placedSeats} from './arrangement.js';
import {OfficeWorld,zones,zoneOf} from './office-world.js';

const palette=['#78bca9','#bd9ad4','#d6ad74','#8aaed4','#c48f9f'];
const escapeHTML=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const clamp=(value,min,max)=>Math.max(min,Math.min(max,value));
const mobileOffice=()=>matchMedia('(max-width: 1100px) and (any-pointer: coarse), (max-width: 760px)').matches;
const activityNames={working:'작업 중',review:'검토 중',conflict:'협의 중',error:'확인 요청',waiting:'대기',done:'최근 완료',idle:'대기',reading:'읽는 중',writing:'쓰는 중'};
const mapPalette={lounge:['#d0bba0','#e3ae72'],concept:['#aaa7a1','#bcb3a7','#96938f'],info:['#888b89','#a1a19b','#b0aaa0'],feature:['#e49a50','#d88447','#e5ad69'],module:['#ca7650','#b96942','#d18a59'],resource:['#9a9bb5','#b7b8d4']};
const mapColor=room=>{const colors=mapPalette[room.zone]||mapPalette.lounge;return colors[room.id==='__cafe'?1:room.category.kind==='Zone'||room.category.kind==='Lobby'?0:[...String(room.id)].reduce((n,c)=>n+c.charCodeAt(0),0)%colors.length]};
const isoPoint=(x,z)=>({x:(x-z)*Math.SQRT1_2,y:(x+z)*Math.SQRT1_2*.56});
const mapPin='<path d="M0 -3.4C-2.15 -3.4 -3.75 -1.8 -3.75 .25c0 2.55 3.75 6.25 3.75 6.25S3.75 2.8 3.75 .25C3.75 -1.8 2.15 -3.4 0 -3.4Z" fill="#e99d55" stroke="#fff0dc" stroke-width=".85"/><circle cy=".2" r="1.25" fill="#39322d"/>';
const furnitureNames={plant:'화분',planter:'긴 화단',bench:'벤치',shelf:'책장',lamp:'조명',fountain:'분수대',cafeTable:'카페 테이블',chair:'의자',signpost:'간판',floorSign:'바닥 표지판',wallSign:'벽 표지판',wallClock:'벽시계',wallLamp:'벽 조명',wallBoard:'게시판',workbench:'중앙 작업대'};
const furnitureCategories={plant:'plants',planter:'plants',bench:'lounge',fountain:'lounge',cafeTable:'lounge',chair:'lounge',shelf:'utility',lamp:'utility',signpost:'utility',floorSign:'utility',wallSign:'wall',wallClock:'wall',wallLamp:'wall',wallBoard:'wall'};
const furnitureDimensions={plant:[.7,.7],planter:[4.2,1.05],bench:[2.5,.8],shelf:[1.3,.5],lamp:[.8,.7],fountain:[4.2,4.2],cafeTable:[1.9,1.9],chair:[.8,.8],signpost:[2.4,.55],floorSign:[1.4,.6],wallSign:[1.6,.18],wallClock:[.8,.18],wallLamp:[.7,.4],wallBoard:[1.6,.16],workbench:[5.5,3.5]};
const wallKinds=new Set(['wallSign','wallClock','wallLamp','wallBoard']),textKinds=new Set(['signpost','floorSign','wallSign','wallBoard']);
const wallSizes={wallSign:[1.6,.55],wallClock:[.8,.8],wallLamp:[.7,.7],wallBoard:[1.6,.9]};
// v923 stores a single text value per placement. Floor signs expose it
// on opposite faces, with a common center independent of the pedestal.
const signPanel=kind=>({
 width:kind==='signpost'?2.4:kind==='floorSign'?1.4:1.6,
 height:kind==='signpost'||kind==='wallBoard'?.9:.55,
 center:wallKinds.has(kind)?0:kind==='floorSign'?1.3:2.07
});
const wallRotation=face=>face==='x-'?Math.PI/2:face==='x+'?-Math.PI/2:face==='z+'?Math.PI:0;
const arrangeColors=['#bea57b','#8cb8a3','#91a8c2','#d49c83','#cab895'];
const snapGrid=(value,origin=0)=>origin+Math.round(value-origin);
const quarterTurn=(angle,step)=>((Math.round((angle||0)/(Math.PI/2))+step+4)%4)*(Math.PI/2);

class VoxelOffice{
 constructor(host,bridge){
  this.host=host;this.bridge=bridge;this.source=bridge.read();this.owner=bridge.owner();this.active=false;this.edit=false;this.disposed=false;this.rooms=new Map();this.actors=[];this.pickables=[];this.materials=new Map();this.textures=new Set();this.signpostMaterials=new Map();this.undo=[];this.redo=[];this.selection=null;this.radialPick=null;this.radialLockedPosition=null;this.actionHandle=null;this.handleDrag=null;this.moveTarget=null;this.placingKind=null;this.placingRotation=0;this.placementPointer=null;this.catalogCategory='all';this.lastTime=0;this.lastPoll=0;this.frame=0;this.contextLost=false;this.recoveryTimer=0;this.events=new AbortController();this.activityOverrides=new Map();this.workerOverrides=new Map();
  this.owner.officeLayout??={rooms:{},stations:{},props:[],camera:{x:0,z:0,scale:1}};
  this.root=document.createElement('section');this.root.className='voxel-office';this.root.setAttribute('aria-label','도우미 복셀 작업실');
  this.root.innerHTML=`<div class="office-scene"><canvas tabindex="0" aria-label="복셀 작업실 · 드래그로 이동, 휠로 확대. 캐릭터, 가구, 방을 클릭하면 조작 메뉴가 열립니다."></canvas><div class="office-labels"></div></div><section class="office-build-catalog" aria-label="배치 가능한 가구" hidden><header><div class="office-build-title"><strong>작업실 배치</strong><small>가구를 원하는 방에 끌어놓으십시오</small></div><div class="office-build-actions"><div class="office-build-history" role="group" aria-label="배치 기록"><button type="button" data-office-undo disabled aria-label="되돌리기">↶ <span>Undo</span></button><button type="button" data-office-redo disabled aria-label="다시 실행">↷ <span>Redo</span></button></div><button type="button" data-office-arrange>방 자동 배치</button><button type="button" data-office-build-cancel>취소</button><button type="button" class="primary" data-office-build-confirm>배치 확정</button></div></header><div class="office-build-items"><button type="button" data-office-build-kind="plant" aria-label="화분 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>화분</strong></button><button type="button" data-office-build-kind="planter" aria-label="긴 화단 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>긴 화단</strong></button><button type="button" data-office-build-kind="bench" aria-label="벤치 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>벤치</strong></button><button type="button" data-office-build-kind="shelf" aria-label="책장 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>책장</strong></button><button type="button" data-office-build-kind="lamp" aria-label="조명 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>조명</strong></button><button type="button" data-office-build-kind="fountain" aria-label="분수대 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>분수대</strong></button><button type="button" data-office-build-kind="cafeTable" aria-label="카페 테이블 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>카페 테이블</strong></button><button type="button" data-office-build-kind="chair" aria-label="의자 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>의자</strong></button></div><footer data-office-build-hint>가구를 드래그해 방의 칸 위에 놓으십시오. 가구를 클릭하면 조작 메뉴가 열립니다.</footer></section><div class="office-radial-menu" role="menu" aria-label="선택한 대상 조작" hidden></div><div class="office-appearance-menu" role="menu" aria-label="스타일과 색상 선택" hidden></div><div class="office-action-handle" role="group" aria-label="선택한 대상 재배치" hidden><div class="office-transform-a11y"><button type="button" data-office-axis="x-">왼쪽 위 방향 이동</button><button type="button" data-office-axis="x+">오른쪽 아래 방향 이동</button><button type="button" data-office-axis="z-">오른쪽 위 방향 이동</button><button type="button" data-office-axis="z+">왼쪽 아래 방향 이동</button><button type="button" data-office-turn="1">반시계 방향 회전</button><button type="button" data-office-turn="-1">시계 방향 회전</button><button type="button" data-office-size="1">크기 확대</button><button type="button" data-office-size="-1">크기 축소</button></div><div class="office-action-controls"><button type="button" data-office-handle-cancel aria-label="변경 취소" title="취소 · Esc">×</button><button type="button" data-office-handle-confirm aria-label="변경 확정" title="확정 · Enter">✓</button></div><div class="office-action-feedback" role="status" aria-live="polite" hidden></div></div><div class="office-map-backdrop" hidden></div><section class="office-map-dialog" role="dialog" aria-label="전체 작업실 지도" hidden><header><strong>전체 작업실 지도</strong><div class="office-map-controls" role="group" aria-label="지도 배율"><button type="button" data-office-map-zoom="in" aria-label="지도 확대">＋</button><button type="button" data-office-map-zoom="out" aria-label="지도 축소">－</button><button type="button" data-office-map-reset aria-label="지도 전체 보기">전체</button></div><button type="button" data-office-map-close aria-label="지도 닫기">×</button></header><div class="office-map-content"><div class="office-map-viewport"><svg class="office-map-full" role="group" aria-label="방과 복도 배치도 · 드래그로 이동하고 휠로 확대"></svg></div><div class="office-map-list" aria-label="방 목록"></div></div></section><aside class="office-inspector" aria-label="작업실 선택 정보" hidden></aside>`;
  this.root.querySelector('.office-build-items').insertAdjacentHTML('beforebegin','<nav class="office-build-categories" aria-label="가구 카테고리"><button type="button" data-office-build-category="all" aria-pressed="true">전체</button><button type="button" data-office-build-category="plants" aria-pressed="false">식물</button><button type="button" data-office-build-category="lounge" aria-pressed="false">휴게</button><button type="button" data-office-build-category="utility" aria-pressed="false">수납·조명</button><button type="button" data-office-build-category="wall" aria-pressed="false">벽 장식</button></nav>');
  this.root.querySelectorAll('[data-office-build-kind]').forEach(button=>button.dataset.officeCategory=furnitureCategories[button.dataset.officeBuildKind]);this.root.querySelector('.office-build-categories').insertAdjacentHTML('beforeend','<button type="button" data-office-build-category="custom" aria-pressed="false">직접 만든 가구</button>');this.root.querySelector('.office-build-actions').insertAdjacentHTML('afterbegin','<button type="button" data-office-furniture-create>＋ 가구 만들기</button>');this.root.querySelector('[data-office-furniture-create]').onclick=()=>this.openFurnitureBuilder();
  this.root.querySelector('.office-appearance-menu').insertAdjacentHTML('afterend','<div class="office-appearance-tooltip" role="tooltip" hidden></div><div class="office-connected-rooms" role="menu" aria-label="연결된 방" hidden></div><form class="office-sign-editor" aria-label="간판 문구 편집" hidden><label for="office-sign-text">간판 문구</label><textarea id="office-sign-text" rows="2" maxlength="40" required></textarea><div><button type="button" data-office-sign-cancel>취소</button><button type="submit" class="primary">적용</button></div></form>');
  this.root.querySelector('.office-build-items').insertAdjacentHTML('beforeend',['signpost','floorSign','wallSign','wallClock','wallLamp','wallBoard'].map(kind=>'<button type="button" data-office-build-kind="'+kind+'" data-office-category="'+furnitureCategories[kind]+'" aria-label="'+furnitureNames[kind]+' 배치"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong>'+furnitureNames[kind]+'</strong></button>').join(''));

  this.root.insertAdjacentHTML('beforeend','<section class="office-furniture-use" role="dialog" aria-label="가구 사용 정보" hidden></section>');
  host.append(this.root);this.mapShield=document.createElement('div');this.mapShield.className='office-workspace-map-shield';this.mapShield.hidden=true;this.host.append(this.mapShield);this.canvas=this.root.querySelector('canvas');this.labels=this.root.querySelector('.office-labels');this.inspector=this.root.querySelector('.office-inspector');this.scene=new THREE.Scene();this.scene.background=new THREE.Color('#171c20');this.scene.fog=new THREE.Fog('#171c20',75,230);
  this.renderer=new THREE.WebGLRenderer({canvas:this.canvas,antialias:true,alpha:false,powerPreference:'low-power'});this.renderer.setPixelRatio(Math.min(devicePixelRatio||1,1.75));this.renderer.outputColorSpace=THREE.SRGBColorSpace;this.renderer.setClearColor('#171c20');
  this.camera=new THREE.OrthographicCamera(-25,25,25,-25,.1,500);this.camera.up.set(0,1,0);this.model=new THREE.Group();this.scene.add(this.model);this.scene.add(new THREE.HemisphereLight('#fff1da','#647485',2.1));const sun=new THREE.DirectionalLight('#fff0d7',2.4);sun.position.set(-20,40,15);this.scene.add(sun);
  this.outlineTargets={selected:new Set(),hover:new Set()};this.outlineKeys={selected:'',hover:''};
  this.outlineMasks={selected:new THREE.WebGLRenderTarget(1,1,{minFilter:THREE.LinearFilter,magFilter:THREE.LinearFilter,depthBuffer:true}),hover:new THREE.WebGLRenderTarget(1,1,{minFilter:THREE.LinearFilter,magFilter:THREE.LinearFilter,depthBuffer:true})};
  this.outlineMaskMaterial=new THREE.MeshBasicMaterial({color:'#ffffff',side:THREE.DoubleSide,fog:false});
  this.outlineComposite=new THREE.ShaderMaterial({transparent:true,depthTest:false,depthWrite:false,uniforms:{selectedMask:{value:this.outlineMasks.selected.texture},hoverMask:{value:this.outlineMasks.hover.texture},texel:{value:new THREE.Vector2(1,1)},selectedActive:{value:0},hoverActive:{value:0},selectedColor:{value:new THREE.Color('#ffd58d')},hoverColor:{value:new THREE.Color('#e4fff2')}},vertexShader:'varying vec2 vUv;void main(){vUv=uv;gl_Position=vec4(position.xy,0.0,1.0);}',fragmentShader:`varying vec2 vUv;
   uniform sampler2D selectedMask,hoverMask;uniform vec2 texel;uniform float selectedActive,hoverActive;uniform vec3 selectedColor,hoverColor;
   float edge(sampler2D mask){float center=texture2D(mask,vUv).a;vec2 d=texel*3.5;vec2 diagonal=d*.7071;
    float nearby=0.0;nearby=max(nearby,texture2D(mask,vUv+vec2(d.x,0.0)).a);nearby=max(nearby,texture2D(mask,vUv-vec2(d.x,0.0)).a);
    nearby=max(nearby,texture2D(mask,vUv+vec2(0.0,d.y)).a);nearby=max(nearby,texture2D(mask,vUv-vec2(0.0,d.y)).a);
    nearby=max(nearby,texture2D(mask,vUv+diagonal).a);nearby=max(nearby,texture2D(mask,vUv-diagonal).a);
    nearby=max(nearby,texture2D(mask,vUv+vec2(diagonal.x,-diagonal.y)).a);nearby=max(nearby,texture2D(mask,vUv+vec2(-diagonal.x,diagonal.y)).a);
    return max(0.0,nearby-center);
   }
   void main(){float selected=selectedActive>0.5?edge(selectedMask):0.0,hover=hoverActive>0.5?edge(hoverMask):0.0;float opacity=max(selected,hover);gl_FragColor=vec4(mix(hoverColor,selectedColor,step(.01,selected)),opacity*.97);}`});
  this.outlineScene=new THREE.Scene();this.outlineCamera=new THREE.OrthographicCamera(-1,1,1,-1,0,1);this.outlineQuad=new THREE.Mesh(new THREE.PlaneGeometry(2,2),this.outlineComposite);this.outlineScene.add(this.outlineQuad);
  this.outlineMasks.focus=new THREE.WebGLRenderTarget(1,1,{minFilter:THREE.LinearFilter,magFilter:THREE.LinearFilter,depthBuffer:true});this.focusComposite=new THREE.ShaderMaterial({transparent:true,depthTest:false,depthWrite:false,uniforms:{focusMask:{value:this.outlineMasks.focus.texture}},vertexShader:'varying vec2 vUv;void main(){vUv=uv;gl_Position=vec4(position.xy,0.,1.);}',fragmentShader:'varying vec2 vUv;uniform sampler2D focusMask;void main(){float focus=texture2D(focusMask,vUv).a;gl_FragColor=vec4(1.,1.,1.,(1.-focus)*.32);}'});
  this.root.insertAdjacentHTML('beforeend','<div class="office-sign-tooltip" role="tooltip" hidden></div>');
  this.boxGeometry=new THREE.BoxGeometry(1,1,1);this.shadowGeometry=new THREE.CircleGeometry(.48,20);this.shadowMaterial=new THREE.MeshBasicMaterial({color:'#0d1317',transparent:true,opacity:.3,depthWrite:false});this.raycaster=new THREE.Raycaster();this.pointer=new THREE.Vector2();this.groundPlane=new THREE.Plane(new THREE.Vector3(0,1,0),0);this.observer=new ResizeObserver(()=>this.resize());this.observer.observe(this.root.querySelector('.office-scene'));
  this.setCharacterPresentation(bridge.showHelperCharacters!==false);
  this.initTransformGizmo();this.bind();this.rebuild();this.resize();if(this.bridge.canArrange?.()!==false)this.refreshCustomFurnitureCatalog();
 }
 setCharacterPresentation(show){
  if(this.showHelperCharacters===show)return;
  this.showHelperCharacters=show;
  this.root.classList.toggle('is-neutral-actors',!show);
  const actors=show?'캐릭터':'도우미·워커 표식';
  this.canvas.setAttribute('aria-label','복셀 작업실 · 드래그로 이동, 휠로 확대. '+actors+', 가구, 방을 클릭하면 조작 메뉴가 열립니다.');
  for(const actor of this.actors)this.paintActorAppearance(actor);
  this.updateLabels();
 }
 get layout(){const owner=this.bridge.owner();owner.officeLayout??={rooms:{},stations:{},props:[],camera:{x:0,z:0,scale:1}};owner.officeLayout.rooms??={};owner.officeLayout.stations??={};owner.officeLayout.storages??={};owner.officeLayout.decorations??={};owner.officeLayout.signs??={};owner.officeLayout.props??=[];owner.officeLayout.camera??={x:0,z:0,scale:1};return owner.officeLayout}
 saveOffice(){if(!this.edit)this.bridge.save()}
 mat(color){if(!this.materials.has(color))this.materials.set(color,new THREE.MeshLambertMaterial({color}));return this.materials.get(color)}
 box(parent,x,y,z,w,h,d,color,pick){const mesh=new THREE.Mesh(this.boxGeometry,typeof color==='string'?this.mat(color):color);mesh.position.set(x,y,z);mesh.scale.set(w,h,d);parent.add(mesh);if(pick){mesh.userData.pick=pick;this.pickables.push(mesh)}return mesh}
 label(text,kind,id,position,subtitle='',portrait=''){
  const el=document.createElement('button');el.type='button';el.className='office-label office-'+kind+'-label';el.dataset.officeId=id;el.innerHTML=(kind==='helper'||kind==='worker'?'<svg class="office-label-pin" viewBox="0 0 32 40" aria-hidden="true"><path d="M16 1C7.7 1 1 7.7 1 16c0 11 15 23 15 23s15-12 15-23C31 7.7 24.3 1 16 1Z"/><circle cx="16" cy="16" r="6"/></svg>':'')+'<strong>'+escapeHTML(text)+'</strong>'+(subtitle?'<small>'+escapeHTML(subtitle)+'</small>':'');el.setAttribute('aria-label',text+(subtitle?' · '+subtitle:''));this.labels.append(el);const item={el,position,kind,id};this.labelItems.push(item);el.onclick=event=>this.select(kind,id,true,{clientX:event.clientX,clientY:event.clientY});el.ondblclick=()=>this.openSelected(kind,id);
  if(kind==='helper'&&portrait){const face=document.createElement('img');face.className='office-label-face';face.src=portrait;face.alt='';face.onerror=()=>face.remove();el.append(face)}
  el.addEventListener('focus',()=>{if(el.matches(':focus-visible')){this.hoverPick={kind,id};this.updateOutlines()}});el.addEventListener('blur',()=>{if(this.hoverPick?.kind===kind&&this.hoverPick.id===id){this.hoverPick=null;this.updateOutlines()}});
  el.addEventListener('pointerenter',()=>{this.hoverPick={kind,id};this.updateOutlines()});el.addEventListener('pointerleave',()=>{this.hoverPick=null;this.updateOutlines()});
  let pan=null,suppressClickUntil=0;
  el.addEventListener('pointerdown',event=>{if(event.pointerType!=='touch'||event.button!==0||pan)return;pan={id:event.pointerId,x:event.clientX,y:event.clientY,camera:{...this.layout.camera},moved:false};el.setPointerCapture(event.pointerId)},{signal:this.events.signal});
  el.addEventListener('pointermove',event=>{if(!pan||event.pointerId!==pan.id)return;const dx=event.clientX-pan.x,dy=event.clientY-pan.y;if(!pan.moved&&Math.hypot(dx,dy)>5){pan.moved=true;this.stopFollowing()}if(!pan.moved)return;event.preventDefault();const units=this.baseHeight/this.height/pan.camera.scale;this.layout.camera.x=pan.camera.x-dx*units*.707-dy*units*1.225;this.layout.camera.z=pan.camera.z+dx*units*.707-dy*units*1.225;this.updateCamera(true)},{signal:this.events.signal});
  for(const name of ['pointerup','pointercancel','lostpointercapture'])el.addEventListener(name,event=>{if(!pan||event.pointerId!==pan.id)return;if(pan.moved){suppressClickUntil=performance.now()+450;this.saveOffice()}pan=null},{signal:this.events.signal});
  el.addEventListener('click',event=>{if(performance.now()<suppressClickUntil){event.preventDefault();event.stopImmediatePropagation()}},{capture:true,signal:this.events.signal});
  return item;
 }
 trackedActor(id){return this.actors.find(a=>a.id===id&&!a.presentationHidden)||this.world?.cleaners.find(cleaner=>'cleaner:'+cleaner.id===id)}
 cleanerStatus(cleaner){return {moving:'청소하러 이동 중',cleaning:'바닥 청소 중',returning:'대기 위치로 돌아가는 중',patrolling:'구역 순찰 중',idle:'대기 중'}[cleaner.mode]||'청소 준비 중'}
 followActor(id){const actor=this.trackedActor(id);if(!actor)return;this.following=id;this.focusedRoomId='';this.focusActor(id,false);this.updateFollowButton()}
 stopFollowing(){this.following=null;this.updateFollowButton()}
 updateFollowButton(){this.root.classList.toggle('is-following',!!this.following);const button=this.inspector.querySelector('[data-inspect-follow]');if(button){const follows=this.following===this.selection?.id;button.setAttribute('aria-pressed',String(follows));button.textContent=follows?'따라가기 해제':'따라가기'}this.updateRadialActorFollow()}
 roomFor(object){if(object?.group==='resource')return this.rooms.get('__resources');let p=object,seen=new Set();while(p&&!seen.has(p.id)){seen.add(p.id);if(this.rooms.has(p.id))return this.rooms.get(p.id);p=this.objectsById.get(p.parent)}return this.rooms.get('__'+zoneOf(object))||this.rooms.get('__lobby')}
 castSignature(){return JSON.stringify([this.bridge.workspaceId(),this.source.name,this.source.objects.map(o=>[o.id,o.name,o.kind,o.parent,o.group,o.helper,o.icon]),this.source.helpers.map(h=>[h.id,h.name,h.workers,h.voxelCharacter,h.shortDescription,h.description,h.status,h.image,h.bustImage]),this.source.helperTitles,this.source.issues.map(i=>[i.id,i.done,i.requesterId]),this.source.skins,this.source.wardrobeRevision])}
 signature(){return JSON.stringify([this.castSignature(),this.source.resources||[]])}
 refreshSource(){this.source=this.bridge.read();if(this.signature()===this.signatureValue)return this.syncHelperVisibility();
  if(this.bridge.observedOnly){
   const visible=new Set(this.source.helpers.flatMap(h=>[h.id,...h.workers.map(w=>'worker:'+this.workerKey(h.id,w.id))]));
   if(this.following&&!this.following.startsWith('cleaner:')&&!visible.has(this.following))this.stopFollowing();
   if(['helper','worker'].includes(this.selection?.kind)&&!visible.has(this.selection.id))this.selection=null;
   this.closeRadial(true);this.inspector.hidden=true;this.inspector.replaceChildren();
  }
  this.rebuild(true);return true}
 // Personal visibility is presentation state, separate from the authorized cast.
 // Retain models, paths, world resources and labels when an eye button changes.
 setHelperVisibility(id,visible){const hidden=new Set(this.source.hiddenHelperIds||[]);if(visible)hidden.delete(id);else hidden.add(id);this.source.hiddenHelperIds=[...hidden];return this.syncHelperVisibility()}
 syncHelperVisibility(){
  const hidden=new Set(this.source.hiddenHelperIds||[]),now=performance.now();let changed=false;
  for(const actor of this.actors){
   const next=hidden.has(actor.helperId);if(!!actor.presentationHidden===next)continue;changed=true;actor.presentationHidden=next;actor.group.visible=!next&&!actor.suspended;
   if(next)actor.presentationHiddenAt=now;
   else{const paused=now-(actor.presentationHiddenAt??now);for(const key of ['taskStarted','arrivalUntil','observationCheck'])if(Number.isFinite(actor[key]))actor[key]+=paused;delete actor.presentationHiddenAt}
  }
  this.visibleActors=this.actors.filter(actor=>!actor.presentationHidden);
  const isHidden=pick=>['helper','worker'].includes(pick?.kind)&&this.actors.some(actor=>actor.id===pick.id&&actor.presentationHidden);
  if(this.following&&this.actors.some(actor=>actor.id===this.following&&actor.presentationHidden))this.stopFollowing();
  if(isHidden(this.radialPick))this.closeRadial(true);
  if(isHidden(this.selection)){this.selection=null;this.inspector.hidden=true}
  if(isHidden(this.hoverPick))this.hoverPick=null;
  if(changed){for(const label of this.labelItems)if(label.actor?.presentationHidden)label.el.hidden=true;for(const chip of this.root.querySelectorAll('[data-office-actor]'))chip.hidden=this.actors.some(actor=>actor.id===chip.dataset.officeActor&&actor.presentationHidden);this.updateOutlines();this.updateLabels()}
  return changed;
 }
 rebuild(preserveCast=false){
  this.closeFurnitureUse();
  this.clearActionPreview();this.hoverPick=null;this.source=this.bridge.read();this.objectsById=new Map([...this.source.objects,...(this.source.resources||[]).map(item=>({...item,group:'resource'}))].map(o=>[o.id,o]));const layout=this.layout;
  if(layout.floorplanVersion!==2){layout.previousFloorplan={rooms:structuredClone(layout.rooms),stations:structuredClone(layout.stations),camera:structuredClone(layout.camera)};layout.rooms={};layout.stations={};layout.floorplanVersion=2;layout.initialized=false;layout.seenHelpers=this.source.helpers.map(h=>h.id)}
  layout.seenHelpers??=this.source.helpers.map(h=>h.id);
  const previous=this.captureActors(this.renderedWorkspaceId===this.bridge.workspaceId()),keepCast=preserveCast&&this.actors.length&&this.renderedWorkspaceId===this.bridge.workspaceId()&&this.castSignatureValue===this.castSignature()&&this.workerActors.every(actor=>(this.objectsById.has(actor.activity.objectId)?this.roomFor(this.objectsById.get(actor.activity.objectId))?.id:'__lobby')===actor.job.roomId),live=keepCast?{actors:this.actors,helpers:this.helperActors,workers:this.workerActors,labels:this.labelItems.filter(label=>['helper','worker'].includes(label.kind)),world:this.world,locations:previous,origins:new Map([...this.rooms].map(([id,room])=>[id,{x:room.group.position.x,z:room.group.position.z}]))}:null;
  const cleaningState=this.renderedWorkspaceId===this.bridge.workspaceId()?this.world?.takeCleaningState():null;
  if(live){const resources=new Set();for(const actor of live.actors){actor.group.traverse(node=>{if(node.geometry)resources.add(node.geometry);for(const material of Array.isArray(node.material)?node.material:[node.material])if(material){resources.add(material);if(material.map)resources.add(material.map)}});actor.group.removeFromParent()}live.labels.forEach(label=>label.el.remove());this.retainedCastAssets??=new Set();this.world.assets=this.world.assets.filter(asset=>{if(!resources.has(asset))return true;this.retainedCastAssets.add(asset);return false});for(const [key,geometry] of Object.entries(this.world.geometry||{}))if(resources.has(geometry)){this.retainedCastAssets.add(geometry);delete this.world.geometry[key]}}
  else{this.actors.forEach(actor=>actor.dispose());for(const asset of this.retainedCastAssets||[])asset.dispose();this.retainedCastAssets?.clear()}
  this.renderedWorkspaceId=this.bridge.workspaceId();this.signatureValue=this.signature();this.castSignatureValue=this.castSignature();this.world?.dispose();for(const mode of ['selected','hover']){for(const mesh of this.outlineTargets[mode])mesh.layers.disable(mode==='selected'?1:2);this.outlineTargets[mode].clear();this.outlineKeys[mode]=''}this.model.traverse(o=>{if(o.isInstancedMesh)o.dispose()});this.model.clear();this.labels.replaceChildren();this.rooms.clear();this.actors=[];this.labelItems=[];this.pickables=[];this.stationGroups=new Map();this.objectStations=new Map();this.propGroups=new Map();this.corridors=[];
  this.world=new OfficeWorld(this);this.world.build();
  this.world.restoreCleaningState(cleaningState);
  if(this.world.createdStyles&&!this.edit)this.saveOffice();
  if(live)this.restoreLiveCast(live);else this.buildCast(previous);this.syncHelperVisibility();if(this.following&&!this.trackedActor(this.following))this.stopFollowing();
  this.renderMap();
  this.baseHeight=32;this.worldBounds=new THREE.Box3().setFromObject(this.model);if(!layout.initialized){const lobby=this.rooms.get('__lobby').group.position;Object.assign(layout.camera,{x:lobby.x,z:lobby.z,scale:.9});layout.initialized=true;this.saveOffice()}
  this.updateCamera();if(this.selection){if(this.actionHandle)this.updateOutlines();else this.select(this.selection.kind,this.selection.id,false)}if(this.actionHandle?.moveCandidate){const {worldX,worldZ,axis}=this.actionHandle.moveCandidate;this.previewMoveAt({x:worldX,z:worldZ},axis)}this.positionActionHandle();this.updateUndo();
 }

 restoreLiveCast(live){
  this.actors=live.actors;this.helperActors=live.helpers;this.workerActors=live.workers;
  for(const actor of this.actors){this.model.add(actor.group);actor.group.traverse(mesh=>{if(mesh.isMesh&&mesh.userData.pick)this.pickables.push(mesh)})}for(const label of live.labels){this.labels.append(label.el);this.labelItems.push(label)}
  const remap=point=>{if(!point)return point;if(point.id){const seat=this.world.restSpots.find(spot=>spot.id===point.id);if(seat)return seat}if(point.roomId!=null&&point.index!=null){const spot=this.rooms.get(point.roomId)?.workSpots.find(spot=>spot.index===point.index);if(spot)return spot}if(Number.isFinite(point.x)&&Number.isFinite(point.z)){const entry=[...live.origins].find(([id,p])=>{const room=this.rooms.get(id);return room&&Math.abs(point.x-p.x)<=room.w/2&&Math.abs(point.z-p.z)<=room.d/2});if(entry){const [id,old]=entry,room=this.rooms.get(id),dx=room.group.position.x-old.x,dz=room.group.position.z-old.z;if(dx||dz)return {...point,x:point.x+dx,z:point.z+dz}}}return point};
  for(const [owner,spot] of live.world.restClaims){const seat=this.world.restSpots.find(next=>next.id===spot.id);this.world.restClaims.set(owner,seat||remap({...spot,seated:false,chair:null}))}
  for(const [owner,spot] of live.world.workClaims){const next=this.rooms.get(spot.roomId)?.workSpots.find(point=>point.index===spot.index);if(next)this.world.workClaims.set(owner,next)}
  for(const [owner,spot] of live.world.interactionClaims)this.world.interactionClaims.set(owner,remap(spot));if(live.world.observerClaims)this.world.observerClaims=new Map([...live.world.observerClaims].map(([owner,spot])=>[owner,remap(spot)]));
  for(const actor of this.actors){
   const location=live.locations.get(actor.id),room=this.rooms.get(location?.anchor),old=live.origins.get(location?.anchor),dx=room&&old?room.group.position.x-old.x:0,dz=room&&old?room.group.position.z-old.z:0;
   if(dx||dz){actor.group.position.x+=dx;actor.group.position.z+=dz;actor.path=actor.path.map(point=>({...point,x:point.x+dx,z:point.z+dz}));if(actor.goal)actor.goal={x:actor.goal.x+dx,z:actor.goal.z+dz}}
   actor.tasks.forEach(task=>Object.assign(task,remap(task)));if(actor.meeting)actor.meeting=remap(actor.meeting);if(actor.terminal)actor.terminal=remap(actor.terminal);
   const next=remap(actor.task),changed=next.x!==actor.goal?.x||next.z!==actor.goal?.z;Object.assign(actor.task,next);
   if(changed){actor.goal={x:next.x,z:next.z};if(next.seated&&!actor.path.length){actor.group.position.x=next.x;actor.group.position.z=next.z;actor.group.rotation.y=next.rotation||0}else{const route=this.world.nav.path(actor.group.position,actor.goal);actor.blocked=route===null;actor.path=route||[]}}
   if(actor.path.length){let previous=actor.group.position,blocked=false;for(const point of actor.path){const steps=Math.max(1,Math.ceil(Math.hypot(point.x-previous.x,point.z-previous.z)));for(let i=1;i<=steps;i++){const x=Math.round((previous.x+(point.x-previous.x)*i/steps)/this.world.nav.step),z=Math.round((previous.z+(point.z-previous.z)*i/steps)/this.world.nav.step);if(!this.world.nav.cells.has(this.world.nav.key(x,z))){blocked=true;break}}if(blocked)break;previous=point}if(blocked){const route=this.world.nav.path(actor.group.position,actor.goal);actor.blocked=route===null;actor.path=route||[]}}
  }
  for(const actor of this.workerActors)if(this.world.workClaims.has(actor.id)&&(actor.roomId!=='__resources'||!actor.path.length&&['read','work'].includes(actor.task.kind)))this.world.showTerminal(actor.id,this.rooms.get(actor.roomId),this.objectsById.get(actor.activity.objectId));
  this.workerJobs=new Map(this.workerActors.map(actor=>[actor.id,actor.job]));for(const room of this.rooms.values())room.jobs=this.workerActors.filter(actor=>actor.job.roomId===room.id);
  for(const gate of this.world.gates){const prior=live.world.gates.find(old=>old.lane===gate.lane);if(prior)gate.open=prior.open}
 }

 furnitureDesign(kind){
  const raw=kind?.startsWith('custom:')?this.layout.furnitureDesigns?.find(d=>d.id===kind.slice(7)):
    privatePresetKinds.includes(kind)?this.layout.furnitureOverrides?.[kind]:null;
  if(!raw)return null;
  const cache=this.furnitureDesignCache??=new WeakMap();
  if(!cache.has(raw))cache.set(raw,globalThis.ConfectoryOfficeFurniture.normalizeDesign(raw));
  return cache.get(raw);
 }
 furnitureName(kind){return this.furnitureDesign(kind)?.name||furnitureNames[kind]}
 signFaces(kind,design){
  const F=globalThis.ConfectoryOfficeFurniture,o=F.origin(design);
  const {width,height,center}=signPanel(kind),mounted=wallKinds.has(kind);
  let front=.13,rear=.13;
  // Only voxels under the writing surface can obscure it. A protruding
  // foot must not push the lettering out, nor move the opposite face.
  for(const {position:p} of design.blocks){
   if(!mounted&&(Math.abs((p.x+.5-o.x)*F.unit)>=(width-.14+F.unit)/2||
     Math.abs((p.y+.5-o.y)*F.unit-center)>=(height-.14+F.unit)/2))continue;
   front=Math.max(front,(p.z+1-o.z)*F.unit+.01);
   if(!mounted)rear=Math.max(rear,(o.z-p.z)*F.unit+.01);
  }
  return mounted?[front]:[-rear,front];
 }
 furnitureFootprint(kind,design=this.furnitureDesign(kind)){
  const F=globalThis.ConfectoryOfficeFurniture;
  if(!design)return furnitureDimensions[kind]||[.7,.7];
  const floorLabel=textKinds.has(kind)&&!wallKinds.has(kind);
  if(floorLabel&&design.footprint)return design.footprint;
  const b=F.bounds(design.blocks),o=F.origin(design);
  const size=['x','z'].map(a=>Math.max(Math.abs(b.min[a]-o[a]),Math.abs(b.max[a]-o[a]))*2*F.unit);
  if(floorLabel){
   const [rear,front]=this.signFaces(kind,design);
   size[0]=Math.max(size[0],signPanel(kind).width-.14);
   size[1]=Math.max(size[1],2*front,-2*rear);
   if(design===this.furnitureDesign(kind))design.footprint=size;
  }
  return size;
 }
 validPrivateArrangement(candidate){
  try{this.bridge.validateArrangement?.(candidate);return true}
  catch(error){this.setBuildHint(error.message);this.furnitureBuilder?.status(error.message);return false}
 }
 editableFurniture(kind){
  if(privatePresetKinds.includes(kind))return 'builtin:'+kind;
  return kind?.startsWith('custom:')&&this.furnitureDesign(kind)?kind.slice(7):null;
 }
 presetDesign(kind){
  if(!privatePresetKinds.includes(kind))return null;
  const F=globalThis.ConfectoryOfficeFurniture,group=new THREE.Group(),boxes=[];
  this.furnitureMeshes(group,kind,null,null,{bodyOnly:true});
  group.updateMatrixWorld(true);
  group.traverse(mesh=>{
   if(!mesh.isMesh)return;
   const box=new THREE.Box3().setFromObject(mesh);
   const grid=point=>Object.fromEntries(F.axes.map(a=>[a,point[a]/F.unit]));
   boxes.push({min:grid(box.min),max:grid(box.max),color:'#'+mesh.material.color.getHexString()});
  });
  const blocks=F.fromBoxes(boxes,'builtin-'+kind);
  return blocks&&F.normalizeDesign({version:2,voxelSize:F.unit,id:'builtin-'+kind,
    name:furnitureNames[kind],blocks,origin:{x:0,y:0,z:0},actions:[]});
 }
 // Compare all copies against one prospective size. Neither the live design
 // nor the currently displayed navigation obstacles change during validation.
 originalPlacement(prop){
  if(!prop||this.world.decorations.get(prop.id)?.prop!==prop)return false;
  const saved=this.layout.decorations[prop.id];
  return !['x','z','rotation','scale'].some(k=>saved?.[k]!==undefined);
 }
 sharedFurnitureIssue(kind,design,initialPreset=null){
  if(wallKinds.has(kind))return this.mountedDesignIssue(kind,design);
  const before=this.furnitureFootprint(kind),after=this.furnitureFootprint(kind,design);
  if(after.every((n,i)=>n===before[i]))return '';
  // Fixed room props can already occupy a clearance margin (e.g. the
  // café plants). Compare their sampled shape on first edit. User copies
  // still need checking against the original placement dimensions.
  const unchanged=initialPreset&&this.furnitureFootprint(kind,initialPreset).every((n,i)=>n===after[i]);
  const copies=[...this.layout.props,...Array.from(this.world.decorations.values(),item=>item.prop)];
  for(const prop of copies){
   if(prop.kind!==kind)continue;
   const room=this.rooms.get(prop.roomId);
   if(!room)return '기존 가구의 방을 확인할 수 없습니다.';
   const fixed=unchanged&&this.originalPlacement(prop);
   const issue=this.furniturePlacementIssue(kind,room,prop.x,prop.z,prop.rotation||0,prop.scale||1,prop,after,fixed);
   if(issue)return room.category.name+' ('+prop.x+', '+prop.z+') · '+issue;
  }
  return '';
 }
 openFurnitureBuilder(id=null){
  if(!this.edit||!this.arrangementCurrent()||this.furnitureBuilder)return;
  const owner=this.bridge.owner(),space=this.bridge.workspaceId();
  const preset=id?.startsWith('builtin:')?id.slice(8):null;
  if(preset!==null&&!privatePresetKinds.includes(preset))return;
  const original=preset?this.layout.furnitureOverrides?.[preset]:this.layout.furnitureDesigns?.find(d=>d.id===id);
  const design=original||(preset?this.presetDesign(preset):null);
  if(id&&!design||this.actionHandle&&!this.confirmActionHandle(false))return;
  this.clearPlacing();this.closeRadial(true);this.catalogDrag=null;
  try{
   const editor=new FurnitureBuilder(this.host,{design,seats:fixedSeats(preset),onSave:draft=>{
    if(!this.edit||!this.arrangementCurrent()||this.furnitureBuilder!==editor||this.bridge.owner()!==owner||this.bridge.workspaceId()!==space)return false;
    const value=globalThis.ConfectoryOfficeFurniture.serializeDesign(draft);
    if(!value||design&&design.id!==value.id)return false;
    const previous=this.layout.furnitureDesigns||[],overrides=this.layout.furnitureOverrides||{};
    if((preset?overrides[preset]:previous.find(d=>d.id===value.id))!==original)return false;
    const kind=preset||'custom:'+value.id;
    const patch=preset?{furnitureOverrides:{...overrides,[preset]:value}}:
      {furnitureDesigns:design?previous.map(d=>d===original?value:d):[...previous,value]};
    const invalidSeat=seatIssue(kind,draft);
    if(invalidSeat){editor.status(invalidSeat);return false}
    if(!this.validPrivateArrangement({...this.layout,...patch}))return false;
    const initial=!original&&(['plant','planter','cafeTable'].includes(preset)||fixedSeats(preset))?design:null;
    const issue=design&&this.sharedFurnitureIssue(kind,draft,initial);
    if(issue){editor.status(issue);return false}
    this.checkpoint();Object.assign(this.layout,patch);
    this.refreshCustomFurnitureCatalog();this.rebuild(true);
    this.setCatalogCategory(preset?furnitureCategories[preset]:'custom');this.armFurniture(kind);
    return true;
   },onClose:()=>{this.furnitureBuilder=null;this.root.inert=false;if(this.active)this.canvas.focus({preventScroll:true})}});
   this.furnitureBuilder=editor;this.root.inert=true;
  }catch{this.bridge.notify?.('가구 편집기를 열지 못했습니다.')}
 }
 refreshCustomFurnitureCatalog(){
  const list=this.root.querySelector('.office-build-items');
  list.querySelectorAll('[data-custom-furniture-card]').forEach(card=>card.remove());
  for(const kind of privatePresetKinds){
   const button=list.querySelector('[data-office-build-kind="'+kind+'"]');
   if(!button.parentElement.hasAttribute('data-preset-card')){
    const card=document.createElement('div'),edit=document.createElement('button');
    card.className='office-custom-furniture-card';card.dataset.presetCard=kind;
    edit.type='button';edit.dataset.officeFurnitureEdit='builtin:'+kind;edit.textContent='✎';
    button.replaceWith(card);card.append(button,edit);
   }
   const name=this.furnitureName(kind);
   button.querySelector('strong').textContent=name;button.setAttribute('aria-label',name+' 배치');
   button.nextElementSibling.setAttribute('aria-label',name+' 편집');
  }
  for(const design of this.layout.furnitureDesigns||[]){
   const card=document.createElement('div');
   card.className='office-custom-furniture-card';
   card.dataset.customFurnitureCard='custom:'+design.id;
   card.innerHTML='<button type="button" data-office-category="custom"><canvas class="office-build-preview" width="104" height="67" aria-hidden="true"></canvas><strong></strong></button><button type="button" data-office-furniture-edit>✎</button>';
   const [place,edit]=card.querySelectorAll('button');
   place.dataset.officeBuildKind=card.dataset.customFurnitureCard;
   place.querySelector('strong').textContent=design.name;
   edit.dataset.officeFurnitureEdit=design.id;edit.setAttribute('aria-label',design.name+' 편집');
   list.append(card);
  }
  this.initCatalogPreviews();this.setCatalogCategory(this.catalogCategory);
 }
 furnitureMeshes(group,kind,pick=null,color=null,options={}){
  const design=this.furnitureDesign(kind);
  if(design){
   const F=globalThis.ConfectoryOfficeFurniture,center=F.origin(design);
   design.drawBoxes??=F.renderBoxes(design.blocks);
   for(const run of design.drawBoxes)this.box(group,...F.axes.map(a=>(run.position[a]+run.size[a]/2-center[a])*F.unit),...F.axes.map(a=>run.size[a]*F.unit),color||run.color,pick);
   if(textKinds.has(kind)){
    design.labelFaces??=this.signFaces(kind,design);
    this.signMeshes(group,kind,pick,color,options,design.labelFaces);
   }
   return;
  }
  const box=(x,y,z,w,h,d,shade)=>this.box(group,x,y,z,w,h,d,shade,pick);
  if(kind==='plant'){box(0,.22,0,.5,.45,.5,'#b38a67');box(0,.6,0,.17,.5,.17,'#6f7952');box(0,.88,0,.62,.55,.58,color||'#608f6e');box(.19,1.2,-.08,.4,.25,.4,'#87aa78')}
  else if(kind==='shelf'){box(0,.7,0,1.3,1.4,.43,color||'#a28a6b');for(let i=0;i<7;i++)box(-.51+i*.16,.88,.235,.12,.65,.1,palette[i%palette.length])}
  else if(kind==='bench'){box(0,.48,0,2.5,.17,.76,color||'#bea57b');box(0,.83,-.35,2.5,.7,.14,'#9e8262');for(const side of [-1,1])box(side*1.05,.24,0,.14,.48,.6,'#6d766c')}
  else if(kind==='planter'){box(0,.34,0,4.2,.68,1.05,color||'#8d7256');box(0,.71,0,4.02,.11,.88,'#554d3e');for(const x of [-1.55,-.77,0,.77,1.55]){box(x,.98,0,.16,.53,.16,'#648662');box(x,1.24,0,.62,.56,.56,'#7c9d70')}}
  else if(kind==='fountain'){const shape=(x,y,z,w,h,d,shade,type='cylinder')=>{this.fountainGeometries??={cylinder:new THREE.CylinderGeometry(1,1,1,16),sphere:new THREE.IcosahedronGeometry(1,0)};const mesh=new THREE.Mesh(this.fountainGeometries[type],this.mat(shade));mesh.position.set(x,y,z);mesh.scale.set(w,h,d);group.add(mesh);if(pick){mesh.userData.pick=pick;this.pickables.push(mesh)}};shape(0,.16,0,2.15,.32,2.15,color||'#a9afa1');shape(0,.37,0,1.86,.16,1.86,'#d4dac7');shape(0,.48,0,1.66,.07,1.66,'#79bdc6');shape(0,.83,0,.33,.68,.33,'#b6cfcb');shape(0,1.18,0,.72,.08,.72,'#8dd3d9');box(0,1.55,0,.12,.72,.12,'#b2e6e5');for(const side of [-1,1])shape(side*.42,1.28,0,.075,.09,.075,'#b2e6e5','sphere')}
  else if(kind==='cafeTable'){box(0,.76,0,1.55,.16,1.55,color||'#d4b481');box(0,.36,0,.22,.72,.22,'#67685a');box(0,.08,0,.85,.13,.85,'#67685a');box(.3,.95,.22,.14,.22,.14,'#f3e8cd')}
  else if(kind==='chair'){box(0,.48,0,.68,.15,.65,color||'#748e83');box(0,.83,-.34,.72,.72,.14,color||'#708a80');for(const side of [-1,1]){box(side*.28,.23,0,.08,.46,.5,'#465450');box(side*.38,.65,0,.1,.11,.6,'#9fb2a0')}}
  else if(textKinds.has(kind))this.signMeshes(group,kind,pick,color,options);
  else if(kind==='wallClock'){
   const style=options.style||0;this.wallGeometry??={cylinder:new THREE.CylinderGeometry(1,1,1,32)};if(style===1)box(0,0,-.025,.8,.8,.12,color||'#a98763');const disc=(radius,depth,z,shade)=>{const mesh=new THREE.Mesh(this.wallGeometry.cylinder,this.mat(shade));mesh.rotation.x=Math.PI/2;mesh.scale.set(radius,depth,radius);mesh.position.z=z;group.add(mesh);if(pick){mesh.userData.pick=pick;this.pickables.push(mesh)}};disc(style===1?.34:.4,.13,0,color||'#b79b65');disc(style===1?.29:.34,.025,.08,style===2?'#bfded5':'#e7e5ce');for(let i=0;i<12;i++){const a=i*Math.PI/6;box(Math.sin(a)*.28,Math.cos(a)*.28,.102,.025,.045,.015,'#465a55')}box(0,.1,.12,.035,.22,.025,'#405349');const hand=new THREE.Group();hand.rotation.z=-Math.PI/3;group.add(hand);this.box(hand,0,.12,.13,.025,.28,.025,'#405349',pick);
  }
  else if(kind==='wallLamp'){
   const style=options.style||0;box(0,0,0,.27,.55,.12,color||'#7a8d7d');box(0,.08,.2,.1,.1,.4,'#c4b692');box(0,.14,.39,style===2?.56:.48,.22,.36,color||'#e2c68c');box(0,.015,.39,.38,.06,.25,'#ffe3a6');
  }
  else{box(0,.13,0,.6,.25,.6,'#545d60');box(0,.88,0,.1,1.5,.1,'#a7aaa0');box(0,1.7,0,.8,.28,.6,color||'#e3c58e')}
 }
 signMeshes(group,kind,pick,color,options,faces=null){
  const box=(x,y,z,w,h,d,shade)=>this.box(group,x,y,z,w,h,d,shade,pick);
  const {width,height,center}=signPanel(kind),mounted=wallKinds.has(kind);
  const style=options.style||0,accent=color||'#e7c58c',back=style===1?'#76583e':style===2?'#294c55':'#354349';
  const text=String(options.text||this.furnitureName(kind)).slice(0,40);
  if(!faces){
   if(!mounted){if(kind==='signpost'){box(0,.13,0,1.2,.18,.55,'#56594f');for(const x of [-.8,.8])box(x,1.08,0,.13,2.1,.15,style===1?'#a0784d':'#84928a')}else{box(0,.08,0,.55,.16,.5,'#626b58');box(0,.68,0,.12,1.25,.13,style===1?'#a0784d':'#84928a')}}
   box(0,center,0,width,height,.18,accent);box(0,center,.105,width-.14,height-.14,.035,back);if(!mounted)box(0,center,-.105,width-.14,height-.14,.035,back);
  }else{
   // The instance accent tints the voxel body as well as the glyphs.
   // Preserve the original contrasting inset and style behind the text.
   for(const z of faces)box(0,center,z-Math.sign(z)*.025,width-.14,height-.14,.035,back);
  }
  if(options.bodyOnly)return;
   const key=[kind,text,accent,style].join('|');let material=this.signpostMaterials.get(key);
   if(!material){const canvas=document.createElement('canvas');canvas.width=512;canvas.height=192;const ctx=canvas.getContext('2d');ctx.clearRect(0,0,512,192);ctx.fillStyle=accent;ctx.textAlign='center';ctx.textBaseline='middle';const lines=text.split('\n').slice(0,2);ctx.font=(style===2?'700 ':'600 ')+(lines.length>1?'51':'66')+'px sans-serif';lines.forEach((line,index)=>ctx.fillText(line,256,192*(index+.5)/lines.length,475));const texture=new THREE.CanvasTexture(canvas);texture.colorSpace=THREE.SRGBColorSpace;this.textures.add(texture);material=new THREE.MeshBasicMaterial({map:texture,transparent:true,side:THREE.DoubleSide});this.signpostMaterials.set(key,material)}
   this.signTextGeometries??=new Map();const geometryKey=width+':'+height;let geometry=this.signTextGeometries.get(geometryKey);if(!geometry)this.signTextGeometries.set(geometryKey,geometry=new THREE.PlaneGeometry(width-.2,height-.18));
  for(const z of faces??(mounted?[.13]:[-.13,.13])){
   const face=new THREE.Mesh(geometry,material);
   face.position.set(0,center,z);face.rotation.y=z<0?Math.PI:0;group.add(face);
   if(pick){face.userData.pick=pick;this.pickables.push(face)}
  }
 }
 registerSeats(prop,room,group){
  const anchors=fixedSeats(prop.kind);
  if(!anchors||room.zone!=='lounge')return;
  const transform={...group.position,rotation:group.rotation.y,scale:group.scale.x};
  for(const anchor of anchors){
   const point=globalThis.ConfectoryOfficeFurniture.worldAction(anchor,transform,room.group.position);
   const chair=prop.kind==='chair';
   const id=fixedSeatId(prop,anchor);
   const spot={id,propId:prop.id,actionId:anchor.id,x:point.x,z:point.z,
    rotation:point.rotation,seated:true,seatHeight:point.y};
   if(chair)spot.chair=group;
   this.world.restSpots.push(spot);
  }
 }
 addPropModel(prop,room,pickable=true){
  const group=new THREE.Group(),rotation=wallKinds.has(prop.kind)?wallRotation(prop.wallFace||'z-'):prop.rotation||0,scale=clamp(prop.scale||1,.75,1.5);const face=prop.wallFace||'z-',mounted=wallKinds.has(prop.kind),normal=face.endsWith('+')?1:-1;group.position.set(mounted&&face[0]==='x'?normal*(room.w/2-.16):prop.x||0,mounted?(prop.y??.9):0,mounted&&face[0]==='z'?normal*(room.d/2-.16):prop.z||0);group.rotation.y=rotation;group.scale.setScalar(scale);room.group.add(group);this.furnitureMeshes(group,prop.kind,pickable?{kind:'prop',id:prop.id}:null,prop.color,prop);
  if(prop.kind==='fountain')for(let index=0;index<12;index++){const drop=this.box(group,0,1.7,0,.065,.1,.065,'#b2e6e5',pickable?{kind:'prop',id:prop.id}:null);drop.userData.dynamic=true;this.world.animated.push({kind:'water',mesh:drop,x:0,z:0,phase:index/12,angle:index/12*Math.PI*2})}
  const dims=this.furnitureFootprint(prop.kind),turned=Math.abs(Math.sin(rotation))>.5;if(!['bench','chair'].includes(prop.kind)&&!wallKinds.has(prop.kind)){
   this.world.obstacle(room,prop.x||0,prop.z||0,(turned?dims[1]:dims[0])*scale,(turned?dims[0]:dims[1])*scale);
   this.world.nav.obstacles.at(-1).furniture=prop;
  }
  this.registerSeats(prop,room,group);
  if(pickable)this.propGroups.set(prop.id,{group,room,prop});
  return group
 }
 initCatalogPreviews(){
  this.catalogPreviewEvents?.abort();this.catalogPreviewEvents=new AbortController();this.catalogPreviews=[];
  const renderer=this.catalogPreviewRenderer||new THREE.WebGLRenderer({canvas:document.createElement('canvas'),alpha:true,antialias:true,preserveDrawingBuffer:true,powerPreference:'low-power'});
  this.catalogPreviewRenderer=renderer;
  renderer.setPixelRatio(Math.min(devicePixelRatio||1,1.5));renderer.setSize(104,67,false);renderer.setClearColor('#000000',0);renderer.outputColorSpace=THREE.SRGBColorSpace;
  for(const button of this.root.querySelectorAll('[data-office-build-kind]')){
   const canvas=button.querySelector('canvas'),context=canvas.getContext('2d'),scene=new THREE.Scene(),camera=new THREE.OrthographicCamera(-1,1,1,-1,.1,30),group=new THREE.Group();
   scene.add(new THREE.HemisphereLight('#fff2d8','#758488',2.1));const light=new THREE.DirectionalLight('#fff1d4',2.2);light.position.set(-3,7,5);scene.add(light);scene.add(group);this.furnitureMeshes(group,button.dataset.officeBuildKind);
   const bounds=new THREE.Box3().setFromObject(group),center=bounds.getCenter(new THREE.Vector3());camera.position.copy(center).add(new THREE.Vector3(5,4,6));camera.lookAt(center);const right=new THREE.Vector3(1,0,0).applyQuaternion(camera.quaternion),up=new THREE.Vector3(0,1,0).applyQuaternion(camera.quaternion);let hw=0,hh=0;for(const x of [bounds.min.x,bounds.max.x])for(const y of [bounds.min.y,bounds.max.y])for(const z of [bounds.min.z,bounds.max.z]){const delta=new THREE.Vector3(x,y,z).sub(center);hw=Math.max(hw,Math.abs(delta.dot(right)));hh=Math.max(hh,Math.abs(delta.dot(up)))}const aspect=104/67,h=Math.max(hh,hw/aspect)*1.18;camera.left=-h*aspect;camera.right=h*aspect;camera.top=h;camera.bottom=-h;camera.updateProjectionMatrix();
   const draw=()=>{renderer.render(scene,camera);context.clearRect(0,0,canvas.width,canvas.height);context.drawImage(renderer.domElement,0,0,canvas.width,canvas.height)};
   draw();this.catalogPreviews.push({canvas,scene,camera,group});
   button.addEventListener('pointerenter',()=>{group.rotation.y=-.22;draw()},{signal:this.catalogPreviewEvents.signal});button.addEventListener('pointerleave',()=>{group.rotation.y=0;draw()},{signal:this.catalogPreviewEvents.signal});
  }
 }
 actorProps(actor){
  const props=actor.props={};for(const key of ['paper','part','frame','specimen','pen','badge','cup','sparks']){const group=new THREE.Group();group.visible=false;props[key]=group;if(['pen','badge','cup'].includes(key)){actor.elbows[1].add(group);group.position.set(0,-.26,.1)}else{actor.body.add(group);group.position.set(0,1.23,.48)}}
  this.box(props.paper,0,0,0,.43,.57,.025,'#efe5d0');for(let i=0;i<4;i++)this.box(props.paper,0,.17-i*.1,.018,.3,.025,.01,'#718b86');this.box(props.part,0,0,0,.4,.28,.36,'#c0b991');for(const x of [-.22,.22])for(const z of [-.13,.13])this.box(props.part,x,0,z,.12,.1,.1,'#7aa3aa');for(const x of [-.26,.26])this.box(props.frame,x,0,0,.1,.5,.1,'#c5cda8');for(const y of [-.22,.22])this.box(props.frame,0,y,0,.52,.08,.1,'#b6c49e');this.box(props.frame,.1,.03,.08,.19,.15,.09,'#6f9c95');this.box(props.specimen,0,0,0,.36,.38,.36,'#87cbd4');this.box(props.pen,0,-.1,.05,.035,.24,.035,'#d3af70');this.box(props.pen,0,-.23,.05,.025,.05,.025,'#354c51');this.box(props.badge,0,0,0,.2,.28,.04,'#e1e8d8');this.box(props.badge,0,.04,.03,.14,.05,.02,'#83b4b7');this.box(props.cup,0,0,0,.22,.25,.2,'#e4d4b6');this.box(props.cup,.14,0,0,.1,.14,.1,'#c3bb9c');props.sparks.position.set(0,.9,.8);for(let i=0;i<6;i++)this.box(props.sparks,Math.sin(i*2.4)*.25,Math.cos(i)*.15,Math.cos(i*1.3)*.2,.045,.045,.045,i%2?'#ffd77e':'#f2ab5d');
  this.box(props.cup,0,.132,0,.17,.018,.15,'#71472d');
 }
 renderMap(){
  this.hoveredMapRoomId=null;
  const rooms=[...this.rooms.values()],measure=document.createElement('canvas').getContext('2d');measure.font='600 2.5px sans-serif';
  const shapes=rooms.map(room=>{const {x,z}=room.group.position,name=room.category.name,w=Math.max(room.w,Math.ceil(measure.measureText(name).width+3)),d=room.d,color=mapColor(room);return {room,x,z,w,d,color,name}});
  const corners=shapes.flatMap(({x,z,w,d})=>[[x-w/2,z-d/2],[x+w/2,z-d/2],[x+w/2,z+d/2],[x-w/2,z+d/2]].map(([px,pz])=>isoPoint(px,pz))),isoMinX=Math.min(...corners.map(p=>p.x))-9,isoMaxX=Math.max(...corners.map(p=>p.x))+9,isoMinY=Math.min(...corners.map(p=>p.y))-9,isoMaxY=Math.max(...corners.map(p=>p.y))+9;
  this.mapBounds={x:isoMinX,z:isoMinY,w:isoMaxX-isoMinX,h:isoMaxY-isoMinY};this.mapView=this.clampMapView(this.mapView||{...this.mapBounds});
  const routeMarkup=preview=>this.world.connections.flatMap(connection=>connection.route.slice(1).map((point,index)=>{const from=connection.route[index],a=isoPoint(from.x,from.z),b=isoPoint(point.x,point.z);return '<line x1="'+a.x+'" y1="'+a.y+'" x2="'+b.x+'" y2="'+b.y+'" stroke="#7f7b74" stroke-width="'+(preview?2.1:2.8)+'" stroke-linecap="round"/>'})).join('');
  const junctionMarkup=preview=>this.world.junctions.map(node=>{const p=isoPoint(node.x,node.z);return '<circle cx="'+p.x+'" cy="'+p.y+'" r="'+(preview?1.25:1.45)+'" fill="#e5ca97" stroke="#4e625a" stroke-width=".55" pointer-events="none"/>'}).join('');
  const fullBlocks=shapes.map(({room,x,z,w,d,color,name})=>{const points=[[x-w/2,z-d/2],[x+w/2,z-d/2],[x+w/2,z+d/2],[x-w/2,z+d/2]].map(([px,pz])=>isoPoint(px,pz)),center=isoPoint(x,z);return '<g data-office-map-room="'+escapeHTML(room.id)+'" role="button" tabindex="0" aria-label="'+escapeHTML(name)+' 방으로 이동" data-current="'+(room.id===this.focusedRoomId)+'"><title>'+escapeHTML(name)+'</title><polygon points="'+points.map(p=>p.x+','+p.y).join(' ')+'" fill="'+color+'" fill-opacity=".37" stroke="'+color+'" stroke-width=".75"/><text x="'+center.x+'" y="'+(center.y+.9)+'" text-anchor="middle" fill="#fff2e3" font-size="2.5" font-weight="600" pointer-events="none">'+escapeHTML(name)+'</text></g>'}).join('');
  const previewBlocks=shapes.map(({x,z,w,d,color})=>{const corners=[[x-w/2,z-d/2],[x+w/2,z-d/2],[x+w/2,z+d/2],[x-w/2,z+d/2]].map(([px,pz])=>isoPoint(px,pz));return '<polygon points="'+corners.map(p=>p.x+','+p.y).join(' ')+'" fill="'+color+'" fill-opacity=".48" stroke="'+color+'" stroke-width=".8" stroke-linejoin="round"/>'}).join('');
  for(const svg of this.host.querySelectorAll('.office-map-preview,.office-map-full')){const preview=svg.classList.contains('office-map-preview'),camera=this.layout.camera,pin=isoPoint(camera.x,camera.z);svg.setAttribute('viewBox',preview?[isoMinX,isoMinY,isoMaxX-isoMinX,isoMaxY-isoMinY].join(' '):[this.mapView.x,this.mapView.z,this.mapView.w,this.mapView.h].join(' '));svg.innerHTML=routeMarkup(preview)+(preview?previewBlocks:fullBlocks)+junctionMarkup(preview)+(preview?'<g data-office-pointer visibility="hidden" pointer-events="none"><circle r="1.9" fill="#fff2dc" stroke="#db8753" stroke-width=".8"/></g>':'<g data-office-camera data-projection="iso" transform="translate('+pin.x+' '+pin.y+')" pointer-events="none">'+mapPin+'</g>')}
  this.updateMiniMapPointer();
  const mapButton=(room,depth=0)=>'<button type="button" data-office-map-list="'+escapeHTML(room.id)+'" style="--map-indent:'+Math.min(depth,6)*11+'px;--map-color:'+mapColor(room)+'"><i></i>'+escapeHTML(room.category.name)+'</button>';
  const listed=new Set(),branch=(parent,depth)=>rooms.filter(room=>(room.category.kind==='Category'||room.id==='__cafe')&&room.parent===parent&&!listed.has(room.id)).map(room=>{listed.add(room.id);return mapButton(room,depth)+branch(room.id,depth+1)}).join('');
  this.root.querySelector('.office-map-list').innerHTML=[this.rooms.get('__lobby'),...['concept','info','feature','module'].map(zone=>this.rooms.get('__'+zone))].filter(Boolean).map(room=>'<section class="office-map-group" aria-label="'+escapeHTML(room.category.name)+'"><div class="office-map-group-title">'+mapButton(room)+'</div><div class="office-map-group-rooms">'+branch(room.id,1)+'</div></section>').join('');
  this.root.querySelectorAll('[data-office-map-room],[data-office-map-list]').forEach(button=>{const id=button.dataset.officeMapRoom||button.dataset.officeMapList,go=()=>{this.closeMap();this.focusRoom(id)};button.onclick=go;button.onkeydown=e=>{if(e.key==='Enter'||e.key===' '){e.preventDefault();go()}};button.onpointerenter=()=>this.setMapHover(id);button.onpointerleave=()=>this.setMapHover(null)});this.updateMapSelection();
 }
 setMapHover(id){if(this.hoveredMapRoomId===id)return;this.hoveredMapRoomId=id;for(const element of this.root.querySelectorAll('[data-office-map-room],[data-office-map-list]'))element.dataset.hover=String((element.dataset.officeMapRoom||element.dataset.officeMapList)===id)}
 updateMapSelection(){for(const button of this.root.querySelectorAll('[data-office-map-room],[data-office-map-list]')){const selected=(button.dataset.officeMapRoom||button.dataset.officeMapList)===this.focusedRoomId;button.dataset.current=String(selected);if(button.matches('button'))button.setAttribute('aria-current',selected?'location':'false')}}
 clampMapView(view){const full=this.mapBounds,scale=clamp(full.w/view.w,1,12),w=full.w/scale,h=full.h/scale,svg=this.root.querySelector('.office-map-full'),unit=Math.max(w/(svg?.clientWidth||560),h/(svg?.clientHeight||500)),padding=100*unit;return {x:clamp(view.x,full.x-padding,full.x+full.w+padding-w),z:clamp(view.z,full.z-padding,full.z+full.h+padding-h),w,h}}
 applyMapView(){const svg=this.root.querySelector('.office-map-full'),view=this.mapView;if(svg&&view)svg.setAttribute('viewBox',[view.x,view.z,view.w,view.h].join(' '))}
 zoomMap(factor,clientX,clientY){const svg=this.root.querySelector('.office-map-full'),rect=svg.getBoundingClientRect(),view=this.mapView,point=svg.createSVGPoint();point.x=clientX??rect.left+rect.width/2;point.y=clientY??rect.top+rect.height/2;const world=point.matrixTransform(svg.getScreenCTM().inverse()),ratio=clamp((this.mapBounds.w/view.w)*factor,1,12),w=this.mapBounds.w/ratio,h=this.mapBounds.h/ratio;this.mapView=this.clampMapView({x:world.x-(world.x-view.x)*w/view.w,z:world.y-(world.y-view.z)*h/view.h,w,h});this.applyMapView()}
 openMap(){const dialog=this.root.querySelector('.office-map-dialog');dialog.hidden=false;this.root.querySelector('.office-map-backdrop').hidden=false;this.mapShield.hidden=false;this.root.classList.add('is-map-open');this.host.querySelector('[data-office-map]')?.setAttribute('aria-expanded','true');dialog.querySelector('[data-office-map-close]').focus()}
 closeMap(){const dialog=this.root.querySelector('.office-map-dialog');dialog.hidden=true;this.root.querySelector('.office-map-backdrop').hidden=true;this.mapShield.hidden=true;this.root.classList.remove('is-map-open');this.host.querySelector('[data-office-map]')?.setAttribute('aria-expanded','false')}
 focusRoom(id,openConnections=false){const room=this.rooms.get(id);if(!room)return;this.stopFollowing();this.focusedRoomId=id;const aspect=this.width/this.height,span=Math.max((room.w+room.d)*.42+6,(room.w+room.d)*.71/aspect+4);Object.assign(this.layout.camera,{x:room.group.position.x,z:room.group.position.z,scale:clamp(this.baseHeight/span,.3,5)});this.updateCamera();this.updateMapSelection();this.saveOffice();this.select('room',id);if(openConnections)this.openConnectedRooms(id)}
 focusActor(id,zoom=true){const actor=this.trackedActor(id);if(!actor)return;Object.assign(this.layout.camera,{x:actor.group.position.x,z:actor.group.position.z,...(zoom?{scale:clamp(this.baseHeight/12,.5,5)}:{})});this.updateCamera();this.saveOffice()}
 fit(){this.stopFollowing();const bounds=this.worldBounds||new THREE.Box3().setFromObject(this.model),size=bounds.getSize(new THREE.Vector3()),center=bounds.getCenter(new THREE.Vector3()),span=Math.max((size.x+size.z)*.42+10,(size.x+size.z)*.71/(this.width/this.height)+10);Object.assign(this.layout.camera,{x:center.x,z:center.z,scale:clamp(this.baseHeight/span,.3,5)});this.focusedRoomId='';this.updateCamera(true);this.saveOffice();if(this.baseHeight/span<.3)this.openMap()}
 updateCamera(navigate=false){if(navigate)this.hideSignTooltip();if(navigate&&(this.radialPick||this.selection)&&!this.actionHandle){this.closeRadial(true);this.inspector.hidden=true}if(!this.camera||!this.width)return;const view=this.layout.camera,scale=clamp(Number(view.scale)||1,.3,5),h=this.baseHeight||30,aspect=this.width/this.height;view.scale=scale;this.camera.left=-h*aspect/2;this.camera.right=h*aspect/2;this.camera.top=h/2;this.camera.bottom=-h/2;this.camera.zoom=scale;const distance=Math.max(65,(this.worldBounds?.getSize(new THREE.Vector3()).length()||50)*1.2);this.camera.far=Math.max(500,distance*4);this.scene.fog.near=distance*2+100;this.scene.fog.far=distance*4+400;this.camera.position.set(view.x+distance,distance,view.z+distance);this.camera.lookAt(view.x,0,view.z);this.camera.updateProjectionMatrix();this.camera.updateMatrixWorld();this.bridge.zoom(scale);for(const marker of this.host.querySelectorAll('[data-office-camera]')){const point=isoPoint(view.x,view.z);marker.setAttribute('transform','translate('+point.x+' '+point.y+')')}this.updateMiniMapPointer()}
 updateMiniMapPointer(){const marker=this.host.querySelector('[data-office-pointer]');if(!marker)return;if(!this.pointerScreen){marker.setAttribute('visibility','hidden');return}const ground=this.ground(this.pointerScreen);if(!ground){marker.setAttribute('visibility','hidden');return}const point=isoPoint(ground.x,ground.z);marker.setAttribute('transform','translate('+point.x+' '+point.y+')');marker.setAttribute('visibility','visible')}
 resize(){const area=this.root.querySelector('.office-scene');if(!area.clientWidth||!area.clientHeight)return;this.width=area.clientWidth;this.height=area.clientHeight;this.renderer.setSize(this.width,this.height,false);const size=this.renderer.getDrawingBufferSize(new THREE.Vector2());for(const mask of Object.values(this.outlineMasks))if(mask.width!==size.x||mask.height!==size.y)mask.setSize(size.x,size.y);this.outlineComposite.uniforms.texel.value.set(1/size.x,1/size.y);this.updateCamera()}
 updateLabels(){
  if(!this.width)return;
  for(const label of this.labelItems){
    if(label.actor?.presentationHidden){label.el.hidden=true;continue}
    const pos=label.position().project(this.camera),x=(pos.x*.5+.5)*this.width,y=(-pos.y*.5+.5)*this.height;
   if(label.kind==='room'&&!label.el.hidden)label.el._naturalWidth=label.el.offsetWidth;
   const roomWidth=label.kind==='room'?(label.el._naturalWidth||0):0;
   label.el.hidden=pos.z>1||x<-(roomWidth/2)||x>this.width+roomWidth/2||y<0||y>this.height||(label.kind==='room'&&this.layout.camera.scale>.9);
   label.el.style.left=x.toFixed(2)+'px';label.el.style.top=y.toFixed(2)+'px';label.el.style.transform='translate(-50%,'+(label.kind==='room'?'-50%':'-100%')+') scale(var(--office-label-scale,1))';
   if(['helper','worker'].includes(label.kind)){
    const actor=this.actors.find(a=>a.id===label.id);if(!actor)continue;const far=this.layout.camera.scale<=.7;label.el.classList.toggle('is-map-pin',far);label.el.hidden||=actor.suspended||actor.role==='worker'&&!far&&(this.layout.camera.scale<1||actor.task.kind==='standby'&&actor.job.state==='idle');label.el.dataset.state=actor.activity.state;if(actor.role==='worker'&&actor.activity.nativeStatus){label.el.dataset.nativeStatus=actor.activity.nativeStatus;label.el.dataset.nativeTask=actor.workerId;}
    const action=this.actorAction(actor),object=this.objectsById.get(actor.activity.objectId),observed=this.objectsById.get(actor.task.kind==='observe'?actor.task.objectId:null),phase=observed?'작업 구경 중 · '+observed.name:this.visualAction(actor),text=actor.role==='worker'?this.jobAction(actor)+(object?' · '+object.name:'')+(this.showHelperCharacters?' / '+phase:''):action,small=label.el.querySelector('small');
    if(small&&small.textContent!==text){small.textContent=text;label.el.setAttribute('aria-label',(actor.role==='worker'?actor.helper.name+' · '+actor.workerLabel:actor.helper.name)+' · '+text)}
    const chip=this.root.querySelector('[data-office-actor="'+CSS.escape(label.id)+'"] span'),chipText=actor.role==='worker'?this.jobAction(actor):action;if(chip&&chip.textContent!==chipText)chip.textContent=chipText;
    const live=this.inspector.querySelector('[data-helper-live-action="'+CSS.escape(label.id)+'"]'),liveText=actor.role==='worker'?phase:text;if(live&&live.textContent!==liveText)live.textContent=liveText;
   }
  }
  const cleaner=this.radialPick?.kind==='cleaner'&&this.radialItem('cleaner',this.radialPick.id),status=this.inspector.querySelector('[data-cleaner-status]');if(cleaner&&status)status.textContent=this.cleanerStatus(cleaner);
  this.positionRadial();this.positionActionHandle();
 }
 outlineMeshes(pick){
  if(!pick)return [];
  const actor=['helper','worker'].includes(pick.kind)?this.actors.find(item=>item.id===pick.id&&!item.suspended&&!item.presentationHidden):null;
  const group=pick.kind==='cleaner'?this.world.cleaners.find(cleaner=>String(cleaner.id)===pick.id)?.group:pick.kind==='room'?this.rooms.get(pick.id)?.group:pick.kind==='storage'?this.stationGroups.get(pick.id)?.group:pick.kind==='sign'?this.world?.signs.get(pick.id)?.group:pick.kind==='station'?this.world?.conceptCubes.get(pick.id)||this.objectStations.get(pick.id)?.group:pick.kind==='prop'?this.propGroups.get(pick.id)?.group:pick.kind==='decor'?this.world?.decorations.get(pick.id)?.group:actor?.group;
  if(!group)return [];
  const meshes=[];group.traverse(mesh=>{if(!mesh.isMesh||mesh===actor?.shadow)return;if(pick.kind==='room'&&mesh.userData.pick?.id!==pick.id&&!mesh.userData.picks?.some(item=>item?.kind==='room'&&item.id===pick.id))return;meshes.push(mesh)});
  return meshes;
 }
 updateOutlines(){
  for(const [mode,pick] of [['selected',this.selection],['hover',this.hoverPick?.kind===this.selection?.kind&&this.hoverPick?.id===this.selection?.id?null:this.hoverPick]]){
   const key=pick?pick.kind+':'+pick.id:'';if(key===this.outlineKeys[mode])continue;
   const layer=mode==='selected'?1:2,next=new Set(this.outlineMeshes(pick));for(const mesh of this.outlineTargets[mode])if(!next.has(mesh))mesh.layers.disable(layer);for(const mesh of next)mesh.layers.enable(layer);
   this.outlineTargets[mode]=next;this.outlineKeys[mode]=key;
  }
 }
 renderTransformFocus(display){
  const layers=[];display?.traverse(mesh=>{if(mesh.isMesh){layers.push([mesh,mesh.layers.mask]);mesh.layers.enable(3)}});const background=this.scene.background,override=this.scene.overrideMaterial,cameraLayers=this.camera.layers.mask,color=this.renderer.getClearColor(new THREE.Color()).clone(),alpha=this.renderer.getClearAlpha();
  this.scene.background=null;this.scene.overrideMaterial=this.outlineMaskMaterial;this.camera.layers.set(3);this.renderer.setClearColor('#000000',0);this.renderer.setRenderTarget(this.outlineMasks.focus);this.renderer.render(this.scene,this.camera);
  this.scene.background=background;this.scene.overrideMaterial=override;this.camera.layers.mask=cameraLayers;this.renderer.setClearColor(color,alpha);for(const [mesh,mask] of layers)mesh.layers.mask=mask;
 }
 renderScene(){
  const selected=this.outlineTargets.selected.size>0,hover=this.outlineTargets.hover.size>0,renderer=this.renderer,transforming=!!(this.actionHandle||this.placingKind);this.root.classList.toggle('is-transforming',transforming);for(const label of this.labelItems)label.el.classList.toggle('is-transform-target',transforming&&label.id===this.actionHandle?.id);
  if(selected||hover){
   const background=this.scene.background,override=this.scene.overrideMaterial,layers=this.camera.layers.mask,clearColor=renderer.getClearColor(new THREE.Color()).clone(),clearAlpha=renderer.getClearAlpha();
   this.scene.background=null;this.scene.overrideMaterial=this.outlineMaskMaterial;renderer.setClearColor('#000000',0);
   for(const [mode,active,layer] of [['selected',selected,1],['hover',hover,2]])if(active){this.camera.layers.set(layer);renderer.setRenderTarget(this.outlineMasks[mode]);renderer.render(this.scene,this.camera)}
   this.camera.layers.mask=layers;this.scene.background=background;this.scene.overrideMaterial=override;renderer.setClearColor(clearColor,clearAlpha);
  }
  if(transforming)this.renderTransformFocus(this.actionPreview?.group||(this.actionHandle?this.radialItem(this.actionHandle.kind,this.actionHandle.id)?.group:this.placementGhost?.group));
  renderer.setRenderTarget(null);renderer.render(this.scene,this.camera);
  if(transforming){const autoClear=renderer.autoClear;renderer.autoClear=false;this.outlineQuad.material=this.focusComposite;renderer.render(this.outlineScene,this.outlineCamera);this.outlineQuad.material=this.outlineComposite;renderer.autoClear=autoClear}
  if(selected||hover){this.outlineComposite.uniforms.selectedActive.value=Number(selected);this.outlineComposite.uniforms.hoverActive.value=Number(hover);const autoClear=renderer.autoClear;renderer.autoClear=false;renderer.render(this.outlineScene,this.outlineCamera);renderer.autoClear=autoClear}
  if(this.actionHandle&&this.transformGizmo?.root.visible){const autoClear=renderer.autoClear;renderer.autoClear=false;renderer.clearDepth();renderer.render(this.transformGizmo.scene,this.camera);renderer.autoClear=autoClear}
 }
 pick(event){const rect=this.canvas.getBoundingClientRect();this.pointer.set((event.clientX-rect.left)/rect.width*2-1,-((event.clientY-rect.top)/rect.height)*2+1);this.raycaster.setFromCamera(this.pointer,this.camera);for(const hit of this.raycaster.intersectObjects(this.pickables,false)){let visible=true;for(let parent=hit.object;parent;parent=parent.parent)if(!parent.visible){visible=false;break}if(!visible)continue;const pick=hit.object.userData.picks?.[hit.instanceId]||hit.object.userData.pick;if(pick)return pick}}
 yogiTargetAt(event){
  if(!this.active||!this.canvas.contains(event.target))return null;let pick=this.pick(event);if(!pick)return null;if(pick.kind==='sign'&&!this.world.signs.has(pick.id))return null;
  const {kind,id}=pick,item=this.radialItem(kind,id),object=this.objectsById.get(id),actor=['helper','worker'].includes(kind)?this.trackedActor(id):null;
  const label=kind==='cleaner'?'청소 로봇 '+(item.id+1):kind==='resource'?'자료실':kind==='room'?item?.category.name:kind==='storage'?item?.name||item?.room.category.name+' 보관함':kind==='sign'?item?.label+' · '+item.text:kind==='station'?object?.name:actor?actor.helper.name+(kind==='worker'?' · '+actor.workerId:''):kind==='decor'?item?.name:kind==='prop'?textKinds.has(item?.prop.kind)?item.prop.text||this.furnitureName(item.prop.kind):this.furnitureName(item?.prop.kind):null;
  if(!label)return null;const rect=this.canvas.getBoundingClientRect();let bounds={left:event.clientX-26,top:event.clientY-26,width:52,height:52};
  const group=item?.group||this.world.conceptCubes.get(id)||this.objectStations.get(id)?.group;if(group){group.updateWorldMatrix(true,true);const box=new THREE.Box3().setFromObject(group);if(!box.isEmpty()){const min=box.min,max=box.max,points=[];for(const x of [min.x,max.x])for(const y of [min.y,max.y])for(const z of [min.z,max.z]){const p=new THREE.Vector3(x,y,z).project(this.camera);points.push({x:rect.left+(p.x+1)*rect.width/2,y:rect.top+(1-p.y)*rect.height/2})}const left=clamp(Math.min(...points.map(p=>p.x)),rect.left,rect.right),right=clamp(Math.max(...points.map(p=>p.x)),rect.left,rect.right),top=clamp(Math.min(...points.map(p=>p.y)),rect.top,rect.bottom),bottom=clamp(Math.max(...points.map(p=>p.y)),rect.top,rect.bottom);if(right>left&&bottom>top)bounds={left,top,width:right-left,height:bottom-top}}}
  return {kind,id,label,bounds}
 }
 focusYogiTarget(kind,id){
  if(kind==='resource'){this.bridge.openCategory('resource',null);return true}
  if(kind==='room'){if(!this.rooms.has(id))return false;this.focusRoom(id);return true}
  const item=this.radialItem(kind,id),object=this.objectsById.get(id);if(kind==='station'&&!object||kind!=='station'&&!item)return false;
  if(['helper','worker'].includes(kind))this.focusActor(id,false);else{const group=item?.group||this.world.conceptCubes.get(id)||this.objectStations.get(id)?.group;if(!group)return false;group.updateWorldMatrix(true,false);const point=group.getWorldPosition(new THREE.Vector3());Object.assign(this.layout.camera,{x:point.x,z:point.z});this.updateCamera();this.saveOffice()}
  this.select(kind,id,false);return true
 }
 ground(event){const rect=this.canvas.getBoundingClientRect();this.pointer.set((event.clientX-rect.left)/rect.width*2-1,-((event.clientY-rect.top)/rect.height)*2+1);this.raycaster.setFromCamera(this.pointer,this.camera);const point=new THREE.Vector3();return this.raycaster.ray.intersectPlane(this.groundPlane,point)?point:null}
 selectStorage(id){const station=this.stationGroups.get(id);if(!station)return;this.stopFollowing();this.selection={kind:'storage',id};this.inspector.hidden=true;this.updateOutlines();this.bridge.openCategory(station.room.zone,station.room.category.kind==='Category'?station.room.id:null)}
 select(kind,id,focus=true,anchor=null,details=false){
  if(['helper','worker'].includes(kind)&&!this.trackedActor(id))return;
  if(kind==='resource'){this.bridge.openCategory('resource',null);return}
  if(!details&&['room','storage','prop','decor','sign','helper','worker','cleaner'].includes(kind)){if(anchor&&this.radialPick?.kind===kind&&this.radialPick.id===id){this.closeRadial(true);this.stopFollowing();return}this.showRadial(kind,id,anchor);return}
  if(this.radialPick&&!details)this.closeRadial(true);
  if(focus){if(['helper','worker'].includes(kind))this.followActor(id);else this.stopFollowing()}
  if(kind==='storage'&&!details){this.selectStorage(id);return}
  let title='',detail='',buttons='',chatId=id;
  if(kind==='storage'){
   const station=this.stationGroups.get(id);if(!station)return;title=station.name||station.room.category.name+' 보관함';detail=station.contents.length.toLocaleString()+(station.room.zone==='resource'?'개 파일 · ':'개 요소 · ')+escapeHTML(station.room.category.name);buttons='<button type="button" data-inspect-storage-open>보관함 열기</button>';
  }else if(kind==='room'){
   const room=this.rooms.get(id);if(!room){this.inspector.hidden=true;this.selection=null;return}title=room.category.name;
   detail=room.id==='__lobby'?'중앙 분수 · 휴게 좌석<br>위쪽 카페 · 라운지로 이어집니다. 사원증 게이트로 새 도우미가 들어옵니다.':room.id==='__resources'?'프로젝트에 사용할 원본 파일 보관<br>'+room.resourceCount.toLocaleString()+'개 파일 · 정보 사무실과 연결되어 있습니다.':room.id==='__cafe'?'카페 카운터 · 테이블 · 라운지 좌석<br>중앙 홀과 연결되어 있습니다.':zones[room.zone].name+'<br>'+room.objects.length.toLocaleString()+'개 요소 · '+room.storages.length+'개 보관함 · 6개 작업 단말';
   buttons=(['Category','ResourceLibrary'].includes(room.category.kind)?'<button type="button" data-inspect-open>카테고리 열기</button>':'')+'<button type="button" data-inspect-focus>방 가까이 보기</button>';
   if(room.storages?.length)detail+='<div class="office-object-list">'+room.storages.map(storage=>details?'<span>보관함 '+(storage.index+1)+' · '+storage.contents.length.toLocaleString()+'개 요소</span>':'<button type="button" data-office-storage="'+escapeHTML(storage.id)+'">보관함 '+(storage.index+1)+' · '+storage.contents.length.toLocaleString()+'개 요소</button>').join('')+'</div>';
   const jobs=this.workerActors.filter(worker=>!worker.presentationHidden&&worker.job.roomId===room.id&&worker.job.state!=='idle');
   if(jobs.length)detail+='<div class="office-object-list"><small>이 방의 작업</small>'+jobs.map(worker=>details?'<span>'+escapeHTML(worker.helper.name+' · '+worker.workerLabel)+' — '+escapeHTML(this.objectsById.get(worker.activity.objectId)?.name||'대상 확인 중')+' · '+escapeHTML(this.jobAction(worker))+'</span>':'<button type="button" data-office-worker="'+escapeHTML(worker.id)+'">'+escapeHTML(worker.helper.name+' · '+worker.workerLabel)+' — '+escapeHTML(this.objectsById.get(worker.activity.objectId)?.name||'대상 확인 중')+' · '+escapeHTML(this.jobAction(worker))+'</button>').join('')+'</div>';
   // The connected-room radial menu contains the room hierarchy.
  }else if(kind==='helper'||kind==='worker'){
   const actor=this.actors.find(a=>a.id===id);if(!actor)return;title=actor.role==='worker'?actor.helper.name+' · '+actor.workerLabel:actor.helper.name;chatId=actor.helperId;
   const object=this.objectsById.get(actor.activity.objectId);if(actor.role==='worker')detail='작업 상태 · <strong data-worker-job-state="'+escapeHTML(id)+'">'+escapeHTML(this.jobAction(actor))+'</strong><span class="office-character-activity"><br>캐릭터 · <span data-helper-live-action="'+escapeHTML(id)+'">'+escapeHTML(this.visualAction(actor))+'</span></span>';
   else{const helper=actor.helper,title=this.source.helperTitles?.[helper.id]||helper.shortDescription||helper.description||helper.role||'도우미',workerStates=(helper.workers||[]).map(raw=>{const [name,state]=Array.isArray(raw)?['Worker '+raw[0],raw[1]]:[raw.label||raw.id,raw.state],tone=raw.jobLabel||(['error','conflict'].includes(state)?'문제 발생':['working','writing','review','reading'].includes(state)?'작업 중':'대기 중');return '<span class="office-helper-worker-state" title="'+escapeHTML(name)+' · '+tone+'" aria-label="'+escapeHTML(name)+' · '+tone+'" data-state="'+escapeHTML(state)+'"></span>'}).join('');detail='<div class="office-helper-profile"><strong>'+escapeHTML(title)+'</strong><p>'+escapeHTML(helper.status||'함께할 작업을 기다리고 있습니다.')+'</p><div class="office-helper-worker-states" role="group" aria-label="소유한 Worker">'+workerStates+'</div></div>'}
   buttons=(this.bridge.canChat?.(chatId)!==false?'<button type="button" data-inspect-chat>'+ (actor.role==='worker'?'담당 도우미에게 대화':'대화 열기')+'</button>':'')+'<button type="button" data-inspect-follow aria-pressed="'+String(this.following===id)+'">'+(this.following===id?'따라가기 해제':'따라가기')+'</button>'+(actor.role==='worker'&&object?'<button type="button" data-inspect-object="'+escapeHTML(object.id)+'">작업 요소 열기</button>':'');
   if(actor.activity?.hiddenTarget){detail='<p>작업 중</p>';buttons=buttons.replace(/<button[^>]*data-inspect-object[^>]*>.*?<\/button>/g,'')}
  }else if(kind==='cleaner'){
   const cleaner=this.radialItem(kind,id);if(!cleaner)return;title='청소 로봇 '+(cleaner.id+1);detail='<strong data-cleaner-status>'+escapeHTML(this.cleanerStatus(cleaner))+'</strong><br>발자국 · 작업 폐기물 · 커피 자국 청소';
  }else if(kind==='station'){
   const object=this.objectsById.get(id);if(!object)return;title=object.name;detail=escapeHTML(object.kind);buttons='<button type="button" data-inspect-open>'+(object.kind==='Category'?'카테고리 열기':'요소 열기')+'</button>';
  }else if(kind==='prop'||kind==='decor'){
   const entry=kind==='prop'?this.propGroups.get(id):this.world.decorations.get(id);if(!entry)return;title=textKinds.has(entry.prop.kind)?entry.prop.text||this.furnitureName(entry.prop.kind):kind==='prop'?this.furnitureName(entry.prop.kind):entry.name;detail=escapeHTML(entry.room.category.name)+' · '+escapeHTML(this.furnitureName(entry.prop.kind)||'작업실 가구');buttons='';
  }else if(kind==='sign'){
   const sign=this.world.signs.get(id);if(!sign)return;title=sign.label;detail=escapeHTML(sign.text).replaceAll('\n','<br>')+'<br>'+escapeHTML(sign.room.category.name)+' · 간판';buttons='';
  }else return;
  this.selection={kind,id};this.updateOutlines();this.inspector.classList.toggle('is-radial-detail',details);this.inspector.hidden=false;this.inspector.innerHTML=(details?'':'<header><strong>'+escapeHTML(title)+'</strong><button type="button" data-inspect-close aria-label="선택 정보 닫기">×</button></header>')+'<div class="office-inspector-detail">'+detail+'</div>'+(details?'':'<div class="office-inspector-actions">'+buttons+'</div>');
  this.inspector.querySelector('[data-inspect-close]')?.addEventListener('click',()=>{this.inspector.hidden=true;this.selection=null;this.updateOutlines();this.stopFollowing()});this.inspector.querySelector('[data-inspect-open]')?.addEventListener('click',()=>kind==='station'&&this.objectsById.get(id)?.kind==='Category'?this.bridge.openCategory(zoneOf(this.objectsById.get(id)),id):this.bridge.openObject(id));this.inspector.querySelector('[data-inspect-storage-open]')?.addEventListener('click',()=>this.selectStorage(id));this.inspector.querySelector('[data-inspect-focus]')?.addEventListener('click',()=>this.focusRoom(id));this.inspector.querySelector('[data-inspect-chat]')?.addEventListener('click',event=>{event.stopPropagation();this.bridge.chat(chatId)});this.inspector.querySelector('[data-inspect-follow]')?.addEventListener('click',()=>{if(this.following===id)this.stopFollowing();else this.followActor(id);this.updateRadialActorFollow();this.select(kind,id,false,null,details)});
  this.inspector.querySelector('[data-inspect-object]')?.addEventListener('click',event=>this.bridge.openObject(event.currentTarget.dataset.inspectObject));
  this.inspector.querySelector('[data-inspect-rotate]')?.addEventListener('click',()=>{const prop=this.propGroups.get(id)?.prop;if(!prop)return;this.checkpoint();prop.rotation=((prop.rotation||0)+Math.PI/2)%(Math.PI*2);this.saveOffice();this.rebuild()});
  this.inspector.querySelector('[data-inspect-remove]')?.addEventListener('click',()=>{this.checkpoint();this.layout.props=this.layout.props.filter(p=>p.id!==id);this.selection=null;this.updateOutlines();this.inspector.hidden=true;this.saveOffice();this.rebuild()});
  this.inspector.querySelectorAll('[data-office-room]').forEach(button=>button.onclick=()=>this.focusRoom(button.dataset.officeRoom));this.inspector.querySelectorAll('[data-office-storage]').forEach(button=>button.onclick=()=>this.selectStorage(button.dataset.officeStorage));this.inspector.querySelectorAll('[data-office-worker]').forEach(button=>button.onclick=()=>{this.select('worker',button.dataset.officeWorker)});this.root.querySelectorAll('.office-label').forEach(el=>el.classList.toggle('is-selected',el.dataset.officeId===id));if(mobileOffice()&&['helper','worker'].includes(kind)&&!details)this.inspector.hidden=true;if(details)this.positionRadial();if(focus)this.bridge.announce(title+' 선택');
 }
 openSelected(kind,id){if(kind==='resource')this.bridge.openCategory('resource',null);else if(kind==='cleaner')this.followActor('cleaner:'+id);else if(kind==='helper')this.bridge.chat(id);else if(kind==='worker')this.select('worker',id);else if(kind==='room')this.focusRoom(id);else if(kind==='storage')this.selectStorage(id);else if(kind==='station'){const object=this.objectsById.get(id);if(object?.kind==='Category')this.bridge.openCategory(zoneOf(object),id);else this.bridge.openObject(id)}}
 arrangementCurrent(){return !this.disposed&&this.active&&this.bridge.canArrange?.()!==false}
 checkpointLayout(){return checkpointOfficeLayout(this.layout,this.edit?this.arrangeSnapshot:this.actionHandle?.before)}
 arrangementState(){return structuredClone({rooms:this.layout.rooms,stations:this.layout.stations,storages:this.layout.storages,decorations:this.layout.decorations,signs:this.layout.signs,cleaners:this.layout.cleaners||{},props:this.layout.props,furnitureDesigns:this.layout.furnitureDesigns||[],furnitureOverrides:this.layout.furnitureOverrides||{}})}
 checkpoint(){this.undo.push(this.arrangementState());if(this.undo.length>30)this.undo.shift();this.redo=[];this.updateUndo()}
 updateUndo(){this.root.querySelector('[data-office-undo]').disabled=!this.undo.length;this.root.querySelector('[data-office-redo]').disabled=!this.redo.length}
 historyStep(direction){if(!this.arrangementCurrent())return false;if(this.actionHandle){this.cancelActionHandle(false);return}const from=direction==='undo'?this.undo:this.redo,to=direction==='undo'?this.redo:this.undo;if(!from.length)return;to.push(this.arrangementState());Object.assign(this.layout,from.pop());this.selection=null;this.closeRadial();this.clearPlacing();this.refreshCustomFurnitureCatalog();this.rebuild()}
 setBuildHint(message){const hint=this.root.querySelector('[data-office-build-hint]');if(hint)hint.textContent=message}
 roomAt(point){return [...this.rooms.values()].find(room=>Math.abs(point.x-room.group.position.x)<room.w/2-.3&&Math.abs(point.z-room.group.position.z)<room.d/2-.3)}
 tileInRoom(room,point){return {x:snapGrid(point.x-room.group.position.x,-room.w/2+.5),z:snapGrid(point.z-room.group.position.z,-room.d/2+.5)}}
 furnitureWallSize(kind,design=this.furnitureDesign(kind)){
  if(!design)return wallSizes[kind];
  if(this.furnitureDesign(kind)===design&&design.wallSize)return design.wallSize;
  const F=globalThis.ConfectoryOfficeFurniture,b=F.bounds(design.blocks),origin=F.origin(design);
  // The label is anchored at the origin, even when its frame is edited.
  const size=['x','y'].map((axis,i)=>Math.max(
   textKinds.has(kind)?wallSizes[kind][i]-.14:0,
   2*F.unit*Math.max(Math.abs(b.min[axis]-origin[axis]),Math.abs(b.max[axis]-origin[axis]))));
  if(this.furnitureDesign(kind)===design)design.wallSize=size;
  return size;
 }
 mountedDesignIssue(kind,design){
  // During an arrangement the scene does not refresh its room list.
  // Reject an outdated projection rather than attaching to a new room.
  const topology=source=>JSON.stringify(source.objects.filter(o=>o.kind==='Category').map(o=>[o.id,o.parent,zoneOf(o)]));
  if(topology(this.source)!==topology(this.bridge.read()))return '방 구성이 변경되었습니다. 배치를 취소하고 다시 열어 주십시오.';
  const size=this.furnitureWallSize(kind,design);
  // Never use the nearest-wall placement helper to validate a saved mount.
  for(const prop of this.layout.props){
   if(prop.kind!==kind)continue;
   const room=this.rooms.get(prop.roomId),face=prop.wallFace,offset=face?.[0]==='x'?prop.z:prop.x;
   if(!room||!face||!Number.isFinite(offset))return '기존 가구의 방과 벽면을 확인할 수 없습니다.';
   const issue=this.wallMountIssue(kind,room,face,offset,prop.y??.9,prop.scale||1,prop,size);
   if(issue)return room.category.name+' ('+prop.x+', '+prop.z+') · '+issue;
  }
  return '';
 }
 wallMountIssue(kind,room,face,offset,y,scale=1,ignore=null,candidate=null){
  if(!room||!face)return '높은 벽을 가리켜 배치해 주십시오.';
  const [width,height]=(candidate||this.furnitureWallSize(kind)).map(n=>n*scale);
  const segment=this.world.wallSegments.find(s=>s.roomId===room.id&&s.face===face&&offset-width/2>=s.a+.12&&offset+width/2<=s.b-.12&&y-height/2>=.1&&y+height/2<=s.height-.08);
  if(!segment)return '벽의 모서리나 출입구와 겹칩니다. 넓은 벽면을 선택하십시오.';
  const overlap=this.layout.props.some(p=>{
   if(p.id===ignore?.id||!wallKinds.has(p.kind)||p.roomId!==room.id||p.wallFace!==face)return false;
   const [w,h]=candidate&&p.kind===kind?candidate:this.furnitureWallSize(p.kind);
   return Math.abs((face[0]==='x'?p.z:p.x)-offset)<(w*(p.scale||1)+width)/2+.1&&Math.abs((p.y??.9)-y)<(h*(p.scale||1)+height)/2+.06;
  });
  return overlap?'다른 벽 장식과 겹칩니다. 옆으로 옮겨 주십시오.':''
 }
 wallPlacement(kind,world,scale=1,ignore=null,face=null,roomId=null,height=.9){
  const [width,h]=this.furnitureWallSize(kind).map(n=>n*scale),choices=[];
  for(const segment of this.world.wallSegments){const room=this.rooms.get(segment.roomId);if(!room||face&&segment.face!==face||roomId&&room.id!==roomId||segment.height<h+.2||segment.b-segment.a<width+.24)continue;const axis=segment.face[0],along=axis==='x'?'z':'x',sign=segment.face.endsWith('+')?1:-1,raw=world[along]-room.group.position[along],offset=clamp(Math.round(raw*2)/2,segment.a+width/2+.13,segment.b-width/2-.13),y=clamp(height,h/2+.11,segment.height-h/2-.09),x=axis==='x'?sign*(room.w/2-.16):offset,z=axis==='z'?sign*(room.d/2-.16):offset,distance=Math.hypot(world.x-room.group.position.x-x,world.z-room.group.position.z-z),reason=this.wallMountIssue(kind,room,segment.face,offset,y,scale,ignore);choices.push({room,x,z,y,wallFace:segment.face,rotation:wallRotation(segment.face),distance,reason})}
  choices.sort((a,b)=>a.distance-b.distance);const best=choices[0];return best&&best.distance<=3?{...best,valid:!best.reason}:{room:null,x:world.x,z:world.z,y:height,rotation:0,reason:'높은 벽을 가리켜 배치해 주십시오.',valid:false}
 }
 wallHit(event,kind,scale=1,ignore=null){
  const rect=this.canvas.getBoundingClientRect();this.pointer.set((event.clientX-rect.left)/rect.width*2-1,-((event.clientY-rect.top)/rect.height)*2+1);this.raycaster.setFromCamera(this.pointer,this.camera);const hits=[];
  for(const segment of this.world.wallSegments){const room=this.rooms.get(segment.roomId);if(!room||segment.height<1)continue;const axis=segment.face[0],along=axis==='x'?'z':'x',normal=new THREE.Vector3();normal[axis]=1;const value=room.group.position[axis]+(segment.face.endsWith('+')?1:-1)*(axis==='x'?room.w:room.d)/2,point=this.raycaster.ray.intersectPlane(new THREE.Plane(normal,-value),new THREE.Vector3());if(!point||point.y<0||point.y>segment.height+.06)continue;const offset=point[along]-room.group.position[along];if(offset<segment.a||offset>segment.b)continue;hits.push({point,segment,distance:this.raycaster.ray.origin.distanceTo(point)})}
  hits.sort((a,b)=>a.distance-b.distance);const hit=hits[0];return hit?this.wallPlacement(kind,hit.point,scale,ignore,hit.segment.face,hit.segment.roomId,hit.point.y):null
 }
 furniturePlacementIssue(kind,room,x,z,rotation=0,scale=1,ignore=null,candidate=null,fixed=false){
  if(wallKinds.has(kind))return this.wallMountIssue(kind,room,ignore?.wallFace,ignore?.wallFace?.[0]==='x'?z:x,ignore?.y??.9,scale,ignore);
  if(!room)return '방 바닥 위에 놓아 주십시오.';
  const dims=candidate||this.furnitureFootprint(kind),turned=Math.abs(Math.sin(rotation))>.5,w=(turned?dims[1]:dims[0])*scale,d=(turned?dims[0]:dims[1])*scale;
  if(Math.abs(x)+w/2>room.w/2-.35||Math.abs(z)+d/2>room.d/2-.35)return '가구가 방 밖으로 나갑니다. 방 안쪽으로 옮겨 주십시오.';
  const worldX=room.group.position.x+x,worldZ=room.group.position.z+z,original=this.movingPropOriginal?.id===ignore?.id?this.movingPropOriginal:ignore,oldRoom=original&&this.rooms.get(original.roomId),oldX=oldRoom?.group.position.x+(original?.x||0),oldZ=oldRoom?.group.position.z+(original?.z||0);
  // Café chairs are intentionally tucked under the original table clearance.
  // Keep that pair only for the same sampled footprint and untouched poses.
  const tucked=other=>fixed&&kind==='chair'&&other?.kind==='cafeTable'&&
   other.roomId===room.id&&this.originalPlacement(other);
  const overlaps=prop=>{if(prop.id===ignore?.id||wallKinds.has(prop.kind)||tucked(prop))return false;const other=this.rooms.get(prop.roomId),size=candidate&&prop.kind===kind?candidate:this.furnitureFootprint(prop.kind),side=Math.abs(Math.sin(prop.rotation||0))>.5,ow=(side?size[1]:size[0])*(prop.scale||1),od=(side?size[0]:size[1])*(prop.scale||1);return other&&Math.abs(worldX-other.group.position.x-prop.x)<(w+ow)/2+.2&&Math.abs(worldZ-other.group.position.z-prop.z)<(d+od)/2+.2};
  const collision=[...this.layout.props,...[...this.world.decorations.values()].map(item=>item.prop)].find(overlaps);
  if(collision)return (this.furnitureName(collision.kind)||'다른 사물')+' 배치 영역과 겹칩니다. 빈 공간으로 옮겨 주십시오.';
  if(this.world.nav.obstacles.some(obstacle=>{
   // Only preserve pre-existing clearance to static architecture. Moved
   // items, furniture and resizes always go through the normal checks.
   if(fixed&&!obstacle.furniture&&!obstacle.fixtureId||tucked(obstacle.furniture))return false;
   if(candidate&&obstacle.furniture?.kind===kind){
    const copy=obstacle.furniture;
    if(copy.id===ignore?.id)return false;
    const side=Math.abs(Math.sin(copy.rotation||0))>.5,factor=copy.scale||1;
    const dimensions=this.world.nav.obstacleBounds(obstacle.x,obstacle.z,candidate[side?1:0]*factor,candidate[side?0:1]*factor);
    return Math.abs(worldX-obstacle.x)<(w+dimensions.w)/2+.05&&Math.abs(worldZ-obstacle.z)<(d+dimensions.d)/2+.05;
   }
   if(ignore?.kind==='workbench'&&obstacle.fixtureId===ignore.id)return false;
   if(!candidate&&ignore&&ignore.kind!=='bench'&&Math.abs(obstacle.x-oldX)<.01&&Math.abs(obstacle.z-oldZ)<.01)return false;
   return Math.abs(worldX-obstacle.x)<(w+obstacle.w)/2+.05&&Math.abs(worldZ-obstacle.z)<(d+obstacle.d)/2+.05
  }))return '벽이나 고정 시설과 겹칩니다. 빈 공간으로 옮겨 주십시오.';
  return ''
 }
 canPlaceFurniture(...args){return !this.furniturePlacementIssue(...args)}
 isSceneClient(event){const rect=this.root.querySelector('.office-scene').getBoundingClientRect(),catalog=this.root.querySelector('.office-build-catalog');return event.clientX>=rect.left&&event.clientX<=rect.right&&event.clientY>=rect.top&&event.clientY<(catalog.hidden?rect.bottom:Math.min(rect.bottom,catalog.getBoundingClientRect().top))}
 clearPlacing(){this.placingKind=null;this.placingRotation=0;this.placementPointer=null;this.placementCandidate=null;if(this.placementGhost){this.placementGhost.group.removeFromParent();for(const material of this.placementGhost.materials)material.dispose();this.placementGhost=null}this.root.querySelectorAll('[data-office-build-kind]').forEach(button=>button.setAttribute('aria-pressed','false'))}
 setCatalogCategory(category){
  if(!['all','plants','lounge','utility','wall','custom'].includes(category))return;this.catalogCategory=category;this.root.querySelectorAll('[data-office-build-category]').forEach(button=>button.setAttribute('aria-pressed',String(button.dataset.officeBuildCategory===category)));this.root.querySelectorAll('[data-office-build-kind]').forEach(button=>button.hidden=category!=='all'&&button.dataset.officeCategory!==category);this.root.querySelectorAll('[data-custom-furniture-card],[data-preset-card]').forEach(card=>card.hidden=category!=='all'&&card.querySelector('[data-office-build-kind]').dataset.officeCategory!==category);this.root.querySelector('.office-build-items').scrollLeft=0;if(this.placingKind&&category!=='all'&&(this.placingKind.startsWith('custom:')?'custom':furnitureCategories[this.placingKind])!==category)this.clearPlacing()
 }
 armFurniture(kind){if(!this.arrangementCurrent())return false;if(!this.edit||!this.furnitureName(kind))return;if(this.actionHandle&&!this.confirmActionHandle(false))return;this.clearPlacing();this.closeRadial(true);this.moveTarget=null;this.placingKind=kind;const group=new THREE.Group(),materials=[];this.furnitureMeshes(group,kind);group.traverse(mesh=>{if(!mesh.isMesh)return;const material=mesh.material.clone();material.transparent=true;material.opacity=.67;material.depthWrite=false;mesh.material=material;materials.push(material)});this.scene.add(group);group.visible=false;this.placementGhost={group,materials};this.root.querySelector('[data-office-build-kind="'+kind+'"]')?.setAttribute('aria-pressed','true');this.setBuildHint(this.furnitureName(kind)+(wallKinds.has(kind)?' · 높은 벽면에 붙여 놓으십시오. 방향은 벽에 맞춰집니다.':'을 원하는 방의 칸으로 끌어놓으십시오. Q/E 회전')+' · Enter 배치 · Esc 취소');this.canvas.focus({preventScroll:true})}
 updatePlacementGhost(event){
  if(!this.placementGhost)return;this.placementPointer={clientX:event.clientX,clientY:event.clientY};const group=this.placementGhost.group;if(!this.isSceneClient(event)){group.visible=false;this.placementCandidate=null;return}
  const point=this.ground(event);if(!point){group.visible=false;this.placementCandidate=null;return}
  let candidate;if(wallKinds.has(this.placingKind))candidate=this.wallHit(event,this.placingKind)||this.wallPlacement(this.placingKind,point);else{const room=this.roomAt(point),{x,z}=room?this.tileInRoom(room,point):{x:snapGrid(point.x),z:snapGrid(point.z)},rotation=this.placingRotation,reason=this.furniturePlacementIssue(this.placingKind,room,x,z,rotation);candidate={room,x,z,rotation,reason,valid:!reason}}
  const {room,x,z,rotation,valid}=candidate;group.visible=true;group.position.set((room?.group.position.x||0)+x,wallKinds.has(this.placingKind)?candidate.y:.1,(room?.group.position.z||0)+z);group.rotation.y=rotation;for(const material of this.placementGhost.materials)material.color?.set(valid?'#b8d8bd':'#d98379');this.placementCandidate=candidate;

 }
 dropFurniture(event){if(!this.arrangementCurrent())return false;this.updatePlacementGhost(event);const candidate=this.placementCandidate;if(!candidate?.valid){const reason=candidate?.reason||'가구를 놓을 수 있는 방 바닥을 선택하십시오.';this.setBuildHint(reason);this.bridge.notify?.(reason);return false}const {room,x,z,rotation,wallFace,y}=candidate,kind=this.placingKind;const prop={id:crypto.randomUUID(),roomId:room.id,kind,x,z,rotation,scale:1,...(textKinds.has(kind)?{text:this.furnitureName(kind),style:0}:{}),...(wallKinds.has(kind)?{wallFace,y}:{})};if(!this.validPrivateArrangement({...this.layout,props:[...this.layout.props,prop]}))return false;this.checkpoint();this.layout.props.push(prop);this.clearPlacing();this.rebuild(true);this.showRadial('prop',prop.id);this.setBuildHint(this.furnitureName(kind)+'을 '+room.category.name+'에 배치했습니다.');return true}
 closeRadial(clearSelection=false){
  this.closeFurnitureUse();
  const menu=this.root.querySelector('.office-radial-menu'),appearance=this.root.querySelector('.office-appearance-menu'),connected=this.root.querySelector('.office-connected-rooms');
  if(this.inspector.parentElement!==this.root)this.root.append(this.inspector);
  menu.hidden=true;menu.replaceChildren();appearance.hidden=true;appearance.replaceChildren();connected.hidden=true;connected.replaceChildren();this.closeSignEditor();this.hideAppearanceTooltip();this.hideSignTooltip();
  if(this.inspector.classList.contains('is-radial-detail')){this.inspector.hidden=true;this.inspector.classList.remove('is-radial-detail')}
  this.root.querySelectorAll('.office-label.is-radial-selected').forEach(label=>label.classList.remove('is-radial-selected'));
  this.radialPick=null;this.radialLockedPosition=null;this.connectedRoomPage=0;if(clearSelection){this.radialAnchor=null;this.selection=null;this.updateOutlines()}
 }
 radialItem(kind,id){return kind==='resource'?this.rooms.get(id):kind==='cleaner'?this.world.cleaners.find(cleaner=>String(cleaner.id)===id):kind==='room'?this.rooms.get(id):kind==='storage'?this.stationGroups.get(id):kind==='sign'?this.world.signs.get(id):kind==='decor'?this.world.decorations.get(id):['helper','worker'].includes(kind)?this.trackedActor(id):this.propGroups.get(id)}
 signTextForPick(pick){if(pick?.kind==='sign')return this.world.signs.get(pick.id)?.text||'';const item=pick?.kind==='prop'&&this.propGroups.get(pick.id);return item&&textKinds.has(item.prop.kind)?item.prop.text||this.furnitureName(item.prop.kind):''}
 hideSignTooltip(){const tooltip=this.root.querySelector('.office-sign-tooltip');if(tooltip)tooltip.hidden=true}
 showSignTooltip(text,event){
  if(!text||this.actionHandle||this.placingKind){this.hideSignTooltip();return}const tooltip=this.root.querySelector('.office-sign-tooltip'),root=this.root.getBoundingClientRect(),anchor=event.currentTarget?.getBoundingClientRect?.(),x=(event.clientX??anchor?.left??root.left)-root.left,y=(event.clientY??anchor?.top??root.top)-root.top;tooltip.textContent=text;tooltip.hidden=false;const catalog=this.root.querySelector('.office-build-catalog'),limit=this.height-(catalog.hidden?0:catalog.offsetHeight),width=tooltip.offsetWidth,height=tooltip.offsetHeight;tooltip.style.left=clamp(x+12,8,Math.max(8,this.width-width-8))+'px';tooltip.style.top=clamp(y-height-12<8?y+14:y-height-12,8,Math.max(8,limit-height-8))+'px';
 }
 showRadial(kind,id,anchor=null){
  if(this.actionHandle||!['room','storage','prop','decor','sign','helper','worker','cleaner'].includes(kind))return;
  const item=this.radialItem(kind,id);if(!item)return;
  this.closeFurnitureUse();this.hideSignTooltip();this.closeSignEditor();const previous=this.radialPick;this.radialAnchor=kind==='room'?(anchor||(previous?.kind==='room'&&previous.id===id?this.radialAnchor:null)):null;this.radialLockedPosition=null;
  if(!['helper','worker','cleaner'].includes(kind))this.stopFollowing();
  this.moveTarget=null;this.radialPick={kind,id};this.selection={kind,id};this.inspector.hidden=true;this.inspector.classList.remove('is-radial-detail');this.updateOutlines();
  const appearance=this.root.querySelector('.office-appearance-menu'),connected=this.root.querySelector('.office-connected-rooms');appearance.hidden=true;appearance.replaceChildren();connected.hidden=true;connected.replaceChildren();this.connectedRoomPage=0;
  const name=kind==='cleaner'?'청소 로봇 '+(item.id+1):kind==='room'?item.category.name:kind==='storage'?(item.name||item.room.category.name+' 보관함'):kind==='helper'?item.helper.name:kind==='worker'?item.helper.name+' · '+item.workerLabel:kind==='sign'?item.label:kind==='decor'?item.name:textKinds.has(item.prop.kind)?item.prop.text||this.furnitureName(item.prop.kind):this.furnitureName(item.prop.kind);
  const fixture=kind==='storage'||kind==='sign'||kind==='prop'&&(textKinds.has(item.prop.kind)||wallKinds.has(item.prop.kind))||kind==='decor'&&item.prop.kind==='workbench';
  const actions=kind==='cleaner'?[['follow',this.following==='cleaner:'+id?'따라가기 해제':'따라가기','◎'],['style','스타일','◇'],['color','색상','◈']]:['helper','worker'].includes(kind)
   ?[["follow",this.following===id?'따라가기 해제':'따라가기','◎'],...(kind==='helper'?(this.bridge.canChat?.(id)!==false?[['chat','대화하기','▤']]:[]):[['owner','주인 찾기','⌖']])]
   :[['rearrange','재배치','✥'],...(kind==='sign'||kind==='prop'&&textKinds.has(item.prop.kind)?[['text','문구','✎']]:[]),...(fixture?[['style','스타일','◇']]:[]),['color','색상','◈'],...(kind==='room'?[['focus','방 가까이 보기','⌖'],...(['Category','ResourceLibrary'].includes(item.category.kind)?[['open',item.zone==='resource'?'자료 열기':'카테고리 열기','▣']]:[]),['connected','연결된 방','↗']]:kind==='storage'?[['open','보관함 열기','▣']]:kind==='decor'&&item.prop.kind==='workbench'?[['open',item.room.zone==='resource'?'자료 열기':zones[item.room.zone].short+' 브라우저','▣']]:[]),...(kind==='prop'||kind==='decor'&&item.prop.kind!=='workbench'?[['duplicate','복제','⊕'],['delete','삭제','×']]:[])].filter(([action])=>this.bridge.canArrange?.()!==false||!['text','duplicate','delete','rearrange','style','color'].includes(action));
  if(this.edit&&this.arrangementCurrent()&&['prop','decor'].includes(kind)&&this.editableFurniture(item.prop.kind))
   actions.push(['edit-furniture','가구 원형 편집','✎']);
  if(this.canInspectSeats(kind,id,item))actions.push(['use-furniture','좌석 정보','ⓘ']);
  const menu=this.root.querySelector('.office-radial-menu');
  if(this.inspector.parentElement!==this.root)this.root.append(this.inspector);
  const bust=kind==='helper'?(item.helper.bustImage||item.helper.image?.replace(/(lumi|tori|vex)\.png$/,'$1-bust.png')):'';
  menu.innerHTML='<div class="office-radial-name-card"><button type="button" class="office-radial-name" data-office-radial-name aria-label="'+escapeHTML(name)+' 상세 보기" aria-expanded="false">'+escapeHTML(name)+'</button>'+(bust?'<img class="office-radial-helper-bust" src="'+escapeHTML(bust)+'" data-fallback="'+escapeHTML(item.helper.image||'')+'" alt="'+escapeHTML(name)+' 일러스트">':'')+'</div>'+actions.map(([action,label,icon],index)=>{const angle=(actions.length===3?index*90:-30+index*240/Math.max(1,actions.length-1))*Math.PI/180,x=actions.length===2?(index?-82:82):Math.cos(angle)*80,y=actions.length===2?8:Math.sin(angle)*80;return '<button type="button" role="menuitem" data-office-radial="'+action+'" aria-label="'+escapeHTML(label)+'"'+(['style','color','connected','use-furniture'].includes(action)?' aria-expanded="false"':'')+' style="--radial-x:'+x.toFixed(1)+'px;--radial-y:'+y.toFixed(1)+'px;--radial-delay:'+(index*65)+'ms"><span aria-hidden="true">'+icon+'</span><small>'+label+'</small></button>'}).join('');
  const portrait=menu.querySelector('.office-radial-helper-bust');if(portrait)portrait.onerror=()=>{const fallback=portrait.dataset.fallback;if(fallback&&portrait.getAttribute('src')!==fallback)portrait.src=fallback;else portrait.remove()};
  menu.querySelector('.office-radial-name-card').insertBefore(this.inspector,portrait||null);
  menu.hidden=false;this.root.querySelectorAll('.office-label').forEach(label=>label.classList.toggle('is-radial-selected',label.dataset.officeId===id));this.positionRadial();
  menu.querySelector('[data-office-radial-name]').onclick=()=>{this.closeFurnitureUse();const button=menu.querySelector('[data-office-radial-name]'),card=button.parentElement,expanded=button.getAttribute('aria-expanded')==='true';if(expanded){this.inspector.hidden=true;this.inspector.classList.remove('is-radial-detail');card.classList.remove('is-expanded');button.setAttribute('aria-expanded','false');this.radialLockedPosition=null}else{this.radialLockedPosition={x:parseFloat(menu.style.left),y:parseFloat(menu.style.top)};this.select(kind,id,false,null,true);card.classList.add('is-expanded');button.setAttribute('aria-expanded','true')}this.positionRadial()};
  menu.querySelectorAll('[data-office-radial]').forEach(button=>button.onclick=event=>{if(button.dataset.officeRadial==='chat')event.stopPropagation();this.radialAction(button.dataset.officeRadial)});
  const nameButton=menu.querySelector('[data-office-radial-name]'),text=this.signTextForPick({kind,id});if(text){nameButton.onpointerenter=nameButton.onpointermove=event=>this.showSignTooltip(text,event);nameButton.onpointerleave=nameButton.onblur=()=>this.hideSignTooltip();nameButton.onfocus=event=>{if(nameButton.matches(':focus-visible'))this.showSignTooltip(text,event)}}
 }
 positionRadial(){
  if(!this.radialPick||!this.width)return;const {kind,id}=this.radialPick,menu=this.root.querySelector('.office-radial-menu'),item=this.radialItem(kind,id);if(!item){this.closeRadial();return}
  const catalog=this.root.querySelector('.office-build-catalog'),limit=this.height-(catalog.hidden?0:catalog.offsetHeight),detailOpen=this.inspector.classList.contains('is-radial-detail')&&!this.inspector.hidden;
  let x,y;if(kind==='room'&&this.radialAnchor){const rect=this.root.getBoundingClientRect();x=this.radialAnchor.clientX-rect.left;y=this.radialAnchor.clientY-rect.top}else{item.group.updateWorldMatrix(true,false);const world=item.group.getWorldPosition(new THREE.Vector3());if(['helper','worker'].includes(kind))world.y+=kind==='helper'?1.35:.7;const point=world.project(this.camera);x=(point.x*.5+.5)*this.width;y=(-point.y*.5+.5)*this.height}
  const nameCard=menu.querySelector('.office-radial-name-card'),portraitHeight=menu.querySelector('.office-radial-helper-bust')?.offsetHeight||0,nameHeight=menu.querySelector('[data-office-radial-name]')?.offsetHeight||42,maxY=Math.max(175,limit-112),locked=detailOpen&&this.radialLockedPosition;
  // Size the description from the viewport, never from its previously constrained height.
  // Make room for an expanded card by moving the menu instead of shrinking it each frame.
  if(detailOpen){const height=Math.min(180,Math.max(40,maxY-89-nameHeight-portraitHeight));this.inspector.style.maxHeight=height+'px';this.inspector.querySelector('.office-inspector-detail').style.maxHeight=(height-2)+'px'}
  else{this.inspector.style.removeProperty('max-height');this.inspector.querySelector('.office-inspector-detail')?.style.removeProperty('max-height')}
  const cardWidth=detailOpen?Math.min(300,this.width-24):nameCard?.offsetWidth||158,cardHeight=(nameCard?.offsetHeight||nameHeight)+portraitHeight,side=detailOpen?cardWidth/2+8:105,minY=Math.min(maxY,Math.max(175,89+cardHeight));
  let left=clamp(locked?locked.x:x,side,Math.max(side,this.width-side)),top=clamp(locked?locked.y:y,minY,maxY);
  const controls=this.host.querySelector('.workspace-view-controls'),controlRect=controls?.getBoundingClientRect(),rootRect=this.root.getBoundingClientRect(),controlBottom=controlRect?.bottom-rootRect.top,clearLeft=controlRect?.right-rootRect.left+8;
  if(controlRect?.width&&getComputedStyle(controls).visibility!=='hidden'&&left-cardWidth/2<clearLeft&&top-81-cardHeight<controlBottom+8&&top-81>controlRect.top-rootRect.top){
   if(clearLeft+cardWidth<=this.width-8)left=Math.max(left,clearLeft+cardWidth/2);
   else top=Math.min(maxY,Math.max(top,controlBottom+89+cardHeight))
  }
  menu.style.left=left+'px';menu.style.top=top+'px';this.positionAppearance();this.positionConnectedRooms()
 }
 updateRadialActorFollow(){
  const pick=this.radialPick,button=this.root.querySelector('[data-office-radial="follow"]');if(!pick||!button||!['helper','worker','cleaner'].includes(pick.kind))return;
  const active=this.following===(pick.kind==='cleaner'?'cleaner:'+pick.id:pick.id),label=active?'따라가기 해제':'따라가기';button.setAttribute('aria-label',label);button.setAttribute('aria-pressed',String(active));button.querySelector('small').textContent=label;button.querySelector('span').textContent=active?'◉':'◎'
 }
 overlayObstacles(){
  const root=this.root.getBoundingClientRect();return [this.host.querySelector('.workspace-view-controls'),this.host.closest('#workspace')?.querySelector('.bubble-dock')].filter(element=>element&&getComputedStyle(element).visibility!=='hidden').map(element=>element.getBoundingClientRect()).filter(rect=>rect.width&&rect.height&&rect.bottom>root.top&&rect.top<root.bottom).map(rect=>({left:rect.left-root.left-6,right:rect.right-root.left+6,top:rect.top-root.top-6,bottom:rect.bottom-root.top+6}));
 }
 positionAppearance(){
  const panel=this.root.querySelector('.office-appearance-menu');if(panel.hidden)return;const radial=this.root.querySelector('.office-radial-menu'),anchor=radial.querySelector('[data-office-radial="'+panel.dataset.action+'"]');if(!anchor)return;
  const rootRect=this.root.getBoundingClientRect(),anchorRect=anchor.getBoundingClientRect(),catalog=this.root.querySelector('.office-build-catalog'),limit=this.height-(catalog.hidden?0:catalog.offsetHeight),x=anchorRect.left-rootRect.left+anchorRect.width/2,y=anchorRect.top-rootRect.top+anchorRect.height/2,buttons=[...panel.querySelectorAll('button')],count=buttons.length,radius=count>4?(this.width<520?88:104):82,spread=count>4?1.34:.85,radialX=parseFloat(radial.style.left),radialY=parseFloat(radial.style.top),outward=Math.atan2(y-radialY,x-radialX),directions=[outward,...Array.from({length:16},(_,i)=>i*Math.PI/8)],blocked=this.overlayObstacles(),others=[...radial.querySelectorAll('button')].map(button=>button.getBoundingClientRect()).map(rect=>({x:rect.left-rootRect.left+rect.width/2,y:rect.top-rootRect.top+rect.height/2}));
  const placement=(direction,dx,dy)=>{const points=buttons.map((_,index)=>{const angle=direction+(index-(count-1)/2)*2*spread/Math.max(1,count-1);return{x:x+dx+Math.cos(angle)*radius,y:y+dy+Math.sin(angle)*radius}});let penalty=Math.hypot(dx,dy)*.05;for(const point of points){penalty+=1000*(Math.max(0,30-point.x)**2+Math.max(0,point.x-(this.width-30))**2+Math.max(0,30-point.y)**2+Math.max(0,point.y-(limit-30))**2);for(const rect of blocked){const distance=Math.hypot(Math.max(rect.left-point.x,0,point.x-rect.right),Math.max(rect.top-point.y,0,point.y-rect.bottom));penalty+=1000*Math.max(0,26-distance)**2}for(const other of others)penalty+=100*Math.max(0,50-Math.hypot(point.x-other.x,point.y-other.y))**2}return{points,penalty}};
  const best=[[0,0],[36,0],[-36,0],[0,36],[0,-36],[60,0],[-60,0],[0,60]].flatMap(([dx,dy])=>directions.map(direction=>placement(direction,dx,dy))).sort((a,b)=>a.penalty-b.penalty)[0];panel.style.left=x+'px';panel.style.top=y+'px';buttons.forEach((button,index)=>{button.style.setProperty('--choice-x',best.points[index].x-x+'px');button.style.setProperty('--choice-y',best.points[index].y-y+'px')});this.positionAppearanceTooltip()
 }
 hideAppearanceMenu(){const panel=this.root.querySelector('.office-appearance-menu');panel.hidden=true;panel.replaceChildren();this.hideAppearanceTooltip();this.root.querySelectorAll('[data-office-radial="style"],[data-office-radial="color"]').forEach(button=>button.setAttribute('aria-expanded','false'))}
 hideConnectedRooms(){const panel=this.root.querySelector('.office-connected-rooms');panel.hidden=true;panel.replaceChildren();this.root.querySelector('[data-office-radial="connected"]')?.setAttribute('aria-expanded','false')}
 positionConnectedRooms(){const panel=this.root.querySelector('.office-connected-rooms');if(panel.hidden)return;const anchor=this.root.querySelector('[data-office-radial="connected"]');if(!anchor)return;const root=this.root.getBoundingClientRect(),rect=anchor.getBoundingClientRect(),catalog=this.root.querySelector('.office-build-catalog'),dock=this.host.closest('#workspace')?.querySelector('.bubble-dock'),dockRect=dock?.getBoundingClientRect(),limit=Math.min(this.height-(catalog.hidden?0:catalog.offsetHeight),dockRect?.height?dockRect.top-root.top-8:Infinity),width=panel.offsetWidth,height=panel.offsetHeight,x=rect.left-root.left+rect.width/2,y=rect.top-root.top+rect.height/2;panel.style.left=clamp(x-width/2,8,Math.max(8,this.width-width-8))+'px';panel.style.top=clamp(y+35,8,Math.max(8,limit-height-8))+'px'}
 openConnectedRooms(id,page=0){
  const room=this.rooms.get(id),panel=this.root.querySelector('.office-connected-rooms');if(!room)return;this.hideAppearanceMenu();const parent=this.rooms.get(room.parent),children=[...this.rooms.values()].filter(child=>child.parent===id).sort((a,b)=>a.category.name.localeCompare(b.category.name,'ko')),pageSize=this.width<520?3:4,pages=Math.max(1,Math.ceil(children.length/pageSize));this.connectedRoomPage=clamp(page,0,pages-1);
  panel.innerHTML='<strong>연결된 방</strong><button type="button" role="menuitem" class="office-connected-parent" '+(parent?'data-office-connected-room="'+escapeHTML(parent.id)+'"':'disabled')+'>↖ 상위 방 · '+escapeHTML(parent?.category.name||'없음')+'</button><div class="office-connected-children"><small>하위 방</small>'+(children.length?children.slice(this.connectedRoomPage*pageSize,(this.connectedRoomPage+1)*pageSize).map(child=>'<button type="button" role="menuitem" data-office-connected-room="'+escapeHTML(child.id)+'">↘ '+escapeHTML(child.category.name)+'</button>').join(''):'<span>하위 방 없음</span>')+'</div>'+(pages>1?'<div class="office-connected-pages"><button type="button" data-office-connected-page="prev" '+(this.connectedRoomPage===0?'disabled':'')+' aria-label="이전 방 목록">‹</button><span>'+String(this.connectedRoomPage+1)+' / '+pages+'</span><button type="button" data-office-connected-page="next" '+(this.connectedRoomPage===pages-1?'disabled':'')+' aria-label="다음 방 목록">›</button></div>':'');
  panel.hidden=false;this.root.querySelector('[data-office-radial="connected"]')?.setAttribute('aria-expanded','true');panel.querySelectorAll('[data-office-connected-room]').forEach(button=>button.onclick=()=>this.focusRoom(button.dataset.officeConnectedRoom,true));panel.querySelectorAll('[data-office-connected-page]').forEach(button=>button.onclick=()=>this.openConnectedRooms(id,this.connectedRoomPage+(button.dataset.officeConnectedPage==='next'?1:-1)));this.positionConnectedRooms()
 }
 hideAppearanceTooltip(){const tooltip=this.root.querySelector('.office-appearance-tooltip');if(tooltip)tooltip.hidden=true}
 positionAppearanceTooltip(){const tooltip=this.root.querySelector('.office-appearance-tooltip');if(tooltip.hidden||!this.appearanceTooltipButton?.isConnected)return;const rect=this.appearanceTooltipButton.getBoundingClientRect(),root=this.root.getBoundingClientRect(),catalog=this.root.querySelector('.office-build-catalog'),limit=this.height-(catalog.hidden?0:catalog.offsetHeight),width=tooltip.offsetWidth,height=tooltip.offsetHeight,x=rect.left-root.left,y=rect.top-root.top,blocked=this.overlayObstacles(),positions=[[x+rect.width/2-width/2,y-height-8],[x+rect.width/2-width/2,y+rect.height+8],[x+rect.width+8,y],[x-width-8,y]].map(([left,top])=>({left:clamp(left,8,Math.max(8,this.width-width-8)),top:clamp(top,8,Math.max(8,limit-height-8))}));for(const point of positions)point.penalty=blocked.reduce((sum,r)=>sum+Math.max(0,Math.min(point.left+width,r.right)-Math.max(point.left,r.left))*Math.max(0,Math.min(point.top+height,r.bottom)-Math.max(point.top,r.top)),0);positions.sort((a,b)=>a.penalty-b.penalty);tooltip.style.left=positions[0].left+'px';tooltip.style.top=positions[0].top+'px'}
 openAppearanceMenu(action,kind,id){if(!this.arrangementCurrent())return false;
  const item=this.radialItem(kind,id),panel=this.root.querySelector('.office-appearance-menu');if(!item)return;this.closeSignEditor();this.hideConnectedRooms();const target=kind==='cleaner'?((this.layout.cleaners??={})[id]??={}):kind==='room'?(this.layout.rooms[id]??={}):kind==='storage'?(this.layout.storages[id]??={}):kind==='sign'?(this.layout.signs[id]??={}):kind==='decor'?(this.layout.decorations[id]??={...item.prop}):item.prop;
  const choices=action==='style'?[{value:'0',label:kind==='cleaner'?'원형':'기본형'},{value:'1',label:kind==='cleaner'?'사각형':'원목형'},{value:'2',label:kind==='cleaner'?'탐사형':'하이테크형'}]:[{value:'default',label:'기본 색상'},...(kind==='prop'&&item.prop.kind==='plant'?['#85a27a','#8fbdb5','#b5899f','#ceb77c']:arrangeColors).map((color,index)=>({value:color,label:['모래','민트','청록','코랄','크림'][index],color}))];
  panel.innerHTML=choices.map(choice=>'<button type="button" role="menuitemradio" aria-label="'+choice.label+'" aria-checked="'+String(action==='style'?Number(choice.value)===(target.style??0):choice.value===(target.color||'default'))+'" data-office-appearance-value="'+choice.value+'">'+(choice.color?'<i style="background:'+choice.color+'" aria-hidden="true"></i>':'<span aria-hidden="true">'+(action==='style'?Number(choice.value)+1:'↺')+'</span>')+'</button>').join('');panel.dataset.action=action;panel.setAttribute('aria-label',action==='style'?'스타일 선택':'색상 선택');panel.hidden=false;this.root.querySelectorAll('[data-office-radial="style"],[data-office-radial="color"]').forEach(button=>button.setAttribute('aria-expanded',String(button.dataset.officeRadial===action)));this.positionAppearance();
  panel.querySelectorAll('[data-office-appearance-value]').forEach(button=>{const show=()=>{const label=button.getAttribute('aria-label'),selected=button.getAttribute('aria-checked')==='true',tooltip=this.root.querySelector('.office-appearance-tooltip');this.appearanceTooltipButton=button;tooltip.textContent=label+(selected?' · 현재 적용됨':' · 선택하여 적용');tooltip.hidden=false;this.positionAppearanceTooltip()};button.onfocus=()=>{if(button.matches(':focus-visible'))show()};button.onblur=()=>this.hideAppearanceTooltip();button.onpointerdown=event=>{if(event.pointerType==='touch')show()};button.onpointerup=event=>{if(event.pointerType==='touch')this.hideAppearanceTooltip()};button.onclick=()=>{if(!this.arrangementCurrent()||!button.isConnected)return;const value=button.dataset.officeAppearanceValue;const current=action==='style'?String(target.style??0):target.color||'default';if(value===current)return;this.hideAppearanceTooltip();this.checkpoint();if(action==='style')target.style=Number(value);else if(value==='default')delete target.color;else target.color=value;if(kind==='cleaner')this.world.applyCleanerAppearance(item);else this.rebuild(true);this.saveOffice();this.showRadial(kind,id);this.openAppearanceMenu(action,kind,id);this.root.querySelector('.office-appearance-menu [aria-checked="true"]')?.focus({preventScroll:true})}})
 }
 canInspectSeats(kind,id,item){
  return this.active&&!this.disposed&&this.bridge.canInspectFurniture?.()===true&&
   this.owner===this.bridge.owner()&&this.renderedWorkspaceId===this.bridge.workspaceId()&&
   (kind==='prop'||kind==='decor')&&item?.prop.id===id&&!!fixedSeats(item.prop.kind)&&
   item.room.zone==='lounge'&&this.rooms.get(item.room.id)===item.room&&item.room.id===item.prop.roomId;
 }
 closeFurnitureUse(){
  const panel=this.root.querySelector('.office-furniture-use');
  if(panel.hidden)return;
  panel.hidden=true;panel.replaceChildren();
  this.root.querySelector('[data-office-radial="use-furniture"]')?.setAttribute('aria-expanded','false');
 }
 openFurnitureUse(kind,id,item){
  const panel=this.root.querySelector('.office-furniture-use');
  if(!panel.hidden){this.closeFurnitureUse();return}
  if(!this.canInspectSeats(kind,id,item))return;
  const {prop,room}=item;
  const seats=placedSeats(item,this.world.restSpots,this.furnitureDesign(prop.kind));
  if(!seats.length)return;
  this.hideAppearanceMenu();
  const anchor=this.root.querySelector('[data-office-radial="use-furniture"]');
  const add=(parent,tag,text='')=>{
   const el=document.createElement(tag);el.textContent=text;parent.append(el);return el;
  };
  const header=add(panel,'header');
  add(header,'strong','가구 사용 정보');
  const close=add(header,'button','×');
  close.type='button';close.dataset.furnitureUseClose='';close.setAttribute('aria-label','닫기');
  close.onclick=()=>{this.closeFurnitureUse();anchor?.focus({preventScroll:true})};
  add(panel,'p',room.category.name+' · '+this.furnitureName(prop.kind));
  add(panel,'small',(this.edit?'배치 미리보기 · ':'')+'작업실 기준 (m) · +Z 방향 0°');
  const list=add(panel,'div');list.dataset.furnitureUseActions='';
  const number=n=>Number(n.toFixed(5));
  for(const [index,seat] of seats.entries()){
   const row=add(list,'div');row.className='office-furniture-use-action';
   add(row,'strong','앉기 '+(index+1));
   if(!seat){add(row,'span','연결 확인 불가');continue}
   row.dataset.seatId=seat.id;row.dataset.anchorId=seat.actionId;
   const angle=number((seat.rotation*180/Math.PI%360+360)%360);
   add(row,'span','연결 확인 · 방향 '+angle+'°');
   add(row,'div','X '+number(seat.x)+' · Y '+number(seat.seatHeight)+' · Z '+number(seat.z));
  }
  anchor?.setAttribute('aria-expanded','true');panel.hidden=false;close.focus({preventScroll:true});
 }
 radialAction(action){
  const pick=this.radialPick;if(!pick)return;const {kind,id}=pick,item=this.radialItem(kind,id);
  if(action==='use-furniture'){this.openFurnitureUse(kind,id,item);return}
  this.closeFurnitureUse();if(!item)return;
  if(['text','duplicate','delete','rearrange','style','color'].includes(action)&&this.bridge.canArrange?.()===false){this.bridge.notify?.('쓰기 권한이 없습니다.');return}
  if(kind==='cleaner'&&action==='follow'){if(this.following==='cleaner:'+id)this.stopFollowing();else this.followActor('cleaner:'+id);this.updateRadialActorFollow();return}
  if(['helper','worker'].includes(kind)){
   if(action==='follow'){if(this.following===id)this.stopFollowing();else this.followActor(id);this.updateRadialActorFollow();return}
   if(action==='owner'&&kind==='worker'){const host=this.helperActors.find(actor=>actor.id===item.helperId);if(!host)return;this.closeRadial(true);this.select('helper',host.id,false);this.followActor(host.id);return}
   if(action==='chat'&&kind==='helper'){this.closeRadial(true);this.bridge.chat(item.helperId);return}
  }
  if(action==='focus'&&kind==='room'){this.focusRoom(id);return}
  if(action==='connected'&&kind==='room'){const panel=this.root.querySelector('.office-connected-rooms');if(panel.hidden)this.openConnectedRooms(id);else this.hideConnectedRooms();return}
  if(action==='open'&&kind==='room'){this.bridge.openCategory(item.zone,item.zone==='resource'?null:id);return}
  if(action==='open'&&kind==='storage'){this.selectStorage(id);return}
  if(action==='open'&&kind==='decor'&&item.prop.kind==='workbench'){this.bridge.openCategory(item.room.zone,item.room.category.kind==='Category'?item.room.id:null);return}
  if(action==='text'&&(kind==='sign'||kind==='prop'&&textKinds.has(item.prop.kind))){this.openSignEditor(kind,id);return}
  if(action==='edit-furniture'&&['prop','decor'].includes(kind)){
   const target=this.editableFurniture(item.prop.kind);
   if(target)this.openFurnitureBuilder(target);
   return;
  }
  if(action==='duplicate'&&(kind==='prop'||kind==='decor'&&item.prop.kind!=='workbench')){this.duplicateFurniture(item);return}
  if(action==='delete'&&(kind==='prop'||kind==='decor'&&item.prop.kind!=='workbench')){this.checkpoint();if(kind==='prop')this.layout.props=this.layout.props.filter(prop=>prop.id!==id);else this.layout.decorations[id]={...item.prop,deleted:true};this.closeRadial(true);this.rebuild();this.saveOffice();return}
  if(action==='rearrange'){this.startRearrange(kind,id);return}
  if(['style','color'].includes(action)){const panel=this.root.querySelector('.office-appearance-menu');if(!panel.hidden&&panel.dataset.action===action)this.hideAppearanceMenu();else this.openAppearanceMenu(action,kind,id)}
 }
 closeSignEditor(){this.signEditorToken=null;const panel=this.root.querySelector('.office-sign-editor');if(panel)panel.hidden=true;this.root.querySelector('[data-office-radial="text"]')?.setAttribute('aria-expanded','false')}
 openSignEditor(kind,id){if(!this.arrangementCurrent())return false;
  const panel=this.root.querySelector('.office-sign-editor');if(!panel.hidden){this.closeSignEditor();return}this.hideAppearanceMenu();this.hideConnectedRooms();const token=this.signEditorToken={},item=this.radialItem(kind,id),target=kind==='sign'?(this.layout.signs[id]??={}):item.prop,input=panel.querySelector('textarea'),button=this.root.querySelector('[data-office-radial="text"]'),root=this.root.getBoundingClientRect(),anchor=button.getBoundingClientRect();
  panel.querySelector('label').textContent=(kind==='sign'?'간판':this.furnitureName(item.prop.kind))+' 문구';panel.setAttribute('aria-label','문구 편집');input.value=target.text||item.text||this.furnitureName(item.prop?.kind)||'간판';panel.hidden=false;panel.style.left=clamp(anchor.left-root.left+anchor.width/2-120,8,Math.max(8,this.width-248))+'px';panel.style.top=clamp(anchor.bottom-root.top+10,8,Math.max(8,this.height-panel.offsetHeight-8))+'px';button?.setAttribute('aria-expanded','true');input.focus();input.select();
  panel.onsubmit=event=>{event.preventDefault();if(!this.arrangementCurrent()||this.signEditorToken!==token||panel.hidden)return;const value=input.value.trim().slice(0,40);if(!value)return;this.checkpoint();target.text=value;this.closeSignEditor();this.rebuild(true);this.saveOffice();this.showRadial(kind,id)};panel.querySelector('[data-office-sign-cancel]').onclick=()=>{if(this.signEditorToken===token)this.closeSignEditor()}
 }
 duplicateFurniture(item){if(!this.arrangementCurrent())return false;
  const source=item.prop,room=item.room;if(!source||!room)return;if(wallKinds.has(source.kind)){let spot;for(const delta of [2,-2,3,-3,4,-4]){const world=item.group.getWorldPosition(new THREE.Vector3());world[source.wallFace[0]==='x'?'z':'x']+=delta;const candidate=this.wallPlacement(source.kind,world,source.scale||1,null,source.wallFace,room.id,source.y??.9);if(candidate.valid){spot=candidate;break}}if(!spot){this.bridge.notify?.('복제할 벽면 공간이 없습니다.');return}const copy={...source,id:crypto.randomUUID(),x:spot.x,z:spot.z,y:spot.y,wallFace:spot.wallFace,rotation:spot.rotation};
   if(!this.validPrivateArrangement({...this.layout,props:[...this.layout.props,copy]}))return;
   this.checkpoint();this.layout.props.push(copy);this.closeRadial(true);this.rebuild(true);this.saveOffice();this.startRearrange('prop',copy.id);return}let spot=null;for(let radius=1;radius<=6&&!spot;radius++)for(const [dx,dz] of [[radius,0],[-radius,0],[0,radius],[0,-radius],[radius,radius],[-radius,-radius],[radius,-radius],[-radius,radius]]){const x=snapGrid(source.x+dx,-room.w/2+.5),z=snapGrid(source.z+dz,-room.d/2+.5);if(this.canPlaceFurniture(source.kind,room,x,z,source.rotation||0,source.scale||1)){spot={x,z};break}}
  if(!spot){this.setBuildHint('복제할 빈 공간이 없습니다. 주변 가구를 옮긴 뒤 다시 시도하십시오.');return}
  const copy={...source,...spot,id:crypto.randomUUID(),roomId:room.id};
  if(!this.validPrivateArrangement({...this.layout,props:[...this.layout.props,copy]}))return;
  this.checkpoint();this.layout.props.push(copy);this.closeRadial(true);this.rebuild(true);this.saveOffice();this.startRearrange('prop',copy.id);this.canvas.focus({preventScroll:true})
 }
 startRearrange(kind,id){if(!this.arrangementCurrent())return false;
  if(this.bridge.canArrange?.()===false||['room','storage','station'].includes(kind)&&this.bridge.canWrite?.(id)===false){this.bridge.notify?.('쓰기 권한이 없습니다.');return}
  this.clearActionPreview();this.updateActionFeedback();const anchor=this.radialAnchor,item=this.radialItem(kind,id),anchorPoint=kind==='room'&&anchor?this.ground(anchor):null,anchorOffset=anchorPoint&&item?anchorPoint.sub(item.group.getWorldPosition(new THREE.Vector3())):null;this.closeRadial();this.stopFollowing();this.setGizmoHover(null);const startWorld=item.group.getWorldPosition(new THREE.Vector3());this.actionHandle={kind,id,anchor,anchorOffset,origin:{x:startWorld.x,z:startWorld.z,roomId:item.room?.id},activeAxis:null,before:this.arrangementState()};this.selection={kind,id};this.updateOutlines();this.root.querySelector('.office-action-handle').hidden=false;this.positionActionHandle();this.setBuildHint(kind==='prop'&&wallKinds.has(item.prop.kind)?'벽면을 따라 끌어 옮기십시오. 방향은 벽에 맞춰집니다. Enter 확정 · Esc 취소':'사물을 끌어 이동하거나 화살표를 끌어 한 축으로 이동하십시오. Q/E 회전 · Enter 확정 · Esc 취소');this.canvas.focus({preventScroll:true})
 }
 sizeValues(kind){return kind==='room'?[0,2,4]:kind==='storage'?[.75,1,1.2,1.4]:[.75,1,1.25,1.5]}
 resizeActive(step){if(!this.arrangementCurrent())return false;
  const state=this.actionHandle,item=state&&this.radialItem(state.kind,state.id),target=this.actionTarget();if(!item||!target||state.kind==='decor'&&item.prop.kind==='workbench')return;
  const values=this.sizeValues(state.kind),current=state.kind==='room'?target.size||0:target.scale||1,index=values.reduce((best,value,i)=>Math.abs(value-current)<Math.abs(values[best]-current)?i:best,0),next=values[clamp(index+step,0,values.length-1)];if(next===current)return;
  if(!state.moveCandidate&&['prop','decor'].includes(state.kind)){const reason=this.furniturePlacementIssue(item.prop.kind,item.room,item.prop.x,item.prop.z,item.prop.rotation||0,next,item.prop);if(reason){this.setBuildHint(reason);this.bridge.notify?.(reason);return}}
  if(state.kind==='room'){const currentExtra=this.layout.rooms[state.id]?.size||0,w=item.w-currentExtra+next,d=item.d-currentExtra+next,candidate=state.moveCandidate,center=candidate?{x:candidate.worldX,z:candidate.worldZ}:item.group.position,collision=[...this.rooms.values()].find(room=>room!==item&&Math.abs(room.group.position.x-center.x)<(room.w+w)/2+.4&&Math.abs(room.group.position.z-center.z)<(room.d+d)/2+.4);if(collision){const reason='주변 방과 겹쳐 크기를 바꿀 수 없습니다.';this.setBuildHint(reason);this.bridge.notify?.(reason);return}target.size=next}else target.scale=next;
  this.rebuild(true);this.setBuildHint('크기를 변경했습니다. Enter 확정 · Esc 취소')
 }
 hitActionTarget(event){
  const state=this.actionHandle,item=state&&this.radialItem(state.kind,state.id),display=this.actionPreview?.group||item?.group;if(!display)return false;
  const rect=this.canvas.getBoundingClientRect();this.pointer.set((event.clientX-rect.left)/rect.width*2-1,-((event.clientY-rect.top)/rect.height)*2+1);this.raycaster.setFromCamera(this.pointer,this.camera);display.updateWorldMatrix(true,true);
  return this.raycaster.intersectObject(display,true).some(hit=>{for(let parent=hit.object;parent;parent=parent.parent)if(!parent.visible)return false;return true})
 }
 initTransformGizmo(){
  const scene=new THREE.Scene(),root=new THREE.Group(),assets=new Set(),controls=new Map(),pickables=[];scene.add(root);root.visible=false;this.transformGizmo={scene,root,assets,controls,pickables};
  scene.add(new THREE.HemisphereLight('#fff2d8','#536257',1.3));const light=new THREE.DirectionalLight('#fff1d6',2.1);light.position.set(-4,8,5);scene.add(light);
  const track=asset=>{assets.add(asset);return asset},lit=color=>track(new THREE.MeshLambertMaterial({color,fog:false}));
  const extrude=(shape,depth,bevel=.035)=>track(new THREE.ExtrudeGeometry(shape,{depth,bevelEnabled:true,bevelSize:bevel,bevelThickness:bevel,bevelSegments:2,steps:1,curveSegments:40}));
  const guides=new Map();this.transformGizmo.guides=guides;
  for(const axis of ['x','z']){const start=new THREE.Vector3(),end=new THREE.Vector3();start[axis]=-200;end[axis]=200;start.y=end.y=-.015;const geometry=track(new THREE.BufferGeometry().setFromPoints([start,end])),material=track(new THREE.LineDashedMaterial({color:axis==='x'?'#efb980':'#8ed6cc',dashSize:.4,gapSize:.22,transparent:true,opacity:.9,depthWrite:false})),line=new THREE.Line(geometry,material);line.computeLineDistances();line.visible=false;line.renderOrder=0;guides.set(axis,line);root.add(line)}
  const polygon=points=>{const shape=new THREE.Shape();points.forEach(([x,y],i)=>i?shape.lineTo(x,y):shape.moveTo(x,y));shape.closePath();return shape};
  const arrowShape=polygon([[0,.72],[.5,.12],[.22,.12],[.22,-.65],[-.22,-.65],[-.22,.12],[-.5,.12]]),arrow=extrude(arrowShape,.13,.022),arrowShadow=track(new THREE.ShapeGeometry(arrowShape));
  const freeShape=polygon([[0,.78],[.3,.44],[.14,.44],[.14,.14],[.44,.14],[.44,.3],[.78,0],[.44,-.3],[.44,-.14],[.14,-.14],[.14,-.44],[.3,-.44],[0,-.78],[-.3,-.44],[-.14,-.44],[-.14,-.14],[-.44,-.14],[-.44,-.3],[-.78,0],[-.44,.3],[-.44,.14],[-.14,.14],[-.14,.44],[-.3,.44]]),free=extrude(freeShape,.13,.022),freeShadow=track(new THREE.ShapeGeometry(freeShape));
  const arrowBorder=shape=>{const points=shape.getPoints();if(points[0].distanceTo(points.at(-1))<1e-6)points.pop();const winding=Math.sign(points.reduce((sum,p,i)=>{const next=points[(i+1)%points.length];return sum+p.x*next.y-next.x*p.y},0)),normals=points.map((p,i)=>{const next=points[(i+1)%points.length],delta=next.clone().sub(p).normalize();return new THREE.Vector2(-delta.y*winding,delta.x*winding)}),inside=points.map((p,i)=>{const previous=normals[(i+points.length-1)%points.length],next=normals[i];return p.clone().add(previous.clone().add(next).multiplyScalar(.035/Math.max(.05,1+previous.dot(next))))}),border=polygon(points.map(p=>[p.x,p.y])),hole=new THREE.Path();inside.reverse().forEach((p,i)=>i?hole.lineTo(p.x,p.y):hole.moveTo(p.x,p.y));hole.closePath();border.holes.push(hole);return extrude(border,.016,.004)},arrowRim=arrowBorder(arrowShape),freeRim=arrowBorder(freeShape);
  const discShape=new THREE.Shape();discShape.absarc(0,0,.7,0,Math.PI*2,false);const disc=extrude(discShape,.13,.022),rim=track(new THREE.TorusGeometry(.65,.025,8,48)),discShadow=track(new THREE.CircleGeometry(.81,40));
  const arc=new THREE.Shape(),a=.2,b=Math.PI*1.6;arc.absarc(0,0,.36,a,b,false);arc.lineTo(Math.cos(b)*.25,Math.sin(b)*.25);arc.absarc(0,0,.25,b,a,true);arc.closePath();const end=new THREE.Vector2(Math.cos(b)*.305,Math.sin(b)*.305),tangent=new THREE.Vector2(-Math.sin(b),Math.cos(b)),normal=new THREE.Vector2(Math.cos(b),Math.sin(b)),head=polygon([[end.x+tangent.x*.2,end.y+tangent.y*.2],[end.x-tangent.x*.12+normal.x*.17,end.y-tangent.y*.12+normal.y*.17],[end.x-tangent.x*.12-normal.x*.17,end.y-tangent.y*.12-normal.y*.17]]),turn=extrude([arc,head],.035,.008);
  const stroke=(points,width)=>{const normals=points.slice(1).map(([x,y],i)=>{const [px,py]=points[i],length=Math.hypot(x-px,y-py);return new THREE.Vector2(-(y-py)/length,(x-px)/length)}),left=[],right=[];points.forEach(([x,y],i)=>{const normal=i===0?normals[0].clone():i===points.length-1?normals.at(-1).clone():normals[i-1].clone().add(normals[i]).normalize(),amount=width/2/Math.max(.2,normal.dot(normals[Math.min(i,normals.length-1)]));left.push([x+normal.x*amount,y+normal.y*amount]);right.unshift([x-normal.x*amount,y-normal.y*amount])});return polygon([...left,...right])};
  const frame=(x0,y0,x1,y1,width)=>{const shape=polygon([[x0,y0],[x1,y0],[x1,y1],[x0,y1]]),hole=new THREE.Path();hole.moveTo(x0+width,y0+width);hole.lineTo(x0+width,y1-width);hole.lineTo(x1-width,y1-width);hole.lineTo(x1-width,y0+width);hole.closePath();shape.holes.push(hole);return shape};
  const plateShape=polygon([[-.73,-.73],[.73,-.73],[.73,.73],[-.73,.73]]),plate=extrude(plateShape,.13,.022),plateRim=extrude(frame(-.65,-.65,.65,.65,.035),.015,.005),plateShadow=track(new THREE.ShapeGeometry(plateShape));
  // Original resize symbols: a central frame, three outer corner marks, and a directional arrow.
  const resizeFrames=()=>[frame(-.2,-.2,.13,.13,.065),stroke([[-.45,.18],[-.45,.45],[-.18,.45]],.065),stroke([[-.45,-.18],[-.45,-.45],[-.18,-.45]],.065),stroke([[.18,-.45],[.45,-.45],[.45,-.18]],.065)];
  const expand=extrude([...resizeFrames(),stroke([[.18,.18],[.48,.48]],.075),stroke([[.29,.48],[.48,.48],[.48,.29]],.075)],.035,.006);
  const shrink=extrude([...resizeFrames(),stroke([[.48,.48],[.18,.18]],.075),stroke([[.18,.37],[.18,.18],[.37,.18]],.075)],.035,.006);
  const shadowMaterial=track(new THREE.MeshBasicMaterial({color:'#17231d',transparent:true,opacity:.32,depthWrite:false}));
  const hitMaterial=track(new THREE.MeshBasicMaterial({visible:false,side:THREE.DoubleSide}));
  const make=(key,type,value,label,geometry,mirror=false)=>{
   const group=new THREE.Group(),visual=new THREE.Group(),directional=type==='axis'||type==='free',fill=lit('#405449'),side=lit('#82613d'),edge=lit('#e9c77e'),glyph=lit('#ffe2a6'),glyphSide=lit('#ac8243');group.rotation.x=-Math.PI/2;group.add(visual);
   const shadow=new THREE.Mesh(type==='free'?freeShadow:type==='axis'?arrowShadow:type==='size'?plateShadow:discShadow,shadowMaterial);shadow.position.set(.07,-.05,-.025);shadow.scale.setScalar(1.04);shadow.renderOrder=0;visual.add(shadow);
   const bodyGeometry=directional?geometry:type==='size'?plate:disc,body=new THREE.Mesh(bodyGeometry,[fill,side]);body.renderOrder=1;visual.add(body);const hit=new THREE.Mesh(type==='free'?track(bodyGeometry.clone()):bodyGeometry,hitMaterial);hit.scale.set(1.2,1.2,1.5);group.add(hit);pickables.push(hit);
   if(directional){const border=new THREE.Mesh(type==='free'?freeRim:arrowRim,edge);border.position.z=.15;border.renderOrder=2;visual.add(border)}
   else{const border=new THREE.Mesh(type==='size'?plateRim:rim,edge);border.position.z=.15;border.renderOrder=2;const icon=new THREE.Mesh(geometry,[glyph,glyphSide]);icon.position.z=.17;icon.renderOrder=3;if(mirror)icon.scale.x=-1;visual.add(border,icon)}
   root.add(group);const control={key,type,value,label,group,visual,hit,body,fill,side,edge,glyph,glyphSide,enabled:true};if(type==='free')control.stretch=visual.children.filter(node=>node.isMesh).map(mesh=>({geometry:mesh.geometry,base:mesh.geometry.attributes.position.array.slice()}));group.userData.gizmo=key;controls.set(key,control);return control
  };
  for(const [axis,label] of [['x-','왼쪽 위 방향 이동'],['x+','오른쪽 아래 방향 이동'],['z-','오른쪽 위 방향 이동'],['z+','왼쪽 아래 방향 이동']])make('axis:'+axis,'axis',axis,label,arrow);
  make('free','free',null,'방 자유 이동',free);
  make('turn:1','turn',1,'반시계 방향 회전',turn);make('turn:-1','turn',-1,'시계 방향 회전',turn,true);make('size:1','size',1,'크기 확대',expand);make('size:-1','size',-1,'크기 축소',shrink)
 }
 pickTransformGizmo(event){
  const gizmo=this.transformGizmo;if(!this.actionHandle||!gizmo?.root.visible)return null;const rect=this.canvas.getBoundingClientRect();this.pointer.set((event.clientX-rect.left)/rect.width*2-1,-((event.clientY-rect.top)/rect.height)*2+1);this.raycaster.setFromCamera(this.pointer,this.camera);gizmo.root.updateWorldMatrix(true,true);
  for(const hit of this.raycaster.intersectObjects(gizmo.pickables,false)){let node=hit.object,visible=true,key;while(node){if(!node.visible)visible=false;key??=node.userData.gizmo;node=node.parent}const control=gizmo.controls.get(key);if(visible&&control?.enabled)return control}return null
 }
 positionActionHandle(){
  const state=this.actionHandle,gizmo=this.transformGizmo;if(gizmo)gizmo.root.visible=!!state;if(!state||!this.width||!gizmo)return;const item=this.radialItem(state.kind,state.id);if(!item)return;
  const display=this.actionPreview?.group||item.group;display.updateWorldMatrix(true,true);const origin=display.getWorldPosition(new THREE.Vector3()),box=new THREE.Box3().setFromObject(display);let center=box.getCenter(new THREE.Vector3()),hx=Math.max(.7,(box.max.x-box.min.x)/2),hz=Math.max(.7,(box.max.z-box.min.z)/2);
  if(state.kind==='room'){center=state.anchorOffset?origin.clone().add(state.anchorOffset):origin;hx=hz=1}center.y=.1;
  // Keep exact 45-degree floor directions; secondary controls sit farther from the object.
  const radius=Math.max(2.5,Math.hypot(hx,hz)+1.3),diagonal=(radius+1.6)/Math.SQRT2,turnDiagonal=(radius+.55)/Math.SQRT2;
  gizmo.root.position.copy(center);const place=(control,x,z,angle=0)=>{control.group.position.set(x,0,z);control.group.rotation.set(-Math.PI/2,0,angle);const size=control.type==='size'? .8:1;control.group.scale.set(size,size,1)};
  for(const control of gizmo.controls.values()){
   control.group.visible=true;control.enabled=true;
   if(control.type==='free'){control.group.visible=state.kind==='room';place(control,0,0)}
   else if(control.type==='axis'){const sign=control.value.endsWith('+')?1:-1,x=control.value[0]==='x'?sign:0,z=control.value[0]==='z'?sign:0;place(control,x*radius,z*radius,Math.atan2(-z,x)-Math.PI/2)}
   else if(control.type==='turn'){control.group.visible=state.kind!=='room'&&!(state.kind==='prop'&&wallKinds.has(item.prop.kind));const sign=control.value>0?-1:1;place(control,sign*turnDiagonal,-sign*turnDiagonal)}
   else{const target=this.actionTarget(false),values=this.sizeValues(state.kind),current=state.kind==='room'?target?.size||0:target?.scale||1,sign=control.value>0?-1:1;control.group.visible=!(state.kind==='decor'&&item.prop.kind==='workbench');control.enabled=control.value>0?current<values.at(-1):current>values[0];place(control,sign*diagonal,sign*diagonal)}
   const hot=this.hoveredGizmo===control.key||this.handleDrag?.axis&&control.type==='axis'&&this.handleDrag.axis===control.value||control.type==='axis'&&state.activeAxis===control.value[0],invalid=!!state.moveCandidate?.reason&&control.type==='axis';
   control.fill.color.set(!control.enabled?'#51584e':hot?'#b78c43':invalid?'#b76d5d':'#405449');control.side.color.set(!control.enabled?'#3b4339':invalid?'#743f36':hot?'#906334':'#82613d');control.edge.color.set(!control.enabled?'#737e6c':hot?'#ffe5b1':'#e9c77e');control.glyph.color.set(!control.enabled?'#879181':hot?'#fff0c8':'#ffe2a6');control.glyphSide.color.set(!control.enabled?'#59624f':'#ac8243')
  }
  for(const [axis,line] of gizmo.guides)line.visible=state.activeAxis===axis;this.animateTransformGizmo();
  gizmo.root.updateWorldMatrix(true,true);const footer=center.clone().add(new THREE.Vector3(radius/Math.SQRT2+1.6,0,radius/Math.SQRT2+1.6)).project(this.camera),panel=this.root.querySelector('.office-action-handle');panel.style.left=((footer.x+1)*this.width/2)+'px';panel.style.top=((1-footer.y)*this.height/2)+'px';panel.querySelector('.office-action-controls').style.top='0px';panel.querySelector('.office-action-feedback').style.top='46px';
  const values=this.sizeValues(state.kind),target=this.actionTarget(false),current=state.kind==='room'?target?.size||0:target?.scale||1;panel.querySelectorAll('[data-office-turn]').forEach(button=>button.disabled=state.kind==='room'||state.kind==='prop'&&wallKinds.has(item.prop.kind));panel.querySelectorAll('[data-office-size]').forEach(button=>button.disabled=state.kind==='decor'&&item.prop.kind==='workbench'||(Number(button.dataset.officeSize)>0?current>=values.at(-1):current<=values[0]))
 }
 setGizmoHover(key){if(this.hoveredGizmo===key)return;this.hoveredGizmo=key;if(this.transformGizmo)this.transformGizmo.hoverStarted=performance.now()}
 stretchFreeGizmo(amount){
  const gizmo=this.transformGizmo;if(gizmo.freeStretchAmount===amount)return;gizmo.freeStretchAmount=amount;for(const {geometry,base} of gizmo.controls.get('free')?.stretch||[]){const positions=geometry.attributes.position;for(let i=0;i<positions.count;i++){const x=base[i*3],y=base[i*3+1],extent=Math.max(Math.abs(x),Math.abs(y)),offset=clamp((extent-.14)/.18,0,1)*amount;positions.setXYZ(i,x+(Math.abs(x)>Math.abs(y)?Math.sign(x)*offset:0),y+(Math.abs(y)>=Math.abs(x)?Math.sign(y)*offset:0),base[i*3+2])}positions.needsUpdate=true;geometry.computeBoundingBox();geometry.computeBoundingSphere()}
 }
 animateTransformGizmo(time=performance.now()){
  const gizmo=this.transformGizmo;if(!gizmo)return;for(const control of gizmo.controls.values()){control.visual.position.set(0,0,0);control.visual.rotation.set(0,0,0);control.visual.scale.set(1,1,1)}
  const control=gizmo.controls.get(this.hoveredGizmo),allowed=control?.enabled&&control.group.visible&&!this.handleDrag&&!this.gizmoPress&&!matchMedia('(prefers-reduced-motion: reduce)').matches,phase=allowed?Math.max(0,time-(gizmo.hoverStarted??time))/1100*Math.PI*2:0,pulse=(1-Math.cos(phase))/2;this.stretchFreeGizmo(allowed&&control.type==='free'?pulse*.16:0);if(!allowed)return;
  if(control.type==='axis')control.visual.position.y=Math.sin(phase)*.12;else if(control.type==='turn')control.visual.rotation.z=control.value*pulse*.2;else if(control.type==='size'){const scale=1+control.value*pulse*.08;control.visual.scale.set(scale,scale,1)}
 }
 actionRoomAnchor(state){
  if(state.kind!=='room'||!state.anchorOffset)return state.anchor;const room=this.rooms.get(state.id);if(!room)return state.anchor;const point=room.group.getWorldPosition(new THREE.Vector3()).add(state.anchorOffset).project(this.camera),rect=this.canvas.getBoundingClientRect();return {clientX:rect.left+(point.x+1)*rect.width/2,clientY:rect.top+(1-point.y)*rect.height/2}
 }
 actionTarget(create=true){
  const state=this.actionHandle;if(!state)return null;const {kind,id}=state,item=this.radialItem(kind,id);if(!item)return null;
  if(kind==='room')return create?(this.layout.rooms[id]??={x:item.group.position.x,z:item.group.position.z}):(this.layout.rooms[id]||{x:item.group.position.x,z:item.group.position.z});
  if(kind==='storage')return create?(this.layout.storages[id]??={x:item.group.position.x,z:item.group.position.z}):{x:item.group.position.x,z:item.group.position.z,rotation:item.rotation,scale:item.group.scale.y,...this.layout.storages[id]};
  if(kind==='sign')return create?(this.layout.signs[id]??={...item.defaults}):{...item.defaults,...this.layout.signs[id]};
  if(kind==='decor')return create?(this.layout.decorations[id]??={...item.prop}):(this.layout.decorations[id]||item.prop);
  return item.prop
 }
 rotateActive(step){if(!this.arrangementCurrent())return false;
  if(wallKinds.has(this.placingKind)||this.actionHandle?.kind==='prop'&&wallKinds.has(this.radialItem('prop',this.actionHandle.id)?.prop.kind)){this.setBuildHint('벽 장식은 벽면을 따라 옮기면 방향이 맞춰집니다.');return true}
  if(this.placingKind){this.placingRotation=quarterTurn(this.placingRotation,step);if(this.placementPointer)this.updatePlacementGhost(this.placementPointer);this.setBuildHint(this.furnitureName(this.placingKind)+' · '+Math.round(this.placingRotation*180/Math.PI)+'° · Q/E 회전 · Enter 배치 · Esc 취소');return true}
  const state=this.actionHandle;if(!state||state.kind==='room')return false;const item=this.radialItem(state.kind,state.id),target=this.actionTarget();if(!item||!target)return false;
  const rotation=target.rotation??item.prop?.rotation??item.rotation??0,next=quarterTurn(rotation,step);
  if(!state.moveCandidate&&['prop','decor'].includes(state.kind)){const reason=this.furniturePlacementIssue(item.prop.kind,item.room,item.prop.x,item.prop.z,next,item.prop.scale||1,item.prop);if(reason){this.setBuildHint(reason);this.bridge.notify?.(reason);return true}}
  target.rotation=next;this.rebuild(true);this.setBuildHint(Math.round(next*180/Math.PI)+'° · Q/E 회전 · Enter 확정 · Esc 취소');return true
 }
 cancelActionHandle(reopen=true){
  const state=this.actionHandle;if(!state)return;this.clearActionPreview();this.updateActionFeedback();this.clearActionDrag();this.actionHandle=null;this.canvas.classList.remove('is-action-target','is-gizmo-control','is-gizmo-axis');this.canvas.title='';this.movingPropOriginal=null;this.root.querySelector('.office-action-handle').hidden=true;
  Object.assign(this.layout,structuredClone(state.before));this.selection=null;this.rebuild(true);if(reopen)this.showRadial(state.kind,state.id,this.actionRoomAnchor(state));this.setBuildHint('대상을 클릭해 조작하거나 가구를 원하는 방으로 끌어놓으십시오.')
 }
 confirmActionHandle(reopen=true){if(!this.arrangementCurrent())return false;
  const state=this.actionHandle;if(!state)return false;
  if(state.moveCandidate){
   const preview=state.moveCandidate,{worldX,worldZ,axis}=preview;
   if(preview.wallFace){
    const prop=this.radialItem(state.kind,state.id)?.prop,face=preview.wallFace;
    if(!prop||preview.reason)return false;
    const issue=this.wallMountIssue(prop.kind,this.rooms.get(preview.roomId),face,face[0]==='x'?preview.z:preview.x,preview.y,prop.scale||1,prop);
    if(issue){this.updateActionFeedback(issue,true);return false}
   }else if(preview.reason&&state.kind==='prop'&&wallKinds.has(this.radialItem(state.kind,state.id)?.prop?.kind))return false;
   else this.previewMoveAt({x:worldX,z:worldZ},axis);
   const candidate=state.moveCandidate;
   if(candidate.reason){this.updateActionFeedback(candidate.reason,true);return false}
   const item=this.radialItem(state.kind,state.id),{x,z,roomId}=candidate;
   if(state.kind==='room')Object.assign(this.layout.rooms[state.id]??={}, {x,z});
   else if(state.kind==='storage')Object.assign(this.layout.storages[state.id]??={}, {rotation:item.rotation,x,z});
   else if(state.kind==='sign')Object.assign(this.layout.signs[state.id]??={...item.defaults}, {x,z});
   else if(state.kind==='decor')Object.assign(this.layout.decorations[state.id]??={...item.prop}, {x,z,roomId});
   else Object.assign(item.prop,{x,z,roomId},wallKinds.has(item.prop.kind)?{wallFace:candidate.wallFace,y:candidate.y,rotation:candidate.rotation}:{});
  }
  const changed=JSON.stringify(state.before)!==JSON.stringify(this.arrangementState());
  this.clearActionPreview();this.updateActionFeedback();this.clearActionDrag();this.actionHandle=null;this.canvas.classList.remove('is-action-target','is-gizmo-control','is-gizmo-axis');this.canvas.title='';this.movingPropOriginal=null;this.root.querySelector('.office-action-handle').hidden=true;
  if(changed){this.undo.push(state.before);if(this.undo.length>30)this.undo.shift();this.redo=[];this.updateUndo()}
  this.selection=null;this.rebuild(true);if(changed)this.saveOffice();if(reopen)this.showRadial(state.kind,state.id,this.actionRoomAnchor(state));this.setBuildHint('대상을 클릭해 조작하거나 가구를 원하는 방으로 끌어놓으십시오.');return true
 }
 clearActionPreview(){
  const preview=this.actionPreview;if(!preview)return;preview.original.visible=preview.originalVisible;preview.group.removeFromParent();preview.group.traverse(mesh=>{if(mesh.isInstancedMesh)mesh.dispose()});preview.materials.forEach(material=>material.dispose());this.actionPreview=null
 }
 updateActionFeedback(reason='',attempt=false){
  const panel=this.root.querySelector('.office-action-handle'),feedback=panel.querySelector('.office-action-feedback');panel.classList.toggle('is-invalid',!!reason);feedback.hidden=!reason;feedback.textContent=reason;
  if(reason&&attempt){this.setBuildHint(reason);this.bridge.notify?.(reason)}
 }
 previewMoveAt(world,axis=null){
  const state=this.actionHandle,item=state&&this.radialItem(state.kind,state.id);if(!item)return;
  const snapPosition=room=>{const origin=state.origin;if(origin&&origin.roomId===room.id)return {x:snapGrid(world.x,origin.x)-room.group.position.x,z:snapGrid(world.z,origin.z)-room.group.position.z};return this.tileInRoom(room,world)};
  let x,z,room,mount,reason='';const lock=()=>{if(axis==='x')z=world.z-(room?.group.position.z||0);if(axis==='z')x=world.x-(room?.group.position.x||0)};
  if(state.kind==='prop'&&wallKinds.has(item.prop.kind)){mount=this.wallPlacement(item.prop.kind,world,item.prop.scale||1,item.prop,null,null,item.prop.y??.9);({x,z,room,reason}=mount)}
  else if(state.kind==='room'){
   x=snapGrid(world.x,state.origin?.x||0);z=snapGrid(world.z,state.origin?.z||0);lock();const collision=[...this.rooms.values()].find(other=>other!==item&&Math.abs(other.group.position.x-x)<(other.w+item.w)/2+.4&&Math.abs(other.group.position.z-z)<(other.d+item.d)/2+.4);if(collision)reason=collision.category.name+' 방과 겹칩니다. 다른 위치로 옮겨 주십시오.';
  }else if(state.kind==='sign'){
   room=item.room;({x,z}=snapPosition(room));lock();
  }else if(state.kind==='storage'){
   room=item.room;({x,z}=snapPosition(room));lock();const bounds=new THREE.Box3().setFromObject(item.group),position=item.group.getWorldPosition(new THREE.Vector3()),margin=.12;if(Math.abs(x)>room.w/2-.7+1e-6||Math.abs(z)>room.d/2-.7+1e-6||x+bounds.min.x-position.x<-room.w/2+margin||x+bounds.max.x-position.x>room.w/2-margin||z+bounds.min.z-position.z<-room.d/2+margin||z+bounds.max.z-position.z>room.d/2-margin)reason='보관함이 방 밖으로 나갑니다. 방 안쪽으로 옮겨 주십시오.';
  }else{
   room=this.roomAt(world);if(room)({x,z}=snapPosition(room));else{x=snapGrid(world.x);z=snapGrid(world.z)}lock();
   reason=state.kind==='decor'&&room&&room!==item.room?'기본 장식은 원래 방 안에 배치해 주십시오.':this.furniturePlacementIssue(item.prop.kind,room,x,z,item.prop.rotation||0,item.prop.scale||1,item.prop);
  }
  const worldX=(room?.group.position.x||0)+x,worldZ=(room?.group.position.z||0)+z;state.moveCandidate={x,z,roomId:room?.id,worldX,worldZ,reason,axis,...(mount?{wallFace:mount.wallFace,y:mount.y,rotation:mount.rotation}:{})};
  if(!this.actionPreview){const group=item.group.clone(true),materials=[];group.visible=true;group.traverse(mesh=>{mesh.layers.set(0);if(!mesh.isMesh)return;const tint=material=>{const copy=material.clone();copy.transparent=true;copy.opacity=.67;copy.depthWrite=false;materials.push(copy);return copy};mesh.material=Array.isArray(mesh.material)?mesh.material.map(tint):tint(mesh.material)});item.group.updateWorldMatrix(true,false);group.position.copy(item.group.getWorldPosition(new THREE.Vector3()));item.group.getWorldQuaternion(group.quaternion);item.group.getWorldScale(group.scale);this.scene.add(group);this.actionPreview={group,materials,original:item.group,originalVisible:item.group.visible};item.group.visible=false}
  this.actionPreview.group.position.x=worldX;this.actionPreview.group.position.z=worldZ;if(mount){this.actionPreview.group.position.y=mount.y;this.actionPreview.group.rotation.y=mount.rotation}this.actionPreview.materials.forEach(material=>material.color?.set(reason?'#d98379':'#b8d8bd'));this.updateActionFeedback(reason);this.positionActionHandle()
 }
 previewHandleMove(event,drag){
  if(!this.isSceneClient(event))return;
  if(drag.axis){const axis=drag.axis[0],direction=drag.axis.endsWith('+')?1:-1,origin=drag.startWorld.clone().project(this.camera),tip=drag.startWorld.clone();tip[axis]+=direction;tip.project(this.camera);const dx=(tip.x-origin.x)*this.width/2,dy=(origin.y-tip.y)*this.height/2,amount=((event.clientX-drag.x)*dx+(event.clientY-drag.y)*dy)/(dx*dx+dy*dy||1),world={x:drag.startWorld.x,z:drag.startWorld.z};world[axis]+=amount*direction;this.previewMoveAt(world,axis);return}
  const point=this.ground(event);if(!point||!drag.ground)return;this.previewMoveAt({x:drag.startWorld.x+point.x-drag.ground.x,z:drag.startWorld.z+point.z-drag.ground.z})
 }
 setActionAxis(axis=null){if(this.actionHandle)this.actionHandle.activeAxis=axis;for(const [name,line] of this.transformGizmo.guides)line.visible=!!this.actionHandle&&name===axis}
 beginActionDrag(event,axis=null){
  if(!this.actionHandle||this.handleDrag||event.button!==0)return;event.preventDefault();event.stopPropagation();this.stopFollowing();this.setActionAxis(axis?.[0]||null);this.positionActionHandle();this.canvas.focus({preventScroll:true});const item=this.radialItem(this.actionHandle.kind,this.actionHandle.id),display=this.actionPreview?.group||item?.group;if(!display)return;
  const capture=this.canvas;capture.setPointerCapture(event.pointerId);display.updateWorldMatrix(true,false);const startWorld=display.getWorldPosition(new THREE.Vector3());this.handleDrag={id:event.pointerId,x:event.clientX,y:event.clientY,ground:this.ground(event),startWorld,axis,capture,pointerType:event.pointerType,lastX:event.clientX,lastY:event.clientY,moved:false};this.dragging=true;this.canvas.classList.add('is-dragging');if(axis)capture.classList.add('is-dragging-axis')
 }
 clearActionDrag(){
  this.setActionAxis();const press=this.gizmoPress;if(press){this.gizmoPress=null;if(this.canvas.hasPointerCapture(press.id))this.canvas.releasePointerCapture(press.id)}const drag=this.handleDrag;if(!drag)return;this.handleDrag=null;this.dragging=false;this.movingPropOriginal=null;this.canvas.classList.remove('is-dragging');drag.capture.classList.remove('is-dragging-axis');if(drag.capture.hasPointerCapture(drag.id))drag.capture.releasePointerCapture(drag.id)
 }
 beginGizmoPress(event,control){
  event.preventDefault();event.stopPropagation();this.setActionAxis();this.canvas.focus({preventScroll:true});this.canvas.setPointerCapture(event.pointerId);this.gizmoPress={id:event.pointerId,control,x:event.clientX,y:event.clientY,lastX:event.clientX,lastY:event.clientY,pointerType:event.pointerType,capture:this.canvas,moved:false}
 }
 endActionDrag(event){
  const press=this.gizmoPress;if(press?.id===event.pointerId){this.gizmoPress=null;if(this.canvas.hasPointerCapture(press.id))this.canvas.releasePointerCapture(press.id);if(event.type==='pointerup'&&!press.moved&&this.actionHandle){if(press.control.type==='turn')this.rotateActive(press.control.value);else this.resizeActive(press.control.value)}return}
  const drag=this.handleDrag;if(!drag||drag.id!==event.pointerId)return;this.clearActionDrag();if(event.type==='pointercancel'){this.cancelActionHandle();return}this.positionActionHandle()
 }
 bindActionHandle(signal){
  this.root.addEventListener('pointerdown',event=>{if(!this.actionHandle||this.handleDrag||this.gizmoPress||event.button!==0||!event.target.closest('.office-label'))return;const control=this.pickTransformGizmo(event);if(!control)return;if(control.type==='axis'||control.type==='free')this.beginActionDrag(event,control.type==='axis'?control.value:null);else this.beginGizmoPress(event,control)},{capture:true,signal});
  this.root.addEventListener('pointermove',event=>{if(!this.actionHandle||this.handleDrag||this.gizmoPress||!event.target.closest('.office-label'))return;this.setGizmoHover(this.pickTransformGizmo(event)?.key||null)},{capture:true,signal});
  const panel=this.root.querySelector('.office-action-handle');panel.querySelector('[data-office-handle-cancel]').onclick=()=>this.cancelActionHandle();panel.querySelector('[data-office-handle-confirm]').onclick=()=>this.confirmActionHandle();
  panel.querySelectorAll('[data-office-axis]').forEach(button=>button.onkeydown=event=>{if(!['Enter',' '].includes(event.key))return;event.preventDefault();event.stopPropagation();const state=this.actionHandle,item=state&&this.radialItem(state.kind,state.id);if(!item)return;const world=(this.actionPreview?.group||item.group).getWorldPosition(new THREE.Vector3()),axis=button.dataset.officeAxis;this.setActionAxis(axis[0]);world[axis[0]]+=axis.endsWith('+')?1:-1;this.previewMoveAt(world,axis[0])});
  panel.querySelectorAll('[data-office-axis]').forEach(button=>{button.onkeyup=event=>{if(['Enter',' '].includes(event.key))this.setActionAxis()};button.onblur=()=>this.setActionAxis()});
  panel.querySelectorAll('[data-office-turn]').forEach(button=>button.onclick=()=>this.rotateActive(Number(button.dataset.officeTurn)));panel.querySelectorAll('[data-office-size]').forEach(button=>button.onclick=()=>this.resizeActive(Number(button.dataset.officeSize)));
  panel.querySelectorAll('[data-office-turn],[data-office-size]').forEach(button=>button.onkeydown=event=>{if(['Enter',' '].includes(event.key)){event.preventDefault();event.stopPropagation();button.click()}});
  document.addEventListener('pointermove',event=>{const press=this.gizmoPress;if(press?.id===event.pointerId){press.lastX=event.clientX;press.lastY=event.clientY;press.moved||=Math.hypot(event.clientX-press.x,event.clientY-press.y)>6;return}const drag=this.handleDrag;if(!drag||drag.id!==event.pointerId)return;drag.lastX=event.clientX;drag.lastY=event.clientY;if(!drag.moved&&Math.hypot(event.clientX-drag.x,event.clientY-drag.y)<5)return;drag.moved=true;this.previewHandleMove(event,drag)},{signal});
  for(const name of ['pointerup','pointercancel','lostpointercapture'])document.addEventListener(name,event=>this.endActionDrag(event),{signal})
 }
 bindArrangementControls(signal){
  this.root.querySelector('[data-office-undo]').onclick=()=>this.historyStep('undo');this.root.querySelector('[data-office-redo]').onclick=()=>this.historyStep('redo');
  this.root.querySelector('[data-office-arrange]').onclick=()=>{if(!this.arrangementCurrent())return;if(this.actionHandle&&!this.confirmActionHandle(false))return;this.checkpoint();this.layout.rooms=Object.fromEntries(Object.entries(this.layout.rooms).map(([id,{x,z,...appearance}])=>[id,appearance]).filter(([,appearance])=>Object.keys(appearance).length));this.closeRadial(true);this.rebuild();this.fit()};
  this.bindActionHandle(signal);
  this.root.querySelector('[data-office-build-cancel]').onclick=()=>this.finishArrangement(false);this.root.querySelector('[data-office-build-confirm]').onclick=()=>this.finishArrangement(true);
  this.root.querySelectorAll('[data-office-build-category]').forEach(button=>button.onclick=()=>this.setCatalogCategory(button.dataset.officeBuildCategory));
  const items=this.root.querySelector('.office-build-items');
  items.addEventListener('wheel',event=>{if(items.scrollWidth<=items.clientWidth||!event.deltaY&&!event.deltaX)return;event.preventDefault();event.stopPropagation();items.scrollLeft+=Math.abs(event.deltaY)>Math.abs(event.deltaX)?event.deltaY:event.deltaX},{passive:false,signal});
  items.addEventListener('pointerdown',event=>{
   const button=event.target.closest('[data-office-build-kind]');
   if(!button||!this.edit||!this.arrangementCurrent()||event.button!==0)return;
   event.preventDefault();this.catalogDrag={id:event.pointerId,x:event.clientX,y:event.clientY,scrollLeft:items.scrollLeft,kind:button.dataset.officeBuildKind,mode:null,moved:false};button.setPointerCapture(event.pointerId)
  },{signal});
  items.addEventListener('click',event=>{
   const edit=event.target.closest('[data-office-furniture-edit]'),button=event.target.closest('[data-office-build-kind]');
   if(edit)this.openFurnitureBuilder(edit.dataset.officeFurnitureEdit);
   else if(button&&event.detail===0)this.armFurniture(button.dataset.officeBuildKind);
  },{signal});



  document.addEventListener('pointermove',event=>{const drag=this.catalogDrag;if(!drag||drag.id!==event.pointerId)return;const dx=event.clientX-drag.x,dy=event.clientY-drag.y;if(!drag.mode&&Math.hypot(dx,dy)>6){drag.mode=event.clientY<items.getBoundingClientRect().top-4||Math.abs(dy)>Math.abs(dx)*1.1?'place':'scroll';drag.moved=true;if(drag.mode==='place')this.armFurniture(drag.kind)}if(drag.mode==='scroll'){items.scrollLeft=drag.scrollLeft-dx;event.preventDefault()}else if(drag.mode==='place')this.updatePlacementGhost(event)},{signal});
  document.addEventListener('pointerup',event=>{const drag=this.catalogDrag;if(!drag||drag.id!==event.pointerId)return;this.catalogDrag=null;if(drag.mode==='place')this.dropFurniture(event);else if(!drag.mode)this.armFurniture(drag.kind)},{signal});
  document.addEventListener('pointercancel',event=>{if(this.catalogDrag?.id===event.pointerId){const drag=this.catalogDrag;this.catalogDrag=null;if(drag.mode==='place')this.clearPlacing()}},{signal});
 }
 bindSceneInteraction(signal){
  const canvas=this.canvas;let drag=null,points=new Map(),pinch=null,clickSelection=null;
  const end=event=>{
   if(!points.has(event.pointerId))return;points.delete(event.pointerId);this.dragging=points.size>0;
   if(pinch){pinch=null;drag=null;this.saveOffice();return}
   if(!drag||drag.id!==event.pointerId)return;const completed=drag;drag=null;canvas.classList.remove('is-dragging');if(canvas.hasPointerCapture(event.pointerId))canvas.releasePointerCapture(event.pointerId);
   if(completed.kind==='place'){if(event.type==='pointerup'){if(completed.moved)this.dropFurniture(event);else clickSelection={place:true}}return}
   if(completed.moved&&event.type==='pointerup')this.saveOffice();else if(!completed.moved&&event.type==='pointerup'&&completed.button===0)clickSelection={pick:completed.pick}
  };
  canvas.addEventListener('click',event=>{
   if(this.actionHandle)return;if(!clickSelection)return;const selected=clickSelection;clickSelection=null;if(selected.place){this.dropFurniture(event);return}
   if(selected.pick)this.select(selected.pick.kind,selected.pick.id,true,{clientX:event.clientX,clientY:event.clientY});else{this.closeRadial(true);this.selection=null;this.updateOutlines();this.inspector.hidden=true;this.stopFollowing()}
  },{signal});
  canvas.addEventListener('pointerdown',event=>{
   if(![0,1,2].includes(event.button))return;if(this.handleDrag||this.gizmoPress){const first=this.handleDrag||this.gizmoPress;if(event.pointerType!=='touch'||first.pointerType!=='touch'||first.id===event.pointerId)return;this.handleDrag=null;this.gizmoPress=null;this.setActionAxis();first.capture.classList.remove('is-dragging-axis');canvas.classList.remove('is-dragging');canvas.setPointerCapture(first.id);points.set(first.id,{x:first.lastX,y:first.lastY})}clickSelection=null;
   if(this.actionHandle&&!points.size&&event.button===0){const control=this.pickTransformGizmo(event);if(control){if(control.type==='axis'||control.type==='free')this.beginActionDrag(event,control.type==='axis'?control.value:null);else this.beginGizmoPress(event,control);return}if(this.hitActionTarget(event)){this.beginActionDrag(event);return}}
   event.preventDefault();this.hoverPick=null;this.updateOutlines();canvas.focus({preventScroll:true});canvas.setPointerCapture(event.pointerId);points.set(event.pointerId,{x:event.clientX,y:event.clientY});this.dragging=true;
   if(points.size===2){const [a,b]=[...points.values()];pinch={distance:Math.hypot(a.x-b.x,a.y-b.y),scale:this.layout.camera.scale};drag=null;return}
   const pick=this.placingKind?null:this.pick(event);drag={id:event.pointerId,button:event.button,x:event.clientX,y:event.clientY,pick,kind:this.edit&&this.placingKind&&event.button===0?'place':'pan',moved:false,camera:{...this.layout.camera}}
  },{signal});
  canvas.addEventListener('pointermove',event=>{
   if(this.handleDrag||this.gizmoPress)return;if(this.placingKind)this.updatePlacementGhost(event);
   if(!drag&&!pinch&&event.pointerType!=='touch'&&!this.placingKind){
    if(this.actionHandle){const control=this.pickTransformGizmo(event);this.setGizmoHover(control?.key||null);canvas.classList.toggle('is-gizmo-control',!!control&&!['axis','free'].includes(control.type));canvas.classList.toggle('is-gizmo-axis',['axis','free'].includes(control?.type));canvas.classList.toggle('is-action-target',!control&&this.hitActionTarget(event))}
    else{canvas.classList.remove('is-action-target','is-gizmo-control','is-gizmo-axis');canvas.title='';this.setGizmoHover(null);const pick=this.pick(event);this.hoverPick=pick||null;this.updateOutlines();canvas.classList.toggle('is-hovering-pick',!!pick);const text=this.signTextForPick(pick);if(text)this.showSignTooltip(text,event);else this.hideSignTooltip()}
   }
   if(points.has(event.pointerId))points.set(event.pointerId,{x:event.clientX,y:event.clientY});
   if(pinch&&points.size===2){const [a,b]=[...points.values()];this.bridge.steppedZoom.reset();this.layout.camera.scale=clamp(pinch.scale*Math.hypot(a.x-b.x,a.y-b.y)/pinch.distance,.3,5);this.updateCamera(true);return}
   if(!drag||drag.id!==event.pointerId)return;if(!drag.moved&&Math.hypot(event.clientX-drag.x,event.clientY-drag.y)<5)return;drag.moved=true;canvas.classList.add('is-dragging');this.stopFollowing();if(drag.kind==='place')return;
   const units=this.baseHeight/this.height/drag.camera.scale,dx=event.clientX-drag.x,dy=event.clientY-drag.y;this.layout.camera.x=drag.camera.x-dx*units*.707-dy*units*1.225;this.layout.camera.z=drag.camera.z+dx*units*.707-dy*units*1.225;this.updateCamera(true)
  },{signal});
  for(const name of ['pointerup','pointercancel','lostpointercapture'])canvas.addEventListener(name,end,{signal});canvas.addEventListener('wheel',event=>{event.preventDefault();this.zoomScene(event)},{passive:false,signal});canvas.addEventListener('dblclick',event=>{const pick=this.pick(event);if(pick&&!this.edit&&!this.actionHandle)this.openSelected(pick.kind,pick.id)},{signal});
  canvas.addEventListener('pointerleave',()=>{this.hideSignTooltip();this.hoverPick=null;this.updateOutlines();canvas.classList.remove('is-hovering-pick','is-action-target','is-gizmo-control','is-gizmo-axis');canvas.title='';this.setGizmoHover(null);if(this.placementGhost){this.placementGhost.group.visible=false;this.placementCandidate=null}},{signal})
 }
 handleEscape(event){
  if(event.key!=='Escape')return;event.preventDefault();event.stopPropagation();if(!this.root.querySelector('.office-furniture-use').hidden){this.closeFurnitureUse();this.canvas.focus({preventScroll:true});return}if(!this.root.querySelector('.office-sign-editor').hidden){this.closeSignEditor();this.canvas.focus({preventScroll:true});return}if(!this.root.querySelector('.office-map-dialog').hidden){this.closeMap();this.host.querySelector('[data-office-map]')?.focus();return}if(this.actionHandle){this.cancelActionHandle(false);this.canvas.focus({preventScroll:true});return}const appearance=this.root.querySelector('.office-appearance-menu');if(!appearance.hidden){this.hideAppearanceMenu();this.canvas.focus({preventScroll:true});return}if(this.placingKind||this.catalogDrag){this.catalogDrag=null;this.clearPlacing();this.setBuildHint('가구를 선택하거나 대상을 클릭해 조작하십시오.');this.canvas.focus({preventScroll:true});return}if(this.radialPick){this.closeRadial(true);this.canvas.focus({preventScroll:true});return}if(this.edit){this.finishArrangement(false);this.host.querySelector('#office-arrange-bubble')?.focus({preventScroll:true});return}this.moveTarget=null;this.closeRadial(true);this.inspector.hidden=true;this.stopFollowing()
 }
 bind(){
  const signal=this.events.signal,canvas=this.canvas;this.root.addEventListener('pointerdown',e=>e.stopPropagation());this.root.addEventListener('wheel',e=>{e.stopPropagation();if(!e.target.closest('.office-label'))return;e.preventDefault();this.zoomScene(e)},{passive:false,signal});this.root.addEventListener('contextmenu',e=>{e.preventDefault();e.stopPropagation()});
  const scene=this.root.querySelector('.office-scene');scene.addEventListener('pointermove',event=>{if(event.pointerType==='touch')return;this.pointerScreen={clientX:event.clientX,clientY:event.clientY};this.updateMiniMapPointer()},{signal});scene.addEventListener('pointerleave',()=>{this.pointerScreen=null;this.updateMiniMapPointer()},{signal});
  this.host.querySelector('[data-office-map]').onclick=()=>this.root.querySelector('.office-map-dialog').hidden?this.openMap():this.closeMap();this.root.querySelector('[data-office-map-close]').onclick=()=>{this.closeMap();this.host.querySelector('[data-office-map]')?.focus()};this.host.querySelector('#office-arrange-bubble')?.addEventListener('click',()=>this.toggleEdit(),{signal});
  for(const backdrop of [this.mapShield,this.root.querySelector('.office-map-backdrop')]){backdrop.addEventListener('pointerdown',event=>{event.preventDefault();event.stopPropagation()},{signal});backdrop.addEventListener('pointerup',event=>event.stopPropagation(),{signal});backdrop.addEventListener('click',event=>{event.preventDefault();event.stopPropagation();this.closeMap()},{signal})}
  const map=this.root.querySelector('.office-map-full'),mapPoints=new Map();let mapGesture=null,mapSuppressClickUntil=0;
  map.addEventListener('pointerdown',event=>{if(event.button!==0)return;event.preventDefault();mapPoints.set(event.pointerId,{x:event.clientX,y:event.clientY});if(mapPoints.size>=2){const [a,b]=[...mapPoints.values()],center={x:(a.x+b.x)/2,y:(a.y+b.y)/2};mapGesture={kind:'pinch',distance:Math.max(1,Math.hypot(a.x-b.x,a.y-b.y)),center};mapSuppressClickUntil=performance.now()+450;for(const id of mapPoints.keys())try{map.setPointerCapture(id)}catch{}return}mapGesture={kind:'pan',id:event.pointerId,x:event.clientX,y:event.clientY,view:{...this.mapView},moved:false}},{signal});
  map.addEventListener('pointermove',event=>{if(!mapPoints.has(event.pointerId))return;mapPoints.set(event.pointerId,{x:event.clientX,y:event.clientY});if(mapGesture?.kind==='pinch'&&mapPoints.size>=2){const [a,b]=[...mapPoints.values()],center={x:(a.x+b.x)/2,y:(a.y+b.y)/2},distance=Math.max(1,Math.hypot(a.x-b.x,a.y-b.y)),rect=map.getBoundingClientRect(),view=this.mapView;this.mapView=this.clampMapView({...view,x:view.x-(center.x-mapGesture.center.x)*view.w/rect.width,z:view.z-(center.y-mapGesture.center.y)*view.h/rect.height});this.applyMapView();this.zoomMap(distance/mapGesture.distance,center.x,center.y);mapGesture={kind:'pinch',distance,center};mapSuppressClickUntil=performance.now()+450;return}if(mapGesture?.kind!=='pan'||mapGesture.id!==event.pointerId)return;const dx=event.clientX-mapGesture.x,dy=event.clientY-mapGesture.y;if(!mapGesture.moved&&Math.hypot(dx,dy)>4){mapGesture.moved=true;map.setPointerCapture(event.pointerId)}if(!mapGesture.moved)return;const rect=map.getBoundingClientRect(),unit=Math.max(mapGesture.view.w/rect.width,mapGesture.view.h/rect.height);this.mapView=this.clampMapView({...mapGesture.view,x:mapGesture.view.x-dx*unit,z:mapGesture.view.z-dy*unit});this.applyMapView();mapSuppressClickUntil=performance.now()+450},{signal});
  for(const name of ['pointerup','pointercancel','lostpointercapture'])map.addEventListener(name,event=>{if(!mapPoints.has(event.pointerId))return;mapPoints.delete(event.pointerId);if(mapGesture?.kind==='pinch'||mapGesture?.moved)mapSuppressClickUntil=performance.now()+450;mapGesture=null},{signal});
  map.addEventListener('click',event=>{if(performance.now()<mapSuppressClickUntil){event.stopPropagation();event.preventDefault()}},{capture:true,signal});map.addEventListener('wheel',event=>{event.preventDefault();this.zoomMap(Math.exp(-event.deltaY*.0014),event.clientX,event.clientY)},{passive:false,signal});this.root.querySelectorAll('[data-office-map-zoom]').forEach(button=>button.onclick=()=>this.zoomMap(button.dataset.officeMapZoom==='in'?1.4:1/1.4));this.root.querySelector('[data-office-map-reset]').onclick=()=>{this.mapView={...this.mapBounds};this.applyMapView()};
  this.bindArrangementControls(signal);this.bindSceneInteraction(signal);
  this.root.addEventListener('keydown',event=>this.handleEscape(event),{signal});document.addEventListener('keydown',event=>{if(event.key!=='Escape'||event.defaultPrevented||!this.active||!(this.edit||this.actionHandle||this.placingKind)||this.root.contains(event.target)||!(this.host.contains(event.target)||event.target===document.body||event.target===document.documentElement))return;this.handleEscape(event)},{signal});
  document.addEventListener('keydown',event=>{if(!this.active||event.defaultPrevented||event.isComposing||event.ctrlKey||event.metaKey||event.altKey||!(this.placingKind||this.actionHandle||this.edit))return;const key=event.code==='KeyQ'?'q':event.code==='KeyE'?'e':event.key.toLowerCase();if(!['q','e','enter'].includes(key)||event.target.closest?.('input,textarea,select,[contenteditable="true"],[role="dialog"]')||!(this.root.contains(event.target)||this.host.contains(event.target)||event.target===document.body||event.target===document.documentElement))return;
   if(key==='enter'){if(!this.placingKind&&!this.actionHandle&&(!this.edit||!(event.target===this.canvas||event.target===document.body||event.target===document.documentElement)))return;event.preventDefault();event.stopPropagation();if(this.actionHandle)this.confirmActionHandle();else if(this.placingKind){if(this.placementPointer)this.dropFurniture(this.placementPointer);else{const reason='가구를 놓을 위치를 먼저 선택하십시오.';this.setBuildHint(reason);this.bridge.notify?.(reason)}}else this.finishArrangement(true);return}
   if(this.actionHandle?.kind==='room')return;event.preventDefault();event.stopPropagation();this.rotateActive(key==='q'?1:-1)
  },{signal});
  canvas.addEventListener('keydown',event=>{if(event.key==='Home'){event.preventDefault();this.fit()}if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(event.key)){event.preventDefault();this.stopFollowing();const distance=1/this.layout.camera.scale;this.layout.camera.x+=(event.key==='ArrowRight'?1:event.key==='ArrowLeft'?-1:0)*distance;this.layout.camera.z+=(event.key==='ArrowDown'?1:event.key==='ArrowUp'?-1:0)*distance;this.updateCamera(true);this.saveOffice()}},{signal});
  document.addEventListener('visibilitychange',()=>{if(document.hidden)this.stop();else this.resume()},{signal});window.addEventListener('pageshow',()=>this.resume(),{signal});document.addEventListener('resume',()=>this.resume(),{signal});this.canvas.addEventListener('webglcontextlost',event=>{event.preventDefault();this.contextLost=true;this.stop();this.queueRendererRecovery()},{signal});this.canvas.addEventListener('webglcontextrestored',()=>{this.contextLost=false;clearTimeout(this.recoveryTimer);this.recoveryTimer=0;this.resume()},{signal});const activityEvent=worker=>event=>{if(this.bridge.observedOnly)return;const d=event.detail;if(!d||d.projectId!==this.source.id||!this.source.helpers.some(h=>h.id===d.helperId)||!Object.hasOwn(activityNames,d.state)||worker&&d.workerId==null)return;const value={...d,access:['read','write','idle'].includes(d.access)?d.access:['review','reading'].includes(d.state)?'read':['working','writing'].includes(d.state)?'write':'idle',text:String(d.text||'')};if(worker)this.workerOverrides.set(this.workerKey(d.helperId,d.workerId),value);else this.activityOverrides.set(d.helperId,value);this.rebuild()};window.addEventListener('confectory:helper-activity',activityEvent(false),{signal});window.addEventListener('confectory:worker-activity',activityEvent(true),{signal});
 }
 toggleEdit(){if(!this.arrangementCurrent())return false;
  if(this.bridge.canArrange?.()===false){this.bridge.notify?.('배치할 쓰기 권한이 없습니다.');return}if(this.edit){this.finishArrangement(false);return}
  this.arrangeSnapshot=this.arrangementState();this.undo=[];this.redo=[];this.edit=true;this.stopFollowing();this.closeMap();this.closeRadial(true);this.inspector.hidden=true;this.host.querySelector('#office-arrange-bubble')?.setAttribute('aria-pressed','true');this.root.classList.add('is-arranging');this.root.querySelector('.office-build-catalog').hidden=false;this.setBuildHint('가구를 드래그해 방의 칸 위에 놓으십시오. Q/E 회전 · Enter 확정 · Esc 취소');this.updateUndo();this.canvas.focus({preventScroll:true});
 }
 finishArrangement(confirm){if(!this.arrangementCurrent())return false;
  if(!this.edit||this.furnitureBuilder)return;
  if(confirm&&!this.validPrivateArrangement(this.layout))return;
  if(this.actionHandle){if(confirm){if(!this.confirmActionHandle(false))return}else{this.clearActionDrag();this.clearActionPreview();this.updateActionFeedback();this.actionHandle=null;this.movingPropOriginal=null;this.root.querySelector('.office-action-handle').hidden=true}}
  if(confirm){
   for(const kind of Object.keys(this.layout.furnitureOverrides||{})){
    if(!wallKinds.has(kind))continue;
    const issue=this.mountedDesignIssue(kind,this.furnitureDesign(kind));
    if(issue){this.setBuildHint(issue);this.bridge.notify?.(issue);return}
   }
  }
  this.clearPlacing();this.closeRadial(true);this.moveTarget=null;this.catalogDrag=null;this.edit=false;if(!confirm&&this.arrangeSnapshot)Object.assign(this.layout,structuredClone(this.arrangeSnapshot));this.arrangeSnapshot=null;this.undo=[];this.redo=[];this.inspector.hidden=true;this.stopFollowing();this.host.querySelector('#office-arrange-bubble')?.setAttribute('aria-pressed','false');this.root.classList.remove('is-arranging');this.root.querySelector('.office-build-catalog').hidden=true;this.updateUndo();if(!confirm){this.refreshCustomFurnitureCatalog();this.rebuild(true)}this.bridge.save();
 }
 zoomScene(event){const current=this.layout.camera.scale,next=clamp(this.bridge.steppedZoom(current,event),.3,5);if(next===current)return;this.layout.camera.scale=next;this.updateCamera(true);this.saveOffice()}
 showZoom(anchor){if(this.disposed||!this.active)return;if(this.host.querySelector('.office-zoom-menu')){this.zoomCleanup?.();return}this.host.querySelector('.workspace-zoom-menu')?.remove();const menu=document.createElement('section');menu.className='workspace-zoom-menu office-zoom-menu';menu.setAttribute('role','dialog');menu.setAttribute('aria-label','복셀 작업실 배율');menu.innerHTML='<label>배율 <input type="number" min="30" max="500" step="any" aria-label="작업실 배율" value="'+Math.round(this.layout.camera.scale*100)+'"> %</label><input type="range" min="30" max="500" value="'+this.layout.camera.scale*100+'" aria-label="작업실 배율 조절"><div>'+[30,50,75,100,150,200,300,400,500].map(n=>'<button type="button" data-office-zoom="'+n+'">'+n+'%</button>').join('')+'</div>';this.host.append(menu);const number=menu.querySelector('input[type=number]'),slider=menu.querySelector('input[type=range]');const change=value=>{if(this.disposed||!this.active||!menu.isConnected||this.zoomCleanup!==close)return;if(!Number.isFinite(value)||value<=0)return;this.bridge.steppedZoom.reset();this.layout.camera.scale=clamp(value/100,.3,5);this.updateCamera(true);this.saveOffice();number.value=Math.round(this.layout.camera.scale*10000)/100;slider.value=this.layout.camera.scale*100};number.onchange=()=>change(number.valueAsNumber);slider.oninput=()=>change(Number(slider.value));menu.querySelectorAll('[data-office-zoom]').forEach(b=>b.onclick=()=>{change(Number(b.dataset.officeZoom));close()});const abort=new AbortController(),close=()=>{menu.remove();abort.abort();anchor.setAttribute('aria-expanded','false');if(this.zoomCleanup===close)this.zoomCleanup=null};menu.onkeydown=e=>{e.stopPropagation();if(e.key==='Escape'){close();anchor.focus()}};document.addEventListener('pointerdown',e=>{if(!menu.contains(e.target)&&!anchor.contains(e.target))close()},{capture:true,signal:abort.signal});anchor.setAttribute('aria-expanded','true');this.zoomCleanup=close;number.focus()}
 setVisible(visible){this.active=visible;this.root.hidden=!visible;if(visible){this.resize();this.refreshSource();this.resume()}else{this.closeFurnitureUse();this.furnitureBuilder?.close();this.stop();this.zoomCleanup?.();this.closeMap()}}
 queueRendererRecovery(){if(this.recoveryTimer||this.disposed||!this.active||document.hidden)return;this.recoveryTimer=setTimeout(()=>{this.recoveryTimer=0;if(!this.disposed&&this.active&&!document.hidden&&(this.contextLost||this.renderer.getContext().isContextLost()))this.bridge.recover?.()},1500)}
 resume(){if(!this.active||this.disposed||document.hidden)return;this.stop();if(this.contextLost||this.renderer.getContext().isContextLost()){this.queueRendererRecovery();return}this.resize();this.lastPoll=0;this.start()}
 start(){if(this.frame||this.disposed||document.hidden)return;if(this.contextLost||this.renderer.getContext().isContextLost()){this.queueRendererRecovery();return}this.lastTime=performance.now();const tick=time=>{this.frame=0;if(this.disposed||!this.active||document.hidden)return;const dt=Math.min((time-this.lastTime)/1000,.1);if(time-this.lastTime>=1000/(this.dragging?60:30)){this.lastTime=time;if(time-this.lastPoll>1200&&!this.edit){this.lastPoll=time;this.refreshSource()}this.updateActors(time,dt);if(this.following){const a=this.trackedActor(this.following);if(a){this.layout.camera.x=a.group.position.x;this.layout.camera.z=a.group.position.z;this.updateCamera()}}this.scene.updateMatrixWorld(true);this.updateLabels();this.updateOutlines();this.renderScene()}this.frame=requestAnimationFrame(tick)};this.frame=requestAnimationFrame(tick)}
 stop(){cancelAnimationFrame(this.frame);this.frame=0}
 syncOwner(){this.closeRadial(true);this.furnitureBuilder?.close();
  if(this.actionHandle){this.clearActionDrag();this.clearActionPreview();Object.assign(this.owner.officeLayout,structuredClone(this.actionHandle.before));this.actionHandle=null;this.handleDrag=null;this.root.querySelector('.office-action-handle').hidden=true;this.updateActionFeedback()}
  if(this.edit){
   if(this.arrangeSnapshot)Object.assign(this.owner.officeLayout,structuredClone(this.arrangeSnapshot));
   this.clearPlacing();this.closeRadial(true);this.actionHandle=null;this.handleDrag=null;this.movingPropOriginal=null;this.root.querySelector('.office-action-handle').hidden=true;this.edit=false;this.arrangeSnapshot=null;this.root.classList.remove('is-arranging');this.root.querySelector('.office-build-catalog').hidden=true;this.host.querySelector('#office-arrange-bubble')?.setAttribute('aria-pressed','false');
  }
  this.stopFollowing();this.owner=this.bridge.owner();this.undo=[];this.redo=[];this.selection=null;this.hoverPick=null;this.updateOutlines();this.inspector.hidden=true;this.refreshCustomFurnitureCatalog();this.rebuild();this.resize()
 }
 dispose(){this.furnitureBuilder?.close();this.catalogPreviewEvents?.abort();if(this.actionHandle)Object.assign(this.owner.officeLayout,structuredClone(this.actionHandle.before));this.closeSignEditor();this.clearActionDrag();this.clearActionPreview();if(this.edit&&this.arrangeSnapshot)Object.assign(this.owner.officeLayout,structuredClone(this.arrangeSnapshot));this.edit=false;this.arrangeSnapshot=null;this.actionHandle=null;this.clearPlacing();this.closeRadial();clearTimeout(this.recoveryTimer);this.catalogPreviewRenderer?.dispose();this.catalogPreviewRenderer?.forceContextLoss();this.disposed=true;this.stop();this.zoomCleanup?.();this.events.abort();this.observer.disconnect();this.world?.dispose();this.actors.forEach(actor=>{actor.group.removeFromParent();actor.dispose()});for(const asset of this.retainedCastAssets||[])asset.dispose();for(const asset of this.transformGizmo?.assets||[])asset.dispose();this.boxGeometry.dispose();this.signpostPlaneGeometry?.dispose();for(const geometry of this.signTextGeometries?.values()||[])geometry.dispose();this.wallGeometry?.cylinder.dispose();for(const material of this.signpostMaterials.values())material.dispose();for(const geometry of Object.values(this.fountainGeometries||{}))geometry.dispose();this.shadowGeometry.dispose();this.shadowMaterial.dispose();for(const mask of Object.values(this.outlineMasks))mask.dispose();this.outlineMaskMaterial.dispose();this.outlineComposite.dispose();this.focusComposite.dispose();this.outlineQuad.geometry.dispose();for(const m of this.materials.values())m.dispose();for(const t of this.textures)t.dispose();this.scene.traverse(o=>{if(o.isInstancedMesh)o.dispose();});this.renderer.dispose();this.renderer.forceContextLoss();this.root.remove();this.mapShield.remove()}
}
Object.assign(VoxelOffice.prototype,actorMethods);
export const mount=(host,bridge)=>new VoxelOffice(host,bridge);
