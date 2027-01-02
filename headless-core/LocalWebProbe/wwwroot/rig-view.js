// v923's ordinary joint nodes use local XYZ Euler angles. RigMotion v1
// stores a unit xyzw quaternion. Only the degree inputs cross this boundary.
function rigLocalDegrees(q){
  const length=Math.hypot(...q);
  if(q.length!==4||!q.every(n=>Number.isFinite(n)&&Math.abs(n)<=1)||Math.abs(length*length-1)>1e-5)return null;
  const [x,y,z,w]=q.map(v=>v/length);
  const sy=2*(x*z+w*y),m11=1-2*(y*y+z*z),m12=2*(x*y-w*z);
  const cy=Math.hypot(m11,m12);
  // At a pole only the combined angle is determined. Use Z=0 for display.
  const a=cy<1e-10?Math.atan2(2*(y*z+w*x),1-2*(x*x+z*z)):
    Math.atan2(2*(w*x-y*z),1-2*(x*x+y*y));
  return [a,Math.atan2(sy,cy),cy<1e-10?0:Math.atan2(-m12,m11)].map(v=>v*180/Math.PI);
}
function rigDegreeRotation(degrees,prior){
  const half=degrees.map(v=>(v%360)*Math.PI/360);
  const [a,b,c]=half.map(Math.sin),[u,v,w]=half.map(Math.cos);
  const q=[a*v*w+u*b*c,u*b*w-a*v*c,u*v*c+a*b*w,u*v*w-a*b*c];
  const norm=Math.hypot(...q);
  // Keep the nearest sign and avoid a journal delta for equivalent turns.
  const sign=q.reduce((s,x,i)=>s+x*prior[i],0)<0?-1:1;
  const next=q.map(x=>sign*x/norm),oldLength=Math.hypot(...prior);
  return next.every((v,i)=>Math.abs(v-prior[i]/oldLength)<1e-13)?prior:next;
}
// Per-axis bounds from the RigMotion v1 Transform contract. Input and
// direct manipulation share them. Do not round values for serialization.
const rigAxisLimits={translation:[-10000,10000],scale:[.001,100]};
function rigAxisValid(key,value){
  const [min,max]=rigAxisLimits[key];
  return Number.isFinite(value)&&value>=min&&value<=max;
}
let rigNumberNoteId=0;
function rigAxisNumber(field,state,name,key,index,value,apply){
  const [min,max]=rigAxisLimits[key],axis='XYZ'[index];
  const title=(key==='scale'?'크기 ':'이동 ')+axis;
  return rigCheckedNumber(field,state,{name,title,caption:axis,key,value,min,max,
    apply:n=>apply(n)?'':'부모와 자식의 변환을 합친 결과가 표시 범위를 벗어납니다.'});
}
// Keep errors local to the current form. Never serialize a partially typed
// number or apply an event from a detached, stale or read-only document.
function rigCheckedNumber(field,state,{name,title,caption=title,key,value,min,max,validate,apply}){
  const label=document.createElement('label'),input=document.createElement('input'),note=document.createElement('small');
  const version=field.saved.version,source=state.text;
  label.append(caption+' ',input,note);
  input.type='number';input.step='any';input.min=String(min);input.max=String(max);
  input.dataset.part=name;input.dataset.rigNumber='true';input.dataset.childWrite='true';
  if(key)input.dataset.rigAxis=key;
  input.disabled=field.input.disabled||field.base!==version||!!field.pending||!!field.incoming;
  note.dataset.part=name+'-note';note.id='rig-number-hint-'+(++rigNumberNoteId);note.setAttribute('role','status');
  input.setAttribute('aria-label',title);input.setAttribute('aria-describedby',note.id);
  function show(message=''){
    if(message)input.setAttribute('aria-invalid','true');
    else input.removeAttribute('aria-invalid');
    note.hidden=!message;
    note.textContent=message?title+' · '+message+' Esc로 '+value+' 복원.':'';
  }
  function restore(){input.value=String(value);show()}
  restore();
  function error(n){
    if(!Number.isFinite(n))return '유효한 숫자를 입력하세요.';
    if(n<min||n>max)return min+' 이상 '+max+' 이하로 입력하세요.';
    return validate?.(n);
  }
  input.oninput=()=>show(error(input.valueAsNumber));
  input.onkeydown=e=>{
    if(e.isComposing)return;
    if(e.key==='Escape'){e.preventDefault();e.stopPropagation();restore()}
    if(e.key==='Enter'){
      e.preventDefault();e.stopPropagation();
      input.dispatchEvent(new Event('change'));
      if(!input.hasAttribute('aria-invalid'))input.blur();
    }
  };
  input.onchange=()=>{
    if(!input.isConnected||input.disabled||!state.controls.contains(input)||
       field.saved.version!==version||field.base!==version||field.input.value!==source||
       field.input.disabled||!field.canWrite||field.pending||field.incoming||
       !connected||!homeActive||document.hidden||windows.get(field.row.id)!==field.row||
       state.axisEditor?.busy()){restore();return}
    const n=input.valueAsNumber,message=error(n);
    if(message){show(message);return}
    if(n===value){restore();return}
    const issue=apply(n);
    // A private comparison repaints the two canvases in place. Its controls
    // survive successive edits, so Esc restores the latest valid number.
    if(!issue&&state.variantLive)value=n;
    show(issue);
  };
  return label;
}
// RigMotion v1 stores seconds between adjacent full poses, not frame indices.
// Accumulate in the pack's order, without rounding, sorting or moving keys.
function rigIntervalControls(field,state,action,delta,mutate){
  const {keyPoses:poses,deltas}=action;
  if(poses.length<2||poses.length>32||deltas.length!==poses.length-1||
     new Set(poses.map(p=>p.id)).size!==poses.length||
     deltas.some((d,i)=>d.from!==poses[i].id||d.to!==poses[i+1].id)||
     !Array.isArray(delta.easing)||delta.easing.length!==4){
    const note=document.createElement('small');
    note.textContent='구간의 키 연결 순서와 제어점 네 개를 확인하세요.';
    state.controls.append(note);return;
  }
  state.navigator.intervalButtons(action,delta);
  const durationError=value=>{
    const total=deltas.reduce((sum,d)=>sum+(d===delta?value:d.duration),0);
    if(!Number.isFinite(total)||total>3600)return '동작 구간 합계는 3,600초 이하여야 합니다.';
    if(action.duration!=null&&total>action.duration)return '마지막 키가 재생 시간을 넘습니다. 재생 시간을 먼저 늘리세요.';
  };
  state.controls.append(rigCheckedNumber(field,state,{
    name:'rig-duration',title:'구간 시간 (초)',value:delta.duration,min:.001,max:600,
    validate:durationError,apply:n=>{delta.duration=n;mutate()}
  }));
  const curve=delta.easing;
  curve.forEach((value,i)=>{
    const horizontal=i===0||i===2;
    state.controls.append(rigCheckedNumber(field,state,{
      name:'rig-bezier-'+i,title:'Bézier '+['x1','y1','x2','y2'][i],value,
      min:horizontal?0:-4,max:horizontal?1:4,
      validate:n=>{
        if(i===0&&n>curve[2])return 'x2 ('+curve[2]+') 이하여야 합니다.';
        if(i===2&&n<curve[0])return 'x1 ('+curve[0]+') 이상이어야 합니다.';
      },
      apply:n=>{curve[i]=n;mutate()}
    }));
  });
}
function rigAngleControls(field,state,target,key,mutate){
  const row=document.createElement('div'),label=document.createElement('strong');
  row.className='rig-vector';row.setAttribute('role','group');row.setAttribute('aria-label','로컬 회전 XYZ (도)');
  label.textContent='회전 °';row.append(label);
  const version=field.saved.version,source=state.text;
  const prior=target.rotation;
  const cached=state.localAngles;
  const angles=cached?.key===key&&cached.version===version&&prior.every((v,i)=>v===cached.q[i])?
    cached.angles:rigLocalDegrees(prior);
  if(!angles){row.append('단위 쿼터니언을 먼저 확인하세요.');return row}
  const text=value=>String(Number(value.toFixed(4)));
  for(const [i,axis] of ['X','Y','Z'].entries()){
    const wrap=document.createElement('label'),input=document.createElement('input');
    wrap.append(axis+' ',input);row.append(wrap);
    input.type='number';input.step='0.1';input.min='-100000';input.max='100000';
    input.dataset.part='rig-degrees-'+i;input.dataset.childWrite='true';
    input.setAttribute('aria-label','로컬 회전 '+axis+' (도)');
    input.disabled=field.input.disabled||field.base!==version||!!field.pending||!!field.incoming;
    const restore=()=>{input.value=text(angles[i]);input.removeAttribute('aria-invalid')};
    restore();input.defaultValue=input.value;
    input.onkeydown=e=>{
      if(e.isComposing)return;
      if(e.key==='Escape'){e.preventDefault();e.stopPropagation();restore()}
      if(e.key==='Enter'){e.preventDefault();e.stopPropagation();input.dispatchEvent(new Event('change'));input.blur()}
    };
    input.onchange=()=>{
      if(!input.isConnected||input.disabled||field.saved.version!==version||field.input.value!==source||
         !state.axisEditor?.writable()||state.axisEditor.busy()){restore();return}
      const n=input.valueAsNumber;
      if(!Number.isFinite(n)||Math.abs(n)>100000){input.setAttribute('aria-invalid','true');return}
      if(n===Number(text(angles[i]))){restore();return}
      const next=angles.slice();next[i]=n;
      const q=rigDegreeRotation(next,prior);
      if(q===prior){restore();return}
      state.localAngles={key,version,q,angles:next};
      target.rotation=q;
      mutate();
    };
  }
  return row;
}

