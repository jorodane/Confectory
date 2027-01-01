// One local container supplies both projections. No URI resolution, animation
// playback, skin deformation or inverse-bind pose substitution.
function requireValue(condition,message){
  if(!condition)throw new Error(message);
}
const object=x=>x!==null&&typeof x==='object'&&!Array.isArray(x);
const natural=x=>Number.isSafeInteger(x)&&x>=0;
const index=(x,list)=>natural(x)&&x<list.length;
const vector=(v,n)=>Array.isArray(v)&&v.length===n&&v.every(Number.isFinite);
const invalid='GLB 2.0 헤더와 JSON·BIN 구간 크기를 확인하세요.';
const resources='외부 주소와 확장 기능이 없는 자체 완결형 GLB만 지원합니다.';
const transform='관절의 이동·단위 회전·양의 배율이나 행렬을 확인하세요.';
const hierarchy='관절의 단일 루트, 부모, 중복 또는 순환 연결을 확인하세요.';

async function readContainer(file){
  requireValue(/\.glb$/i.test(file.name)&&file.size<=64*1024*1024,'64 MiB 이하 GLB 파일을 선택하세요.');
  requireValue(file.size>=24,invalid);
  const header=new DataView(await file.slice(0,20).arrayBuffer());
  const word=i=>header.getUint32(i,true);
  const length=word(12),end=20+length;
  requireValue(word(0)===0x46546c67&&word(4)===2&&word(8)===file.size&&word(16)===0x4e4f534a&&
    length>0&&length%4===0&&end<=file.size,invalid);
  requireValue(length<=2*1024*1024,'GLB의 JSON 정보가 2 MiB를 넘습니다.');
  let bin=0;
  if(end!==file.size){
    requireValue(end+8<file.size,invalid);
    const chunk=new DataView(await file.slice(end,end+8).arrayBuffer());
    bin=chunk.getUint32(0,true);
    requireValue(chunk.getUint32(4,true)===0x004e4942&&bin%4===0&&end+8+bin===file.size,invalid);
  }
  let data,text;
  try{
    text=new TextDecoder('utf-8',{fatal:true}).decode(await file.slice(20,end).arrayBuffer());
    data=JSON.parse(text);
  }catch{throw Error('GLB의 UTF-8 JSON을 읽을 수 없습니다.')}
  // JSON.parse keeps only the last occurrence. Do not silently choose one
  // of two different joint lists, transforms or resource declarations.
  const stack=[];
  for(const [token] of text.matchAll(/"(?:[^"\\]|\\.)*"|[{}[\]:]/g)){
    if(token==='{'||token==='['){
      requireValue(stack.length<64,'GLB의 JSON 중첩이 너무 깊습니다.');
      stack.push({keys:new Set()});
    }else if(token==='}'||token===']')stack.pop();
    else if(token===':'){
      const frame=stack.at(-1),key=JSON.parse(frame.key);
      requireValue(!frame.keys.has(key),'GLB에 중복된 JSON 속성이 있습니다.');
      requireValue(key!=='uri'&&key!=='extensions',resources);
      frame.keys.add(key);
    }else if(stack.length)stack.at(-1).key=token;
  }
  requireValue(object(data)&&data.asset?.version==='2.0'&&
    (data.asset.minVersion===undefined||data.asset.minVersion==='2.0'),invalid);
  requireValue(data.extensionsRequired===undefined&&data.extensionsUsed===undefined,resources);
  const {buffers=[],bufferViews=[],images=[],accessors=[]}=data;
  requireValue([buffers,bufferViews,images,accessors].every(Array.isArray)&&buffers.length===(bin?1:0),invalid);
  const size=buffers[0]?.byteLength;
  if(bin)requireValue(natural(size)&&size>0&&bin-size>=0&&bin-size<=3,invalid);
  for(const view of bufferViews){
    requireValue(object(view)&&view.buffer===0&&natural(view.byteLength)&&view.byteLength>0&&
      (view.byteOffset===undefined||natural(view.byteOffset))&&(view.byteOffset??0)+view.byteLength<=size,invalid);
  }
  for(const item of images)requireValue(object(item)&&index(item.bufferView,bufferViews),resources);
  return {data,offset:end+8,size:size??0};
}

