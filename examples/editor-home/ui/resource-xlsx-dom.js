const ns='http://schemas.openxmlformats.org/spreadsheetml/2006/main',relNS='http://schemas.openxmlformats.org/officeDocument/2006/relationships',pkgNS='http://schemas.openxmlformats.org/package/2006/relationships',xmlNS='http://www.w3.org/XML/1998/namespace';
const all=(parent,name)=>[...parent.getElementsByTagNameNS(ns,name)],children=(parent,name)=>[...parent.children].filter(n=>n.namespaceURI===ns&&n.localName===name);
const columnIndex=letters=>[...letters].reduce((value,letter)=>value*26+letter.charCodeAt(0)-64,0)-1;
const columnName=index=>{let value=index+1,label='';while(value){value--;label=String.fromCharCode(65+value%26)+label;value=Math.floor(value/26);}return label;};
const coordinates=ref=>{const match=/^([A-Z]{1,3})([1-9][0-9]{0,6})$/.exec(ref||'');if(!match)throw Error('xlsx_ref');const x=columnIndex(match[1]),y=Number(match[2]);if(x>16383||y>1048576)throw Error('xlsx_ref');return{x,y};};
const range=text=>{const parts=(text||'').split(':');if(parts.length>2)throw Error('xlsx_range');const a=coordinates(parts[0]),b=coordinates(parts[1]||parts[0]);if(b.x<a.x||b.y<a.y)throw Error('xlsx_range');return{...a,xx:b.x,yy:b.y};};
const covered=(r,cell)=>cell.x>=r.x&&cell.x<=r.xx&&cell.y>=r.y&&cell.y<=r.yy&&(cell.x!==r.x||cell.y!==r.y);
const serialize=xml=>'<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'+new XMLSerializer().serializeToString(xml).replace(/^\s*<\?xml[^?]*\?>\s*/,'');
const validCharacters=value=>{for(const c of value){const n=c.codePointAt(0);if(n<32&&![9,10,13].includes(n)||n>=0xd800&&n<=0xdfff||n===0xfffe||n===0xffff)throw Error('docx_characters');}};
export function xlsxDocument(bytes){
 if(!(bytes instanceof Uint8Array)||bytes.length>12582912)throw Error('xlsx_xml_budget');const parts=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));if(!Array.isArray(parts)||parts.length>64)throw Error('xlsx_parts');const files=new Map(),documents=new Map();let size=0,count=0,characters=0;
 for(const part of parts){if(!Array.isArray(part)||part.length!==2||typeof part[0]!=='string'||typeof part[1]!=='string'||!/^xl\/(workbook\.xml|_rels\/workbook\.xml\.rels|sharedStrings\.xml|worksheets\/sheet\d+\.xml)$/.test(part[0])||files.has(part[0])||new TextEncoder().encode(part[1]).length>2097152||(size+=new TextEncoder().encode(part[1]).length)>4194304)throw Error('xlsx_parts');if(/<!\s*(DOCTYPE|ENTITY)\b/i.test(part[1]))throw Error('xlsx_entities');const xml=new DOMParser().parseFromString(part[1],'application/xml');if(xml.getElementsByTagName('parsererror').length)throw Error('xlsx_xml');const pending=[[xml,0]];while(pending.length){const[node,depth]=pending.pop();if(++count>50000||depth>64||(characters+=(node.nodeType===3||node.nodeType===4?node.nodeValue.length:0))>524288)throw Error('xlsx_xml_budget');for(const child of node.childNodes)pending.push([child,depth+1]);}files.set(part[0],part[1]);documents.set(part[0],xml);}
 const workbook=documents.get('xl/workbook.xml'),relationships=documents.get('xl/_rels/workbook.xml.rels');if(workbook?.documentElement.namespaceURI!==ns||workbook.documentElement.localName!=='workbook'||relationships?.documentElement.namespaceURI!==pkgNS)throw Error('xlsx_workbook');const relations=new Map();
 for(const rel of relationships.getElementsByTagNameNS(pkgNS,'Relationship')){const target=rel.getAttribute('Target')||'',id=rel.getAttribute('Id');if(rel.getAttribute('TargetMode')==='External')continue;const path=target.startsWith('/xl/')?target.slice(1):target.startsWith('worksheets/')?'xl/'+target:null;if(path&&/^xl\/worksheets\/sheet\d+\.xml$/.test(path)){if(relations.has(id))throw Error('xlsx_relations');relations.set(id,path);}}
 const sheets=all(workbook,'sheet').slice(0,30).map(sheet=>({name:sheet.getAttribute('name')||'',path:relations.get(sheet.getAttributeNS(relNS,'id'))})).filter(sheet=>files.has(sheet.path));if(!sheets.length||new Set(sheets.map(s=>s.path)).size!==sheets.length)throw Error('xlsx_sheets');
 const shared=documents.get('xl/sharedStrings.xml');if(shared&&shared.documentElement.namespaceURI!==ns)throw Error('xlsx_strings');const strings=shared?all(shared,'si').map(value=>all(value,'t').map(text=>text.textContent).join('')):[];
 const sheetInfo=path=>{const xml=documents.get(path);if(!xml||xml.documentElement.namespaceURI!==ns||xml.documentElement.localName!=='worksheet')throw Error('xlsx_sheet');const data=children(xml.documentElement,'sheetData');if(data.length!==1)throw Error('xlsx_sheet');const rows=children(data[0],'row'),seen=new Set();for(const row of rows){const value=row.getAttribute('r');if(!/^[1-9][0-9]{0,6}$/.test(value)||Number(value)>1048576||seen.has(value))throw Error('xlsx_row');seen.add(value);const cells=new Set();for(const cell of children(row,'c')){const ref=cell.getAttribute('r'),at=coordinates(ref);if(at.y!==Number(value)||cells.has(ref))throw Error('xlsx_cell');cells.add(ref);}}
  const merges=all(xml,'mergeCell').map(value=>range(value.getAttribute('ref'))),formulaRanges=all(xml,'f').filter(f=>f.hasAttribute('ref')).map(f=>range(f.getAttribute('ref')));return{xml,data:data[0],rows,merges,formulaRanges,protectedSheet:all(xml,'sheetProtection').length>0};};
 for(const path of files.keys())if(/^xl\/worksheets\/sheet\d+\.xml$/.test(path))sheetInfo(path);
 return{files,documents,workbook,sheets,strings,sheetInfo};
}
const valueOf=(cell,strings)=>{if(!cell)return '';const raw=all(cell,'v')[0]?.textContent||'',type=cell.getAttribute('t');return type==='s'?strings[Number(raw)]||'':type==='inlineStr'?all(cell,'t').map(t=>t.textContent).join(''):type==='b'?raw==='1'?'TRUE':'FALSE':raw||(all(cell,'f')[0]?'='+all(cell,'f')[0].textContent:'');};
const visible=info=>{const rows=info.rows.slice(0,200);if(!rows.length)rows.push(null);const columnCount=Math.min(30,Math.max(1,...rows.flatMap(row=>row?children(row,'c').map(cell=>coordinates(cell.getAttribute('r')).x+1):[1]),...info.merges.map(r=>r.xx+1)));return{rows,columnCount};};
export function editedXlsxXML(bytes,changes){
 const doc=xlsxDocument(bytes),editedPaths=new Set(),numeric=/^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?$/i;let length=0;if(Object.keys(changes).length>4096)throw Error('xlsx_changes');
 for(const[key,value]of Object.entries(changes)){
  const match=/^c:([0-9]|[12][0-9]):([A-Z]|A[A-D])([1-9][0-9]{0,6})$/.exec(key);if(!match||typeof value!=='string'||(length+=value.length)>98304)throw Error('xlsx_changes');validCharacters(value);const sheet=doc.sheets[Number(match[1])];if(!sheet)throw Error('xlsx_sheet');const ref=match[2]+match[3],at=coordinates(ref),info=doc.sheetInfo(sheet.path),view=visible(info);if(info.protectedSheet||at.x>=view.columnCount||!view.rows.some(row=>Number(row?.getAttribute('r')||1)===at.y)||info.merges.some(r=>covered(r,at))||info.formulaRanges.some(r=>at.x>=r.x&&at.x<=r.xx&&at.y>=r.y&&at.y<=r.yy))throw Error('xlsx_protected');let row=info.rows.find(row=>Number(row.getAttribute('r'))===at.y),cell=row&&children(row,'c').find(c=>c.getAttribute('r')===ref);if(cell&&all(cell,'f').length)throw Error('xlsx_protected');if(valueOf(cell,doc.strings)===value)continue;editedPaths.add(sheet.path);const xml=info.xml;
  if(!row){row=xml.createElementNS(ns,'row');row.setAttribute('r',String(at.y));info.data.append(row);}const fresh=!cell;if(!cell){cell=xml.createElementNS(ns,'c');cell.setAttribute('r',ref);const following=children(row,'c').find(c=>coordinates(c.getAttribute('r')).x>at.x);row.insertBefore(cell,following||null);}const previousType=cell.getAttribute('t'),textType=['s','inlineStr','str'].includes(previousType);for(const child of [...cell.children])if(child.namespaceURI===ns&&['v','is'].includes(child.localName))child.remove();const before=children(cell,'extLst')[0]||null;
  if(!textType&&numeric.test(value.trim())&&Number.isFinite(Number(value))&&(!fresh||!/^0\d/.test(value.trim()))){cell.setAttribute('t','n');const v=xml.createElementNS(ns,'v');v.textContent=String(Number(value));cell.insertBefore(v,before);}else if(previousType==='b'&&/^(true|false)$/i.test(value.trim())){cell.setAttribute('t','b');const v=xml.createElementNS(ns,'v');v.textContent=value.trim().toLowerCase()==='true'?'1':'0';cell.insertBefore(v,before);}else{cell.setAttribute('t','inlineStr');const inline=xml.createElementNS(ns,'is'),text=xml.createElementNS(ns,'t');text.textContent=value;text.setAttributeNS(xmlNS,'xml:space','preserve');inline.append(text);cell.insertBefore(inline,before);}row.removeAttribute('spans');
 }
 if(!editedPaths.size)return null;const output=[];
 for(const[path,xml]of doc.documents)if(/^xl\/worksheets\/sheet\d+\.xml$/.test(path)){
  // Invalidate cached results without rewriting untouched formula sheets
  // that have no cached results in the first place.
  let cleared=false;
  for(const cell of all(xml,'c'))if(all(cell,'f').length){
   for(const v of children(cell,'v')){v.remove();cleared=true}
  }
  if(editedPaths.has(path)||cleared)output.push([path,serialize(xml)]);
 }
 let calc=children(doc.workbook.documentElement,'calcPr')[0];if(!calc){calc=doc.workbook.createElementNS(ns,'calcPr');const following=[...doc.workbook.documentElement.children].find(child=>['oleSize','customWorkbookViews','pivotCaches','smartTagPr','smartTagTypes','webPublishing','fileRecoveryPr','webPublishObjects','extLst'].includes(child.localName));doc.workbook.documentElement.insertBefore(calc,following||null);}calc.setAttribute('fullCalcOnLoad','1');calc.setAttribute('forceFullCalc','1');calc.setAttribute('calcMode','auto');output.push(['xl/workbook.xml',serialize(doc.workbook)]);return new TextEncoder().encode(JSON.stringify(output));
}
export function renderXlsxEditor(bytes,changes,onInput,{controls,status,active=()=>true,managed=false,readOnly=false,pane,position}){
 // The managed host accepts changes to existing scalar cells only. The
 // standalone editor has its own contract. Keep navigation out of changes.
 let path,selectedCell;

 const doc=xlsxDocument(bytes),root=document.createElement('div');root.className='resource-spreadsheet resource-sheet-editor';const select=document.createElement('select');select.setAttribute('aria-label',readOnly?'열람할 워크시트':'편집할 워크시트');select.dataset.resourceXlsxSheet='';doc.sheets.forEach((sheet,index)=>{const option=document.createElement('option');option.value=index;option.textContent=sheet.name;select.append(option);});controls.append(select);
 if(position&&pane){
  const initial=doc.sheets.findIndex(s=>s.path===position.path);
  if(initial>=0)select.value=String(initial);
  root.addEventListener('focusin',event=>{
   if(event.target.dataset.sheet===path)selectedCell=event.target;
  });
  root.rememberSheet=()=>{
   if(!path)return;
   const cell=selectedCell;
   position.path=path;
   position.sheets.set(path,{x:pane.scrollLeft,y:pane.scrollTop,ref:cell?.dataset.cell,
    start:cell?.selectionStart,end:cell?.selectionEnd,direction:cell?.selectionDirection});
  };
  root.restoreSheet=(focusFirst=false)=>{
   if(!active()||!root.isConnected)return;
   const saved=position.sheets.get(path);
   const cell=saved?.ref&&[...root.querySelectorAll('textarea')].find(el=>el.dataset.cell===saved.ref);
   if(cell){
    cell.focus({preventScroll:true});
    cell.setSelectionRange(saved.start,saved.end,saved.direction);
   }else if(focusFirst)root.querySelector('textarea:not([readonly])')?.focus({preventScroll:true});
   pane.scrollLeft=saved?.x||0;pane.scrollTop=saved?.y||0;
  };
 }
 const render=()=>{if(!active())return;const index=Number(select.value),sheet=doc.sheets[index],info=doc.sheetInfo(sheet.path),view=visible(info),table=document.createElement('table');let count=0,characters=0;const make=(tag,text)=>{if(++count>20000||(characters+=(text||'').length)>524288)throw Error('xlsx_dom_budget');const n=document.createElement(tag);if(text!=null)n.textContent=text;return n;};const head=make('tr');head.append(make('th',''));for(let column=0;column<view.columnCount;column++)head.append(make('th',columnName(column)));table.append(head);
  const blocked=info.protectedSheet||managed&&(info.merges.length>0||info.formulaRanges.length>0);
  let writable=false;
  for(const row of view.rows){const number=Number(row?.getAttribute('r')||1),tr=make('tr');tr.append(make('th',number));for(let column=0;column<view.columnCount;column++){const ref=columnName(column)+number,key='c:'+index+':'+ref,cell=row&&children(row,'c').find(c=>c.getAttribute('r')===ref),formula=cell&&all(cell,'f')[0],at={x:column,y:number},merged=info.merges.some(r=>covered(r,at)),formulaArea=info.formulaRanges.some(r=>at.x>=r.x&&at.x<=r.xx&&at.y>=r.y&&at.y<=r.yy),td=make('td'),input=make('textarea');input.rows=1;input.maxLength=98304;input.className='resource-sheet-cell';input.setAttribute('aria-label',sheet.name+' '+ref);input.dataset.cell=ref;input.dataset.sheet=sheet.path;input.dataset.resourceXlsxCell=key;const locked=blocked||!!formula||merged||formulaArea||managed&&!cell;
   if(!locked)writable=true;
   input.readOnly=readOnly||locked;
   if(locked)input.dataset.protected='true';
   if(formula||formulaArea)input.setAttribute('aria-description','수식 셀 · 읽기 전용');else if(merged)input.setAttribute('aria-description','병합된 셀');else if(locked)input.setAttribute('aria-description','읽기 전용');const original=valueOf(cell,doc.strings);input.value=Object.hasOwn(changes,key)?changes[key]:original;if(!input.readOnly)input.oninput=()=>{if(active())onInput(key,input.value);};td.append(input);tr.append(td);}table.append(tr);}
  selectedCell=null;path=sheet.path;root.replaceChildren(table);
  root.dataset.writable=String(writable);
  root.dataset.resourceEditingStatus=blocked?(info.protectedSheet?'보호된 워크시트는 읽기 전용입니다.':'병합 또는 범위 수식이 있는 시트는 읽기 전용입니다.'):readOnly?'확정 값 열람 · 수식과 보호 셀은 수정할 수 없습니다.':'셀 값만 수정합니다. 수식·병합 구조는 유지되며 수식 계산은 원본 프로그램에서 갱신됩니다.';status.textContent=root.dataset.resourceEditingStatus;
 };
 select.onchange=()=>{
  if(!active())return;
  root.rememberSheet?.();
  try{render()}catch(error){
   select.value=String(doc.sheets.findIndex(s=>s.path===path));
   status.textContent='시트를 표시할 수 없습니다. 이전 위치를 유지합니다.';
   return;
  }
  root.restoreSheet?.();
 };
 render();return root;
}