// Resolve a branch in the displayed tree. A draft may have different
// parents from the currently sampled pose, even with the same joint IDs.
function rigBranch(points,selection){
  if(selection==null)return points;
  const ids=new Set([selection]);
  for(const id of ids)for(const p of points)if(p.parent===id)ids.add(p.id);
  return points.filter(p=>ids.has(p.id));
}

// Perspective inspector for the Rig editor. Positions come exclusively from
// the selected editor transform or from the native, confirmed pose sample.
// No pose setters, renderer pack, world simulation or background frame loop.
function createRigInspector(canvas,view,onSelect,editor){
  'use strict';
  const ctx=canvas.getContext('2d'),cx=canvas.width/2,cy=canvas.height/2;
  const tangent=Math.tan(21*Math.PI/180),focal=cy/tangent;
  const plus=(a,b,k=1)=>a.map((v,i)=>v+b[i]*k),dot=(a,b)=>a.reduce((v,n,i)=>v+n*b[i],0);
  const clamp=(v,a,b)=>Math.max(a,Math.min(b,v));
  let handles=[],wire=null;
  let points=[],selection,caption,hits=[],segments=[],animation=0,last=0,fast=false;
  const pointers=new Map(),keys=new Set();
  function basis(){
    const {yaw,pitch}=view.camera,s=Math.sin(yaw),c=Math.cos(yaw),u=Math.sin(pitch),v=Math.cos(pitch);
    return {right:[c,0,-s],up:[-s*u,v,-c*u],back:[s*v,u,c*v]};
  }
  function frame(mode){
    if(!points.length||editor()?.busy())return;
    let nodes=rigBranch(points,mode==='focus'?selection:null);
    if(!nodes.length)return;
    // Do not move a user's camera on each sample. Explicit framing
    // includes a visible layer when its joint is inside the fitted branch.
    const includeMesh=wire&&nodes.some(n=>n.id===wire.joint);
    if(includeMesh)
      nodes=nodes.concat(wire.vertices.map(xyz=>({xyz})));
    const lo=[],hi=[];
    for(let i=0;i<3;i++){
      const values=nodes.map(p=>p.xyz[i]);lo.push(Math.min(...values));hi.push(Math.max(...values));
    }
    const extent=Math.max(.5,(hi[0]-lo[0])*cy/cx,hi[1]-lo[1],hi[2]-lo[2]);
    const distance=extent*.8/tangent,previous=mode==='reset'?null:view.camera;
    view.camera={
      yaw:previous?.yaw??Math.atan2(1,1.5),pitch:previous?.pitch??Math.atan2(.65,Math.hypot(1,1.5)),
      speed:previous?.speed??3,target:lo.map((n,i)=>(n+hi[i])/2),distance,near:Math.max(.001,distance/1000)
    };
    if(includeMesh){
      // Account for perspective and the current orbit when fitting a long
      // attachment. Preserve the legacy skeleton-only framing.
      const {right,up,back}=basis(),camera=view.camera;
      for(const {xyz} of nodes){
        const d=plus(xyz,camera.target,-1);
        const half=Math.max(Math.abs(dot(d,right))*cy/cx,Math.abs(dot(d,up)));
        camera.distance=Math.max(camera.distance,dot(d,back)+1.12*half/tangent+camera.near);
      }
    }
    draw();
  }
  function draw(){
    hits=[];segments=[];handles=[];
    ctx.fillStyle='#14232d';ctx.fillRect(0,0,canvas.width,canvas.height);
    if(!points.length)return;
    const {right,up,back}=basis(),{target,distance,near}=view.camera;
    const projected=new Map();
    for(const {id,parent,xyz} of points){
      const delta=plus(xyz,target,-1),z=distance-dot(delta,back);
      projected.set(id,{id,parent,u:dot(delta,right),v:dot(delta,up),z});
    }
    const pixel=p=>[cx+p.u*focal/p.z,cy-p.v*focal/p.z];
    function clip(a,b){
      if(a.z>=near)return pixel(a);
      const k=(near-a.z)/(b.z-a.z);
      return pixel({u:a.u+(b.u-a.u)*k,v:a.v+(b.v-a.v)*k,z:near});
    }
    function line(a,b,color){
      ctx.strokeStyle=color;ctx.beginPath();ctx.moveTo(...a);ctx.lineTo(...b);ctx.stroke();
    }
    // The native Part transform has already been applied to these
    // world vertices. Keep mesh edges out of bone selection hit tests.
    if(wire){
      const vertices=wire.vertices.map(xyz=>{
        const d=plus(xyz,target,-1);
        return {u:dot(d,right),v:dot(d,up),z:distance-dot(d,back)};
      });
      ctx.beginPath();ctx.lineWidth=1;ctx.strokeStyle='#a9d9f5';
      function edge(a,b){
        if(Math.max(a.z,b.z)<near)return;
        ctx.moveTo(...clip(a,b));ctx.lineTo(...clip(b,a));
      }
      for(const [i,j,k] of wire.triangles){
        edge(vertices[i],vertices[j]);edge(vertices[j],vertices[k]);edge(vertices[k],vertices[i]);
      }
      ctx.stroke();
    }
    const ordered=[...projected.values()].sort((a,b)=>b.z-a.z);
    ctx.lineWidth=3;
    for(const child of ordered){
      const parent=projected.get(child.parent);
      if(!parent||Math.max(parent.z,child.z)<near)continue;
      const a=clip(parent,child),b=clip(child,parent);
      segments.push({a,b,id:parent.id});
      line(a,b,parent.id===selection?'#ffd28a':'#6daca7');
    }
    for(const point of ordered){
      if(point.z<near)continue;
      const [x,y]=pixel(point);
      if(x<0||x>canvas.width||y<0||y>canvas.height)continue;
      hits.push({id:point.id,x,y});
      const selected=point.id===selection;
      ctx.fillStyle=selected?'#ffd28a':'#8bcbb8';
      ctx.beginPath();ctx.arc(x,y,5,0,Math.PI*2);ctx.fill();
      if(selected){ctx.strokeStyle='#fff2a2';ctx.lineWidth=2;ctx.beginPath();ctx.arc(x,y,9,0,Math.PI*2);ctx.stroke()}
    }
    const at=hits.find(p=>p.id===selection);
    if(at){
      ctx.fillStyle='#fff2a2';ctx.font='12px sans-serif';
      ctx.fillText(caption,clamp(at.x+11,4,canvas.width-ctx.measureText(caption).width-6),Math.max(14,at.y-9),canvas.width-10);
    }
    // Differential of the perspective projection at the selected pivot.
    // Axes already include the parent transform (including unequal scales).
    // Keep the controller screen-sized; invert depth below for displacements.
    const edit=editor();
    if(at&&edit?.writable()){
      const {z,u,v}=projected.get(selection),eye=[u,v,-z],len=Math.hypot(...eye);
      const depth=[],hidden=[];
      const axes=edit.frame.axes.map((axis,i)=>{
        const a=dot(right,axis),b=dot(up,axis),c=dot(back,axis);
        depth[i]=c/z;
        hidden[i]=Math.abs(dot([a,b,c],eye))>.99*len*Math.hypot(...axis);
        return [focal*(a+u*c/z)/z,-focal*(b+v*c/z)/z];
      });
      handles=rigHandles(ctx,edit.frame.mode,[at.x,at.y],axes,{hidden,depth,near:near/z});
    }
    ctx.lineWidth=2;
    for(const [i,color] of ['#ff957e','#86e79e','#86c4ff'].entries()){
      const end=[32+right[i]*21,32-up[i]*21];
      line([32,32],end,color);ctx.fillStyle=color;ctx.font='11px sans-serif';ctx.fillText('XYZ'[i],end[0]-3,end[1]-3);
    }
  }
  function offset(event,origin){
    const r=canvas.getBoundingClientRect();
    return [(event.clientX-r.left)*canvas.width/r.width-origin.x,(event.clientY-r.top)*canvas.height/r.height-origin.y];
  }
  function pick(event){
    const rect=canvas.getBoundingClientRect(),x=(event.clientX-rect.left)*canvas.width/rect.width,y=(event.clientY-rect.top)*canvas.height/rect.height;
    // Hit the nearest visible joint first. A connecting link belongs to its parent.
    const joint=hits.findLast(p=>Math.hypot(x-p.x,y-p.y)<=8);
    const target=joint??segments.findLast(({a,b})=>{
      const u=b[0]-a[0],v=b[1]-a[1],s=clamp(((x-a[0])*u+(y-a[1])*v)/(u*u+v*v||1),0,1);
      return Math.hypot(x-a[0]-u*s,y-a[1]-v*s)<=4;
    });
    if(target&&target.id!==selection)onSelect(target.id);
  }
  function pan(dx,dy){
    const camera=view.camera,{up,right}=basis(),unit=2*camera.distance*tangent/canvas.getBoundingClientRect().height;
    camera.target=plus(plus(camera.target,right,-dx*unit),up,dy*unit);
  }
  function rotate(dx,dy,orbit){
    const camera=view.camera,{width,height}=canvas.getBoundingClientRect();
    const eye=plus(camera.target,basis().back,camera.distance);
    camera.yaw-=dx*(orbit?2*Math.PI/width:.004);
    camera.pitch=clamp(camera.pitch+dy*(orbit?Math.PI/height:.004),-Math.PI/2+.01,Math.PI/2-.01);
    if(!orbit)camera.target=plus(eye,basis().back,-camera.distance);
  }
  const rightHeld=()=>[...pointers.values()].some(p=>!p.touch&&(p.buttons&2));
  function stopFlight(){keys.clear();fast=false;cancelAnimationFrame(animation);animation=0}
  function stop(){
    stopFlight();
    for(const id of pointers.keys())if(canvas.hasPointerCapture(id))canvas.releasePointerCapture(id);
    pointers.clear();
  }
  function fly(now){
    animation=0;
    if(!rightHeld()||!keys.size||!canvas.getClientRects().length||document.hidden||document.activeElement!==canvas){stopFlight();return}
    const {back,right}=basis(),camera=view.camera;
    const rate=(a,b)=>Number(keys.has('Key'+a))-Number(keys.has('Key'+b));
    const movement=plus(plus([0,rate('E','Q'),0],back,rate('S','W')),right,rate('D','A'));
    const step=clamp((now-last)/1000,0,.05)*camera.speed*(fast?4:1);
    camera.target=plus(camera.target,movement,step/(Math.hypot(...movement)||1));last=now;
    draw();animation=requestAnimationFrame(fly);
  }
  canvas.onkeydown=e=>{
    if(e.ctrlKey||e.metaKey||!points.length||editor()?.busy())return;
    if(e.code==='KeyF')frame('focus');
    else if(e.key==='Escape')stop();
    else if(rightHeld()&&(/^(Key[WASDQE]|ShiftLeft|ShiftRight)$/.test(e.code))){
      fast=e.shiftKey;
      if(e.code.startsWith('Key'))keys.add(e.code);
      if(keys.size&&!animation){last=performance.now();animation=requestAnimationFrame(fly)}
    }else if(!e.altKey&&!rightHeld()&&!pointers.size&&editor()?.writable()&&['KeyW','KeyE','KeyR'].includes(e.code)){
      editor().tool({KeyW:'translate',KeyE:'rotate',KeyR:'scale'}[e.code]);
    }else return;
    e.preventDefault();e.stopPropagation();
  };
  canvas.onkeyup=e=>{
    fast=e.shiftKey;
    if(keys.delete(e.code)){e.stopPropagation();e.preventDefault()}
    if(!keys.size)stopFlight();
  };
  canvas.onblur=stop;
  canvas.oncontextmenu=e=>{e.preventDefault();e.stopPropagation()};
  canvas.onwheel=e=>{
    if(!points.length)return;
    e.preventDefault();e.stopPropagation();
    if(editor()?.busy())return;
    const delta=e.deltaY*(e.deltaMode===1?16:e.deltaMode===2?canvas.clientHeight:1),c=view.camera;
    if(rightHeld())c.speed=clamp(c.speed*Math.exp(-delta*.0015),.05,10000);
    else c.target=plus(c.target,basis().back,clamp(delta*.0015,-2,2)*c.distance);
    draw();
  };
  canvas.onpointerdown=e=>{
    if(!points.length||e.button>2||pointers.size>=2)return;
    e.preventDefault();e.stopPropagation();canvas.focus({preventScroll:true});
    const edit=editor();
    if(edit?.busy())return;
    if(e.isPrimary&&e.button===0&&!e.altKey&&!pointers.size&&edit?.writable()){
      const origin=hits.find(p=>p.id===selection);
      if(origin){
        const [x0,y0]=offset(e,origin);
        const matched=handles.filter(h=>h.hit(x0,y0));
        // Coincident handles are ambiguous. Rotate the view to separate them.
        if(matched.length>1)return;
        if(matched.length===1){
          edit.start(canvas,e,matched[0],x0,y0,[origin.x,origin.y]);
          return;
        }
      }
    }
    canvas.setPointerCapture(e.pointerId);
    pointers.set(e.pointerId,{x:e.clientX,y:e.clientY,touch:e.pointerType==='touch',alt:e.altKey,button:e.button,buttons:e.buttons,moved:false});
    if(pointers.size===2)for(const p of pointers.values())p.moved=true;
  };
  canvas.onpointermove=e=>{
    const p=pointers.get(e.pointerId);if(!p)return;
    e.preventDefault();e.stopPropagation();
    const dx=e.clientX-p.x,dy=e.clientY-p.y;
    p.buttons=e.buttons;if(!rightHeld())stopFlight();
    if(!p.moved&&Math.hypot(dx,dy)<4)return;
    const other=[...pointers.values()].find(q=>q!==p),c=view.camera;
    if(other){
      pan(dx/2,dy/2);
      c.distance=clamp(c.distance*Math.max(1,Math.hypot(p.x-other.x,p.y-other.y))/Math.max(1,Math.hypot(e.clientX-other.x,e.clientY-other.y)),.02,100000);
    }else if(p.touch||e.altKey&&p.button===0)rotate(dx,dy,true);
    else if(p.button===1||e.buttons===3)pan(dx,dy);
    else if(e.altKey&&p.button===2)c.distance=clamp(c.distance*Math.exp(.01*dy),.02,100000);
    else if(rightHeld())rotate(dx,dy,false);
    else{
      rotate(dx,0,false);
      c.target=plus(c.target,basis().back,dy*2*c.distance*tangent/canvas.getBoundingClientRect().height);
    }
    p.moved=true;p.x=e.clientX;p.y=e.clientY;draw();
  };
  canvas.onpointercancel=canvas.onlostpointercapture=e=>{if(pointers.has(e.pointerId))stop()};
  canvas.onpointerup=e=>{
    const p=pointers.get(e.pointerId);if(!p)return;
    pointers.delete(e.pointerId);stopFlight();
    if(!p.moved&&!p.alt&&p.button===0&&Math.hypot(e.clientX-p.x,e.clientY-p.y)<4)pick(e);
  };
  return {stop,frame,set(nodes,id,mesh=null,fit=false,label=id){
    points=nodes;selection=id;caption=label;wire=mesh;
    if(!points.length)stop();
    if(fit)frame('fit');else if(!view.camera&&points.length)frame('reset');else draw();
  }};
}