// Column-major glTF matrix = T R S. Only a proper orthonormal basis with
// positive scales can be represented by RigMotion's local quaternion.
function matrixTransform(m){
  requireValue(vector(m,16)&&m[3]===0&&m[7]===0&&m[11]===0&&m[15]===1,transform);
  const columns=[0,4,8].map(i=>m.slice(i,i+3));
  const scale=columns.map(c=>Math.hypot(...c));
  const [[a,d,g],[b,e,h],[c,f,i]]=columns.map((col,k)=>col.map(n=>n/scale[k]));
  requireValue(Math.abs(a*b+d*e+g*h)<1e-6&&Math.abs(b*c+e*f+h*i)<1e-6&&Math.abs(c*a+f*d+i*g)<1e-6&&
    Math.abs(a*(e*i-f*h)-b*(d*i-f*g)+c*(d*h-e*g)-1)<1e-6,'전단·반사 또는 특이 행렬을 가져올 수 없습니다.');
  const q=a+e+i>0?[h-f,c-g,d-b,1+a+e+i]:
    a>=e&&a>=i?[1+a-e-i,b+d,c+g,h-f]:
    e>=i?[b+d,1-a+e-i,f+h,c-g]:[c+g,f+h,1-a-e+i,d-b];
  const norm=Math.hypot(...q);
  return {translation:m.slice(12,15),rotation:q.map(v=>v/norm),scale};
}
function local({matrix,translation,rotation,scale}){
  if(matrix!==undefined){
    requireValue([translation,rotation,scale].every(v=>v===undefined),transform);
    return matrixTransform(matrix);
  }
  if(translation===undefined)translation=[0,0,0];
  if(rotation===undefined)rotation=[0,0,0,1];
  if(scale===undefined)scale=[1,1,1];
  requireValue(vector(translation,3)&&vector(rotation,4)&&vector(scale,3),transform);
  return {translation,rotation,scale};
}
function identity(node){
  const t=local(node);
  return t.translation.every(x=>x===0)&&t.rotation.slice(0,3).every(x=>x===0)&&
    Math.abs(t.rotation[3])===1&&t.scale.every(x=>x===1);
}
function validateBindReference(data,skin){
  if(skin.inverseBindMatrices===undefined)return;
  const {accessors=[],bufferViews=[]}=data;
  requireValue(index(skin.inverseBindMatrices,accessors),invalid);
  const a=accessors[skin.inverseBindMatrices];
  requireValue(object(a)&&a.type==='MAT4'&&a.componentType===5126&&a.sparse===undefined&&
    natural(a.count)&&a.count>=skin.joints.length&&index(a.bufferView,bufferViews),invalid);
  const view=bufferViews[a.bufferView],offset=a.byteOffset===undefined?0:a.byteOffset;
  requireValue(natural(offset)&&offset%4===0&&(offset+(view.byteOffset??0))%4===0&&
    view.byteStride===undefined&&view.target===undefined&&a.normalized!==true&&offset+64*a.count<=view.byteLength,invalid);
}
function skeleton(data,limit){
  const {nodes,skins,scenes}=data;
  requireValue(Array.isArray(skins)&&skins.length===1&&object(skins[0]),'skin이 하나인 GLB를 선택하세요.');
  const skin=skins[0],list=skin.joints;
  requireValue(Array.isArray(nodes)&&nodes.length<=4096&&Array.isArray(list)&&list.length>0&&list.length<=limit,
    '노드 4,096개 이하, 관절 1~'+limit+'개인 GLB만 지원합니다.');
  validateBindReference(data,skin);
  const included=new Set(list),parent=new Map();
  requireValue(included.size===list.length&&list.every(n=>index(n,nodes)),hierarchy);
  for(const [i,node] of nodes.entries()){
    requireValue(object(node)&&(node.children===undefined||Array.isArray(node.children)),hierarchy);
    if(node.skin!==undefined)requireValue(node.skin===0&&Array.isArray(data.meshes)&&index(node.mesh,data.meshes),hierarchy);
    for(const child of node.children??[]){
      requireValue(index(child,nodes)&&!parent.has(child),hierarchy);
      parent.set(child,i);
    }
  }
  const visited=new Set();
  function visit(id){
    const path=new Set();
    while(id!==undefined&&!visited.has(id)){
      requireValue(!path.has(id),hierarchy);path.add(id);id=parent.get(id);
    }
    for(const item of path)visited.add(item);
  }
  nodes.forEach((_,i)=>visit(i));
  const roots=list.filter(n=>!included.has(parent.get(n)));
  requireValue(roots.length===1,hierarchy);
  const root=roots[0];
  // A shared coordinate frame may rotate the armature and mesh together.
  // Fold it into the root once. Do not synthesize joints or move the mesh.
  let top=root,rotated=false;
  const wrappers=[];
  while(parent.has(top)){
    top=parent.get(top);
    const t=local(nodes[top]);
    requireValue(t.translation.every(x=>x===0)&&t.scale.every(x=>Math.abs(x-1)<1e-7),
      '관절 상위 노드의 이동과 배율은 지원하지 않습니다.');
    if(!identity(nodes[top]))rotated=true;
    wrappers.unshift(top);
  }
  if(rotated)requireValue(nodes.some((node,i)=>node.skin===0&&parent.get(i)===parent.get(root)&&identity(node)),
    '회전한 상위 좌표계를 공유하는 메시와 뼈대가 필요합니다.');
  requireValue(skin.skeleton===undefined||skin.skeleton===root||skin.skeleton===top,hierarchy);
  if(scenes!==undefined||data.scene!==undefined){
    const scene=data.scene===undefined?0:data.scene;
    requireValue(Array.isArray(scenes)&&index(scene,scenes)&&(scenes.length===1||data.scene!==undefined)&&
      Array.isArray(scenes[scene]?.nodes)&&scenes[scene].nodes.includes(top)&&
      scenes[scene].nodes.every(i=>index(i,nodes)&&!parent.has(i)),hierarchy);
  }
  const id=i=>i===root?'Root':'Joint'+i;
  const joints=[];
  function append(i){
    const node=nodes[i],name=node.name===undefined?id(i):node.name;
    requireValue(typeof name==='string'&&name.length>0&&name.length<=64&&name===name.trim()&&
      !/[\u0000-\u001f\u007f-\u009f\ud800-\udfff]/u.test(name),'관절 이름은 제어 문자와 앞뒤 공백 없이 1~64자여야 합니다.');
    joints.push({id:id(i),name,parent:i===root?null:id(parent.get(i)),bind:local(node)});
    for(const child of node.children??[])if(included.has(child))append(child);
  }
  append(root);
  requireValue(joints.length===list.length,hierarchy);
  if(rotated){
    const world=[...wrappers,root].reduce((m,n)=>transformNode(m,nodes[n]),new DOMMatrixReadOnly());
    joints[0].bind=matrixTransform(Array.from(world.toFloat64Array()));
  }
  return {joints,parent,rotated};
}

