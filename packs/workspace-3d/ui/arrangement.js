// Checkpoint only committed private geometry; preserve current camera/view metadata.
export function checkpointOfficeLayout(layout,pending=null){
 const value=structuredClone(layout);
 if(pending)for(const key of ['rooms','stations','storages','decorations','signs','cleaners','props','furnitureDesigns','furnitureOverrides'])if(Object.hasOwn(pending,key))value[key]=structuredClone(pending[key]);
 return value;
}

// Presets without editable seat or worker actions. Like v923, sample
// the bounds of the clock discs, hands and fountain into fixed cells.
// Signs keep their instance text planes, outside the voxel model.
export const privatePresetKinds=Object.freeze(['shelf','lamp','wallLamp','wallSign','wallBoard','signpost','floorSign','wallClock','fountain','plant','planter','cafeTable','bench','chair']);

// v923 office.js:65. These are fixed attachment points, never user actions.
// The renderer keeps its pre-existing instance keys for restClaims.
function seat(kind,index,x){
 return Object.freeze({id:kind+'-seat-'+index,position:Object.freeze({x,y:.565,z:0}),facing:0});
}
const benchSeats=Object.freeze([seat('bench',0,-.58),seat('bench',1,.58)]);
const chairSeats=Object.freeze([seat('chair',0,0)]);
export function fixedSeats(kind){
 return kind==='bench'?benchSeats:kind==='chair'?chairSeats:null;
}

// Chair IDs predate the separate seat anchors. Do not replace them on inspection.
export function fixedSeatId(prop,anchor){
 return prop.kind==='chair'?prop.id:prop.id+':'+anchor.position.x;
}

// Only a live, unique attachment in this placement can describe a seat.
// Rest claims describe activity and are deliberately not part of this projection.
export function placedSeats({room,group,prop},spots,design){
 const anchors=fixedSeats(prop.kind);
 if(!anchors||room.zone!=='lounge'||room.id!==prop.roomId||group.parent!==room.group)return [];
 const transform={x:group.position.x,z:group.position.z,rotation:group.rotation.y,scale:group.scale.x};
 const attached=spots.filter(s=>s.propId===prop.id);
 return anchors.map(anchor=>{
  const id=fixedSeatId(prop,anchor);
  const matches=attached.filter(s=>s.actionId===anchor.id||s.id===id);
  const seat=matches[0];
  if(matches.length!==1||seat.id!==id||seat.actionId!==anchor.id||!seat.seated||
    (prop.kind==='chair'&&seat.chair!==group)||(design&&anchorIssue(anchor,design)))return null;
  const point=globalThis.ConfectoryOfficeFurniture.worldAction(anchor,transform,room.group.position);
  const diff=[seat.x-point.x,seat.z-point.z,seat.seatHeight-point.y,seat.rotation-point.rotation];
  return diff.every(n=>Math.abs(n)<1e-9)?seat:null;
 });
}

// Guard the attachment itself, not a speculative character collision hull.
// A fixed-origin seat needs its surface below the point and a clear point.
export function anchorIssue(anchor,design){
 const F=globalThis.ConfectoryOfficeFurniture;
 const point=F.actionPoint(design,anchor);
 const x=Math.floor(point.x),z=Math.floor(point.z),y=Math.floor(point.y);
 let supported=false;
 for(const {position:p} of design.blocks){
  if(p.x!==x||p.z!==z)continue;
  if(p.y===y)return '기존 좌석 위치가 복셀로 막힙니다.';
  if(p.y===y-1)supported=true;
 }
 if(!supported)return '기존 좌석 바로 아래에 앉을 면이 필요합니다.';
 return '';
}
export function seatIssue(kind,design){
 for(const anchor of fixedSeats(kind)||[]){
  const issue=anchorIssue(anchor,design);
  if(issue)return issue;
 }
 return '';
}
