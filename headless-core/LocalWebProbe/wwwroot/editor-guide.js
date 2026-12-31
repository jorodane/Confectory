// v923 editor vocabulary is shipped data. No project objects, markup from
// declarations or executable examples are imported into that dictionary.
(() => {
  'use strict';
  let vocabulary, current;
  async function readVocabulary(){
    if(vocabulary)return vocabulary;
    const reply=await fetch('/editor-vocabulary.json',{credentials:'omit'});
    if(!reply.ok)throw Error('Vocabulary unavailable');
    const {entries,interface:ui}=await reply.json(),byId=new Map(entries.map(item=>[item.id,item]));
    if(!entries.length||byId.size!==entries.length||entries.some(item=>item.relatedIds.some(id=>!byId.has(id))))throw Error('Vocabulary mismatch');
    return vocabulary={entries,byId,ui};
  }
  let loading;
  function dictionary(){
    return loading??=readVocabulary().catch(e=>{loading=null;throw e});
  }
  function tr(text,fallback=text){
    const data=vocabulary?.ui,lang=appUI.locale;
    if(!data||lang==='ko')return text;
    const row=Object.hasOwn(data.translated,text)?data.translated[text]:null;
    const label=row?.[data.langs.indexOf(lang)]??row?.[0];
    return label&&label!==text?label:fallback
  }
  const termText=(item,key='name')=>tr(item[key],item[key+'En']||item[key]);
  const strip=s=>s.trim().replace(/\s*[:：]\s*$/,'');
  const titles='h3,legend,dt,th,label,[data-ui],[data-i18n-ui],.browser-property-label,.property-data-type-label,.language-detail-heading strong';
  // Only editor chrome. User content, native inputs, graph cells and
  // executable controls must keep their original event and text targets.
  const skip='.editor-guide,.editor-term-link,.editor-term-help,[data-i18n-ignore],[contenteditable],input,textarea,select,option,code,pre,[translate=no],.object-delete-confirm,.object-title-name,[data-inline-name],.bp-node,.participant-expanded-card,.home-side,.identity,[data-authored],.messages,.chat-log,[role=log],.office-scene';
  function installLinks(data){
    const {aliases}=data.ui,index=new Map(),labels=new Map();
    function rebuild(){
      index.clear();labels.clear();
      for(const item of data.entries){
        for(const name of [item.name,item.nameEn,termText(item)].filter(Boolean)){
          if(!index.has(name))index.set(name,item);
          else if(index.get(name)!==item)index.set(name,null);
        }
        // A typed search survives a locale switch. Only localized display
        // names enter this search index, never a user's document aliases.
        labels.set(item.id,[...new Set([item.name,item.nameEn,termText(item),
          ...(data.ui.translated[item.name]||[])].filter(Boolean))]);
      }
      for(const [name,key] of Object.entries(aliases)){
        index.set(name,data.byId.get(key));labels.get(key).push(name);
      }
      data.labels=labels;
    }
    rebuild();
    function caption(link,item){
      const title=tr('백과사전')+' · '+termText(item);
      link.title=title;
      // editor-language covers common labels. Use the same glossary fallback
      // for type chips that do not yet have a shell translation.
      const key=link.parentElement?.dataset.ui;
      if(key&&appUI.t(key)===key&&key===item.name&&link.textContent!==termText(item))link.textContent=termText(item);
      if(link.dataset.editorTermHelp)link.setAttribute('aria-label',title);
    }
    function decorate(host){
      if(host.closest(skip+',button,a,summary'))return;
      const special=host.matches('h3')&&host.querySelector('[data-language-list-toggle] .language-list-title');
      if(special){
        const item=index.get(strip(special.dataset.ui||special.textContent));
        let help=host.querySelector('.editor-term-help');
        if(!item){help?.remove();return}
        if(!help){help=button('ⓘ',null);help.className='editor-term-help';host.append(help)}
        help.dataset.editorTermHelp=item.id;caption(help,item);
        return
      }
      if(host.matches('[data-field]>label:not([data-ui])')||host.dataset.uiPrefix||host.dataset.uiSuffix)return;
      for(const text of [...host.childNodes]){
        if(text.nodeType!==3||!text.data.trim())continue;
        const source=strip(host.dataset.ui||text.data),item=index.get(source);
        if(!item)continue;
        const link=node('span',text.data);
        link.className='editor-term-link';link.tabIndex=0;link.setAttribute('role','link');
        link.dataset.editorTerm=item.id;caption(link,item);text.replaceWith(link)
      }
    }
    // Initial pass, then added subtrees and changed text only. A frame
    // update or pointer motion outside these labels does no dictionary work.
    const pending=new Set();
    let scheduled=false;
    function scan(root){
      if(!root.isConnected||root.closest(skip))return;
      if(root.matches(titles))decorate(root);
      for(const el of root.querySelectorAll(titles))decorate(el)
    }
    function schedule(el){
      if(!el||!el.isConnected||el.matches(skip)||(!el.childElementCount&&!el.matches(titles)))return;
      pending.add(el);
      if(scheduled)return;
      scheduled=true;
      requestAnimationFrame(()=>{
        scheduled=false;
        for(const root of pending)if(!pending.has(root.parentElement))scan(root);
        pending.clear()
      });
    }
    new MutationObserver(changes=>{
      for(const change of changes){
        if(change.type==='characterData'){
          const el=change.target.parentElement;
          if(el?.matches(titles))schedule(el);
          continue
        }
        for(const child of change.addedNodes){
          if(child.nodeType===1)schedule(child);
          else if(child.nodeType===3&&change.target.matches(titles))schedule(change.target)
        }
      }
    }).observe(document.body,{subtree:true,childList:true,characterData:true});
    window.addEventListener('confectory:display-language',()=>{
      rebuild();
      for(const link of document.querySelectorAll('.editor-term-link,.editor-term-help')){
        const item=data.byId.get(link.dataset.editorTerm||link.dataset.editorTermHelp);
        if(item)caption(link,item)
      }
      current?.language();
      schedule(document.body)
    });
    function trigger(event){
      const link=event.target.closest?.('.editor-term-link,.editor-term-help');
      if(!link||!event.isTrusted||event.defaultPrevented)return;
      if(event.type==='keydown'&&(event.isComposing||event.ctrlKey||event.altKey||event.metaKey||event.shiftKey||!['Enter',' '].includes(event.key)))return;
      event.preventDefault();event.stopImmediatePropagation();
      if(event.repeat)return;
      const term=link.dataset.editorTerm||link.dataset.editorTermHelp;
      if(!data.byId.has(term))return;
      link.focus({preventScroll:true});
      if(typeof window.openEditorGuide==='function')window.openEditorGuide({term});
      else open(null,{term})
    }
    document.addEventListener('click',trigger,true);
    document.addEventListener('keydown',trigger,true);
    scan(document.body)
  }
  function boot(){dictionary().then(installLinks).catch(()=>{});}
  if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',boot,{once:true});
  else queueMicrotask(boot);


  function node(tag,text){
    const el=document.createElement(tag);if(text!==undefined)el.textContent=text;return el;
  }
  function button(text,run){
    const el=node('button',text);el.type='button';el.onclick=run;return el;
  }
  const lower=value=>value.trim().toLocaleLowerCase();
  const style=node('style',`
    .editor-term-link{cursor:help;text-decoration:underline dotted;text-underline-offset:3px;text-decoration-color:#95abb6}
    .editor-term-link:hover,.editor-term-link:focus-visible,.editor-term-help:hover{color:#89ead8;text-decoration-color:currentColor}
    .editor-term-link:focus-visible,.editor-term-help:focus-visible{outline:2px solid #ffcb81;outline-offset:2px}
    .editor-term-help{display:inline-grid;place-items:center;width:24px;min-width:24px;height:24px;padding:0;border:0;color:#bed5dc}
    .editor-guide{box-sizing:border-box;width:min(61rem,96vw);height:min(43rem,90dvh);padding:1rem;border:1px solid #608294;border-radius:.85rem;
      background:#142531;color:#e7f2f5;overflow:hidden;box-shadow:0 18px 70px #0008}
    .editor-guide::backdrop{background:#061118ae}
    .editor-guide[open]{display:flex;flex-direction:column;gap:.65rem}
    .editor-guide .guide-tools{display:flex;flex-wrap:wrap;gap:.4rem;align-items:center}
    .editor-guide button,.editor-guide input{font:inherit;font-size:.91rem;text-align:left;padding:.44rem .65rem;border:1px solid #506876;
      border-radius:.42rem;background:#1b3240;color:inherit;overflow-wrap:anywhere}
    .editor-guide button:hover{border-color:#63ddc4;color:#aeffec}
    .editor-guide button[aria-pressed=true],.editor-guide button[aria-current=true]{border-color:#63ddc4;background:#164446;color:#aeffec}
    .editor-guide button:focus-visible,.editor-guide summary:focus-visible{outline:2px solid #ffcc72}
    .editor-guide [data-guide-close]{margin-left:auto}
    .editor-guide input{flex:1;min-width:8rem}
    .editor-guide .guide-split{display:grid;grid-template-columns:minmax(12rem,33%) minmax(0,1fr);min-height:0;flex:1}
    .editor-guide .guide-list,.editor-guide article{overflow:auto;overscroll-behavior:contain;overflow-wrap:anywhere}
    .editor-guide .guide-list{padding-right:.55rem}
    .editor-guide summary{padding:.5rem;color:#a1c1ce;cursor:pointer}
    .editor-guide .guide-list button{display:block;width:100%;margin:.18rem 0}
    .editor-guide article{padding:0 1rem;border-left:1px solid #456070}
    .editor-guide small{display:block;color:#aed2dd}
    .editor-guide h2{color:#adffef;font-size:1.35rem;margin:.45rem 0}
    .editor-guide h3{font-size:1rem;margin:1rem 0 .35rem}
    .editor-guide p,.editor-guide pre{white-space:pre-wrap;line-height:1.55;margin:.45rem 0}
    .editor-guide pre{background:#0d1c25;padding:.75rem;overflow:auto;max-height:14rem}
    .editor-guide article button{margin:.3rem .3rem 0 0}
    @media(max-width:630px){.editor-guide{padding:.6rem}.editor-guide .guide-split{grid-template-columns:minmax(0,1fr);grid-template-rows:35% minmax(0,1fr)}
      .editor-guide article{border:0;border-top:1px solid #456070;padding:.55rem .1rem}}
  `);
  document.head.append(style);

  function open(project=null,{term=null,documentId=null}={}){
    current?.close();
    const opener=document.activeElement,owner=opener?.parentElement,openingTerm=opener?.dataset.editorTerm;
    const dialog=node('dialog'),list=node('div'),article=node('article'),count=node('small'),search=node('input');
    const root=node('div'),toolbar=node('div'),filters=node('div');
    dialog.className='editor-guide';dialog.setAttribute('aria-label','백과사전');
    list.className='guide-list';list.dataset.glossaryList='';article.dataset.glossaryArticle='';
    root.className='guide-split';toolbar.className=filters.className='guide-tools';
    search.type='search';search.maxLength=128;search.dataset.glossarySearch='';search.autocomplete='off';
    count.setAttribute('role','status');
    let mode=documentId?'project':'terms',id=documentId||term,serial=0,lookup=0,source=null,results=null,related=new Set();
    const trail=[],closed=new Set();
    source=vocabulary;
    const valid=()=>dialog.open&&(!project||project.active());
    const resize=new ResizeObserver(()=>{
      // Reflow from side by side to stacked panes must not bury the selection.
      if(valid())list.querySelector('[aria-current=true]')?.scrollIntoView({block:'nearest'});
    });
    const close=()=>{resize.disconnect();serial++;lookup++;if(current?.dialog===dialog)current=null;dialog.close();dialog.remove();if(opener?.isConnected&&opener!==document.body)opener.focus({preventScroll:true});
      else if(openingTerm&&owner?.isConnected)requestAnimationFrame(()=>{
        if(!current&&document.activeElement===document.body)
          [...owner.querySelectorAll('.editor-term-link')].find(el=>el.dataset.editorTerm===openingTerm)?.focus({preventScroll:true})
      })};
    function record(){
      if(trail.length>=48)trail.shift();
      trail.push({mode,id,query:search.value,results,top:list.scrollTop,offset:article.scrollTop});
    }
    const back=button('← 이전',()=>{
      const prior=trail.pop();if(!prior)return;
      mode=prior.mode;id=prior.id;search.value=prior.query;results=prior.results;lookup++;
      draw(prior);
    });
    back.dataset.guideBack='';
    function switchTo(scope,key){
      if(!valid())return;
      record();mode=scope;id=key;results=null;search.value='';lookup++;draw();
    }
    const basic=button('에디터 용어',()=>switchTo('terms',null));
    const docs=button('프로젝트 문서',()=>switchTo('project',null));
    docs.dataset.guideProject='';basic.dataset.guideTerms='';
    const done=button('닫기',close);done.dataset.guideClose='';
    const find=button('확정 설명 검색',()=>lookupText(false)),more=button('더 보기',()=>lookupText(true));
    find.dataset.guideFind='';more.dataset.guideMore='';
    const heading=node('strong');toolbar.append(heading,basic);if(project)toolbar.append(docs);
    toolbar.append(back,done);filters.append(search,find,more);
    root.append(list,article);dialog.append(toolbar,filters,count,root);
    async function lookupText(append){
      const query=search.value.trim();
      if(!valid()||mode!=='project'||!query||append&&!results?.next)return;
      const request=++lookup;count.textContent=tr('확정 설명 조회 중…','Looking up saved descriptions…');
      try{
        const page=await project.search(query,append?results:null);
        if(!valid()||request!==lookup)return;
        results={revision:page.revision,next:page.next,ids:new Set([...(append?results.ids:[]),...page.rows.map(row=>row.id)])};
        id=null;draw();
      }catch{
        if(valid()&&request===lookup){results=null;id=null;draw();count.textContent=tr('설명을 확인하지 못했습니다. 다시 검색하세요.','Could not load descriptions. Please search again.')}
      }
    }
    function showTerm(item){
      article.append(node('small',tr(item.category)),node('h2',item.icon+' '+termText(item)),
        node('p',termText(item,'description')),node('h3',tr('네이티브')),node('code',item.programmingConcept),node('p',termText(item,'programmingDescription')));
      if(item.programmingCode){
        const code=node('pre',item.programmingCode);code.tabIndex=0;code.setAttribute('aria-label',tr('코드 예시','Code example'));
        article.append(node('small',tr('개념 코드','Example')+' · '+item.programmingLanguage),code);
      }
      article.append(node('h3',tr('사용 예')),node('p',termText(item,'example')));
      if(item.relatedIds.length)article.append(node('h3',tr('관련 용어')));
      for(const key of item.relatedIds){
        const target=source.byId.get(key);
        const link=button(target.icon+' '+termText(target)+' ↗',()=>switchTo('terms',key));
        link.dataset.glossaryRelated=key;article.append(link);
      }
    }
    function unavailable(){
      article.replaceChildren(node('p',tr('연결된 항목을 찾을 수 없거나 현재 열 권한이 없습니다.','The item is unavailable or you do not have access.')));
    }
    async function showDocument(key,ticket,offset){
      if(!project.item(key))return unavailable();
      article.replaceChildren(node('p',tr('확정 내용 확인 중…','Reading saved content…')));
      let data;
      try{data=await project.read(key)}catch{}
      if(!valid()||ticket!==serial)return;
      const item=project.item(key);
      if(!item||!data)return unavailable();
      article.replaceChildren(node('small',item.detail),node('h2',item.name),node('h3',tr('확정 설명')),
        node('p',data.body||tr('등록된 설명이 없습니다.','No saved description.')));
      const jump=button(data.editable?tr('편집 위치 열기','Go to editor'):tr('선언 위치 열기','Go to declaration'),()=>{
        if(!valid()||!project.item(key))return unavailable();
        close();project.jump(key);
      });
      jump.dataset.guideJump=key;article.append(jump);
      if(data.term&&source?.byId.has(data.term)){
        const help=button(termText(source.byId.get(data.term))+' ↗',()=>switchTo('terms',data.term));
        help.dataset.editorTerm=data.term;article.append(help);
      }
      if(data.edges.length)article.append(node('h3',tr('관련 선언')));
      for(const edge of data.edges){
        related.add(edge.id);
        const to=project.item(edge.id);
        if(!to){article.append(node('small',tr('연결된 항목을 찾을 수 없습니다.','Related item unavailable.')));continue}
        const link=button(edge.label+' · '+to.name+' ↗',()=>switchTo('project',edge.id));
        link.append(node('small',to.detail));link.dataset.guideRelated=edge.id;article.append(link);
      }
      article.scrollTop=offset;
    }
    function select(item,offset=0){
      const ticket=++serial;related.clear();article.replaceChildren();
      for(const row of list.querySelectorAll('[data-guide-row]'))row.setAttribute('aria-current',String(row.dataset.guideRow===id));
      if(mode==='project'){
        if(id)return showDocument(id,ticket,offset);
        article.append(node('p',tr('선언을 선택하면 권한이 있는 확정 설명과 관련 위치를 확인할 수 있습니다. 개인 메모와 초안은 검색하지 않습니다.','Select a declaration to see its saved description and related items. Personal notes and drafts are excluded.')));
      }else if(item)showTerm(item);
      else if(list.querySelector('[data-glossary-term]'))article.append(node('p',tr('같은 이름의 용어가 있습니다. 분류를 보고 선택하세요.','Select a term by category.')));
      article.scrollTop=offset;
    }
    function localize(){
      heading.textContent=tr('백과사전');
      dialog.setAttribute('aria-label',heading.textContent);
      basic.textContent=tr('에디터 용어');
      docs.textContent=tr('프로젝트 문서','Project documents');
      done.textContent=tr('닫기');back.textContent='← '+tr('이전');
      find.textContent=tr('확정 설명 검색','Search saved descriptions');more.textContent=tr('더 보기','More')
    }
    function draw(prior){
      if(!valid())return;
      const terms=mode==='terms',q=lower(search.value);
      localize();back.disabled=!trail.length;
      basic.setAttribute('aria-pressed',String(terms));docs.setAttribute('aria-pressed',String(!terms));
      search.placeholder=terms?tr('용어, 네이티브 개념, 코드 검색','Search terms, concepts and code'):
        tr('선언 이름·팩 검색 또는 확정 설명 검색','Find declarations, packs or saved descriptions');
      search.setAttribute('aria-label',search.placeholder);
      find.hidden=terms;find.disabled=!q;more.hidden=terms||!results?.next;
      list.replaceChildren();
      if(terms&&!source){count.textContent=tr('기본 용어를 불러오는 중…','Loading terminology…');article.replaceChildren();serial++;return}
      const rank=item=>{
        const keys=[...(source.labels?.get(item.id)||[]),item.name,item.nameEn,item.id,...item.programmingConcept.split(' / ')].filter(Boolean).map(lower);
        return keys.includes(q)?0:keys.some(v=>v.includes(q))?1:2;
      };
      const matches=terms?source.entries.filter(i=>lower([...(source.labels?.get(i.id)||[]),tr(i.category),i.name,i.nameEn,i.id,i.category,i.description,i.descriptionEn,i.example,i.exampleEn,
        i.programmingConcept,i.programmingDescription,i.programmingDescriptionEn,i.programmingCode].join(' ')).includes(q))
        .sort((a,b)=>rank(a)-rank(b)):
        project.items().filter(item=>results?results.ids.has(item.id):lower(item.name+' '+item.detail).includes(q));
      count.textContent=(results?tr('확정 설명','Saved description')+' r'+results.revision+' · ':'')+matches.length+
        (appUI.locale==='ko'?(terms?'개 용어':'개 선언'):' · '+(terms?basic:docs).textContent);
      if(terms&&q&&matches.length>1&&rank(matches[0])===0&&rank(matches[1])===0&&!prior)id=null;
      if(terms&&matches.length&&(!matches.some(t=>t.id===id)||rank(matches[0])<rank(source.byId.get(id)))){
        // A same-name search is not an unambiguous selection.
        id=q&&rank(matches[0])===0&&matches[1]&&rank(matches[1])===0?null:matches[0].id;
      }
      const selected=matches.find(t=>t.id===id);
      if(terms&&!matches.length)id=null;
      if(!matches.length)list.append(node('p',tr('검색 결과가 없습니다.','No results.')));
      const groups=new Map();
      for(const item of matches){
        let group=groups.get(item.category);
        if(!group){
          group=node('details');group.open=!!q||!closed.has(mode+item.category)||selected?.category===item.category;
          const caption=node('summary',item.category);group.append(caption);
          const scope=mode+item.category;
          group.ontoggle=()=>{if(!q&&group.isConnected)group.open?closed.delete(scope):closed.add(scope)};
          groups.set(item.category,group);list.append(group);
        }
        const row=button(terms?item.icon+' '+termText(item):item.name,()=>{
          if(id!==item.id)record();
          id=item.id;back.disabled=!trail.length;select(item);
        });
        row.dataset.guideRow=item.id;
        if(terms)row.dataset.glossaryTerm=item.id;
        else{row.dataset.guideDocument=item.id;row.append(node('small',item.detail))}
        group.append(row);
      }
      for(const [name,group] of groups)group.firstChild.textContent=(terms?tr(name):name)+' '+(group.childElementCount-1);
      select(selected,prior?.offset||0);
      if(prior)list.scrollTop=prior.top;
      else list.querySelector('[aria-current=true]')?.scrollIntoView({block:'nearest'});
    }
    search.oninput=()=>{lookup++;results=null;if(mode==='project')id=null;draw()};
    list.onkeydown=e=>{
      if(e.isComposing||e.altKey||e.ctrlKey||e.metaKey||e.shiftKey||!['ArrowUp','ArrowDown','Home','End'].includes(e.key))return;
      const options=[...list.querySelectorAll('details[open] [data-guide-row]')];if(!options.length)return;
      e.preventDefault();
      const index=options.indexOf(e.target);
      const next=e.key==='Home'?options[0]:e.key==='End'?options.at(-1):index<0?
        (e.key==='ArrowDown'?options.find(b=>e.target.compareDocumentPosition(b)&4):options.findLast(b=>e.target.compareDocumentPosition(b)&2)):
        options[Math.min(options.length-1,Math.max(0,index+(e.key==='ArrowDown'?1:-1)))];
      next?.click();next?.focus();
    };
    dialog.onkeydown=e=>{
      // A nested Home preferences dialog may have consumed the browser's
      // native close request. Handle Escape inside the active guide only.
      if(e.key==='Escape'&&!e.isComposing&&!e.defaultPrevented){
        e.preventDefault();e.stopPropagation();if(!e.repeat)close();return
      }
      e.stopPropagation();
      if(!e.isComposing&&e.key==='Enter'&&e.target===search&&mode==='project'){e.preventDefault();lookupText(false)}
    };
    dialog.oncancel=e=>{e.preventDefault();close()};
    current={dialog,close,language(){
      if(!valid())return;
      const focus=document.activeElement,buttonKey=focus?.dataset.guideRow;
      draw({top:list.scrollTop,offset:article.scrollTop});
      if(buttonKey)[...list.querySelectorAll('[data-guide-row]')].find(r=>r.dataset.guideRow===buttonKey)?.focus({preventScroll:true})
    },changed(key){
      if(!valid()||!project)return;
      for(const item of trail)if(item.mode==='project')item.results=null;
      if(mode!=='project')return;
      lookup++;
      if(results){
        results=null;more.hidden=true;list.replaceChildren();
        count.textContent=tr('확정 내용 변경 · 설명을 다시 검색하세요.','Saved content changed. Search again.');
      }
      if(key===id||related.has(key)){
        serial++;
        if(!project.item(id))unavailable();
        else article.replaceChildren(node('p',tr('확정 설명 또는 연결이 변경되었습니다.','The saved description or its references changed.')),
          button(tr('다시 확인','Check again'),()=>select(project.item(id))));
      }
      for(const row of list.querySelectorAll('[data-guide-document]'))if(!project.item(row.dataset.guideDocument))row.remove();
    }};
    document.body.append(dialog);dialog.showModal();resize.observe(list);draw();search.focus({preventScroll:true});
    if(!source)dictionary().then(data=>{
      if(!valid())return;
      source=data;draw();
    }).catch(()=>{if(valid()&&mode==='terms')count.textContent='용어를 불러오지 못했습니다. 닫고 다시 여세요.'});
  }
  window.EditorGuide={open,close:()=>current?.close(),changed:id=>current?.changed(id)};
})();