const shapeError='GLB 메시의 노드, 삼각형 또는 정점 자료를 확인하세요.';
const offsetError='GLB 접근자 형식·개수·간격 또는 버퍼 범위가 잘못되었습니다.';
const indexError='삼각형 인덱스가 정점 범위를 벗어났습니다.';
class Unsupported extends Error{}

// Establish the extent within the *view*, in addition to the container's
// BIN extent. An interleaved vertex buffer may have both nonzero offsets.
function reader(data,bin){
  const uses=new Map();
  const {accessors=[],bufferViews=[]}=data;
  function accessor(id,role){
    requireValue(index(id,accessors)&&object(accessors[id]),offsetError);
    const a=accessors[id],attribute=role==='attribute';
    if(a.sparse!==undefined)throw new Unsupported('희소 접근자는 미리볼 수 없습니다.');
    const length=({5120:1,5121:1,5122:2,5123:2,5125:4,5126:4})[a.componentType];
    const count=({SCALAR:1,VEC2:2,VEC3:3,VEC4:4,MAT4:16})[a.type];
    requireValue(natural(a.componentType)&&natural(length)&&typeof a.type==='string'&&natural(count)&&
      natural(a.count)&&a.count>0&&index(a.bufferView,bufferViews)&&
      (a.normalized===undefined||typeof a.normalized==='boolean'),offsetError);
    const view=bufferViews[a.bufferView],start=view.byteOffset??0;
    const relative=a.byteOffset===undefined?0:a.byteOffset;
    const width=length*count,stride=view.byteStride===undefined?width:view.byteStride;
    const target=attribute?34962:34963;
    requireValue(natural(relative)&&relative%length===0&&(start+relative)%length===0&&
      (view.target===undefined||view.target===target)&&
      (view.byteStride===undefined||attribute&&natural(stride)&&stride>=width&&stride<=252&&stride%4===0)&&
      (!attribute||relative%4===0&&stride%4===0)&&
      relative+(a.count-1)*stride+width<=view.byteLength,offsetError);
    const prior=uses.get(a.bufferView);
    requireValue(!prior||prior.role===role&&(!attribute||prior.id===id||view.byteStride!==undefined),offsetError);
    uses.set(a.bufferView,{role,id});
    return {a,at:i=>start+relative+i*stride};
  }
  if(data.skins[0].inverseBindMatrices!==undefined){
    const a=accessors[data.skins[0].inverseBindMatrices],view=bufferViews[a.bufferView];
    uses.set(a.bufferView,{role:'bind'});
    const start=(view.byteOffset??0)+(a.byteOffset??0);
    for(let i=0;i<data.skins[0].joints.length;i++)for(let k=0;k<16;k++){
      const n=bin.getFloat32(start+64*i+4*k,true);
      requireValue(Number.isFinite(n)&&(k%4!==3||n===(k===15?1:0)),offsetError);
    }
  }
  return accessor;
}

