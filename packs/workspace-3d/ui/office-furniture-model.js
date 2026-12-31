/* Furniture is a set of equal-sized, axis-aligned voxel cells. */
(function(root){
 'use strict';
 const G=root.ConfectoryVoxelGrid||(typeof require==='function'?require('./voxel-grid.js'):null),axes=G.axes,unit=G.unit,maxBlocks=65536,range=256,motions=['stand','sit','read','drink','work'],copy=value=>JSON.parse(JSON.stringify(value)),color=value=>/^#[0-9a-f]{6}$/i.test(value||'')?value.toLowerCase():'#bea57b',finite=value=>typeof value==='number'&&Number.isFinite(value),round=value=>Math.round(value*1000)/1000;
 function block(value){
  if(!value||typeof value.id!=='string'||!value.id||value.id.length>160)return null;const position={};for(const a of axes){const p=value.position?.[a]??0;if(!Number.isInteger(p)||Math.abs(p)>range||value.size&&value.size[a]!==1||value.rotation&&value.rotation[a]!==0)return null;position[a]=p}return {id:value.id,color:color(value.color),position};
 }
 const extent=()=>({x:1,y:1,z:1}),bounds=blocks=>G.bounds(blocks.map(b=>b.position)),overlap=(a,b)=>G.key(a.position)===G.key(b.position);
 function validate(blocks){if(!Array.isArray(blocks)||!blocks.length)return 'last';if(blocks.length>maxBlocks)return 'limit';const ids=new Set(),cells=new Set();for(const raw of blocks){const b=block(raw);if(!b||ids.has(b.id))return 'bounds';const k=G.key(b.position);if(cells.has(k))return 'occupied';ids.add(b.id);cells.add(k)}return ''}
 // Sample the same fixed lattice for old presets and legacy cuboid drafts.
 // A thin part occupies at least one cell; later parts retain their colors.
 function fromBoxes(boxes,prefix='preset'){
  if(!Array.isArray(boxes)||!boxes.length||boxes.length>256)return null;const cells=new Map();let visits=0;
  for(const b of boxes){if(axes.some(a=>!finite(b.min?.[a])||!finite(b.max?.[a])||b.max[a]<=b.min[a]||Math.abs(b.min[a])>range+1||Math.abs(b.max[a])>range+1))return null;const start={},end={};for(const a of axes){start[a]=Math.ceil(b.min[a]-.5);end[a]=Math.ceil(b.max[a]-.5)-1;if(end[a]<start[a])start[a]=end[a]=Math.floor((b.min[a]+b.max[a])/2)}const count=axes.reduce((n,a)=>n*(end[a]-start[a]+1),1);if(count>maxBlocks||((visits+=count)>maxBlocks*16))return null;for(let y=start.y;y<=end.y;y++)for(let z=start.z;z<=end.z;z++)for(let x=start.x;x<=end.x;x++){const position={x,y,z},k=G.key(position);cells.set(k,{id:prefix+':'+k,color:color(b.color),position});if(cells.size>maxBlocks)return null}}
  const blocks=[...cells.values()];return validate(blocks)?null:blocks;
 }
 function normalizeDesign(value){
  if(!value||typeof value.id!=='string'||!value.id||value.id.length>160)return null;const actions=normalizeActions(value.actions);if(!actions)return null;let blocks,base=value.origin;
  if(value.version===2){if(value.voxelSize!==unit)return null;const raw=value.voxels;if(raw!==undefined){if(!Array.isArray(raw)||!raw.length||raw.length>maxBlocks)return null;blocks=raw.map(v=>Array.isArray(v)&&v.length===4&&Number.isInteger(v[3])&&v[3]>=0&&v[3]<=0xffffff?block({id:'v:'+v.slice(0,3).join(','),position:{x:v[0],y:v[1],z:v[2]},color:'#'+v[3].toString(16).padStart(6,'0')}):null)}else blocks=Array.isArray(value.blocks)?value.blocks.map(block):null;if(!blocks||validate(blocks))return null;
  }else{
   if(!Array.isArray(value.blocks)||!value.blocks.length||value.blocks.length>128)return null;const boxes=[];
   for(const b of value.blocks){if(!b||!b.position||!b.size)return null;const size={...b.size};if(axes.some(a=>!finite(b.position[a])||Math.abs(b.position[a])>8||!finite(size[a])||size[a]<.001||size[a]>16||!Number.isInteger(b.rotation?.[a]??0)))return null;for(const a of ['z','y','x'])if((b.rotation?.[a]||0)%2){const [u,v]=axes.filter(k=>k!==a);[size[u],size[v]]=[size[v],size[u]]}boxes.push({min:Object.fromEntries(axes.map(a=>[a,(b.position[a]-size[a]/2)*.5/unit])),max:Object.fromEntries(axes.map(a=>[a,(b.position[a]+size[a]/2)*.5/unit])),color:b.color})}
   blocks=fromBoxes(boxes,'legacy');if(!blocks)return null;if(base)base=Object.fromEntries(axes.map(a=>[a,base[a]*.5/unit]));else{const min={},max={};for(const a of axes){min[a]=Math.min(...boxes.map(b=>b.min[a]));max[a]=Math.max(...boxes.map(b=>b.max[a]))}base={x:(min.x+max.x)/2,y:min.y,z:(min.z+max.z)/2}}
  }
  const result={version:2,voxelSize:unit,id:value.id,name:String(value.name||'').trim().slice(0,60)||'Voxel Furniture',blocks,actions};if(base){if(!axes.every(a=>finite(base[a])&&Math.abs(base[a])<=range))return null;result.origin={...base}}return result;
 }
 function serializeDesign(value){const d=normalizeDesign(value);if(!d)return null;const {blocks,...rest}=d;return {...rest,voxels:blocks.map(b=>[b.position.x,b.position.y,b.position.z,parseInt(b.color.slice(1),16)])}}
 function update(blocks,id,patch){if(patch.size||patch.rotation)return {error:'fixed'};const before=blocks.find(b=>b.id===id);if(!before)return {error:'missing'};const next=block({...before,...patch,id,position:{...before.position,...patch.position}});if(!next)return {error:'bounds'};const result=blocks.map(b=>b.id===id?next:b),error=validate(result);return error?{error}:{blocks:result,id,ids:[id]}}
 function attach(blocks,id,face,newId,shade){const b=blocks.find(b=>b.id===id),a=face?.[0];if(!b||!axes.includes(a)||!['+','-'].includes(face?.[1]))return {error:'missing'};const next=block({id:newId,color:shade||b.color,position:{...b.position,[a]:b.position[a]+(face[1]==='+'?1:-1)}});if(!next)return {error:'bounds'};const result=[...blocks,next],error=validate(result);return error?{error}:{blocks:result,id:newId,ids:[newId]}}
 function removeSelection(blocks,ids){const selected=new Set(ids),result=blocks.filter(b=>!selected.has(b.id));if(result.length===blocks.length)return {error:'missing'};if(!result.length)return {error:'last'};return {blocks:result,id:result[0].id,ids:[]}}
 const remove=(blocks,id)=>removeSelection(blocks,[id]);
 function transformSelection(blocks,ids,{axis='y',step=0,rotate=false,pivot=null,color:ink=null}={}){
  const selected=new Set(ids),chosen=blocks.filter(b=>selected.has(b.id));if(!chosen.length)return {error:'missing'};if(!axes.includes(axis)||!Number.isInteger(step))return {error:'bounds'};let points=chosen.map(b=>b.position),center=pivot;if(rotate){const r=G.rotate(points,{axis,center});if(!r)return {error:'bounds'};points=r.points;center=r.pivot}else if(step){points=points.map(p=>({...p,[axis]:p[axis]+step}));if(center)center={...center,[axis]:center[axis]+step}}
  const moved=new Map(chosen.map((b,i)=>[b.id,{...b,color:ink?color(ink):b.color,position:points[i]}])),result=blocks.map(b=>moved.get(b.id)||b),error=validate(result);return error?{error}:{blocks:result,id:chosen[0].id,ids:chosen.map(b=>b.id),pivot:center};
 }
 // Merge only the draw geometry. Authoring and selection always address cells.
 function renderBoxes(blocks,selected=new Set()){
  const remaining=new Map(blocks.map(b=>[G.key(b.position),{...b,selected:selected.has(b.id)}])),runs=[];const same=(p,b)=>{const other=remaining.get(G.key(p));return other&&other.color===b.color&&other.selected===b.selected};
  for(const b of blocks){const p=b.position;if(!remaining.has(G.key(p)))continue;const ink=remaining.get(G.key(p));let sx=1,sy=1,sz=1;while(same({x:p.x+sx,y:p.y,z:p.z},ink))sx++;const row=z=>{for(let x=p.x;x<p.x+sx;x++)if(!same({x,y:p.y,z},ink))return false;return true};while(row(p.z+sz))sz++;const slab=y=>{for(let z=p.z;z<p.z+sz;z++)for(let x=p.x;x<p.x+sx;x++)if(!same({x,y,z},ink))return false;return true};while(slab(p.y+sy))sy++;for(let y=p.y;y<p.y+sy;y++)for(let z=p.z;z<p.z+sz;z++)for(let x=p.x;x<p.x+sx;x++)remaining.delete(x+','+y+','+z);runs.push({position:{...p},size:{x:sx,y:sy,z:sz},color:b.color,selected:ink.selected})}return runs;
 }
 function action(value){
  if(!value||typeof value.id!=='string'||!value.id||value.id.length>160)return null;const position={};for(const axis of axes){const n=value.position?.[axis]??0;if(!finite(n)||Math.abs(n)>8)return null;position[axis]=round(n)}const facing=value.facing??0,duration=value.duration??8;if(!finite(facing)||!finite(duration)||duration<1||duration>120)return null;
  return {id:value.id,name:String(value.name||'').trim().slice(0,60)||'Action',enabled:value.enabled!==false,motion:motions.includes(value.motion)?value.motion:'stand',conditions:{role:['helper','worker'].includes(value.conditions?.role)?value.conditions.role:'any',activity:['idle','busy'].includes(value.conditions?.activity)?value.conditions.activity:'any',exclusive:value.conditions?.exclusive!==false},position,facing:((round(facing)%360)+360)%360,duration};
 }
 function normalizeActions(values){if(values===undefined)return [];if(!Array.isArray(values)||values.length>24)return null;const result=[],seen=new Set();for(const raw of values){const next=action(raw);if(!next||seen.has(next.id))return null;seen.add(next.id);result.push(next)}return result}
 function canUse(value,actor,{occupied=false,busy=false}={}){return !!value?.enabled&&!!actor&&!actor.presentationHidden&&!actor.arriving&&!actor.suspended&&(value.conditions.role==='any'||value.conditions.role===actor.role)&&(value.conditions.activity==='any'||(value.conditions.activity==='busy')===busy)&&(!value.conditions.exclusive||!occupied)}
 function origin(design){if(design.origin)return {...design.origin};const b=bounds(design.blocks);return {x:(b.min.x+b.max.x)/2,y:b.min.y,z:(b.min.z+b.max.z)/2}}
 function actionPoint(design,value){const o=origin(design);return Object.fromEntries(axes.map(axis=>[axis,o[axis]+value.position[axis]/unit]))}
 function worldAction(value,prop,room={x:0,y:0,z:0}){const angle=prop.rotation||0,scale=prop.scale||1,c=Math.cos(angle),s=Math.sin(angle),p=value.position;return {x:(room.x||0)+(prop.x||0)+(p.x*c+p.z*s)*scale,y:(room.y||0)+(prop.y||0)+p.y*scale,z:(room.z||0)+(prop.z||0)+(p.z*c-p.x*s)*scale,rotation:angle+value.facing*Math.PI/180}}
 const api={axes,maxBlocks,unit,block,extent,bounds,overlap,normalizeDesign,serializeDesign,validate,update,attach,remove,removeSelection,transformSelection,renderBoxes,action,normalizeActions,canUse,origin,actionPoint,worldAction,fromBoxes};root.ConfectoryOfficeFurniture=api;if(typeof module!=='undefined'&&module.exports)module.exports=api;
})(typeof globalThis!=='undefined'?globalThis:this);
