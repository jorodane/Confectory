using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task NominalHome(string source,string store,string approval,string graph)
    {
        string config=source+"-home.json",instances=source+"-instances";
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        const string projectId="shared",model="editors.get('shared')";
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=projectId,label="Values",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        var build=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers"]);
        That(build.Code==0,"Adapter build failed "+build.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        await using var host=await StartHome(config,traceLinux:false,environment:McpEnvironment());
        await host.ParticipantReply("owner shared "+secret,true);
        await using var p=await browser.NewPage(host.Url);await p.Viewport(2200,1160);
        string Q(string css)=>"document.querySelector("+J(css)+")";
        await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
        await p.Click(Q("[data-open-project=shared]"));await p.Wait(model+"?.ready===true");
        await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:McpEnvironment()));
        await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
        await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string E(string css)=>In(Q(css));
        if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
        await p.Fill(E("#catalog-search"),"RelayBody");await p.Click(E("[data-browse-id='"+graph+"']"));
        await p.Wait(In(Page.State(graph,"group")+"?.saved.graph"));
        await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!==null");
        await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
        string scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
        async Task Review(int rev,object changes){
            string task=(await client.Tool("workspace_stage",new{scopeId,projectId,revision=rev,changes}))["task"].S();
            await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
            await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
            await p.Fill(Q("#mcp-proposals"),task);await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.native");
            That(Frames(store).Count==rev,"Review committed without approval");
            await p.Capture(Path.Combine(tools.Evidence,"nominal-"+rev+".png"));
            await p.PointerClick(Q("#worker-approve"));await p.Wait(model+".info.revision==="+(rev+1));
        }
        async Task<string> Read(string path,int revision){
            var fields=await client.Tool("workspace_list",new{scopeId,projectId,wiring="payload."+path});
            var read=fields["matches"]!.AsArray().FirstOrDefault(row=>row!["kind"].S()=="schema-field"&&row["to"].S()=="exit:return")
                ??throw new InvalidOperationException("No field "+path+" "+fields);
            string slot=read["field"].S();
            var preview=await client.Tool("workspace_inspect",new{scopeId,projectId,id=graph,pinField=slot,
                bindingRevision=revision,pinValue=read["pinValue"]});
            await Review(revision,preview["proposal"]!["changes"]!);
            string edge=In(Page.State(graph,slot)+".callKey");await p.Wait(edge);
            return (await p.Eval(edge)).S();
        }
        await Read("Child.Count",0);
        var mood=await Read("Choice",1);
        var reference=await Read("Ref",2);
        Console.WriteLine("SCHEMA MCP owner review added nested payload.Child.Count, enum and typed reference");
        string site="insert:"+reference+":exit:return";
        string Part(string css)=>In(Page.Field(graph,site)+"?.querySelector("+J(css)+")");
        await p.Wait(Part("[data-part=insert-kind]"));
        await p.Fill(Part("[data-part=insert-kind]"),"call");
        await p.Fill(Part("[data-part=call-feature]"),"Integrated.App::Choose");
        foreach(var (arg,sourceKey) in new[]{("value","node:"+mood),("first","node:"+reference),("rules","input:rules")})
            await p.Fill(Part("[data-arg-binding="+arg+"]"),sourceKey);
        await p.Fill(Part("[data-arg-value=flag]"),"true");
        await p.Click(In(Page.State(graph,site)+".save"));await p.Wait(model+".info.revision===4");
        var calls=await client.Tool("workspace_list",new{scopeId,projectId,wiring="Choose"});
        var edits=new List<JsonNode>();
        foreach(var (name,input) in new[]{("first","first"),("value","mood")}){
            string pinField=calls["matches"]!.AsArray().Single(row=>row!["function"]?.ToString()=="Integrated.App::Choose"&&row["name"].S()==name)!["field"].S();
            var spec=await client.Tool("workspace_inspect",new{scopeId,projectId,id=graph,pinField,bindingRevision=4});
            var options=spec["options"]!.AsArray();
            var selected=options.Single(o=>o!["key"].S()=="input:"+input)!["pinValue"]!;
            var wrong=await client.Tool("workspace_inspect",new{scopeId,projectId,id=graph,pinField,bindingRevision=4,
                pinValue=new{input=name=="value"?"twin":"second"}},true);
            That(wrong["code"].S()=="pin_contract","Missing type refusal "+wrong);
            var proposed=await client.Tool("workspace_inspect",new{scopeId,projectId,id=graph,pinField,bindingRevision=4,pinValue=selected});
            edits.Add(proposed["proposal"]!["changes"]![0]!);
        }
        await Review(4,edits);
        That(Frames(store).Count==5&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Partial nominal change");
        Console.WriteLine("SCHEMA reviewed ref and enum as one confirmed frame, wrong identities rejected");
        await p.Fill(Q("#run-target"),"portable");await p.Click(Q("#run"));
        string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
        await p.Wait(pending,120);var job=(await p.Eval(pending+".id")).S();var approvalData=await host.Review(job);
        That(approvalData["revision"].I()==5,"Wrong nominal revision");
        await host.Command("approve "+job+" "+approvalData["approval"].S());
        await p.Wait(model+".jobs.find(j=>j.id==="+J(job)+")?.state==='completed'",180);
        await p.Wait("jobLogs.get("+J(job)+")?.includes('nominal=12:False:True:True')");
        Console.WriteLine("SCHEMA Home portable Run received approved inputs, nominal=12:False:True:True");
    }

    public async Task Nominal()
    {
        string source=Path.Combine(tools.Root,"nominal-source"),store=Path.Combine(tools.Root,"nominal-store");
        await tools.Emit(source);
        const string app="Integrated.App::",lib="Integrated.Lib::";
        const string local=app+"Mood",foreign=lib+"Mood",state=app+"Zstate",schema=app+"Zshape",
            infoA=app+"Infoa",infoB=app+"Infob",module=app+"Rules",score=app+"Score",typeprobe=app+"Typeprobe",twin=app+"Twin",relay=app+"RelayBody";
        string Symbol(string id)=>"E"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(id)))).ToLowerInvariant()[..24];
        string Clr(string id,string space="Information")=>$"Confectory.{space}.{Symbol(id.Split("::")[0])}.{Symbol(id)}";
        string payload=Clr(app+"Payload");
        string kindA=Clr(local),kindB=Clr(foreign),refA=Clr(infoA,"Reference"),refB=Clr(infoB,"Reference"),valA=Clr(infoA),mod=Clr(module),kindTwin=Clr(twin);
        void Write(string file,string text)=>HostTools.WriteFixtureText(Path.Combine(source,file),text);
        void Append(string file,string text){string old=File.ReadAllText(Path.Combine(source,file));int end=old.LastIndexOf('}');Write(file,old[..end]+"\n"+text+"\n"+old[end..]);}
        string EnumSource(string id,bool external)
        {
            var rows=new List<object>{new{id="ready",name="Ready"},new{id="done",name="Done"}};
            var numbers=new Dictionary<string,int>{{"ready",external?7:12},{"done",external?17:23}};
            if(external){rows.Add(new{id="foreign-only",name="Other"});numbers.Add("foreign-only",37);}
            return $"enum {id} {{ value editorEnumProfile=\"nominal-members-native-v2\"; value editorEnumValues={J(J(rows))}; value editorEnumNumbers={J(J(numbers))}; }}";
        }
        Write("mood.celem",EnumSource(local,false));Write("twin.celem",EnumSource(twin,false));Write("lib/mood.celem",EnumSource(foreign,true));
        Write("zshape.celem",$"schema {schema} {{ field Mood single enum {local}; field Other single enum {foreign}; }}");
        Write("zstate.celem",$"object {state} {{ use schema {schema}; data Mood = \"ready\"; data Other = \"ready\"; }}");
        Write("infoa.celem",$"schema {infoA} {{ field Count single general int; }}");
        Write("infob.celem",$"schema {infoB} {{ field Count single general int; }}");
        Write("payload.celem",$"schema {app}Payload {{ field Values multiple general int; field Child single compound {infoA}; field Choice single enum {local}; field Ref single reference {infoA}; }}");
        Append("project.cproj","element Payload schema \"payload.celem\";");
        Write("rules.celem",$"module {module} {{ require {score} ({kindA}, {kindB}) -> int; }}");
        string scoreSig=$"({kindA} a, {kindB} b) -> int",probeSig=$"({refA} first, {refB} second, {valA} value, {mod} rules) -> bool";
        Write("score.celem",$"function {score} {scoreSig} {{ provide {score} with {app}ScoreBody; }}");
        Write("score-body.celem",$"implementation {app}ScoreBody for {score} {scoreSig} {{ body common \"score.csbody\"; }}");
        Write("score.csbody",$"if (!typeof({kindA}).IsEnum || !typeof({kindB}).IsEnum || typeof({kindA})==typeof({kindB})) throw new InvalidOperationException(); return (int)a+(int)b;");
        Write("typeprobe.celem",$"function {typeprobe} {probeSig} {{ provide {typeprobe} with {app}TypeprobeBody; }}");
        Write("typeprobe-body.celem",$"implementation {app}TypeprobeBody for {typeprobe} {probeSig} {{ body common \"typeprobe.csbody\"; }}");
        Write("typeprobe.csbody",$"var methods=typeof({mod}).GetMethods(); return typeof({refA}).IsValueType && typeof({refB}).IsValueType && typeof({valA}).IsValueType && typeof({refA})!=typeof({refB}) && typeof({refA})!=typeof({valA}) && typeof({mod}).IsInterface && methods.Length==1 && methods[0].GetParameters()[0].ParameterType==typeof({kindA}) && methods[0].GetParameters()[1].ParameterType==typeof({kindB});");
        var graphFiles=(await tools.Probe("--emit-overlay-nominal-blueprint-fixture")).AsObject();
        foreach(var (filename,text) in graphFiles){Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(source,filename))!);Write(filename,text.S());}
        foreach(var definition in new[]{
            (Name:"Passref",Signature:$"({refA} first) -> {refA}",Body:"return first;"),
            (Name:"Sumitems",Signature:"(int[] items) -> int",Body:"int total=0; foreach(var number in items)total+=number; Console.WriteLine(\"sum=\"+total); return total;"),
            (Name:"Passmodule",Signature:$"({mod} rules) -> {mod}",Body:"return rules;"),
            (Name:"Choose",Signature:$"({kindA} value, {refA} first, {mod} rules, bool flag) -> {kindA}",Body:"Console.WriteLine(\"nominal=\"+(int)value+\":\"+first.IsBound+\":\"+(rules is null)+\":\"+flag); return value;")})
        {
            string name=definition.Name,id=app+name,impl=id+"Body";
            Write(name+".celem",$"function {id} {definition.Signature} {{ provide {id} with {impl}; }}");
            Write(name+"-body.celem",$"implementation {impl} for {id} {definition.Signature} {{ body common \"{name}.csbody\"; }}");
            Write(name+".csbody",definition.Body);
            Append("project.cproj",$"element {name} function \"{name}.celem\"; element {name}Body implementation \"{name}-body.celem\";");
        }
        Append("project.cproj","element Twin enum \"twin.celem\"; element Relay function \"relay/pair.celem\"; element RelayBody implementation \"relay/pair-body.celem\";");
        Append("lib/pack.cpack","element Mood enum \"mood.celem\";");
        Append("project.cproj","""
            element Mood enum "mood.celem"; element Zshape schema "zshape.celem"; element Zstate object "zstate.celem";
            element Infoa schema "infoa.celem"; element Infob schema "infob.celem"; element Rules module "rules.celem";
            element Score function "score.celem"; element ScoreBody implementation "score-body.celem";
            element Typeprobe function "typeprobe.celem"; element TypeprobeBody implementation "typeprobe-body.celem";
            always Integrated.App::Zstate;
            """);
        Append("start-body.celem",$"import {score} as Score ({kindA}, {kindB}) -> int; import {typeprobe} as Typeprobe ({refA}, {refB}, {valA}, {mod}) -> bool; import {app}Relay as Relay ({kindA}, {kindTwin}, {refA}, {refB}, {mod}, {payload}) -> {kindA};");
        Write("start.csbody",$$"""
            string a="", b="";
            var assembly=System.Reflection.Assembly.GetEntryAssembly()!;
            using(var stream=assembly.GetManifestResourceStream("public-linkage.json")??System.IO.File.OpenRead(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(assembly.Location)!,"public-linkage.json")))
            using(var doc=System.Text.Json.JsonDocument.Parse(stream)) {
                foreach(var row in doc.RootElement.GetProperty("elements").EnumerateArray()) {
                    if(row.GetProperty("id").GetString()=="{{state}}") {
                        var data=row.GetProperty("typedData"); a=data.GetProperty("Mood").GetProperty("scalar").GetString()!; b=data.GetProperty("Other").GetProperty("scalar").GetString()!;
                    }
                }
            }
            Console.WriteLine("kind="+a+","+b+":"+calls.Score.Invoke({{kindA}}Ids.FromId(a),{{kindB}}Ids.FromId(b)));
            Console.WriteLine("types="+calls.Typeprobe.Invoke(default({{refA}}),default({{refB}}),default({{valA}}),null!));
            Console.WriteLine("relay="+(int)calls.Relay.Invoke({{kindA}}Ids.FromId("ready"),{{kindTwin}}Ids.FromId("ready"),default({{refA}}),default({{refB}}),null!,new {{payload}} { Values=new int[]{2,4}, Child=new {{valA}} { Count=7 } }));
            return 0;
            """);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(state);
            foreach(string id in new[]{local,foreign,infoA,infoB,module})await p.Open(id);
            async Task<JsonNode> Definition(string id)=>Parse((await p.Eval(Page.State(id,"$definition")+".input.value")).S());
            var a=await Definition(local);var b=await Definition(foreign);
            That(a["contract"]!["clrType"].S()==kindA&&b["contract"]!["clrType"].S()==kindB&&kindA!=kindB,"Canonical enum identity");
            That((await Definition(infoA))["nominal"]!["referenceType"].S()==refA&&(await Definition(infoB))["nominal"]!["referenceType"].S()==refB&&refA!=refB,"Distinct information reference identity");
            That((await Definition(module))["nominal"]!["representation"].S()=="interface","Module interface metadata");
            That((await r.Eval(Page.State(state,"Mood")+".input.disabled"))!.GetValue<bool>(),"Reader enum writable");
            await p.Input(state,"Mood","done");await q.Input(state,"Other","done");
            await p.Button(state,"Mood");await q.Button(state,"Other");
            await r.Confirm(state,"Mood","done");await r.Confirm(state,"Other","done");
            await p.Confirm(state,"Other","done");await q.Confirm(state,"Mood","done");
            await q.Close(state);
            await p.Input(state,"Mood","ready");
            await RejectSubmit(p,state,"Mood","foreign-only",store,"Invalid field value");
            await p.Button(state,"Mood","초안 취소");
            await p.Confirm(state,"Mood","done");
            foreach(var page in new[]{p,q,r})await page.Open(relay);
            async Task<JsonNode> KindDraft(Page page,string slot,string id,string member)
            {
                string form=Page.Field(relay,slot);
                await page.Fill(form+"?.querySelector('[data-part=\"insert-kind\"]')","kind-value");
                await page.Fill(form+"?.querySelector('[data-part=\"kind-definition\"]')",id);
                await page.Fill(form+"?.querySelector('[data-part=\"kind-member\"]')",member);
                return Parse(J(new{kind="kind-value",definition=id,member}));
            }
            static string KindNode(JsonNode graph,string id)=>graph["nodes"]!.AsArray().Single(x=>x?["intent"]?.GetValue<string>()=="Kind member "+id)!["id"].S();
            static string CallNode(JsonNode graph,string id)=>graph["nodes"]!.AsArray().Single(x=>x?["feature"]?.GetValue<string>()==id)!["id"].S();
            string slot="insert:after:exit:return";
            var value=await KindDraft(p,slot,local,"done");
            await RejectSubmit(p,relay,slot,new{kind="kind-value",definition=local,member="old"},store,"Invalid field value");
            await p.Button(relay,slot);await r.Confirm(relay,slot,value);
            string n1=KindNode(await Graph(r,relay,"group",2),local);
            slot="insert:"+n1+":exit:return";value=await KindDraft(q,slot,twin,"ready");await q.Button(relay,slot);await r.Confirm(relay,slot,value);
            string n2=KindNode(await Graph(r,relay,"group",3),twin);
            slot="insert:"+n2+":exit:return";value=await CallDraft(p,relay,slot,app+"Passref",new(){{"first",new{input="first"}}});
            That((await p.Eval("[..."+Page.Field(relay,slot)+".querySelector('[data-arg-binding=\"first\"]').options].map(o=>o.value)"))!.AsArray().Select(x=>x.S()).SequenceEqual(["input:first"]),"Same-shaped wrong information reference offered");
            await p.Button(relay,slot);await r.Confirm(relay,slot,value);
            string refNode=CallNode(await Graph(r,relay,"group",4),app+"Passref");
            slot="insert:"+refNode+":exit:return";value=await CallDraft(q,relay,slot,app+"Passmodule",new(){{"rules",new{input="rules"}}});
            await q.Button(relay,slot);await r.Confirm(relay,slot,value);
            string moduleNode=CallNode(await Graph(r,relay,"group",5),app+"Passmodule");
            slot="insert:"+moduleNode+":exit:return";
            var arguments=new Dictionary<string,object>{{"value",new{node=n1}},{"first",new{input="first"}},{"rules",new{input="rules"}},{"flag",new{constant=true}}};
            value=await CallDraft(p,relay,slot,app+"Choose",arguments);
            var wrong=value.DeepClone();wrong["arguments"]!["value"]=Parse(J(new{node=n2}));
            await RejectSubmit(p,relay,slot,wrong,store,"Invalid field value");
            wrong=value.DeepClone();wrong["arguments"]!["first"]=Parse(J(new{input="second"}));
            await RejectSubmit(p,relay,slot,wrong,store,"Invalid field value");
            wrong=value.DeepClone();wrong["arguments"]!["rules"]=Parse(J(new{constant=(object?)null}));
            await RejectSubmit(p,relay,slot,wrong,store,"Invalid field value");
            await p.Button(relay,slot);await r.Confirm(relay,slot,value);
            string choose=CallNode(await Graph(r,relay,"group",6),app+"Choose");
            await BindingDraft(p,relay,"arg:"+choose+":first",new{node=refNode});
            await BindingDraft(q,relay,"arg:"+choose+":rules",new{node=moduleNode});
            await p.Button(relay,"arg:"+choose+":first");await q.Button(relay,"arg:"+choose+":rules");
            await r.Confirm(relay,"arg:"+choose+":first",new{node=refNode});await r.Confirm(relay,"arg:"+choose+":rules",new{node=moduleNode});
            await BindingDraft(p,relay,"$return-binding",new{node=choose});
            await RejectSubmit(p,relay,"$return-binding",new{node=n2},store,"Invalid field value");
            await p.Button(relay,"$return-binding");await r.Confirm(relay,"$return-binding",new{node=choose});
            await p.Input(relay,"cell:presence:"+n1,"false");await p.Button(relay,"cell:presence:"+n1,"셀 삭제 저장");
            await p.Wait(Page.State(relay,"cell:presence:"+n1)+".state.textContent.includes('graph_dependency')");
            That(Frames(store).Count==10,"Nominal rejected value changed journal");
            slot="insert:"+choose+":exit:return";
            string form=Page.Field(relay,slot);
            await p.Fill(form+"?.querySelector('[data-part=insert-kind]')","schema-field");
            string select=form+".querySelector('[data-part=schema-field]')";
            await p.Wait(select+"?.options.length>1");
            var command=Parse((await p.Eval("[..."+select+".options].find(o=>o.text.includes('payload.Values'))?.value")).S());
            await p.Fill(select,command.ToJsonString());
            var invalid=command.DeepClone();invalid["shape"]="stale";
            await RejectSubmit(p,relay,slot,invalid,store,"입력·스키마·필드 경로 또는 구조 버전이 일치하지 않습니다.");
            await p.Button(relay,slot);
            await r.Confirm(relay,slot,command);
            string graph=Page.State(relay,"group")+".saved.graph";
            await r.Wait(graph+".nodes.some(n=>n.intent?.includes('payload.Values'))");
            string array=(await r.Eval(graph))!["nodes"]!.AsArray().Single(x=>x!["intent"]?.ToString().Contains("payload.Values")==true)!["id"].S();
            slot="insert:"+array+":exit:return";
            var sum=await CallDraft(p,relay,slot,app+"Sumitems",new(){{"items",new{node=array}}});
            await p.Button(relay,slot);await r.Confirm(relay,slot,sum);
            Console.WriteLine("SCHEMA payload.Values read as int[] and passed to Sumitems, mismatched shape blocked");
            Same(source,original);
        }
        That(Frames(store).Count==12,"Missing typed value read");
        string ownerStore=store+"-owner";
        var (ownerApproval,_)=await tools.Inspect(source,ownerStore);
        await NominalHome(source,ownerStore,ownerApproval,relay);
        string offline=source+"-offline";Directory.Move(source,offline);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var r=await Login(server,"reader");await r.Open(state);await r.Confirm(state,"Mood","done");await r.Confirm(state,"Other","done");
        }
        var receipt=await Build(store,12,digest,"portable");
        try
        {
            var output=receipt["stdout"].S();
            That(output.Contains("sum=6",StringComparison.Ordinal)&&output.Contains("kind=done,done:40",StringComparison.Ordinal)&&output.Contains("types=True",StringComparison.Ordinal)&&output.Contains("nominal=23:False:True:True",StringComparison.Ordinal)&&output.Contains("relay=23",StringComparison.Ordinal),"Native enum/ref/module actual CLR result: "+output);
            Same(offline,original);
            pass("nominal enum member identity, distinct information structs and module interface, disjoint edits and wrong same-shape binding/member refusals, typed Kind/ref/module chain and return replay, actual CLR Build/Run");
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
    }
}