// RigMotion v1 has a single bind tree and fully populated keys. Keep the
// comparison outside the document, including when a private key edit exists.
// Never turn a comparison into a write to the base or a cloned Motion.
function mountVariantAsset(field){
  field.input.hidden=true;
  const panel=document.createElement('div'),controls=document.createElement('div');
  panel.className='rig-editor';controls.className='rig-controls';
  const summary=document.createElement('p'),note=document.createElement('small');
  const undo=previousNativeDocument(field,note,false);
  panel.append(summary,controls,undo,note);field.section.append(panel);
  const editor=field.rigEditor={panel,controls,views:[],refresh(){
    editor.checkVariant?.();
    if(!field.dirty){delete editor.staleSource;delete editor.sourceVersion}
    const disabled=field.input.disabled||!field.canWrite||!!field.pending||!!field.incoming||field.base!==field.saved.version;
    undo.disabled=disabled||field.dirty||(field.saved.version<=1&&!field.saved.variantCreated);
    if(editor.text===field.input.value&&editor.version===field.saved.version&&editor.disabled===disabled)return;
    editor.text=field.input.value;editor.version=field.saved.version;editor.disabled=disabled;
    controls.replaceChildren();
    try{
      const data=editor.text?JSON.parse(editor.text):null;
      summary.textContent=(field.dirty?'개인 초안':'확정')+' · '+(data?.name?data.name+' · ':'')+field.row.id+' · 원본 '+field.saved.variantSource+
        (data?' · 변형 관절 '+Object.keys(data.boneOverrides).join(', '):' · 아직 만든 변형 없음');
      rigVariantEntry(field,editor);
    }catch{summary.textContent='변형 자료를 확인하세요.'}
  }};
  editor.refresh();
}

