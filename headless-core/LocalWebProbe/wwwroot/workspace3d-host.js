// Presentation adapter only. The actual renderer, world, actor and voxel
// implementations are loaded from the verified native Workspace3D bundle.
// The host supplies an authorized declaration projection, never a mutable
// project model, source path, task dispatch API or write capability.
import {mount} from './workspace3d/office.js';

const bounded=(value,lo,hi,fallback)=>Number.isFinite(value)?Math.max(lo,Math.min(hi,value)):fallback;
function camera(value){return {x:bounded(value?.x,-100000,100000,0),z:bounded(value?.z,-100000,100000,0),scale:bounded(value?.scale,.3,5,1)}}

export async function createWorkspace3DHost(api){
  const host=api.host,restored=api.restore();
  const validCamera=restored&&['x','z','scale'].every(key=>Number.isFinite(restored[key]));
  // The native renderer's v2 floorplan initialization intentionally
  // resets old/missing layouts. Only a validated camera for this current
  // private scope restores its initialized camera, not old room geometry.
  const owner={officeLayout:{rooms:{},stations:{},props:[],camera:camera(restored),
    floorplanVersion:2,initialized:!!validCamera}};
  let engine=null,disposed=false;
  const style=document.createElement('link');style.rel='stylesheet';style.href=new URL('./workspace3d/office.css',import.meta.url);
  const loaded=new Promise((resolve,reject)=>{style.onload=resolve;style.onerror=()=>reject(Error('Fixed renderer stylesheet unavailable'))});
  const mapButton=host.querySelector('[data-office-map]'),priorMap=mapButton.onclick;
  document.head.append(style);
  function persist(){if(!disposed&&api.current())api.persist(camera(owner.officeLayout.camera))}
  const step=(scale,event)=>bounded(scale*Math.exp(-event.deltaY*.001),.3,5,1);step.reset=()=>{};
  const bridge={
    observedOnly:true,showHelperCharacters:true,
    read:()=>api.current()?api.source():{id:'',name:'',objects:[],helpers:[],helperTitles:{},issues:[],skins:{},resources:[]},
    owner:()=>owner,workspaceId:()=>api.identity,
    save:persist,zoom:()=>{if(api.current())api.zoom(owner.officeLayout.camera.scale)},steppedZoom:step,
    announce:message=>{if(api.current())api.announce(message)},notify:message=>{if(api.current())api.announce(message)},
    openObject:id=>{if(api.current()&&api.source().objects.some(row=>row.id===id))api.openObject(id)},
    openCategory:(group,parent)=>{if(api.current())api.openCategory(group,parent)},
    canChat:()=>false,chat:()=>{},canWrite:()=>false,canArrange:()=>false,
    canInspectTask:(helper,row)=>api.current()&&api.source().helpers.some(h=>h.id===helper.id&&h.workers.some(w=>w.id===row.id&&w.objectId===row.objectId)),
    recover:()=>{if(api.current())api.unavailable()}
  };
  function dispose(){
    if(disposed)return;persist();disposed=true;
    try{engine?.setVisible(false);engine?.dispose()}finally{engine=null;mapButton.onclick=priorMap;style.remove();host.querySelectorAll('.voxel-office,.office-workspace-map-shield,.office-zoom-menu').forEach(node=>node.remove())}
  }
  try{
    await loaded;if(!api.current())throw Error('Workspace scope changed');
    engine=mount(host,bridge);
    engine.setVisible(true);
  }catch(error){dispose();throw error}
  // Neither renderer nor bridge is a project mutation interface. This narrow
  // projection facade supports only its lifecycle and local presentation.
  return {
    refresh:()=>{if(!disposed&&api.current()&&engine?.active)engine.refreshSource()},
    visible:value=>{if(!disposed&&engine)engine.setVisible(value===true&&api.current())},
    zoom:anchor=>{if(!disposed&&engine?.active)engine.showZoom(anchor)},
    map:()=>{if(!disposed&&engine?.active)engine.openMap()},
    fit:()=>{if(!disposed&&engine?.active)engine.fit()},
    camera:()=>camera(owner.officeLayout.camera),
    dispose
  };
}
