import {noteHtml,noteMarkup,bindNoteEditor} from './native-notes.js';

// Same private project/participant boundary as the existing browser Save
// checkpoint. Notes are not declarations, tasks, proposals or shared files.
const $=id=>document.getElementById(id);
const maxBytes=1024*1024, maxNotes=32, maxNote=65536;
const empty=()=>({format:'confectory-private-memos-v1',notes:[],tabs:[],active:null});
const bytes=value=>new TextEncoder().encode(value).length;
function decode(raw){
  if(raw===null)return empty();
  if(bytes(raw)>maxBytes)throw Error('개인 메모 보관 한도 초과');
  const state=JSON.parse(raw),ids=new Set();
  if(state?.format!==empty().format||!Array.isArray(state.notes)||state.notes.length>maxNotes||!Array.isArray(state.tabs))throw Error('개인 메모 형식 확인 필요');
  for(const note of state.notes){
    if(!note||!/^([a-f0-9]{8}-){1}[a-f0-9-]{27}$/.test(note.id)||ids.has(note.id)||
       typeof note.name!=='string'||!note.name.trim()||note.name.length>96||
       typeof note.text!=='string'||typeof note.richText!=='string'||bytes(note.text)>maxNote||bytes(note.richText)>maxNote)
      throw Error('개인 메모 문서 형식 확인 필요');
    ids.add(note.id);note.richText=noteHtml(note);
  }
  if(state.tabs.some(id=>!ids.has(id))||new Set(state.tabs).size!==state.tabs.length||state.active!==null&&!state.tabs.includes(state.active))
    throw Error('개인 메모 탭 범위 확인 필요');
  return state;
}
function make(caption,action){const b=document.createElement('button');b.type='button';b.textContent=caption;b.onclick=action;return b;}
export class WorkspaceMemos {
  constructor(identity){this.identity=identity;this.key='confectory-private-memos-v1:'+identity;this.raw=null;this.state=empty();this.failed=false;this.closed=false;this.release=null;this.corrupt=false;}
  async start(){
    try{this.read()}catch(error){this.corrupt=true;this.message=error.message}
    if(!this.corrupt&&navigator.locks?.request){
      let done;const acquired=new Promise(resolve=>done=resolve);
      this.lockTask=navigator.locks.request(this.key,{ifAvailable:true},async lock=>{
        if(!lock||this.closed){done(false);return}
        await new Promise(resolve=>{this.release=resolve;done(true)});
      }).catch(()=>done(false));
      await acquired;
      if(this.release&&!this.closed)try{this.read()}catch(error){this.corrupt=true;this.message=error.message}
    }
    if(this.closed)return;
    this.onStorage=event=>{
      if(event.key!==this.key||this.closed)return;
      if(this.release){if(event.newValue!==this.raw){this.failed=true;this.message='다른 탭 보관 변경 발견 · 이전 입력 보존';this.renderStatus()}}
      else try{this.read();this.render()}catch(error){this.message=error.message;this.renderStatus()}
    };
    window.addEventListener('storage',this.onStorage);
    this.wire();this.render();
  }
  read(){const raw=localStorage.getItem(this.key),state=decode(raw);this.raw=raw;this.state=state;}
  get writable(){return !!this.release&&!this.closed&&!this.corrupt;}
  write(){
    if(!this.writable)return false;
    try{
      const raw=JSON.stringify(this.state);
      if(bytes(raw)>maxBytes||this.state.notes.some(n=>bytes(n.text)>maxNote||bytes(n.richText)>maxNote))throw Error('메모 크기 한도 · 내용 줄이기');
      if(localStorage.getItem(this.key)!==this.raw)throw Error('개인 메모 보관 기준 변경 · 입력 보존');
      localStorage.setItem(this.key,raw);this.raw=raw;this.failed=false;this.message='브라우저에 보관됨';this.renderStatus();return true;
    }catch(error){this.failed=true;this.message=error.message;this.renderStatus();return false}
  }
  show(){if(this.closed)return;$('memo-panel').hidden=false;this.render();}
  close(){
    if(this.closed)return;this.closed=true;this.release?.();this.release=null;
    if(this.onStorage)window.removeEventListener('storage',this.onStorage);
    // A failed write is never silently cleared by the caller's close gate.
    $('memo-panel').hidden=true;
  }
  wire(){
    $('memo-close').onclick=()=>{if(this.failed){this.renderStatus();return}$('memo-panel').hidden=true};
    $('memo-new').onclick=()=>{
      if(!this.writable||this.state.notes.length>=maxNotes)return;
      const id=crypto.randomUUID(),note={id,name:'새 메모 '+(this.state.notes.length+1),text:'',richText:''};
      this.state.notes.push(note);this.state.tabs.push(id);this.state.active=id;this.write();this.render();
    };
    $('memo-open').onclick=()=>this.open($('memo-list').value);
    $('memo-retry').onclick=()=>{if(this.corrupt)return;this.write()};
  }
  open(id){
    if(!this.state.notes.some(note=>note.id===id))return;
    if(!this.state.tabs.includes(id))this.state.tabs.push(id);
    this.state.active=id;if(this.writable)this.write();this.render();
  }
  closeTab(id){
    this.state.tabs=this.state.tabs.filter(key=>key!==id);
    if(this.state.active===id)this.state.active=this.state.tabs.at(-1)||null;
    if(this.writable)this.write();this.render();
  }
  renderStatus(){
    $('memo-status').textContent=this.message||(this.writable?'개인 브라우저 보관 · 공유 안 됨':'다른 탭에서 사용 중이거나 로컬 잠금 미지원 · 읽기 전용');
    $('memo-retry').hidden=!this.failed||!this.writable;
    $('memo-new').disabled=!this.writable||this.state.notes.length>=maxNotes;
  }
  render(){
    if(this.closed)return;const current=$('memo-list').value;
    $('memo-list').replaceChildren(...this.state.notes.map(note=>new Option(note.name,note.id)));
    if(this.state.notes.some(note=>note.id===current))$('memo-list').value=current;
    $('memo-open').disabled=!this.state.notes.length;
    $('memo-tabs').replaceChildren();
    for(const id of this.state.tabs){
      const note=this.state.notes.find(n=>n.id===id);if(!note)continue;
      const tab=make(note.name,()=>this.open(id));tab.dataset.memoTab=id;tab.setAttribute('aria-pressed',String(this.state.active===id));
      const close=make('×',()=>this.closeTab(id));close.dataset.memoTabClose=id;close.setAttribute('aria-label',note.name+' 탭 닫기');$('memo-tabs').append(tab,close);
    }
    const host=$('memo-document');host.replaceChildren();
    const note=this.state.notes.find(n=>n.id===this.state.active);
    if(note){
      const title=document.createElement('input');title.value=note.name;title.maxLength=96;title.dataset.memoTitle=note.id;title.disabled=!this.writable;
      title.onchange=()=>{if(!this.writable)return;const name=title.value.trim();if(name){note.name=name;this.write();this.render()}else title.value=note.name};
      const remove=make('메모 삭제',()=>{if(!this.writable||!confirm('이 브라우저의 개인 메모를 삭제할까요?'))return;this.state.notes=this.state.notes.filter(n=>n.id!==note.id);this.closeTab(note.id)});
      remove.disabled=!this.writable;host.append(title,remove);
      const composer=document.createElement('div');composer.innerHTML=noteMarkup(note);host.append(composer);
      const editor=composer.querySelector('[data-note-editor]');editor.style.cssText='min-height:100px;padding:8px;border:1px solid #53677b;white-space:pre-wrap;overflow-wrap:anywhere;';
      const toolbar=composer.querySelector('[role=toolbar]');toolbar.style.cssText='display:flex;flex-wrap:wrap;gap:4px;margin:4px 0;';
      if(!this.writable){editor.contentEditable='false';for(const item of toolbar.querySelectorAll('button,input,select'))item.disabled=true;}
      bindNoteEditor(composer,note,()=>this.write(),()=>this.writable);
    }
    this.renderStatus();
  }
}
