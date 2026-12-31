using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task TypedPackTransfer()
    {
        string source=Path.Combine(tools.Root,"typed-pack-transfer"),store=source+"-store";
        await tools.Emit(source);Write(source,"start.csbody","return 0;");
        const string pack="Integrated.Lib",slot=pack+"::Transferslot",body=pack+"::Transferbody";
        string schema=Id("Transferschema"),info=Id("Transferinfo"),kind=Id("Transferkind"),module=Id("Transfermodule"),one=Id("Transferone"),two=Id("Transfertwo"),anchor=Id("Anchorone");
        string[] members=[schema,info,kind,module,one,two];
        string parent=Id("Transferparent"),child=Id("Transferchild"),parentObject=Id("Transferparentobject"),childObject=Id("Transferchildobject"),refSchema=Id("Transferrefschema"),refObject=Id("Transferrefobject");
        string[] inherited=[parent,child,parentObject,childObject,refSchema,refObject];
        string M(string id)=>pack+"::"+id.Split("::")[1];
        string choices=J(new[]{new{id="ready",name="Ready"},new{id="done",name="Done"}}),numbers=J(new Dictionary<string,int>{{"ready",12},{"done",23}});
        Append(source,"project.cproj","""
            element Transferschema schema "transfer-schema.celem";
            element Transferinfo schema "transfer-info.celem";
            element Transferkind enum "transfer-kind.celem";
            element Transfermodule module "transfer-module.celem";
            element Transferone object "transfer-one.celem";
            element Transfertwo object "transfer-two.celem";
            element Transferparent schema "transfer-parent.celem";
            element Transferchild schema "transfer-child.celem";
            element Transferparentobject object "transfer-parent-object.celem";
            element Transferchildobject object "transfer-child-object.celem";
            element Transferrefschema schema "transfer-ref-schema.celem";
            element Transferrefobject object "transfer-ref-object.celem";
            always Integrated.App::Transferparentobject; always Integrated.App::Transferchildobject; always Integrated.App::Transferrefobject;
            element ExternalSchema schema "collision-schema.celem";
            element Collision object "collision.celem";
            always Integrated.App::Transferone; always Integrated.App::Transfertwo;
            """);
        Write(source,"transfer-parent.celem",$"schema {parent} {{ field Score single general int; }}");
        Write(source,"transfer-child.celem",$"schema {child} extends {parent} {{ field Label single general string; }}");
        Write(source,"transfer-parent-object.celem",$"object {parentObject} {{ use schema {child}; data Score = 4; data Label = \"parent\"; }}");
        Write(source,"transfer-child-object.celem",$"object {childObject} extends {parentObject} {{ data Score = 8; }}");
        Write(source,"transfer-ref-schema.celem",$"schema {refSchema} {{ field Link single reference {child}; }}");
        Write(source,"transfer-ref-object.celem",$"object {refObject} {{ use schema {refSchema}; data Link = {childObject}; }}");
        Write(source,"collision-schema.celem",$"schema {Id("ExternalSchema")} {{ field Value single general int; }}");
        Write(source,"collision.celem",$"object {Id("Collision")} {{ use schema {Id("ExternalSchema")}; data Value = 2; }}");
        Write(source,"transfer-schema.celem",$"schema {schema} {{ field Count single general int; field Detail single compound {info}; field Mood single enum {kind}; field Peer single reference {schema}; }}");
        Write(source,"transfer-info.celem",$"schema {info} {{ field Label single general string; field Weight single general int; }}");
        Write(source,"transfer-kind.celem",$"enum {kind} {{ value editorEnumProfile = \"nominal-members-native-v2\"; value editorEnumValues = {J(choices)}; value editorEnumNumbers = {J(numbers)}; }}");
        Write(source,"transfer-module.celem",$"module {module} {{ require {slot} (int) -> int; default {slot} with {body}; }}");
        Write(source,"transfer-one.celem",$"object {one} {{ use schema {schema}; module {module}; data Count = 5; data Detail = {{ Label = \"Alpha\"; Weight = 7; }}; data Mood = \"ready\"; data Peer = {two}; }}");
        Write(source,"transfer-two.celem",$"object {two} {{ use schema {schema}; data Count = 9; data Detail = {{ Label = \"Beta\"; Weight = 11; }}; data Mood = \"done\"; data Peer = {one}; }}");
        Append(source,"lib/pack.cpack","element Transferslot function \"transfer-slot.celem\"; element Transferbody implementation \"transfer-body.celem\";");
        Write(source,"lib/transfer-slot.celem",$"function {slot} (int input) -> int {{ }}");
        Write(source,"lib/transfer-body.celem",$"implementation {body} for {slot} (int input) -> int {{ body common \"transfer-body.csbody\"; }}");
        Write(source,"lib/transfer-body.csbody","return 8;");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string group="windows.get("+J(schema)+").semanticGroup";
        int moved;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var spectator=await Login(server,"limited");
            await p.Open(schema);await p.Open(anchor);await q.Open(one);await q.Open(anchor);
            await p.Wait(group+"?.transfer?.options.length===2");
            await p.Fill(group+".transfer",pack);await p.Click(group+".plan");
            await p.Wait(group+".receipt?.targets.length===6&&!"+group+".confirm.disabled");
            That(await Api(p,"/api/semantic-group?subject="+Uri.EscapeDataString(schema)+"&also=pack:Unknown.Pack")==409,"Unapproved pack admitted");
            That(await Api(p,"/api/semantic-group?subject="+Uri.EscapeDataString(Id("ExternalSchema"))+"&also=pack:Integrated.Lib")==409,"Destination type name collision admitted");
            await ProposeRefusal(p,schema,"$typed-pack:Integrated.Lib",0,403);
            await Monitor(p);await Monitor(q);
            await q.Input(one,"Count","91");await q.Close(one);
            int before=Frames(store).Count;
            await p.Click(group+".confirm");await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait("tableGroup===null");That(Frames(store).Count==before,"Rebutted typed group partially published");
            That((await p.Eval("recorded.every(r=>r.path!=='/api/submit')"))!.GetValue<bool>(),"Typed transfer values disclosed before approval");
            await q.Open(one);That((await q.Eval(Page.State(one,"Count")+".input.value")).S()=="91","Closed typed draft lost");
            await q.Button(one,"Count","초안 취소");
            await p.Click(group+".plan");await p.Wait(group+".receipt?.targets.length===6&&!"+group+".confirm.disabled");
            await q.Save(one,"Count","6",6);
            int stale=Frames(store).Count;
            await p.Click(group+".confirm");await p.Wait("tableGroup===null");
            That(Frames(store).Count==stale,"Stale typed component basis committed");
            await q.Save(anchor,"Count","71",71);await p.Confirm(anchor,"Count",71);
            await p.Click(group+".plan");await p.Wait(group+".receipt?.targets.length===6&&!"+group+".confirm.disabled");
            int beforeMove=Frames(store).Count;
            await p.Click(group+".confirm");
            await p.Wait("tableGroup===null&&"+string.Join("&&",members.Select(id=>"catalogEntries.has("+J(M(id))+")")));
            await q.Wait("catalogEntries.has("+J(M(one))+")");
            That(Frames(store).Count==beforeMove+1,"Typed transfer not one frame");
            await p.Open(M(one));await p.Confirm(M(one),"Count",6);
            That((await p.Eval("catalogEntries.get("+J(M(one))+").owner==="+J(pack)+"&&catalogEntries.get("+J(one)+").transferredTo==="+J(M(one))))!.GetValue<bool>(),"Native ownership projection differs");
            That(await Api(spectator,"/api/read",new{id=M(one)})==403,"Restricted reader saw transferred owner");
            await ProposeRefusal(q,one,"Count",1,409);
            await q.Open(M(one));
            await ProposeRefusal(q,M(one),"Count",2,409); // missing ownership epoch cannot authorize a moved edit
            That(await Api(q,"/api/propose",new{id=M(one),field="Count",version=2,ownershipRevision=0})==409,"Stale ownership epoch admitted");
            That(await Api(spectator,"/api/propose",new{id=M(one),field="Count",version=2,ownershipRevision=0})==403,"Unscoped destination edit admitted");
            int editBefore=Frames(store).Count;
            await p.Save(M(one),"Count","10",10);await q.Confirm(M(one),"Count",10);
            That(Frames(store).Count==editBefore+1,"Moved value not one canonical frame");
            await p.Save(M(one),"Mood","done","done");await q.Confirm(M(one),"Mood","done");
            That((await q.Eval(Page.State(M(one),"Peer")+".input.options.length===2&&[..."+Page.State(M(one),"Peer")+".input.options].every(o=>o.value.startsWith("+J(pack+"::")+"))"))!.GetValue<bool>(),"Moved reference choices escaped closure");
            await q.Save(M(one),"Peer",M(one),new Dictionary<string,string>{{"$ref",M(one)}});await p.Confirm(M(one),"Peer",new Dictionary<string,string>{{"$ref",M(one)}});
            That(Frames(store).Count==editBefore+3,"Moved nominal/reference values not independent frames");
            await q.Input(M(one),"Count","99");await q.Close(M(one));
            await p.Open(M(schema));
            string aliasGroup="windows.get("+J(M(schema))+").semanticGroup";
            await p.Click(aliasGroup+".plan");await p.Wait(aliasGroup+".receipt?.undoRevision>0");
            await p.Click(aliasGroup+".confirm");await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait("tableGroup===null");
            That(Frames(store).Count==editBefore+3,"Dirty destination Undo lost draft");
            await q.Open(M(one));That((await q.Eval(Page.State(M(one),"Count")+".input.value")).S()=="99","Moved draft lost");
            await q.Button(M(one),"Count","초안 취소");
            await q.Save(anchor,"Count","72",72);await p.Confirm(anchor,"Count",72);
            foreach(var page in new[]{p,q})
                That((await page.Eval("recorded.filter(r=>r.path==='/api/propose').every(r=>Object.keys(r.body).every(k=>['id','field','version','basis','saveGroup','undoRevision','ownershipRevision'].includes(k))&&(r.body.saveGroup??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version')&&(r.body.basis??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version'))&&notices.filter(n=>n.kind==='proposal').every(n=>(n.affected??[]).every(a=>Object.keys(a).sort().join(',')==='field,id,version'))"))!.GetValue<bool>(),"Typed group preflight leaked values");
            int beforeInvalid=Frames(store).Count;
            var bad=(await p.Eval("call('/api/propose',{id:"+J(M(one))+",field:'Peer',version:"+Page.State(M(one),"Peer")+".saved.version,ownershipRevision:"+Page.State(M(one),"Peer")+".saved.ownershipRevision})"))!;
            var version=(await p.Eval(Page.State(M(one),"Peer")+".saved.version")).I();
            That(await Api(p,"/api/submit",new{proposal=bad["proposal"].S(),id=M(one),field="Peer",version,value=new Dictionary<string,string>{{"$ref",anchor}}})==409,"External reference escaped transferred closure");
            That(Frames(store).Count==beforeInvalid,"Invalid transferred reference wrote history");
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Typed transfer ordinary Save accessed source/compiler");
            }
            moved=Frames(store).Count;Same(source,original);
        }
        async Task Prove(int revision,bool packed)
        {
            var receipt=await Build(store,revision,digest,"portable");
            try
            {
                string root=receipt["output"].S(),owner=packed?Path.Combine(root,"lib"):root;
                string manifest=packed?"pack.cpack":"project.cproj";
                string file(string name)=>Path.Combine(owner,packed?"overlay-transfer-"+name+".celem":name switch
                {"Transferschema"=>"transfer-schema.celem","Transferinfo"=>"transfer-info.celem","Transferkind"=>"transfer-kind.celem","Transfermodule"=>"transfer-module.celem","Transferone"=>"transfer-one.celem",_=>"transfer-two.celem"});
                string IdAt(string id)=>packed?M(id):id;
                string registrations=File.ReadAllText(Path.Combine(owner,manifest));
                foreach(string id in members)That(registrations.Contains("element "+id.Split("::")[1]+" ",StringComparison.Ordinal),"Moved registration missing "+id);
                string schemaText=File.ReadAllText(file("Transferschema")),oneText=File.ReadAllText(file("Transferone")),kindText=File.ReadAllText(file("Transferkind"));
                That(schemaText.Contains("compound "+IdAt(info),StringComparison.Ordinal)&&schemaText.Contains("enum "+IdAt(kind),StringComparison.Ordinal)&&schemaText.Contains("reference "+IdAt(schema),StringComparison.Ordinal)&&
                    oneText.Contains("use schema "+IdAt(schema),StringComparison.Ordinal)&&oneText.Contains("module "+IdAt(module),StringComparison.Ordinal)&&oneText.Contains("data Peer = "+IdAt(one),StringComparison.Ordinal)&&oneText.Contains("Weight = 7",StringComparison.Ordinal)&&kindText.Contains("editorEnumNumbers",StringComparison.Ordinal),"Typed native reference/value mapping differs");
                That(File.ReadAllText(Path.Combine(root,"project.cproj")).Contains("always "+IdAt(one)+";",StringComparison.Ordinal),"Manifest typed root differs");
                var linked=Parse(File.ReadAllText(receipt["report"]!["publicCatalog"].S()))["elements"]!.AsArray();
                var native=linked.Single(row=>row!["id"].S()==IdAt(one))!;
                That(native["typedData"]!["Count"]!["scalar"].I()==10&&native["typedData"]!["Peer"]!["reference"].S()==IdAt(one)&&
                    native["typedData"]!["Detail"]!["members"]!["Weight"]!["scalar"].I()==7&&
                    native["typedData"]!["Mood"]!["scalar"].S()=="done"&&
                    native["typedDataContracts"]!["Mood"]!["type"].S()==IdAt(kind)&&
                    native["typedDataContracts"]!["Detail"]!["type"].S()==IdAt(info),
                    "Actual built public linkage typed contracts/values differ");
                That(!linked.Any(row=>row!["id"].S()==(packed?one:M(one))),"Retired owner in compiled public catalog");
                var nativeKind=linked.Single(row=>row!["id"].S()==IdAt(kind))!;
                That(Parse(nativeKind["metadataValues"]!["editorEnumNumbers"]!["value"].S())["ready"].I()==12&&
                    Parse(nativeKind["metadataValues"]!["editorEnumNumbers"]!["value"].S())["done"].I()==23,"Kind integer identities changed");
                var build=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);
                That(build.Code==0,"Legacy module harness build failed");
                string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
                string workspace=Path.Combine(tools.Root,"typed-module-run-"+revision);
                var compiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(root,"project.cproj"),workspace,IdAt(one),IdAt(module),"portable"],useTemp:true);
                That(compiled.Code==0,"Native moved module Compile: "+compiled.Err+" "+compiled.Out);
                var closure=Parse(compiled.Out)["Closure"]!;
                That(closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==slot&&row["Implementation"].S()==body),"Moved module provider differs");
                var run=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(root,"project.cproj"),workspace,closure["Id"].S(),slot,"[5]"],useTemp:true);
                That(run.Code==0&&Parse(run.Out)["Value"].I()==8,"Actual module runtime result differs");
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await Prove(moved,true);Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(schema);await p.Open(M(schema));await p.Open(M(one));await p.Confirm(M(one),"Count",10);
            await p.Open(anchor);await p.Confirm(anchor,"Count",72);
            That(await Api(q,"/api/semantic-group?subject="+Uri.EscapeDataString(M(schema)))==409,"Other author destination Undo admitted");
            string movedGroup="windows.get("+J(M(schema))+").semanticGroup";
            await p.Click(movedGroup+".plan");await p.Wait(movedGroup+".receipt?.targets.length===6&&"+movedGroup+".receipt.undoRevision>0");
            await p.Click(movedGroup+".confirm");await p.Wait("tableGroup===null&&!catalogEntries.has("+J(M(one))+")&&catalogEntries.get("+J(one)+").kind==='object'");
            That(await Api(p,"/api/read",new{id=M(one)})==403,"Retired destination remains readable");
            await p.Open(one);await p.Confirm(one,"Count",10);await p.Confirm(one,"Mood","done");await p.Confirm(one,"Peer",new Dictionary<string,string>{{"$ref",one}});
        }
        That(Frames(store).Count==moved+1,"Typed inverse not one frame");
        await Prove(moved+1,false);Same(source+"-offline",original);
        async Task Toggle(Page page,string root,bool move,int count)
        {
            await page.Open(root);
            string g="windows.get("+J(root)+").semanticGroup";
            if(move){await page.Wait(g+"?.transfer?.options.length===2");await page.Fill(g+".transfer",pack);}
            await page.Click(g+".plan");await page.Wait(g+"?.receipt?.targets.length==="+count+"&&!"+g+".confirm.disabled");
            await page.Click(g+".confirm");await page.Wait("tableGroup===null&&"+(move?"catalogEntries.has("+J(M(root))+")":"!catalogEntries.has("+J(root)+")"));
        }
        int inheritanceMoved;
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            int insertion=Frames(store).Count;
            await Toggle(p,parent,true,6);
            await q.Wait("catalogEntries.has("+J(M(childObject))+")");
            That((await q.Eval("catalogEntries.get("+J(M(child))+").parent==="+J(M(parent))+"&&catalogEntries.get("+J(M(childObject))+").parent==="+J(M(parentObject))))!.GetValue<bool>(),"Inherited destination catalog parent differs");
            That(Frames(store).Count==insertion+1,"Inherited component not atomic");
            inheritanceMoved=Frames(store).Count;
        }
        async Task ProveInherited(int revision,bool packed)
        {
            var receipt=await Build(store,revision,digest,"portable");
            try
            {
                string I(string id)=>packed?M(id):id;
                var linked=Parse(File.ReadAllText(receipt["report"]!["publicCatalog"].S()))["elements"]!.AsArray();
                var obj=linked.Single(row=>row!["id"].S()==I(childObject))!;
                var reference=linked.Single(row=>row!["id"].S()==I(refObject))!;
                That(obj["typedData"]!["Score"]!["scalar"].I()==8&&obj["typedData"]!["Label"]!["scalar"].S()=="parent"&&
                    reference["typedData"]!["Link"]!["reference"].S()==I(childObject)&&reference["typedDataContracts"]!["Link"]!["type"].S()==I(child),"Inherited native values or reference mismatch");
                string root=receipt["output"].S();
                string childText=File.ReadAllText(Path.Combine(root,packed?"lib/overlay-transfer-Transferchild.celem":"transfer-child.celem"));
                string objectText=File.ReadAllText(Path.Combine(root,packed?"lib/overlay-transfer-Transferchildobject.celem":"transfer-child-object.celem"));
                That(childText.Contains("extends "+I(parent),StringComparison.Ordinal)&&objectText.Contains("extends "+I(parentObject),StringComparison.Ordinal),"Inherited parent identity mismatch");
                That(inherited.All(id=>linked.Any(row=>row!["id"].S()==I(id))&&!linked.Any(row=>row!["id"].S()==(packed?id:M(id)))),"Inherited owner mismatch");
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await ProveInherited(inheritanceMoved,true);
        string freshSchema=Id("Newtransferschema"),freshObject=Id("Newtransferobject"),freshSecond=Id("Newtransfersecond");
        int freshMoved,removedMoved;long oldOwnership;
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var spectator=await Login(server,"limited");
            await Toggle(p,M(parent),false,6);
            await p.Open(anchor);await q.Open(anchor);await Monitor(p);await Monitor(q);
            await FormMode(p,anchor,"pair","Newtransferschema","Newtransferobject");await Define(p,anchor,0,"Count","int","12");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);
            await p.Open(freshObject);await p.Confirm(freshObject,"Count",12);
            await p.Open(freshSchema);string freshGroup="windows.get("+J(freshSchema)+").semanticGroup";
            await p.Wait(freshGroup+"?.transfer?.options.length===2");await p.Fill(freshGroup+".transfer",pack);await p.Click(freshGroup+".plan");
            await p.Wait(freshGroup+"?.receipt?.targets.length===2");
            await FormMode(q,anchor,"reuse","Newtransferschema","Newtransfersecond");await Initial(q,anchor,"Count","23");
            await q.Button(anchor,"object:new");await FormReady(q,anchor);
            int stale=Frames(store).Count;
            await p.Click(freshGroup+".confirm");await p.Wait("tableGroup===null");
            That(Frames(store).Count==stale,"Old dynamic consumer closure committed");
            await p.Wait("windows.get("+J(anchor)+").schemas.get('Newtransferschema')?.consumers===2");
            await FormMode(p,anchor,"field","Newtransferschema");await Define(p,anchor,0,"Flag","bool","true");
            await p.Button(anchor,"object:new");
            try{await FormReady(p,anchor);}catch(TimeoutException error){
                throw new InvalidOperationException("Shared primitive growth UI: "+(await p.Eval(Page.State(anchor,"object:new")+".state.textContent")).S(),error);
            }
            await p.Confirm(freshObject,"Flag",true);await q.Open(freshSecond);await q.Confirm(freshSecond,"Flag",true);
            await q.Save(freshSecond,"Flag","false",false);await p.Open(freshSecond);await p.Confirm(freshSecond,"Flag",false);
            await Toggle(p,freshSchema,true,3);
            await p.Open(M(freshObject));await q.Open(M(freshObject));await p.Save(M(freshObject),"Count","17",17);await q.Confirm(M(freshObject),"Count",17);
            await p.Open(M(freshSecond));await q.Open(M(freshSecond));await q.Confirm(M(freshSecond),"Count",23);await q.Confirm(M(freshSecond),"Flag",false);
            await p.Confirm(M(freshObject),"Flag",true);await p.Save(M(freshObject),"Flag","false",false);await q.Confirm(M(freshObject),"Flag",false);
            oldOwnership=(await p.Eval(Page.State(M(freshObject),"Count")+".saved.ownershipRevision")).I();
            string schemaStatus="windows.get("+J(anchor)+").schemas.get('Newtransferschema')";
            await p.Wait(schemaStatus+"?.id==="+J(M(freshSchema))+"&&"+schemaStatus+".fieldLifecycle===true");
            int schemaVersion=(await p.Eval(schemaStatus+".version")).I();
            await ProposeRefusal(p,anchor,"schema:field:Newtransferschema:Label",schemaVersion,409,"stale_revision");
            That(await Api(spectator,"/api/propose",new{id=anchor,field="schema:field:Newtransferschema:Label",version=schemaVersion,ownershipRevision=oldOwnership})==403,"Restricted role admitted moved structural proposal");
            await FormMode(p,anchor,"field","Newtransferschema");await Define(p,anchor,0,"Label","string","initial");
            int fieldBefore=Frames(store).Count;
            await p.Button(anchor,"object:new");await FormReady(p,anchor);
            await p.Confirm(M(freshObject),"Label","initial");await q.Confirm(M(freshSecond),"Label","initial");
            That(Frames(store).Count==fieldBefore+1,"Moved field addition not one frame");
            await q.Save(M(freshSecond),"Label","peer","peer");await p.Confirm(M(freshSecond),"Label","peer");
            await q.Input(M(freshSecond),"Label","local");
            async Task Rename(string from,string to)
            {
                await FormMode(p,anchor,"rename","Newtransferschema");
                await p.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"0\"]')",from);
                await p.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"1\"]')",to);
            }
            await Rename("Label","Caption");
            try{await Rebut(p,q,anchor,"object:new",M(freshSecond),"Label",store);}catch(TimeoutException error){
                throw new InvalidOperationException("Moved rename UI: "+(await p.Eval(Page.State(anchor,"object:new")+".state.textContent")).S()+
                    " / peer anchor: "+(await q.Eval(Page.State(anchor,"object:new")+".state.textContent")).S(),error);
            }
            int closedBefore=Frames(store).Count;
            int submissions=(await p.Eval("recorded.filter(r=>r.path==='/api/submit').length")).I();
            await q.Close(M(freshSecond));
            await p.Button(anchor,"object:new");await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");await p.Wait(Pending(anchor,"object:new"));
            That(Frames(store).Count==closedBefore&&(await p.Eval("recorded.filter(r=>r.path==='/api/submit').length")).I()==submissions,"Closed moved field draft not protected");
            await q.Open(M(freshSecond));That((await q.Eval(Page.State(M(freshSecond),"Label")+".input.value")).S()=="local","Closed moved field draft lost");
            await q.Button(M(freshSecond),"Label","초안 취소");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);
            await p.Confirm(M(freshObject),"Caption","initial");await q.Confirm(M(freshSecond),"Caption","peer");
            await q.Save(M(freshSecond),"Caption","latest","latest");await p.Confirm(M(freshSecond),"Caption","latest");
            async Task FieldLife(string mode)
            {
                await FormMode(p,anchor,mode,"Newtransferschema");await p.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"0\"]')","Caption");
                await p.Button(anchor,"object:new");await FormReady(p,anchor);
            }
            await FieldLife("remove");await q.Wait("!"+Page.State(M(freshSecond),"Caption"));
            removedMoved=Frames(store).Count;
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Moved structural Save accessed source/compiler");
            }
        }
        var removedBuild=await Build(store,removedMoved,digest,"portable");
        try
        {
            var linked=Parse(File.ReadAllText(removedBuild["report"]!["publicCatalog"].S()))["elements"]!.AsArray();
            That(linked.Where(row=>row!["id"].S()==M(freshObject)||row!["id"].S()==M(freshSecond)).All(row=>row!["typedData"]!["Caption"] is null&&row["typedData"]!["Label"] is null),"Removed moved field in actual compiled catalog");
        }
        finally{DeleteBuild(removedBuild,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(anchor);await q.Open(anchor);await p.Open(M(freshSecond));await q.Open(M(freshSecond));
            await p.Wait("windows.get("+J(anchor)+").schemas.get('Newtransferschema')?.ownershipRevision==="+oldOwnership);
            await FormMode(p,anchor,"restore","Newtransferschema");await p.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"0\"]')","Caption");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await q.Confirm(M(freshSecond),"Caption","latest");
            await FormMode(p,anchor,"rename","Newtransferschema");
            await p.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"0\"]')","Caption");
            await p.Fill(Page.Field(anchor,"object:new")+".querySelector('[data-field-name=\"1\"]')","Label");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await q.Confirm(M(freshSecond),"Label","latest");
            freshMoved=Frames(store).Count;
        }
        async Task ProveFresh(int revision,bool packed)
        {
            var receipt=await Build(store,revision,digest,"portable");
            try
            {
                var linked=Parse(File.ReadAllText(receipt["report"]!["publicCatalog"].S()))["elements"]!.AsArray();
                string id=packed?M(freshObject):freshObject;
                That(linked.Single(row=>row!["id"].S()==id)!["typedData"]!["Count"]!["scalar"].I()==17&&linked.Single(row=>row!["id"].S()==(packed?M(freshSecond):freshSecond))!["typedData"]!["Count"]!["scalar"].I()==23,"Fresh moved consumer value mismatch");
                That(linked.Any(row=>row!["id"].S()==(packed?M(freshSchema):freshSchema))&&!linked.Any(row=>row!["id"].S()==(packed?freshObject:M(freshObject))),"Fresh native owner mismatch");
                That(!linked.Single(row=>row!["id"].S()==id)!["typedData"]!["Flag"]!["scalar"]!.GetValue<bool>()&&
                    !linked.Single(row=>row!["id"].S()==(packed?M(freshSecond):freshSecond))!["typedData"]!["Flag"]!["scalar"]!.GetValue<bool>(),"Added shared field lost during migration");
                That(linked.Single(row=>row!["id"].S()==id)!["typedData"]!["Label"]!["scalar"].S()=="initial"&&
                    linked.Single(row=>row!["id"].S()==(packed?M(freshSecond):freshSecond))!["typedData"]!["Label"]!["scalar"].S()=="latest"&&
                    linked.Single(row=>row!["id"].S()==id)!["typedData"]!["Caption"] is null,"Moved structural lifecycle lost latest values");
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await ProveFresh(freshMoved,true);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(M(freshObject));await p.Confirm(M(freshObject),"Count",17);
            await Toggle(p,M(freshSchema),false,3);
            await p.Open(freshObject);await p.Confirm(freshObject,"Count",17);await p.Confirm(freshObject,"Flag",false);await p.Confirm(freshObject,"Label","initial");
        }
        await ProveFresh(freshMoved+1,false);
        await ProveInherited(freshMoved+1,false);

        string dKind=Id("Dynamictransferkind"),dInfo=Id("Dynamictransferinfo"),dModule=Id("Dynamictransfermodule"),dOwner=Id("Dynamictransferowner"),dObject=Id("Dynamictransferobject"),dLink=Id("Dynamictransferlink"),dLinkObject=Id("Dynamictransferlinkobject");
        string[] dynamicMembers=[dKind,dInfo,dModule,dOwner,dObject,dLink,dLinkObject];
        int dynamicRevision;
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(anchor);await q.Open(anchor);await Monitor(p);await Monitor(q);
            async Task CreateContract(string kindName,string id,string definition)
            {
                string form=Page.Field(anchor,"contract:new");
                await p.Fill(form+".querySelector('[data-part=contract-kind]')",kindName);
                await p.Fill(form+".querySelector('[data-part=contract-name]')",id.Split("::")[1]);
                await p.Fill(form+".querySelector('[data-part=contract-definition]')",definition);
                await p.Button(anchor,"contract:new");await q.Wait(Listed(id));
                await p.Wait("!"+Page.State(anchor,"contract:new")+".pending&&!"+Page.State(anchor,"contract:new")+".dirty");
            }
            string k=Page.Field(anchor,"kind:new");
            await p.Fill(k+".querySelector('[data-part=kind-name]')","Dynamictransferkind");
            await p.Fill(k+".querySelector('[data-part=kind-members]')",choices);
            await p.Button(anchor,"kind:new");await q.Wait(Listed(dKind));await p.Wait("!"+Page.State(anchor,"kind:new")+".pending");
            await CreateContract("schema",dInfo,J(new[]{new{name="Weight",type="int"},new{name="Label",type="string"}}));
            await CreateContract("module",dModule,J(new[]{new{function=slot,provider=body}}));
            await CreateContract("schema",dOwner,J(new[]{new{name="Count",type="int"},new{name="Mood",type="native:single:enum:"+dKind},new{name="Detail",type="native:single:compound:"+dInfo}}));
            await p.Wait("windows.get("+J(anchor)+").schemas.has('Dynamictransferowner')");
            await FormMode(p,anchor,"reuse","Dynamictransferowner","Dynamictransferobject");await Initial(p,anchor,"Count","13");
            await Initial(p,anchor,"Mood",J("ready"));await Initial(p,anchor,"Detail",J(new{Label="dynamic",Weight=42}));
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await p.Open(dObject);
            await p.Save(dObject,"$module-attachment",dModule,dModule);
            string dRef="native:single:reference:"+dOwner;
            await q.Wait("nominalAuthoringChoices.some(c=>c.type==="+J(dRef)+")");
            await FormMode(q,anchor,"pair","Dynamictransferlink","Dynamictransferlinkobject");
            await Define(q,anchor,0,"Link",dRef,J(new Dictionary<string,string>{{"$ref",dObject}}));
            await q.Button(anchor,"object:new");await FormReady(q,anchor);
            await Toggle(p,dOwner,true,dynamicMembers.Length);
            await q.Wait("catalogEntries.has("+J(M(dLinkObject))+")");
            await p.Open(M(dObject));await p.Confirm(M(dObject),"Count",13);
            await p.Save(M(dObject),"Count","16",16);await q.Open(M(dObject));await q.Confirm(M(dObject),"Count",16);
            dynamicRevision=Frames(store).Count;
        }
        async Task ProveDynamic(int rev,bool packed)
        {
            var receipt=await Build(store,rev,digest,"portable");
            try
            {
                string I(string id)=>packed?M(id):id;
                var linked=Parse(File.ReadAllText(receipt["report"]!["publicCatalog"].S()))["elements"]!.AsArray();
                var obj=linked.Single(row=>row!["id"].S()==I(dObject))!;
                var link=linked.Single(row=>row!["id"].S()==I(dLinkObject))!;
                That(obj["typedData"]!["Count"]!["scalar"].I()==16&&obj["typedData"]!["Mood"]!["scalar"].S()=="ready"&&obj["typedData"]!["Detail"]!["members"]!["Weight"]!["scalar"].I()==42&&
                    obj["typedDataContracts"]!["Mood"]!["type"].S()==I(dKind)&&obj["typedDataContracts"]!["Detail"]!["type"].S()==I(dInfo)&&
                    link["typedData"]!["Link"]!["reference"].S()==I(dObject)&&link["typedDataContracts"]!["Link"]!["type"].S()==I(dOwner),"Dynamic nominal closure native values and contracts differ");
                That(dynamicMembers.All(id=>linked.Any(row=>row!["id"].S()==I(id))&&!linked.Any(row=>row!["id"].S()==(packed?id:M(id)))),"Dynamic native registrations differ");
                string root=receipt["output"].S();
                string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
                string session=Path.Combine(tools.Root,"dynamic-module-run-"+rev);
                var compiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(root,"project.cproj"),session,I(dObject),I(dModule),"portable"],useTemp:true);
                That(compiled.Code==0,"Native dynamic Module Compile: "+compiled.Err+" "+compiled.Out);
                var closure=Parse(compiled.Out)["Closure"]!;
                var run=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(root,"project.cproj"),session,closure["Id"].S(),slot,"[5]"],useTemp:true);
                That(run.Code==0&&Parse(run.Out)["Value"].I()==8,"Native dynamic Module result differs");
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await ProveDynamic(dynamicRevision,true);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(M(dObject));await p.Confirm(M(dObject),"Count",16);
            await Toggle(p,M(dOwner),false,dynamicMembers.Length);
            await p.Open(dObject);await p.Confirm(dObject,"Count",16);
        }
        await ProveDynamic(dynamicRevision+1,false);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");
            int beforeRepeat=Frames(store).Count;
            await Toggle(p,freshSchema,true,3);
            await p.Open(M(freshObject));await p.Confirm(M(freshObject),"Count",17);
            var currentVersion=(await p.Eval(Page.State(M(freshObject),"Count")+".saved.version")).I();
            That(await Api(p,"/api/propose",new{id=M(freshObject),field="Count",version=currentVersion,ownershipRevision=oldOwnership})==409,"Old ownership epoch reused after a new move");
            await Toggle(p,M(freshSchema),false,3);
            That(Frames(store).Count==beforeRepeat+2,"Repeated move/Undo not exact");
            // Any newly confirmed authored source invalidates this
            // admission-only type-closure proof, including after restart.
            string start=Id("StartBody");await p.Open(start);await p.Save(start,"body:common","return 0+0;","return 0+0;");
            That(await Api(p,"/api/semantic-group?subject="+Uri.EscapeDataString(schema)+"&also=pack:Integrated.Lib")==409,"Changed source retained old transfer proof");
        }
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");
            That(await Api(p,"/api/semantic-group?subject="+Uri.EscapeDataString(schema)+"&also=pack:Integrated.Lib")==409,"Replayed source change restored old transfer proof");
            Same(source+"-offline",original);
        }
        pass("captured Schema/Object/Information/Kind/Module native typed reference closure atomic pack transfer, exact manifest and nominal data remapping, closed peer draft rebut, independent value, canonical destination editing and closed alias draft rebut, native Build/Run and real module dispatch before/after Undo, source-offline replay, inherited reference closure and freshly created primitive schema growth and multiple consumer move/edit/Undo, dynamic Information/Kind/Module and compound/reference component, moved schema field add/rename/remove/restore and inverse");
    }
}
