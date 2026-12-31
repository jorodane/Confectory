import * as THREE from './assets/three.module-0.160.1.js';

import './voxel-grid.js';
import './voxel-character-model.js';

const V=globalThis.ConfectoryVoxelModel;
// The cast signature and selections contain IDs and optional body settings. Keep the resolved
// geometry local to the projection, never on a Helper or its observation.
const projected=new WeakMap();
// Omit defaults so existing ID-only records round-trip unchanged. Never
// regenerate the selected parts from the new model or the body palette.
export function wardrobeDraft(config,base){
 const value={version:1,source:'wardrobe',equipment:config.equipment};
 if(config.model!==base.model)value.model=config.model;
 if(config.preset!==base.preset)value.preset=config.preset;
 const {skin,eyes,hair,dark,cloth,accent}=config.colors;
 const extra={hair,dark,cloth,accent};
 if(Object.keys(extra).some(k=>extra[k]!==base.colors[k]))value.baseColors=extra;
 if(skin!==base.colors.skin||eyes!==base.colors.eyes)value.colors={skin,eyes};
 return value;
}
export function wardrobeSelection(config,base){
 const value=wardrobeDraft(config,base);
 projected.set(value,config);
 return value;
}
export function wardrobeParts(helper,personal=[]){
 const base=V.createDefault(helper);
 const library=V.buildLibrary([base]);
 library.assets.push(...personal);
 const choices=new Map(library.assets.map(a=>[a.id,a]));
 function resolve(selection){
  if(selection?.source!=='wardrobe'||selection.version!==1)return null;
  const {model=base.model,colors}=selection;
  if(model!=='classic'&&model!=='slim')return null;
  const preset=selection.preset??base.preset;
  if(typeof preset!=='string'||!Object.hasOwn(V.palettes,preset))return null;
  const palette={...base.colors};
  if(selection.baseColors!==undefined){
   if(!exact(selection.baseColors,['hair','dark','cloth','accent']))return null;
   for(const [key,value] of Object.entries(selection.baseColors)){
    if(typeof value!=='string'||!/^#[a-f\d]{6}$/i.test(value))return null;
    palette[key]=value;
   }
  }
  if(colors!==undefined){
   if(!colors||typeof colors!=='object'||Object.keys(colors).length!==2)return null;
   for(const key of ['skin','eyes']){
    if(typeof colors[key]!=='string'||!/^#[a-f\d]{6}$/i.test(colors[key]))return null;
    palette[key]=colors[key];
   }
  }
  const equipment={},assets=[];
  for(const slot of V.slots){
   const id=selection.equipment?.[slot];
   if(id!==null){
    const asset=choices.get(id);
    if(!asset||asset.slot!==slot)return null;
    assets.push(asset);
   }
   equipment[slot]=id;
  }
  return V.normalize({...base,preset,model,colors:palette,assets,equipment},helper);
 }
 return {base,library,resolve};
}


const faceData=[{n:[1,0,0],v:[[1,0,1],[1,0,0],[1,1,1],[1,1,0]]},{n:[-1,0,0],v:[[0,0,0],[0,0,1],[0,1,0],[0,1,1]]},{n:[0,1,0],v:[[0,1,1],[1,1,1],[0,1,0],[1,1,0]]},{n:[0,-1,0],v:[[0,0,0],[1,0,0],[0,0,1],[1,0,1]]},{n:[0,0,1],v:[[0,0,1],[1,0,1],[0,1,1],[1,1,1]]},{n:[0,0,-1],v:[[1,0,0],[0,0,0],[1,1,0],[0,1,0]]}];
// Emit only the exposed faces of solid cells. Every joint uses a vertex-colored
// mesh without image textures; the same cells remain editable in the wardrobe.
function voxelGeometry(cells,bone){
 const occupied=new Set(cells.map(c=>c.value[0])),positions=[],normals=[],colors=[],indices=[],faces=[],shade=new THREE.Color(),inks=new Map();
 for(const entry of cells){const [key,color]=entry.value,p=V.decode(key);if(!inks.has(color)){shade.setHex(color);inks.set(color,[shade.r,shade.g,shade.b])}const ink=inks.get(color);for(const face of faceData){const [dx,dy,dz]=face.n,neighbor=V.encode(bone,p.x+dx,p.y+dy,p.z+dz);if(neighbor!==null&&occupied.has(neighbor))continue;const offset=positions.length/3;for(const vertex of face.v){positions.push((p.x+vertex[0])*V.unit,(p.y+vertex[1])*V.unit,(p.z+vertex[2])*V.unit);normals.push(...face.n);colors.push(...ink)}indices.push(offset,offset+1,offset+2,offset+2,offset+1,offset+3);faces.push(entry,entry)}}
 const geometry=new THREE.BufferGeometry();geometry.setAttribute('position',new THREE.Float32BufferAttribute(positions,3));geometry.setAttribute('normal',new THREE.Float32BufferAttribute(normals,3));geometry.setAttribute('color',new THREE.Float32BufferAttribute(colors,3));geometry.setIndex(indices);geometry.computeBoundingSphere();geometry.userData.voxelFaces=faces;return geometry;
}
function createVoxelCharacter(helper={},saved,{editingAsset=null}={}){
 const config=V.effective(helper,saved),group=new THREE.Group(),body=new THREE.Group(),head=new THREE.Group(),limbs=[],elbows=[],knees=[],joints={head,torso:body},geometries=[],meshes=[],material=new THREE.MeshLambertMaterial({vertexColors:true});let disposed=false;group.add(body);head.position.y=24*V.unit;body.add(head);const arm=config.model==='slim'?3:4;
 for(const [side,x]of [['right',-(4+arm/2)],['left',4+arm/2]]){const limb=new THREE.Group(),elbow=new THREE.Group();limb.position.set((x-(arm===3?.5:0))*V.unit,24*V.unit,0);elbow.position.y=-6*V.unit;body.add(limb);limb.add(elbow);joints[side+'Arm']=limb;joints[side+'Forearm']=elbow;limbs.push(limb);elbows.push(elbow)}
 for(const [side,x]of [['right',-2],['left',2]]){const limb=new THREE.Group(),knee=new THREE.Group();limb.position.set(x*V.unit,12*V.unit,0);knee.position.y=-6*V.unit;body.add(limb);limb.add(knee);joints[side+'Thigh']=limb;joints[side+'Shin']=knee;limbs.push(limb);knees.push(knee)}
 const cells=V.compose(config,editingAsset?{onlySlot:editingAsset.slot,asset:editingAsset}:{});for(const bone of V.bones){const local=cells.filter(c=>V.decode(c.value[0]).bone===bone);if(!local.length)continue;const geometry=voxelGeometry(local,bone),mesh=new THREE.Mesh(geometry,material);mesh.name='voxel-joint-'+bone;mesh.userData.voxelBone=bone;joints[bone].add(mesh);geometries.push(geometry);meshes.push(mesh)}
 return {group,body,head,limbs,elbows,knees,joints,meshes,outer:[],details:[],color:config.colors.accent,config,dispose(){if(disposed)return;disposed=true;for(const g of geometries)g.dispose();material.dispose()}};
}

const clamp=(n,a,b)=>Math.max(a,Math.min(b,n));
const safeColor=(value,fallback)=>/^#[a-f\d]{6}$/i.test(value||'')?value:fallback;
const hash=value=>[...String(value)].reduce((n,c)=>(n*31+c.charCodeAt(0))>>>0,0);
const palettes={
 lumi:{skin:'#edc7b4',hair:'#e1edf0',eyes:'#70b8ca',cloth:'#edf4f4',accent:'#83d7e5',dark:'#586781'},
 tori:{skin:'#e3b794',hair:'#80553e',eyes:'#a9bb75',cloth:'#cfb781',accent:'#e5bd6b',dark:'#544739'},
 vex:{skin:'#d6aa91',hair:'#2c2c3b',eyes:'#c88d88',cloth:'#4b475d',accent:'#ad8eaf',dark:'#252333'},
 frost:{skin:'#f0d4cd',hair:'#eef5fd',eyes:'#98bde9',cloth:'#f1f5fb',accent:'#8ee1e8',dark:'#8a9ac1'},
 obsidian:{skin:'#e6c2ba',hair:'#242333',eyes:'#b5a1cb',cloth:'#302e43',accent:'#8e7d9d',dark:'#191923'},
 forest:{skin:'#e5bd98',hair:'#5a483c',eyes:'#8aae77',cloth:'#6e8871',accent:'#d7ba79',dark:'#3c4d45'}
};
const presetStyles={lumi:['long','jacket','ribbon'],tori:['short','uniform','glasses'],vex:['short','jacket','none'],frost:['twin','robe','ribbon'],obsidian:['long','robe','horns'],forest:['short','hoodie','ears']};
const colorNames={skin:'피부',hair:'머리카락',eyes:'눈',cloth:'의상',accent:'포인트',dark:'그림자·신발'};
const texBoxes={head:[0,0,8,8,8],body:[16,16,8,12,4],rightArm:[40,16,4,12,4],leftArm:[32,48,4,12,4],rightLeg:[0,16,4,12,4],leftLeg:[16,48,4,12,4],hat:[32,0,8,8,8],jacket:[16,32,8,12,4],rightSleeve:[40,32,4,12,4],leftSleeve:[48,48,4,12,4],rightPants:[0,32,4,12,4],leftPants:[0,48,4,12,4]};
function textureBox(name,model){const box=texBoxes[name];return model==='slim'&&/Arm|Sleeve/.test(name)?[box[0],box[1],3,12,4]:box}
function faces(box){const [u,v,w,h,d]=box;return {right:[u,v+d,d,h],front:[u+d,v+d,w,h],left:[u+d+w,v+d,d,h],back:[u+d+w+d,v+d,w,h],top:[u+d,v,w,d],bottom:[u+d+w,v,w,d]}}
const skinParts=Object.keys(texBoxes),faceOrder=['left','right','top','bottom','front','back'],atlasColumns=8,atlasCell=16,atlasPadding=2,atlasWidth=atlasColumns*atlasCell,atlasHeight=Math.ceil(skinParts.length*6/atlasColumns)*atlasCell;
function atlasFace(part,index){const cell=skinParts.indexOf(part)*6+index;return {x:cell%atlasColumns*atlasCell,y:Math.floor(cell/atlasColumns)*atlasCell}}
function drawSkinAtlas(canvas,image,model){
 // Extrude every face's edge texels into a separate cell. Multisample edge
 // fragments can then sample past the face without picking up scalp/skin.
 // This atlas is only for rendering; imported and exported PNGs stay intact.
 const scale=image.width===128?2:1,source=document.createElement('canvas');source.width=source.height=64*scale;const ctx=source.getContext('2d');ctx.imageSmoothingEnabled=false;ctx.drawImage(image,0,0,source.width,source.height);const pixels=ctx.getImageData(0,0,source.width,source.height).data;
 canvas.width=atlasWidth*scale;canvas.height=atlasHeight*scale;const target=canvas.getContext('2d'),output=target.createImageData(canvas.width,canvas.height),data=output.data,cellSize=atlasCell*scale,padding=atlasPadding*scale;
 for(const part of skinParts){const regions=faces(textureBox(part,model));faceOrder.forEach((side,index)=>{const [sx,sy,w,h]=regions[side],tile=atlasFace(part,index);for(let y=0;y<cellSize;y++)for(let x=0;x<cellSize;x++){const sourceX=sx*scale+clamp(x-padding,0,w*scale-1),sourceY=sy*scale+clamp(y-padding,0,h*scale-1),from=(sourceY*source.width+sourceX)*4,to=((tile.y*scale+y)*canvas.width+tile.x*scale+x)*4;data[to]=pixels[from];data[to+1]=pixels[from+1];data[to+2]=pixels[from+2];data[to+3]=pixels[from+3]}})}
 target.putImageData(output,0,0);
}
function shade(hex,amount){const c=new THREE.Color(hex);c.multiplyScalar(amount);return '#'+c.getHexString(THREE.SRGBColorSpace)}
export function defaultCharacter(helper={}){
 const image=String(helper.image||''),preset=helper.id==='a'||image.includes('tori')?'tori':helper.id==='b'||image.includes('vex')?'vex':'lumi';
 const [hairStyle,outfit,accessory]=presetStyles[preset];
 return {version:1,source:'generated',model:'classic',preset,colors:{...palettes[preset]},hairStyle,outfit,accessory,variant:hash(helper.id||helper.name||'helper')%97,showOuter:true,showDetails:true};
}
function normalize(value,helper){const base=defaultCharacter(helper),next={...base,...value};next.colors=Object.fromEntries(Object.entries(base.colors).map(([key,color])=>[key,safeColor(value?.colors?.[key],color)]));next.model=next.model==='slim'?'slim':'classic';next.variant=Number.isFinite(next.variant)?next.variant:0;next.showOuter=next.showOuter!==false;next.showDetails=next.showDetails!==false;return next}

export function generateSkin(value,helper){
 const config=normalize(value,helper),c=document.createElement('canvas');c.width=c.height=64;const ctx=c.getContext('2d'),p=config.colors,variant=config.variant;
 const rect=(box,x,y,w,h,color)=>{const [u,v]=box;ctx.fillStyle=color;ctx.fillRect(u+x,v+y,w,h)};
 const fill=(name,color)=>{const f=faces(textureBox(name,config.model));for(const [side,box] of Object.entries(f)){rect(box,0,0,box[2],box[3],shade(color,side==='top'?1.05:side==='right'?.83:side==='back'?.91:1));}return f};
 const noise=(box,color,count=8)=>{for(let i=0;i<count;i++){const x=(i*7+variant*3)%box[2],y=(i*3+variant)%box[3];rect(box,x,y,1,1,color)}};
 const head=fill('head',p.skin);for(const side of ['top','back'])rect(head[side],0,0,8,8,p.hair);
 for(const side of ['left','right']){rect(head[side],0,0,8,3,p.hair);rect(head[side],0,0,2,7,p.hair)}
 rect(head.front,0,0,8,2,p.hair);rect(head.front,variant%2?1:5,1,2,2,p.hair);
 for(const x of [1,5]){rect(head.front,x,4,2,2,'#f5f0eb');rect(head.front,x+1,4,1,2,p.eyes);rect(head.front,x+1,4,1,1,shade(p.eyes,.56));rect(head.front,x,3,2,1,shade(p.hair,.85));}
 rect(head.front,3,7,2,1,shade(p.skin,.79));rect(head.front,0,6,1,1,shade(p.skin,.94));rect(head.front,7,6,1,1,shade(p.skin,.94));
 const body=fill('body',p.cloth);for(const side of ['front','back']){noise(body[side],shade(p.cloth,.96),7);rect(body[side],0,10,8,2,p.dark);rect(body[side],3,0,2,1,p.skin)}
 rect(body.front,3,1,2,9,p.accent);rect(body.front,3,10,2,1,p.accent);rect(body.front,0,2,2,1,shade(p.accent,.9));rect(body.front,6,2,2,1,shade(p.accent,.9));
 for(const name of ['rightArm','leftArm']){const arm=fill(name,p.cloth);for(const [side,box] of Object.entries(arm)){if(!['top','bottom'].includes(side)){rect(box,0,9,box[2],1,p.accent);rect(box,0,10,box[2],2,p.skin)}else if(side==='bottom')rect(box,0,0,box[2],box[3],p.skin)}}
 for(const name of ['rightLeg','leftLeg']){const leg=fill(name,p.dark);for(const [side,box] of Object.entries(leg)){if(!['top','bottom'].includes(side)){rect(box,0,0,4,8,shade(p.cloth,.72));rect(box,0,8,4,1,p.accent);rect(box,0,11,4,1,shade(p.dark,.8));if(side==='front')rect(box,name==='rightLeg'?3:0,1,1,7,shade(p.accent,.78))}}}
 // Transparent overlays use the standard 64 × 64 second-layer UV areas.
 const hat=faces(texBoxes.hat);for(const side of ['top','back','left','right']){const box=hat[side];rect(box,0,0,box[2],box[3],p.hair);noise(box,shade(p.hair,1.09),10)}
 rect(hat.front,0,0,8,2,p.hair);rect(hat.front,0,2,1,4,p.hair);rect(hat.front,7,2,1,4,p.hair);for(let x=1;x<7;x++)if((x+variant)%3!==0)rect(hat.front,x,2,1,1+(x+variant)%2,p.hair);
 const jacket=faces(texBoxes.jacket);for(const side of ['back','left','right']){const b=jacket[side];rect(b,0,0,b[2],b[3],shade(p.cloth,1.025));noise(b,shade(p.cloth,.94))}
 for(const x of [0,5]){rect(jacket.front,x,1,3,10,p.cloth);rect(jacket.front,x===0?2:5,2,1,8,p.accent)}
 rect(jacket.front,0,1,2,2,p.accent);rect(jacket.front,6,1,2,2,p.accent);if(config.outfit==='uniform'){for(const y of [4,7,9])rect(jacket.front,4,y,1,1,p.accent)}
 if(config.outfit==='hoodie'){rect(jacket.front,1,0,6,2,p.accent);rect(jacket.front,2,7,4,3,shade(p.cloth,.86));rect(hat.front,0,0,8,1,p.accent)}
 for(const name of ['rightSleeve','leftSleeve']){const sleeve=faces(textureBox(name,config.model));for(const [side,b] of Object.entries(sleeve)){if(side==='bottom')continue;rect(b,0,0,b[2],side==='top'?b[3]:10,p.cloth);if(side!=='top'){rect(b,0,8,b[2],2,p.accent);rect(b,0,1,1,6,shade(p.cloth,1.08))}}}
 for(const name of ['rightPants','leftPants']){const pants=faces(texBoxes[name]);for(const side of ['front','back','left','right']){const b=pants[side];rect(b,0,9,4,2,p.dark);rect(b,0,8,4,1,p.accent)}}
 return {...config,source:'generated',skin:c.toDataURL('image/png'),width:64,height:64};
}

function skinGeometry(part,model,w,h,d,segment){
 const geometry=new THREE.BoxGeometry(w,h,d),uv=geometry.attributes.uv,regions=faces(textureBox(part,model));
 faceOrder.forEach((side,index)=>{const tile=atlasFace(part,index),[, ,rw,faceHeight]=regions[side],vertical=segment&& !['top','bottom'].includes(side),rh=vertical?segment.length:faceHeight,x=tile.x+atlasPadding,y=tile.y+atlasPadding+(vertical?segment.start:0),u0=x/atlasWidth,u1=(x+rw)/atlasWidth,v0=1-y/atlasHeight,v1=1-(y+rh)/atlasHeight;uv.setXY(index*4,u0,v0);uv.setXY(index*4+1,u1,v0);uv.setXY(index*4+2,u0,v1);uv.setXY(index*4+3,u1,v1)});uv.needsUpdate=true;return geometry;
}

export function createCharacter(helper={},saved){
 // V1 textured characters stay on the original path until explicitly equipped.
 const configV2=saved?.source==='wardrobe'?(projected.get(saved)??wardrobeParts(helper).resolve(saved)):saved?.version===2?V.normalize(saved,helper):null;
 if(configV2)return createVoxelCharacter(helper,configV2);
 if(saved?.source==='wardrobe')saved=undefined;
 const config=normalize(saved||helper.voxelCharacter,helper),data=/^data:image\/png;base64,[A-Za-z\d+/=]+$/.test(config.skin||'')?config:generateSkin(config,helper);
 const pixelScale=data.width===128?2:1,canvas=document.createElement('canvas');canvas.width=atlasWidth*pixelScale;canvas.height=atlasHeight*pixelScale;const ctx=canvas.getContext('2d');ctx.fillStyle=data.colors.cloth;ctx.fillRect(0,0,canvas.width,canvas.height);
 const texture=new THREE.CanvasTexture(canvas);texture.magFilter=texture.minFilter=THREE.NearestFilter;texture.generateMipmaps=false;texture.colorSpace=THREE.SRGBColorSpace;
 const image=new Image();let disposed=false;image.onload=()=>{if(disposed)return;const width=canvas.width,height=canvas.height;drawSkinAtlas(canvas,image,data.model);if(canvas.width!==width||canvas.height!==height)texture.dispose();texture.needsUpdate=true};image.src=data.skin;
 const baseMaterial=new THREE.MeshLambertMaterial({map:texture,alphaTest:.5}),outerMaterial=new THREE.MeshLambertMaterial({map:texture,alphaTest:.5,side:THREE.DoubleSide}),materials=[baseMaterial,outerMaterial],geometries=[],group=new THREE.Group(),body=new THREE.Group(),limbs=[],elbows=[],knees=[],outer=[],details=[];group.add(body);
 const unit=.07,arm=data.model==='slim'?3:4;
 const add=(parent,name,x,y,z,w,h,d,overlay=false,segment=null)=>{const geometry=skinGeometry(name,data.model,w*unit,h*unit,d*unit,segment);geometries.push(geometry);const mesh=new THREE.Mesh(geometry,overlay?outerMaterial:baseMaterial);mesh.position.set(x*unit,y*unit,z*unit);parent.add(mesh);if(overlay)outer.push(mesh);return mesh};
 const hairSize=9.6,head=new THREE.Group(); // Pivot at the neck so looking around does not turn the torso.
 head.position.y=24*unit;body.add(head);
 add(head,'head',0,4,0,8,8,8);add(head,'hat',0,4,0,hairSize,hairSize,hairSize,true);add(body,'body',0,18,0,8,12,4);add(body,'jacket',0,18,0,8.6,12.6,4.6,true);
 for(const [side,x] of [['right',-(4+arm/2)],['left',4+arm/2]]){const limb=new THREE.Group(),elbow=new THREE.Group();limb.position.set(x*unit,24*unit,0);elbow.position.y=-6*unit;body.add(limb);limb.add(elbow);add(limb,side+'Arm',0,-3,0,arm,6,4,false,{start:0,length:6});add(elbow,side+'Arm',0,-3,0,arm,6,4,false,{start:6,length:6});add(limb,side+'Sleeve',0,-3,0,arm+.5,6.12,4.5,true,{start:0,length:6});add(elbow,side+'Sleeve',0,-3,0,arm+.5,6.12,4.5,true,{start:6,length:6});limbs.push(limb);elbows.push(elbow)}
 for(const [side,x] of [['right',-2],['left',2]]){const limb=new THREE.Group(),knee=new THREE.Group();limb.position.set(x*unit,12*unit,0);knee.position.y=-6*unit;body.add(limb);limb.add(knee);add(limb,side+'Leg',0,-3,0,4,6,4,false,{start:0,length:6});add(knee,side+'Leg',0,-3,0,4,6,4,false,{start:6,length:6});add(limb,side+'Pants',0,-3,0,4.5,6.12,4.5,true,{start:0,length:6});add(knee,side+'Pants',0,-3,0,4.5,6.12,4.5,true,{start:6,length:6});limbs.push(limb);knees.push(knee)}
 const detailMaterials=new Map(),pixelGeometry=new THREE.BoxGeometry(1,1,1);geometries.push(pixelGeometry);
 const pixel=(parent,x,y,z,w,h,d,color)=>{if(!detailMaterials.has(color)){const material=new THREE.MeshLambertMaterial({color});detailMaterials.set(color,material);materials.push(material)}const mesh=new THREE.Mesh(pixelGeometry,detailMaterials.get(color));mesh.position.set(x*unit,y*unit,z*unit);mesh.scale.set(w*unit,h*unit,d*unit);parent.add(mesh);details.push(mesh);return mesh};
 const p=data.colors;
 if(data.source==='generated'){
  if(['long','twin'].includes(data.hairStyle)){for(const s of [-1,1]){pixel(body,s*4,21.5,-2.7,2,10,2,p.hair);pixel(body,s*4,16.5,-2.7,1.7,2,1.8,shade(p.hair,.9));if(data.hairStyle==='twin'){pixel(head,s*5.2,1,-2.5,2,3,2,p.accent);pixel(body,s*5.5,20,-2.5,2.5,8,2.5,p.hair)}}pixel(head,0,-2,-4,6,8,1,p.hair)}
  if(data.outfit==='robe'){for(let i=0;i<2;i++){const limb=limbs[2+i],knee=knees[i],sign=i===0?-1:1;pixel(limb,sign*.3,-3,-.1,4.8,6,5,p.cloth);pixel(knee,sign*.3,-3,-.1,4.9,1,5.1,p.accent);pixel(limb,sign*2.2,-3,.1,.6,5,5.2,shade(p.cloth,.9))}}
  if(data.accessory==='ears')for(const s of [-1,1]){pixel(head,s*3.3,9.5,0,2.5,3,2,p.hair);pixel(head,s*3.3,11.3,0,1.5,1,1.5,p.hair);pixel(head,s*3.3,9.5,1.05,1.3,1.8,.2,p.accent)}
  if(data.accessory==='horns')for(const s of [-1,1]){pixel(head,s*4,8.5,-1,2,2,2,p.accent);pixel(head,s*4.8,10,-1,1.4,2,1.4,shade(p.accent,1.1));pixel(head,s*4.2,11.3,-1,1,1,1,p.accent)}
  if(data.accessory==='ribbon')for(const s of [-1,1]){pixel(head,s*4.3,6.5,.5,1.8,2.3,2,p.accent);pixel(head,s*4.3,4.6,1,1,1.5,1,p.accent);pixel(head,s*3.2,8.5,-1,1.5,1,2.2,shade(p.accent,1.15))}
  if(data.accessory==='glasses'){const z=hairSize/2+.35;for(const s of [-1,1]){for(const y of [3,5])pixel(head,s*2,y,z,3,.4,.4,p.dark);for(const x of [s*2-1.4,s*2+1.4])pixel(head,x,4,z,.4,2,.4,p.dark)}pixel(head,0,4,z,1.2,.4,.4,p.dark)}
 }
 outer.forEach(mesh=>mesh.visible=data.showOuter);details.forEach(mesh=>mesh.visible=data.showDetails);
 return {group,body,head,limbs,elbows,knees,outer,details,color:p.accent,config:data,dispose(){if(disposed)return;disposed=true;image.onload=null;for(const g of geometries)g.dispose();for(const m of materials)m.dispose();texture.dispose()}};
}

function previewPose(actor,pose,time,idleOffset=0){
 const a=actor,stride=pose==='walk'?Math.sin(time*.007):0;
 a.group.position.y=pose==='sit'?-.275:0;
 a.limbs[0].rotation.x=stride*.24;a.limbs[1].rotation.x=-stride*.24;
 a.limbs[2].rotation.x=-stride*.6;a.limbs[3].rotation.x=stride*.6;
 a.elbows[0].rotation.x=a.elbows[1].rotation.x=-.13;
 a.knees[0].rotation.x=a.knees[1].rotation.x=0;
 if(pose==='work'){
  const motion=Math.sin(time*.013);
  a.limbs[0].rotation.x=-.22+motion*.05;a.limbs[1].rotation.x=-.45-motion*.08;
  a.elbows[1].rotation.x=-.55-motion*.12;
 }
 if(pose==='sit'){
  a.limbs[2].rotation.x=a.limbs[3].rotation.x=-1.25;
  a.knees[0].rotation.x=a.knees[1].rotation.x=1.1;
 }
 a.body.position.y=pose==='walk'?Math.abs(stride)*.025:idleOffset;
}

export class CharacterPreview{
 constructor(host,helper){
  this.host=host;this.helper=helper;this.disposed=false;this.visible=true;this.pose='idle';this.yaw=-.18;this.pitch=.2;this.zoom=1;this.frame=0;this.events=new AbortController();this.scene=new THREE.Scene();this.scene.background=new THREE.Color('#202327');this.camera=new THREE.OrthographicCamera(-1.4,1.4,1.6,-1.6,.1,30);
  this.canvas=document.createElement('canvas');this.canvas.tabIndex=0;this.canvas.setAttribute('aria-label','복셀 캐릭터 3D 미리보기. 드래그 또는 좌우 화살표로 회전합니다.');host.append(this.canvas);
  this.renderer=new THREE.WebGLRenderer({canvas:this.canvas,antialias:true,powerPreference:'low-power'});this.renderer.setPixelRatio(Math.min(devicePixelRatio||1,1.5));this.renderer.outputColorSpace=THREE.SRGBColorSpace;this.scene.add(new THREE.HemisphereLight('#fff5ea','#697181',2.2));const light=new THREE.DirectionalLight('#fff2d6',2.3);light.position.set(-3,6,5);this.scene.add(light);
  this.floorGeometry=new THREE.CylinderGeometry(.88,.88,.08,48);this.floorMaterial=new THREE.MeshLambertMaterial({color:'#394044'});const floor=new THREE.Mesh(this.floorGeometry,this.floorMaterial);floor.position.y=-.09;this.scene.add(floor);
  const signal=this.events.signal;let drag=null;this.canvas.addEventListener('pointerdown',event=>{if(event.button!==0)return;event.preventDefault();this.canvas.focus({preventScroll:true});this.canvas.setPointerCapture(event.pointerId);drag={id:event.pointerId,x:event.clientX,y:event.clientY,yaw:this.yaw,pitch:this.pitch}},{signal});this.canvas.addEventListener('pointermove',event=>{if(!drag||event.pointerId!==drag.id)return;this.yaw=drag.yaw+(event.clientX-drag.x)*.012;this.pitch=clamp(drag.pitch+(event.clientY-drag.y)*.005,-.15,.75)},{signal});for(const type of ['pointerup','pointercancel','lostpointercapture'])this.canvas.addEventListener(type,event=>{if(drag?.id===event.pointerId)drag=null},{signal});this.canvas.addEventListener('wheel',event=>{event.preventDefault();this.zoom=clamp(this.zoom*Math.exp(-event.deltaY*.001),.6,1.6);this.resize()},{passive:false,signal});this.canvas.addEventListener('keydown',event=>{if(['ArrowLeft','ArrowRight'].includes(event.key)){event.preventDefault();this.yaw+=(event.key==='ArrowLeft'?-1:1)*Math.PI/8}},{signal});
  this.observer=new ResizeObserver(()=>this.resize());this.observer.observe(host);this.intersection=new IntersectionObserver(entries=>{this.visible=entries[0].isIntersecting;if(this.visible)this.start();else this.stop()});this.intersection.observe(host);document.addEventListener('visibilitychange',()=>{if(document.hidden)this.stop();else this.start()},{signal});this.resize();this.start();
 }
 set(config){const old=this.actor;this.actor=createCharacter(this.helper,config);if(old){this.scene.remove(old.group);old.dispose()}this.scene.add(this.actor.group);this.render(performance.now())}
 resize(){const w=this.host.clientWidth,h=this.host.clientHeight;if(!w||!h)return;this.renderer.setSize(w,h,false);this.camera.left=-1.65*w/h;this.camera.right=1.65*w/h;this.camera.top=1.65;this.camera.bottom=-1.65;this.camera.zoom=this.zoom;this.camera.updateProjectionMatrix()}
 turn(yaw){this.yaw=yaw;this.pitch=.15;this.centered=true}
 render(time){if(!this.actor||this.disposed)return;this.actor.group.rotation.y=this.yaw;previewPose(this.actor,this.pose,time,Math.sin(time*.002)*.008);this.camera.position.set(this.centered?0:1.2,2.05+this.pitch*3,6);this.camera.lookAt(0,1.2,0);this.renderer.render(this.scene,this.camera)}
 start(){if(this.frame||this.disposed||!this.visible||document.hidden)return;let last=0;const tick=t=>{this.frame=0;if(this.disposed||!this.visible||document.hidden)return;if(t-last>1000/30){this.render(t);last=t}this.frame=requestAnimationFrame(tick)};this.frame=requestAnimationFrame(tick)}
 stop(){cancelAnimationFrame(this.frame);this.frame=0}
 dispose(){if(this.disposed)return;this.disposed=true;this.stop();this.events.abort();this.observer?.disconnect();this.intersection?.disconnect();this.actor?.dispose();this.floorGeometry.dispose();this.floorMaterial.dispose();this.renderer.dispose();this.renderer.forceContextLoss();this.canvas.remove()}
}

async function importSkin(file){
 if(file.size>2*1024*1024)throw new Error('PNG 파일은 2MB 이하로 넣어 주십시오.');
 const bytes=new Uint8Array(await file.slice(0,8).arrayBuffer());if([137,80,78,71,13,10,26,10].some((n,i)=>bytes[i]!==n))throw new Error('마크 스킨 형식의 PNG 파일을 선택해 주십시오.');
 const bitmap=await createImageBitmap(file);try{if(![64,128].includes(bitmap.width)||bitmap.width!==bitmap.height)throw new Error('64×64 또는 128×128 PNG 스킨을 선택해 주십시오.');const canvas=document.createElement('canvas');canvas.width=canvas.height=bitmap.width;const ctx=canvas.getContext('2d');ctx.drawImage(bitmap,0,0);return {skin:canvas.toDataURL('image/png'),width:bitmap.width,height:bitmap.height}}finally{bitmap.close()}
}

export function mountCharacterEditor(host,{helper={},portrait=()=>helper.image}={}){
 let draft=helper.voxelCharacter?normalize(structuredClone(helper.voxelCharacter),helper):null,design=normalize(draft,helper),preview=null,disposed=false,importing=false;
 const htmlOptions=(items,current)=>items.map(([key,name])=>'<option value="'+key+'"'+(key===current?' selected':'')+'>'+name+'</option>').join('');
 host.classList.add('helper-voxel-section');host.innerHTML=`<header><div><h3>복셀 캐릭터</h3><p>픽셀 스킨에 머리카락과 의상을 겹쳐 나만의 도우미를 만듭니다.</p></div><span class="voxel-skin-badge">기본 + 외피</span></header><div class="voxel-editor-grid"><div class="voxel-preview-panel"><div class="voxel-character-preview"></div><div class="voxel-preview-actions"><button type="button" data-voxel-turn="0" aria-label="캐릭터 앞모습">앞</button><button type="button" data-voxel-turn="3.141592653589793" aria-label="캐릭터 뒷모습">뒤</button><label><span class="sr-only">미리보기 동작</span><select data-voxel-pose aria-label="미리보기 동작"><option value="idle">대기</option><option value="walk">걷기</option><option value="work">작업</option></select></label></div><small>드래그로 회전 · 휠로 확대</small></div><div class="voxel-design"><div class="voxel-fields"><label>스타일<select data-voxel-field="preset">${htmlOptions([['lumi','도우미 · 루미'],['tori','도우미 · 토리'],['vex','도우미 · 벡스'],['frost','서리빛'],['obsidian','흑요석'],['forest','숲의 모험가']],design.preset)}</select></label><label>체형<select data-voxel-model>${htmlOptions([['classic','기본 · 4픽셀 팔'],['slim','슬림 · 3픽셀 팔']],design.model)}</select></label><label>머리<select data-voxel-field="hairStyle">${htmlOptions([['short','짧은 머리'],['long','긴 머리'],['twin','트윈테일']],design.hairStyle)}</select></label><label>의상<select data-voxel-field="outfit">${htmlOptions([['jacket','재킷'],['robe','롱 코트'],['uniform','유니폼'],['hoodie','후디']],design.outfit)}</select></label><label>입체 장식<select data-voxel-field="accessory">${htmlOptions([['none','없음'],['ribbon','리본'],['ears','동물 귀'],['horns','뿔'],['glasses','안경']],design.accessory)}</select></label></div><div class="voxel-colors">${Object.entries(colorNames).map(([key,label])=>'<label><input type="color" data-voxel-color="'+key+'" aria-label="복셀 '+label+' 색상" value="'+design.colors[key]+'"><span>'+label+'</span></label>').join('')}</div><div class="voxel-layer-options"><label><input type="checkbox" data-voxel-outer ${design.showOuter?'checked':''}> 외피 레이어</label><label><input type="checkbox" data-voxel-details ${design.showDetails?'checked':''}> 입체 장식</label></div><div class="voxel-generate-actions"><button type="button" class="primary" data-voxel-generate>${draft?'다시 생성':'캐릭터 생성'}</button><button type="button" data-voxel-portrait>도우미 색상 가져오기</button></div><div class="voxel-file-actions"><button type="button" data-voxel-import>PNG 가져오기</button><button type="button" data-voxel-export>스킨 PNG 내보내기</button><input type="file" data-voxel-file accept="image/png,.png" hidden></div><p class="voxel-status" data-voxel-status role="status"></p><p class="voxel-error" data-voxel-error role="alert" hidden></p></div></div><footer>확정하면 작업실 캐릭터에도 적용됩니다. PNG는 64×64·128×128을 지원하며, 입체 장식은 도우미 설정에 함께 저장됩니다.</footer>`;
 const area=host.querySelector('.voxel-character-preview'),error=host.querySelector('[data-voxel-error]'),status=host.querySelector('[data-voxel-status]');
 const fail=message=>{error.textContent=message;error.hidden=false};
 try{preview=new CharacterPreview(area,helper)}catch{area.replaceChildren();area.classList.add('voxel-preview-fallback');area.innerHTML='<img alt="복셀 캐릭터 스킨 펼침도"><small>이 환경에서는 스킨 펼침도로 미리 볼 수 있습니다.</small>'}
 const value=()=>draft||generateSkin(design,helper);
 const paint=()=>{if(disposed)return;const config=value();if(preview)preview.set(config);else area.querySelector('img').src=config.skin;status.textContent=draft?(draft.source==='png'?'가져온 스킨':'맞춤 캐릭터')+' · '+(config.width||64)+'×'+(config.height||64)+' · '+(config.model==='slim'?'슬림':'기본'):'기본 캐릭터 · 생성해서 꾸밀 수 있습니다';host.querySelector('[data-voxel-generate]').textContent=draft?'다시 생성':'캐릭터 생성';error.hidden=true};
 const fields=()=>{for(const select of host.querySelectorAll('[data-voxel-field]'))select.value=design[select.dataset.voxelField];for(const input of host.querySelectorAll('[data-voxel-color]'))input.value=design.colors[input.dataset.voxelColor];host.querySelector('[data-voxel-model]').value=design.model};
 const generate=(variation=false)=>{if(importing)return;if(variation)design.variant++;draft=generateSkin(design,helper);paint()};
 host.querySelectorAll('[data-voxel-field]').forEach(select=>select.onchange=()=>{design[select.dataset.voxelField]=select.value;if(select.dataset.voxelField==='preset'){design.colors={...palettes[select.value]};[design.hairStyle,design.outfit,design.accessory]=presetStyles[select.value];fields()}generate()});
 host.querySelector('[data-voxel-model]').onchange=event=>{design.model=event.target.value;if(draft?.source==='png'){draft.model=design.model;paint()}else generate()};host.querySelectorAll('[data-voxel-color]').forEach(input=>input.oninput=()=>{design.colors[input.dataset.voxelColor]=input.value;generate()});
 for(const [key,field] of [['outer','showOuter'],['details','showDetails']])host.querySelector('[data-voxel-'+key+']').onchange=event=>{design[field]=event.target.checked;draft={...value(),[field]:event.target.checked};paint()};
 host.querySelector('[data-voxel-generate]').onclick=()=>generate(true);
 host.querySelector('[data-voxel-portrait]').onclick=async event=>{const button=event.currentTarget;button.disabled=true;try{const url=portrait();const known=Object.keys(palettes).find(key=>['lumi','tori','vex'].includes(key)&&String(url).includes(key));if(known){design.colors={...palettes[known]};design.preset=known;[design.hairStyle,design.outfit,design.accessory]=presetStyles[known]}else{const img=new Image();img.src=url||helper.image||'assets/lumi.png';await img.decode();if(disposed)return;const c=document.createElement('canvas');c.width=c.height=24;const ctx=c.getContext('2d');ctx.drawImage(img,0,0,24,24);const data=ctx.getImageData(0,0,24,24).data;const average=(x,y,w,h)=>{let r=0,g=0,b=0,n=0;for(let j=y;j<y+h;j++)for(let i=x;i<x+w;i++){const k=(j*24+i)*4;if(data[k+3]<128)continue;const light=(data[k]+data[k+1]+data[k+2])/3;if(light<18||light>246)continue;r+=data[k];g+=data[k+1];b+=data[k+2];n++}return n?'#'+[r,g,b].map(v=>Math.round(v/n).toString(16).padStart(2,'0')).join(''):null};design.colors.hair=average(5,1,14,7)||design.colors.hair;design.colors.cloth=average(3,16,18,8)||design.colors.cloth;design.colors.accent=shade(design.colors.cloth,1.2)}if(disposed)return;fields();generate()}catch{if(!disposed)fail('도우미 이미지의 색상을 읽을 수 없습니다. 아래 색상으로 직접 꾸밀 수 있습니다.')}finally{button.disabled=false}};
 host.querySelectorAll('[data-voxel-turn]').forEach(button=>button.onclick=()=>{if(preview){preview.yaw=Number(button.dataset.voxelTurn);preview.pitch=.2}});host.querySelector('[data-voxel-pose]').onchange=e=>{if(preview)preview.pose=e.target.value};
 const fileInput=host.querySelector('[data-voxel-file]');host.querySelector('[data-voxel-import]').onclick=()=>fileInput.click();fileInput.onchange=async()=>{const file=fileInput.files[0];if(!file||importing)return;importing=true;host.querySelector('[data-voxel-generate]').disabled=true;try{const skin=await importSkin(file);if(disposed)return;draft={...design,...skin,source:'png',hairStyle:'short',accessory:'none',outfit:'jacket'};paint()}catch(e){if(!disposed)fail(e.message||'스킨을 읽을 수 없습니다.')}finally{importing=false;fileInput.value='';host.querySelector('[data-voxel-generate]').disabled=false}};
 host.querySelector('[data-voxel-export]').onclick=()=>{const config=value(),a=document.createElement('a');a.href=config.skin;a.download=(helper.name||'helper').replace(/[\\/:*?"<>|]/g,'_')+'-skin.png';document.body.append(a);a.click();a.remove()};
 paint();const observer=new MutationObserver(()=>{if(!host.isConnected)dispose()});observer.observe(document.body,{childList:true,subtree:true});
 function dispose(){if(disposed)return;disposed=true;preview?.dispose();observer.disconnect()}
 return {getValue:()=>draft?structuredClone(draft):null,isBusy:()=>importing,dispose,get preview(){return preview}};
}

window.ConfectoryVoxel={defaultCharacter,generateSkin,createCharacter,mountCharacterEditor};

// v923 editable voxel preview and part tools. Local item files only. No shared writes.
const t=value=>globalThis.ConfectoryI18n?.t(value)||value,esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c])),copy=value=>structuredClone(value);
class PartPreview{
 constructor(host,helper={}){
  this.host=host;this.helper=helper;this.visible=true;this.disposed=false;this.pose='idle';this.yaw=-.32;this.pitch=.15;this.zoom=1;this.frame=0;this.events=new AbortController();this.scene=new THREE.Scene();this.scene.background=new THREE.Color('#20282b');this.camera=new THREE.OrthographicCamera(-1.5,1.5,1.6,-1.6,.01,50);this.center=new THREE.Vector3(0,1.15,0);this.radius=1.5;
  this.canvas=document.createElement('canvas');this.canvas.tabIndex=0;this.canvas.setAttribute('aria-label',t('복셀 캐릭터 미리보기 · 드래그로 회전, 휠이나 두 손가락으로 확대'));host.append(this.canvas);this.renderer=new THREE.WebGLRenderer({canvas:this.canvas,antialias:true,powerPreference:'low-power'});this.renderer.setPixelRatio(Math.min(devicePixelRatio||1,1.5));this.renderer.outputColorSpace=THREE.SRGBColorSpace;this.scene.add(new THREE.HemisphereLight('#fff2df','#6b8594',2.2));const light=new THREE.DirectionalLight('#fff1d2',2.3);light.position.set(-3,7,5);this.scene.add(light);this.grid=new THREE.GridHelper(6,32,'#6d8780','#384d4d');this.grid.position.y=-.015;this.scene.add(this.grid);
  const signal=this.events.signal,pointers=new Map();let drag=null,pinch=null;
  this.canvas.addEventListener('pointerdown',event=>{if(event.button!==0)return;event.preventDefault();this.canvas.focus({preventScroll:true});this.canvas.setPointerCapture(event.pointerId);pointers.set(event.pointerId,{x:event.clientX,y:event.clientY});if(pointers.size>=2){const [a,b]=[...pointers.values()];pinch={distance:Math.max(1,Math.hypot(a.x-b.x,a.y-b.y)),zoom:this.zoom};drag=null;this.onBox?.(null);return}drag={id:event.pointerId,x:event.clientX,y:event.clientY,yaw:this.yaw,pitch:this.pitch,direction:event.pointerType==='touch'?-1:1,box:!!this.boxSelect,add:event.shiftKey,moved:false};if(drag.box)this.onBox?.(drag,drag)},{signal});
  this.canvas.addEventListener('pointermove',event=>{if(pointers.has(event.pointerId))pointers.set(event.pointerId,{x:event.clientX,y:event.clientY});if(pinch&&pointers.size>=2){const [a,b]=[...pointers.values()];this.zoom=clamp(pinch.zoom*Math.hypot(a.x-b.x,a.y-b.y)/pinch.distance,.5,4);this.resize();return}if(drag&&drag.id===event.pointerId){if(Math.hypot(event.clientX-drag.x,event.clientY-drag.y)>5)drag.moved=true;if(drag.box){this.onBox?.(drag,{x:event.clientX,y:event.clientY});return}if(drag.moved){this.yaw=drag.yaw+(event.clientX-drag.x)*.012*drag.direction;this.pitch=clamp(drag.pitch+(event.clientY-drag.y)*.006,-.4,1)}}else this.onHover?.(event)},{signal});
  this.canvas.addEventListener('pointerup',event=>{const wasPinching=!!pinch;pointers.delete(event.pointerId);if(this.canvas.hasPointerCapture(event.pointerId))this.canvas.releasePointerCapture(event.pointerId);if(wasPinching){if(pointers.size<2)pinch=null;drag=null;return}if(!drag||event.pointerId!==drag.id)return;const previous=drag;drag=null;this.onBox?.(null);if(previous.box&&previous.moved)this.onBoxEnd?.(previous,{x:event.clientX,y:event.clientY});else if(!previous.moved)this.onClick?.(event)},{signal});
  for(const type of ['pointercancel','lostpointercapture'])this.canvas.addEventListener(type,event=>{if(!pointers.has(event.pointerId))return;pointers.delete(event.pointerId);drag=null;pinch=null;this.onBox?.(null)},{signal});this.canvas.addEventListener('wheel',event=>{event.preventDefault();this.zoom=clamp(this.zoom*Math.exp(-event.deltaY*.001),.5,4);this.resize()},{passive:false,signal});this.canvas.addEventListener('keydown',event=>{if(['ArrowLeft','ArrowRight'].includes(event.key)){event.preventDefault();this.yaw+=(event.key==='ArrowLeft'?1:-1)*Math.PI/8}},{signal});
  const syncGuidance=()=>{const touch=globalThis.ConfectoryPreferences?.touchGuidance?.();this.canvas.setAttribute('aria-label',t(touch?'복셀 캐릭터 미리보기 · 드래그로 회전, 두 손가락으로 확대':'복셀 캐릭터 미리보기 · 드래그로 회전, 휠로 확대'));const caption=this.host.closest('.voxel-preview-panel')?.querySelector(':scope>small');if(caption)caption.textContent=t(touch?'드래그로 회전 · 두 손가락으로 확대':'드래그로 회전 · 휠로 확대')};syncGuidance();window.addEventListener('confectory:input-guidance-changed',syncGuidance,{signal});
  this.observer=new ResizeObserver(()=>this.resize());this.observer.observe(host);this.intersection=new IntersectionObserver(entries=>{this.visible=entries[0].isIntersecting;if(this.visible)this.start();else this.stop()});this.intersection.observe(host);document.addEventListener('visibilitychange',()=>{if(document.hidden)this.stop();else this.start()},{signal});this.resize();this.start();
 }
 set(config,{editingAsset=null,preserveView=false}={}){const old=this.actor;this.actor=createVoxelCharacter(this.helper,config,{editingAsset});if(old){old.group.removeFromParent();old.dispose()}this.scene.add(this.actor.group);if(preserveView)this.resize();else this.fit();this.render(performance.now())}
 fit(){if(!this.actor)return;this.actor.group.rotation.set(0,0,0);this.actor.group.updateMatrixWorld(true);const b=new THREE.Box3().setFromObject(this.actor.group),size=b.getSize(new THREE.Vector3());b.getCenter(this.center);this.radius=Math.max(1.3,size.y*.62,size.x*.65,size.z*.7);this.resize()}
 focusJoint(bone){const mesh=this.actor?.meshes.find(m=>m.userData.voxelBone===bone);if(!mesh)return;this.scene.updateMatrixWorld(true);const b=new THREE.Box3().setFromObject(mesh),size=b.getSize(new THREE.Vector3());b.getCenter(this.center);this.radius=Math.max(.28,size.x*.75,size.y*.75,size.z*.75);this.zoom=1;this.resize()}
 resize(){const w=this.host.clientWidth,h=this.host.clientHeight;if(!w||!h)return;this.renderer.setSize(w,h,false);const r=this.radius/this.zoom,aspect=w/h;this.camera.left=-r*aspect;this.camera.right=r*aspect;this.camera.top=r;this.camera.bottom=-r;this.camera.updateProjectionMatrix()}
 render(time){if(!this.actor||this.disposed)return;this.actor.group.rotation.y=this.yaw;previewPose(this.actor,this.pose,time);this.camera.position.copy(this.center).add(new THREE.Vector3(0,Math.sin(this.pitch)*6,Math.cos(this.pitch)*6));this.camera.lookAt(this.center);this.camera.updateMatrixWorld();this.scene.updateMatrixWorld(true);this.renderer.render(this.scene,this.camera)}
 hit(event){if(!this.actor)return null;this.render(performance.now());const r=this.canvas.getBoundingClientRect(),caster=new THREE.Raycaster();caster.setFromCamera(new THREE.Vector2((event.clientX-r.left)/r.width*2-1,-(event.clientY-r.top)/r.height*2+1),this.camera);const hit=caster.intersectObjects(this.actor.meshes,false)[0];return hit?{...hit,voxel:hit.object.geometry.userData.voxelFaces[hit.faceIndex]}:null}
 start(){if(this.frame||this.disposed||this.paused||!this.visible||document.hidden)return;let last=0;const tick=time=>{this.frame=0;if(this.disposed||this.paused||!this.visible||document.hidden)return;if(time-last>1000/30){this.render(time);last=time}this.frame=requestAnimationFrame(tick)};this.frame=requestAnimationFrame(tick)}
 stop(){cancelAnimationFrame(this.frame);this.frame=0}
 dispose(){if(this.disposed)return;this.disposed=true;this.stop();this.events.abort();this.observer.disconnect();this.intersection.disconnect();this.actor?.dispose();this.grid.geometry.dispose();if(Array.isArray(this.grid.material))this.grid.material.forEach(m=>m.dispose());else this.grid.material.dispose();this.renderer.dispose();this.renderer.forceContextLoss();this.canvas.remove()}
}
export const poseOptions=()=>[['idle','대기'],['walk','걷기'],['work','작업'],['sit','앉기']].map(([value,label])=>'<option value="'+value+'">'+esc(t(label))+'</option>').join('');
// v923 item files contain only joint-local voxels. A selection's rotation
// center lives in editor history, never in the serialized asset.
const maxItemBytes=1500000;
// Full outfits and items share a file suffix but never an import target.
// Only referenced parts cross into this viewer's catalog, after confirmation.
const exact=(value,keys)=>value&&typeof value==='object'&&!Array.isArray(value)&&
 Object.keys(value).length===keys.length&&keys.every(k=>Object.hasOwn(value,k));
function partShape(a){
 return exact(a,['id','name','slot','voxels'])&&typeof a.name==='string'&&a.name.trim()&&a.name.length<=60&&
  Array.isArray(a.voxels)&&a.voxels.length<=V.maxVoxels&&a.voxels.every(v=>Array.isArray(v)&&['number','string'].includes(typeof v[1]));
}
export function readCharacterFile(bytes,helper,local){
 if(!bytes.byteLength||bytes.byteLength>maxItemBytes)return null;
 try{
  const data=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));
  const c=data?.character,l=data?.library;
  if(data?.kind!=='character'||data.format!=='confectory-voxels'||data.version!==1||
     Object.keys(data).length!==(l===undefined?4:5)||
     !exact(c,['version','source','model','preset','colors','assets','equipment'])||
     c.version!==2||c.source!=='voxels'||!['classic','slim'].includes(c.model)||
     typeof c.preset!=='string'||!Object.hasOwn(V.palettes,c.preset)||
     !exact(c.colors,Object.keys(V.palettes[c.preset]))||
     !Object.values(c.colors).every(x=>typeof x==='string'&&/^#[a-f\d]{6}$/i.test(x))||
     !exact(c.equipment,V.slots)||!Array.isArray(c.assets)||!c.assets.every(partShape))return null;
  const config=V.normalize(c,helper);
  if(!config)return null;
  if(l!==undefined){
   const rows=Array.isArray(l)?l:exact(l,['version','assets'])&&l.version===1?l.assets:null;
   if(!Array.isArray(rows)||!rows.every(partShape))return null;
   const library=V.normalizeLibrary(rows);
   if(!library)return null;
   const supplied=new Map(library.assets.map(a=>[a.id,a]));
   for(const a of config.assets){
    if(supplied.has(a.id)&&JSON.stringify(supplied.get(a.id))!==JSON.stringify(a))return null;
   }
  }
  const {base,library}=wardrobeParts(helper,local);
  const known=new Map(library.assets.map(a=>[a.id,a])),added=[];
  for(const slot of V.slots){
   const id=config.equipment[slot];
   if(id===null)continue;
   const a=config.assets.find(asset=>asset.id===id);
   if(JSON.stringify(known.get(id))===JSON.stringify(a))continue;
   const fresh='personal:'+crypto.randomUUID();
   if(known.has(fresh)||added.some(asset=>asset.id===fresh))return null;
   added.push({...a,id:fresh});
   config.equipment[slot]=fresh;
  }
  if(!V.normalizeLibrary([...library.assets,...added]))return null;
  return {selection:wardrobeDraft(config,base),added};
 }catch{return null}
}
export function downloadCharacter(config,name){
 if(!config)return;
 // The optional library is deliberately limited to the fitted parts.
 downloadVoxel({format:'confectory-voxels',version:1,kind:'character',character:config,
  library:{version:1,assets:config.assets}},name);
}

export function readPartFile(bytes){
 if(!bytes.byteLength||bytes.byteLength>maxItemBytes)return null;
 try{
  const text=new TextDecoder('utf-8',{fatal:true}).decode(bytes);
  const data=JSON.parse(text),a=data?.item;
  // Reject unrecognized payloads (including a full character / library)
  // before normalization, which otherwise drops unknown fields.
  if(data?.kind!=='item'||data.format!=='confectory-voxels'||data.version!==1||
     Object.keys(data).length!==4||!partShape(a))return null;
  return V.normalizeAsset(a);
 }catch{return null}
}
export function downloadPart(item){
 const asset=V.normalizeAsset(item);
 if(!asset)return;
 downloadVoxel({format:'confectory-voxels',version:1,kind:'item',item:asset},asset.name);
}
function downloadVoxel(value,name){
 const data=JSON.stringify(value);
 const url=URL.createObjectURL(new Blob([data],{type:'application/json'}));
 try{
  const link=document.createElement('a');
  link.href=url;
  link.download=name.replace(/[\\/:*?"<>|\u0000-\u001f\u202a-\u202e\u2066-\u2069]/g,'_')+'.confectory-voxel.json';
  link.click();
 }finally{setTimeout(()=>URL.revokeObjectURL(url),1000)}
}


export class VoxelPartEditor{
 constructor(host,{helper,config,asset,editing=false,valid=()=>true,onSave,onClose}){
  this.host=host;this.helper=helper;this.config=copy(config);this.asset=copy(asset);this.valid=valid;this.onSave=onSave;this.onClose=onClose;this.undo=[];this.redo=[];this.tool='add';this.selection=new Set();this.pivots={};this.selectionLines=[];this.disposed=false;this.events=new AbortController();this.previous=document.activeElement;this.parent=host.closest('[role=dialog]');this.parentWasInert=this.parent?.inert;if(this.parent)this.parent.inert=true;
  this.el=document.createElement('dialog');this.el.className='voxel-part-backdrop';this.el.innerHTML='<section class="voxel-part-editor" role="dialog" aria-modal="true" aria-label="'+esc(t(V.labels[asset.slot])+' · '+t('복셀 아이템 편집'))+'"><header><div><small>'+esc(t(V.labels[asset.slot]))+'</small><strong>'+esc(t('복셀 아이템 편집'))+'</strong></div><button type="button" data-part-close aria-label="'+esc(t('닫기'))+'">×</button></header><div class="voxel-part-toolbar" role="toolbar"><div>'+[['add','붙이기'],['paint','색칠'],['erase','지우기'],['select','선택'],['box','영역 선택']].map(([mode,label])=>'<button type="button" data-part-tool="'+mode+'" aria-pressed="'+(mode==='add')+'">'+esc(t(label))+'</button>').join('')+'</div><div><button type="button" data-part-undo aria-label="'+esc(t('되돌리기'))+'">↶</button><button type="button" data-part-redo aria-label="'+esc(t('다시 실행'))+'">↷</button><button type="button" data-part-zoom="out" aria-label="'+esc(t('축소'))+'">−</button><button type="button" data-part-zoom="in" aria-label="'+esc(t('확대'))+'">＋</button><button type="button" data-part-focus>'+esc(t('부위 보기'))+'</button><button type="button" data-part-fit>'+esc(t('전체 보기'))+'</button></div></div><div class="voxel-part-body"><div class="voxel-part-stage"><div data-part-preview></div><p data-part-help>'+esc(t('면을 눌러 복셀을 붙이세요. 드래그로 회전합니다.'))+'</p></div><aside class="voxel-part-properties"><label>'+esc(t('아이템 이름'))+'<input data-part-name maxlength="60" data-i18n-ignore></label><div class="voxel-part-color"><label>'+esc(t('색상'))+'<input type="color" value="'+config.colors[asset.slot==='hair'?'hair':asset.slot==='outfit'?'cloth':'accent']+'" data-part-color></label><button type="button" data-part-fill>'+esc(t('전체 색칠'))+'</button></div><label class="voxel-part-check"><input type="checkbox" data-part-mirror checked>'+esc(t('좌우 대칭'))+'</label><label>'+esc(t('연결 부위'))+'<select data-part-bone>'+V.allowed[asset.slot].map(b=>'<option value="'+b+'">'+esc(t(V.boneLabels[b]))+'</option>').join('')+'</select></label><fieldset><legend>'+esc(t('선택한 복셀 위치'))+'</legend><div class="voxel-part-vector">'+['x','y','z'].map(axis=>'<label>'+axis.toUpperCase()+'<input type="number" min="'+V.min+'" max="'+V.max+'" step="1" data-part-coordinate="'+axis+'"></label>').join('')+'</div><div class="voxel-part-inline"><button type="button" data-part-place>'+esc(t('복셀 놓기'))+'</button><button type="button" data-part-remove>'+esc(t('선택 복셀 지우기'))+'</button></div></fieldset><fieldset><legend>'+esc(t('선택한 복셀 이동'))+'</legend><div class="voxel-part-vector">'+['x','y','z'].map(axis=>'<div><button type="button" data-part-move="'+axis+'-">'+axis.toUpperCase()+' −</button><button type="button" data-part-move="'+axis+'+">'+axis.toUpperCase()+' ＋</button></div>').join('')+'</div></fieldset><fieldset><legend>'+esc(t('선택한 복셀 회전'))+'</legend><div class="voxel-part-vector">'+['x','y','z'].map(axis=>'<button type="button" data-part-rotate="'+axis+'">'+axis.toUpperCase()+' ↻ 90°</button>').join('')+'</div><small>'+esc(t('연결 부위별로 선택한 복셀들을 함께 회전합니다.'))+'</small></fieldset><div class="voxel-part-inline"><button type="button" data-part-select-all>'+esc(t('전체 선택'))+'</button><button type="button" data-part-select-none>'+esc(t('선택 해제'))+'</button><button type="button" data-part-empty>'+esc(t('비우기'))+'</button></div><label>'+esc(t('동작 확인'))+'<select data-part-pose>'+poseOptions()+'</select></label><output data-part-count></output><small>'+esc(t('옷과 장갑·신발은 연결된 팔과 다리의 움직임을 따라갑니다.'))+'</small><button type="button" data-part-export>부품 파일 내보내기</button></aside></div><footer><p data-part-status role="status" aria-live="polite"></p><div><button type="button" data-part-cancel>'+esc(t('취소'))+'</button><button type="button" class="primary" data-part-save>'+esc(t('내 라이브러리에 저장'))+'</button></div></footer></section>';document.body.append(this.el);this.el.oncancel=e=>{e.preventDefault();this.close()};
  if(editing){
   this.el.querySelector('header strong').textContent='내 부품 원본 편집';
   this.el.querySelector('[data-part-save]').textContent='원본 저장 · 내 모든 착용에 반영';
   this.el.querySelector('[data-part-save]').title='이 부품을 사용하는 내 작업실의 다른 도우미에게도 반영됩니다. 별도 부품은 제작을 사용하세요.';
  }
  try{this.el.showModal();this.preview=new PartPreview(this.el.querySelector('[data-part-preview]'),helper);this.preview.onClick=event=>this.click(event);this.preview.onHover=event=>this.hover(event);this.preview.onBox=(start,end)=>this.selectionBox(start,end);this.preview.onBoxEnd=(start,end)=>this.region(start,end,start.add);const markerBox=new THREE.BoxGeometry(V.unit*1.04,V.unit*1.04,V.unit*1.04);this.markerGeometry=new THREE.EdgesGeometry(markerBox);markerBox.dispose();this.markerMaterial=new THREE.LineBasicMaterial({color:'#ffe1a4',depthTest:false});this.marker=new THREE.LineSegments(this.markerGeometry,this.markerMaterial);this.marker.renderOrder=100;this.selected=V.decode(asset.voxels[0]?.[0])||{bone:V.allowed[asset.slot][0],x:0,y:asset.slot==='hat'?9:0,z:4};this.bind();this.refresh();this.preview.focusJoint(this.selected.bone);this.preview.canvas.focus({preventScroll:true})}catch(error){this.close();throw error}
 }
 status(message=''){this.el.querySelector('[data-part-status]').textContent=t(message)}
 permitted(){if(this.valid()&&this.host.isConnected)return true;this.status('도우미 편집 권한이 변경되었습니다. 설정을 다시 열어 주세요.');return false}
 snapshot(){return {asset:copy(this.asset),selection:[...this.selection],selected:{...this.selected},pivots:copy(this.pivots)}}
 checkpoint(){this.undo.push(this.snapshot());if(this.undo.length>30)this.undo.shift();this.redo=[]}
 apply(result){if(!this.permitted())return false;if(result.error){this.status(result.error==='limit'?'복셀 개수 제한을 확인해 주세요.':result.error==='occupied'?'다른 복셀과 겹쳐 회전하거나 이동할 수 없습니다.':result.error==='missing'?'복셀을 먼저 선택해 주세요.':'이 부위에 복셀을 놓을 수 없습니다.');return false}const changed=JSON.stringify(result.asset)!==JSON.stringify(this.asset);if(changed)this.checkpoint();this.asset=result.asset;if(result.keys){this.selection=new Set(result.keys);this.pivots=result.pivots||{};if(result.keys.length)this.selected=V.decode(result.keys[0])}else{const existing=new Set(this.asset.voxels.map(v=>v[0]));this.selection=new Set([...this.selection].filter(k=>existing.has(k)));this.pivots={}}this.status();this.refresh();return true}
 edit(key,mode=this.tool){return this.apply(V.edit(this.asset,{key,mode,color:this.el.querySelector('[data-part-color]').value,mirror:this.el.querySelector('[data-part-mirror]').checked,model:this.config.model}))}
 transform(options){return this.apply(V.transform(this.asset,{...options,keys:[...this.selection],pivots:this.pivots}))}
 removeSelection(){if(this.selection.size)return this.apply({asset:{...this.asset,voxels:this.asset.voxels.filter(v=>!this.selection.has(v[0]))},keys:[],pivots:{}});return this.edit(V.encode(this.selected.bone,this.selected.x,this.selected.y,this.selected.z),'erase')}
 history(redo=false){if(!this.permitted())return;const from=redo?this.redo:this.undo,to=redo?this.undo:this.redo;if(!from.length)return;to.push(this.snapshot());const saved=from.pop();this.asset=saved.asset;this.selection=new Set(saved.selection);this.selected=saved.selected;this.pivots=saved.pivots;this.status();this.refresh()}
 refresh(){this.marker?.removeFromParent();this.clearSelectionLines();this.preview.set(this.config,{editingAsset:this.asset,preserveView:!!this.preview.actor});this.el.querySelector('[data-part-name]').value=this.asset.name;this.el.querySelector('[data-part-count]').textContent=this.selection.size+' '+t('선택')+' / '+this.asset.voxels.length+' '+t('복셀');this.el.querySelectorAll('[data-part-move],[data-part-rotate]').forEach(button=>button.disabled=!this.selection.size);this.el.querySelector('[data-part-undo]').disabled=!this.undo.length;this.el.querySelector('[data-part-redo]').disabled=!this.redo.length;this.el.querySelector('[data-part-export]').disabled=this.el.querySelector('[data-part-save]').disabled=!this.asset.voxels.length;this.syncCoordinates();this.mark(this.selected);this.drawSelection();this.preview.render(performance.now())}
 choose(keys){const existing=new Set(this.asset.voxels.map(v=>v[0]));this.selection=new Set([...keys].filter(k=>existing.has(k)));if(this.selection.size)this.selected=V.decode(this.selection.values().next().value);this.pivots={};this.status();this.refresh()}
 clearSelectionLines(){for(const line of this.selectionLines){line.removeFromParent();line.geometry.dispose()}this.selectionLines=[]}
 drawSelection(){const positions=new Map(),base=this.markerGeometry.getAttribute('position');for(const key of this.selection){const p=V.decode(key);if(!positions.has(p.bone))positions.set(p.bone,[]);const out=positions.get(p.bone);for(let i=0;i<base.count;i++)out.push(base.getX(i)+(p.x+.5)*V.unit,base.getY(i)+(p.y+.5)*V.unit,base.getZ(i)+(p.z+.5)*V.unit)}for(const [bone,points]of positions){const geometry=new THREE.BufferGeometry();geometry.setAttribute('position',new THREE.Float32BufferAttribute(points,3));const line=new THREE.LineSegments(geometry,this.markerMaterial);line.renderOrder=99;this.preview.actor.joints[bone].add(line);this.selectionLines.push(line)}}
 selectionBox(start,end){if(!start){this.boxOverlay?.remove();this.boxOverlay=null;return}if(!this.boxOverlay){this.boxOverlay=document.createElement('div');this.boxOverlay.className='voxel-selection-rectangle';this.el.querySelector('.voxel-part-stage').append(this.boxOverlay)}const r=this.preview.canvas.getBoundingClientRect();Object.assign(this.boxOverlay.style,{left:Math.min(start.x,end.x)-r.left+'px',top:Math.min(start.y,end.y)-r.top+'px',width:Math.abs(end.x-start.x)+'px',height:Math.abs(end.y-start.y)+'px'})}
 region(start,end,add=false){if(!this.permitted())return;this.preview.render(performance.now());const r=this.preview.canvas.getBoundingClientRect(),keys=add?new Set(this.selection):new Set();for(const [key]of this.asset.voxels){const p=V.decode(key),screen=new THREE.Vector3((p.x+.5)*V.unit,(p.y+.5)*V.unit,(p.z+.5)*V.unit);this.preview.actor.joints[p.bone].localToWorld(screen);screen.project(this.preview.camera);const x=r.left+(screen.x+1)*r.width/2,y=r.top+(1-screen.y)*r.height/2;if(screen.z>=-1&&screen.z<=1&&x>=Math.min(start.x,end.x)&&x<=Math.max(start.x,end.x)&&y>=Math.min(start.y,end.y)&&y<=Math.max(start.y,end.y))keys.add(key)}this.choose(keys)}
 syncCoordinates(){this.el.querySelector('[data-part-bone]').value=this.selected.bone;this.el.querySelectorAll('[data-part-coordinate]').forEach(input=>input.value=this.selected[input.dataset.partCoordinate])}
 point(hit,add=false){if(!hit?.voxel)return null;const p=V.decode(hit.voxel.value[0]);if(add){p.x+=Math.round(hit.face.normal.x);p.y+=Math.round(hit.face.normal.y);p.z+=Math.round(hit.face.normal.z)}return p}
 mark(point){if(!point||!V.allowed[this.asset.slot].includes(point.bone)){this.marker.visible=false;return}const joint=this.preview.actor.joints[point.bone];this.marker.position.set((point.x+.5)*V.unit,(point.y+.5)*V.unit,(point.z+.5)*V.unit);joint.add(this.marker);this.marker.visible=true}
 hover(event){const hit=this.preview.hit(event);this.mark(this.point(hit,this.tool==='add'))}
 click(event){if(!this.permitted())return;const hit=this.preview.hit(event),p=this.point(hit,this.tool==='add');if(!p||!V.allowed[this.asset.slot].includes(p.bone)){this.status('선택한 아이템의 연결 부위를 눌러 주세요.');return}this.selected=p;this.syncCoordinates();if(this.tool==='select'||this.tool==='box'){if(hit.voxel.assetId!==this.asset.id){this.status('편집 중인 아이템의 복셀을 선택해 주세요.');return}const key=V.encode(p.bone,p.x,p.y,p.z),keys=new Set(this.selection);if(keys.has(key))keys.delete(key);else keys.add(key);this.choose(keys);return}if(this.tool!=='add'&&hit.voxel.assetId!==this.asset.id){this.status('편집 중인 아이템의 복셀을 선택해 주세요.');return}this.edit(V.encode(p.bone,p.x,p.y,p.z))}
 bind(){
  let backdropDown=false;this.el.addEventListener('pointerdown',event=>backdropDown=event.target===this.el,{signal:this.events.signal});this.el.addEventListener('click',event=>{if(backdropDown&&event.target===this.el)this.close();backdropDown=false},{signal:this.events.signal});
  const signal=this.events.signal;for(const type of ['pointerdown','pointerup','click','dblclick','wheel','contextmenu'])this.el.addEventListener(type,event=>event.stopPropagation(),{signal});this.el.querySelectorAll('[data-part-close],[data-part-cancel]').forEach(button=>button.onclick=()=>this.close());this.el.querySelector('[data-part-save]').onclick=()=>{if(!this.permitted())return;const asset=V.normalizeAsset(this.asset);if(!asset){this.status('복셀을 하나 이상 놓아 주세요.');return}if(this.onSave(asset)!==false)this.close(true)};
  this.el.querySelector('[data-part-export]').onclick=()=>{if(this.permitted())downloadPart(this.asset)};
  this.el.querySelector('[data-part-name]').onchange=event=>{if(!this.permitted())return;this.checkpoint();this.asset.name=event.target.value.trim().slice(0,60)||t(V.labels[this.asset.slot]);this.refresh()};this.el.querySelectorAll('[data-part-tool]').forEach(button=>button.onclick=()=>{this.tool=button.dataset.partTool;this.preview.boxSelect=this.tool==='box';this.el.querySelector('[data-part-help]').textContent=t(this.tool==='box'?'드래그한 영역의 복셀을 함께 선택합니다.':this.tool==='select'?'복셀을 눌러 선택을 추가하거나 해제하세요. 드래그로 시점을 돌립니다.':'면을 눌러 복셀을 편집하세요. 드래그로 회전합니다.');this.el.querySelectorAll('[data-part-tool]').forEach(b=>b.setAttribute('aria-pressed',String(b===button)));this.status()});this.el.querySelector('[data-part-bone]').onchange=event=>{const bone=event.target.value,cell=this.asset.voxels.find(v=>V.decode(v[0]).bone===bone);this.selected=cell?V.decode(cell[0]):{bone,x:0,y:bone==='head'?4:bone==='torso'?18:-3,z:3};this.syncCoordinates();this.mark(this.selected);this.preview.focusJoint(bone)};this.el.querySelectorAll('[data-part-coordinate]').forEach(input=>input.onchange=()=>{if(!Number.isInteger(input.valueAsNumber)||input.valueAsNumber<V.min||input.valueAsNumber>V.max){this.status('복셀 위치를 정수로 입력해 주세요.');this.syncCoordinates();return}this.selected[input.dataset.partCoordinate]=input.valueAsNumber;this.mark(this.selected)});
  this.el.querySelector('[data-part-place]').onclick=()=>this.edit(V.encode(this.selected.bone,this.selected.x,this.selected.y,this.selected.z),'add');this.el.querySelector('[data-part-remove]').onclick=()=>this.removeSelection();this.el.querySelector('[data-part-fill]').onclick=()=>{const ink=parseInt(this.el.querySelector('[data-part-color]').value.slice(1),16);this.apply({asset:{...this.asset,voxels:this.asset.voxels.map(([key])=>[key,ink])}})};this.el.querySelector('[data-part-empty]').onclick=()=>this.apply({asset:{...this.asset,voxels:[]}});this.el.querySelectorAll('[data-part-move]').forEach(button=>button.onclick=()=>this.transform({axis:button.dataset.partMove[0],step:button.dataset.partMove[1]==='+'?1:-1}));this.el.querySelectorAll('[data-part-rotate]').forEach(button=>button.onclick=()=>this.transform({axis:button.dataset.partRotate,rotate:true}));this.el.querySelector('[data-part-select-all]').onclick=()=>this.choose(this.asset.voxels.map(v=>v[0]));this.el.querySelector('[data-part-select-none]').onclick=()=>this.choose([]);this.el.querySelector('[data-part-undo]').onclick=()=>this.history();this.el.querySelector('[data-part-redo]').onclick=()=>this.history(true);this.el.querySelector('[data-part-focus]').onclick=()=>this.preview.focusJoint(this.selected.bone);this.el.querySelectorAll('[data-part-zoom]').forEach(button=>button.onclick=()=>{this.preview.zoom=clamp(this.preview.zoom*(button.dataset.partZoom==='in'?1.3:1/1.3),.5,4);this.preview.resize()});this.el.querySelector('[data-part-fit]').onclick=()=>{this.preview.zoom=1;this.preview.yaw=-.32;this.preview.pitch=.15;this.preview.fit()};this.el.querySelector('[data-part-pose]').onchange=event=>this.preview.pose=event.target.value;
  this.el.addEventListener('keydown',event=>{event.stopPropagation();if(event.key==='Escape'){event.preventDefault();this.close();return}const input=event.target.closest('input,textarea,select');if(!input&&(event.ctrlKey||event.metaKey)&&event.key.toLowerCase()==='z'){event.preventDefault();this.history(event.shiftKey)}if(!input&&['Delete','Backspace'].includes(event.key)){event.preventDefault();this.removeSelection()}if(event.key==='Tab'){const items=[...this.el.querySelectorAll('button,input,select,canvas')].filter(x=>!x.disabled&&x.getClientRects().length),first=items[0],last=items.at(-1);if(event.shiftKey&&document.activeElement===first){event.preventDefault();last.focus()}else if(!event.shiftKey&&document.activeElement===last){event.preventDefault();first.focus()}}},{signal});
 }
 close(saved=false){if(this.disposed)return;this.disposed=true;this.events.abort();this.clearSelectionLines();this.marker?.removeFromParent();this.markerGeometry?.dispose();this.markerMaterial?.dispose();this.preview?.dispose();this.el.close();this.el.remove();if(this.parent?.isConnected)this.parent.inert=this.parentWasInert;this.onClose?.(saved);if(this.previous?.isConnected)this.previous.focus({preventScroll:true})}
}
