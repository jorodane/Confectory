// Shared by the editor capture dialog and the focused game surface.
// Use the state on this one physical key press, never a latch surviving blur.
const PressInput=(()=>{
  // v923 input-action-editor keycaps. The physical row never changes
  // with the language of the editor, the character typed or the key label.
  const letters=row=>[...row].map(letter=>'Key'+letter);
  const numbers=Array.from({length:10},(_,i)=>'Digit'+(i+1)%10);
  const functionKeys=Array.from({length:12},(_,i)=>'F'+(i+1));
  const keyboardCaps={
   Backquote:'`',Minus:'-',Equal:'=',Backspace:'⌫',Tab:'Tab',BracketLeft:'[',BracketRight:']',Backslash:'\\',
   CapsLock:'Caps',Semicolon:';',Quote:"'",Comma:',',Period:'.',Slash:'/',IntlBackslash:'<',Escape:'Esc',
   ControlLeft:'L Ctrl',ControlRight:'R Ctrl',ShiftLeft:'L Shift',ShiftRight:'R Shift',MetaLeft:'L Meta',MetaRight:'R Meta',
   AltLeft:'L Alt',AltRight:'R Alt',ContextMenu:'Menu',PrintScreen:'PrtSc',ScrollLock:'ScrLk',Insert:'Ins',Delete:'Del',
   PageUp:'PgUp',PageDown:'PgDn',ArrowUp:'↑',ArrowLeft:'←',ArrowRight:'→',ArrowDown:'↓',
   NumpadDivide:'/',NumpadMultiply:'*',NumpadSubtract:'−',NumpadAdd:'+',NumpadDecimal:'.',NumpadEnter:'Enter',NumLock:'Num',
  };
  const koreanLetters=Object.fromEntries(letters('QWERTYUIOPASDFGHJKLZXCVBNM').map((code,i)=>[code,code.at(-1)+'\n'+'ㅂㅈㄷㄱㅅㅛㅕㅑㅐㅔㅁㄴㅇㄹㅎㅗㅓㅏㅣㅋㅌㅊㅍㅠㅜㅡ'[i]]));
  const keyboards={
   us:{name:'US QWERTY (ANSI)',caps:{}},
   ko:{name:'한국어 두벌식',caps:{...koreanLetters,Lang1:'한/영',Lang2:'한자'}},
   de:{name:'DE QWERTZ (ISO)',iso:true,caps:{
    KeyY:'Z',KeyZ:'Y',Backquote:'^',Minus:'ß',Equal:'´',BracketLeft:'Ü',BracketRight:'+',Backslash:'#',Semicolon:'Ö',Quote:'Ä',Slash:'-',
   }},
   fr:{name:'FR AZERTY (ISO)',iso:true,caps:{
    KeyQ:'A',KeyW:'Z',KeyA:'Q',KeyZ:'W',KeyM:',',Semicolon:'M',Quote:'ù',Backslash:'*',Backquote:'²',
    Digit1:'&\n1',Digit2:'é\n2',Digit3:'"\n3',Digit4:"'\n4",Digit5:'(\n5',Digit6:'-\n6',Digit7:'è\n7',Digit8:'_\n8',Digit9:'ç\n9',Digit0:'à\n0',
    Minus:')',BracketLeft:'^',BracketRight:'$',Comma:';',Period:':',Slash:'!',
   }},
   jp:{name:'JP JIS',caps:{
    Backquote:'半角',Equal:'^',IntlYen:'¥',BracketLeft:'@',BracketRight:'[',Backslash:']',Semicolon:';',Quote:':',
    IntlRo:'\\',NonConvert:'無変換',Convert:'変換',KanaMode:'かな',
   }},
  };
  const pad=['NumLock','NumpadDivide','NumpadMultiply','NumpadSubtract',...Array.from('7894561230',n=>'Numpad'+n),'NumpadAdd','NumpadDecimal','NumpadEnter'];
  function keyboardRows(layout){
    const iso=keyboards[layout].iso,jis=layout==='jp';
    return [
      ['Escape',...functionKeys],
      ['Backquote',...numbers,'Minus','Equal',...(jis?['IntlYen']:[]),'Backspace'],
      ['Tab',...letters('QWERTYUIOP'),'BracketLeft','BracketRight',...(iso?[]:['Backslash'])],
      ['CapsLock',...letters('ASDFGHJKL'),'Semicolon','Quote',...(iso?['Backslash']:[]),'Enter'],
      [...(iso?['IntlBackslash']:[]),...letters('ZXCVBNM'),'Comma','Period','Slash',...(jis?['IntlRo']:[])],
      [...(jis?['NonConvert']:[]),'Space',...(jis?['Convert','KanaMode']:layout==='ko'?['Lang1','Lang2']:[]),'ContextMenu'],
      ['PrintScreen','ScrollLock','Pause','Insert','Home','PageUp','Delete','End','PageDown','ArrowLeft','ArrowUp','ArrowDown','ArrowRight'],
      pad
    ];
  }
  const codes=Object.freeze([...new Set(Object.keys(keyboards).flatMap(k=>keyboardRows(k).flat()))]);
  function cap(code,layout){
    return keyboards[layout]?.caps[code]??keyboardCaps[code]??code.replace(/^(Key|Digit|Numpad)/,'');
  }
  function keyName(key,layout='us'){
    if(isMouse(key)||isPad(key))return display(key);
    const parts=key.split('+'),code=parts.pop();
    const name=cap(code,layout).replace('\n',' / ');
    return [...parts,code.startsWith('Numpad')?'숫자 패드 '+name:name].join('+');
  }
  function assign(binding,code,layout){
    binding.code=code;
    if(isMouse(code)||isPad(code)||!layout||layout==='us')delete binding.layout;
    else binding.layout=layout;
    return binding;
  }
  const mouseNames=Object.freeze(['왼쪽 클릭','휠 클릭','오른쪽 클릭','Mouse 4','Mouse 5']);
  const mouseCodes=Object.freeze(mouseNames.map((_,i)=>'Mouse'+i));
  // Standard indices, independent of vendor labels. Button values follow
  // the same hysteresis as v923's capture tool. Axis directions are digital with the same hysteresis.
  const padCaps=['B0','B1','B2','B3','L1','R1','L2','R2','B8','B9','L3','R3','↑','↓','←','→','B16'];
  const padCodes=Object.freeze([...padCaps.map((_,i)=>'GamepadButton'+i),
    ...[0,1,2,3].flatMap(i=>['Negative','Positive'].map(dir=>'GamepadAxis'+i+dir))]);
  const isPad=value=>padCodes.includes(physical(value));
  const padDown=(button,prior)=>!!button&&(button.pressed===true||button.value>=(prior ? .45 : .65));
  const modifiers=Object.freeze(['Ctrl','Alt','Shift','Meta']);
  function chord(code,selected){
    if(padCodes.includes(code))return code;
    return codes.includes(code)||mouseCodes.includes(code)?[...modifiers.filter(selected),code].join('+'):'';
  }
  // Bare chords are the original press binding. Use the exact approved
  // route as the wire key, never synthesize a second action on keyup.
  const release='released:';
  const phase=value=>typeof value==='string'&&value.startsWith(release)?'released':
    typeof value==='string'&&value.startsWith('held:')?'held':'pressed';
  const physical=value=>phase(value)==='pressed'?value:value.slice(value.indexOf(':')+1);
  const route=(key,when)=>when==='released'?release+key:when==='held'?'held:'+key:key;
  const isMouse=value=>mouseCodes.includes(physical(value)?.split('+').at(-1));
  function display(key){
    const pad=padCodes.indexOf(key);
    if(pad>=17)return '패드 '+(pad<21?'왼쪽':'오른쪽')+' 스틱 '+['←','→','↑','↓'][(pad-17)%4];
    if(pad>=0)return '패드 '+padCaps[pad]+' ('+pad+')';
    const parts=key.split('+'),index=mouseCodes.indexOf(parts.at(-1));
    if(index>=0)parts[parts.length-1]=mouseNames[index];
    return parts.join('+');
  }
  const label=(value,layout)=>keyName(physical(value)||'',layout)+(phase(value)==='released'?' 뗄 때':phase(value)==='held'?' 누르는 동안':' 누를 때');
  function valid(value){
    if(typeof value!=='string'||!value||value.length>64)return false;
    value=physical(value);
    if(!value)return false;
    const parts=value.split('+'),code=parts.pop();
    return chord(code,m=>parts.includes(m))===value;
  }
  function read(value){
    if(valid(value))return {v:1,trigger:phase(value),bindings:[{id:'primary',code:physical(value)}]};
    if(typeof value!=='string'||value.length>1024||!value.startsWith('{'))return null;
    try{
      const action=JSON.parse(value),ids=new Set(),keys=new Set();
      if(action.v!==1||Object.keys(action).length!==3||!['pressed','released','held'].includes(action.trigger)||
          !Array.isArray(action.bindings)||action.bindings.length>32)return null;
      for(const binding of action.bindings){
        const {id,code}=binding;
        const hasLayout=Object.hasOwn(binding,'layout');
        if(Object.keys(binding).length!==(hasLayout?3:2)||hasLayout&&(!Object.hasOwn(keyboards,binding.layout)||typeof binding.layout!=='string'||isMouse(code)||isPad(code))||
            typeof id!=='string'||id!=='primary'&&!/^[0-9a-f]{32}$/.test(id)||
            ids.has(id)||!valid(code)||code!==physical(code)||keys.has(code))return null;
        ids.add(id);keys.add(code);
      }
      return action;
    }catch{return null}
  }
  function write(action){
    const links=action.bindings;
    return links.length===1&&links[0].id==='primary'&&!links[0].layout?route(links[0].code,action.trigger):JSON.stringify(action);
  }
  function summary(value){
    const action=read(value);
    if(!action)return '입력 확인 필요';
    return action.bindings.map(link=>label(route(link.code,action.trigger),link.layout)).join(' / ')||'버튼만';
  }
  function fromEvent(e){
    if(!codes.includes(e.code)||e.isComposing||e.keyCode===229||e.getModifierState?.('AltGraph'))return '';
    return chord(e.code,m=>e[m.toLowerCase()+'Key']);
  }
  function fromMouse(e){
    if(e.getModifierState?.('AltGraph'))return '';
    return chord(mouseCodes[e.button],m=>e[m.toLowerCase()+'Key']);
  }
  // One instance per focused capture dialog or Play output. Keep the
  // original chord until its physical main key goes up. No repeat timer.
  function keyboardState(){
    const held=new Map();
    return {
      has:code=>held.has(code),
      routes:()=>held.values(),
      down(e,route){
        if(!route||e.repeat||held.has(e.code))return false;
        held.set(e.code,route);return true;
      },
      up(code){
        const route=held.get(code);
        held.delete(code);return route;
      },
      clear:()=>held.clear()
    };
  }
  return Object.freeze({keyboardState,codes,keyboards,keyboardRows,cap,keyName,assign,padCodes,isPad,padDown,mouseCodes,fromMouse,isMouse,display,modifiers,chord,valid,fromEvent,phase,physical,route,label,read,write,summary});
})();