function rigVariantEntry(field,editor,initial,plan=null){
  const owner=session,version=field.saved.version,saved=field.saved.value;
  const asset=field.type==='variant-document';
  let base=saved,sourceLive=()=>true,sourceVersion;
  const current=()=>liveMotionField(field,owner)&&field.canWrite&&!field.input.disabled&&
    !field.pending&&!field.incoming&&field.base===version&&field.saved.version===version&&
    field.saved.value===saved&&sourceLive()&&(plan?editor.panel.isConnected:editor.text===field.input.value&&entry.isConnected);
  const entry=button('',async()=>{
    if(!current()||!homeActive||document.hidden||editor.checkVariant)return;
    if(asset){
      const id=field.saved.variantSource;
      if(!id||!catalogEntries.has(id))return;
      try{await openObject(id)}catch{status('확정 원본을 열 수 없습니다.');return}
      const rig=windows.get(id)?.fields.get('document'),v=rig?.saved.version;
      const valid=()=>liveMotionField(rig,owner)&&rig.type==='rig-document'&&!rig.pending&&!rig.incoming&&rig.saved.version===v;
      if(!valid()||!current()||editor.checkVariant)return;
      focusPanel(field.row,true);
      const request=editor.creating;
      if(request&&(request.id!==id||request.version!==v||field.saved.version!==request.slot.version||
          request.slot.id!==field.row.id||field.input.value||field.dirty))return status('원본 또는 빈 문서가 바뀌었습니다. 다시 선택하세요.');
      sourceVersion=v;base=rig.saved.value;initial=JSON.parse(base).joints[0].id;
      sourceLive=valid;
    }
    const original=JSON.parse(base);
    const chosen=original.joints.find(j=>j.id===initial);
    if(!chosen){sourceLive=()=>true;status('이 관절은 아직 확정 원본에 없습니다.');return}
    try{rigMatrices(original.joints,null,initial,chosen.bind)}
    catch(err){status(err.message);return}
    compare(chosen);
  });
  function caption(){
    if(asset){entry.textContent=field.input.value?'변형 편집':'별도 변형 만들기';return}
    const count=editor.variant?.changes.size||0;
    entry.textContent='뼈대 변형 미리보기'+(count?' · 개인 변경 '+count+'개':'');
  }
  if(plan){
    if(!current()||editor.checkVariant||plan.source!==field.row.id||plan.version!==version)
      return status('원본 또는 편집 권한을 다시 확인하세요.');
    compare(JSON.parse(saved).joints[0]);return;
  }
  entry.dataset.part=asset?'variant-edit':'rig-variant';entry.dataset.childWrite='true';
  entry.disabled=field.input.disabled||!field.canWrite||!!field.pending||!!field.incoming||field.base!==version;
  caption();editor.controls.append(entry);

  function compare(first){
    const source=JSON.parse(base),joints=source.joints,sourceById=new Map(joints.map(j=>[j.id,j]));
    const doc=asset&&field.input.value?JSON.parse(field.input.value):null;
    const prior=plan?null:editor.variant,changes=asset?new Map(Object.entries(doc?.boneOverrides??{})):structuredClone(prior?.changes??new Map());
    if(doc&&(doc.rigId!==source.id||doc.baseBoneId!==field.saved.variantSource||[...changes.keys()].some(id=>!sourceById.has(id)))){
      sourceLive=()=>true;status('원본 또는 변형된 관절을 찾을 수 없습니다. 초안을 유지합니다.');return;
    }
    const text=field.input.value,dialog=document.createElement('dialog'),controls=document.createElement('div');
    const state={controls,text,variantLive:()=>dialog.open&&current()&&text===field.input.value};
    dialog.dataset.rigVariant='';dialog.setAttribute('aria-label','뼈대 변형 미리보기');
    controls.className='rig-controls';
    const header=document.createElement('header'),title=document.createElement('strong'),hint=document.createElement('small');
    title.textContent='뼈대 변형 미리보기 · '+field.row.id+' / '+source.id;
    hint.textContent='확정 원본의 기준 자세만 사용합니다. 개인 변형은 이 화면에서만 유지되며 원본 저장·새로고침 시 사라집니다. 동작·그림·Part와 실행에는 적용되지 않습니다.';
    if(asset)hint.textContent='원본 '+field.saved.variantSource+'의 확정 기준 자세에서 시작합니다. 적용 후 이 변형 문서를 저장하세요. 원본과 동작 키는 바뀌지 않습니다.';
    const pick=document.createElement('select'),summary=document.createElement('output'),origin=document.createElement('small');
    const name=document.createElement('input');
    if(plan){
      title.textContent='새 변형 · '+plan.id;
      hint.textContent='원본 '+plan.source+'의 확정 기준 자세를 사용합니다. 저장하면 이 프로젝트에만 새 변형을 만듭니다.';
    }
    if(plan||asset&&field.saved.variantNamed){
      name.dataset.part='variant-name';name.maxLength=80;
      name.value=plan?plan.name:doc?.name??(doc?'':shortName(field.row.id));
      const label=document.createElement('label');label.append('표시 이름 ',name);header.append(label);
    }
    pick.dataset.part='variant-joint';pick.setAttribute('aria-label','변형할 관절');
    summary.dataset.part='variant-summary';origin.dataset.part='variant-original';
    const footer=document.createElement('footer');
    const reset=button('이 관절 변형 초기화',()=>{
      if(!state.variantLive()||!changes.has(selected))return;
      changes.delete(selected);render();
    });
    reset.dataset.part='variant-reset';
    const cancel=button('취소',()=>dialog.close()),keep=button(plan?'새 변형 저장':asset?'변형 초안에 적용':'개인 미리보기 유지',async()=>{
      if(!state.variantLive()||state.axisEditor?.busy()||controls.querySelector('[aria-invalid=true]'))return;
      if(asset||plan){
        if(name.isConnected&&((!doc||doc.name||name.value)&&!name.value.trim()||/[\u0000-\u001f\u007f-\u009f]/.test(name.value))){
          hint.textContent='표시 이름을 확인하세요.';name.focus();return;
        }
        const next=JSON.stringify({schemaVersion:1,baseBoneId:plan?.source??field.saved.variantSource,rigId:source.id,boneOverrides:Object.fromEntries(changes),
          ...(name.isConnected&&name.value?{name:name.value.trim()}:{})});
        if(next.length>field.input.maxLength){hint.textContent='변형 문서가 너무 큽니다.';return}
        if(plan){
          if(keep.disabled)return;
          const {name:displayName,...request}=plan;
          keep.disabled=cancel.disabled=name.disabled=pick.disabled=reset.disabled=true;
          controls.inert=true;dialog.oncancel=e=>e.preventDefault();
          try{
            const result=await call('/api/rig/variant-save',{plan:request,document:next});
            if(session!==owner||result.id!==plan.id)return;
            dialog.close();cleanup();
            visualFinder.created(result);
            status('새 변형을 저장했습니다. '+result.id);
            if(homeActive&&liveMotionField(field,owner))await openObject(result.id);
          }catch(e){
            hint.textContent=e.message;
            cancel.disabled=name.disabled=pick.disabled=false;
            controls.inert=false;dialog.oncancel=null;update();
          }
          return;
        }
        dialog.close();
        const validate=sourceLive;editor.staleSource=()=>!validate();editor.sourceVersion=sourceVersion;
        field.input.value=next;field.input.oninput();return;
      }
      editor.variant=changes.size?{owner,version,changes:structuredClone(changes),selected}:null;
      caption();dialog.close();
    });
    keep.dataset.part=plan?'variant-save':'variant-keep';cancel.dataset.part='variant-cancel';
    header.append(title,hint,pick,summary,origin);footer.append(reset,cancel,keep);
    dialog.append(header,controls,footer);
    let selected=prior?.selected??first.id;
    function update(){
      const order=joints.map(j=>j.id);
      for(const opt of pick.options){
        const j=sourceById.get(opt.value);
        opt.textContent=(changes.has(j.id)?'● ':'')+rigJointLabel(j);
      }
      const node=state.axisEditor?.frame.nodes.find(n=>n.id===selected);
      summary.textContent='변형 '+changes.size+' / '+order.length+' · '+rigJointLabel(sourceById.get(selected))+
        (node?' · 세계 좌표 '+node.xyz.map(n=>Number(n.toFixed(5))).join(', '):'');
      reset.disabled=!changes.has(selected);
      keep.disabled=!node||!!controls.querySelector('[aria-invalid=true]');
    }
    state.variantSelect=id=>{
      if(!state.variantLive()||!sourceById.has(id))return;
      selected=id;render();
    };
    pick.onchange=()=>state.variantSelect(pick.value);
    controls.addEventListener('input',update);
    controls.addEventListener('change',update);
    controls.addEventListener('keyup',update);
    function render(){
      state.cancelTransform?.();controls.replaceChildren();
      const model=joints.map(j=>({...j,bind:structuredClone(changes.get(j.id)??j.bind)}));
      const joint=model.find(j=>j.id===selected),target=joint.bind,original=sourceById.get(selected).bind;
      const angles=rigLocalDegrees(target.rotation);
      const fmt=v=>v.map(n=>Number(n.toFixed(5))).join(', ');
      origin.textContent='원본 이동 ['+fmt(original.translation)+'] · 회전 ° ['+fmt(rigLocalDegrees(original.rotation))+'] · 크기 ['+fmt(original.scale)+']';
      pick.replaceChildren(...joints.map(j=>new Option(rigJointLabel(j),j.id)));pick.value=selected;
      function record(){
        if(JSON.stringify(target)===JSON.stringify(original))changes.delete(selected);
        else changes.set(selected,structuredClone(target));
      }
      const preview=document.createElement('div');preview.className='rig-authored';
      drawAuthoredRig(preview,model,null,selected,field,state,()=>{
        if(!state.variantLive())return;
        record();render();
      });
      if(!state.axisEditor){update();return}
      for(const [key,label] of [['translation','이동'],['rotation','회전 °'],['scale','크기']]){
        const row=document.createElement('div');row.className='rig-vector';
        const heading=document.createElement('strong');heading.textContent=label;row.append(heading);
        const turn=key==='rotation',values=turn?angles:target[key];
        const [min,max]=turn?[-100000,100000]:rigAxisLimits[key];
        values.forEach((value,i)=>{
          const axis='XYZ'[i],name=turn?'rig-degrees-'+i:'rig-bind-'+key+'-'+i;
          row.append(rigCheckedNumber(field,state,{name,title:label+' '+axis,caption:axis,value,min,max,
            apply:n=>{
              if(!state.variantLive())return '원본을 다시 확인하세요.';
              const next=values.slice();next[i]=n;
              const vector=turn?rigDegreeRotation(next,target.rotation):next;
              try{rigMatrices(model,null,selected,{...target,[key]:vector})}
              catch(err){return err.message}
              values[i]=n;
              if(turn)target.rotation=vector;
              record();state.axisEditor.paint();update();
            }}));
        });
        controls.append(row);
      }
      update();
    }
    function cleanup(){
      clearInterval(watch);state.cancelTransform?.();dialog.remove();
      delete editor.checkVariant;sourceLive=()=>true;
    }
    editor.checkVariant=()=>{
      if(!dialog.open)return;
      if(state.variantLive())return;
      dialog.close();cleanup();status('원본 또는 편집 권한이 달라져 변형 미리보기를 닫았습니다.');
    };
    const watch=setInterval(editor.checkVariant,300);
    dialog.onclose=()=>{if(dialog.isConnected)cleanup()};
    document.body.append(dialog);dialog.showModal();render();pick.focus();
  }
}

