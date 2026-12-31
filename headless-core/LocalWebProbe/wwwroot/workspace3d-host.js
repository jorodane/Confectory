// Presentation adapter only. The actual renderer, world, actor and voxel
// implementations are loaded from the verified native Workspace3D bundle.
// The host supplies an authorized declaration projection, never a mutable
// project model, source path, task dispatch API or write capability.
import {privatePresetKinds,seatIssue} from './workspace3d/arrangement.js';
import {createWardrobe} from './workspace3d/wardrobe.js';
import {mount} from './workspace3d/office.js';
import {createOfficeFinder} from './workspace3d/finder.js';

// Bound the native private checkpoint, not its renderer geometry. Inputs
// from browser storage are untrusted presentation data, not project IDs.
const geometryKeys=['rooms','stations','storages','decorations','signs','cleaners'];
const propKinds=new Set(['plant','planter','bench','shelf','lamp','fountain','cafeTable','chair','signpost','floorSign','wallSign','wallClock','wallLamp','wallBoard','workbench']);
const keyOk=key=>typeof key==='string'&&key.length>0&&key.length<=512&&!['__proto__','prototype','constructor'].includes(key);
const record=value=>value&&typeof value==='object'&&!Array.isArray(value);
function nativeRecord(value,custom=null){
  if(!record(value))throw Error('Invalid private arrangement record');
  const clean={};
  for(const [key,item] of Object.entries(value)){
    if(['x','z','y','rotation','scale','size'].includes(key)){
      if(!Number.isFinite(item)||Math.abs(item)>10000||(key==='scale'&&(item<.5||item>2))||(key==='size'&&(item<0||item>4)))throw Error('Private geometry outside bounded checkpoint');
    }else if(key==='style'){if(!Number.isInteger(item)||item<0||item>2)throw Error('Invalid style')}
    else if(key==='color'){if(typeof item!=='string'||!/^#[a-f0-9]{6}$/i.test(item))throw Error('Invalid color')}
    else if(key==='text'){if(typeof item!=='string'||item.length>40)throw Error('Invalid sign text')}
    else if(key==='wallFace'){if(!['x-','x+','z-','z+'].includes(item))throw Error('Invalid wall face')}
    else if(key==='kind'){if(!propKinds.has(item)&&!custom?.has(item))throw Error('Invalid furniture kind')}
    else if(key==='id'||key==='roomId'){if(!keyOk(item))throw Error('Invalid private identity')}
    else if(key==='deleted'){if(typeof item!=='boolean')throw Error('Invalid deletion marker')}
    else if(item===undefined)continue;
    else throw Error('Unsupported private layout field');
    clean[key]=item;
  }
  return clean;
}
// Large v923 presets share the same bounded checkpoint representation.
const packedPresets=['fountain','planter'];
// Pack contiguous, same-color cells only at the personal storage boundary.
// Keep order (including rotated strokes), IDs, origin and the v2 editor model.
function packPreset({voxels,...design}){
  const voxelRuns=[];
  for(let i=0;i<voxels.length;){
    const start=voxels[i],next=voxels[i+1];
    let n=1,axis=0,step=1;
    if(next){
      axis=[0,1,2].find(a=>next[a]!==start[a])??0;
      step=next[axis]<start[axis]?-1:1;
      while(i+n<voxels.length&&voxels[i+n].every((v,a)=>v===start[a]+(a===axis?step*n:0)))n++;
    }
    voxelRuns.push([...start,axis,step*n]);
    i+=n;
  }
  return {...design,voxelRuns};
}
function unpackPreset({voxelRuns,...design},F){
  if(Object.hasOwn(design,'voxels')||!Array.isArray(voxelRuns)||voxelRuns.length>F.maxBlocks)
    throw Error('Invalid furniture checkpoint');
  const voxels=[];
  for(const row of voxelRuns){
    if(!Array.isArray(row)||row.length!==6||!row.every(Number.isSafeInteger))
      throw Error('Invalid furniture cells');
    const [x,y,z,color,axis,count]=row;
    if(axis<0||axis>2||!count||Math.abs(count)>513||voxels.length+Math.abs(count)>F.maxBlocks)
      throw Error('Invalid furniture run');
    for(let i=0;i<Math.abs(count);i++){
      const cell=[x,y,z,color];
      cell[axis]+=i*Math.sign(count);
      voxels.push(cell);
    }
  }
  // The normal v2 validator still checks colors, coordinates and collisions.
  return {...design,voxels};
}

function privateLayout(value,forStorage=false){
  if(!record(value)||value.floorplanVersion!==2)throw Error('Unknown private floorplan');
  const result={floorplanVersion:2,initialized:value.initialized===true,camera:camera(value.camera),seenHelpers:[]};
  for(const key of geometryKeys){
    const map=value[key]??{};
    if(!record(map)||Object.keys(map).length>2048)throw Error('Private arrangement limit');
    result[key]=Object.fromEntries(Object.entries(map).map(([id,item])=>{if(!keyOk(id))throw Error('Invalid private key');return [id,nativeRecord(item)]}));
  }
  if(!Array.isArray(value.props)||value.props.length>512)throw Error('Private furniture limit');
  // Designs are local presentation data. Admit only the canonical v2 voxel
  // format emitted by the approved builder, never actions or arbitrary meshes.
  const custom=new Map(),designs=value.furnitureDesigns??[];
  if(!Array.isArray(designs)||designs.length>128||JSON.stringify(designs).length>262144)throw Error('개인 가구 목록 한도를 초과했습니다.');
  result.furnitureDesigns=designs.map(raw=>{
    const F=globalThis.ConfectoryOfficeFurniture;
    if(raw?.version!==2||!Array.isArray(raw.voxels)||typeof raw.id!=='string'||
       !/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/.test(raw.id)||
       custom.has('custom:'+raw.id)||typeof raw.name!=='string'||raw.origin!==undefined||
       !Array.isArray(raw.actions)||raw.actions.length)throw Error('Invalid private voxel design');
    const design=F.normalizeDesign(raw);
    if(!design||design.name!==raw.name)throw Error('Invalid private voxel geometry');
    custom.set('custom:'+raw.id,F.renderBoxes(design.blocks).length);
    return F.serializeDesign(design);
  });
  // Overrides keep the original built-in kind, its fixed origin and only
  // the approved block geometry. The pack itself is never modified.
  result.props=value.props.map(item=>nativeRecord(item,custom));
  if(value.furnitureOverrides!==undefined){
    const overrides=value.furnitureOverrides,F=globalThis.ConfectoryOfficeFurniture;
    if(!record(overrides)||Object.keys(overrides).length>privatePresetKinds.length)throw Error('Invalid furniture overrides');
    result.furnitureOverrides={};
    for(const [kind,entry] of Object.entries(overrides)){
      const raw=packedPresets.includes(kind)&&record(entry)&&Object.hasOwn(entry,'voxelRuns')?unpackPreset(entry,F):entry;
      if(!privatePresetKinds.includes(kind)||raw?.id!=='builtin-'+kind||raw.version!==2||
         !Array.isArray(raw.voxels)||!Array.isArray(raw.actions)||raw.actions.length||
         !record(raw.origin)||Object.keys(raw.origin).length!==3||F.axes.some(a=>raw.origin[a]!==0))
        throw Error('Invalid preset identity or origin');
      const design=F.normalizeDesign(raw);
      if(!design||design.name!==raw.name)throw Error('Invalid preset geometry');
      const issue=seatIssue(kind,design);
      if(issue)throw Error(issue);
      custom.set(kind,F.renderBoxes(design.blocks).length);
      result.furnitureOverrides[kind]=F.serializeDesign(design);
    }
  }
  // Bound the expanded scene too. Many instances can share a small record.
  if(result.props.reduce((n,item)=>n+(custom.get(item.kind)||0),0)>16384)throw Error('개인 가구 표시 한도를 초과했습니다.');
  if(result.props.some(item=>!item.id||!item.roomId||!item.kind)||new Set(result.props.map(item=>item.id)).size!==result.props.length)throw Error('Invalid private furniture identity');
  if(Array.isArray(value.seenHelpers))result.seenHelpers=value.seenHelpers.filter(keyOk).slice(0,256);
  const stored={...result};
  if(result.furnitureOverrides){
    stored.furnitureOverrides={...result.furnitureOverrides};
    for(const kind of packedPresets){
      const value=result.furnitureOverrides[kind];
      if(value)stored.furnitureOverrides[kind]=packPreset(value);
    }
  }
  if(JSON.stringify(stored).length>262144)throw Error('Private arrangement checkpoint limit');
  return forStorage?stored:result;
}
const bounded=(value,lo,hi,fallback)=>Number.isFinite(value)?Math.max(lo,Math.min(hi,value)):fallback;
function camera(value){return {x:bounded(value?.x,-100000,100000,0),z:bounded(value?.z,-100000,100000,0),scale:bounded(value?.scale,.3,5,1)}}

// One cooperating same-origin owner per project/participant scope.
// No server presence/lease, and no authority over project values. Read-only
// rendering remains available in the competing tab.
async function privateLease(key){
  if(!navigator.locks)return null;
  let notify,release;
  const acquired=new Promise(resolve=>notify=resolve),lifetime=new Promise(resolve=>release=resolve);
  void navigator.locks.request(key,{mode:'exclusive',ifAvailable:true},async lock=>{
    notify(!!lock);if(lock)await lifetime;
  }).catch(()=>notify(false));
  return await acquired?release:null
}
export async function createWorkspace3DHost(api){
  const host=api.host,key=api.scope+':workspace3d-geometry-v1',release=await privateLease(key);
  let raw,restored;
  try{if(!api.current())throw Error('Workspace scope changed');raw=localStorage.getItem(key);restored=api.restore()}
  catch(error){release?.();throw error}
  const validCamera=restored?.camera&&['x','z','scale'].every(key=>Number.isFinite(restored.camera[key]));
  // The native renderer's v2 floorplan initialization intentionally
  // resets old/missing layouts. Only a validated camera for this current
  // private scope restores its initialized camera, not old room geometry.
  const initial={rooms:{},stations:{},props:[],camera:camera(restored?.camera),floorplanVersion:2,initialized:!!validCamera};
  let layout=initial;
  // Legacy camera-only record remains accepted. Invalid geometry is not
  // applied or silently replaced on mount; return to the regular panels.
  try{if(restored?.geometry)layout=privateLayout(restored.geometry);if(validCamera)layout.camera=camera(restored.camera)}
  catch(error){release?.();throw error}
  const owner={officeLayout:layout};
  let engine=null,disposed=false;
  const style=document.createElement('link');style.rel='stylesheet';style.href=new URL('./workspace3d/office.css',import.meta.url);
  const loaded=new Promise((resolve,reject)=>{style.onload=resolve;style.onerror=()=>reject(Error('Fixed renderer stylesheet unavailable'))});
  const mapButton=host.querySelector('[data-office-map]'),priorMap=mapButton.onclick;
  // Use the admitted renderer's floor hit test and map, including its
  // actual room transforms. The pointer and camera are separate markers.
  const roomLabel=host.querySelector('#office-room');
  let mappedRoom;
  function syncLocation(){
    if(!engine||disposed||!api.current()||!engine.active)return;
    const room=engine.roomAt(engine.layout.camera);
    const id=room?.id??'';
    if(mappedRoom!==id||engine.focusedRoomId!==id){
      mappedRoom=id;
      engine.focusedRoomId=id;
      engine.updateMapSelection();
    }
    const name=room?.category.name??'—';
    if(roomLabel.textContent!==name)roomLabel.textContent=roomLabel.title=name;
  }
  document.head.append(style);
  function snapshot(){return privateLayout(engine?.checkpointLayout()??owner.officeLayout,true)}
  function persist(){
    if(disposed||!api.current()||!engine)return false;
    try{
      const value=snapshot();
      if(release){
        const next=JSON.stringify(value);
        if(localStorage.getItem(key)!==raw)throw Error('개인 배치 CAS 충돌');
        if(next!==raw){localStorage.setItem(key,next);raw=next}
      }
      return api.persist(value.camera)
    }catch(error){api.failed(error.message);return false}
  }
  const present=()=>!disposed&&api.current()&&api.visible(),arrange=()=>present()&&!!release;
  const step=(scale,event)=>bounded(scale*Math.exp(-event.deltaY*.001),.3,5,1);step.reset=()=>{};
  const wardrobe=createWardrobe({
    button:host.querySelector('#office-wardrobe'),scope:api.scope,identity:api.identity,
    visible:present,canSave:arrange,notify:api.announce,
    members:()=>{
      // Never rely on a stale pick after the authorized roster changed.
      const current=new Map(api.source().helpers.map(h=>[h.id,h.name]));
      return findWorkers('').filter(row=>current.has(row.id)&&engine.trackedActor(row.id)?.helper.name===current.get(row.id));
    },
    changed:()=>{engine.refreshSource();wardrobe.refresh()}
  });
  const bridge={
    observedOnly:true,showHelperCharacters:api.characters?.()!==false,
    read:()=>api.current()?wardrobe.project(api.cast?.()??api.source()):{id:'',name:'',objects:[],helpers:[],helperTitles:{},issues:[],skins:{},resources:[]},
    owner:()=>owner,workspaceId:()=>api.identity,
    validateArrangement:value=>{privateLayout(value)},
    save:persist,zoom:scale=>{if(api.current()){api.zoom(scale);syncLocation()}},steppedZoom:step,
    announce:message=>{if(api.current())api.announce(message)},notify:message=>{if(api.current())api.announce(message)},
    openObject:id=>{if(present()&&api.source().objects.some(row=>row.id===id))api.openObject(id)},
    openCategory:(group,parent)=>{if(present())api.openCategory(group,parent)},
    canInspectFurniture:present,
    canChat:id=>present()&&api.canChat(id),
    chat:id=>{if(present()&&api.canChat(id))api.chat(id)},
    canWrite:id=>arrange()&&(id.startsWith("__")||api.source().objects.some(row=>row.id===id&&row.owned===true)),canArrange:arrange,
    canInspectTask:(helper,row)=>api.current()&&api.source().helpers.some(h=>h.id===helper.id&&h.workers.some(w=>w.id===row.id&&w.objectId===row.objectId)),
    recover:()=>{if(api.current())api.unavailable()}
  };
  function dispose(){
    if(disposed)return;disposed=true;wardrobe.dispose();
    try{engine?.setVisible(false);engine?.dispose()}finally{engine=null;roomLabel.textContent=roomLabel.title='';mapButton.onclick=priorMap;style.remove();release?.();host.querySelectorAll('.voxel-office,.office-workspace-map-shield,.office-zoom-menu').forEach(node=>node.remove())}
  }
  try{
    await loaded;if(!api.current())throw Error('Workspace scope changed');
    engine=mount(host,bridge);
    engine.setVisible(true);syncLocation();persist();
  }catch(error){dispose();throw error}
  // Neither renderer nor bridge is a project mutation interface. This narrow
  // projection facade supports only its lifecycle and local presentation.
  const finder=createOfficeFinder({engine:()=>engine,current:present,status:()=>api.current()?'ready':'unavailable'});
  // Renderer IDs include the owner and the complete native Worker ID.
  // A standby model without one confirmed visible target is not a work location.
  function located(actor){
    const pos=actor?.group.position;
    return !!actor?.group.visible&&!actor.suspended&&Number.isFinite(pos.x)&&Number.isFinite(pos.z)&&
      (actor.role==='helper'||actor.role==='worker'&&engine.objectsById.has(actor.activity.objectId));
  }
  function findWorkers(query){
    if(!present())return [];
    const groups=finder.rows('workers',''),counts=new Map(),seen=new Map(),results=[];
    for(const group of groups)counts.set(group.title,(counts.get(group.title)||0)+1);
    const needle=query.toLocaleLowerCase(),matches=text=>text.toLocaleLowerCase().includes(needle);
    for(const group of groups){
      const n=(seen.get(group.title)||0)+1;seen.set(group.title,n);
      const title=counts.get(group.title)>1?group.title+' ('+n+')':group.title;
      const own=matches(title);
      const workers=group.workers.filter(w=>own||matches(w.title+' '+w.detail+' '+w.target))
        .map(({id,kind,title,detail})=>({id,kind,title,detail,located:located(engine.trackedActor(id))}));
      if(own||workers.length)results.push({id:group.id,kind:group.kind,title,workers,located:located(engine.trackedActor(group.id))});
    }
    return results;
  }
  // Do not infer a location from a name or the fallback room of an
  // unresolved declaration. Only the live world knows the storage assignment.
  function placement(object){
    if(!object?.owned)return null;
    const room=engine.roomFor(object);
    if(!room||!engine.rooms.has(room.id))return null;
    const target={id:object.id,roomId:room.id,roomName:room.category.name};
    if(object.kind==='Category')return room.category.id===object.id&&room.category.kind==='Category'?target:null;
    const station=engine.objectStations.get(object.id);
    if(!station||engine.stationGroups.get(station.id)!==station||station.room!==room||
      (object.parent&&object.parent!==room.id)||!station.contents.some(row=>row.id===object.id))return null;
    return {...target,stationId:station.id,number:station.index+1};
  }
  function elements(){
    if(!present()||!engine.active||engine.edit)return [];
    engine.refreshSource();
    return engine.source.objects.map(placement).filter(Boolean);
  }
  function restoreCamera(previous){
    if(!present()||!engine.active||engine.edit)return false;
    engine.stopFollowing();
    engine.closeRadial(true);engine.inspector.hidden=true;engine.inspector.replaceChildren();
    Object.assign(engine.layout.camera,camera(previous));
    engine.updateCamera(true);engine.saveOffice();
    engine.canvas.focus({preventScroll:true});
    return true;
  }
  function navigate(kind,id,expected){
    if(!present()||!engine.active)return false;
    if(kind==='object'){
      engine.refreshSource();
      const current=placement(engine.objectsById.get(id));
      if(engine.edit||!current||expected&&(expected.roomId!==current.roomId||expected.stationId!==current.stationId))return false;
      if(!finder.navigate(kind,id))return false;
      engine.canvas.focus({preventScroll:true});
      return true;
    }
    if(kind==='office-helper'||kind==='office-worker'){
      engine.refreshSource();
      const actor=engine.trackedActor(id);
      if(engine.edit||!located(actor)||kind!=='office-'+actor.role)return false;
      // The pack rechecks membership on navigation and owns camera tracking.
      if(!finder.navigate(kind,id))return false;
      engine.canvas.focus({preventScroll:true});
      return true;
    }
    return finder.navigate(kind,id);
  }
  return {
    navigate,findWorkers,elements,restoreCamera,
    actorLocation:(helper,worker)=>{
      if(!present()||!engine.active)return null;
      const actor=worker?engine.workerActors.find(a=>a.helperId===helper&&a.workerId===worker):engine.helperActors.find(a=>a.id===helper);
      if(!located(actor))return null;
      const room=engine.roomAt(actor.group.position);
      return {room:room?.category.name||'',following:engine.following===actor.id};
    },
    canVisitPanel:()=>present()&&engine.active&&!engine.edit,
    findRooms:query=>finder.rows('text',query.toLocaleLowerCase()).filter(row=>row.kind==='office-room'),
    navigateWorker:(helperId,workerId)=>{
      if(!present())return false;
      const actor=engine.workerActors.find(row=>row.helperId===helperId&&row.workerId===workerId);
      return !!actor&&navigate('office-worker',actor.id)
    },
    refresh:()=>{
      if(!present()||!engine?.active)return;
      engine.refreshSource();engine.setCharacterPresentation(api.characters?.()!==false);wardrobe.refresh();
      if(engine.following&&!engine.following.startsWith('cleaner:')&&!located(engine.trackedActor(engine.following)))engine.stopFollowing();
    },
    visible:value=>{
      if(disposed||!engine)return;
      if(!value){
        wardrobe.close();engine.pointerScreen=null;engine.updateMiniMapPointer();
        // Switching views suspends presentation, not the selected task.
        // setVisible(true) refreshes the cast before we resume tracking.
        if(['helper','worker'].includes(engine.radialPick?.kind))engine.closeRadial(false);
      }
      engine.setVisible(value===true&&api.current());
      if(value){
        if(engine.following&&!engine.following.startsWith('cleaner:')&&!located(engine.trackedActor(engine.following)))engine.stopFollowing();
        engine.setCharacterPresentation(api.characters?.()!==false);syncLocation();wardrobe.refresh()
      }
    },
    zoom:anchor=>{if(!disposed&&engine?.active)engine.showZoom(anchor)},
    map:()=>{if(!disposed&&engine?.active)engine.openMap()},
    fit:()=>{if(!disposed&&engine?.active)engine.fit()},
    arrangeAvailable:()=>!!release,camera:()=>camera(owner.officeLayout.camera),
    checkpoint:persist,dispose
  };
}
