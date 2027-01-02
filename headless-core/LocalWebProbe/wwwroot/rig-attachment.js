// Presentation only. The native Attach contract has already applied the
// sampled world transform. The same world triangles supply both outputs.
function camera(points,width,height){
  const xs=points.map(p=>p.x),ys=points.map(p=>p.y);
  const x=Math.min(...xs),y=Math.min(...ys),w=Math.max(...xs)-x,h=Math.max(...ys)-y;
  const scale=Math.min((width-42)/Math.max(.5,w),(height-42)/Math.max(.5,h));
  return p=>[width/2+(p.x-x-w/2)*scale,height/2-(p.y-y-h/2)*scale];
}
function projectPoint([x,y,z],plane){
  return {x:plane==='side'?z:x,y:plane==='top'?z:y,depth:plane==='side'?x:plane==='top'?y:z};
}
function frame(result,fit,width,height,project=p=>projectPoint(p,result.projected.plane)){
  const {vertices,triangles}=result.attachment;
  const points=vertices.map(project);
  fit??=camera([...points,...result.projected.joints],width,height);
  const screen=points.map(p=>[...fit(p),p.depth]);
  const art=document.createElement('canvas');art.width=width;art.height=height;
  const ctx=art.getContext('2d'),image=ctx.createImageData(width,height),zBuffer=new Float64Array(width*height).fill(-Infinity);
  let budget=4000000,pixels=0,clipped=false;
  const colors=new Map();
  for(const group of result.attachment.groups??[])if(group.color){
    const rgb=group.color.slice(0,3).map(n=>255*(n<=.0031308?12.92*n:1.055*n**(1/2.4)-.055));
    for(let face=group.first;face<group.first+group.faces;face++)colors.set(face,rgb);
  }
  for(const [face,[i,j,k]] of triangles.entries()){
    const rgb=colors.get(face)??[184,221,255];
    const [ax,ay,az]=screen[i],[bx,by,bz]=screen[j],[cx,cy,cz]=screen[k];
    const area=(bx-ax)*(cy-ay)-(by-ay)*(cx-ax);
    if(Math.abs(area)<1e-8)continue;
    const x0=Math.floor(Math.min(ax,bx,cx)),x1=Math.ceil(Math.max(ax,bx,cx));
    const y0=Math.floor(Math.min(ay,by,cy)),y1=Math.ceil(Math.max(ay,by,cy));
    if(x0<0||x1>width||y0<0||y1>height)clipped=true;
    const a=points[i],b=points[j],c=points[k];
    const nx=(b.y-a.y)*(c.depth-a.depth)-(b.depth-a.depth)*(c.y-a.y);
    const ny=(b.depth-a.depth)*(c.x-a.x)-(b.x-a.x)*(c.depth-a.depth);
    const nz=(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
    const shade=.4+.6*Math.abs((-.32*nx+.44*ny+.83*nz)/Math.hypot(nx,ny,nz));
    for(let y=Math.max(0,y0);y<Math.min(height,y1);y++)for(let x=Math.max(0,x0);x<Math.min(width,x1);x++){
      if(--budget<0)throw Error('겹치는 삼각형이 미리보기 한도를 넘습니다.');
      const dx=x+.5-ax,dy=y+.5-ay;
      const u=(dx*(cy-ay)-dy*(cx-ax))/area,v=((bx-ax)*dy-(by-ay)*dx)/area;
      if(u<0||v<0||u+v>1)continue;
      const index=y*width+x,z=az+u*(bz-az)+v*(cz-az);
      if(z<=zBuffer[index])continue;
      zBuffer[index]=z;pixels++;
      image.data.set([rgb[0]*shade,rgb[1]*shade,rgb[2]*shade,255],4*index);
    }
  }
  ctx.putImageData(image,0,0);
  return {art,fit,screen,clipped,visible:!!pixels};
}
// Use the same camera for the confirmed joint positions and the layer.
// This surface has no export controls or editable attachment state.
export function drawMotionLayer(canvas,result,fit=null){
  const output=frame({...result,attachment:result.motionAttachment},fit,canvas.width,canvas.height);
  const ctx=canvas.getContext('2d');
  ctx.fillStyle='#14232d';ctx.fillRect(0,0,canvas.width,canvas.height);
  ctx.drawImage(output.art,0,0);
  return output.fit;
}
export function obj(mesh){
  return mesh.vertices.map(p=>'v '+p.join(' ')+'\n').join('')+
    mesh.triangles.map(t=>'f '+t.map(n=>n+1).join(' ')+'\n').join('');
}
// An OBJ display name can occur more than once in the same project.
export function meshLabel(list,m){
  const ordinal=list.some(other=>other.id!==m.id&&other.name===m.name)?' · '+(list.indexOf(m)+1):'';
  return m.name+ordinal+(m.folder?' · '+m.folder:'');
}
export function jointLabel(list,id){
  const name=list?.jointLabels?.find(j=>j.id===id)?.name;
  return name&&name!==id?name+' · '+id:id;
}
// A label is searchable, never an attachment key. A filtered-out choice
// becomes empty, even if there is only one remaining match.
function jointSearch(select,changed,native=false){
  const input=document.createElement('input');
  input.type='search';input.placeholder='관절 이름 또는 ID';input.ariaLabel='연결 관절 검색';
  input.dataset.part=select.dataset.part+'-search';
  select.before(input);
  let list;
  function filter(){
    const key=input.value.trim().normalize().toLowerCase(),prior=select.value;
    const ids=list?.joints.filter(id=>jointLabel(list,id).normalize().toLowerCase().includes(key))??[];
    select.replaceChildren(...(native?[new Option('모델의 뼈대 사용','')]:[new Option(ids.length?'선택':'검색 결과 없음','')]),
      ...ids.map(id=>new Option(jointLabel(list,id),id)));
    if(native&&prior&&!ids.includes(prior)&&list?.joints.includes(prior))
      select.add(new Option(jointLabel(list,prior),prior));
    select.value=native||ids.includes(prior)?prior:'';
  }
  input.oninput=()=>{filter();changed()};
  return data=>{list=data;input.value='';filter()};
}
// Mesh coordinates relative to the joint. These controls never edit a
// Rig pose, the managed file or another layer that uses the same file.
function meshTransform(group,prefix,caption,changed){
  const box=document.createElement('fieldset'),legend=document.createElement('legend'),fields=[];
  box.hidden=true;box.dataset.part=prefix+'-transform';
  legend.textContent=caption;box.append(legend);group.append(box);
  for(const [name,title] of [['position','위치'],['rotation','회전 (°)'],['scale','크기']]){
    const row=document.createElement('div');row.append(title+' ');
    for(const axis of ['x','y','z']){
      const input=document.createElement('input'),label=document.createElement('label');
      input.type='number';input.step='0.1';input.min=name==='scale'?'.0001':'-100000';input.max='100000';
      input.style.width='6em';input.dataset.part=prefix+'-'+name+'-'+axis;
      input.ariaLabel=title+' '+axis.toUpperCase();input.oninput=changed;
      label.append(axis.toUpperCase()+' ',input);row.append(label);
      fields.push({input,name,axis,base:name==='scale'?1:0});
    }
    box.append(row);
  }
  function show(enabled,value){
    box.hidden=!enabled;
    for(const {input,name,axis,base} of fields){
      input.value=String(value?.[name]?.[axis]??base);input.removeAttribute('aria-invalid');
    }
  }
  const reset=document.createElement('button');reset.type='button';reset.textContent='변환 초기화';
  reset.dataset.part=prefix+'-identity';reset.onclick=()=>{show(true);changed()};box.append(reset);
  function read(){
    if(box.hidden)return;
    let offset=false;
    const value={position:{},rotation:{},scale:{}};
    for(const {input,name,axis,base} of fields){
      const n=input.valueAsNumber;
      if(!Number.isFinite(n)||n<Number(input.min)||n>Number(input.max)){
        input.setAttribute('aria-invalid','true');throw Error(input.ariaLabel+' 범위를 확인하세요.');
      }
      input.removeAttribute('aria-invalid');
      value[name][axis]=n;if(n!==base)offset=true;
    }
    if(offset)return value;
  }
  function matches(value){
    return fields.every(({input,name,axis,base})=>input.valueAsNumber===(value?.[name]?.[axis]??base));
  }
  return {show,read,matches,disabled(value){box.disabled=value}};
}
// Attach preserves one vertex per OBJ v and one triangle per accepted f.
// The selected joint belongs to RigMotion, never to the OBJ.
export function meshSummary({vertices,triangles,influences}){
  if(influences)return '모델 스킨 · 정점 '+vertices.length+' · 삼각형 '+triangles.length+' · 관절별 웨이트 적용';
  return '정점 '+vertices.length+' · 삼각형 '+triangles.length+' · OBJ 내장 뼈대 정보 없음';
}
function meshOptions(list){
  return list.map(m=>new Option(meshLabel(list,m),m.id));
}
export function attachControls(v,api){
  const box=document.createElement('details'),title=document.createElement('summary'),hint=document.createElement('small');
  title.textContent='선택형 Mesh · 관절에 부착';
  box.append(title);v.view.append(box);
  function action(name,text,onclick){
    const b=document.createElement('button');b.type='button';b.textContent=text;b.dataset.part='mesh-'+name;b.onclick=onclick;box.append(b);return b;
  }
  function select(name,text){
    const s=document.createElement('select'),l=document.createElement('label');
    s.dataset.part='mesh-'+name;l.append(text+' ',s);box.append(l);return s;
  }
  let choices=null,fit=null,output=null,loading=0,automatic=false;
  const load=action('load','확정 OBJ 목록',async()=>{
    const expected=++loading;
    v.stop();choices=null;fit=null;asset.replaceChildren();search(null);
    try{
      const data=await api.choices();
      if(expected!==loading||!api.current())return;
      choices=data;
      asset.replaceChildren(new Option('연결 안 함',''),...meshOptions(data.meshes));
      search(data);offset.show(data.layerTransforms);
      hint.textContent='관절 로컬 좌표 · 정점과 삼각형만 · '+data.meshes.length+'개';
    }catch(error){if(expected===loading)hint.textContent=error.message}
  });
  const asset=select('asset','OBJ'),joint=select('joint','관절'),mode=select('mode','보기');
  for(const [id,text] of [['both','Mesh + 골격'],['mesh','Mesh'],['wire','와이어프레임'],['bone','골격']])mode.add(new Option(text,id));
  function reset(){v.stop();fit=null;hint.textContent='관절과 OBJ를 선택하고 확정 미리보기를 누르세요.'}
  const search=jointSearch(joint,reset);
  const bind=api.bindPose(joint,()=>choices);
  const offset=meshTransform(box,'mesh','메시 로컬 변환 · 이 보기에서만',reset);
  asset.onchange=()=>{offset.show(choices?.layerTransforms);reset()};
  joint.onchange=reset;
  mode.onchange=()=>{if(output)draw()};
  function reframe(command){
    if(!output||output.result!==v.value||!api.current())return;
    const next=command==='focus'?api.focus(output.result):null;
    if(command==='focus'&&!next)return;
    const previous=fit,prior=output,wasAuto=automatic;
    try{
      automatic=command==='reset';fit=next;accept(prior.result);
      v.canvas.focus({preventScroll:true});
    }catch(error){automatic=wasAuto;fit=previous;output=prior;sync();hint.textContent=error.message}
  }
  v.canvas.tabIndex=0;
  v.canvas.onkeydown=e=>{
    if(!output||e.code!=='KeyF'||e.altKey||e.ctrlKey||e.metaKey)return;
    e.preventDefault();e.stopPropagation();reframe('focus');
  };
  const focus=action('focus','선택 맞춤 F',()=>reframe('focus'));
  const full=action('fit','현재 포즈 맞춤',()=>reframe('fit'));
  const resetView=action('reset','위치 초기화',()=>reframe('reset'));
  function stage(ext){
    if(!output||v.playing||v.busy||!api.current()||output.result!==v.value)return;
    const {result,art}=output;
    const blob=ext==='obj'?new Blob([obj(result.attachment)],{type:'model/obj'}):art;
    const name='pose-r'+result.revision+'-'+result.projected.plane+'-'+Math.round(1000*result.pose.time)+'.'+ext;
    const send=file=>{
      if(file&&output?.result===result&&api.current()&&!v.playing&&!v.busy)
        window.parent.postMessage({kind:'home-pose-asset',id:api.id,file:new File([file],name,{type:file.type}),source:request()},location.origin);
    };
    if(ext==='png'){if(!output.clipped&&output.visible)blob.toBlob(send,'image/png')}else send(blob);
  }
  const png=action('png','2D PNG 사본 준비',()=>stage('png')),model=action('obj','3D OBJ 사본 준비',()=>stage('obj'));
  const info=document.createElement('output');
  info.dataset.part='mesh-info';
  box.append(info,hint);
  function request(){
    const selected=choices?.meshes.find(m=>m.id===asset.value);
    if(!selected||!joint.value)return null;
    try{return {id:selected.id,hash:selected.hash,joint:joint.value,rigVersion:choices.rigVersion,transform:offset.read()}}
    catch(e){hint.textContent=e.message;return null}
  }
  function draw(){
    const {result,art,screen}=output,ctx=v.canvas.getContext('2d');
    ctx.fillStyle='#14232d';ctx.fillRect(0,0,v.canvas.width,v.canvas.height);
    if(mode.value==='wire'){
      ctx.strokeStyle='#98dcff';ctx.lineWidth=1;ctx.beginPath();
      for(const [i,j,k] of result.attachment.triangles){
        ctx.moveTo(screen[i][0],screen[i][1]);ctx.lineTo(screen[j][0],screen[j][1]);ctx.lineTo(screen[k][0],screen[k][1]);ctx.closePath();
      }
      ctx.stroke();
    }else if(mode.value!=='bone')ctx.drawImage(art,0,0);
    if(mode.value==='both'||mode.value==='bone')api.bones(result,output.fit);
  }
  function sync(){
    focus.disabled=full.disabled=resetView.disabled=!output;
    png.disabled=!output||!output.visible||output.clipped||v.playing||v.busy;
    model.disabled=!output||v.playing||v.busy;
  }
  function clear(){output=null;info.textContent='';sync()}
  function accept(result){
    clear();
    if(!result.attachment)return;
    output={result,...frame(result,fit,v.canvas.width,v.canvas.height)};fit=automatic?null:output.fit;
    info.textContent=meshSummary(result.attachment);
    hint.textContent=jointLabel(choices,result.attachment.joint)+
      (output.clipped?' · 화면 경계 밖입니다. 현재 포즈를 맞추세요.':!output.visible?' · 이 방향의 면적이 없습니다.':' · PNG에는 골격이 포함되지 않습니다.');
    draw();sync();
  }
  clear();return {request,clear,accept,sync,bind};
}

// The compass lives outside the image bitmap. Only directions rotate:
// the model centre, framing, zoom and pan never enter the basis vectors.
function sourceCompass(plane,title){
  const make=tag=>document.createElementNS('http://www.w3.org/2000/svg',tag);
  const svg=make('svg');
  svg.setAttribute('viewBox','0 0 84 84');
  svg.setAttribute('role','img');svg.setAttribute('aria-label',title+' 원본 축 방향');
  const axes=['X','Y','Z'].map((name,i)=>{
    const group=make('g'),line=make('line'),circle=make('circle'),text=make('text');
    group.dataset.axis=name;group.style.color=['#ef7276','#8ddf91','#78b6ff'][i];
    line.setAttribute('x1',42);line.setAttribute('y1',42);
    circle.setAttribute('r',8);text.textContent=name;
    text.setAttribute('text-anchor','middle');text.setAttribute('dominant-baseline','central');
    group.append(line,circle,text);
    const unit=[0,0,0];unit[i]=1;
    return {group,line,circle,text,vector:projectPoint(unit,plane)};
  });
  function paint(rotate){
    for(const axis of axes){
      const {vector,group,line,circle,text}=axis;
      const p=rotate(vector.x,vector.y,vector.depth);
      const x=42+27*p.x,y=42-27*p.y;
      line.setAttribute('x2',x);line.setAttribute('y2',y);
      circle.setAttribute('cx',x);circle.setAttribute('cy',y);
      text.setAttribute('x',x);text.setAttribute('y',y);
      group.style.opacity=p.depth<0?'.55':'1';
      group.dataset.depth=p.depth;
    }
    for(const axis of [...axes].sort((a,b)=>a.group.dataset.depth-b.group.dataset.depth))svg.append(axis.group);
  }
  return {svg,paint};
}

// Only the unbound source has these cameras. Each canvas owns its view
// until a new source, a joint, or a document change retires the preview.
function sourceProjection(view,geometry,plane,title){
  const canvas=document.createElement('canvas'),status=document.createElement('span');
  const width=320,height=220;canvas.width=width;canvas.height=height;
  canvas.tabIndex=0;canvas.dataset.plane=plane;canvas.ariaLabel=title+' 원본 미리보기';
  canvas.style.cssText='display:block;width:100%;height:auto;background:#14232d';
  view.style.minWidth='0';
  const surface=document.createElement('div'),compass=sourceCompass(plane,title);
  surface.className='obj-source-camera';surface.append(canvas,compass.svg);
  const points=geometry.vertices.map(p=>projectPoint(p,plane));
  function middle(axis){
    const a=points.map(p=>p[axis]);return (Math.min(...a)+Math.max(...a))/2;
  }
  const cx=middle('x'),cy=middle('y'),cz=middle('depth');
  const home={yaw:0,pitch:0,zoom:1,x:0,y:0};
  let state=home,drag=null;
  function draw(next){
    const {yaw,pitch,zoom,x,y}=next;
    const s=Math.sin(yaw),c=Math.cos(yaw),u=Math.sin(pitch),v=Math.cos(pitch);
    // Rotate around the source bounds, even for a model far from (0,0,0).
    function rotate(a,b,d){
      const z=s*a+c*d;
      return {x:c*a-s*d,y:v*b-u*z,depth:u*b+v*z};
    }
    const rotated=points.map(p=>rotate(p.x-cx,p.y-cy,p.depth-cz));
    const base=next.base??camera(rotated,width,height);
    const fit=p=>{
      const [a,b]=base(p);
      return [width/2+x+(a-width/2)*zoom,height/2+y+(b-height/2)*zoom];
    };
    try{
      const {art,visible,clipped}=frame({attachment:geometry},fit,width,height,(_,i)=>rotated[i]);
      const ctx=canvas.getContext('2d');
      ctx.clearRect(0,0,width,height);ctx.drawImage(art,0,0);
      if(!state.base||state.yaw!==yaw||state.pitch!==pitch)compass.paint(rotate);
      state={...next,base};
      status.textContent=(yaw||pitch?' · 회전':'')+(clipped?' · 화면 밖':visible?'':' · 투영 면적 없음');
    }catch(error){status.textContent=' · '+error.message}
  }
  function reframe(reset){
    if(drag)return;
    draw(reset?home:{...home,yaw:state.yaw,pitch:state.pitch});
    canvas.focus({preventScroll:true});
  }
  view.append(title,status,surface);
  for(const [key,label] of [['fit','화면 맞춤'],['reset','위치 초기화']]){
    const button=document.createElement('button');
    button.type='button';button.textContent=label;button.ariaLabel=title+' 원본 · '+label;
    button.dataset.part='parts-source-'+plane+'-'+key;
    button.title=key==='fit'?'현재 방향에서 원본 전체 맞춤 (F)':title+' 기본 방향과 배율로 복귀';
    button.onclick=()=>reframe(key==='reset');view.append(button);
  }
  // The two source canvases never share contacts, zoom or an orbit.
  canvas.style.touchAction='none';
  // Some browsers dispatch contextmenu on press, others on release.
  // Consume only a secondary button used for this canvas gesture.
  let secondary=false;
  canvas.oncontextmenu=e=>{
    if(e.button===2&&secondary){e.preventDefault();e.stopPropagation();secondary=false}
  };
  const contacts=new Map();
  const minZoom=.25,maxZoom=16;
  const clampZoom=z=>Math.min(maxZoom,Math.max(minZoom,z));
  canvas.onwheel=e=>{
    if(e.ctrlKey||e.metaKey||!e.deltaY||drag)return;
    e.preventDefault();e.stopPropagation();
    const r=canvas.getBoundingClientRect(),a=width*((e.clientX-r.left)/r.width-.5),b=height*((e.clientY-r.top)/r.height-.5);
    const zoom=clampZoom(state.zoom*(e.deltaY<0?1.25:.8)),k=zoom/state.zoom;
    draw({...state,zoom,x:a+(state.x-a)*k,y:b+(state.y-b)*k});
  };
  function measure(){
    const [a,b]=contacts.values();
    if(!b)return {x:a.x,y:a.y};
    return {x:(a.x+b.x)/2,y:(a.y+b.y)/2,span:Math.max(1,Math.hypot(a.x-b.x,a.y-b.y))};
  }
  function begin(touch,mode){
    // A change in contact count starts from the *current* projection.
    // Retain the original view separately for an explicit Escape.
    drag={...measure(),touch,mode,start:state,original:drag?.original??state,moved:!!drag};
  }
  function capture(e,touch,mode){
    secondary=mode==='dolly'||mode==='chord';
    e.preventDefault();e.stopPropagation();canvas.focus({preventScroll:true});canvas.setPointerCapture(e.pointerId);
    contacts.set(e.pointerId,{x:e.clientX,y:e.clientY});
    begin(touch,mode);
  }
  canvas.onpointerdown=e=>{
    const touch=e.pointerType==='touch';
    if(drag&&(!touch||!drag.touch||contacts.size>=2))return;
    secondary=false;
    if(touch)return capture(e,true,'orbit');
    if(!e.isPrimary)return;
    if(e.button===1)capture(e,false,'pan');
    else if(e.altKey&&e.button===0)capture(e,false,'orbit');
    else if(e.altKey&&e.button===2)capture(e,false,'dolly');
  };
  function update(e){
    // Pointer Events reports the second mouse button as a pointermove.
    // Start only on its transition here, never on entry from another view.
    if(!drag&&e.type==='pointermove'&&e.pointerType==='mouse'&&e.buttons===3&&(e.button===2||e.button===0))
      return capture(e,false,'chord');
    if(!contacts.has(e.pointerId))return;
    if(drag.mode==='chord'&&e.buttons!==3){finish(false);return}
    e.preventDefault();e.stopPropagation();
    contacts.set(e.pointerId,{x:e.clientX,y:e.clientY});
    const {start,mode}=drag,r=canvas.getBoundingClientRect(),now=measure();
    if(!r.width||!r.height)return;
    const dx=(now.x-drag.x)/r.width,dy=(now.y-drag.y)/r.height;
    if(now.span){
      // Use the original pair, not the previous pointermove. A browser
      // may deliver the two fingers' positions in either order.
      const zoom=clampZoom(start.zoom*now.span/drag.span),k=zoom/start.zoom;
      draw({...start,zoom,x:start.x*k+dx*width,y:start.y*k+dy*height});
      return;
    }
    if((drag.touch||mode==='dolly'||mode==='chord')&&!drag.moved&&Math.hypot(now.x-drag.x,now.y-drag.y)<4)return;
    drag.moved=true;
    if(mode==='dolly'){
      // Orthographic magnification is inverse to the mock camera distance.
      const zoom=clampZoom(start.zoom*Math.exp(-.01*(now.y-drag.y))),k=zoom/start.zoom;
      draw({...start,zoom,x:start.x*k,y:start.y*k});
      // Discard travel beyond the limit so reversing responds immediately.
      // Keep drag.original unchanged for Escape and lost capture.
      if(zoom===minZoom||zoom===maxZoom){drag.start=state;drag.y=now.y}
      return;
    }
    const limit=Math.PI/2-.01;
    draw(mode==='orbit'?{...start,yaw:start.yaw-dx*2*Math.PI,pitch:Math.max(-limit,Math.min(limit,start.pitch+dy*Math.PI))}:
      {...start,x:start.x+dx*width,y:start.y+dy*height});
  }
  function release(id){
    contacts.delete(id);
    if(canvas.hasPointerCapture(id))canvas.releasePointerCapture(id);
  }
  function finish(cancel){
    if(!drag)return;
    const {original}=drag;drag=null;
    for(const id of contacts.keys())release(id);
    if(cancel)draw(original);
  }
  function end(e){
    if(!contacts.has(e.pointerId))return;
    e.stopPropagation();
    if(!drag.touch){
      if(e.type==='pointerup')update(e);
      finish(e.type!=='pointerup');return;
    }
    // v923 keeps the last touch view on lift or cancellation, without
    // using any synthetic release coordinates as a final movement.
    release(e.pointerId);
    if(contacts.size)begin(true,'orbit');else drag=null;
  }
  canvas.onpointermove=update;
  canvas.onpointerup=canvas.onpointercancel=canvas.onlostpointercapture=end;
  canvas.onblur=()=>finish(!drag?.touch);
  canvas.onkeydown=e=>{
    if(e.isComposing)return;
    if(e.code==='Escape'&&drag){e.preventDefault();e.stopPropagation();finish(true)}
    else if(e.code==='KeyF'&&!e.ctrlKey&&!e.metaKey&&!e.altKey){e.preventDefault();e.stopPropagation();reframe(false)}
  };
  draw(home);
}

// Hierarchy and appearance are local drafts of one native PartDocument.
// No draft is posted by a list refresh or by sampling the confirmed pose.
export function partControls(field,panel,api){
  panel.style.cssText='display:grid;gap:.55rem;padding:.6rem;border:1px solid #658293';
  const edit=document.createElement('fieldset'),legend=document.createElement('legend');
  edit.style.minWidth='0';
  legend.textContent='Part 계층과 부착 레이어';edit.append(legend);
  const note=document.createElement('small'),tools=document.createElement('div'),output=document.createElement('div');
  note.dataset.part='parts-note';
  note.textContent='부모는 분류에만 쓰입니다. 움직임은 각 레이어의 관절을 따릅니다.';
  output.style.cssText='display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:6px';
  panel.append(edit,note,tools,output);
  function control(group,type,key,label,handler){
    const e=document.createElement(type);e.dataset.part='parts-'+key;
    if(handler){e.type='button';e.textContent=label;e.onclick=handler;group.append(e)}
    else{const l=document.createElement('label');l.append(label+' ',e);group.append(l)}
    return e;
  }
  let model,choices,text,version,serial=0,loading=0,result=null;
  const unique=prefix=>prefix+crypto.randomUUID().replaceAll('-','');
  control(edit,'button','load','확정 OBJ와 관절 목록',async()=>{
    const ticket=++loading;bind.clear();
    try{
      const list=await api.call('/api/rig/mesh-choices?source='+encodeURIComponent(field.row.id));
      if(ticket!==loading||!api.current())return;
      if(list.motion?.id!==field.row.id||list.rigId!==field.saved.partSource)throw Error('Part와 원본 뼈대의 연결을 다시 확인하세요.');
      install(list);
    }catch(e){if(ticket===loading)note.textContent=e.message}
  });
  function install(list){
    choices=list;
    const motion=action.value;
    action.replaceChildren(...list.native.actions.filter(a=>a.motion).map(a=>new Option(a.id+' · '+a.meaning,a.id)));
    if([...action.options].some(o=>o.value===motion))action.value=motion;
    stop();
    mesh.replaceChildren(new Option('선택',''),...meshOptions(list.meshes));
    showPart(layer.value);note.textContent='확정 OBJ '+list.meshes.length+'개 · 각 레이어에 관절과 외형을 지정하세요.';
  }
  const part=control(edit,'select','part','대상'),name=control(edit,'input','name','이름'),parent=control(edit,'select','parent','상위 Part');
  name.maxLength=80;
  const layer=control(edit,'select','layer','레이어'),joint=control(edit,'select','joint','관절'),mesh=control(edit,'select','mesh','OBJ');
  const target=control(edit,'select','target','기준 자세 대상 뼈대');
  joint.parentElement.before(target.parentElement);
  target.parentElement.hidden=true;
  target.onchange=()=>{
    invalidate();search(choices);joint.value='';
    note.textContent='대상을 바꿨습니다. 연결 관절을 다시 선택하세요. 동작 키는 바뀌지 않습니다.';
  };
  function chosen(){return model.parts.find(p=>p.id===part.value)}
  const selectedLayer=()=>chosen()?.layers.find(l=>l.id===layer.value);
  const exact=ref=>choices?.meshes.find(m=>m.id===ref?.id&&m.hash===ref.hash);
  const labelOf=ref=>exact(ref)?meshLabel(choices.meshes,exact(ref)):'목록 확인 필요';
  const partName=item=>item.name+(model.parts.filter(p=>p.name===item.name).length>1?' · '+(model.parts.indexOf(item)+1):'');
  const sourceLine=document.createElement('div'),inspection=document.createElement('div');
  inspection.dataset.part='parts-geometry';sourceLine.dataset.part='parts-bound';edit.append(sourceLine);
  const sourceInfo=document.createElement('div');
  sourceInfo.dataset.part='parts-source-info';sourceInfo.setAttribute('aria-live','polite');
  let check=0,visit=null,previewTimer;
  function clearInspection(){
    clearTimeout(previewTimer);check++;inspection.replaceChildren();sourceInfo.replaceChildren();
  }
  function invalidate(){clearInspection();bind.clear()}
  const search=jointSearch(joint,invalidate);
  const bind=api.bindPose(joint,()=>choices,clearInspection);
  const offset=meshTransform(edit,'parts','레이어 로컬 변환 · 이 부착에만',()=>{
    // A layer offset never moves the unbound OBJ.
    if(mesh.value&&!joint.value)return;
    invalidate();
    if(!api.current()||edit.disabled||!selectedLayer())return;
    try{offset.read()}
    catch(error){inspection.textContent=error.message;return}
    // Coalesce edits to the nine controls. Only an explicit Apply may
    // replace the layer in the private document.
    previewTimer=setTimeout(inspect,160);
  });
  const variantFor=(list,id)=>id===list?.rigId?list?.boneChoice:list?.boneChoices?.find(v=>v.id===id);
  function showLayer(){
    invalidate();search(choices);
    const row=selectedLayer(),source=exact(row?.mesh);
    const variants=choices?.boneChoices||[];
    target.parentElement.hidden=!variants.length;
    target.replaceChildren(new Option('기존 동작 부착만',''));
    if(variants.length)target.add(new Option('원본 · '+choices.rigId,choices.rigId));
    for(const variant of variants){
      const option=new Option('변형 · '+(variant.name?variant.name+' · ':'')+variant.id+(variant.ready?'':' · 먼저 변형을 저장하세요'),variant.id);
      option.disabled=!variant.ready;target.add(option);
    }
    target.value=row?.targetBone||'';
    joint.value=row?.joint||'';mesh.value=source?.id||'';
    offset.show(choices?.layerTransforms&&!!row,row?.transform);
    sourceLine.textContent=row?'연결 원본 · '+labelOf(row.mesh)+(source?' · '+source.size+' B':''):'';
    open.disabled=!source;
  }
  // An explicit choice may inspect the OBJ before there is any Part.
  // Filtering only narrows the options. Applying still requires a pair.
  mesh.onchange=joint.onchange=()=>{
    if(!mesh.value){invalidate();return}
    void inspect(true);
  };
  function navigate(source){
    if(!api.current()||edit.disabled||field.input.disabled||window.parent===window)return;
    visit={ticket:crypto.randomUUID(),part:part.value,layer:layer.value,source:!!source};
    window.parent.postMessage({kind:'home-mesh-source',id:api.id,ticket:visit.ticket,source},location.origin);
  }
  const open=control(edit,'button','source','연결 원본 자료 열기',()=>{
    const ref=selectedLayer()?.mesh;if(exact(ref))navigate(ref);
  });
  const bring=control(edit,'button','import','자료에서 OBJ 가져오기',()=>navigate(null));
  function resume(ticket){
    if(!visit||ticket!==visit.ticket)return;
    const prior=visit;visit=null;
    if(!api.current()||prior.part!==part.value||prior.layer!==layer.value)return;
    api.focus();(prior.source?open:bring).focus();
    if(!prior.source)note.textContent='가져오기를 확정했다면 OBJ와 관절 목록을 다시 불러오세요.';
  }
  control(edit,'button','revert','선택 취소',()=>{showLayer();note.textContent='현재 레이어의 연결로 돌아왔습니다.'});
  // A Motion jump addresses a layer of the approved plan. Never silently
  // redirect it to the first layer, or replace an unrelated pending choice.
  const back=control(tools,'button','motion-return','동작으로 돌아가기',()=>{});
  back.hidden=true;
  function locate(list,row,restore){
    if(!api.current()||!model||field.input.disabled||field.pending||field.incoming||
       field.saved.version!==list.motion.version||field.input.value!==text)return false;
    const local=model.parts.find(p=>p.id===row.part)?.layers.find(l=>l.id===row.layer);
    if(!local||local.mesh.id!==row.id||local.mesh.hash!==row.hash||local.joint!==row.joint||local.targetBone!==row.targetBone||
       JSON.stringify(local.transform)!==JSON.stringify(row.transform)){
      note.textContent='이 레이어에 다른 연결 초안이 있습니다. 먼저 저장하거나 취소하세요.';
      note.scrollIntoView({block:'center'});return false;
    }
    const prior=selectedLayer();
    if(choices&&(target.value!==(prior?.targetBone||'')||!offset.matches(prior?.transform)||joint.value!==(prior?.joint||'')||mesh.value!==(exact(prior?.mesh)?.id||''))){
      note.textContent='진행 중인 관절·외형 선택을 적용하거나 취소하세요.';return false;
    }
    loading++;install(list);part.value=row.part;showPart(row.layer);
    back.hidden=false;
    back.onclick=async()=>{
      if(!api.current()||back.disabled)return;
      back.disabled=true;
      try{if(await restore())back.hidden=true;
          else note.textContent='원래 동작 또는 레이어가 변경되었습니다. 연결을 다시 확인하세요.'}
      catch(e){note.textContent=e.message}
      finally{back.disabled=false}
    };
    joint.focus();joint.scrollIntoView({block:'center'});
    return true;
  }
  function projections(attachment,joints3d,label,comparison=null){
    const views=document.createElement('div');
    views.style.cssText='display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:6px';
    // Fixed-size raster with proportional CSS scaling. Window changes
    // preserve framing without a resize callback or a second OBJ read.
    if(!joints3d.length){
      views.style.containerType='inline-size';
      views.style.gridTemplateColumns='repeat(auto-fit,minmax(min(100%,200px),1fr))';
    }
    for(const [plane,title] of [['front','정면'],['side','측면']]){
      const view=document.createElement('div');
      views.append(view);
      if(!joints3d.length){sourceProjection(view,attachment,plane,title);continue}
      try{
        const joints=joints3d.map(j=>projectPoint(j.worldPosition,plane));
        const fit=comparison?camera(comparison.map(p=>projectPoint(p,plane)),320,220):null;
        const {art,visible}=frame({attachment,projected:{plane,joints}},fit,320,220);
        art.dataset.plane=plane;art.ariaLabel=title+' '+label+' 미리보기';
        art.style.cssText='display:block;max-width:100%;height:auto;background:#14232d';
        view.append(visible?title:title+' · 투영 면적 없음',art);
      }catch(error){
        if(plane==='front')throw error;
        view.textContent=title+' · '+error.message;
      }
    }
    return views;
  }
  function compare(sample,selected){
    const samples=[sample.original,sample.variant].filter(Boolean);
    const points=samples.flatMap(s=>[...s.attachment.vertices,...s.pose.joints.map(j=>j.worldPosition)]);
    const columns=document.createElement('div');
    columns.style.cssText='display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,220px),1fr));gap:8px';
    for(const s of samples){
      const title=(s===sample.original?'원본':'변형')+' · '+s.targetBone;
      const box=document.createElement('section');
      box.dataset.bindTarget=s.targetBone;
      const xyz=s.attachment.vertices[0].map(n=>Number(n.toFixed(5))).join(', ');
      box.append((selected===s.targetBone?'선택 · ':'')+title+' · 첫 정점 ['+xyz+']',
        projections(s.attachment,s.pose.joints,title,points));
      columns.append(box);
    }
    inspection.append(columns);
  }
  async function inspect(allowSource=false,newLayer=false){
    invalidate();
    if(!api.current()||edit.disabled||field.input.disabled||field.pending||field.incoming||field.base!==field.saved.version)return false;
    const id=check,version=field.saved.version,prior=field.input.value;
    const active=()=>id===check&&api.current()&&!field.input.disabled&&!field.pending&&!field.incoming&&field.saved.version===version&&field.input.value===prior;
    try{
      if(allowSource&&!joint.value&&mesh.value){
        const source=choices?.meshes.find(m=>m.id===mesh.value);
        if(!source)throw Error('확정 OBJ 목록을 다시 불러오세요.');
        const geometry=await api.call('/api/rig/mesh-info',{id:source.id,hash:source.hash});
        if(!active()||mesh.value!==source.id||joint.value)return false;
        const help=document.createElement('small');
        help.textContent='한 손가락 회전 · 두 손가락 이동·확대 · 휠 또는 Alt + 오른쪽 세로 드래그 확대·축소 · 가운데 버튼 또는 왼쪽을 누른 채 오른쪽 드래그로 이동 · Alt + 왼쪽 드래그 회전 · F 화면 맞춤 · Esc 드래그 취소';
        sourceInfo.append('원본 OBJ · '+labelOf(source)+' · '+meshSummary(geometry),projections(geometry,[],'원본'),help);
        note.textContent='원본 좌표로 표시합니다. 관절을 고르면 부착 위치를 확인할 수 있습니다.';
        return false;
      }
      const candidate=binding(newLayer?'':layer.value),list=choices;
      const fresh=await api.call('/api/rig/mesh-choices?source='+encodeURIComponent(field.row.id));
      if(!active())return false;
      if(fresh.motion?.id!==field.row.id||fresh.rigId!==list.rigId||fresh.rigVersion!==list.rigVersion||fresh.motion?.version!==version||
         !fresh.joints.includes(candidate.joint)||!fresh.meshes.some(m=>m.id===candidate.mesh.id&&m.hash===candidate.mesh.hash))
        throw Error('뼈대나 Part가 변경되었습니다. 확정 목록을 다시 불러오세요.');
      const before=variantFor(list,candidate.targetBone),now=variantFor(fresh,candidate.targetBone);
      if(candidate.targetBone&&(before?.id!==now?.id||before?.version!==now?.version||before?.ready!==now?.ready))
        throw Error('변형이 변경되었습니다. 확정 목록을 다시 불러오세요.');
      const sample=await api.call('/api/rig/preview',{id:choices.rigId,action:'',time:0,plane:'front',loop:false,
        mesh:{...candidate.mesh,joint:candidate.joint,rigVersion:choices.rigVersion,partVersion:version,transform:candidate.transform,
          targetBone:candidate.targetBone,variantVersion:before?.version}});
      if(!active())return false;
      if(candidate.targetBone){
        inspection.append('기준 자세 · '+labelOf(candidate.mesh)+' · '+jointLabel(choices,candidate.joint));
        compare(sample,candidate.targetBone);
        note.textContent='같은 배율의 기준 자세입니다. 적용 후 Part를 저장하세요. 확정 동작은 기존 전체 키를 따릅니다.';
        return candidate;
      }
      const views=projections(sample.attachment,sample.pose.joints,'부착');
      inspection.append('선택 미리보기 · '+labelOf(candidate.mesh)+' · '+jointLabel(choices,candidate.joint)+' · '+meshSummary(sample.attachment),views);
      note.textContent='확정된 첫 동작의 시작 자세입니다. 적용을 눌러야 이 연결이 개인 초안에 반영됩니다.';
      return candidate;
    }catch(error){
      if(active()){
        const raw=allowSource&&!joint.value&&mesh.value;
        (raw?sourceInfo:inspection).textContent='확인 실패 · '+error.message;
        note.textContent=raw?'확정 OBJ를 다시 선택하세요.':'선택한 OBJ와 관절을 다시 확인하세요.';
      }
      return false;
    }
  }
  control(edit,'button','inspect','선택 OBJ 미리보기',()=>inspect(true));
  edit.append(sourceInfo,inspection);
  const skinBox=document.createElement('fieldset'),status=document.createElement('div'),details=document.createElement('div');
  const heading=document.createElement('legend');heading.textContent='모델 스킨 · 원본 뼈대 전용';
  status.dataset.part='parts-skin-status';status.setAttribute('role','status');
  skinBox.style.cssText='min-width:0;overflow-wrap:anywhere';skinBox.append(heading,status);
  edit.after(skinBox,api.undo(note));
  let skinTicket=0,proposal=null,skinList=null,checkedRig=null;
  const canPick=()=>api.current()&&!field.input.disabled&&!field.pending&&!field.incoming&&
    field.base===field.saved.version&&!field.dirty&&model?.schemaVersion===1&&!model.parts.length;
  function cancelSkin(){
    skinTicket++;proposal=null;details.replaceChildren();accept.disabled=true;pick.value='';status.dataset.result='idle';
  }
  const loadSkin=control(skinBox,'button','skin-load','보관한 모델 목록',async()=>{
    if(!canPick())return;
    cancelSkin();const ticket=skinTicket;pick.replaceChildren();
    try{
      const data=await api.call('/api/rig/mesh-choices?source='+encodeURIComponent(field.row.id));
      if(ticket!==skinTicket||!canPick())return;
      if(!data.skins||data.motion?.id!==field.row.id||data.motion.version!==field.saved.version||data.rigId!==field.saved.partSource)
        throw Error('현재 승인 팩 또는 뼈대에서 스킨을 연결할 수 없습니다.');
      skinList=data;
      pick.add(new Option('모델 선택',''));
      for(const file of data.skins)pick.add(new Option(meshLabel(data.skins,file)+' · '+file.id,file.id));
      status.textContent=data.skins.length?'현재 확정 뼈대 · '+data.rigId:'새 뼈대에서 모델 원본 사본을 먼저 보관하세요.';
    }catch(e){if(ticket===skinTicket)status.textContent=e.message}
  });
  const pick=control(skinBox,'select','skin-file','원본');
  const accept=control(skinBox,'button','skin-apply','스킨 연결 초안에 적용',()=>inspectSkin(true));
  const dismiss=control(skinBox,'button','skin-cancel','선택 취소',()=>{cancelSkin();status.textContent='선택 취소 · 변경 없음'});
  skinBox.append(details);
  pick.onchange=()=>inspectSkin(false);
  async function inspectSkin(apply){
    const file=skinList?.skins.find(item=>item.id===pick.value),prior=proposal;
    const ticket=++skinTicket;
    accept.disabled=true;proposal=null;details.replaceChildren();
    if(!file||!canPick()||apply&&!prior){status.textContent='빈 Part와 모델을 다시 선택하세요.';status.dataset.result='idle';return}
    status.dataset.result='pending';status.textContent='원본 해시와 스킨 확인 중…';
    try{
      const request={part:field.row.id,rig:skinList.rigId,rigVersion:skinList.rigVersion,
        partVersion:skinList.motion.version,id:file.id,hash:file.hash};
      const answer=await api.call('/api/rig/skin-check',request);
      if(ticket!==skinTicket||!canPick()||file.id!==pick.value||answer.partVersion!==field.saved.version)return;
      if(apply){
        if(prior.document!==answer.document||prior.rigVersion!==answer.rigVersion)throw Error('연결이 변경되었습니다.');
        checkedRig=answer.rigVersion;field.input.value=answer.document;field.input.oninput();refresh();
        note.textContent='스킨 연결 초안 · 저장해야 동작에 반영됩니다.';return;
      }
      const mesh=answer.result;
      status.textContent=meshSummary(mesh)+' · '+(mesh.inverseBind?'역바인드 적용':'역바인드 생략 · 항등행렬')+' · SHA-256 '+file.hash;
      if(mesh.normals){
        const normals=mesh.normals.filter(Boolean).length,uvs=mesh.uvs.filter(Boolean).length;
        const preview=document.createElement('p');
        preview.textContent='프리미티브 '+mesh.groups.length+'개 · 법선 '+normals+' · UV '+uvs+
          ' · 불투명 기본색과 면 음영만 표시합니다. 텍스처·PBR 재질 및 내장 애니메이션 '+mesh.clips+'개는 재생하지 않습니다.';
        details.append(preview);
      }
      const palette=document.createElement('p');
      palette.textContent=mesh.joints.map(({id,node},i)=>i+'번 → 노드 '+node+' · '+jointLabel(skinList,id)).join(' / ');
      details.append(palette);
      const input=control(details,'input','skin-vertex','정점 번호 (0부터)'),weights=document.createElement('output');
      input.type='number';input.min=0;input.max=mesh.vertices.length-1;input.value=0;input.required=true;
      weights.dataset.part='parts-skin-weights';details.append(weights);
      input.oninput=()=>{weights.textContent=input.validity.valid?
        Object.entries(mesh.influences[input.valueAsNumber]).map(([id,w])=>id+' '+Number((w*100).toFixed(4))+'%').join(' · '):'정점 번호를 확인하세요.'};
      input.oninput();
      const image=frame({attachment:mesh,projected:{plane:'front',joints:[]}},null,300,160);
      image.art.style.cssText='display:block;width:100%;background:#14232d';
      details.append(' · 첫 동작 시작 자세',image.art);
      proposal=answer;accept.disabled=false;status.dataset.result='ready';
    }catch(e){if(ticket===skinTicket){status.textContent=e.message;status.dataset.result='refused'}}
  }
  const anchor=control(skinBox,'select','skin-joint','연결 관절');
  const filterAnchor=jointSearch(anchor,()=>{},true);
  const placement=meshTransform(skinBox,'parts-model','메시 전체 변환',placeModel);
  anchor.onchange=placeModel;
  function placeModel(){
    if(!api.current()||!model?.skin||!field.saved.skinPlacement||field.input.disabled||
       field.incoming||field.pending||anchor.disabled)return;
    try{
      const {joint,transform,...source}=model.skin;
      model.skin={...source,joint:anchor.value||undefined,transform:placement.read()};
      stop();text=field.input.value=JSON.stringify(model);field.input.oninput();
      note.textContent=anchor.value?'기준 자세의 모델 전체가 연결 관절을 따릅니다.':'모델의 관절별 웨이트에 동작을 적용합니다.';
    }catch(error){note.textContent=error.message}
  }
  async function showPlacement(){
    const enabled=!!(field.saved.skinPlacement&&model.skin);
    anchor.parentElement.hidden=!enabled;
    placement.show(enabled,model.skin?.transform);
    if(!enabled)return;
    const ticket=skinTicket;
    placement.disabled(true);anchor.disabled=true;
    anchor.replaceChildren(new Option('연결 관절 확인 중…',''));
    try{
      const list=await api.call('/api/rig/mesh-choices?source='+encodeURIComponent(field.row.id));
      // Tabs can lose visibility while the authorized labels load. Populate
      // only this live field. Editing still requires the active document.
      if(ticket!==skinTicket||!field.section.isConnected||!field.saved.skinPlacement)return;
      if(!list.skins?.some(m=>m.id===model.skin.id&&m.hash===model.skin.hash)||
         list.motion?.id!==field.row.id||list.motion.version!==field.saved.version||
         list.rigId!==field.saved.partSource||checkedRig!=null&&checkedRig!==list.rigVersion&&field.dirty||
         model.skin.joint&&!list.joints.includes(model.skin.joint))throw Error('원본 또는 연결 관절이 변경되었습니다. 초안을 유지합니다.');
      checkedRig=list.rigVersion;filterAnchor(list);anchor.value=model.skin.joint||'';
      anchor.disabled=false;placement.disabled(false);
      status.textContent=meshLabel(list.skins,list.skins.find(m=>m.id===model.skin.id))+' · 관절 '+model.skin.joints.length+'개';
    }catch(error){if(ticket===skinTicket)status.textContent=error.message}
  }
  function sourceChanged(id,revision){
    if(!model?.skin||id!==field.saved.partSource||!field.saved.skinPlacement||
       checkedRig===revision||field.dirty||field.pending||field.incoming)return;
    // An unrelated confirmed motion edit (including Undo) advances the Rig
    // stamp. Only clean documents can refresh it without losing a conflict.
    skinTicket++;stop();void showPlacement();
  }
  function showSkin(){
    cancelSkin();
    edit.hidden=!!model.skin;showPlacement();
    skinBox.hidden=!field.saved.skinEnabled||!!model.parts.length;
    loadSkin.hidden=pick.parentElement.hidden=dismiss.hidden=accept.hidden=!!model.skin;
    if(model.skin){
      status.textContent='모델 스킨 · 관절 '+model.skin.joints.length+'개';
      note.textContent='아래 포즈 보기는 저장된 변환과 동작을 사용합니다.';
    }else{
      checkedRig=null;status.textContent='빈 Part에만 연결할 수 있습니다. 기존 강체 OBJ와 구분됩니다.';
    }
  }
  function showPart(layerId){
    const item=chosen(),blocked=new Set([item?.id]);
    for(let n=0;n<model.parts.length;n++)for(const p of model.parts)if(blocked.has(p.parent))blocked.add(p.id);
    parent.replaceChildren(new Option('최상위',''),...model.parts.filter(p=>!blocked.has(p.id)).map(p=>new Option(partName(p),p.id)));
    parent.value=item?.parent||'';name.value=item?.name||'';
    layer.replaceChildren(...(item?.layers||[]).map((l,n)=>new Option((n+1)+' · '+jointLabel(choices,l.joint)+' · '+labelOf(l.mesh),l.id)));
    if(layerId)layer.value=layerId;
    showLayer();
  }
  function tree(id,layerId){
    part.replaceChildren(new Option('새 Part',''));
    const seen=new Set();
    function visit(owner,indent){
      for(const p of model.parts.filter(p=>p.parent===owner)){
        if(seen.has(p.id))throw Error('중복된 Part');
        seen.add(p.id);part.add(new Option(indent+partName(p),p.id));visit(p.id,indent+'↳ ');
      }
    }
    visit(null,'');
    if(seen.size!==model.parts.length)throw Error('상위 Part를 확인하세요.');
    part.value=seen.has(id)?id:'';showPart(layerId);
  }
  part.onchange=()=>showPart();layer.onchange=showLayer;
  function binding(id){
    const source=choices?.meshes.find(m=>m.id===mesh.value);
    if(!joint.value||!source)throw Error('확정 OBJ와 관절을 선택하세요.');
    const ref={id,joint:joint.value,mesh:{id:source.id,hash:source.hash}};
    if(target.selectedIndex<0)throw Error('이 뼈대는 사용할 수 없습니다. 목록을 다시 확인하세요.');
    if(target.value){
      if(!choices.boneChoices?.length||target.value!==choices.rigId&&!variantFor(choices,target.value)?.ready)
        throw Error('이 프로젝트에 저장된 변형을 선택하세요.');
      ref.targetBone=target.value;
    }
    // Adding a new layer must not inherit the selected layer's offset.
    if(id&&id===layer.value)ref.transform=offset.read();
    return ref;
  }
  function change(key,label,fn){
    control(edit,'button',key,label,async()=>{
      if(field.input.disabled||field.pending||field.incoming||!model||model.skin||!api.current())return;
      try{
        let checked;
        if(target.value&&(key==='add'||key==='append')){
          checked=await inspect(false,true);if(!checked)return;
        }
        if(key==='replace'){
          if(!selectedLayer())throw Error('교체할 레이어를 선택하세요.');
          checked=await inspect();if(!checked)return;
        }
        const copy=structuredClone(model),item=copy.parts.find(p=>p.id===part.value);
        if(!item&&key!=='add')throw Error('편집할 Part를 선택하세요.');
        const [id,next]=fn(copy,item,checked);
        if(copy.parts.length>16||copy.parts.some(p=>p.layers.length>8)||copy.parts.flatMap(p=>p.layers).length>32)
          throw Error('Part 16개, 각 레이어 8개, 총 32개까지 가능합니다.');
        model=copy;text=field.input.value=JSON.stringify(copy);stop();tree(id,next);showSkin();
        field.input.oninput();note.textContent='로컬 초안 · 저장 후 확정 포즈를 확인하세요.';
      }catch(e){note.textContent=e.message}
    });
  }
  function title(){if(!name.value.trim())throw Error('Part 이름을 입력하세요.');return name.value.trim()}
  change('add','Part 추가',(copy,_,checked)=>{
    const id=unique('p');
    copy.parts.push({id,name:title(),parent:parent.value||null,layers:[checked?{...checked,id:unique('l')}:binding(unique('l'))]});return [id];
  });
  change('update','이름·상위 변경',(_,item)=>{item.name=title();item.parent=parent.value||null;return [item.id,layer.value]});
  change('replace','관절·외형·변환 적용',(_,item,checked)=>{
    item.layers=item.layers.map(l=>l.id===checked.id?checked:l);return [item.id,checked.id];
  });
  change('append','레이어 추가',(_,item,checked)=>{const l=checked?{...checked,id:unique('l')}:binding(unique('l'));item.layers.push(l);return [item.id,l.id]});
  change('remove-layer','레이어 제거',(_,item)=>{
    if(item.layers.length===1)throw Error('Part에 레이어 하나가 필요합니다.');
    item.layers=item.layers.filter(l=>l.id!==layer.value);return [item.id];
  });
  change('remove','Part 제거',(copy,item)=>{
    if(copy.parts.some(p=>p.parent===item.id))throw Error('하위 Part를 먼저 이동하세요.');
    copy.parts=copy.parts.filter(p=>p.id!==item.id);return [item.parent];
  });
  const action=control(tools,'select','action','동작'),time=control(tools,'input','time','시간 (초)');
  action.add(new Option('확정 동작',''));time.type='number';time.min='0';time.max='3600';time.step='any';time.value='0';
  let series=null,timer=null;
  function stop(){
    invalidate();serial++;clearTimeout(timer);timer=null;series=null;result=null;output.replaceChildren();
  }
  function refresh(){
    skinBox.disabled=field.input.disabled;
    edit.disabled=field.input.disabled||!model;
    if(text===field.input.value&&version===field.saved.version)return;
    edit.disabled=field.input.disabled;
    stop();text=field.input.value;version=field.saved.version;
    try{model=JSON.parse(text);tree(part.value,layer.value);showSkin()}
    catch{model=null;edit.disabled=true;note.textContent='Part 초안을 확인하세요.'}
  }
  function stage(sample,plane,blob){
    if(!blob||sample!==result&&!series?.includes(sample)||!api.current())return;
    const ext=blob.type==='image/png'?'png':'obj';
    const name='pose-r'+sample.revision+'-'+plane+'-'+Math.round(1000*sample.pose.time)+'.'+ext;
    window.parent.postMessage({kind:'home-pose-asset',id:api.id,file:new File([blob],name,{type:blob.type}),sources:sample.partSources},location.origin);
  }
  time.oninput=action.onchange=stop;
  control(tools,'button','preview','확정 포즈 · 세 방향과 3D',async()=>{
    stop();const ticket=serial;
    try{
      if(!time.value||!time.validity.valid)throw Error('0~3600초 범위의 시간을 지정하세요.');
      const sample=await api.call('/api/rig/preview',{parts:true,id:field.row.id,time:Number(time.value),plane:'front',action:action.value,loop:false});
      if(ticket!==serial||!api.current())return;
      if(sample.partVersion!==field.saved.version)throw Error('확정 Part를 다시 불러오세요.');
      if(!sample.attachment.groups.length)throw Error('저장된 Part가 없습니다.');
      action.replaceChildren(...sample.actions.filter(a=>a.motion).map(a=>new Option(a.id+' · '+a.meaning,a.id)));
      action.value=sample.action;
      const views=document.createDocumentFragment();
      for(const [plane,label] of [['front','정면'],['side','측면'],['top','위']]){
        const image=frame({...sample,projected:sample.projections[plane]},null,320,220);
        image.art.dataset.plane=plane;image.art.style.cssText='width:100%;background:#14232d';
        const view=document.createElement('div');view.append(image.art);
        control(view,'button',plane,label+' PNG 사본 준비',()=>image.art.toBlob(file=>stage(sample,plane,file),'image/png')).disabled=!image.visible||image.clipped;
        views.append(view);
      }
      control(views,'button','obj','3D OBJ 사본 준비',()=>stage(sample,'front',new Blob([obj(sample.attachment)],{type:'model/obj'})));
      note.textContent='확정 r'+sample.revision+' · '+sample.action+' · '+sample.pose.time+'초 · '+sample.attachment.groups.length+' 레이어';
      output.append(views);result=sample;
    }catch(e){if(ticket===serial)note.textContent=e.message}
  });
  // A sequence is a private view of one confirmed revision. It uses the
  // same native samples for the strips and the rotatable 3D playback.
  const sequence=document.createElement('div');
  tools.append(sequence);
  const times=control(sequence,'input','times','시점 목록 (초)');
  times.placeholder='0, 0.5, 1';
  times.oninput=stop;
  function renderSeries(samples){
    const width=320,height=220,views=document.createDocumentFragment();
    const first=samples[0];
    const points=samples.flatMap(s=>s.attachment.vertices);
    for(const [plane,label] of [['front','정면'],['side','측면'],['top','위']]){
      const sheet=document.createElement('canvas');
      sheet.width=width*samples.length;sheet.height=height;sheet.dataset.strip=plane;
      sheet.style.cssText='width:100%;background:#14232d';
      const fit=camera(points.map(p=>projectPoint(p,plane)),width,height);
      let complete=true;
      samples.forEach((s,i)=>{
        const image=frame({...s,projected:s.projections[plane]},fit,width,height);
        if(image.clipped||!image.visible)complete=false;
        sheet.getContext('2d').drawImage(image.art,width*i,0);
      });
      const row=document.createElement('div');row.append(sheet);
      const save=control(row,'button','sheet-'+plane,label+' PNG 묶음 준비',()=>{
        sheet.toBlob(file=>{
          if(!file||file.size>512*1024){note.textContent='PNG 크기가 관리 그림 한도를 초과합니다.';return}
          if(series!==samples||!api.current())return;
          const name='frames-r'+first.revision+'-'+plane+'-'+samples.length+'.png';
          window.parent.postMessage({kind:'home-pose-asset',id:api.id,file:new File([file],name,{type:'image/png'}),sources:first.partSources},location.origin);
        },'image/png');
      });
      save.disabled=!complete;
      if(!complete)row.append('투영된 면적이 없거나 잘린 프레임이 있습니다.');
      views.append(row);
    }
    const viewer=document.createElement('div'),screen=document.createElement('canvas'),stamp=document.createElement('output');
    screen.width=width;screen.height=height;screen.dataset.motion='3d';
    screen.style.cssText='width:100%;background:#14232d';viewer.append(screen);
    const angle=control(viewer,'input','yaw','3D 회전'),index=control(viewer,'input','frame','프레임');
    angle.type=index.type='range';angle.min=-180;angle.max=180;angle.value=35;
    index.min=0;index.max=samples.length-1;index.value=0;
    viewer.append(stamp);
    let fit,rotate;
    function draw(){
      const s=samples[+index.value];
      const image=frame(s,fit,width,height,rotate);
      const ctx=screen.getContext('2d');ctx.clearRect(0,0,width,height);ctx.drawImage(image.art,0,0);
      stamp.textContent=s.pose.time+'초 · '+s.attachment.groups.length+' 레이어';
    }
    function orbit(){
      const r=+angle.value*Math.PI/180,s=Math.sin(r),c=Math.cos(r);
      const tilt=.32;
      rotate=([x,y,z])=>{
        const depth=z*c-x*s;
        return {x:x*c+z*s,y:y*Math.cos(tilt)-depth*Math.sin(tilt),depth:y*Math.sin(tilt)+depth*Math.cos(tilt)};
      };
      fit=camera(points.map(rotate),width,height);draw();
    }
    function pause(){clearTimeout(timer);timer=null;play.textContent='3D 재생'}
    function guarded(operation){
      try{operation()}catch(e){pause();note.textContent=e.message}
    }
    angle.oninput=()=>guarded(orbit);
    index.oninput=()=>{pause();guarded(draw)};
    const play=control(viewer,'button','play','3D 재생',()=>{
      if(timer!==null){pause();return}
      if(+index.value===samples.length-1)index.value=0;
      const start=performance.now(),begin=samples[+index.value].pose.time;
      function tick(){
        if(series!==samples||!api.current()){pause();return}
        const t=begin+(performance.now()-start)/1000;
        let i=+index.value;
        while(i+1<samples.length&&samples[i+1].pose.time<=t)i++;
        index.value=i;draw();
        if(i===samples.length-1){pause();return}
        play.textContent='정지';
        timer=setTimeout(()=>guarded(tick),Math.max(1,(samples[i+1].pose.time-t)*1000));
      }
      guarded(tick);
    });
    control(viewer,'button','frame-obj','현재 프레임 OBJ 준비',()=>{
      pause();const s=samples[+index.value];
      stage(s,'front',new Blob([obj(s.attachment)],{type:'model/obj'}));
    });
    orbit();views.append(viewer);
    note.textContent='확정 r'+first.revision+' · '+first.action+' · '+samples.map(s=>s.pose.time).join(' / ')+'초 · 320 × 220 px';
    output.append(views);series=samples;
  }
  control(sequence,'button','sequence','확정 프레임 묶음과 3D',async()=>{
    stop();const ticket=serial;
    try{
      const entries=times.value.split(',').map(v=>v.trim()),seconds=entries.map(Number);
      if(!action.value||entries.length<2||entries.length>6||entries.some((v,i)=>!v||!Number.isFinite(seconds[i])||
        seconds[i]<0||seconds[i]>3600||i>0&&seconds[i]-seconds[i-1]<.001))
        throw Error('동작을 선택하고 시간 순서대로 시점 2~6개를 쉼표로 구분하세요.');
      const samples=[],selected=action.value;
      for(const t of seconds){
        const s=await api.call('/api/rig/preview',{parts:true,id:field.row.id,time:t,plane:'front',action:selected,loop:false});
        if(ticket!==serial||!api.current())return;
        if(!s.attachment.groups.length||s.pose.time!==t)throw Error('확정 Part와 동작의 시간 범위를 확인하세요.');
        if(s.partVersion!==field.saved.version||s.action!==selected||samples.length&&s.revision!==samples[0].revision)
          throw Error('작업 중 확정본이 바뀌었습니다. 다시 시도하세요.');
        samples.push(s);
      }
      renderSeries(samples);
    }catch(e){if(ticket===serial)note.textContent=e.message}
  });
  async function verifyTargets(){
    if(model?.skin){
      const snapshot=field.input.value,v=field.saved.version;
      try{
        const list=await api.call('/api/rig/mesh-choices?source='+encodeURIComponent(field.row.id));
        if(!list.skins||list.motion?.id!==field.row.id||list.motion.version!==v||list.rigId!==field.saved.partSource||
           checkedRig!=null&&checkedRig!==list.rigVersion)throw Error('원본이 변경되었습니다. 다시 연결하세요.');
        const {id,hash,joint,transform}=model.skin;
        if(field.saved.skinPlacement)placement.read();
        const verified=await api.call('/api/rig/skin-check',{part:field.row.id,rig:list.rigId,rigVersion:list.rigVersion,partVersion:v,id,hash,joint,transform});
        if(!api.current()||snapshot!==field.input.value||v!==field.saved.version||verified.document!==snapshot||
           field.pending||field.incoming||field.input.disabled)throw Error('확정 자료를 다시 확인하세요.');
        return {rig:list.rigVersion,variant:0};
      }catch(error){note.textContent=field.state.textContent=error.message;return false}
    }
    if(!model?.parts.some(p=>p.layers.some(l=>l.targetBone)))return;
    const snapshot=field.input.value,v=field.saved.version,list=choices;
    try{
      const fresh=await api.call('/api/rig/mesh-choices?source='+encodeURIComponent(field.row.id));
      if(!api.current()||snapshot!==field.input.value||field.pending||field.incoming||field.input.disabled||
         field.saved.version!==v||fresh.motion?.id!==field.row.id||fresh.motion?.version!==v||!fresh.boneChoices?.length||
         !list?.boneChoices?.length||list.rigId!==fresh.rigId||list.rigVersion!==fresh.rigVersion)
        throw Error('확정 뼈대와 Part 목록을 다시 확인하세요. 초안을 유지합니다.');
      const versions={};
      for(const {targetBone:id} of model.parts.flatMap(p=>p.layers)){
        if(!id||id===fresh.rigId)continue;
        const old=variantFor(list,id),current=variantFor(fresh,id);
        if(!current?.ready||!old?.ready||old.version!==current.version)
          throw Error('연결한 변형이 변경되었습니다. 확정 목록을 다시 확인하세요. 초안을 유지합니다.');
        versions[id]=current.version;
      }
      return {rig:fresh.rigVersion,versions};
    }catch(error){note.textContent=field.state.textContent=error.message;return false}
  }
  refresh();return {stop,refresh,resume,locate,bind,sourceChanged,verifyTargets,get value(){return result},get samples(){return series}};
}
