/* Integer cell coordinates shared by the furniture and character editors. */
(function(root){
 'use strict';
 const axes=['x','y','z'],unit=.07,key=p=>axes.map(a=>p[a]).join(',');
 function bounds(points){const min={x:Infinity,y:Infinity,z:Infinity},max={x:-Infinity,y:-Infinity,z:-Infinity};for(const p of points)for(const a of axes){min[a]=Math.min(min[a],p[a]);max[a]=Math.max(max[a],p[a]+1)}return {min,max,size:Object.fromEntries(axes.map(a=>[a,points.length?max[a]-min[a]:0]))}}
 // A quarter turn must keep cell centers on the grid. Use one parity for the
 // three pivot coordinates, and retain that pivot during consecutive turns.
 function pivot(points){if(!points.length)return null;const b=bounds(points),p=Object.fromEntries(axes.map(a=>[a,(b.min[a]+b.max[a])/2])),halves=axes.filter(a=>!Number.isInteger(p[a])).length,parity=halves>=2?.5:0;return Object.fromEntries(axes.map(a=>[a,Math.floor(p[a]-parity+.5)+parity]))}
 function rotate(points,{axis='y',center=null}={}){if(!axes.includes(axis)||!points.length)return null;const p=center||pivot(points),pair=axis==='x'?['y','z']:axis==='y'?['z','x']:['x','y'];if(!axes.every(a=>Number.isFinite(p[a])))return null;const [a,b]=pair;return {pivot:{...p},points:points.map(v=>({...v,[a]:Math.round(p[a]-(v[b]+.5-p[b])-.5),[b]:Math.round(p[b]+(v[a]+.5-p[a])-.5)}))}}
 const api={axes,unit,key,bounds,pivot,rotate};root.ConfectoryVoxelGrid=api;if(typeof module!=='undefined'&&module.exports)module.exports=api;
})(typeof globalThis!=='undefined'?globalThis:this);
