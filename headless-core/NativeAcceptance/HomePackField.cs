using static Check;

sealed partial class Scenarios
{
    public async Task HomePackField()
    {
        const string ns="Integrated.Lib",schema=ns+"::ExternalSchema",first=ns+"::External",second=ns+"::Peer",
            inherited=ns+"::Baseinfo",parent=ns+"::Baseitem",child=ns+"::Childitem",form="object:new";
        string config=Path.Combine(tools.Root,"field-home.json"),anchor=Id("Anchorone");
        string Root(string id)=>Path.Combine(tools.Root,"field-"+id);
        string Store(string id)=>Root(id)+"-store";
        var projects=new List<object>();
        foreach(string id in new[]{"alpha","beta"})
        {
            string source=Root(id),store=Store(id);
            await tools.Emit(source);Write(source,"start.csbody","return 0;");
            Append(source,"lib/pack.cpack","""
                element Peer object "peer.celem";
                element Baseinfo schema "baseinfo.celem";
                element Baseitem object "baseitem.celem";
                element Childitem object "childitem.celem";
                """);
            Write(source,"lib/peer.celem",$"object {second} {{ use schema {schema}; data Count = 11; }}");
            Write(source,"lib/baseinfo.celem",$"schema {inherited} {{ field Count single general int; }}");
            Write(source,"lib/baseitem.celem",$"object {parent} {{ use schema {inherited}; data Count = 31; }}");
            Write(source,"lib/childitem.celem",$"object {child} extends {parent} {{ data Count = 41; }}");
            Append(source,"project.cproj",$"always {second}; always {parent}; always {child};");
            var(approval,_)=await tools.Inspect(source,store,["--integrated","--managed-packs="+ns,"--managed-authoring"]);
            projects.Add(new{id,label="Twin",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,managedPacks=ns,managedAuthoring=true});
        }
        File.WriteAllText(config,J(new{projects}));
        var sources=new[]{"alpha","beta"}.ToDictionary(Root,id=>Snapshot(Root(id)));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string id,string code)=>Q("iframe[data-project="+id+"]")+".contentWindow.eval("+J(code)+")";
        string B(string code)=>In("beta",code);
        string E(string css)=>B(Q(css));
        string Item(string id)=>Q("[data-pack-project='"+id+"'][data-pack-name='"+ns+"']");
        string field=Page.State(anchor,form),draft=Page.State(first,"Count"),storeB=Store("beta");
        string Part(string css)=>B(Page.Field(anchor,form)+".querySelector("+J(css)+")");
        string name=Part("[data-field-name='0']"),type=Part("[data-field-type='0']"),value=Part("[data-field-value='0']");
        async Task Check(Page p,string js,string message)=>That((await p.Eval(js))!.GetValue<bool>(),message);
        async Task Login(Page p,HomeHost host)
        {
            await p.Navigate(host.Url);await p.Wait("typeof $('home-connect')?.onclick==='function'");
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!$('catalog').hidden");await p.Click(Q("#home-packs-tab"));await p.Fill(Q("#home-pack-search"),ns);await p.Click(Q("#home-pack-submit"));
            foreach(string id in new[]{"alpha","beta"}){
                await p.Click(Q("[data-pack-connect="+id+"]"));await p.Wait("editors.get("+J(id)+")?.ready&&selected==="+J(id));
                await Back(p,id);
            }
        }
        async Task Back(Page p,string id="beta")
        {
            await p.Click(Q("#home-pack-return"));await p.Wait(Item(id)+"!==null&&selected===null");
        }
        async Task Pick(Page p,string id,string target)
        {
            await p.Click(Item(id));await p.Fill(Q("#home-pack-declaration"),target);
            await Check(p,"$('home-pack-declaration').value==="+J(target),"Missing declaration "+target);
        }
        async Task Open(Page p,string id,string target)
        {
            await Pick(p,id,target);await p.Click(Q("#home-pack-edit"));
            await p.Wait("selected==="+J(id)+"&&"+In(id,"activePanel==="+J(target)));
        }
        async Task Begin(Page p)
        {
            await Pick(p,"beta",schema);await Check(p,"$('home-pack-reuse').hidden","Imported schema offered as template");
            await p.Click(Q("#home-pack-field"));await p.Wait("selected==='beta'&&"+B(field+"?.objectForm.mode.value==='field'&&"+field+".objectForm.schemaName.readOnly"));
            await Check(p,B("JSON.stringify([...document.querySelectorAll('[data-field-scope] [data-consumer]')].map(x=>x.dataset.consumer))==="+J(J(new[]{first,second}))),"Unexpected consumers");
        }
        string picker=Part("[data-rename-field]"),next=Part("[data-field-name='1']"),reverse=Part("[data-rename-back]");
        string amount=Page.State(second,"Amount"),flag=Page.State(first,"Flag");
        int original=0;
        async Task Rename(Page p)
        {
            await Pick(p,"beta",schema);
            await Check(p,"!$('home-pack-rename').hidden","Managed rename missing");
            await p.Click(Q("#home-pack-rename"));
            await p.Wait("selected==='beta'&&"+B(field+"?.objectForm.mode.value==='rename'&&"+field+".objectForm.schemaName.readOnly"));
            await Check(p,B("JSON.stringify([...document.querySelectorAll('[data-field-scope] [data-consumer]')].map(x=>x.dataset.consumer))==="+J(J(new[]{first,second}))),"Rename scope mismatch");
        }
        string archive=Part("[data-archive-field]"),peer=Page.State(second,"Count");
        async Task Archive(Page p,string mode,int expected)
        {
            await Pick(p,"beta",schema);await p.Click(Q("#home-pack-"+mode));
            await p.Wait("selected==='beta'&&"+B(field+"?.objectForm.mode.value==="+J(mode)));
            await Check(p,archive+".value===''&&"+B(field+".save.disabled"),"Archive preselected");
            await p.Fill(archive,"Count");
            await Values(p,expected);
        }
        async Task Values(Page p,int expected)
        {
            await p.Wait(B("!"+field+".save.disabled&&document.querySelectorAll('[data-archive-value=Count]').length===2"));
            foreach(var (id,value) in new[]{(first,original),(second,expected)})
                await Check(p,Part("[data-consumer='"+id+"'] [data-archive-value=Count]")+".textContent==="+J(value.ToString()),"Wrong archived value for "+id);
        }
        void ExactArchive(string mode,int expected)
        {
            var frames=Frames(storeB);
            var changes=frames.Last().Commit["Changes"]!.AsArray();
            var targets=new HashSet<string>{anchor+"|schema:"+mode+":"+ns+"/ExternalSchema:Count",schema+"|$schema-state",first+"|Count",second+"|Count"};
            if(mode=="remove")targets.Add(schema+"|$removed:Count");
            That(frames.Count==expected&&changes.Count==targets.Count&&targets.SetEquals(changes.Select(x=>x!["Target"]!["ObjectId"].S()+"|"+x["Target"]!["FieldId"].S())),"Partial or misdirected "+mode);
        }
        void ExactRename(string from,string to,int expected)
        {
            var frames=Frames(storeB);
            var targets=frames.Last().Commit["Changes"]!.AsArray();
            That(frames.Count==expected&&targets.Count==6&&targets.Select(x=>x!["Target"]!["ObjectId"].S()+"|"+x["Target"]!["FieldId"].S()).ToHashSet().SetEquals(
                [anchor+"|schema:rename:"+ns+"/ExternalSchema:"+from+":"+to,schema+"|$schema-state",
                 first+"|"+from,first+"|"+to,second+"|"+from,second+"|"+to]),"Wrong rename targets");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage("about:blank");await Login(p,host);
            await Open(p,"alpha",first);await p.Fill(In("alpha",draft+".input"),"81");await Back(p,"alpha");
            await Pick(p,"beta",inherited);await Check(p,"$('home-pack-field').hidden&&$('home-pack-rename').hidden&&$('home-pack-remove').hidden&&$('home-pack-restore').hidden","Inherited scope offered a partial migration");
            await Check(p,B("(async()=>{try{await call('/api/managed-field-scope',{id:"+J(inherited)+",schemaVersion:0});return false}catch(e){return e.code==='schema_scope_unavailable'}})()"),"Inherited scope listed");
            await Pick(p,"beta",schema);
            await Check(p,"$('home-pack-remove').hidden&&$('home-pack-restore').hidden","Last field or nonexistent archive offered");
            await Open(p,"beta",first);await p.Fill(B(draft+".input"),"73");await Back(p);
            await Begin(p);
            await Check(p,"[..."+type+".options].filter(o=>!o.disabled).map(o=>o.value).join(',')==='int,string,bool'","Unsupported type offered");
            await p.Fill(name,"Title");await p.Fill(type,"string");await p.Fill(value,"<b>문구</b>");
            await Check(p,B("document.querySelector('[data-field-scope] p').textContent.includes('<b>문구</b>')&&!document.querySelector('[data-field-scope] b')"),"Unsafe string preview");
            await p.Click(B(field+".reset"));await Check(p,B("!document.querySelector('[data-field-scope]')&&!"+field+".dirty&&!"+field+".objectForm.rows[0].type.querySelector('[value=long]').disabled"),"Cancel did not restore form");
            await Back(p);await Begin(p);await p.Fill(name,"count");
            await Check(p,B(field+".save.disabled"),"Duplicate spelling accepted");
            await p.Fill(name,"Flag");await p.Fill(value,"2147483648");await Check(p,B(field+".save.disabled"),"Overflow accepted");
            await p.Fill(type,"bool");await p.Fill(value,"yes");await Check(p,B(field+".save.disabled"),"Invalid boolean accepted");
            await p.Fill(value,"true");await Back(p);await Begin(p);
            await Check(p,B("document.querySelector('[data-field-scope] p').textContent.includes('Flag (bool)')&&document.querySelector('[data-field-scope] p').textContent.endsWith('true')"),"Draft lost");
            That(Frames(storeB).Count==0,"Preview wrote to journal");
            await p.Click(B(field+".save"));await p.Wait(B("!"+field+".dirty&&"+Page.State(first,"Flag")+"?.saved.value===true"));
            await Check(p,B(draft+".dirty&&"+draft+".input.value==='73'"),"Local draft replaced");
            var changes=Frames(storeB).Single().Commit["Changes"]!.AsArray();
            That(changes.Count==4&&changes.Select(x=>x!["Target"]!["ObjectId"].S()+"|"+x["Target"]!["FieldId"].S()).ToHashSet().SetEquals(
                [anchor+"|schema:field:"+ns+"/ExternalSchema:Flag",first+"|Flag",second+"|Flag",schema+"|$schema-state"]),"Unexpected field migration targets");
            await Check(p,B("(async()=>{try{await call('/api/managed-field-scope',{id:"+J(schema)+",schemaVersion:0});return false}catch(e){return e.code==='schema_scope_unavailable'}})()"),"Stale scope accepted");
            await Check(p,B("(async()=>{try{await call('/api/table-undo?revision=1');return false}catch(e){return e.code==='undo_stale'}})()"),"Unexpected structural inverse");
            await p.Click(B(draft+".reset"));await Back(p);await Open(p,"beta",second);
            await p.Wait(B(Page.State(second,"Flag")+".saved.value===true"));
            // Undo the values as an ordinary group, not the structural addition.
            foreach(string id in new[]{first,second}){
                await p.Fill(E("#catalog-search"),id.Split("::")[1]);
                await p.Click(E("[data-select-id='"+id+"']"));
            }
            await p.Click(E("#table-open"));await p.Wait(B("tableState.open&&!tableState.loading&&tableState.ids.length===2"));
            var key=(await p.Eval(B("tableOptions().find(c=>c.name==='Flag').key"))).S();
            await p.Fill(E("#table-column"),key);await p.Click(E("#table-add-column"));
            foreach(string id in new[]{first,second}){
                var row="#table-body [data-table-row='"+id+"'] ";
                await p.Click(E(row+"th input"));await p.Fill(E(row+"[data-table-field=Flag] select"),"false");
            }
            await p.Fill(E("#table-fill-column"),key);await p.Click(E("#table-save-selected"));
            await p.Wait(B("tableGroup===null&&tableState.lastGroupRevision===2"));
            await p.Click(E("#table-undo-group"));await p.Wait(B("!tableState.undoLoading&&tableGroup===null&&tableState.lastGroupRevision===3"));
            That(Frames(storeB).Skip(1).All(f=>f.Commit["Changes"]!.AsArray().Count==2),"Value group or inverse split");
            await p.Click(E("#table-close"));
            original=(await p.Eval(B(draft+".saved.value"))).I();
            await p.Fill(B(draft+".input"),"89");await Back(p);await Rename(p);
            await Check(p,picker+".value===''&&"+reverse+"===null&&"+B(field+".save.disabled"),"Rename preselected or invented an inverse");
            await p.Fill(picker,"Count");
            foreach(string bad in new[]{"count","fLAG","9Bad","하나",new string('A',65)}){
                await p.Fill(next,bad);await Check(p,B(field+".save.disabled"),"Invalid rename enabled");
            }
            await p.Fill(next,"Amount");await p.Click(B(field+".save"));
            await p.Wait(B(field+".state.textContent.includes('겹치는 내 초안')&&"+draft+".input.value==='89'"));
            await p.Click(B(field+".reset"));
            await Check(p,picker+"===null&&!"+name+".hidden&&"+B(draft+".dirty&&!"+field+".dirty"),"Cancel lost unrelated controls or draft");
            await p.Click(B(draft+".reset"));await p.Fill(B(flag+".input"),"false");
            await Back(p);await Rename(p);await p.Fill(picker,"Count");await p.Fill(next,"Amount");
            await Back(p);await Rename(p);
            await Check(p,picker+".value==='Count'&&"+next+".value==='Amount'&&"+B("document.querySelector('[data-field-scope] p').textContent.includes('Count → Amount (int)')"),"Rename draft lost");
            That(Frames(storeB).Count==3,"Rename preview or conflict wrote to journal");
            await p.Click(B(field+".save"));
            await p.Wait(B("!"+field+".dirty&&"+Page.State(first,"Amount")+"?.saved.value==="+original+"&&"+amount+"?.saved.value===11"));
            ExactRename("Count","Amount",4);
            await Check(p,B(flag+".dirty&&"+flag+".input.value==='false'&&"+flag+".saved.value===true"),"Unrelated value draft lost");
            await Check(p,B("(async()=>{try{await call('/api/table-undo?revision=4');return false}catch(e){return e.code==='undo_stale'}})()"),"Rename incorrectly exposed as a table group");
            await p.Click(B(flag+".reset"));
            await p.Fill(B(amount+".input"),"23");await p.Click(B(amount+".save"));
            await p.Wait(B(amount+".saved.value===23&&!"+amount+".dirty"));
            await p.Click(Q("[data-editor=alpha]"));await p.Wait(In("alpha",draft+".dirty&&"+draft+".input.value==='81'&&!"+Page.State(first,"Flag")));
            await p.Click(In("alpha",draft+".reset"));
            That(Frames(Store("alpha")).Count==0&&Frames(storeB).Count==5&&host.Results==0,"Other project or Run changed");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage("about:blank");await Login(p,host);
            foreach(string id in new[]{first,second}){
                await Open(p,"beta",id);await p.Wait(B(Page.State(id,"Flag")+".saved.value===true"));await Back(p);
            }
            await Check(p,B(Page.State(first,"Amount")+".saved.value==="+original+"&&"+amount+".saved.value===23"),"Restart lost distinct values");
            await Rename(p);await p.Click(reverse);
            await Check(p,picker+".value==='Amount'&&"+next+".value==='Count'","Wrong inverse pair");
            That(Frames(storeB).Count==5,"Reverse suggestion saved automatically");
            await p.Click(B(field+".save"));
            await p.Wait(B("!"+field+".dirty&&"+draft+"?.saved.value==="+original+"&&"+Page.State(second,"Count")+"?.saved.value===23"));
            ExactRename("Amount","Count",6);
            await Back(p);await Open(p,"alpha",first);await p.Fill(In("alpha",draft+".input"),"82");await Back(p,"alpha");
            await Archive(p,"remove",23);
            await p.Fill(archive,"Flag");await p.Wait(B("document.querySelectorAll('[data-archive-value=Flag]').length===2"));
            await p.Fill(archive,"Count");await Values(p,23);
            await p.Fill(B(draft+".input"),"97");await p.Click(B(field+".save"));
            await p.Wait(B(field+".state.textContent.includes('겹치는 내 초안')&&"+draft+".input.value==='97'"));
            await p.Click(B(field+".reset"));await Check(p,B(draft+".dirty&&!"+field+".dirty"),"Cancel erased value draft");
            await p.Click(B(draft+".reset"));await Back(p);
            That(Frames(storeB).Count==6,"Archive preview or cancel committed");
            await Archive(p,"remove",23);
            // A real ordinary value save changes a target without changing
            // the schema version. The earlier preview must not delete it.
            await p.Fill(B(peer+".input"),"29");await p.Click(B(peer+".save"));await p.Wait(B(peer+".saved.value===29&&!"+peer+".dirty"));
            await p.Click(B(field+".save"));
            await p.Wait(B(field+".dirty&&"+field+".save.disabled&&"+field+".state.textContent.includes('저장할 수 없습니다')&&!document.querySelector('[data-archive-value]')"));
            That(Frames(storeB).Count==7&&Frames(storeB).Last().Commit["Changes"]!.AsArray().Count==1,"Stale preview committed");
            await p.Click(Part("[data-archive-refresh]"));await Values(p,29);
            await p.Fill(B(flag+".input"),"false");await p.Click(B(field+".save"));
            await p.Wait(B("!"+field+".dirty&&!"+draft+"&&!"+peer));
            ExactArchive("remove",8);
            await Check(p,B(flag+".dirty&&"+flag+".input.value==='false'&&"+flag+".saved.value===true"),"Unrelated draft erased");
            await Check(p,B("(async()=>{try{await call('/api/table-undo?revision=8');return false}catch(e){return e.code==='undo_stale'}})()"),"Removal treated as table Undo");
            await p.Click(B(flag+".reset"));await Back(p);await Pick(p,"beta",schema);
            await Check(p,"$('home-pack-remove').hidden&&!$('home-pack-restore').hidden","Last field or missing restore");
            await Archive(p,"restore",29);await p.Click(B(field+".reset"));
            await p.Click(Q("[data-editor=alpha]"));await p.Wait(In("alpha",draft+".dirty&&"+draft+".input.value==='82'"));
            await p.Click(In("alpha",draft+".reset"));
            That(Frames(storeB).Count==8&&Frames(Store("alpha")).Count==0,"Restore cancel or foreign project saved");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage("about:blank");await Login(p,host);
            foreach(string id in new[]{first,second}){
                await Open(p,"beta",id);await Check(p,B("!"+Page.State(id,"Count")+"&&"+Page.State(id,"Flag")+".saved.value===true"),"Removal lost after restart");await Back(p);
            }
            await Archive(p,"restore",29);await p.Click(B(field+".save"));
            await p.Wait(B("!"+field+".dirty&&"+draft+"?.saved.value==="+original+"&&"+peer+"?.saved.value===29"));
            ExactArchive("restore",9);
            await Check(p,B("(async()=>{try{await call('/api/table-undo?revision=9');return false}catch(e){return e.code==='undo_stale'}})()"),"Restore treated as table Undo");
            await Back(p);await Pick(p,"beta",schema);
            await Check(p,"$('home-pack-restore').hidden","Archive offered after restore");
            const string literal="<b>문구</b> \"이름\"";
            await Begin(p);await p.Fill(name,"Title");await p.Fill(type,"string");await p.Fill(value,literal);
            await p.Click(B(field+".save"));
            await p.Wait(B("!"+field+".dirty&&"+Page.State(first,"Title")+"?.saved.value==="+J(literal)));
            await Back(p);
            foreach(var (key,one,two,edit) in new (string,object,object,string)[]{("Title",literal,"다른 값","다른 값"),("Flag",true,false,"false")})
            {
                string a=Page.State(first,key),b=Page.State(second,key);
                await Open(p,"beta",second);await p.Fill(B(b+".input"),edit);await p.Click(B(b+".save"));
                await p.Wait(B("!"+b+".dirty&&"+b+".saved.value==="+J(two)));await Back(p);
                foreach(string mode in new[]{"remove","restore"})
                {
                    await Pick(p,"beta",schema);await p.Click(Q("#home-pack-"+mode));
                    await p.Wait("selected==='beta'&&"+B(field+"?.objectForm.mode.value==="+J(mode)));
                    await p.Fill(archive,key);
                    await p.Wait(B("!"+field+".save.disabled&&document.querySelectorAll('[data-archive-value="+key+"]').length===2"));
                    foreach(var (id,item) in new[]{(first,one),(second,two)})
                        await Check(p,Part("[data-consumer='"+id+"'] [data-archive-value="+key+"]")+".textContent===JSON.stringify("+J(item)+")","Archive changed typed literal");
                    await Check(p,B("!document.querySelector('[data-archive-value] b')"),"Archive injected markup");
                    await p.Click(B(field+".save"));
                    await p.Wait(B("!"+field+".dirty&&"+(mode=="remove"?"!"+a+"&&!"+b:
                        a+"?.saved.value==="+J(one)+"&&"+b+"?.saved.value==="+J(two))));
                    await Back(p);
                }
            }
            That(Frames(storeB).Count==16,"Typed round trips split");
            await Archive(p,"remove",29);
            await Check(p,B("(async()=>{const f="+field+";const proposal={id:f.row.id,field:objectTarget(f),version:f.objectForm.schemaVersion,archiveBasis:f.homeCreation.preview.basis};await call('/api/disconnect',{});try{await call('/api/propose',proposal);return false}catch(e){return /401|403/.test(e.message)}})()"),"Expired session could propose removal");
            That(Frames(storeB).Count==16,"Expired proposal committed");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage("about:blank");await Login(p,host);
            foreach(var (id,expectedValue) in new[]{(first,original),(second,29)}){
                await Open(p,"beta",id);await p.Wait(B(Page.State(id,"Count")+".saved.value==="+expectedValue));await Back(p);
            }
            await Check(p,B(Page.State(second,"Title")+".saved.value==='다른 값'&&"+Page.State(second,"Flag")+".saved.value===false&&"+flag+".saved.value===true"),"Typed values changed on restart");
            await Begin(p);await p.Fill(name,"Flag");await Check(p,B(field+".save.disabled"),"Restart lost new field");
            That(Frames(storeB).Count==16,"Restart changed journal");
            // A confirmed opaque implementation invalidates the host's closed
            // reference proof without changing the consumer count or schema version.
            await p.Fill(name,"Late");await p.Fill(value,"5");await Back(p);
            const string body=ns+"::ExternalBody";
            await Open(p,"beta",body);
            string code=Page.State(body,"body:common");
            await p.Fill(B(code+".input"),"return 0+0;");await p.Click(B(code+".save"));
            await p.Wait(B(code+".saved.value==='return 0+0;'&&!"+code+".dirty"));
            await Check(p,B("(async()=>{try{await call('/api/managed-field-scope',{id:"+J(schema)+",schemaVersion:10,rename:true});return false}catch(e){return e.code==='schema_scope_unavailable'}})()"),"Opaque dependency allowed rename");
            await Check(p,B("(async()=>{try{await call('/api/managed-field-scope',{id:"+J(schema)+",schemaVersion:10,archiveMode:'remove',field:'Count'});return false}catch(e){return e.code==='schema_scope_unavailable'}})()"),"Opaque dependency allowed removal");
            await Back(p);await Pick(p,"beta",schema);await p.Click(Q("#home-pack-field"));
            await p.Wait("$('home-pack-status').textContent.includes('전체 적용 대상')&&selected===null");
            await p.Click(Q("[data-editor=beta]"));await p.Click(B(field+".save"));
            await p.Wait(B(field+".state.textContent.includes('저장할 수 없습니다')&&"+field+".dirty&&!"+field+".pending"));
            await Check(p,name+".value==='Late'&&"+value+".value==='5'","Unproved scope lost draft");
            var frames=Frames(storeB);
            That(frames.Count==17&&frames.Last().Commit["Changes"]!.AsArray().Count==1&&
                frames.Last().Commit["Changes"]![0]!["Target"]!["ObjectId"].S()==body,"Unproved scope partially saved");
            await p.Click(B(field+".reset"));
        }
        foreach(var pair in sources)Same(pair.Key,pair.Value);
        pass("Home field scope, twin projects and drafts, two direct consumers, inherited family blocked, literal preview, validation, cancel, atomic Save, stale scope and unsupported structural Undo rejected, value group Undo, restart, live proof invalidation with draft retained, rename conflict and cancel, atomic six-target rename, explicit reverse after restart keeps intervening edit, stale archive refused, exact removal and restore through host restarts, expired session blocked, distinct boolean and literal string round trips");
    }
}