// Proposals carry coordinates only. The confirmed delta is checked again
// against the old document before a private key can follow a new version.
function jointDelta(before,after){
  const a=JSON.parse(before),b=JSON.parse(after),out=[];
  if(a.actions.length!==b.actions.length)return null;
  for(const [i,left] of a.actions.entries()){
    const right=b.actions[i],x=left.jointTracksV1??{},y=right.jointTracksV1??{};
    delete left.jointTracksV1;delete right.jointTracksV1;
    for(const joint of new Set([...Object.keys(x),...Object.keys(y)])){
      const p=Object.hasOwn(x,joint)?x[joint]:null,q=Object.hasOwn(y,joint)?y[joint]:null;
      const push=frame=>out.push({action:left.id,joint,frame});
      if(!p||!q||p.frameRate!==q.frameRate){push(-1);continue}
      const frames=new Map(p.keys.map(k=>[k.frame,JSON.stringify(k)]));
      for(const k of q.keys){
        if(frames.get(k.frame)!==JSON.stringify(k))push(k.frame);
        frames.delete(k.frame);
      }
      frames.forEach((_,f)=>push(f));
    }
  }
  return JSON.stringify(a)===JSON.stringify(b)&&out.length?out:null;
}
function independentFrames(local,remote){
  if(!local||!remote)return false;
  return !local.some(a=>remote.some(b=>a.action===b.action&&a.joint===b.joint&&
    (a.frame<0||b.frame<0||a.frame===b.frame)));
}
function mergeJointDraft(field,next){
  const before=field.baseValue,mine=field.input.value;
  try{
    const patch=jointDelta(before,mine);
    if(!independentFrames(patch,jointDelta(before,next)))return null;
    const result=JSON.parse(next),draft=JSON.parse(mine);
    for(const {action,joint,frame} of patch){
      const a=result.actions.find(x=>x.id===action);
      const own=draft.actions.find(x=>x.id===action).jointTracksV1;
      const track=Object.hasOwn(own??{},joint)?own[joint]:null;
      if(frame===-1){
        if(track)(a.jointTracksV1??={})[joint]=track;
        else{delete a.jointTracksV1[joint];if(!Object.keys(a.jointTracksV1).length)delete a.jointTracksV1}
      }else{
        const lane=a.jointTracksV1[joint],key=track.keys.find(k=>k.frame===frame);
        lane.keys=lane.keys.filter(k=>k.frame!==frame);
        if(key)lane.keys.push(key);
        lane.keys.sort((a,b)=>a.frame-b.frame);
      }
    }
    if(result.actions.some(a=>new Set(Object.values(a.jointTracksV1??{}).map(t=>t.frameRate)).size>1))return null;
    const text=JSON.stringify(result);
    return text.length<=131072?text:null;
  }catch{return null}
}

