// Interface commands only. A Home tab and its project iframe use one set of
// bindings. Standalone participants have a separate, identity-scoped store.
// This script is not part of a game, a build request, or a project snapshot.
window.editorKeys=(()=>{
  if(parent!==window&&/^\/project\/[^/]+\/$/.test(location.pathname))return parent.editorKeys;
  const commands=[
    ['settings.open','환경설정 열기','전체 앱','Mod+Comma'],
    ['edit.find','검색','작업 영역 · 현재 창','Mod+KeyF'],
    ['edit.duplicate','복제','작업 영역 · 현재 창','Mod+KeyD'],
    ['edit.save','현재 항목 저장','편집 중인 창','Mod+KeyS'],
    ['edit.undo','실행 취소','작업 영역 · 조직도','Mod+KeyZ'],
    ['edit.redo','다시 실행','작업 영역 · 조직도','Mod+Shift+KeyZ'],
    ['yogi.open','YogiBox 열기','프로젝트','Mod+KeyY'],
    ['project.run','프로젝트 실행창 열기','프로젝트','Mod+Enter'],
    ['augment.open','증강 열기','프로젝트',null]
  ];
  const defaults=Object.fromEntries(commands.map(([id,,,key])=>[id,key]));
  const reserved=new Set(['Mod+KeyL','Mod+KeyT','Mod+KeyN','Mod+KeyW','Mod+Shift+KeyW','Mod+Shift+KeyN',
    'Mod+KeyR','Mod+Shift+KeyR','Mod+KeyP','Mod+KeyO','Mod+KeyU','Mod+Shift+KeyI','Mod+Shift+KeyJ','Alt+F4','F1','F5','F11','F12']);
  const editing=new Set(['Mod+KeyA','Mod+KeyC','Mod+KeyV','Mod+KeyX','Mod+Shift+KeyV','F2']);
  const mac=/Mac|iPhone|iPad/.test(navigator.platform);
  const symbols={Mod:mac?'⌘':'Ctrl',Alt:mac?'⌥':'Alt',Comma:',',Period:'.',Slash:'/',Semicolon:';',Quote:"'",
    BracketLeft:'[',BracketRight:']',Backslash:'\\',Minus:'−',Equal:'=',Backquote:'`'};
  const label=key=>key?key.split('+').map(k=>symbols[k]||k.replace(/^(Key|Digit)/,'')).join(' + '):'미지정';
  const chord=e=>[e.ctrlKey||e.metaKey?'Mod':'',e.altKey?'Alt':'',e.shiftKey?'Shift':'',e.code].filter(Boolean).join('+');
  function validate(source){
    const result={...defaults},taken=new Map();
    for(const [id,title] of commands){
      const key=result[id]=Object.hasOwn(source,id)?source[id]:defaults[id];
      if(key===null)continue;
      if(typeof key!=='string'||!/^(?:Mod\+)?(?:Alt\+)?(?:Shift\+)?(?:Key[A-Z]|Digit[0-9]|F(?:[1-9]|1[0-2])|Comma|Period|Slash|Semicolon|Quote|BracketLeft|BracketRight|Backslash|Minus|Equal|Backquote|Space|Enter)$/.test(key))
        throw Error('지원하지 않는 키 조합입니다.');
      if(!/^(Mod|Alt)\+|(?:^|\+)F\d+$/.test(key))throw Error('Ctrl/⌘ 또는 Alt와 함께 눌러주세요.');
      if(reserved.has(key))throw Error('브라우저 또는 운영체제에서 사용하는 키입니다.');
      if(editing.has(key))throw Error('기본 편집과 탐색에 사용하는 키입니다.');
      if(taken.has(key))throw Error(label(key)+'은(는) ‘'+taken.get(key)+'’에서 이미 사용합니다.');
      taken.set(key,title);
    }
    result.chatSendMode=source.chatSendMode==='mod-enter'?'mod-enter':'enter';
    return result;
  }

  const dialog=document.getElementById('language-preferences'),panel=document.createElement('details');
  const css=document.createElement('style');
  css.textContent=`
    #language-preferences .shortcut-settings{margin:10px 0;clear:both}
    .shortcut-settings summary{padding:8px 0;cursor:pointer;font-weight:bold}
    .shortcut-settings input[type=search]{box-sizing:border-box;width:100%;margin-bottom:8px}
    .shortcut-settings [data-shortcut-row]{display:grid;align-items:center;gap:5px;
      grid-template-columns:minmax(0,1fr) minmax(6rem,auto) auto auto;padding:7px 0;border-bottom:1px solid #526174}
    .shortcut-settings [data-shortcut-row] small{display:block}
    #language-preferences .shortcut-settings button{float:none;padding:6px;min-width:2rem;overflow-wrap:anywhere}
    .shortcut-settings [data-record-key]{font:inherit}
    .shortcut-settings .recording{outline:2px solid #ffdba3}
    .shortcut-settings [role=status]{position:sticky;top:0;background:#1f252b;color:#ffdba3;z-index:1}
    @media(max-width:480px){
      .shortcut-settings [data-shortcut-row]{grid-template-columns:1fr auto auto}
      .shortcut-settings [data-shortcut-row]>span{grid-column:1/-1}
    }`;
  document.head.append(css);
  panel.className='shortcut-settings';
  panel.innerHTML=`<summary>단축키</summary>
    <p role="status" data-pref-status></p>
    <fieldset><legend>채팅 전송 방식</legend>
      <label><input type="radio" name="chatSendMode" value="enter">Enter로 보내기 · Shift + Enter로 줄바꿈</label>
      <label><input type="radio" name="chatSendMode" value="mod-enter">${label('Mod+Enter')}로 보내기 · Enter로 줄바꿈</label>
    </fieldset>
    <input type="search" data-pref-key-search aria-label="단축키 기능 검색" placeholder="기능 이름 또는 단축키 검색">
    <section></section><p>복사·붙여넣기·전체 선택과 Esc·Tab·방향키·F2는 기본 편집과 탐색에 사용합니다.</p>
    <button type="button" data-reset-shortcuts>단축키 기본값 복원</button>`;
  dialog.prepend(dialog.querySelector('button'));
  dialog.querySelector('#language-preferences-title').before(panel);
  const search=panel.querySelector('[data-pref-key-search]'),message=panel.querySelector('[role=status]'),rows=new Map();
  let bindings=defaults,recording=null,storageKey=null,desktop=null,writes=Promise.resolve(),focusReturn=null;
  const modes=panel.querySelectorAll('[name=chatSendMode]');
  for(const radio of modes)radio.onchange=()=>{
    if(radio.checked)commit({...bindings,chatSendMode:radio.value},'채팅 전송 방식을 저장했습니다.');
  };
  function paint(){
    for(const radio of modes)radio.checked=radio.value===(bindings.chatSendMode||'enter');
    const query=search.value.trim().toLocaleLowerCase();
    for(const [id,title,scope] of commands){
      const {row,record,reset,clear}=rows.get(id),value=bindings[id];
      row.hidden=!(title+' '+scope+' '+label(value)).toLocaleLowerCase().includes(query);
      record.textContent=record===recording?'키를 눌러주세요…':label(value);
      record.classList.toggle('recording',record===recording);
      reset.disabled=value===defaults[id];clear.disabled=value===null;
    }
  }
  function stop(text=''){
    recording=null;message.textContent=text;paint();
  }
  function commit(next,text){
    const changed=commands.find(([id])=>next[id]!==bindings[id]);
    if(changed&&next!==defaults&&next[changed[0]]){
      const key=next[changed[0]],other=commands.find(([id])=>id!==changed[0]&&bindings[id]===key);
      if(other){message.textContent=label(key)+'은(는) ‘'+other[1]+'’에서 이미 사용합니다.';return}
    }
    try{bindings=validate(next===defaults?{...defaults,chatSendMode:bindings.chatSendMode}:next)}catch(error){message.textContent=error.message;return}
    stop(text);
    const saved=bindings;
    const failed=()=>{if(saved===bindings)message.textContent='개인 설정을 저장할 수 없어 현재 창에서만 적용됩니다.'};
    if(desktop){
      const send=desktop;
      writes=writes.then(()=>send({bindings:saved})).catch(failed);
    }else{
      try{localStorage.setItem(storageKey,JSON.stringify(saved))}catch{failed()}
    }
  }
  function button(row,title,key,action){
    const b=document.createElement('button');b.type='button';b.textContent=key;
    b.ariaLabel=b.title=title;b.onclick=action;row.append(b);return b;
  }
  for(const [id,title,scope] of commands){
    const row=document.createElement('div');row.dataset.shortcutRow=id;
    const caption=document.createElement('span'),detail=document.createElement('small');
    caption.textContent=title;detail.textContent=scope;caption.append(detail);row.append(caption);
    const record=button(row,title+' 단축키 변경','',()=>{
      recording=record;record.focus();paint();
      message.textContent='새 키 조합을 누르세요. Esc로 취소하고 Backspace 또는 Delete로 해제합니다.';
    });
    record.dataset.recordKey=id;
    record.onblur=()=>{if(recording===record)stop('키 변경을 취소했습니다.')};
    const reset=button(row,title+' 기본 단축키로 복원','↺',()=>commit({...bindings,[id]:defaults[id]},'기본 단축키로 복원했습니다.'));
    reset.dataset.resetKey=id;reset.title='기본값 · '+label(defaults[id]);
    const clear=button(row,title+' 단축키 해제','×',()=>commit({...bindings,[id]:null},'단축키를 해제했습니다.'));
    clear.dataset.clearKey=id;
    rows.set(id,{row,record,reset,clear});panel.querySelector('section').append(row);
  }
  search.oninput=paint;
  panel.querySelector('[data-reset-shortcuts]').onclick=()=>commit(defaults,'기본 단축키로 복원했습니다.');
  dialog.addEventListener('keydown',e=>{
    if(!recording)return;
    if(e.key==='Tab'){stop();return}
    e.stopImmediatePropagation();
    if(e.isComposing||e.keyCode===229||['Control','Meta','Alt','Shift','AltGraph','CapsLock'].includes(e.key))return;
    e.preventDefault();
    if(e.repeat)return;
    if(e.key==='Escape'){stop('키 변경을 취소했습니다.');return}
    const value=['Backspace','Delete'].includes(e.key)?null:chord(e);
    commit({...bindings,[recording.dataset.recordKey]:value},value?'단축키를 저장했습니다.':'단축키를 해제했습니다.');
  },true);
  dialog.addEventListener('close',()=>{
    panel.open=false;search.value='';stop();
    const origin=focusReturn;focusReturn=null;
    if(origin?.isConnected&&origin.getClientRects().length)origin.focus({preventScroll:true});
  });
  function local(scope){
    desktop=null;storageKey='confectory.editor-shortcuts.v1:'+scope;
    try{bindings=validate(JSON.parse(localStorage.getItem(storageKey)||'{}'));stop()}
    catch{bindings=defaults;stop('기본 단축키를 사용합니다.')}
  }
  local(location.pathname==='/'?'home':'guest');
  window.addEventListener('storage',e=>{if(storageKey&&(!e.key||e.key===storageKey))local(storageKey.slice('confectory.editor-shortcuts.v1:'.length))});
  async function pair(send){
    storageKey=null;desktop=send;
    try{bindings=validate((await send({})).bindings||{});stop()}
    catch{bindings=defaults;stop('저장한 단축키를 읽지 못해 기본값을 사용합니다.')}
  }
  function matches(id,e){
    if(!bindings[id]||e.defaultPrevented||e.isComposing||e.keyCode===229||e.getModifierState?.('AltGraph')||
       dialog.open||e.target.closest?.('#frame-controls,#scene-live-input,#run-development,[data-press-dialog]'))return false;
    if(e.target.closest?.('input:not([type=checkbox]):not([type=radio]),textarea,select,[contenteditable]:not([contenteditable=false]),[role=textbox]')&&
       !(bindings[id]===defaults[id]&&(id==='edit.find'||id==='edit.save'&&e.target.closest('#resource-content-panel'))))return false;
    return bindings[id]===chord(e);
  }
  function settings(e){
    if(!matches('settings.open',e))return false;
    e.preventDefault();e.stopImmediatePropagation();
    if(!e.repeat){
      focusReturn=e.target;
      document.getElementById('app-language').click();
    }
    return true;
  }
  // All composers consult the current user's setting at keydown, including
  // project frames. Keep references on the input, never in a global registry.
  function chat(field,submit){
    let composing=false;
    const hint=()=>{
      const mod=bindings.chatSendMode==='mod-enter',key=mod?label('Mod+Enter'):'Enter';
      field.enterKeyHint=mod?'enter':'send';
      field.title=key+'로 보내기 · '+(mod?'Enter':'Shift + Enter')+'로 줄바꿈';
      submit.setAttribute('aria-keyshortcuts',mod?(mac?'Meta+Enter':'Control+Enter'):'Enter');
    };
    hint();field.addEventListener('focus',hint);
    field.addEventListener('compositionstart',()=>composing=true);
    field.addEventListener('compositionend',()=>composing=false);
    field.addEventListener('keydown',e=>{
      if(e.defaultPrevented||e.key!=='Enter'&&e.code!=='NumpadEnter')return;
      e.stopImmediatePropagation();
      if(composing||e.isComposing||e.keyCode===229||e.which===229||e.shiftKey||e.altKey||
          bindings.chatSendMode==='mod-enter'&&!e.ctrlKey&&!e.metaKey)return;
      e.preventDefault();
      if(!e.repeat&&!field.disabled&&!field.readOnly&&!field.closest('[inert]')&&!submit.disabled)submit.click();
    });
  }
  return {matches,settings,local,pair,chat};
})();
