using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    async Task ExerciseTableWindows(string source,string store,string digest,string left,string right,string other,string common)
    {
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string config=source+"-home.json";
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Tables",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest,collaborationOwnerHash=hash}}}));
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string E(string css)=>In("document.querySelector("+J(css)+")");
        string Sheet(int i)=>"document.querySelectorAll('[data-sheet]')["+i+"]";
        string Part(int i,string css)=>In(Sheet(i)+"?.querySelector("+J(css)+")");
        string Row(string id)=>"[data-table-row='"+id+"']";
        string Types(int i)=>Part(i,"[data-sheet-schema]");
        string TypeCell(int i,string owner,string field)=>Part(i,"[data-sheet-type][title='"+owner+" / "+field+"']");
        string Score(int i,string id)=>Part(i,Row(id)+" [data-table-field=Score] input");
        string Field(string id)=>"documents.get("+J(id)+")?.fields.get('Score')";
        async Task Enter(HomeHost host,Page p)
        {
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
        }
        async Task Pick(Page p,string id)
        {
            await p.Fill(E("#catalog-search"),id.Split("::")[1]);
            await p.Click(E("[data-select-id='"+id+"']"));
        }
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);
            await p.Viewport(2048,1080);await Enter(host,p);return p;
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);
            await Pick(p,left);await p.Click(E("#sheet-new"));
            await p.Wait(Score(0,left)+"?.value==='1'");
            await p.Eval(Part(0,"h3")+".focus()");await p.KeyPress("F2","F2",113,0);
            await p.Fill(Part(0,"[data-sheet-name]"),"점수 비교");await p.Enter();
            await p.Wait(Part(0,"h3")+"?.textContent==='점수 비교'");
            await p.Click(E("#selection-clear"));await Pick(p,other);await p.Click(E("#sheet-new"));
            await p.Wait(Score(1,other)+"?.value==='3'");
            await p.Click(E("#selection-clear"));
            string from=Part(0,"[data-sheet-object]"),into=Part(1,"[role=status]");
            await p.ProjectPointer(from,into);
            await p.Wait(Score(1,left)+"?.value==='1'");
            await p.ProjectPointer(from,into);
            await p.Wait(into+".textContent.includes('이미')");
            await p.Fill(E("#catalog-search"),"Tableright");
            await p.ProjectPointer(E("[data-browse-id='"+right+"']"),into);
            await p.Wait(Score(1,right)+"?.value==='2'");
            await Pick(p,common);await Pick(p,left);
            await p.ProjectPointer(E("[data-browse-id='"+left+"']"),into);
            await p.Wait(into+".textContent.includes('전체')");
            That((await p.Eval(In(Sheet(1)+".querySelectorAll('[data-table-row]').length===3&&windows.size===2")))!.GetValue<bool>(),"Invalid drop created rows or windows");
            await p.Click(E("#selection-clear"));
            await p.Fill(Score(1,left),"71");
            await p.Wait(Score(0,left)+".value==='71'&&"+Score(1,other)+".value==='3'");
            await p.Click(Part(1,Row(left)+" [data-sheet-remove]"));
            await p.Click(Part(1,"[data-sheet-accept]"));await p.Wait("!"+Score(1,left));
            await p.Click(Part(1,"[data-sheet-undo]"));await p.Wait(Score(1,left)+"?.value==='71'");
            // Search cannot turn a mixed sheet into a homogeneous one.
            await p.Wait(Types(1)+".disabled");
            await p.Fill(Part(1,"input[type=search]"),"Tableleft");await p.Wait(Types(1)+".disabled");
            await p.Fill(Part(1,"input[type=search]"),"");
            await p.Click(Types(0));
            string inheritedType=TypeCell(0,common,"Score");
            await p.Wait(inheritedType+"?.textContent.includes('single · general · int')&&"+TypeCell(0,Id("LeftSchema"),"Label")+"?.textContent.includes('string')");
            await p.Wait(Score(0,left)+".value==='71'&&!"+Types(1)+".checked");
            await p.Click(Part(0,"[data-sheet-visit]"));await p.Wait(In("windows.get("+J(left)+")?.fields.get('Score').input.value==='71'"));
            await p.Click(In("[...windows.get("+J(left)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
            That(Frames(store).Count==0,"Layout or draft submitted");
            foreach(var (id,owner) in new[]{(left,common),(other,Id("UnrelatedSchema"))})
            {
                string header=In("(()=>{const t="+Sheet(1)+",c=t.querySelector("+J(Row(id)+" [data-table-field=Score]")+");return t.querySelectorAll('thead th')[c.cellIndex]})()");
                await p.ProjectPointer(header);
                await p.Click(E("#window-popup [data-definition-owner='"+owner+"']"));
                await p.Wait(In("activePanel==="+J(owner)+"&&document.activeElement.dataset.definitionField==='Score'"));
                await p.Click(In("[...windows.get("+J(owner)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
            }
            // A detached copy has its own orientation, filter and member list.
            // Editing a transposed cell still updates both earlier windows.
            await p.Click(Part(1,"[data-sheet-copy]"));await p.Wait(Score(2,left)+"?.value==='71'");
            await p.Click(Part(2,"[data-sheet-flip]"));
            string Flipped(string id)=>Part(2,"[data-sheet-member='"+id+"'][data-table-field=Score] input");
            string search=Part(2,"input[type=search]");
            await p.Fill(search,"Tableleft");
            await p.Wait(Flipped(right)+".closest('td').hidden&&!"+Flipped(left)+".closest('td').hidden&&!"+Score(1,right)+".closest('tr').hidden");
            await p.Fill(Flipped(left),"73");await p.Wait(Score(1,left)+".value==='73'&&"+Score(0,left)+".value==='73'");
            await p.Fill(Score(1,left),"71");await p.Wait(Flipped(left)+".value==='71'");
            string ScoreHead(int i)=>In("(()=>{const t="+Sheet(i)+",cell=t?.querySelector("+J(Row(left)+" [data-table-field=Score]")+");return cell&&t.querySelectorAll('thead th')[cell.cellIndex]})()");
            string Sort(int i)=>ScoreHead(i)+".querySelector('[data-sheet-sort]')";
            string Name(int i,string id)=>Part(i,"[data-sheet-object='"+id+"']");
            string FlipHead(string id)=>Part(2,"thead th[data-sheet-member='"+id+"']");
            async Task Grow(string header,bool large)
            {
                await p.Eval(header+".querySelector('[data-table-column-resize]').focus()");
                await p.KeyPress("ArrowRight","ArrowRight",39,large?8:0);
            }
            await Grow(ScoreHead(1),true);await Grow(FlipHead(left),false);
            await p.Wait(ScoreHead(1)+".style.width==='222px'&&"+FlipHead(left)+".style.width==='202px'&&"+ScoreHead(0)+".style.width==='192px'");
            await p.Click(Sort(1));
            await p.Wait(ScoreHead(1)+".getAttribute('aria-sort')==='ascending'");
            await p.Wait(In("!closeNeedsWarning()"));
            // A failed last poll during navigation can disable document fields
            // before pagehide persists placement. Exercise that ordering too.
            string Layout()=>In("JSON.stringify(JSON.parse(sessionStorage.getItem(layoutKey)).panels.filter(p=>p.sheet).map(p=>[p.sheetWidths,p.sheetSort]))");
            var shape=(await p.Eval(Layout())).S();
            That(shape.Contains("222")&&shape.Contains("202")&&shape.Contains("descending"),"Missing widths or sort before reload: "+shape);
            await p.Eval(In("loseConnection('offline');rememberLayout()"));
            That(shape==(await p.Eval(Layout())).S(),"Disconnect rewrote sheet presentation: "+(await p.Eval(Layout())).S());
            await p.Navigate(host.Url);await Enter(host,p);
            await p.Wait(Part(0,"h3")+"?.textContent==='점수 비교'");
            await p.Wait(Types(0)+"?.checked&&"+inheritedType+"?.textContent.includes('int')&&"+Types(1)+".disabled");
            Console.WriteLine("SHEET_TYPE: inherited declaration and local string, mixed filtered rows refused, separate sheet state and dirty value after reload");
            await p.Wait(Score(1,left)+"?.value==='71'&&"+Score(0,left)+"?.value==='71'&&"+Score(1,right)+"?.value==='2'");
            await p.Wait(search+"?.value==='Tableleft'&&"+Flipped(left)+"?.value==='71'&&"+Flipped(right)+".closest('td').hidden");
            await p.Click(Part(2,"[data-sheet-flip]"));await p.Fill(search,"");
            await p.Wait(Score(2,left)+"?.value==='71'&&!"+Score(2,right)+".closest('tr').hidden");
            That(Frames(store).Count==0,"Reload committed a local draft");
            var invite=await host.ParticipantReply("invite shared Reader viewer",true);
            await using var q=await browser.NewPage(host.Url+"project/shared/");
            await q.Fill("document.querySelector('#token')",invite["invitation"].S());await q.Click("document.querySelector('#join')");await q.Wait("connected");
            await q.Fill("document.querySelector('#catalog-search')","Tableleft");
            await q.Click("document.querySelector("+J("[data-select-id='"+left+"']")+")");
            await q.Click("document.querySelector('#sheet-new')");
            string reader="document.querySelector('[data-sheet] [data-table-field=Score] input')";
            await q.Wait(reader+"?.disabled&&"+reader+".value==='1'");
            await q.Click("document.querySelector('[data-sheet-schema]')");
            await q.Wait("document.querySelector("+J("[data-sheet-type][title='"+common+" / Score']")+")?.textContent.includes('int')&&"+reader+".disabled");
            await q.Wait("document.querySelector('[data-sheet] [data-table-fill]').disabled&&document.querySelector('[data-sheet-save]').disabled");
            await p.Wait(ScoreHead(1)+".style.width==='222px'&&"+ScoreHead(1)+".getAttribute('aria-sort')==='ascending'");
            await p.Click(Part(2,"[data-sheet-flip]"));
            await p.Wait(FlipHead(left)+".style.width==='202px'&&"+FlipHead(right)+".style.width==='192px'");
            await p.Click(Part(2,"[data-sheet-flip]"));
            string Source(int i)=>Part(i,"[data-sheet-member='"+left+"'][data-table-field=Score] [data-table-fill]");
            string msg=Part(1,"[role=status]");
            async Task Press(string selector,string key,string code,int vk,int modifiers=0)
            {
                await p.Eval(selector+".focus()");await p.KeyPress(key,code,vk,modifiers);
            }
            // Two properties called Score with unrelated declaration owners cannot be filled together.
            await p.Click(Part(1,"[data-sheet-all]"));
            await Press(Source(1),"Enter","Enter",13);
            await p.Wait(msg+".textContent.includes('채우기 거부')&&"+Score(1,right)+".value==='2'&&"+Score(1,other)+".value==='3'");
            await p.Click(Name(1,left));await Press(Name(1,left),"ArrowDown","ArrowDown",40,8);
            await p.Wait(Name(1,right)+".getAttribute('aria-pressed')==='true'&&"+Name(1,other)+".getAttribute('aria-pressed')==='false'");
            await p.Click(Sort(1));
            string filter=Part(1,"input[type=search]");
            await p.Eval(filter+".focus()");await p.Fill(filter,"Tableleft");
            await p.Wait(Part(1,"[data-sheet-save]")+".disabled&&"+Name(1,right)+".getAttribute('aria-pressed')==='true'");
            string compare=E("#window-popup [data-sheet-open-selected=table]"),separate=E("#window-popup [data-sheet-open-selected=windows]");
            string parent="windows.get("+Sheet(1)+".dataset.sheet)";
            async Task Menu()
            {
                await Press(Name(1,left),"F10","F10",121,8);await p.Wait(compare+"?.isConnected",4);
            }
            string Close(string panel)=>In("[...("+panel+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')");
            await Menu();await p.Click(compare);await p.Wait(msg+".textContent.includes('숨겨진')&&"+In("windows.size===3"));
            await p.Fill(filter,"Table");
            await p.Eval(In("focusPanel("+parent+",true)"));
            await p.ProjectPointer(Name(1,left));await p.Wait(separate+"?.isConnected");
            await p.KeyPress("Escape","Escape",27,0);
            await p.Wait("!"+compare+"&&"+In("document.activeElement.dataset.sheetObject==="+J(left)+"&&windows.size===3"));
            await Menu();await p.Click(Name(1,other));await p.Click(compare);
            await p.Wait("!"+compare+"&&"+In("windows.size===3&&"+parent+".sheet.selected.has("+J(other)+")"));
            await p.Click(Name(1,left));await Press(Name(1,left),"ArrowUp","ArrowUp",38,8);
            await p.Wait(Name(1,right)+".getAttribute('aria-pressed')==='true'");
            await Menu();
            await p.Eval(In("window.removedEntry=catalogEntries.get("+J(right)+");catalogEntries.delete("+J(right)+")"));
            await p.Click(separate);await p.Wait("!"+compare+"&&"+In("windows.size===3"));
            await p.Eval(In("catalogEntries.set("+J(right)+",window.removedEntry);delete window.removedEntry"));
            await Menu();
            await p.Eval(In("window.rawRead=window.fetch;window.fetch=async (url,o)=>{if(String(url).endsWith('/api/read')&&JSON.parse(o.body).id==="+J(right)+"){delete o.headers.Authorization;const r=await rawRead(url,o);window.sheetDenied=r.status;return r}return rawRead(url,o)};true"));
            await p.Click(separate);await p.Wait("!"+compare+"&&"+In("windows.size===3&&[401,403].includes(window.sheetDenied)"));
            // Hold real authenticated responses while the original selection is canceled.
            await p.Eval(In("window.heldReads=0;window.readGate=new Promise(done=>window.releaseGate=done);window.fetch=async (url,o)=>{const r=await rawRead(url,o);if(String(url).endsWith('/api/read')){heldReads++;await readGate}return r};true"));
            await Menu();await p.Click(separate);await p.Wait(In("heldReads===2"));
            await p.KeyPress("Escape","Escape",27,0);await p.Wait("!"+compare);
            await p.Eval(In("releaseGate();window.batchPosts=[];window.fetch=(url,o)=>{if(o?.method==='POST')batchPosts.push(String(url).split('/api/').pop());return rawRead(url,o)};true"));
            await Menu();
            string state=In("(()=>{const w="+parent+",s=w.sheet;return JSON.stringify([w.body.scrollTop,s.table.parentNode.scrollLeft,s.table.parentNode.scrollTop,s.filter.value,s.visible,[...s.selected],s.sort])})()");
            var beforeBatch=(await p.Eval(state)).S();
            await p.Click(compare);await p.Wait(Score(3,left)+"?.value==='71'&&"+Score(3,right)+"?.value==='2'&&!"+Name(3,other));
            await p.Wait(Part(3,"input[type=search]")+".value===''&&"+In("windows.get("+Sheet(3)+".dataset.sheet).sheet.ids.join(',')==="+J(right+","+left)));
            await Menu();await p.Click(separate);await p.Wait(In("windows.size===6&&windows.has("+J(left)+")&&windows.has("+J(right)+")&&!windows.has("+J(other)+")"));
            await p.Fill(In(Field(left)+".input"),"83");await p.Wait(Score(3,left)+".value==='83'&&"+Score(1,left)+".value==='83'");
            await Menu();await p.Click(separate);
            string mirror="[...viewInstances.values()].find(r=>r.source.id==="+J(left)+")";
            await p.Wait(In("viewInstances.size===2&&"+mirror+"?.mirrors.get('Score').input.value==='83'"));
            await p.Fill(In(mirror+".mirrors.get('Score').input"),"71");
            await p.Wait(Score(3,left)+".value==='71'&&"+Score(1,left)+".value==='71'&&"+In(Field(left)+".input.value==='71'"));
            await q.Wait(reader+".disabled&&"+reader+".value==='1'");
            for(int i=0;i<2;i++)await p.Click(Close("[...viewInstances.values()][0]"));
            foreach(var id in new[]{left,right})await p.Click(Close("windows.get("+J(id)+")"));
            await p.Click(Close("windows.get("+Sheet(3)+".dataset.sheet)"));
            await p.Wait(In("windows.size===3&&viewInstances.size===0"));
            That(beforeBatch==(await p.Eval(state)).S()&&Frames(store).Count==0,"Batch presentation changed parent view or persisted data");
            var endpoints=(await p.Eval(In("batchPosts.join(',')"))).S();
            That(endpoints=="read,read,read,read,read,read","Unexpected presentation POSTs: "+endpoints);
            await p.Eval(In("window.fetch=window.rawRead;delete window.rawRead"));
            Console.WriteLine("SHEET_BATCH canceled pending reads; successful comparison, windows, repeated windows and close POSTs: "+endpoints);
            Console.WriteLine("SHEET_BATCH Home: right click, Esc focus, Shift+F10, hidden, stale, removed catalog, denied read, exact sorted subset, two windows and repeated placements share 71/83/71, viewer 1, parent intact r0");
            await p.Fill(filter,"");
            await p.Click(Part(1,"[data-sheet-remove-selected]"));await p.Click(Part(1,"[data-sheet-accept] + button"));
            await p.Wait(Score(1,left)+".value==='71'&&"+Score(1,right)+".value==='2'");
            await p.Click(Sort(1));
            await Press(Source(1),"ArrowDown","ArrowDown",40);
            await p.Wait(Score(2,right)+".value==='71'&&"+Score(1,other)+".value==='3'&&"+msg+".textContent.includes('채우기 완료')");
            await p.Fill(Score(2,right),"2");
            await p.Fill(Score(0,left),"2147483648");
            await Press(Source(1),"Enter","Enter",13);
            await p.Wait(msg+".textContent.includes('채우기 거부')&&"+Score(1,right)+".value==='2'&&"+Score(0,left)+".value==='2147483648'");
            await p.Fill(Score(0,left),"71");
            await Press(Source(1),"Enter","Enter",13);
            await p.Wait(msg+".textContent.includes('채우기 완료')&&"+Score(2,right)+".value==='71'");
            await p.Fill(Score(2,right),"75");
            await Press(Source(1),"Enter","Enter",13);
            await p.Wait(msg+".textContent.includes('채우기 거부')&&"+Score(1,right)+".value==='75'&&"+Score(1,left)+".value==='71'");
            await p.Fill(Score(2,right),"2");
            await p.Click(Sort(2));
            await p.Click(Part(2,"[data-sheet-flip]"));
            await p.Click(In(Sheet(2)+".querySelector('header button[aria-haspopup=menu]')"));
            await p.Click(In("[...document.querySelectorAll('#window-popup [role=menuitem]')].find(b=>b.textContent==='넓게')"));
            await p.Wait(FlipHead(left)+".cellIndex===1&&"+FlipHead(right)+".cellIndex===2");
            await p.ProjectPointer(Source(2),Part(2,"[data-sheet-member='"+right+"'][data-table-field=Score] [data-table-fill]"),cancel:true);
            await p.Wait(Flipped(right)+".value==='2'&&"+Score(1,left)+".value==='71'&&!"+Part(2,".sheet-fill-target"));
            await p.ProjectPointer(Source(2),Part(2,"[data-sheet-member='"+right+"'][data-table-field=Score] [data-table-fill]"));
            await p.Wait(Flipped(right)+".value==='71'&&"+Score(1,right)+".value==='71'&&"+Score(1,other)+".value==='3'");
            await q.Wait(reader+".value==='1'");
            That(Frames(store).Count==0,"Fill, sort or resize wrote the project");
            await p.Click(Part(2,"[data-sheet-save]"));
            await q.Wait(reader+".value==='71'");
            await p.Wait(In(Field(right)+".saved.value===71&&tableGroup===null"));
            That(Frames(store).Count==1,"Sheet fill split the group");
            await p.Click(Part(2,"[data-sheet-group-undo]"));
            await p.Wait(Score(0,left)+".value==='1'&&"+Score(1,right)+".value==='2'&&"+In("tableGroup===null"));
            await q.Wait(reader+".value==='1'");
            That(Frames(store).Count==2,"Sheet undo did not restore one revision");
            await p.Click(Part(2,"[data-sheet-flip]"));
            await p.Fill(Score(0,left),"71");
            await p.Fill(Score(1,right),"72");
            await Pick(p,left);await Pick(p,right);
            await p.Click(E("#table-open"));await p.Wait(In("tableState.open&&!tableState.loading"));
            string key=(await p.Eval(In("tableOptions().find(c=>c.name==='Score').key"))).S();
            await p.Fill(E("#table-column"),key);await p.Click(E("#table-add-column"));
            foreach(string id in new[]{left,right})await p.Click(E("#table-body "+Row(id)+" th input"));
            await p.Click(E("#table-save-selected"));await p.Wait(In("tableGroup===null&&tableState.lastGroupRevision===3"));
            await q.Wait(reader+".value==='71'");await p.Wait(In(Field(right)+".saved.value===72"));
            await p.Click(E("#table-undo-group"));await p.Wait(In("!tableState.undoLoading&&tableGroup===null&&tableState.lastGroupRevision===4"));
            await q.Wait(reader+".value==='1'");await p.Wait(Score(0,left)+".value==='1'&&"+Score(1,right)+".value==='2'");
            await p.Click(E("#table-close"));await p.Fill(Score(0,left),"83");
            await p.Wait(Score(1,left)+".value==='83'&&"+Part(1,Row(left)+" [data-table-field=Label] [data-table-action=save]")+".disabled");
            await p.Click(Part(1,Row(left)+" [data-table-field=Score] [data-table-action=save]"));await q.Wait(reader+".value==='83'");
            That(Frames(store).Count==5,"Table revisions split or duplicated");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);await Pick(p,left);await Pick(p,other);await Pick(p,right);
            await p.Click(E("#sheet-new"));await p.Wait(Score(0,left)+"?.value==='83'&&"+Score(0,other)+"?.value==='3'&&"+Score(0,right)+"?.value==='2'");
            That(Frames(store).Count==5,"Reopened table wrote project");
        }
        pass("Home table windows: ID-based range selection and sort/filter, independent widths on reload, incompatible/invalid/dirty fill refusal, arrow and Enter fill, Escape cancellation, real transposed fill drag and group Save/Undo, pointer row and Finder drops, duplicate and invalid selection refusal, inherited vs unrelated Score header navigation, separate copy, transpose/filter, shared draft reload, reader isolation, local row removal/undo, grouped Save/Undo and direct Save across restart");

        // Separate synthetic project. Same spelling is insufficient: the
        // declaration, membership, owner, root and leaf versions all matter.
        string dir=source+"-compound",db=dir+"-store",cfg=dir+"-home.json";
        string a=Id("Fillone"),b=Id("Filltwo"),c=Id("Fillthree"),wrong=Id("Fillother"),missing=Id("Fillmissing"),unset=Id("Fillunset");
        await tools.Emit(dir);
        string local=Id("External"),library="Integrated.Lib::External";
        Append(dir,"project.cproj","element External object "+J("local.celem")+"; always "+local+";");
        Write(dir,"local.celem",$"object {local} {{ use schema Integrated.Lib::ExternalSchema; data Count = 21; }}");
        foreach(string schema in new[]{"FillSchema","FillAlternate","FillPayload"})
        {
            Append(dir,"project.cproj",$"element {schema} schema \"{schema}.celem\";");
            string fields=schema=="FillPayload"?$"field Label single general string; field Flag single general bool; field Wide single general long; field Points single general int; field Ratio single general float; field Measure single general double; field Link single reference {Id("BaseSchema")}; field Peer single reference Integrated.Lib::ExternalSchema; field PeerTwin single reference Integrated.Lib::ExternalSchema;":
                $"field Payload single compound {Id("FillPayload")}; field Count single general int;";
            Write(dir,schema+".celem",$"schema {Id(schema)} {{ {fields} }}");
        }
        foreach(string id in new[]{a,b,c,wrong,missing,unset})
        {
            string name=id.Split("::")[1],schema=id==wrong?"FillAlternate":"FillSchema";
            Append(dir,"project.cproj",$"element {name} object \"{name}.celem\"; always {id};");
            string label=id==missing?"":$"Label = \"{(id==a?"채우기":name)}\";";
            string boolean=id==unset?"":id==b?"Flag = true;":"Flag = false;";
            string numbers=id==a?"Wide = 9007199254740993; Points = 0; Ratio = 1.25; Measure = 0.0625;":"Wide = 9007199254740992; Points = 19; Ratio = 2.5; Measure = 6.125;";
            Write(dir,name+".celem",$"object {id} {{ use schema {Id(schema)}; data Count = 9; data Payload = {{ {label} {boolean} {numbers} Link = {Id(id==b?"Child":"Base")}; Peer = {(id==b?local:library)}; PeerTwin = {(id==b?local:library)}; }}; }}");
        }
        Append(dir,"project.cproj","element Fillsupplier object \"supplier.celem\"; element Fillinherited object \"inherited.celem\";");
        Write(dir,"supplier.celem",$"object {Id("Fillsupplier")} {{ use schema {Id("FillSchema")}; data Payload = {{ Peer = {library}; }}; }}");
        Append(dir,"project.cproj","element Filloverride object \"override.celem\";");
        Write(dir,"override.celem",$"object {Id("Filloverride")} extends {Id("Fillsupplier")} {{ data Payload = {{ Peer = {local}; }}; }}");
        Write(dir,"inherited.celem",$"object {Id("Fillinherited")} extends {Id("Fillsupplier")} {{ data Count = 2; }}");
        var original=Snapshot(dir);var(approval,_)=await tools.Inspect(dir,db);
        File.WriteAllText(cfg,J(new{projects=new[]{new{id="shared",label="Compound",root=dir,store=db,projectFile=Path.Combine(dir,"project.cproj"),approval,collaborationOwnerHash=hash},new{id="other",label="Other",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest,collaborationOwnerHash=hash}}}));
        string Root(string id)=>"documents.get("+J(id)+")?.fields.get('$data:Payload')";
        string Data(string id,bool saved=false)=>"JSON.parse("+Root(id)+(saved?".saved.value.text":".input.value")+")";
        string CheckRow(string id,string label,bool flag,string link,bool saved=false)=>In("(()=>{const v="+Data(id,saved)+";return v.Label==="+J(label)+"&&v.Flag==="+J(flag)+"&&v.Link.$ref==="+J(Id(link))+"})()");
        string Uses(string id)=>"call('/api/reference-uses?kind=definition&source='+encodeURIComponent("+J(id)+"))";
        async Task VerifyUses(Page p,bool changed)
        {
            var hits=(await p.Eval(In(Uses(local)+".then(r=>r.members.map(m=>m.id+'/'+m.member).sort().join(','))"))).S();
            That(hits==string.Join(",",new[]{b+"/PeerTwin",(changed?c:b)+"/Peer"}.Order(StringComparer.Ordinal)),"Unexpected confirmed uses: "+hits);
        }
        string fill=Part(0,Row(a)+" [data-member-fill=Label]"),accept=E("[data-member-apply]"),dialog=E("[data-member-preview]"),message=Part(0,"[role=status]");
        string count=Part(0,Row(b)+" [data-table-field=Count] input");
        async Task Start(Page p,params string[] ids)
        {
            foreach(string id in ids)await Pick(p,id);
            await p.Click(E("#sheet-new"));
            try{await p.Wait(fill+"?.disabled===false",8);}
            catch(Exception ex){throw new InvalidOperationException("Compound source state: "+await p.Eval(In("JSON.stringify([...documents.values()].map(o=>{const f=o.fields.get('$data:Payload');return [o.id,f?.typedForm?.contract,f?.canWrite,f?.input.disabled,f?.related,f&&staleBasis(f),f&&relatedFields(f).map(x=>[x.canWrite,x.input.disabled])] }))")),ex);}
        }
        async Task Select(Page p,params string[] ids)
        {
            await p.Click(Part(0,"[data-sheet-object='"+a+"']"));
            foreach(var id in ids)await p.Eval(Part(0,"[data-sheet-object='"+id+"']")+".dispatchEvent(new MouseEvent('click',{ctrlKey:true,bubbles:true}))");
        }
        async Task Preview(Page p)
        {
            await p.Click(fill);
            await p.Wait("("+accept+"?.disabled===false||(!"+dialog+"&&"+message+".textContent.includes('채우기 거부')))");
            That((await p.Eval(accept+"?.disabled===false"))!.GetValue<bool>(),"Compound preview unavailable: "+await p.Eval(message+".textContent"));
            await p.Wait(accept+"?.disabled===false&&"+dialog+".textContent.includes('Payload / Label')&&"+dialog+".querySelectorAll('li').length===2&&"+dialog+".textContent.includes('Filltwo')&&"+dialog+".textContent.includes('Fillthree')&&"+dialog+".textContent.includes('채우기')");
        }
        async Task Reject(Page p)
        {
            await p.Eval(message+".textContent=''");
            await p.Click(fill);await p.Wait(message+".textContent.includes('채우기 거부')&&!"+dialog);
            await p.Wait("!"+In(Root(b)+".dirty||"+Root(c)+".dirty"));
        }
        await using(var host=await StartHome(cfg))
        {
            await using var p=await Open(host);
            await Start(p,a,b,c,wrong,missing,unset);
            await p.Fill(count,"47");
            // Two different owners with identical shapes keep distinct columns.
            string typeOne=TypeCell(0,Id("FillSchema"),"Count"),typeTwo=TypeCell(0,Id("FillAlternate"),"Count");
            string typeFlag=TypeCell(0,Id("FillPayload"),"Flag");
            await p.Click(Types(0));
            await p.Wait(typeOne+"?.textContent.includes('int')&&"+typeTwo+"?.textContent.includes('int')&&"+typeFlag+"?.textContent.includes('bool')");
            await p.Click(Part(0,"[data-sheet-flip]"));
            var schemaHead=Part(0,"thead [data-sheet-schema-label]");
            await p.Wait(schemaHead+"?.cellIndex===1&&"+typeFlag+".cellIndex===1");
            await p.Eval(schemaHead+".querySelector('[data-table-column-resize]').focus()");
            await p.KeyPress("ArrowRight","ArrowRight",39,8);await p.Wait(schemaHead+".style.width==='222px'");
            await p.Click(Types(0));await p.Wait("!"+schemaHead+"&&!"+typeFlag);
            await p.Click(Types(0));await p.Wait(schemaHead+"?.style.width==='222px'");
            await p.Click(Part(0,"[data-sheet-flip]"));
            await p.Fill(Part(0,"input[type=search]"),"Filltwo");
            await p.Click(Part(0,"[data-sheet-object='"+b+"']"));
            await p.ProjectPointer(typeFlag);
            var owner=Id("FillPayload");
            await p.Click(E("#window-popup [data-definition-owner='"+owner+"']"));
            await p.Wait(In("activePanel==="+J(owner)+"&&document.activeElement.dataset.definitionField==='Flag'"));
            await p.Click(E("#visit-back"));
            await p.Wait(In("activePanel==="+Sheet(0)+".dataset.sheet")+"&&"+typeFlag+".querySelector('button').matches(':focus')");
            await p.Wait(Part(0,"input[type=search]")+".value==='Filltwo'&&"+Part(0,"[data-sheet-object='"+b+"']")+".getAttribute('aria-pressed')==='true'&&"+count+".value==='47'");
            await p.Fill(Part(0,"input[type=search]"),"");
            await p.Click(In("[...windows.get("+J(owner)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
            That(Frames(db).Count==0,"Schema inspection changed the project");
            Console.WriteLine("SHEET_TYPE: exact compound leaf, two homonymous Count columns, schema width across transpose, right click definition and Back, selection/filter/draft intact");
            await p.Eval(fill+".focus()");await p.KeyPress("ArrowDown","ArrowDown",40,0);
            await p.Wait(accept+"?.disabled===false&&"+dialog+".querySelectorAll('li').length===1");
            await p.KeyPress("Escape","Escape",27,0);await p.Wait("!"+dialog+"&&"+CheckRow(b,"Filltwo",true,"Child"));

            await Select(p,b,wrong);await Reject(p);
            await Select(p,b,missing);await Reject(p);
            string boolHandle=Part(0,Row(a)+" [data-member-fill=Flag]");
            async Task RejectFlag()
            {
                await p.Eval(message+".textContent=''");
                await p.Click(boolHandle);await p.Wait(message+".textContent.includes('채우기 거부')&&!"+dialog);
                await p.Wait(CheckRow(b,"Filltwo",true,"Child")+"&&"+In("!"+Root(b)+".dirty")+"&&"+count+".value==='47'");
            }
            await Select(p,b,wrong);await RejectFlag();
            await Select(p,b,unset);await RejectFlag();
            await p.Wait(In("!Object.hasOwn("+Data(unset)+",'Flag')&&"+Data(a)+".Flag===false"));
            Console.WriteLine("SCALAR_FILL Home: false versus absent Flag and same member on alternate schema refused without partial draft");
            await Select(p,b,c);
            string flag=Part(0,Row(c)+" [data-table-field='$path:Payload/Flag'] textarea");
            await p.Fill(flag,"true");await Reject(p);await RejectFlag();await p.Wait(flag+".value==='true'");
            await p.Fill(flag,"false");
            await Preview(p);await p.Click(E("[data-member-cancel]"));
            await p.Wait(CheckRow(b,"Filltwo",true,"Child")+"&&"+CheckRow(c,"Fillthree",false,"Base"));
            await Preview(p);
            // Model the local catalog losing a result between validation and Apply.
            await p.Eval(In("window.lostFill=catalogEntries.get("+J(c)+");catalogEntries.delete("+J(c)+")"));
            await p.Click(accept);await p.Wait("!"+dialog+"&&"+message+".textContent.includes('채우기 거부')");
            await p.Eval(In("catalogEntries.set("+J(c)+",window.lostFill);delete window.lostFill"));
            await p.Wait(CheckRow(b,"Filltwo",true,"Child")+"&&"+CheckRow(c,"Fillthree",false,"Base"));
            That(Frames(db).Count==0,"Inspection, rejection or cancellation committed data");
            var invite=await host.ParticipantReply("invite shared Reader viewer",true);
            await using var q=await browser.NewPage(host.Url+"project/shared/");
            await q.Fill("document.querySelector('#token')",invite["invitation"].S());await q.Click("document.querySelector('#join')");await q.Wait("connected");
            await q.Fill("document.querySelector('#catalog-search')","Filltwo");await q.Click("document.querySelector("+J("[data-select-id='"+b+"']")+")");
            await q.Click("document.querySelector('#sheet-new')");
            await q.Wait("document.querySelector('[data-member-fill=Label]')?.disabled&&document.querySelector('[data-member-fill=Flag]')?.disabled&&document.querySelector('[data-member-fill=Wide]')?.disabled");
            That((await q.Eval("call('/api/table-fill-preview',{targets:[],basis:[],member:'Label'}).then(()=>0,e=>e.status)"))!.GetValue<int>()==403,"Reader fill accepted");
            var editor=await host.ParticipantReply("invite shared Peer editor",true);
            await using(var r=await browser.NewPage(host.Url+"project/shared/"))
            {
                await r.Fill("document.querySelector('#token')",editor["invitation"].S());await r.Click("document.querySelector('#join')");await r.Wait("connected");
                await r.Open(c);
                await Preview(p);
                string probe="(()=>{const fields="+J(new[]{a,b,c})+".map(id=>documents.get(id).fields.get('$data:Payload'));return {member:'Label',targets:fields.map(f=>target(f,f.saved.version)),basis:fields.flatMap(currentBasis)}})()";
                string request=(await p.Eval(In("JSON.stringify("+probe+")"))).S();
                async Task<int> Status(string body)=>(await p.Eval(In("call('/api/table-fill-preview',"+body+").then(()=>200,e=>e.status)")))!.GetValue<int>();
                That(await Status(request)==200&&await Status(request.Replace(c,Id("Gone")))==409&&
                    await Status(request.Replace(c,"Elsewhere::Fillthree"))==409&&await Status(request.Replace(c,wrong))==409&&
                    await Status(request.Replace("member\":\"Label","member\":\"Link"))==409,"Invalid owner, schema or reference passed preflight");
                string flagProbe=(await p.Eval(In("JSON.stringify({..."+probe+",member:'Flag'})"))).S();
                That(await Status(flagProbe)==200&&await Status(flagProbe.Replace(c,unset))==409&&
                    await Status(flagProbe.Replace(c,wrong))==409&&await Status(flagProbe.Replace(c,"Elsewhere::Fillthree"))==409,"Boolean source or target contract failed");
                That((await q.Eval("call('/api/table-fill-preview',"+flagProbe+").then(()=>0,e=>e.status)"))!.GetValue<int>()==403,"Viewer preflight widened");
                await r.Save(c,"$path:Payload/Flag","true",Datum(true,"true"));
                await p.Wait(CheckRow(c,"Fillthree",true,"Base"));
                That(await Status(request)==409,"Stale basis passed host preview");
                await p.Click(accept);await p.Wait("!"+dialog+"&&"+message+".textContent.includes('채우기 거부')");
                await p.Wait(CheckRow(b,"Filltwo",true,"Child")+"&&"+count+".value==='47'");
            }
            await Preview(p);await p.Click(accept);
            await p.Wait(CheckRow(b,"채우기",true,"Child")+"&&"+CheckRow(c,"채우기",true,"Base")+"&&"+CheckRow(b,"Filltwo",true,"Child",true));
            await q.Wait(Data(b)+".Label==='Filltwo'");
            That(Frames(db).Count==1,"Compound fill leaked before Save");
            await p.Click(Part(0,"[data-sheet-save]"));
            await p.Wait(typeFlag+"?.textContent.includes('bool')&&"+count+".value==='47'");
            await p.Wait(CheckRow(b,"채우기",true,"Child",true)+"&&"+CheckRow(c,"채우기",true,"Base",true)+"&&"+In("tableGroup===null"));
            await q.Wait(Data(b)+".Label==='채우기'");
            That(Frames(db).Count==2&&Frames(db)[1].Commit["Changes"]!.AsArray().Count==4,"Expected two roots and two labels in one revision");
            try{
                await p.Eval(In("if(!"+Sheet(0)+".querySelector('[data-sheet-group-undo]').disabled&&["+J(b)+","+J(c)+"].some(id=>{const d=documents.get(id);return (d.projectionWait??0)>(d.lastEventCursor??0)}))throw Error('Premature Undo')"));
                await p.Click(Part(0,"[data-sheet-group-undo]"));
                await p.Wait(CheckRow(b,"Filltwo",true,"Child",true)+"&&"+CheckRow(c,"Fillthree",true,"Base",true)+"&&"+count+".value==='47'&&"+In("tableGroup===null"));
            }catch(Exception ex){
                throw new InvalidOperationException("Compound Undo r"+Frames(db).Count+" "+await p.Eval(message+".textContent")+" "+await p.Eval(In("JSON.stringify([...documents.values()].filter(o=>o.fields.has('$data:Payload')).map(o=>{const f=o.fields.get('$data:Payload');return [o.id,f.saved.value,f.dirty,f.input.disabled,o.lastEventCursor,o.projectionWait,f.state.textContent,currentBasis(f),o.fields.get('Count')?.input.value]}))")),ex);
            }
            await q.Wait(Data(b)+".Label==='Filltwo'");
            That(Frames(db).Count==3&&Frames(db)[2].Commit["Changes"]!.AsArray().Count==4,"Incomplete group Undo");
            string picker=E("[data-member-picker]"),search=E("[data-member-picker] input"),list=E("[data-member-picker] select");
            string connect=E("[data-member-connect]"),inspect=E("[data-member-inspect]"),dismiss=E("[data-member-dismiss]");
            string Trigger(string id)=>Part(0,Row(id)+" [data-member-search=Peer]");
            async Task Choose(string id,string option,string? trigger=null)
            {
                await p.Click(trigger??Trigger(id));
                try{await p.Wait(search+"?.disabled===false",6);}
                catch(Exception ex){throw new InvalidOperationException("Picker unavailable: "+await p.Eval(E("#status")+".textContent")+" "+await p.Eval(picker+"?.textContent"),ex);}
                await p.Fill(search,"no such choice");await p.Wait(list+".options.length===0&&"+connect+".disabled&&"+inspect+".disabled");
                await p.Fill(search,"External");
                await p.Wait(list+".options.length===2&&"+list+".textContent.includes('Integrated.Lib')&&"+list+".textContent.includes('Integrated.App')");
                await p.Fill(list,option);await p.Wait(list+".value==="+J(option)+"&&!"+connect+".disabled");
            }
            string Request(string id)=>"(()=>{const f="+Root(id)+";return {target:target(f,f.saved.version),basis:currentBasis(f),member:'Peer'}})()";
            async Task<int> Probe(string request,string id)=>(await p.Eval(In("call('/api/member-references',{..."+request+",candidate:"+J(id)+"}).then(()=>200,e=>e.status)")))!.GetValue<int>();
            // Only the root receipt is immediate. Wait for both immutable
            // leaf projections before capturing the versions for the probe.
            await p.Wait(In(J(new[]{b,c})+".every(id=>{const f=documents.get(id).fields.get('$data:Payload');return (f.row.projectionWait??0)<=(f.row.lastEventCursor??0)&&!!cleanCompoundBasis(f)})"));
            string initial=(await p.Eval(In("JSON.stringify("+Request(c)+")"))).S();
            foreach(string id in new[]{local,Id("Base"),Id("Gone"),"Different.Project::External"})
            {
                var code=await Probe(initial,id);
                That(code==(id==local?200:409),"Unexpected reference response for "+id+": "+code);
            }
            await q.Wait("document.querySelector('[data-member-search=Peer]')?.disabled");
            That((await q.Eval("call('/api/member-references',"+initial+").then(()=>0,e=>e.status)"))!.GetValue<int>()==403,"Read-only lookup widened");
            await Choose(b,library);
            await p.Click(inspect);
            await p.Wait(In("activePanel==="+J(library)+"&&"+Page.State(library,"Count")+".input.disabled&&"+Page.State(library,"Count")+".input.value==='9'"));
            await p.Click(E("[data-member-back='"+library+"']"));
            await p.Wait(search+"?.value==='External'&&"+list+".value==="+J(library)+"&&"+In("document.activeElement===document.querySelector('[data-member-picker] input')"));
            await p.Click(dismiss);await p.Wait("!"+picker+"&&"+In("document.activeElement==="+Sheet(0)+".querySelector("+J(Row(b)+" [data-member-search=Peer]")+")"));
            await p.Wait(In(Data(b)+".Peer.$ref==="+J(local)+"&&!"+Root(b)+".dirty"));
            await Choose(c,local);await p.Click(inspect);
            await p.Wait(In("activePanel==="+J(local)+"&&"+Page.State(local,"Count")+".input.value==='21'"));
            await p.Fill(In(Page.State(local,"Count")+".input"),"72");
            await p.Click(E("[data-member-back='"+local+"']"));
            await p.Wait(list+"?.value==="+J(local)+"&&!"+connect+".disabled");
            await p.Wait(In(Page.State(local,"Count")+".dirty"));
            await p.KeyPress("Escape","Escape",27,0);await p.Wait("!"+picker);await p.Wait(In(Page.State(local,"Count")+".dirty"));
            await Choose(c,local);
            await p.Eval(In("window.lostRef=catalogEntries.get("+J(local)+");catalogEntries.delete("+J(local)+")"));
            await p.Click(connect);await p.Wait("!"+picker+"&&"+In("!"+Root(c)+".dirty"));
            await p.Eval(In("catalogEntries.set("+J(local)+",window.lostRef);delete window.lostRef"));
            await Choose(c,local);
            await host.ParticipantReply("owner other "+secret,true);
            await p.Click("document.querySelector('#home-button')");
            await p.Click("document.querySelector('#project-list [data-open-project=other]')");
            await p.Wait("selected==='other'&&editors.get('other')?.ready===true&&"+In("!homeActive&&!memberPicker"));
            await p.Click("document.querySelector('#project-tabs [data-editor=shared]')");
            await p.Wait(In("homeActive&&!"+Root(c)+".dirty")+"&&"+count+".value==='47'");
            That(Frames(store).Count==5&&Frames(db).Count==3,"Source navigation, cancellation or project switch wrote data");
            var invitation=await host.ParticipantReply("invite shared Second editor",true);
            await using(var peer=await browser.NewPage(host.Url+"project/shared/"))
            {
                await peer.Fill("document.querySelector('#token')",invitation["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");
                await peer.Open(c);await Choose(c,local);
                await peer.Save(c,"$path:Payload/Flag","false",Datum(true,"false"));
                await p.Wait(CheckRow(c,"Fillthree",false,"Base"));
                That(await Probe(initial,local)==409,"Stale member basis accepted");
                await p.Click(connect);await p.Wait("!"+picker+"&&"+In("!"+Root(c)+".dirty&&"+Data(c)+".Peer.$ref==="+J(library)));
            }
            // Author the first change from the object itself. The sheet
            // must reflect that same draft and group it with the second.
            await p.Click(Part(0,"[data-sheet-visit='"+b+"']"));
            string ownerButton=In(Page.State(b,"$data:Payload")+".section.querySelector('[data-member-search=Peer]')");
            await p.Wait(In("activePanel==="+J(b)));
            await Choose(b,library,ownerButton);await p.Click(connect);
            await p.Wait(In(Root(b)+".dirty&&"+Data(b)+".Peer.$ref==="+J(library)));
            string cell=Part(0,Row(b)+" [data-table-field='$data:Payload'] textarea");
            await p.Wait("JSON.parse("+cell+".value).Peer.$ref==="+J(library));
            await p.Click(Trigger(b));await p.Wait("!"+picker+"&&"+In(Root(b)+".dirty&&"+Data(b)+".Peer.$ref==="+J(library)));
            await Choose(c,local);await p.Click(connect);
            await p.Wait(In(Root(c)+".dirty&&"+Data(c)+".Peer.$ref==="+J(local)));
            await q.Wait(Data(b)+".Peer.$ref==="+J(local));
            string Location(string id,string member)=>E("#reference-uses [data-use-owner='"+id+"'][data-use-member='"+member+"']");
            string UsesMenu(string id)=>E("[data-reference-owner='"+id+"']");
            async Task OpenUses(string id)
            {
                // Let the scroll handler for the previous panel run before opening its peer's menu.
                await p.Eval("new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve(true))))");
                await p.Click(In("windows.get("+J(id)+").menu"));
                await p.Click(UsesMenu(id));
                await p.Wait(E("#reference-uses [data-use-member]"));
            }
            await p.Eval(In("window.returnPanel=windows.get("+J(b)+");returnPanel.body.scrollTop=37;window.previousTop=returnPanel.body.scrollTop"));
            await OpenUses(local);
            await p.Wait(In("document.querySelectorAll('#reference-uses [data-use-member]').length===2&&!document.querySelector('#reference-uses [data-use-member] input')"));
            foreach(string name in new[]{"PeerTwin","Peer"})
            {
                var open=Location(b,name);
                await p.Click(open);
                await p.Wait(In("activePanel==="+J(b)+"&&document.activeElement.dataset.typedPath===JSON.stringify(["+J(name)+"])&&document.activeElement.value==="+J(name=="Peer"?library:local)));
                await p.Wait(E("[data-use-return]")+".textContent.includes('개인 초안 별도')");
                await p.Click(E("[data-use-return] button"));
                await p.Wait(In("activePanel==="+J(local)+"&&document.activeElement.dataset.useMember==="+J(name)+"&&"+Page.State(local,"Count")+".input.value==='72'"));
            }
            await p.Wait(In("returnPanel.body.scrollTop===previousTop"));
            await p.Eval(In("window.lostOwner=catalogEntries.get("+J(b)+");catalogEntries.delete("+J(b)+")"));
            await p.Click(Location(b,"Peer"));
            await p.Wait(E("#reference-uses [role=status]")+".textContent.includes('바뀌었습니다')");
            await p.Eval(In("catalogEntries.set("+J(b)+",window.lostOwner);delete window.lostOwner"));
            await p.Click(E("#reference-uses [data-cancel]"));
            await OpenUses(library);
            await p.Wait(Location(c,"Peer")+"&&!"+Location(b,"Peer")+"&&!"+Location(b,"PeerTwin"));
            await p.Click("document.querySelector('#project-tabs [data-editor=other]')");
            await p.Wait("selected==='other'&&"+In("!homeActive&&!referenceVisit&&!document.querySelector('#reference-uses')"));
            That((await p.Eval("document.querySelector('iframe[data-project=other]').contentWindow.eval("+J(Uses(library)+".then(r=>!r.members.some(m=>m.id==="+J(b)+"||m.id==="+J(c)+"),e=>e.status===403)")+")"))!.GetValue<bool>(),"Cross-project locations leaked");
            await p.Click("document.querySelector('#project-tabs [data-editor=shared]')");
            await p.Wait(In("homeActive"));
            await p.Wait(In(Root(b)+".dirty&&"+Root(c)+".dirty&&"+Data(b)+".Peer.$ref==="+J(library)+"&&"+Data(c)+".Peer.$ref==="+J(local)));
            await VerifyUses(p,false);
            That((await p.Eval(In("call('/api/reference-uses?kind=definition&source=Other.Project%3A%3AExternal').then(()=>0,e=>e.status)")))!.GetValue<int>()==403,"Foreign source visible");
            var restricted=await host.ParticipantReply("invite shared Observer scoped-viewer "+local,true);
            await using(var observer=await browser.NewPage(host.Url+"project/shared/"))
            {
                await observer.Fill("document.querySelector('#token')",restricted["invitation"].S());
                await observer.Click("document.querySelector('#join')");await observer.Wait("connected");
                That((await observer.Eval(Uses(local)+".then(()=>0,e=>e.status)"))!.GetValue<int>()==403,"Scoped reader saw incoming uses");
            }
            await q.Open(local);
            await q.Click("windows.get("+J(local)+").menu");
            await q.Click("document.querySelector("+J("[data-reference-owner='"+local+"']")+")");
            string oldUse="document.querySelector('[data-use-member=Peer]')";
            await q.Wait(oldUse+"?.dataset.useOwner==="+J(b));
            await q.Click(oldUse);
            await q.Wait("activePanel==="+J(b)+"&&document.activeElement.closest('[data-use-return]')&&"+Root(b)+".typedForm.visual.querySelector('.desk-match')?.disabled&&"+Data(b)+".Peer.$ref==="+J(local));
            await q.Click("document.querySelector('[data-use-return] button')");
            await q.Wait("activePanel==="+J(local)+"&&document.activeElement.dataset.useMember==='Peer'");
            That(Frames(db).Count==4&&Frames(store).Count==5,"Usage navigation wrote data");
            Console.WriteLine("MEMBER_USES Home: repeated exact paths, same-name packs, private versus confirmed, focus and scroll return, project switch, viewer visit, local loss, scoped and foreign 403, no writes");
            That(Frames(db).Count==4,"Choosing a reference saved implicitly");
            await Select(p,b,c,a);
            await p.Fill(Part(0,"[data-sheet-column]"),(await p.Eval(In("tableKey("+Root(b)+")"))).S());
            async Task CheckPair(bool changed,int revision)
            {
                await p.Wait(In("!tableGroup&&!tableState.undoLoading&&"+Data(b,true)+".Peer.$ref==="+J(changed?library:local)+"&&"+Data(c,true)+".Peer.$ref==="+J(changed?local:library)+"&&"+Page.State(local,"Count")+".input.value==='72'")+"&&"+count+".value==='47'");
                await p.Wait(CheckRow(b,"Filltwo",true,"Child",true)+"&&"+CheckRow(c,"Fillthree",false,"Base",true));
                await q.Wait(Data(b)+".Peer.$ref==="+J(changed?library:local));
                await VerifyUses(p,changed);
                That(Frames(db).Count==revision&&Frames(db)[^1].Commit["Changes"]!.AsArray().Count==4,"Expected two exact roots and two member changes");
            }
            await p.Click(Part(0,"[data-sheet-save]"));await CheckPair(true,5);
            await q.Click(oldUse);
            await q.Wait("document.querySelector('#reference-uses [role=status]')?.textContent.includes('바뀌었습니다')&&!document.querySelector('[data-use-return]')");
            await q.Click("document.querySelector('#reference-uses [data-cancel]')");
            await p.Click(Part(0,"[data-sheet-group-undo]"));await CheckPair(false,6);
            await p.Click(Part(0,"[data-sheet-group-undo]"));await CheckPair(true,7);
            Console.WriteLine("MEMBER_REFERENCE Home: shared object and sheet, dirty root protected, two same-name targets, original visits and focus return, draft isolation, cancel, viewer 403, missing/incompatible 409, catalog loss simulation, project switch, peer stale 409, r5 grouped Save r6 Undo r7 inverse");

        }
        await using(var host=await StartHome(cfg))
        {
            await using var p=await Open(host);await Start(p,a,b,c);
            await p.Wait(CheckRow(a,"채우기",false,"Base")+"&&"+CheckRow(b,"Filltwo",true,"Child")+"&&"+CheckRow(c,"Fillthree",false,"Base")+"&&"+count+".value==='9'");
            await p.Wait(In(Data(b)+".Peer.$ref==="+J(library)+"&&"+Data(c)+".Peer.$ref==="+J(local)));
            await VerifyUses(p,true);
            Console.WriteLine("MEMBER_USES fresh host r7: preserved twin and changed consumer after r5, stale viewer refused, r6 Undo and r7 inverse");
            That(Frames(db).Count==7&&Frames(store).Count==5,"Restart committed data");Same(dir,original);
            Console.WriteLine("MEMBER_REFERENCE fresh host r7: opposite exact IDs, other members preserved, Count draft excluded");
            await p.Fill(count,"53");
            string Fill(string key,string? owner=null)=>Part(0,Row(owner??a)+" [data-member-fill="+key+"]");
            async Task Ready()
            {
                await p.Wait(In("!tableGroup&&!tableState.undoLoading&&"+J(new[]{a,b,c})+".every(id=>{const f=documents.get(id).fields.get('$data:Payload');return (f.row.projectionWait??0)<=(f.row.lastEventCursor??0)&&!!cleanCompoundBasis(f)})")+"&&"+count+".value==='53'");
            }
            async Task OpenFill(string key,string from,string to,string? owner=null)
            {
                await Ready();await Select(p,b,c);
                await p.Click(Fill(key,owner));
                await p.Wait(accept+"?.disabled===false&&"+dialog+".textContent.includes("+J("Payload / "+key)+")");
                That((await p.Eval(In("[...document.querySelectorAll('[data-member-preview] li')].filter(li=>li.textContent.includes("+J(from+" → "+to)+")).length===2")))!.GetValue<bool>(),"Scalar preview mismatch "+await p.Eval(dialog+".textContent"));
            }
            async Task VerifyCommit(string key,int revision,string value)
            {
                await Ready();
                foreach(string id in new[]{b,c})
                    await p.Wait(In("typedRaw(typedTree("+Root(id)+".saved.value.text).children.find(ch=>ch.key==="+J(key)+").node)==="+J(value)));
                var frames=Frames(db);
                var actual=frames[^1].Commit["Changes"]!.AsArray().Select(ch=>ch!["Target"]!["ObjectId"].S()+"/"+ch["Target"]!["FieldId"].S());
                var expected=new[]{b,c}.SelectMany(id=>new[]{id+"/$data:Payload",id+"/$path:Payload/"+key});
                That(frames.Count==revision&&actual.Order().SequenceEqual(expected.Order()),"Scalar group wrote unintended fields at r"+revision);
                await VerifyUses(p,true);
            }
            // The two directions exercise true and false as sources. No
            // writes for Cancel, equal targets, or an out-of-date preview.
            const string yes="참 (true)",no="거짓 (false)";
            await OpenFill("Flag",no,yes,b);
            await p.Click(E("[data-member-cancel]"));await Ready();
            await Select(p,b,c);await p.Click(Fill("Flag"));
            await p.Wait(accept+"?.disabled===false&&"+dialog+".textContent.includes('변경 1개')&&"+dialog+".textContent.includes('거짓 (false) (동일)')");
            var peerInvite=await host.ParticipantReply("invite shared Scalar editor",true);
            await using(var peer=await browser.NewPage(host.Url+"project/shared/"))
            {
                await peer.Fill("document.querySelector('#token')",peerInvite["invitation"].S());
                await peer.Click("document.querySelector('#join')");await peer.Wait("connected");await peer.Open(c);
                await peer.Save(c,"$path:Payload/Flag","true",Datum(true,"true"));
                await p.Wait(CheckRow(c,"Fillthree",true,"Base"));
                await p.Click(accept);await p.Wait("!"+dialog+"&&"+message+".textContent.includes('채우기 거부')");
                await Ready();
                await p.Wait(CheckRow(b,"Filltwo",true,"Child"));
            }
            That(Frames(db).Count==8,"Stale/aborted fill wrote a value");
            await OpenFill("Flag",yes,no);await p.Click(accept);
            await p.Wait(CheckRow(b,"Filltwo",false,"Child")+"&&"+CheckRow(c,"Fillthree",false,"Base")+"&&"+CheckRow(b,"Filltwo",true,"Child",true)+"&&"+CheckRow(c,"Fillthree",true,"Base",true));
            That(Frames(db).Count==8,"Boolean draft bypassed Save");
            await p.Click(Part(0,"[data-sheet-save]"));await VerifyCommit("Flag",9,"false");
            await p.Click(Part(0,"[data-sheet-group-undo]"));await VerifyCommit("Flag",10,"true");
            await p.Click(Part(0,"[data-sheet-group-undo]"));await VerifyCommit("Flag",11,"false");
            Console.WriteLine("SCALAR_FILL bool Home: canceled true source, false source with identical destination, stale peer blocked, false draft isolated, exact two roots + two Flag leaves r9, Undo r10, inverse r11");
            int scalarRevision=11;
            foreach(var (key,from,to) in new[]{("Wide","9007199254740992","9007199254740993"),("Points","19","0"),("Ratio","2.5","1.25"),("Measure","6.125","0.0625")})
            {
                await OpenFill(key,from,to);await p.Click(accept);
                await p.Wait(In(Root(b)+".dirty&&"+Root(c)+".dirty&&"+Root(b)+".input.value.includes("+J(to)+")"));
                That(Frames(db).Count==scalarRevision,"Numeric preview saved implicitly");
                await p.Click(Part(0,"[data-sheet-save]"));await VerifyCommit(key,++scalarRevision,to);
                if(key=="Wide")
                {
                    await p.Click(Part(0,"[data-sheet-group-undo]"));await VerifyCommit(key,++scalarRevision,from);
                    await p.Click(Part(0,"[data-sheet-group-undo]"));await VerifyCommit(key,++scalarRevision,to);
                }
            }
            Console.WriteLine("SCALAR_FILL numeric Home: long exact neighbors above JS safe integer, Undo and inverse; int zero, float and double saved, unrelated Count 53 draft and confirmed peer paths retained");
        }
        await using(var host=await StartHome(cfg))
        {
            await using var p=await Open(host);await Start(p,a,b,c);
            await p.Wait(CheckRow(a,"채우기",false,"Base")+"&&"+CheckRow(b,"Filltwo",false,"Child")+"&&"+CheckRow(c,"Fillthree",false,"Base")+"&&"+count+".value==='9'");
            foreach(string id in new[]{a,b,c})
                await p.Wait(In("(()=>{const text="+Root(id)+".saved.value.text,v=JSON.parse(text);return text.includes('9007199254740993')&&v.Points===0&&v.Ratio===1.25&&v.Measure===0.0625&&v.Peer.$ref==="+J(id==c?local:library)+"&&v.PeerTwin.$ref==="+J(id==b?local:library)+"})()"));
            await VerifyUses(p,true);
            await p.Click(E("#selection-clear"));await Pick(p,local);await Pick(p,library);
            await p.Click(E("#sheet-new"));await p.Wait(Part(1,Row(library))+"?.isConnected");
            await p.Click(Part(1,"[data-sheet-all]"));
            string first=Part(1,"[data-sheet-object='"+local+"']"),openTable=E("#window-popup [data-sheet-open-selected=table]");
            async Task Both()
            {
                await p.Eval(first+".focus()");await p.KeyPress("F10","F10",121,8);await p.Wait(openTable+"?.isConnected");
            }
            await Both();
            await host.ParticipantReply("owner other "+secret,true);
            await p.Click("document.querySelector('#home-button')");await p.Click("document.querySelector('#project-list [data-open-project=other]')");
            await p.Wait("selected==='other'&&editors.get('other')?.ready===true&&"+In("!homeActive")+"&&!"+openTable);
            await p.Click("document.querySelector('#project-tabs [data-editor=shared]')");
            await p.Wait(In("homeActive&&windows.size===2"));await Both();await p.Click(openTable);
            string CountOf(string id)=>Part(2,Row(id)+" [data-table-field=Count] input");
            await p.Wait(CountOf(local)+"?.value==='21'&&!"+CountOf(local)+".disabled&&"+CountOf(library)+"?.value==='9'&&"+CountOf(library)+".disabled");
            Console.WriteLine("SHEET_BATCH homonyms: project switch dismissed menu, exact External IDs local 21 and library 9 after return");
            That(Frames(db).Count==17&&Frames(store).Count==5,"Scalar restart wrote data");Same(dir,original);
            Console.WriteLine("SCALAR_FILL fresh host r17: false, exact long and numeric tokens, untouched labels, links, twins, Count 9, other journal unchanged and source snapshot identical");
        }
        // r17 has two identical Peer links and one already pointing at the
        // homonymous local object. Preserve all three independent PeerTwin links.
        string inherited=Id("Fillinherited"),supplier=Id("Fillsupplier");
        async Task CheckLinks(Page page,bool filled)
        {
            foreach(var id in new[]{a,b,c})
                await page.Wait(In("(()=>{const text="+Root(id)+".saved.value.text,v=JSON.parse(text);return text.includes('9007199254740993')&&v.Peer.$ref==="+J(filled||id==c?local:library)+"&&v.PeerTwin.$ref==="+J(id==b?local:library)+"&&v.Link.$ref==="+J(Id(id==b?"Child":"Base"))+"})()"));
            string hits=(await page.Eval(In(Uses(local)+".then(r=>r.members.map(m=>m.id+'/'+m.member).sort().join(','))"))).S();
            string[] expected=filled?[a+"/Peer",b+"/Peer",b+"/PeerTwin",c+"/Peer"]:[b+"/PeerTwin",c+"/Peer"];
            That(hits==string.Join(",",expected.Order(StringComparer.Ordinal)),"Reference index mismatch "+hits);
        }
        await using(var host=await StartHome(cfg))
        {
            await using var p=await Open(host);
            await Start(p,a,b,c,wrong,inherited,Id("Filloverride"));
            await CheckLinks(p,false);
            await p.Fill(count,"87");
            string handle=Part(0,Row(a)+" [data-member-fill=Peer]"),picker=E("[data-member-picker]"),options=E("[data-member-picker] select");
            async Task Ready()
            {
                await p.Wait(In("!tableGroup&&!tableState.undoLoading&&"+J(new[]{a,b,c})+".every(id=>{const f=documents.get(id).fields.get('$data:Payload');return (f.row.projectionWait??0)<=(f.row.lastEventCursor??0)&&!!cleanCompoundBasis(f)})")+"&&"+count+".value==='87'");
            }
            async Task Compare()
            {
                await Ready();await Select(p,b,c);await p.Click(handle);
                await p.Wait(options+"?.disabled===false");
                await p.Fill(E("[data-member-picker] input"),"External");
                await p.Wait(options+".options.length===2&&"+options+".value==="+J(library));
                await p.Fill(options,local);await p.Click(E("[data-member-connect]"));
                await p.Wait(accept+"?.disabled===false&&"+dialog+".textContent.includes('변경 2개')&&"+dialog+".textContent.includes('상속값 없음')&&"+dialog+".querySelectorAll('li').length===3");
                await p.Wait(In("[...document.querySelectorAll('[data-member-preview] li')].filter(x=>x.textContent.includes('Integrated.Lib')&&x.textContent.includes('→')&&x.textContent.endsWith('Integrated.App / External')).length===2"));
            }
            await Select(p,b,wrong);await p.Click(handle);await p.Wait(message+".textContent.includes('채우기 거부')&&!"+picker);
            await Select(p,b,inherited);await p.Click(handle);
            await p.Wait(message+".textContent.includes("+J(supplier)+")&&"+message+".textContent.includes("+J(library)+")&&!"+picker);
            await Select(p,b,Id("Filloverride"));await p.Click(handle);
            await p.Wait(message+".textContent.includes("+J("직접 "+local)+")&&"+message+".textContent.includes("+J(supplier+" → "+library)+")&&!"+picker);
            await Select(p,b,c);await p.Click(handle);await p.Wait(options+"?.disabled===false");
            await p.KeyPress("Escape","Escape",27,0);await p.Wait("!"+picker);
            await Compare();await p.Click(E("[data-member-cancel]"));await Ready();
            await Compare();
            await p.Eval(In("window.lostTarget=catalogEntries.get("+J(local)+");catalogEntries.delete("+J(local)+")"));
            await p.Click(accept);await p.Wait("!"+dialog+"&&"+message+".textContent.includes('채우기 거부')");
            await p.Eval(In("catalogEntries.set("+J(local)+",window.lostTarget);delete window.lostTarget"));
            await Ready();
            That(Frames(db).Count==17,"Preview/Cancel wrote");
            string request=(await p.Eval(In("JSON.stringify((()=>{const fields="+J(new[]{a,b,c})+".map(id=>documents.get(id).fields.get('$data:Payload'));return {member:'Peer',targets:fields.map(f=>target(f,f.saved.version)),basis:fields.flatMap(currentBasis)}})())"))).S();
            string Probe(string id)=>"call('/api/table-fill-preview',{..."+request+",candidate:"+J(id)+"}).then(()=>200,e=>e.status)";
            foreach(string id in new[]{local,library,Id("Base"),Id("Gone"),"Other.Project::External"})
                That((await p.Eval(In(Probe(id))))!.GetValue<int>()==(id==local||id==library?200:409),"Scope/type mismatch "+id);
            var invite=await host.ParticipantReply("invite shared CompareReader viewer",true);
            await using var q=await browser.NewPage(host.Url+"project/shared/");
            await q.Fill("document.querySelector('#token')",invite["invitation"].S());await q.Click("document.querySelector('#join')");await q.Wait("connected");await q.Open(b);
            That((await q.Eval(Probe(local)))!.GetValue<int>()==403,"Viewer preview");
            await Compare();
            var writer=await host.ParticipantReply("invite shared CompareWriter editor",true);
            await using(var peer=await browser.NewPage(host.Url+"project/shared/"))
            {
                await peer.Fill("document.querySelector('#token')",writer["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");await peer.Open(c);
                await peer.Save(c,"$path:Payload/Flag","true",Datum(true,"true"));
                await p.Wait(CheckRow(c,"Fillthree",true,"Base"));
                That((await p.Eval(In(Probe(local))))!.GetValue<int>()==409,"Stale group allowed");
                await p.Click(accept);await p.Wait("!"+dialog+"&&"+message+".textContent.includes('채우기 거부')");
                await Ready();
            }
            await Compare();await p.Click(accept);
            await p.Wait(In(Data(a)+".Peer.$ref==="+J(local)+"&&"+Data(b)+".Peer.$ref==="+J(local)+"&&!"+Root(c)+".dirty"));
            await CheckLinks(p,false);await q.Wait(Data(b)+".Peer.$ref==="+J(library));
            That(Frames(db).Count==18,"Staged group leaked");
            async Task Commit(int revision,bool changed)
            {
                await p.Click(Part(0,revision==19?"[data-sheet-save]":"[data-sheet-group-undo]"));
                await q.Wait(Data(b)+".Peer.$ref==="+J(changed?local:library));await Ready();
                await CheckLinks(p,changed);
                var frames=Frames(db);
                var actual=frames[^1].Commit["Changes"]!.AsArray().Select(ch=>ch!["Target"]!["ObjectId"].S()+"/"+ch["Target"]!["FieldId"].S());
                var targets=new[]{a,b}.SelectMany(id=>new[]{id+"/$data:Payload",id+"/$path:Payload/Peer"});
                That(frames.Count==revision&&actual.Order().SequenceEqual(targets.Order()),"Group target mismatch r"+revision);
            }
            await Commit(19,true);await Commit(20,false);await Commit(21,true);
            Console.WriteLine("REFERENCE_FILL Home: source and destinations included, inherited supplier and wrong owner blocked, homonyms, cancel twice, viewer 403, stale r18, isolated drafts, r19 Save r20 Undo r21 inverse, exact derived leaves and usage index");
        }
        await using(var host=await StartHome(cfg))
        {
            await using var p=await Open(host);await Start(p,a,b,c);
            await CheckLinks(p,true);
            await p.Wait(CheckRow(c,"Fillthree",true,"Base")+"&&"+count+".value==='9'");
            await p.Click(Part(0,Row(b)+" [data-member-search=Peer]"));
            await p.Wait(E("[data-member-picker] select")+"?.value==="+J(local)+"&&!"+E("[data-member-inspect]")+".disabled");
            await p.Click(E("[data-member-inspect]"));
            await p.Wait(In("activePanel==="+J(local)+"&&"+Page.State(local,"Count")+".input.value==='21'"));
            await p.Click(E("[data-member-back='"+local+"']"));
            await p.Wait(E("[data-member-dismiss]")+"?.isConnected");await p.Click(E("[data-member-dismiss]"));
            await p.Eval("new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve(true))))");
            await p.Click(In("windows.get("+J(local)+").menu"));await p.Click(E("[data-reference-owner='"+local+"']"));
            await p.Wait(In("document.querySelectorAll('#reference-uses [data-use-member]').length===4"));
            await p.Click(E("#reference-uses [data-use-owner='"+b+"'][data-use-member=Peer]"));
            await p.Wait(In("activePanel==="+J(b)+"&&document.activeElement.dataset.typedPath===JSON.stringify(['Peer'])&&document.activeElement.value==="+J(local)));
            Console.WriteLine("REFERENCE_FILL r21: confirmed Peer opens Integrated.App::External Count 21, reverse lookup selects Filltwo / Peer among four exact uses");
            That(Frames(db).Count==21&&Frames(store).Count==5,"Restart wrote or lost changes");Same(dir,original);
            pass("REFERENCE_FILL fresh Home r21: four confirmed uses of local External including untouched twin, Count draft excluded, exact long and unrelated peer edit preserved, source unchanged");
        }
        pass("COMPOUND_FILL Home: compatible direct string and primitive members, declaration/shape and member draft refusal, arrow preview and Escape, preview cancel, missing and foreign target 409, catalog loss simulation, viewer disabled/403, stale peer Flag save, untouched Count draft, isolated preview, two distinct references, 4 changes in one Save and one Undo, host restart");
    }
}