// Pure local sampling. A seek, drag or key rehearsal must never send a pose
// to the host. Mirror the existing RigMotion clock including legacy curves.
function rigFramePose(model,action,frame,rate){
  const time=Math.min(frame/rate,action.duration??motionKeyEnd(action));
  let segment=0,start=0;
  while(segment<action.deltas.length-1&&time>start+action.deltas[segment].duration)
    start+=action.deltas[segment++].duration;
  const d=action.deltas[segment],f=Math.min(1,(time-start)/d.duration);
  const [x1,y1,x2,y2]=d.easing;
  const bez=(t,a,b)=>3*(1-t)**2*t*a+3*(1-t)*t*t*b+t*t*t;
  let lo=0,hi=1;
  for(let i=0;i<48;i++){
    const m=(lo+hi)/2;
    if(bez(m,x1,x2)<f)lo=m;else hi=m;
  }
  const weight=f===0||f===1?f:bez((lo+hi)/2,y1,y2);
  const mix=(a,b,t)=>a.map((x,i)=>x+(b[i]-x)*t);
  function slerp(a,b,t){
    const dot=a.reduce((s,v,i)=>s+v*b[i],0),sign=dot<0?-1:1;
    const theta=Math.acos(Math.min(1,Math.abs(dot))),k=Math.sin(theta);
    const c=n=>Math.abs(dot)>1-1e-6?n:Math.sin(n*theta)/k;
    const q=a.map((v,i)=>v*c(1-t)+sign*b[i]*c(t)),len=Math.hypot(...q);
    return q.map(n=>n/len);
  }
  const transforms=Object.create(null);
  for(const j of model.joints){
    const track=Object.hasOwn(action.jointTracksV1??{},j.id)?action.jointTracksV1[j.id]:null;
    if(track&&!track.keys.length){transforms[j.id]=structuredClone(j.bind);continue}
    let a,b,t,rotation;
    if(track){
      const list=track.keys;
      a=list.findLast(k=>k.frame<=frame)??list[0];b=list.find(k=>k.frame>=frame)??list.at(-1);
      t=a===b?0:(frame-a.frame)/(b.frame-a.frame);
      const angles=a.degrees.map((v,i)=>v+t*(((b.degrees[i]-v+180)%360+360)%360-180));
      rotation=rigDegreeRotation(angles,[0,0,0,1]);
    }else{
      a=action.keyPoses[segment].transforms[j.id];b=action.keyPoses[segment+1].transforms[j.id];
      t=weight;rotation=slerp(a.rotation,b.rotation,t);
    }
    transforms[j.id]={translation:mix(a.translation,b.translation,t),scale:mix(a.scale,b.scale,t),rotation};
  }
  return {transforms,segment,time,frame};
}
// Reuse the admitted Motion selection. A rigid layer already includes its
// authored layer transform. Skin influences carry inverse-bind coordinates
// from the same checked reader as Assemble, never a second GLB decoder.
function privateMesh(sample,world){
  const mesh=sample.motionAttachment;
  const vertices=mesh.vertices.map(()=>[0,0,0]);
  const sum=new Float64Array(vertices.length);
  const add=(index,m,w,x,y,z)=>{
    const v=vertices[index],point=m.transformPoint(new DOMPoint(x,y,z));
    sum[index]+=w;
    v[0]+=w*point.x;v[1]+=w*point.y;v[2]+=w*point.z;
  };
  if(mesh.attachmentJoint){
    // The reader has already restored bind pose and applied model TRS.
    // Only the selected parent's world changes with this private draft.
    const joint=sample.pose.joints.find(j=>j.id===mesh.attachmentJoint);
    const m=world(joint.id).multiply(new DOMMatrixReadOnly(joint.worldMatrix).inverse());
    mesh.vertices.forEach((v,i)=>add(i,m,1,...v));
  }else if(mesh.influences){
    const placement=mesh.modelMatrix&&new DOMMatrixReadOnly(mesh.modelMatrix),palette=new Map();
    for(const {index,bone,w,x,y,z} of mesh.localInfluences){
      if(!palette.has(bone))palette.set(bone,placement?placement.multiply(world(bone)):world(bone));
      add(index,palette.get(bone),w,x,y,z);
    }
    for(let i=0;i<vertices.length;i++)for(let k=0;k<3;k++)vertices[i][k]/=sum[i];
  }else{
    for(const group of mesh.groups??[{joint:mesh.joint,start:0,count:mesh.vertices.length}]){
      const joint=sample.pose.joints.find(j=>j.id===group.joint);
      const m=world(group.joint).multiply(new DOMMatrixReadOnly(joint.worldMatrix).inverse());
      for(let i=group.start;i<group.start+group.count;i++)add(i,m,1,...mesh.vertices[i]);
    }
  }
  if(vertices.some((v,i)=>Math.abs(sum[i]-1)>1e-6||v.some(n=>!Number.isFinite(n)||Math.abs(n)>1e7)))
    throw Error('메시 연결과 변환 범위를 확인하세요.');
  return {...mesh,vertices};
}
function frameArt(host,field,state,action){
  const picture={image:new Image()},crop=document.createElement('canvas'),owner=session;
  const status=document.createElement('output'),note=document.createElement('small');
  status.dataset.part='joint-sample';note.dataset.part='joint-image-note';
  crop.hidden=picture.image.hidden=true;crop.dataset.part='joint-crop';picture.image.dataset.part='joint-image';
  for(const el of [picture.image,crop])el.style.cssText='max-width:100%;max-height:120px;object-fit:contain';
  host.append(status,note,picture.image,crop);
  let pending,stamp;
  function close(){
    pending?.abort();pending=null;stamp=null;clearRigPicture(picture);crop.hidden=true;
    crop.width=0;picture.image.hidden=true;note.textContent='';
  }
  state.clearFrameArt=close;
  function show(row,key){
    const ref=pictureRef(row?.picture),next=JSON.stringify([ref,key,row?.region]);
    if(stamp===next)return;
    close();stamp=next;
    if(!ref)return;
    const request=pending=new AbortController();
    const current=()=>request===pending&&host.isConnected&&liveMotionField(field,owner)&&!field.row.collapsed;
    showRigPicture(picture,ref,current,'/api/rig/picture-read',request.signal).then(async()=>{
      if(!current()||!picture.imageUrl)return;
      if(row.region){
        picture.image.hidden=true;await picture.image.decode();if(!current())return;
        const [x,y,w,h]=row.region;
        crop.width=w;crop.height=h;crop.getContext('2d').drawImage(picture.image,x,y,w,h,0,0,w,h);crop.hidden=false;
      }
      note.textContent='확정 그림 · '+key;
    }).catch(()=>{if(current()){close();note.textContent='그림을 다시 확인하세요.'}});
  }
  return (pose,world)=>{
    const source=state.navigator?.frameSource(action.id);
    let mesh=null,error='';
    if(source?.layer){
      try{mesh=privateMesh(source.sample,world)}
      catch{error=' · 메시 연결 확인 필요'}
    }
    let index=pose.segment;
    if(pose.time>=action.deltas.slice(0,index+1).reduce((s,d)=>s+d.duration,0))index++;
    const key=action.keyPoses[index].id;
    const s=source?.sample;
    if(field.saved.pictureAssets)
      show(s?.localPictures?.find(x=>x.keyPose===key)??(s?.keyPose===key||s?.picture?.mode==='still'?s.picture:null),key);
    status.textContent='개인 미리보기 · '+(field.dirty?'미저장 초안':'저장된 값')+' · '+pose.frame+'프레임'+
      (mesh?' · '+(source.sample.motionMesh.all?'전체 레이어':source.sample.motionMesh.layer):'')+error;
    return {mesh,draw:source?.draw,layers:s?.layers,warn(){status.textContent='개인 미리보기 · 메시 그리기 한도 초과 · 뼈대 표시'}};
  };
}
function jointTimeline(field,state,model,action,bone,mutate){
  if(!field.saved.jointTracks)return;
  const owner=session,version=field.saved.version,original=state.text;
  const panel=document.createElement('details'),title=document.createElement('summary');
  panel.style.cssText='padding:6px;border:1px solid #557991;border-radius:6px;min-width:0;max-width:100%;overflow-wrap:anywhere';
  const lane=Object.hasOwn(action.jointTracksV1??{},bone.id)?action.jointTracksV1[bone.id]:null;
  const id=JSON.stringify([action.id,bone.id]);
  const pos=state.jointCursor??=new Map();
  title.textContent='관절별 시간축 · '+rigJointLabel(bone)+(lane?' · '+lane.keys.length+'키':' · 전체 자세 사용');
  title.dataset.part='joint-open';panel.append(title);state.controls.append(panel);panel.open=state.showFrames??!!lane;
  state.frameEditing=panel.open;
  panel.ontoggle=()=>{
    if(!panel.isConnected||state.frameEditing===panel.open)return;
    state.showFrames=panel.open;state.text=null;refreshRigEditor(field);
    state.controls.querySelector('[data-part=joint-open]')?.focus({preventScroll:true});
  };
  if(!panel.open)return;
  const view=document.createElement('div');panel.append(view);
  const active=()=>panel.isConnected&&field.canWrite&&liveMotionField(field,owner)&&!field.input.disabled&&
    !field.incoming&&!field.pending&&field.base===version&&field.saved.version===version&&
    field.input.value===original&&state.selection.action===action.id&&state.selection.joint===bone.id;
  const seconds=action.duration??motionKeyEnd(action);
  const existing=Object.values(action.jointTracksV1??{});
  const persist=field.saved.actionPlayback;
  let rate=action.frameRate??existing[0]?.frameRate??30;
  function redraw(){
    const length=Math.max(1,Math.round(seconds*rate)),frame=Math.min(length,pos.get(id)??0);
    const keys=lane?.keys??[],key=keys.find(k=>k.frame===frame);
    view.replaceChildren();view.style.cssText='display:grid;gap:6px;min-width:0';
    const row=()=>{const box=document.createElement('div');box.style.cssText='display:flex;align-items:center;gap:5px;flex-wrap:wrap;min-width:0';view.append(box);return box};
    const msg=document.createElement('small');msg.setAttribute('role','status');msg.dataset.jointStatus='';
    const nav=row();
    state.clearFrameArt?.();state.axisEditor=null;
    const preview=(n,clip=action)=>state.axisEditor?.rehearse(rigFramePose(model,clip,n,rate));
    const wire=(el,name,enabled=true)=>{
      el.dataset.part='joint-'+name;el.dataset.childWrite='true';el.dataset.fixed=String(!enabled);
      el.disabled=!enabled||!active();return el;
    };
    const cmd=(box,label,name,fn,enabled=true)=>{
      const b=wire(button(label,()=>{if(active()&&enabled&&b.isConnected)fn()}),name,enabled);box.append(b);return b;
    };
    const number=(box,label,name,value,min,max,fn,integer=true,enabled=true)=>{
      const l=document.createElement('label'),n=wire(document.createElement('input'),name,enabled);
      l.append(label+' ',n);box.append(l);n.type='number';n.style.width='6em';n.step=integer?'1':'any';n.min=min;n.max=max;n.defaultValue=value;
      n.onchange=()=>{
        if(!n.isConnected||!active()||!enabled)return;
        if(!n.value||!n.validity.valid){n.value=value;msg.textContent='허용 범위 '+min+' ~ '+max;return}
        fn(n.valueAsNumber);
      };
    };
    const select=n=>{pos.set(id,n);redraw()};
    const apply=(next,where=frame,retime=false,options={})=>{
      if(!active())return;
      const before=action.jointTracksV1,tracks={...before},prior={...action};
      Object.assign(action,options);
      if(retime){
        for(const [joint,old] of Object.entries(tracks))tracks[joint]={...old,frameRate:rate};
      }else if(next)tracks[bone.id]=next;else delete tracks[bone.id];
      if(Object.keys(tracks).length)action.jointTracksV1=tracks;else delete action.jointTracksV1;
      if(JSON.stringify(model).length>131072){
        for(const key of Object.keys(options))delete action[key];
        Object.assign(action,prior);
        if(!before)delete action.jointTracksV1;
        rate=action.frameRate??existing[0]?.frameRate??30;
        msg.textContent='문서 허용 크기를 초과합니다.';return;
      }
      state.showFrames=true;pos.set(id,where);mutate();
    };
    number(nav,'동작 fps','rate',rate,1,240,n=>{
      const end=Math.max(seconds,...existing.map(t=>(t.keys.at(-1)?.frame??0)/n));
      if(end>600||end*n>36000||seconds<.01||(!persist&&end>seconds)){msg.textContent='마지막 키와 길이를 확인하세요.';return}
      rate=n;if(existing.length||persist)apply(null,frame,true,persist?{frameRate:n,...(end>seconds?{duration:end}:{})}:{});else redraw();
    });
    if(seconds<.01||seconds>600||seconds*rate>36000){
      msg.textContent='길이 0.01~600초, 최대 36000프레임까지 지원합니다.';view.append(msg);return;
    }
    number(nav,'프레임','frame',frame,0,length,select);
    nav.append('/ '+length+' · '+Number((frame/rate).toFixed(5))+'초');
    const line=document.createElement('input');line.type='range';line.min=0;line.max=length;line.value=frame;
    line.ariaLabel='관절 프레임';line.style.cssText='width:100%;min-width:0';wire(line,'cursor');
    line.oninput=()=>{if(active()&&line.isConnected)preview(line.valueAsNumber)};
    line.onchange=()=>{if(active()&&line.isConnected){select(line.valueAsNumber);view.querySelector('[data-part=joint-cursor]')?.focus({preventScroll:true})}};
    view.append(line);
    const playback=row(),loop=document.createElement('input');
    const step=(by,name,label)=>cmd(playback,label,name,()=>{
      select(frame+by);
      view.querySelector('[data-part=joint-'+name+']')?.focus({preventScroll:true});
    },frame+by>=0&&frame+by<=length);
    step(-1,'previous','이전 프레임');
    step(1,'next','다음 프레임');
    const looping=document.createElement('label');
    loop.checked=persist?(action.loop??true):!!state.frameLoop;loop.type='checkbox';
    loop.onchange=()=>{
      if(!active()||!loop.isConnected||state.stopFrames)return;
      if(persist)apply(null,frame,true,{loop:loop.checked});else state.frameLoop=loop.checked;
    };
    looping.append(loop,persist?' 동작 반복 · 저장':' 반복');playback.append(looping);
    wire(loop,'loop');
    const play=cmd(playback,'개인 자세 재생','play',()=>{
      if(state.stopFrames){state.stopFrames(true);return}
      if(state.cancelKeyMove||state.axisEditor?.busy()||document.hidden||!homeActive)return;
      const listeners=new AbortController(),options={signal:listeners.signal,capture:true};
      let request,last=performance.now(),cursor=frame>=length?0:frame,shown=-1;
      const editing=[...view.children].filter(c=>c!==playback).concat(persist?[looping]:[],
        Array.from(playback.querySelectorAll('button:not([data-part=joint-play])')));
      for(const c of editing)c.inert=true;
      play.textContent='일시정지';play.setAttribute('aria-pressed','true');
      play.focus({preventScroll:true});
      const finish=state.stopFrames=(keep=false,dispose=false)=>{
        if(listeners.signal.aborted)return;
        listeners.abort();cancelAnimationFrame(request);state.stopFrames=null;
        for(const c of editing)c.inert=false;
        play.textContent='개인 자세 재생';play.setAttribute('aria-pressed','false');
        if(dispose||!play.isConnected||!active())return;
        const focused=playback.contains(document.activeElement);
        select(keep&&shown>=0?shown:frame);
        if(focused)view.querySelector('[data-part=joint-play]')?.focus({preventScroll:true});
      };
      function tick(now){
        if(!active()||!homeActive||document.hidden||!panel.open||!view.getClientRects().length){finish(true);return}
        cursor+=Math.max(0,now-last)*rate/1000;last=now;
        if(cursor>=length&&loop.checked)cursor%=length;
        const n=Math.min(length,Math.floor(cursor));
        if(n!==shown){
          shown=n;line.value=n;
          view.querySelector('[data-part=joint-frame]').value=n;
          preview(n);
        }
        if(n===length){finish(true);return}
        request=requestAnimationFrame(tick);
      }
      window.addEventListener('keydown',e=>{
        if(e.key==='Escape'){e.preventDefault();e.stopImmediatePropagation();finish(false)}
      },options);
      document.addEventListener('visibilitychange',()=>{if(document.hidden)finish(true)},options);
      tick(last);
    });
    play.setAttribute('aria-pressed','false');
    const strip=document.createElement('div');
    strip.style.cssText='display:grid;gap:3px;max-height:164px;overflow:auto;overscroll-behavior:contain;padding:3px';
    strip.ariaLabel='관절별 키';view.append(strip);
    for(const j of model.joints){
      const target=Object.hasOwn(action.jointTracksV1??{},j.id)?action.jointTracksV1[j.id]:null;
      const line=document.createElement('div'),axis=document.createElement('div');
      line.style.cssText='display:grid;grid-template-columns: 9em minmax(8em, 1fr);gap:8px;align-items:center';
      axis.style.cssText='position:relative;background:#203440;border-radius:4px;height:26px;margin:0 11px';
      const go=n=>{
        if(j===bone){select(n);return}
        pos.set(JSON.stringify([action.id,j.id]),n);
        state.showFrames=true;state.selection.joint=j.id;state.text=null;refreshRigEditor(field);
      };
      const label=rigJointLabel(j);
      const name=cmd(line,label,'row-'+j.id,()=>go(Math.min(Math.round(frame*(target?.frameRate??rate)/rate),
        Math.round(seconds*(target?.frameRate??rate)))));
      name.style.cssText='position:sticky;left:0;z-index:2;background:#2b2b2b;overflow:hidden;text-overflow:ellipsis;white-space:nowrap';
      name.title=label;name.setAttribute('aria-pressed',String(j===bone));
      if(j===bone)name.style.borderColor='#43d7b8';
      line.append(axis);strip.append(line);
      if(!target){axis.append(' 전체 자세');continue}
      const end=Math.max(1,Math.round(seconds*target.frameRate));
      line.style.minWidth="0";
      if(!target.keys.length)axis.append(' 기준 자세');
      for(const k of target.keys){
        const b=cmd(axis,'◆',j===bone?'at-'+k.frame:'go-'+j.id+'-'+k.frame,()=>go(k.frame));
        b.title=label+' · '+k.frame+' 프레임';b.ariaLabel=b.title;
        b.style.cssText='position:absolute;top:1px;padding:0;width:21px;height:24px;transform:translateX(-50%);left:'+100*k.frame/end+'%';
        b.setAttribute('aria-pressed',String(k===key));
        if(k===key)b.style.outline='2px solid #43d7b8';
        b.onfocus=()=>b.style.zIndex=1;b.onblur=()=>b.style.zIndex='';
        b.style.touchAction='none';
        if(j===bone)b.onpointerdown=e=>{
          if(!active()||!e.isPrimary||e.button!==0||state.axisEditor?.busy())return;
          const controller=new AbortController(),options={capture:true,signal:controller.signal};
          const width=axis.getBoundingClientRect().width;
          if(!width)return;
          const pointer=e.pointerId;
          let moved=false,drop=k.frame;
          b.setPointerCapture(pointer);
          const finish=commit=>{
            if(controller.signal.aborted)return;
            controller.abort();state.cancelKeyMove=null;
            if(b.hasPointerCapture(pointer))b.releasePointerCapture(pointer);
            b.style.left=100*k.frame/end+'%';b.style.opacity='';
            if(!moved||!b.isConnected)return;
            // Suppress only the click synthesized by this drag.
            b.addEventListener('click',ev=>ev.stopImmediatePropagation(),{capture:true,once:true});
            b.onclick=null;
            if(commit&&active()&&drop!==k.frame&&!keys.some(other=>other.frame===drop)){
              apply(change(keys.map(item=>item===k?{...k,frame:drop}:item)),drop);
              state.controls.querySelector('[data-part=joint-at-'+drop+']')?.focus({preventScroll:true});
            }else{
              const collision=commit&&drop!==k.frame;
              redraw();
              if(collision)view.querySelector('[role=status][data-joint-status]').textContent='이미 키가 있는 위치입니다.';
              view.querySelector('[data-part=joint-at-'+k.frame+']')?.focus({preventScroll:true});
            }
          };
          const update=ev=>{
            if(ev.pointerId!==pointer)return;
            if(!active()){finish(false);return}
            if(!moved&&Math.abs(ev.clientX-e.clientX)<3)return;
            moved=true;
            drop=Math.max(0,Math.min(end,k.frame+Math.round(end*(ev.clientX-e.clientX)/width)));
            b.style.left=100*drop/end+'%';
            const clash=keys.some(item=>item!==k&&item.frame===drop);
            b.style.opacity=clash?'.4':'1';
            msg.textContent=clash?'이미 키가 있는 위치입니다.':k.frame+' → '+drop+' · Esc 취소';
            if(!clash){
              const next=change(keys.map(item=>item===k?{...k,frame:drop}:item));
              preview(drop,{...action,jointTracksV1:{...action.jointTracksV1,[bone.id]:next}});
            }
          };
          const cancel=state.cancelKeyMove=()=>finish(false);
          b.addEventListener('pointermove',update,options);
          b.addEventListener('pointerup',ev=>{if(ev.pointerId===pointer){update(ev);finish(true)}},options);
          for(const type of ['pointercancel','lostpointercapture'])b.addEventListener(type,cancel,options);
          window.addEventListener('keydown',ev=>{if(ev.key==='Escape'){ev.preventDefault();ev.stopImmediatePropagation();cancel()}},options);
          window.addEventListener('blur',cancel,{signal:controller.signal});
          document.addEventListener('visibilitychange',cancel,options);
        };
      }
    }
    const jumps=row();
    for(const k of keys)cmd(jumps,String(k.frame),'jump-'+k.frame,()=>select(k.frame));
    jumps.style.maxHeight='70px';jumps.style.overflow='auto';
    const help=document.createElement('small');
    help.textContent=lane?'변환을 수정하면 현재 프레임에 키 추가 · 빈 트랙은 기준 자세 · 개인 자세 재생은 현재 초안, 동작 트랙 재생은 확정본':'첫 키는 기준 자세에서 시작합니다. 이 관절의 전체 자세 키를 보존하고 독립 트랙을 우선 재생합니다.';
    view.append(help);
    const a=keys.findLast(k=>k.frame<=frame)??keys[0],b=keys.find(k=>k.frame>=frame)??keys.at(-1);
    const sample={frame};
    for(const part of ['translation','degrees','scale']){
      if(!a){sample[part]=part==='degrees'?rigLocalDegrees(bone.bind.rotation):bone.bind[part].slice();continue}
      const t=a===b?0:(frame-a.frame)/(b.frame-a.frame);
      sample[part]=a[part].map((v,i)=>{const d=b[part][i]-v;return v+t*(part==='degrees'?((d+180)%360+360)%360-180:d)});
    }
    const change=list=>({...lane,frameRate:rate,keys:list.sort((a,b)=>a.frame-b.frame)});
    const ops=row();
    if(!key)cmd(ops,'키 삽입','add',()=>apply(change([...keys,sample])));
    else{
      number(ops,'이동할 프레임','move',frame,0,length,n=>{
        if(keys.some(k=>k.frame===n)){msg.textContent='이미 키가 있는 위치입니다.';return}
        apply(change(keys.map(k=>k===key?{...key,frame:n}:k)),n);
      });
      cmd(ops,'키 삭제','remove',()=>apply(change(keys.filter(k=>k!==key))));
    }
    if(lane&&!keys.length)cmd(ops,'전체 자세로 복귀','restore',()=>apply(null));
    if(lane)for(const [part,label] of [['translation','이동'],['degrees','회전 °'],['scale','크기']]){
      const box=row();box.append(label);
      const [min,max]=part==='degrees'?[-100000,100000]:rigAxisLimits[part];
      (key??sample)[part].forEach((v,i)=>number(box,'XYZ'[i],part+'-'+i,key?v:+v.toFixed(5),min,max,n=>{
        const vector=(key??sample)[part].slice();vector[i]=n;
        apply(change(key?keys.map(k=>k===key?{...k,[part]:vector}:k):[...keys,{...sample,[part]:vector}]));
      },false));
    }
    view.append(msg);
    const box=document.createElement('div'),surface=document.createElement('div');
    surface.className='rig-authored';view.append(box);
    const pose=rigFramePose(model,action,frame,rate),target=pose.transforms[bone.id];
    const previous=target.rotation;
    const render=frameArt(box,field,state,action);
    drawAuthoredRig(surface,model.joints,pose,bone.id,field,state,()=>{
      const {translation,rotation,scale}=target;
      const degrees=lane&&rotation.every((v,i)=>v===previous[i])?sample.degrees:rigLocalDegrees(rotation);
      if(!degrees||!active())return;
      const updated={frame,translation,scale,degrees};
      apply(change(key?keys.map(k=>k===key?updated:k):[...keys,updated]));
    },{box:view,render});
    view.append(playback);
  }
  redraw();
}