function transformNode(parent,node){
  const {translation,scale,rotation}=local(node);
  const [x,y,z,w]=rotation,axis=Math.hypot(x,y,z);
  requireValue(Math.abs(axis*axis+w*w-1)<=1e-5&&rotation.every(n=>Math.abs(n)<=1)&&scale.every(n=>n>0),transform);
  let matrix=parent.translate(...translation);
  if(axis)matrix=matrix.rotateAxisAngle(x,y,z,2*Math.atan2(axis,w)*180/Math.PI);
  matrix=matrix.scale(...scale);
  requireValue(matrix.toFloat64Array().every(n=>Number.isFinite(n)&&Math.abs(n)<=1e7),transform);
  return matrix;
}

function staticTriangles(data,bin,parent){
  const {nodes,meshes=[],scenes,scene=0}=data;
  const read=reader(data,bin),vertices=[],triangles=[],ranges=[];
  const roots=scenes?scenes[scene].nodes:nodes.map((_,i)=>i).filter(i=>!parent.has(i));
  requireValue(new Set(roots).size===roots.length&&Array.isArray(meshes),shapeError);
  // Preserve the standalone, DOM-free skeleton reader for meshless GLBs.
  if(!nodes.some(node=>node.mesh!==undefined))return null;
  const pending=roots.map(id=>[id,new DOMMatrixReadOnly()]).reverse();
  // With skinning explicitly disabled this shows the static node hierarchy.
  // Do not reuse this matrix as a post-transform on a skinned vertex.
  while(pending.length){
    const [id,up]=pending.pop(),node=nodes[id];
    const world=transformNode(up,node);
    for(let i=(node.children?.length??0)-1;i>=0;i--)pending.push([node.children[i],world]);
    if(node.mesh===undefined)continue;
    requireValue(index(node.mesh,meshes)&&object(meshes[node.mesh]),shapeError);
    const mesh=meshes[node.mesh];
    requireValue(Array.isArray(mesh.primitives)&&mesh.primitives.length>0,shapeError);
    for(const [primitive,p] of mesh.primitives.entries()){
      requireValue(object(p)&&object(p.attributes),shapeError);
      if(p.mode!==undefined&&p.mode!==4)throw new Unsupported('TRIANGLES 방식만 지원합니다.');
      if(p.targets!==undefined||mesh.weights!==undefined||node.weights!==undefined)
        throw new Unsupported('모프 타깃이 포함된 메시입니다.');
      const {a,at}=read(p.attributes.POSITION,'attribute');
      requireValue(a.componentType===5126&&a.type==='VEC3'&&!a.normalized&&vector(a.min,3)&&vector(a.max,3),shapeError);
      if(vertices.length+a.count>16384||ranges.length>=256)
        throw new Unsupported('미리보기 한도는 정점 16,384개와 프리미티브 256개입니다.');
      const attrs=Object.entries(p.attributes);
      requireValue(attrs.length<=32,shapeError);
      for(const [key,ref] of attrs){
        const input=read(ref,'attribute').a;
        requireValue(input.count===a.count&&input.componentType!==5125&&input.type!=='MAT4',shapeError);
        if(key.startsWith('JOINTS_'))requireValue(input.type==='VEC4'&&[5121,5123].includes(input.componentType)&&!input.normalized,shapeError);
        if(key.startsWith('WEIGHTS_'))requireValue(input.type==='VEC4'&&
          (input.componentType===5126&&!input.normalized||[5121,5123].includes(input.componentType)&&input.normalized),shapeError);
      }
      if(node.skin!==undefined)requireValue(p.attributes.JOINTS_0!==undefined&&p.attributes.WEIGHTS_0!==undefined,shapeError);
      const first=vertices.length,min=[Infinity,Infinity,Infinity],max=[-Infinity,-Infinity,-Infinity];
      for(let i=0;i<a.count;i++){
        const pos=min.map((_,k)=>bin.getFloat32(at(i)+4*k,true));
        requireValue(pos.every(Number.isFinite),shapeError);
        pos.forEach((v,k)=>{min[k]=Math.min(min[k],v);max[k]=Math.max(max[k],v)});
        const [x,y,z]=pos,q=world.transformPoint({x,y,z});
        const point=[q.x,q.y,q.z];
        requireValue(point.every(n=>Number.isFinite(n)&&Math.abs(n)<=1e7),transform);
        vertices.push(point);
      }
      requireValue(min.every((v,i)=>v===Math.fround(a.min[i])&&max[i]===Math.fround(a.max[i])),shapeError);
      let count=a.count,lookup=i=>i;
      if(p.indices!==undefined){
        const ix=read(p.indices,'indices'),type=ix.a.componentType;
        requireValue([5121,5123,5125].includes(type)&&ix.a.type==='SCALAR'&&!ix.a.normalized,offsetError);
        count=ix.a.count;
        const limit=type===5121?255:type===5123?65535:4294967295;
        lookup=i=>{
          const at=ix.at(i),value=type===5121?bin.getUint8(at):type===5123?bin.getUint16(at,true):bin.getUint32(at,true);
          requireValue(value!==limit&&value<a.count,indexError);
          return value;
        };
      }
      requireValue(count%3===0,shapeError);
      if(triangles.length+count/3>16384)throw new Unsupported('삼각형 16,384개까지 미리볼 수 있습니다.');
      for(let i=0;i<count;i+=3)triangles.push([first+lookup(i),first+lookup(i+1),first+lookup(i+2)]);
      ranges.push({node:id,mesh:node.mesh,primitive,first,count:a.count,faces:count/3,skin:node.skin===0});
    }
  }
  return triangles.length?{vertices,triangles,ranges}:null;
}
export async function readGlbPreview(file,limit=256){
  requireValue(Number.isInteger(limit)&&limit>=1&&limit<=256,hierarchy);
  const {data,offset,size}=await readContainer(file);
  const {joints,parent,rotated}=skeleton(data,limit);
  let mesh=null,warning='';
  try{
    const bin=new DataView(await file.slice(offset,offset+size).arrayBuffer());
    mesh=staticTriangles(data,bin,parent);
    if(!mesh)warning='이 장면에 삼각형 메시가 없습니다.';
  }catch(e){
    if(!(e instanceof Unsupported))throw e;
    warning=e.message;
  }
  return {joints,mesh,warning,rotated,clips:data.animations?.length??0,materials:data.materials?.length??0};
}
export async function readRigGlb(file){return (await readGlbPreview(file)).joints}
