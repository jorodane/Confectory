// Value controls only. The caller owns the binding, draft, grant and submit
// operation. No global values or references to other documents are retained.
const FunctionInputs=(()=>{
  const controls=new WeakMap();
  const integer=text=>/^-?(0|[1-9]\d*)$/.test(text)&&Number(text)>=-2147483648&&Number(text)<=2147483647;
  function scalar({name,type,enumIds,choices},{kind,literal=false,item=false,initial}){
    const input=document.createElement(choices||enumIds||type==='bool'&&kind!=='toggle'?'select':item&&type==='string'?'textarea':'input');
    input.setAttribute('aria-label',name);
    if(choices){
      input.append(new Option('선택하세요',''));
      for(const {id,label} of choices)input.append(new Option(label,id));
    }else if(enumIds)for(const id of enumIds)input.append(new Option(id||'선택 없음',id));
    else if(type==='bool'){
      if(kind==='toggle')input.type='checkbox';
      else{
        if(literal&&!item)input.append(new Option('선택하세요',''));
        input.append(new Option('거짓','false'),new Option('참','true'));
      }
    }else if(type==='int'){
      if(!literal&&!item){
        input.type='number';input.required=true;input.min='-2147483648';input.max='2147483647';input.step='1';
      }else input.inputMode='numeric';
    }else if(type==='string'){
      if(item)input.rows=1;
    }else if(!['long','float','double'].includes(type))throw Error(name+' · 지원하지 않는 입력 타입입니다.');
    const set=value=>{
      if(input.type==='checkbox')input.checked=value===true;
      else input.value=String(value);
    };
    if(initial!==undefined)set(initial);
    const draft=()=>input.type==='checkbox'?input.checked:input.value;
    function read(){
      const text=draft();
      if(choices){
        if(choices.some(c=>c.id===text))return text;
        throw Error(name+' · 연결할 항목을 선택하세요.');
      }
      if(enumIds){if(enumIds.includes(text))return text}
      else if(type==='bool'){
        if(input.type==='checkbox')return text;
        if(text==='true'||text==='false')return text==='true';
      }else if(type==='int'){
        if(!integer(text))throw Error(name+' · 32비트 정수를 입력하세요.');
        return Number(text);
      }else if(type==='string'){
        if(literal&&!item&&(text.length>32||/[\x00-\x1f\x7f-\x9f\u2028\u2029]/.test(text)))throw Error(name+' · 제어 문자 없이 32자까지 입력하세요.');
        if(text.length>4096)throw Error(name+' · 4096자까지 입력하세요.');
        return text;
      }else if(type==='long'){
        if(/^-?\d+$/.test(text)&&text.length<=20&&BigInt(text)>=-9223372036854775808n&&BigInt(text)<=9223372036854775807n)return text;
        throw Error(name+' · 64비트 정수를 입력하세요.');
      }else if(text.trim()&&Number.isFinite(type==='float'?Math.fround(Number(text)):Number(text)))return Number(text);
      throw Error(name+' 값을 확인하세요.');
    }
    return {input,read,draft,set};
  }
  function caption({name,label,type}){
    return (label&&label!==name?label+' · ':'')+name+' ('+type+')';
  }
  function collection(pin,{initial=[]}){
    const {name,type}=pin;
    const input=document.createElement('fieldset'),legend=document.createElement('legend'),list=document.createElement('div');
    input.className='function-values';input.tabIndex=-1;
    input.style.cssText='min-width:0;max-width:100%;box-sizing:border-box;padding:.35rem';
    list.style.cssText='max-height:13rem;overflow:auto';
    const rows=[],limit=128;
    const changed=()=>input.dispatchEvent(new Event('input',{bubbles:true}));
    let dragging=null;
    function command(label,click){
      const b=document.createElement('button');b.type='button';b.textContent=label;b.onclick=click;return b;
    }
    const add=command('＋ 값',()=>{
      if(rows.length>=limit)return;
      const row=append(type==='bool[]'?false:type==='int[]'?0:'');
      refresh();row.field.input.focus();changed();
    });
    function refresh(){
      legend.textContent=caption(pin)+' · '+rows.length+' / '+limit;add.disabled=rows.length>=limit;
      rows.forEach(({line,index,field,remove},i)=>{
        const label=name+' · '+(i+1);
        index.textContent=i+1;
        line.setAttribute('aria-label',label+' 순서 이동 · 위아래 화살표 키');
        index.title='드래그하거나 행에서 위아래 화살표 키로 이동';
        field.input.setAttribute('aria-label',label);
        remove.setAttribute('aria-label',label+' 값 삭제');
      });
    }
    function move(row,to){
      const from=rows.indexOf(row);
      if(from<0||to<0||to>=rows.length||from===to)return;
      rows.splice(from,1);rows.splice(to,0,row);
      list.insertBefore(row.line,rows[to+1]?.line??null);
      refresh();row.line.focus();changed();
    }
    function append(value){
      const field=scalar({name,type:type.slice(0,-2),choices:pin.choices},{item:true,initial:value});
      const line=document.createElement('div'),index=document.createElement('span');
      const remove=command('×',()=>{
        const i=rows.indexOf(row);if(i<0)return;
        rows.splice(i,1);line.remove();refresh();(rows[i]?.line||add).focus();changed();
      });
      const row={line,index,field,remove};
      line.tabIndex=0;line.draggable=true;
      line.style.cssText='display:grid;grid-template-columns:auto minmax(0,1fr) auto;align-items:center;gap:.35rem;margin-bottom:.25rem';
      field.input.style.cssText='width:100%;min-width:0;box-sizing:border-box;margin:0';
      index.style.cursor='grab';
      line.onkeydown=e=>{
        if(e.target!==line||!['ArrowUp','ArrowDown'].includes(e.key))return;
        e.preventDefault();e.stopPropagation();move(row,rows.indexOf(row)+(e.key==='ArrowUp'?-1:1));
      };
      line.ondragstart=e=>{
        if(e.target!==line){e.preventDefault();return}
        e.stopPropagation();dragging=row;e.dataTransfer.effectAllowed='move';
      };
      line.ondragend=()=>{dragging=null};
      line.ondragover=e=>{if(dragging){e.preventDefault();e.stopPropagation()}};
      line.ondrop=e=>{
        if(!dragging)return;
        e.preventDefault();e.stopPropagation();const source=dragging;dragging=null;move(source,rows.indexOf(row));
      };
      line.append(index,field.input,remove);rows.push(row);list.append(line);
      return row;
    }
    function set(values){
      if(!Array.isArray(values)||values.length>limit)throw Error(name+' · 최대 128개까지 입력하세요.');
      dragging=null;list.replaceChildren();rows.length=0;values.forEach(append);refresh();
    }
    input.append(legend,list,add);set(initial);
    return {input,set,draft:()=>rows.map(row=>row.field.draft()),read:()=>rows.map(({field},i)=>{
      try{return field.read()}catch(error){throw Error((i+1)+'번째 값 · '+error.message)}
    })};
  }
  function create(pin,options={}){
    const editor=(['int[]','bool[]','string[]'].includes(pin.type)||pin.choices&&pin.type.endsWith('[]')?collection:scalar)(pin,options);
    controls.set(editor.input,editor);return editor;
  }
  function collect(fields){
    const values=Object.create(null);
    for(const [name,editor] of fields)values[name]=editor.read();
    return values;
  }
  function replace(input,value){
    controls.get(input).set(value);
    input.dispatchEvent(new Event('input',{bubbles:true}));
  }
  return Object.freeze({create,collect,replace,caption});
})();
