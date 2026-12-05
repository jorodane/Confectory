// Presentation adapter only. The actual renderer, world, actor and voxel
// implementations are loaded from the verified native Workspace3D bundle.
// The host supplies an authorized declaration projection, never a mutable
// project model, source path, task dispatch API or write capability.
import {mount} from './workspace3d/office.js';
import {createOfficeFinder} from './workspace3d/finder.js';

// Bound the native private checkpoint, not its renderer geometry. Inputs
// from browser storage are untrusted presentation data, not project IDs.
const geometryKeys=['rooms','stations','storages','decorations','signs','cleaners'];
const propKinds=new Set(['plant','planter','bench','shelf','lamp','fountain','cafeTable','chair','signpost','floorSign','wallSign','wallClock','wallLamp','wallBoard','workbench']);
const keyOk=key=>typeof key==='string'&&key.length>0&&key.length<=512&&!['__proto__','prototype','constructor'].includes(key);
const record=value=>value&&typeof value==='object'&&!Array.isArray(value);
function nativeRecord(value){
  if(!record(value))throw Error('Invalid private arrangement record');
  const clean={};
  for(const [key,item] of Object.entries(value)){
    if(['x','z','y','rotation','scale','size'].includes(key)){
      if(!Number.isFinite(item)||Math.abs(item)>10000||(key==='scale'&&(item<.5||item>2))||(key==='size'&&(item<0||item>4)))throw Error('Private geometry outside bounded checkpoint');
    }else if(key==='style'){if(!Number.isInteger(item)||item<0||item>2)throw Error('Invalid style')}
    else if(key==='color'){if(typeof item!=='string'||!/^#[a-f0-9]{6}$/i.test(item))throw Error('Invalid color')}
    else if(key==='text'){if(typeof item!=='string'||item.length>40)throw Error('Invalid sign text')}
    else if(key==='wallFace'){if(!['x-','x+','z-','z+'].includes(item))throw Error('Invalid wall face')}
    else if(key==='kind'){if(!propKinds.has(item))throw Error('Invalid furniture kind')}
    else if(key==='id'||key==='roomId'){if(!keyOk(item))throw Error('Invalid private identity')}
    else if(key==='deleted'){if(typeof item!=='boolean')throw Error('Invalid deletion marker')}
    else if(item===undefined)continue;
    else throw Error('Unsupported private layout field');
    clean[key]=item;
  }
  return clean;
}
function privateLayout(value){
  if(!record(value)||value.floorplanVersion!==2)throw Error('Unknown private floorplan');
  const result={floorplanVersion:2,initialized:value.initialized===true,camera:camera(value.camera),seenHelpers:[]};
  for(const key of geometryKeys){
    const map=value[key]??{};
    if(!record(map)||Object.keys(map).length>2048)throw Error('Private arrangement limit');
    result[key]=Object.fromEntries(Object.entries(map).map(([id,item])=>{if(!keyOk(id))throw Error('Invalid private key');return [id,nativeRecord(item)]}));
  }
  if(!Array.isArray(value.props)||value.props.length>512)throw Error('Private furniture limit');
  result.props=value.props.map(nativeRecord);
  if(result.props.some(item=>!item.id||!item.roomId||!item.kind)||new Set(result.props.map(item=>item.id)).size!==result.props.length)throw Error('Invalid private furniture identity');
  if(Array.isArray(value.seenHelpers))result.seenHelpers=value.seenHelpers.filter(keyOk).slice(0,256);
  if(JSON.stringify(result).length>262144)throw Error('Private arrangement checkpoint limit');
  return result;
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
  document.head.append(style);
  function snapshot(){return privateLayout(engine?.checkpointLayout()??owner.officeLayout)}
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
  const bridge={
    observedOnly:true,showHelperCharacters:true,
    read:()=>api.current()?api.source():{id:'',name:'',objects:[],helpers:[],helperTitles:{},issues:[],skins:{},resources:[]},
    owner:()=>owner,workspaceId:()=>api.identity,
    save:persist,zoom:()=>{if(api.current())api.zoom(owner.officeLayout.camera.scale)},steppedZoom:step,
    announce:message=>{if(api.current())api.announce(message)},notify:message=>{if(api.current())api.announce(message)},
    openObject:id=>{if(present()&&api.source().objects.some(row=>row.id===id))api.openObject(id)},
    openCategory:(group,parent)=>{if(present())api.openCategory(group,parent)},
    canChat:()=>false,chat:()=>{},canWrite:id=>arrange()&&(id.startsWith("__")||api.source().objects.some(row=>row.id===id&&row.owned===true)),canArrange:arrange,
    canInspectTask:(helper,row)=>api.current()&&api.source().helpers.some(h=>h.id===helper.id&&h.workers.some(w=>w.id===row.id&&w.objectId===row.objectId)),
    recover:()=>{if(api.current())api.unavailable()}
  };
  function dispose(){
    if(disposed)return;disposed=true;
    try{engine?.setVisible(false);engine?.dispose()}finally{engine=null;mapButton.onclick=priorMap;style.remove();release?.();host.querySelectorAll('.voxel-office,.office-workspace-map-shield,.office-zoom-menu').forEach(node=>node.remove())}
  }
  try{
    await loaded;if(!api.current())throw Error('Workspace scope changed');
    engine=mount(host,bridge);
    engine.setVisible(true);persist();
  }catch(error){dispose();throw error}
  // Neither renderer nor bridge is a project mutation interface. This narrow
  // projection facade supports only its lifecycle and local presentation.
  const finder=createOfficeFinder({engine:()=>engine,current:present,status:()=>api.current()?'ready':'unavailable'});
  return {
    navigate:(kind,id)=>finder.navigate(kind,id),
    navigateWorker:(helperId,workerId)=>{
      if(!present())return false;
      const actor=engine.workerActors.find(row=>row.helperId===helperId&&row.workerId===workerId);
      return !!actor&&finder.navigate('office-worker',actor.id)
    },
    refresh:()=>{if(!disposed&&api.current()&&engine?.active)engine.refreshSource()},
    visible:value=>{if(!disposed&&engine)engine.setVisible(value===true&&api.current())},
    zoom:anchor=>{if(!disposed&&engine?.active)engine.showZoom(anchor)},
    map:()=>{if(!disposed&&engine?.active)engine.openMap()},
    fit:()=>{if(!disposed&&engine?.active)engine.fit()},
    arrangeAvailable:()=>!!release,camera:()=>camera(owner.officeLayout.camera),
    checkpoint:persist,dispose
  };
}
