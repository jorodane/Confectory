// v923 participant cards. A projection of the existing chat, never a second
// conversation, authorization path, or persistent transcript.
const helperCompanions=(()=>{
 const cards=new Map();
 const style=document.createElement('style');
 style.textContent=`
 .helper-sd-companion{position:fixed;z-index:2147482010;display:grid;gap:5px;width:min(280px,calc(100vw - 16px));max-height:calc(100dvh - 16px);color:#f3eee7;font:14px/1.4 system-ui;pointer-events:none}
 .helper-sd-companion [hidden],.helper-sd-companion[hidden]{display:none!important}
 .helper-sd-companion>*{box-sizing:border-box;pointer-events:auto;background:#262522;border:1px solid #79694c;border-radius:9px;box-shadow:0 5px 16px #0006}
 .helper-sd-companion .sd-info{display:flex;align-items:center;gap:4px;max-width:100%;padding:4px;width:150px;justify-self:end}
 .helper-sd-companion .sd-title{touch-action:none;cursor:grab;user-select:none;flex:1;min-width:0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;padding:6px 2px}
 .helper-sd-companion .sd-character{touch-action:none;border-radius:50%;background:#544631}
 .helper-sd-companion .sd-bubbles{padding:9px;overflow:auto;max-height:calc(100dvh - 80px);min-height:0;overscroll-behavior:contain;overflow-wrap:anywhere}
 .helper-sd-companion p{white-space:pre-wrap;margin:6px 0;max-height:18vh;overflow:auto}
 .helper-sd-companion .sd-question{color:#ffdead}
 .helper-sd-companion .sd-actions{display:flex;align-items:center;gap:4px}
 .helper-sd-companion .sd-actions small{flex:1;color:#c9ceb8}
 .helper-sd-companion textarea{display:block;width:100%;height:4rem;box-sizing:border-box;margin:.4rem 0;resize:none}
 .helper-sd-companion button{font-size:13px;padding:4px 7px;min-height:27px;line-height:1.2}
 .helper-sd-companion button:focus-visible,.helper-sd-companion textarea:focus-visible{outline:2px solid #e7c68c}
 body:has(#office-host:not([hidden]) .is-map-open) .helper-sd-companion{visibility:hidden}
 `;
 document.head.append(style);
 function update(){for(const item of cards.values())item.refresh()}
 window.addEventListener('resize',()=>{for(const item of cards.values())item.clamp()});
 document.addEventListener("toggle",e=>{if(["shared-helpers","shared-chat"].includes(e.target.id))for(const item of cards.values())item.clamp()},true);
 function pin(key,source){
  const prev=cards.get(key);
  if(prev){prev.close(true);return}
  if(!source.read()?.active)return;
  const card=document.createElement('section');
  card.className='helper-sd-companion';
  card.setAttribute('aria-label',source.name+' · 고정 대화');
  card.innerHTML='<div class="sd-bubbles"><p class="sd-question"></p><p class="sd-answer" aria-live="polite"></p><div class="sd-actions"><button aria-label="이전 대화">‹</button><small></small><button aria-label="다음 대화">›</button></div><div class="sd-compose" hidden><textarea aria-label="고정 대화 입력" maxlength="512"></textarea><button type="button">보내기</button> <button type="button">입력 접기</button></div></div><div class="sd-info"><button class="sd-character" aria-label="대화 입력" aria-expanded="false">✎</button><strong class="sd-title"></strong><button class="sd-unpin" aria-label="고정 해제">×</button></div>';
  const get=q=>card.querySelector(q),title=get('.sd-title'),icon=get('.sd-character'),bubbles=get('.sd-bubbles');
  const info=get('.sd-info'),compose=get('.sd-compose'),input=get('textarea'),send=get('.sd-compose button');
  const back=get('.sd-actions button'),next=get('.sd-actions button:last-child');
  title.textContent=title.title=source.name;
  input.maxLength=source.limit||512;
  let x=innerWidth-174-24*(cards.size%6),y=innerHeight-164-54*(cards.size%6),index=-1,latest,news=false,timer,dragged=false;
  function clamp(){
   if(card.hidden||!card.isConnected)return;
   const w=info.offsetWidth,h=info.offsetHeight;
   const toolbar=document.getElementById('project-head')?.getBoundingClientRect().bottom||0;
   const edge=Math.max(8,Math.min(toolbar+8,innerHeight-h-80));
   x=Math.max(8,Math.min(x,innerWidth-8-w));y=Math.max(edge,Math.min(y,innerHeight-8-h));
   const dock=document.querySelector('#shared-helpers[open]:not([hidden]),#shared-chat:not([hidden])')?.getBoundingClientRect();
   if(dock&&x+w>dock.left-12&&y+h>dock.top-12&&dock.top>edge+h+12)y=dock.top-h-12;
   // Keep the handle under the pointer even when the bubble expands.
   const left=Math.max(8,Math.min(x+w-card.offsetWidth,innerWidth-card.offsetWidth-8));
   // Scroll long turns inside the larger free side. A reply must not
   // displace the handle or cover the project's Build / Run controls.
   const up=y-edge,down=innerHeight-8-y-h,above=up>=down;
   bubbles.style.maxHeight=Math.max(32,Math.max(up,down)-5)+'px';
   const height=bubbles.hidden?0:bubbles.offsetHeight+5;
   card.style.left=left+'px';card.style.top=Math.max(edge,above?y-height:y)+'px';
   info.style.marginRight=Math.max(0,left+card.offsetWidth-x-w)+'px';
   info.style.order=above?'1':'-1';
  }
  function close(restore){
   clearTimeout(timer);clearTimeout(leave);cards.delete(key);card.remove();source.closed(restore);
  }
  function raise(){
   for(const c of cards.values())c.node.style.zIndex=c.node===card?'2147482020':'';
  }
  let route,leave,hovering=false;
  function refresh(){
   const v=source.read();
   if(!v){close(false);return}
   card.hidden=!v.active;
   if(card.hidden){hovering=false;return}
   if(route!==v.route){
    // Never let an open composer silently turn into a different destination.
    route=v.route;compose.hidden=true;icon.setAttribute('aria-expanded','false');
    clearTimeout(timer);news=false;latest=undefined;
   }
   if(v.label&&send.textContent!==v.label)send.textContent=v.label;
   const last=v.pairs.at(-1),stamp=JSON.stringify(last||null);
   if(latest!==stamp){
    if(latest!==undefined&&last){
     clearTimeout(timer);news=true;timer=setTimeout(()=>{news=false;refresh()},8000);
    }
    latest=stamp;index=v.pairs.length-1;
   }
   const pair=v.pairs[index],q=get('.sd-question'),a=get('.sd-answer');
   q.hidden=!pair?.question||!hovering;
   if(q.textContent!==(pair?.question||''))q.textContent=pair?.question||'';
   const answer=pair?.answer||'함께할 이야기를 기다리고 있습니다.';
   if(a.textContent!==answer)a.textContent=answer;
   back.disabled=index<=0;next.disabled=index>=v.pairs.length-1;
   get('small').textContent=v.status;
   if(input.value!==v.draft)input.value=v.draft;
   send.disabled=!v.canSend||!v.draft.trim();
   bubbles.hidden=!news&&compose.hidden&&!hovering&&!bubbles.contains(document.activeElement);
   clamp();
  }
  function toggle(value){
   if(!source.read()?.active)return;
   compose.hidden=!value;icon.setAttribute('aria-expanded',String(value));refresh();
   (value?input:icon).focus({preventScroll:true});
  }
  input.oninput=()=>{if(source.read()?.active)source.write(input.value);refresh()};
  editorKeys.chat(input,send);
  send.onclick=()=>{
   const v=source.read();
   if(!compose.hidden&&v?.active&&v.route===route&&v.canSend&&v.draft.trim()&&v.draft===input.value)
    source.send(input.value,route);
   refresh();
  };
  back.onclick=()=>{if(index>0)index--;refresh()};
  next.onclick=()=>{index++;refresh()};
  get('.sd-unpin').onclick=()=>close(true);
  get('.sd-compose button:last-child').onclick=()=>toggle(false);
  icon.onclick=e=>{if(e.detail&&dragged){dragged=false;return}toggle(compose.hidden)};
  icon.ondblclick=()=>close(true);
  card.addEventListener('keydown',e=>{
   if(e.key!=='Escape'||e.isComposing)return;
   e.preventDefault();e.stopImmediatePropagation();if(e.repeat)return;
   if(compose.hidden)close(true);else toggle(false);
  },true);
  // The transparent wrapper is click-through. Chromium can report :hover
  // false on it even while a child receives pointerenter. Bridge the small
  // gap between the grab handle and the bubble without intercepting it.
  card.onpointerenter=card.onpointermove=e=>{
   clearTimeout(leave);
   // A direct press can enter and hit a paging button in the same event.
   // Do not move it between pointerdown and pointerup.
   if(e.buttons||hovering)return;
   hovering=true;refresh();
  };
  card.onpointerleave=()=>{clearTimeout(leave);leave=setTimeout(()=>{hovering=false;refresh()},150)};
  card.onpointerdown=card.onfocusin=raise;
  card.onfocusout=()=>queueMicrotask(()=>{if(card.isConnected)refresh()});
  for(const handle of [title,icon])handle.onpointerdown=e=>{
   if(!e.isPrimary||e.button!==0)return;
   const r=info.getBoundingClientRect(),dx=e.clientX-r.left,dy=e.clientY-r.top;
   dragged=false;handle.setPointerCapture(e.pointerId);
   handle.onpointermove=m=>{
    if(m.pointerId!==e.pointerId)return;
    if(!dragged&&Math.hypot(m.clientX-e.clientX,m.clientY-e.clientY)<5)return;
    dragged=true;x=m.clientX-dx;y=m.clientY-dy;clamp();
   };
   handle.onlostpointercapture=handle.onpointercancel=()=>handle.onpointermove=null;
  };
  cards.set(key,{node:card,refresh,clamp,close,focus:()=>{if(!source.read()?.active)return false;raise();toggle(true);return true}});document.body.append(card);
  raise();refresh();
 }
 return {pin,update,has:key=>cards.has(key),focus:key=>cards.get(key)?.focus()===true};
})();
