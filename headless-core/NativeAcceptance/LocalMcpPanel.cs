using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpSuppliers()=>PanelScenario(false,firstSchema:true,suppliers:true);
    public Task LocalMcpSchema()=>PanelScenario(false,firstSchema:true);
    public Task LocalMcpArrayTypes()=>PanelScenario(false,named:true,arrayTypes:true);
    public Task LocalMcpArray()=>PanelScenario(false,named:true,arrays:true);
    public Task LocalMcpViewReuse()=>PanelScenario(false,named:true,viewReuse:true);
    public Task LocalMcpLinked()=>PanelScenario(false,named:true,linkedResults:true,arrays:true);
    public async Task LocalMcpWorkshop()
    {
        await PanelScenario(false,named:true,workshop:true);
        await PanelScenario(false,named:true,workshop:true,consumer:true);
    }
    public Task LocalMcpNamedBody()=>PanelScenario(false,named:true);
    public Task LocalMcpDeclare()=>PanelScenario(false,firstTool:true);
    public Task LocalMcpRoom()=>PanelScenario(true,roomControls:true);
    public Task LocalMcpFields()=>PanelScenario(true,roomControls:true,fieldSeat:true);
    public Task LocalMcpPeers()=>PanelScenario(true,roomControls:true,duplex:true);
    public Task LocalMcpPanel()=>PanelScenario(false);
    public Task LocalMcpEvent()=>PanelScenario(true,editableInput:true,extraPacks:true,eventFlow:true);
    public Task LocalMcpDiscovery()=>PanelScenario(true,editableInput:true,extraPacks:true);
    public Task LocalMcpLiteral()=>PanelScenario(true,editableInput:true);
    public Task LocalMcpWidget()=>PanelScenario(true);
    public Task LocalMcpTurn()=>PanelScenario(true,true);
    public Task LocalMcpOnboard()=>PanelScenario(true,true,true);
    public Task LocalMcpScreens()=>PanelScenario(true,screensOnly:true);
    public Task LocalMcpBatchChanged()=>PanelScenario(true,instancesOnly:true,batch:true,changeSource:true);
    public Task LocalMcpBatch()=>PanelScenario(true,instancesOnly:true,batch:true);
    public Task LocalMcpInstances()=>PanelScenario(true,instancesOnly:true);
    async Task PanelScenario(bool widgets,bool channel=false,bool onboarding=false,bool instancesOnly=false,bool screensOnly=false,bool packLinks=false,bool gates=false,bool fork=false,bool buttons=false,bool lifetime=false,bool restoreState=false,bool compose=false,bool rewire=false,bool joinCalls=false,bool branchJoin=false,bool pinMaps=false,bool nested=false,bool repeat=false,bool linear=false,bool outputs=false,bool multi=false,bool editableInput=false,bool extraPacks=false,bool batch=false,bool changeSource=false,bool firstSchema=false,bool firstTool=false,bool named=false,bool workshop=false,bool linkedResults=false,bool arrays=false,bool arrayTypes=false,bool suppliers=false,bool eventFlow=false,bool blocks=false,bool extractFlow=false,bool paced=false,bool viewReuse=false,bool roomControls=false,bool projectSlot=false,string? hostTarget=null,string? validOffer=null,string? spentOffer=null,bool consumer=false,bool binary=false,string? buildTarget=null,bool duplex=false,Func<int,int,Task>? pressHost=null,bool fieldSeat=false,Func<string,Task>? invitePeer=null,string? peerTarget=null)
    {
        const string project="shared",model="editors.get('shared')",field="body:common";
        string ns=consumer?"Local.Other::":"Blank.Panel::",entry=ns+"Entry",
            function=ns+"Boost",provider=function+"_Body";
        string? binaryId=null;
        string source=Path.Combine(tools.Root,consumer?"other-project":hostTarget is null?"mcp-panel":peerTarget==null?"mcp-panel-guest":"mcp-panel-peer"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        if(binary)instances=Path.Combine(tools.Root,"pack-profile");
        string proofFile=Path.Combine(tools.Root,"seat-calls.txt");
        var blank=Path.Combine(tools.Repo,"examples","blank-panel");
        void Copy(string from,string dest)
        {
            Directory.CreateDirectory(dest);
            foreach(var path in Directory.GetFiles(from).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"||Path.GetFileName(path)=="pack.cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(path)),File.ReadAllBytes(path));
        }
        Copy(blank,source);
        foreach(var pack in new[]{"ui-order","window-placement","base-ui","runtime-base","run-surface","frame-control"})
            Copy(Path.Combine(tools.Repo,"packs",pack),Path.Combine(source,"packs",pack));
        Copy(Path.Combine(tools.Repo,"targets","dotnet"),Path.Combine(source,"dotnet"));
        string manifest=File.ReadAllText(Path.Combine(blank,"project.cpack")).Replace("../../packs/","packs/").Replace("../../targets/dotnet/","dotnet/");
        if(consumer){
            manifest=manifest.Replace("Blank.Panel::",ns).Replace("project Blank.Panel ","project Local.Other ");
            foreach(var file in new[]{"Start.celem","Entry.celem"})
                Write(source,file,File.ReadAllText(Path.Combine(blank,file)).Replace("Blank.Panel::",ns));
        }
        if(roomControls){
            foreach(var (name,nsRoom) in new[]{("multiplay","MultiPlay"),("room-controls","RoomControls")}){
                Copy(Path.Combine(tools.Repo,"packs",name),Path.Combine(source,"packs",name));
                manifest=manifest.Insert(manifest.LastIndexOf('}'),$"registry Confectory.{nsRoom} \"packs/{name}/pack.cpack\"; dependency Confectory.{nsRoom} version \"0.1.0\";\n");
            }
            // Select the pack's presence-only provider. No states or screen definitions.
            Write(source,"Start.celem",File.ReadAllText(Path.Combine(blank,"Start.celem")).Replace("}",
                "provide Confectory.MultiPlay::Handle with Confectory.RoomControls::Lobby; }"));
        }
        string fieldProof=Path.Combine(tools.Root,"seat-values.txt");
        if(fieldSeat){
            // The game pack selects a writable field on its own live unit.
            // Both participants use exactly the same pack and contracts.
            foreach(var (folder,pack) in new[]{("object-model","ObjectModel"),("session-fields","SessionFields")}){
                Copy(Path.Combine(tools.Repo,"packs",folder),Path.Combine(source,"packs",folder));
                manifest=manifest.Insert(manifest.LastIndexOf('}'),$"registry Confectory.{pack} \"packs/{folder}/pack.cpack\"; dependency Confectory.{pack} version \"0.1.0\";\n");
            }
            string folderName=Path.Combine(source,"packs","unit");
            Copy(Path.Combine(tools.Repo,"tests","packs","fixtures","seat-unit"),folderName);
            Write(folderName,"Toggle.csbody",File.ReadAllText(Path.Combine(folderName,"Toggle.csbody")).Replace("\"seat-values.txt\"",J(fieldProof)));
            manifest=manifest.Insert(manifest.LastIndexOf('}'),"registry Test.Unit \"packs/unit/pack.cpack\"; dependency Test.Unit version \"0.1.0\";\n");
        }
        if(paced||roomControls){
            foreach(var name in new[]{"Range","Offset"}){
                string dir="integer-"+name.ToLowerInvariant();
                Copy(Path.Combine(tools.Repo,"packs",dir),Path.Combine(source,"packs",dir));
                manifest=manifest.Replace("element Start ",$"registry Confectory.Integer{name} \"packs/{dir}/pack.cpack\"; element Start ");
            }
            manifest=manifest.Replace("element Start ","dependency Confectory.IntegerOffset version \"1\"; element Start ");
        }
        if(roomControls){
            // The same isolated fixture in both builds records the executing
            // process externally. Neither linked program gets a role flag.
            var folder=Path.Combine(source,"packs","integer-offset");
            Write(folder,"Compute.csbody","System.IO.File.AppendAllText("+J(proofFile)+",Environment.ProcessId.ToString()+System.Environment.NewLine);\n"+
                File.ReadAllText(Path.Combine(folder,"Compute.csbody")));
        }
        if(paced){
            string folder=Path.Combine(source,"packs","timing");Directory.CreateDirectory(folder);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs","timing")).Where(path=>Path.GetExtension(path) is ".celem" or ".cpack" or ".json"))
                HostTools.WriteFixture(Path.Combine(folder,Path.GetFileName(file)),File.ReadAllBytes(file));
            manifest=manifest.Replace("element Start ","registry Confectory.Timing \"packs/timing/pack.cpack\"; dependency Confectory.Timing version \"0.1.0\"; element Start ");
        }
        if(viewReuse){
            foreach(var (pack,version,layout) in new[]{("Left","1","element-view-card"),("Right","2","element-view-table")}){
                Directory.CreateDirectory(Path.Combine(source,pack));
                Write(source,pack+"/pack.cpack",$"pack View.{pack} version \"{version}\" {{ element Display view \"display.celem\"; }}");
                Write(source,pack+"/display.celem",$"view View.{pack}::Display {{ value editorName = \"Display\"; value editorWindow = \"{layout}\"; }}");
                manifest=manifest.Replace("element Start ",$"registry View.{pack} \"{pack}/pack.cpack\"; dependency View.{pack} version \"{version}\"; element Start ");
            }
        }
        if(suppliers){
            Copy(Path.Combine(tools.Repo,"packs","object-model"),Path.Combine(source,"packs","object-model"));
            manifest=manifest.Replace("element Start ", "registry Confectory.ObjectModel \"packs/object-model/pack.cpack\"; dependency Confectory.ObjectModel version \"0.1.0\";\nelement Start ");
        }
        Write(source,"project.cproj",packLinks||extraPacks?AddWidgetPacks(source,manifest,gates||blocks,fork):manifest);
        if(blocks){
            var dir=Path.Combine(source,"packs","Numeric");
            OutputPack(source);
            Write(dir,"LinuxDivide.csbody","bonus=n+delta;active=n==3;System.Console.WriteLine(\"Split \"+n);return n+100;");
            var catalog=File.ReadAllText(Path.Combine(dir,"pack.cpack"));
            Write(dir,"pack.cpack",catalog.Insert(catalog.LastIndexOf('}'),
                "element Finish function \"Finish.celem\"; element Report implementation \"Report.celem\"; "));
            Write(dir,"Finish.celem","function Test.Numeric::Finish (int n, bool ready) -> int { provide Test.Numeric::Finish with Test.Numeric::Report; }");
            Write(dir,"Report.celem","implementation Test.Numeric::Report for Test.Numeric::Finish (int n, bool ready) -> int { body common \"Report.csbody\"; }");
            Write(dir,"Report.csbody","System.Console.WriteLine(\"Finish \"+n+\" \"+ready);return n;");
            foreach(var file in new[]{"Flip.celem","Invert.celem"})
                Write(dir,file,File.ReadAllText(Path.Combine(dir,file)).Replace("bool prior","int prior"));
            Write(dir,"Invert.csbody","System.Console.WriteLine(\"Test \"+prior); return prior==3;");
        }
        if(outputs)OutputPack(source);
        if(joinCalls)JoinPacks(source,branchJoin,nested);
        else if(compose)HostTools.WriteFixtureText(Path.Combine(source,"packs","Numeric","Linux.csbody"),"""
            var domain=System.AppDomain.CurrentDomain;
            int count=(int)(domain.GetData("test.compose")??0);
            if(delta!=1||n!=4+5*count)throw new System.InvalidOperationException("Unexpected argument or duplicate");
            domain.SetData("test.compose",count+1);
            System.Console.WriteLine("Second#"+(count+1)+" input="+n);
            if(count==2)throw new System.InvalidOperationException("Deliberate second call failure");
            return n+delta+1;
            """.Replace("n!=4+5*count",rewire?"(n!=4+5*count && n!=(count==0?6:count==1?27:90))":"n!=4+5*count"));
        That(File.ReadAllText(Path.Combine(source,"Entry.csbody")).Trim()=="return 0;"&&Directory.GetFiles(source,"*.celem").Length==2,"Expected empty scaffold");
        if(outputs){
            // Independent data fixture for the private editor, not part of the game logic.
            if(multi)CheckPack(source);
            Append(source,"project.cproj","""element ExampleSchema schema "schema.celem"; element Example object "example.celem";""");
            Write(source,"schema.celem","schema Blank.Panel::ExampleSchema { field Count single general int; field Extra single general int; field Enabled single general bool; }");
            Write(source,"example.celem","object Blank.Panel::Example { use schema Blank.Panel::ExampleSchema; data Count = 2; data Extra = 0; data Enabled = false; }");
        }
        int revisionExpected=instancesOnly?3:1;string? reuseStore=null;
        string privateScope="",privateTool="";
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        if(packLinks){
            string path=Path.Combine(source,"packs","Numeric","pack.cpack");
            string contents=File.ReadAllText(path);
            try{
                foreach(var replacement in new[]{contents.Replace("version \"1\"","version \"2\""),"pack Test.Numeric version \"1\" { standalone false; }"}){
                    HostTools.WriteFixtureText(path,replacement);
                    var wrong=await tools.Command(tools.Dotnet,[tools.Dll,"--project-overlay-approved-test",source,
                        Path.Combine(source,"project.cproj"),store,approval,"8765","--integrated"],timeout:30,useTemp:true);
                    That(wrong.Code!=0&&wrong.Err.Contains("approval digest differs")&&!Directory.Exists(store),"Pack change accepted");
                }
            }finally{HostTools.WriteFixtureText(path,contents);}
            Console.WriteLine("PACK Changed version and removed declarations invalidated prior approval before opening");
        }
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
            hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=project,label="Game authoring",root=source,
            store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,frameRuntime=true,localSupervision=channel||outputs||firstSchema||named}}}));
        var build=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers","-m:1"]);
        That(build.Code==0,"MCP adapter build failed "+build.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var env=McpEnvironment();
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        string target=buildTarget??(OperatingSystem.IsLinux()?"linux":"windows");
        async Task<Page> Owner(HomeHost host,Browser? profile=null)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=profile is null?await browser.NewPage(host.Url):await profile.NewPersistentPage(host.Url);
            await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));await p.Wait("!"+UI("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await p.Wait(model+"?.ready===true");await p.Fill(UI("run-target"),target);
            // The display pack can be present on a fresh desktop or after
            // another acceptance section. Enter the panel through its UI.
            if(!(await p.Eval(Inside(UI("office-host")+".hidden")))!.GetValue<bool>())
                await p.Click(Inside(UI("office-panels")));
            return p;
        }
        List<string> observedJobs=[];
        Task<string> Job(HomeHost host,Page p,string kind)=>VerifyJob(host,p,kind,false);
        async Task<string> VerifyJob(HomeHost host,Page p,string kind,bool fail)
        {
            // Follow-up builds run in the same Home. Never approve or inspect a previous result.
            string fresh=model+".jobs.find(j=>j.kind==="+J(kind)+"&&!"+J(observedJobs)+".includes(j.id)&&['awaiting-approval','failed'].includes(j.state))";
            await p.Wait("!!"+fresh,100);
            string id=(await p.Eval(fresh+".id")).S();
            observedJobs.Add(id);
            string state=model+".jobs.find(j=>j.id==="+J(id)+").state";
            That((await p.Eval(state)).S()=="awaiting-approval","Preparation failed "+host.FailureReason(id));
            var review=await host.Review(id);
            That(review["revision"].I()==revisionExpected&&review["target"].S()==target,"Wrong revision/target");
            if(roomControls){
                var routes=review["authored"]!["packImports"]!.AsArray();
                That(routes.Count==4&&routes.Count(r=>(r!["id"].S().StartsWith("Confectory.RoomControls::")||
                    fieldSeat&&r["id"].S().StartsWith("Test.Unit::"))&&r["version"].S()=="0.1.0")==3&&
                    routes.Any(r=>r!["id"].S()=="Confectory.IntegerOffset::Apply"&&r["version"].S()=="1"),
                    "Approval missing room imports");
            }
            else if(projectSlot){
                var receipt=review["authored"]!.ToJsonString();
                That(receipt.Contains("calls.Resolve.Invoke(state_Points)")&&receipt.Contains("calls.BoundSlot.Invoke(points)"),"Wrong receiver call");
            }
            else if(paced){
                var authored=review["authored"]!.ToJsonString();
                That(authored.Contains("DelayValue")&&authored.Contains("Paced")&&!authored.Contains("987654"),"Incorrect timed approval");
            }
            else if(suppliers&&kind=="context")That(review["context"]!["function"].S()==ns+"Compare","Wrong reference approval");
            else if(arrayTypes){
                if(kind=="context")That(review["context"]!["function"].S()==ns+"Inspect"&&
                    review["context"]!["args"]!.ToJsonString()==J(new object[]{Array.Empty<int>(),new[]{false,true,false},new[]{"ab","","ab"}}),"Array approval mismatch");
                else That(review["authored"]!["functionDeclarations"]!.AsArray().Single()!["id"].S()==ns+"Inspect","Wrong function");
            }
            else if(linkedResults&&revisionExpected is 4 or 5){
                if(kind=="context"){
                    var ctx=review["context"]!;
                    if(ctx["function"].S()==ns+"Measure")
                        That(ctx["args"]!.ToJsonString() is "[4,[3,1,3]]" or "[2,[9,-5,9]]"||fail&&ctx["args"]!.ToJsonString()=="[0,[]]","Unexpected producer inputs");
                    else{
                        bool useSecond=revisionExpected==5||ctx["args"]![0].I()==15;
                        That(ctx["function"].S()==ns+"Adjust"&&ctx["args"]![1].I()==(useSecond?7:9)&&ctx["args"]![2]!.GetValue<bool>()==useSecond,"Wrong invocation bound");
                    }
                }else That(review["authored"]!["functionDeclarations"]!.AsArray().Count==2&&!review["authored"]!.ToJsonString().Contains("987654"),"Wrong build or private draft");
            }
            else if(binary&&consumer){
                if(kind=="context")That(review["context"]!["function"].S()==binaryId,"Wrong binary context");
                else That(!review["authored"]!.ToJsonString().Contains("987654")&&
                    !review["authored"]!.ToJsonString().Contains(ns+"Measure_Body"),"Unexpected local source");
            }
            else if(named&&(revisionExpected==3||viewReuse||workshop)){
                if(kind=="context")That(review["context"]!["function"].S()==ns+"Measure"&&review["context"]!["args"]!.AsArray().Count==2,"Wrong context");
                else That(review["authored"]!["functionDeclarations"]!.AsArray().Single()!["id"].S()==ns+"Measure"&&
                    !review["authored"]!.ToJsonString().Contains("987654"),"Unexpected function or private draft");
            }
            else if(firstTool&&revisionExpected==1){
                var c=review["context"];
                if(kind=="context")That(c!["function"].S()==ns+"Evaluate"&&c["args"]![0].I()==7&&c["args"]![1].I()==3&&!c["args"]![2]!.GetValue<bool>(),"Arguments reordered");
                else {
                    var approved=review["authored"]!;
                    That(approved["functionDeclarations"]!.AsArray().Single()!["id"].S()==ns+"Evaluate"&&
                        approved["changes"]!.AsArray().Single()!["text"].S()=="return forward ? start + step : start - step;","Wrong first build");
                }
            }
            else if(kind=="context"&&outputs&&(revisionExpected==(multi?31:23)||multi&&revisionExpected is 24 or 32))That(review["context"]!["function"].S()==(multi?MultiId:SplitId)&&review["context"]!["args"]!.AsArray().Count==2,"Wrong multi context");
            else if(kind=="context"&&(joinCalls||rewire&&revisionExpected==12))That(review["context"]!["function"].S()==ChainId&&review["context"]!["args"]![0].I()==2,"Wrong chain context");
            else if(kind=="context")That((review["context"]!["function"].S()==function||batch&&review["context"]!["function"].S()==ns+"Triple")&&review["context"]!["args"]![0].I()==4,"Wrong context");
            else That(review["authored"]!.ToJsonString().Contains(eventFlow&&revisionExpected>=8?"calls.Twosteps.Invoke(state_Points,"+(extractFlow&&revisionExpected==20?"4":"3")+")":(editableInput||channel&&!onboarding)?"calls.Boost.Invoke(state_Points,"+(revisionExpected==1?"2":"3")+")":compose&&revisionExpected>=7?"calls.Combine.Invoke":packLinks&&revisionExpected>=11?"calls.WidgetPack_":screensOnly&&revisionExpected==7?"state_Points=calls.Boost.Invoke(state_Points);page=1;":instancesOnly&&revisionExpected==(batch?8:7)?"state_instance_One=calls.Boost.Invoke(state_instance_One)":!firstSchema&&revisionExpected>=12?"calls.Adjust.Invoke(state_Points,state_Ready,6)":"calls.Boost.Invoke(state_Points)")&&
                !review["authored"]!.ToJsonString().Contains("987654"),"Wrong confirmed sources");
            if(packLinks){
                var imports=review["authored"]!["packImports"]!.AsArray();
                if(multi&&revisionExpected>1)That(imports.Select(x=>x!["id"].S()).Order().SequenceEqual((revisionExpected==24?new[]{MathId,CheckId,FlipId,SplitId}:new[]{MathId,CheckId,FlipId}).Order()),"Multi linkage "+imports.ToJsonString());
                if(repeat){
                    var seq=review["authored"]!["functionDeclarations"]!.AsArray().Single(x=>x!["id"].S()==ChainId)!["sequence"]!;
                    That(seq[2]!["cell"].S()=="first"&&seq[3]!["cell"].S()=="second"&&seq[2]!["id"].S()==(linear?LineId:DuoId)&&seq[3]!["id"].S()==DuoId&&
                        seq[2]!["arguments"]![linear?"y":"b0"]!["constant"].I()==-1&&seq[3]!["arguments"]!["b0"]!["constant"].I()==2,"Build review merged distinct calls");
                }
                if(joinCalls)That(imports.Select(x=>x!["id"].S()).Order().SequenceEqual((repeat?new[]{TraceId,PackMerge,FlipId}:nested?new[]{MathId,FlipId,PackMerge,PeerBoost,TraceId}:new[]{MathId,FlipId,PackMerge,PeerBoost}).Order())&&
                    imports.All(x=>x!["version"].S()=="1"),"Wrong join closure "+imports.ToJsonString());
                else if(!multi||revisionExpected==1)That(revisionExpected==1?imports.Count==0:imports.Count==(outputs?3:gates?2:1)&&(!outputs||imports[2]!["id"].S()==SplitId)&&(!gates||imports[1]!["id"].S()==FlipId)&&imports[0]!["id"].S()==MathId&&
                    imports[0]!["version"].S()=="1"&&imports[0]!["implementation"].S()=="Test.Numeric::Compute"&&
                    imports[0]!["targets"]![target].S()==target,"Wrong pack import in Build approval");
            }
            await host.Command("approve "+id+" "+review["approval"].S());
            string expected=fail?"failed":kind=="frame"?"running":"completed";
            await p.Wait("['"+expected+"','failed','cancelled'].includes("+state+")",180);
            That((await p.Eval(state)).S()==expected,kind+" failed "+host.FailureReason(id));
            if(kind=="context"&&(multi||linkedResults)&&!fail){
                var last=host.ActionTiming().LastOrDefault();
                if(last!=null)Console.WriteLine("PORT_TIMING "+last.ToJsonString());
            }
            return id;
        }
        string root=ns+"Widget__Board",left=root+"__Left",right=root+"__Right";
        string flag=root+"__Toggle",word=root+"__Say",bind="workspace_stage_binding";
        string Prop(string id,string field)=>Inside("document.querySelector("+J("[data-layout-properties='"+id+"'] [data-layout-field='"+field+"']")+")");
        async Task OpenScreen(Page page,bool rebound=false){
            await page.Wait(Inside("catalogEntries.has("+J(left)+")&&catalogEntries.has("+J(right)+")"));
            await page.Eval(Inside("finderSelection.clear();finderSelection.add("+J(root)+");renderSelection()"));
            await page.Click(Inside(UI("layout-open")));
            await page.Wait(Inside("uiCatalog.root==="+J(root)+"&&layoutState.ids.has("+J(right)+")"));
            foreach(string control in new[]{left,right}){
                var select=Inside("document.querySelector("+J("[data-layout-select='"+control+"']")+")");
                if(!(await page.Eval(select+".checked"))!.GetValue<bool>())await page.Click(select);
                await page.Wait(Prop(control,"Text")+"!=null");
            }
            await page.Wait(Prop(root,"Initial")+"!=null");
            await page.Wait(Inside("layoutValue("+J(left)+",'Action')==="+J(multi?MultiId:outputs?SplitId:packLinks?MathId:rebound&&!instancesOnly?ns+"Adjust":function)+"&&layoutValue("+J(right)+",'Action')==="+J(gates?FlipId:ns+(instancesOnly&&rebound?"Boost":rebound?"Flip":"Triple"))));
        }
        async Task Play(HomeHost host,Page p,int initial)
        {
            var browser=p.Browser; // The player opens in the browser which owns this Home page.
            await p.PointerClick(UI("run"));string playerJob=await Job(host,p,"frame");
            string? player=null;
            for(int i=0;i<100&&player is null;i++){
                var targets=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
                player=targets.SingleOrDefault(row=>row!["targetId"].S()!=hostTarget&&row["targetId"].S()!=peerTarget&&row["type"].S()=="page"&&row["title"].S()=="Confectory · Play"&&
                    row["url"].S().StartsWith("http://127.0.0.1:",StringComparison.Ordinal)&&!row["url"].S().Contains('#'))?["targetId"].S();
                if(player is null)await Task.Delay(100);
            }
            That(player!=null,"Missing player");
            var session=(await browser.Send("Target.attachToTarget",new{targetId=player,flatten=true}))["sessionId"].S();
            await using var game=new Page(browser,session,null);
            await browser.Send("Page.bringToFront",session:session);
            await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+
                "&&runOutput?.surfaceCursor&&runOutput.video&&canvas.width===480&&job.frame.inputEnabled&&document.activeElement===canvas",45);
            await game.Eval("(()=>{window.inputEvents=[];for(const k of ['keydown','keyup','blur','focus'])window.addEventListener(k,e=>inputEvents.push([k,e.code,e.target===canvas,document.hasFocus(),job.frame.inputAck,runOutput?.sending,job.frame.connected,runOutput?.inputWarning,runInputEnabled(player,job),job.frame.mode,!!runOutput?.surfaceCursor,e.repeat,runOutput?.keyboard.has(e.code),PressInput.fromEvent(e),runOutput?.awaitObservation,job.frame.inputPending,document.activeElement===canvas,document.hidden]),true);return true})()");
            async Task State(int seq,int score){
                try{
                    await game.Wait("job.frame.inputAck==="+seq+"&&(()=>{const ctx=canvas.getContext('2d'),data=ctx.getImageData(0,0,canvas.width,1).data;let w=0;while(w<canvas.width&&data[w*4]===32&&data[w*4+1]===208)w++;return w==="+(score*8)+"&&ctx.getImageData(0,32,480,35).data.some((x,i)=>i%4===0&&x>170)})()",25);
                }catch(TimeoutException){
                    Console.WriteLine("PANEL timeout "+await game.Eval("(()=>{const ctx=canvas.getContext('2d'),data=ctx.getImageData(0,0,canvas.width,1).data;let w=0;while(w<canvas.width&&data[w*4]===32&&data[w*4+1]===208)w++;return {inputEvents,mode:job.frame.mode,hasFocus:document.hasFocus(),sequence:job.frame.inputSequence,outcome:job.frame.inputOutcome,warning:runOutput.inputWarning,queued:runOutput.inputs.length,sending:runOutput.sending,awaiting:runOutput.awaitObservation,ack:job.frame.inputAck,score:w/8,color:[...ctx.getImageData(24,102,1,1).data],focus:document.activeElement===canvas,ended,layout:runOutput.tapImage?.layout}})()"));
                    throw;
                }
                Console.WriteLine("PANEL Play ack="+seq+" Points="+score+" gauge="+score*8+"px caption visible");
            }
            bool routed=widgets&&!channel;
            await State(0,initial);
            if(binary&&consumer){
                await game.KeyPress("Enter","Enter",13);await State(1,initial+2);
                await game.KeyPress(" ","Space",32);await State(2,(initial+2)*2);
                await game.Capture(Path.Combine(tools.Evidence,"function-provider.png"));
                Console.WriteLine("GAME Play on restart: direct call 5 -> 7, two cells via bonus -> 14");
            }
            else if(projectSlot){
                await game.KeyPress("Enter","Enter",13);await State(1,initial+7);
                await game.Capture(Path.Combine(tools.Evidence,"function-play.png"));
                await game.KeyPress(" ","Space",32);await State(2,(initial+7)*3);
                await game.Capture(Path.Combine(tools.Evidence,"function-triple.png"));
            }
            else if(roomControls&&hostTarget!=null){
                int guestPid=await host.FrameProcess(playerJob);
                await game.KeyPress("a","KeyA",65);await State(1,4);
                await game.Wait("!document.getElementById('transfer-open').hidden");
                await game.PointerClick(UI("transfer-open"));
                await game.Wait("document.activeElement===document.getElementById('transfer-input')");
                async Task Join(string data,string result){
                    await game.PointerClick(UI("transfer-input"));await game.CommitText(data);await game.Enter();
                    await game.Wait("document.getElementById('transfer-input').value===''&&document.getElementById('transfer-message').textContent.includes("+J(result)+")");
                }
                string Modified(string field,string value){
                    var offer=JsonNode.Parse(Convert.FromBase64String(validOffer!.Substring(10)))!;
                    if(field=="until")offer["until"]=1;
                    else offer["endpoint"]![field]=value;
                    return "CF-GAME-1."+Convert.ToBase64String(Encoding.UTF8.GetBytes(offer.ToJsonString()));
                }
                await Join(Modified("host","127.0.0.1"),"서버 주소");
                await Join(Modified("scope","other"),"대상");
                await Join(Modified("room","wrong"),"대상");
                await Join(Modified("pin","other"),"인증서");
                await Join(Modified("until",""),"만료");
                await Join(spentOffer!,"회수");
                await Join(validOffer!,"참가했습니다");
                await game.PointerClick(UI("transfer-close"));await game.Wait("document.activeElement===canvas");
                async Task Other(int seq,int score){
                    await pressHost!(seq,score);
                    await browser.Send("Page.bringToFront",session:session);
                    await game.Wait("!document.hidden&&!canvas.hidden&&runOutput?.surfaceCursor");
                    await game.PointerClick(UI(seq==14?"transfer-title":"guide"));
                    await game.Wait("document.hasFocus()");
                }
                await game.KeyPress("b","KeyB",66);await State(2,duplex?14:9);
                if(invitePeer!=null){
                    // Keep the first Play and its authenticated connection
                    // alive while another independent Play joins and writes.
                    await invitePeer(player!);
                    await browser.Send("Page.bringToFront",session:session);
                    await game.Wait("!document.hidden&&!canvas.hidden&&runOutput?.surfaceCursor");
                    await game.PointerClick(UI("guide"));
                    await State(2,9);
                }
                if(duplex){
                    await Other(13,12);
                    await State(2,14);
                }
                await game.PointerClick(UI("transfer-open"));
                await game.Capture(Path.Combine(tools.Evidence,"room-joined.png"));
                await game.PointerClick(UI("transfer-leave"));
                await game.Wait("!document.getElementById('transfer-resume').hidden");
                if(duplex)await Other(14,12);
                await game.PointerClick(UI("transfer-resume"));
                await game.Wait("!document.getElementById('transfer-leave').hidden");
                await game.PointerClick(UI("transfer-close"));
                await game.Wait("document.activeElement===canvas");
                if(fieldSeat){
                    await game.KeyPress("b","KeyB",66);await State(3,14);
                    if(peerTarget==null){
                        await game.KeyPress("b","KeyB",66);await State(4,19);
                        await game.Capture(Path.Combine(tools.Evidence,"seat-change.png"));
                        // Read status (3), then submit it as an obsolete value.
                        await game.KeyPress("a","KeyA",65);await State(5,3);
                        await game.KeyPress("b","KeyB",66);await State(6,3);
                        Console.WriteLine("FIELDS owner 4 -> 9, resumed 9 -> 14 -> 19, stale 3 refused");
                    }else{
                        await game.Capture(Path.Combine(tools.Evidence,"seat-peer.png"));
                        Console.WriteLine("FIELDS second owner 4 -> 9 -> 14 while first remains at 9");
                    }
                }else{
                    await game.KeyPress("a","KeyA",65);await State(3,3);
                    await game.KeyPress("b","KeyB",66);await State(4,duplex?13:8);
                    await game.KeyPress("b","KeyB",66);await State(5,duplex?23:13);
                }
                if(duplex){
                    await Other(15,22);
                    await State(5,23);
                    // Each function consists of two pack cells. Guest starts
                    // Client locally and Remote on the host. Host sends both.
                    var execution=string.Concat(File.ReadAllLines(proofFile).Select(x=>int.Parse(x)==guestPid?"G":"H"));
                    That(execution=="GGHH"+"GGGG"+"GGHH"+"GGHH"+"GGGG","Wrong peer, duplicate or missing cell "+execution);
                    Console.WriteLine("PEERS guest 4 -> 14, resume 3 -> 13 -> 23; host 2 -> 12, paused 12, resume 22; "+execution);
                }else That(File.ReadAllLines(proofFile).All(x=>int.Parse(x)!=guestPid),"Server body ran on guest");
                await game.Capture(Path.Combine(tools.Evidence,"seat-result.png"));
                That(!(await game.Eval("document.body.innerText.includes('CF-GAME-1.')||JSON.stringify(job.frame).includes('CF-GAME-1.')"))!.GetValue<bool>(),"Transfer leaked to frame");
                Console.WriteLine("ROOM joined separate Play, address, scope, pin, withdrawn and expired refused, disconnected, rotated resume, status=3");
            }
            else if(roomControls){
                await game.KeyPress("Enter","Enter",13);await State(1,1);
                await game.KeyPress(" ","Space",32);await State(2,2);
                await game.KeyPress("a","KeyA",65);await State(3,3);
                await game.KeyPress("Enter","Enter",13);await State(4,0);
                await game.KeyPress("Enter","Enter",13);await State(5,1);
                await game.KeyPress("a","KeyA",65);await State(6,0);
                await game.KeyPress(" ","Space",32);await State(7,2);
                await game.KeyPress("a","KeyA",65);await State(8,3);
                await game.KeyPress("Enter","Enter",13);await State(9,0);
                await game.KeyPress("Enter","Enter",13);await State(10,1);
                async Task<string> CopyInvitation(int seq,bool withdraw){
                    await game.KeyPress(" ","Space",32);await State(seq,2);
                    await game.Wait("!document.getElementById('transfer-open').hidden");
                    await game.PointerClick(UI("transfer-open"));
                    await game.Wait("!document.getElementById('transfer-copy').hidden");
                    await game.PointerClick(UI("transfer-copy"));
                    await game.Wait("document.getElementById('transfer-message').textContent.includes('복사했습니다')");
                    var clip=await game.ReadFixtureClipboard();
                    That(clip.StartsWith("CF-GAME-1."),"Missing game clipboard invitation");
                    if(withdraw){
                        await game.PointerClick(UI("transfer-withdraw"));
                        await game.Wait("document.getElementById('transfer-message').textContent.includes('회수했습니다')");
                    }else await game.Capture(Path.Combine(tools.Evidence,"room-share.png"));
                    await game.PointerClick(UI("transfer-close"));await game.Wait("document.activeElement===canvas");
                    return clip;
                }
                var withdrawn=await CopyInvitation(11,true);
                var live=await CopyInvitation(12,false);
                async Task ReturnToGame(){
                    await browser.Send("Page.bringToFront",session:session);
                    // A hidden Play releases its surface and keyboard focus.
                    // Traverse the normal header instead of injecting focus or
                    // issuing a gameplay tap when switching between players.
                    await game.Wait("!document.hidden&&!canvas.hidden&&runOutput?.surfaceCursor&&job.frame.inputEnabled");
                    await game.PointerClick(UI("guide"));
                    await game.Wait("document.hasFocus()");
                    for(int i=0;i<4&&!(await game.Eval("document.activeElement===canvas"))!.GetValue<bool>();i++)
                        await game.KeyPress("Tab","Tab",9);
                    await game.Wait("document.hasFocus()&&document.activeElement===canvas");
                }
                async Task CallHost(int seq,int score){
                    await ReturnToGame();
                    await game.KeyPress("b","KeyB",66);await State(seq,score);
                    if(seq==15)await game.Capture(Path.Combine(tools.Evidence,"seat-host.png"));
                }
                async Task InvitePeer(string firstPlayer){
                    await ReturnToGame();
                    var spent=await CopyInvitation(13,true);
                    var ticket=await CopyInvitation(14,false);
                    await PanelScenario(true,roomControls:true,hostTarget:player,validOffer:ticket,spentOffer:spent,
                        fieldSeat:true,peerTarget:firstPlayer);
                }
                await PanelScenario(true,roomControls:true,hostTarget:player,validOffer:live,spentOffer:withdrawn,
                    duplex:duplex,pressHost:duplex?CallHost:null,fieldSeat:fieldSeat,invitePeer:fieldSeat?InvitePeer:null);
                await ReturnToGame();
                int hostPid=await host.FrameProcess(playerJob);
                var invoked=File.ReadAllLines(proofFile);
                if(duplex){
                    That(invoked.Length==20&&invoked.Count(x=>int.Parse(x)==hostPid)==6,"Host ran owner work");
                    await game.KeyPress("b","KeyB",66);await State(16,22);
                    await game.KeyPress("Enter","Enter",13);await State(17,0);
                    That(File.ReadAllLines(proofFile).Length==20,"Detached receiver fallback");
                    Console.WriteLine("PEERS host 6 cells, guest 14 cells, paused and disconnected owner refused");
                }else{
                    int callsExpected=fieldSeat?10:6;
                    That(invoked.Length==callsExpected&&invoked.All(x=>int.Parse(x)==hostPid),"Unexpected executor or duplicate call");
                    await game.KeyPress("b","KeyB",66);await State(fieldSeat?15:13,2);
                    await game.KeyPress("Enter","Enter",13);await State(fieldSeat?16:14,0);
                    That(File.ReadAllLines(proofFile).Length==callsExpected,"Host impersonated an owner");
                    if(fieldSeat){
                        That(File.ReadAllLines(fieldProof).Last()==hostPid+" 19 14 987654","Incorrect field, sibling or host");
                        Console.WriteLine("FIELDS host 19, sibling 14 and private field unchanged, 10 cells on host");
                    }else Console.WriteLine("SEAT host only: 3 authenticated calls, 6 cells, guest 4 -> 9, resume 3 -> 8 -> 13, direct host refused");
                }
                Console.WriteLine("ROOM Play open, invite, accept, close, reopen, missing ticket, new invitation, restored seat, close");
            }
            else if(paced)await PlayPaced(game,State);
            else if(editableInput){
                int increment=revisionExpected==1?2:extractFlow?5:eventFlow?4:3;
                await game.KeyPress("Enter","Enter",13);await State(1,increment);
                await game.Wait("runOutput.tapImage");
                var r=await game.Eval("(()=>{let r=canvas.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2-24*Math.min(r.width/480,r.height/300)}})()");
                double x=r!["x"].D(),y=r["y"].D();
                await game.MouseContact(x,y,true,"left",0);await game.MouseContact(x,y,false,"left",0);
                await State(2,increment*2);
                await game.KeyPress(" ","Space",32);await State(3,0);
                Console.WriteLine($"LITERAL Home Play r{revisionExpected} keyboard, click, reset: 0 -> {increment} -> {increment*2} -> 0");
            }else if(repeat){
                await game.KeyPress("Enter","Enter",13);await State(1,5);
                await game.KeyPress(" ","Space",32);await State(2,5);
                await game.KeyPress("Enter","Enter",13);await State(3,11);
                await game.KeyPress("Enter","Enter",13);await State(4,29);
                Console.WriteLine("REPEAT Play true, toggle, false twice 2 -> 5 -> 5 -> 11 -> 29");
            }else if(nested){
                await game.KeyPress("Enter","Enter",13);await State(1,8);
                await game.KeyPress(" ","Space",32);await State(2,8);
                await game.KeyPress("Enter","Enter",13);await State(3,14);
                await game.KeyPress("Enter","Enter",13);await State(4,26);
                Console.WriteLine("NEST Play true, toggle, false twice 2 -> 8 -> 8 -> 14 -> 26");
            }else if(pinMaps){
                await game.KeyPress("Enter","Enter",13);await State(1,9);
                await game.KeyPress(" ","Space",32);await State(2,9);
                await game.KeyPress("Enter","Enter",13);await State(3,16);
                await game.KeyPress("Enter","Enter",13);await State(4,30);
                Console.WriteLine("PINS Play true, toggle, false twice 2 -> 9 -> 9 -> 16 -> 30");
            }else if(branchJoin){
                await game.KeyPress("Enter","Enter",13);await State(1,5);
                await game.KeyPress(" ","Space",32);await State(2,5);
                await game.KeyPress("Enter","Enter",13);await State(3,9);
                await game.KeyPress("Enter","Enter",13);await State(4,17);
                Console.WriteLine("BRANCH Play true, toggle, false twice 2 -> 5 -> 5 -> 9 -> 17");
            }else if(compose){
                await game.KeyPress("Enter","Enter",13);await State(1,2);
                await game.KeyPress(" ","Space",32);await State(2,2);
                await game.KeyPress("Enter","Enter",13);await State(3,joinCalls?6:rewire?8:7);
                await game.KeyPress("Enter","Enter",13);await State(4,joinCalls?18:12);
                Console.WriteLine(joinCalls?"JOIN Play 2 -> 2 -> 2 -> 6 -> 18":rewire?"REWIRE Play Board 2 -> More 8 -> Board 12":"COMPOSE Play disabled, toggle, two calls 2 -> 7 -> 12");
            }else if(lifetime&&revisionExpected==23){
                await game.KeyPress("a","KeyA",65);await State(1,4);
                await game.KeyPress("Enter","Enter",13);await State(2,5);
                await game.KeyPress("a","KeyA",65);await State(3,5);
                Console.WriteLine("LIFE removed Play Board A=4, More ignores A=5");
            }else if(buttons)await PlayButtons(game,State);
            else if(fork)await PlayFork(game,State);
            else if(gates)await PlayGuards(game,State,outputs);
            else if(screensOnly){
                await game.KeyPress("Enter","Enter",13);await State(1,5);
                await game.KeyPress("Enter","Enter",13);await State(2,packLinks?10:7);
                await game.KeyPress(" ","Space",32);await State(3,packLinks?15:12);
                await game.KeyPress("Enter","Enter",13);await State(4,packLinks?10:7);
                await game.KeyPress(" ","Space",32);await State(5,packLinks?54:42);
                Console.WriteLine(packLinks?"PACK Play 2,5,10,15,10,54":"SCREENS Play first -> second -> first -> second -> first, gauges 2,5,7,12,7,42");
            }else if(instancesOnly){
                string pixels="(()=>{const c=canvas.getContext('2d');return [100,200].map(y=>Array.from(c.getImageData(16,y,448,54).data).reduce((n,b)=>n+b,0)).join(',')})()";
                string before=(await game.Eval(pixels)).S();
                await game.KeyPress("Enter","Enter",13);await State(1,2);await game.Wait(pixels+"!=="+J(before));
                string middle=(await game.Eval(pixels)).S();
                await game.KeyPress(" ","Space",32);await State(2,2);await game.Wait(pixels+"!=="+J(middle));
                string after=(await game.Eval(pixels)).S();
                That(before.Split(',')[1]==middle.Split(',')[1]&&middle.Split(',')[0]==after.Split(',')[0],"Sibling changed");
                Console.WriteLine("INSTANCE independent Play Enter and Space, label pixels "+before+" -> "+middle+" -> "+after);
            }else if(reuseStore!=null){
                await game.KeyPress("a","KeyA",65);await State(1,16);
                await game.KeyPress("Enter","Enter",13);await State(2,17);
                await game.KeyPress(" ","Space",32);await State(3,16);
                Console.WriteLine("ROUTES sibling restart shared Points, Dec/Boost/Triple 17 -> 16 -> 17 -> 16");
            }else{
            int gain=channel&&!onboarding&&revisionExpected==2?3:2;
            await game.KeyPress("Enter","Enter",13);await State(1,routed?9:initial+gain);
            await game.KeyPress(" ","Space",32);await State(2,routed?9:(initial+gain)*3);
            await game.Wait("runOutput.tapImage");
            var rect=await game.Eval("(()=>{let r=canvas.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2-24*Math.min(r.width/480,r.height/300)}})()");
            double x=rect!["x"].D(),y=rect["y"].D();
            await game.MouseContact(x,y,true,"left",0);await game.MouseContact(x,y,false,"left",0);await State(3,routed?3:(initial+gain)*3+gain);
            if(onboarding&&revisionExpected==2){
                string mask="Array.from(canvas.getContext('2d').getImageData(16,64,448,36).data).reduce((a,b)=>a+b,0)";
                var initialMask=await game.Eval(mask);
                await game.KeyPress("a","KeyA",65);await State(4,14);
                await game.Wait(mask+"!=="+initialMask);
            }
            if(widgets&&!channel){
                string pixels="(()=>{const c=canvas.getContext('2d');return [64,158].map(y=>Array.from(c.getImageData(16,y,448,36).data).reduce((n,b)=>n+b,0)).join(',')})()";
                string before=(await game.Eval(pixels)).S();
                await game.KeyPress("a","KeyA",65);await State(4,3);
                await game.Wait(pixels+"!=="+J(before));
                string middle=(await game.Eval(pixels)).S();
                await game.KeyPress("b","KeyB",66);await State(5,3);
                await game.Wait(pixels+"!=="+J(middle));
                string after=(await game.Eval(pixels)).S();
                That(before.Split(',')[1]==middle.Split(',')[1]&&middle.Split(',')[0]==after.Split(',')[0],"Crossed state labels");
                Console.WriteLine("WIDGET KeyA + KeyB separate bool and string pixels "+before+" -> "+middle+" -> "+after);
            }
            }
            That((await p.Eval("!runOutput"))!.GetValue<bool>()&&Frames(reuseStore??store).Count==revisionExpected,"Editor state leaked into Play");
            int pid=await host.FrameProcess(playerJob);
            int Parent(int child)=>int.Parse(File.ReadAllText("/proc/"+child+"/stat").Split(") ").Last().Split(' ')[1],System.Globalization.CultureInfo.InvariantCulture);
            int runner=OperatingSystem.IsLinux()?Parent(pid):0;
            using var traceStop=new CancellationTokenSource();
            var closing=System.Diagnostics.Stopwatch.StartNew();
            async Task ObserveExit(int id,string kind)
            {
                if(OperatingSystem.IsLinux()){
                    while(Directory.Exists("/proc/"+id)&&!traceStop.IsCancellationRequested)await Task.Delay(25);
                    Console.WriteLine($"PANEL {kind} gone={!Directory.Exists("/proc/"+id)} {closing.ElapsedMilliseconds}ms");
                }
            }
            var gameExit=ObserveExit(pid,"runtime");var hostExit=ObserveExit(runner,"runner");
            await browser.Send("Target.closeTarget",new{targetId=player});
            Console.WriteLine($"PANEL close target returned {closing.ElapsedMilliseconds}ms");
            string observed=model+".jobs.find(j=>j.id==="+J(playerJob)+")?.state";
            try{await p.Wait(observed+"==='completed'",40);}
            catch(TimeoutException){
                Console.WriteLine(host.LastPlayEnd());
                var lastState=(await p.Eval(observed))?.ToString();
                bool exists=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray().Any(t=>t!["targetId"].S()==player);
                throw new TimeoutException($"Player close after {closing.ElapsedMilliseconds}ms, target present={exists}, Home state={lastState}");
            }
            Console.WriteLine($"PANEL player window closed, Home completed after {closing.ElapsedMilliseconds}ms");
            traceStop.Cancel();await Task.WhenAll(gameExit,hostExit);
            Console.WriteLine(host.LastPlayEnd());
            Console.WriteLine("PANEL polling "+await p.Eval("JSON.stringify([document.visibilityState,performance.getEntriesByType('resource').slice(-40).filter(r=>r.name.includes('/home/')).map(r=>[new URL(r.name).pathname,Math.round(r.startTime-performance.now()),Math.round(r.duration)])])"));
        }
        if(onboarding)await RegisterAndRestart(config,host=>Owner(host),store);
        string savedMetric="";
        string Shelf(string key)=>"document.querySelector('[data-shelf="+key+"]')";
        string artifact="";
        await using(var host=await StartHome(config,environment:env))
        await using(var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env)))
        {
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await using var p=await Owner(host);
            if(channel)
            {
                await using var peer=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
                await peer.Initialize();await peer.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
                if(onboarding)await Onboard(host,p,client,peer,store,Job,Play,()=>revisionExpected=2);
                else await HelperTurn(host,p,client,peer,store,Job,Play,()=>revisionExpected=2);
                Same(source,original);return;
            }
            await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
            await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active");
            async Task<string> Scope()=>(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            string scopeId=await Scope();
            That(!(await client.Names()).Contains(OpenDocumentTool),"Read-only grant offered navigation");
            await client.Tool(OpenDocumentTool,new{scopeId,projectId=project,objectId=entry},true);
            string stage=widgets?"workspace_stage_widget":"workspace_stage_panel";
            That(!(await client.Names()).Contains("workspace_stage_view_layout")&&!(await client.Names()).Contains("workspace_stage_view_target")&&!(await client.Names()).Contains("workspace_stage_view")&&!(await client.Names()).Contains("workspace_stage_function")&&!(await client.Names()).Contains("workspace_stage_membership")&&!(await client.Names()).Contains("workspace_stage_button")&&!(await client.Names()).Contains("workspace_stage_screen")&&!(await client.Names()).Contains("workspace_stage_state")&&!(await client.Names()).Contains(stage)&&!(await client.Names()).Contains(bind)&&(await client.Tool("workspace_list",new{scopeId,projectId=project}))["blankPanel"]==null,"Read-only grant exposed creation");
            if(projectSlot)That((await client.Tool("workspace_list",new{scopeId,projectId=project}))["methodAuthoring"]==null&&
                !(await client.Names()).Contains("workspace_stage_method"),"Reader offered method creation");
            if(firstTool)That((await client.Tool("workspace_list",new{scopeId,projectId=project}))["declareFunction"]==null,"Reader offered declaration");
            if(firstSchema)That((await client.Tool("workspace_list",new{scopeId,projectId=project}))["schemaCreation"]==null&&
                !(await client.Names()).Overlaps(["workspace_stage_object","workspace_stage_field"]),"Creation offered to reader");
            if(firstSchema)await client.Tool("workspace_stage_field",new{scopeId,projectId=project,schema=ns+"Metric",revision=0,
                field=new{name="Rank",type="int",value=0}},error:true);
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
            await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
            await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active&&"+model+".mcpState.shareStatus");
            scopeId=await Scope();
            var catalog=await client.Tool("workspace_list",new{scopeId,projectId=project});
            privateScope=scopeId;
            var spec=catalog["blankPanel"]??throw new IOException("No empty panel "+catalog.ToJsonString()[..Math.Min(512,catalog.ToJsonString().Length)]);
            That(spec["entry"].S()==entry&&spec["buttons"].I()==2&&spec["imports"]!["Present"].S().Contains("PresentInteractive")&&
                catalog["gameFunction"]==null,"Framework did not start blank");
            string anchor=spec["entry"].S();
            var prior=await client.Tool("workspace_read",new{scopeId,projectId=project,id=anchor,field});
            That(prior["value"].S().Trim()=="return 0;","Prewired state");
            Task<JsonNode> Stage(bool error=true,string name="Boost",string other="Triple",string type="int",string expr="n * 3",
                int revision=0,string projectId=project,string key="Space",string? bind=null,string secondId="Right")=>
                client.Tool(stage,new{scopeId,projectId,revision,entry=bind??anchor,screen="Board",state="Points",type,initial=2,
                    buttons=new[]{new{id="Left",key="Enter",label=projectSlot?"점수 받기":"두 점 더하기",function=name,input="amount",expression=firstTool?"amount + 1":"amount + 2"},
                    new{id=secondId,key,label="세 배",function=other,input="n",expression=expr}}},error);
            await Stage(name:"Start");await Stage(other:"Boost");await Stage(secondId:"Left");await Stage(type:"bool");
            await Stage(key:"Enter");await Stage(key:"Unknown");await Stage(expr:"amount+1");await Stage(expr:"n == 0");
            await Stage(expr:"System.Environment.TickCount");await Stage(projectId:"other");await Stage(revision:1);await Stage(bind:"Other::Entry");
            string text=Page.State(entry,field);
            await p.Eval(Inside(Page.OpenAction(entry)));await p.Wait(Inside("windows.has("+J(entry)+")"));
            async Task Review(string taskId,bool native=true){
                await p.Wait("!"+model+".mcpSending");await p.Click(UI("mcp-refresh"));
                await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(taskId)+")");
                await p.Fill(UI("mcp-proposals"),taskId);
                await OpenFreshReview(p,"mcp-review-open",taskId,model+(native?".workerReview.native":".workerReview.mcp"));
            }
            if(roomControls){
                async Task AdoptRoom(JsonNode proposed,int r,bool native=true){
                    var key=proposed["task"].S();
                    await Review(key,native);
                    That(Frames(store).Count==r-1,"Unexpected room change before owner approval");
                    await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision==="+r);
                    revisionExpected=r;
                    Console.WriteLine("ROOM approved r"+r);
                }
                await AdoptRoom(await client.Tool(stage,new{scopeId,projectId=project,revision=0,entry,screen="Board",state="Status",type="int",initial=0,
                    buttons=new[]{new{id="Left",key="Enter",label="방 열기 닫기",function="Switchroom",input="n",expression="n + 0"},
                    new{id="Right",key="Space",label="초대",function="Offer",input="n",expression="n + 0"}}}),1);
                async Task<JsonNode> GetRoom()=> (await client.Tool("workspace_list",new{scopeId,projectId=project}))["widget"]!;
                var widgetRoom=await GetRoom();
                await AdoptRoom(await client.Tool(bind,new{scopeId,projectId=project,revision=1,root,id="Guest",label="참가",key="KeyA",
                    y=widgetRoom["add"]!["freeY"]![0].I(),source=root,type="int",function="Join",input="n",expression="n + 0"}),2);
                widgetRoom=await GetRoom();
                var choices=widgetRoom["functions"]!.AsArray();
                Console.WriteLine("ROOM visible "+string.Join(",",choices.Select(x=>x!["id"].S())));
                object RouteRoom(string button,string action,string version="0.1.0"){
                    string id=(fieldSeat&&action!="Accept"?"Test.Unit::":"Confectory.RoomControls::")+action;
                    var f=choices.Single(row=>row!["id"].S()==id)!;
                    var b=widgetRoom["controls"]!.AsArray().Single(row=>row!["id"].S()==root+"__"+button)!;
                    That(f["targets"]![target].S()=="common"&&f["packVersion"].S()=="0.1.0","Wrong pack ABI");
                    var args=f["inputs"]!.AsArray().Select(x=>new{name=x!["name"].S(),literal=x!["name"].S()=="room"?"Club":peerTarget==null?"Guest":"Peer"}).ToArray();
                    return new{id=b["id"].S(),field="Action",version=b["version"].I(),value=new Dictionary<string,object>{
                        {"$ref",id},{"signature",f["signature"].S()},{"packVersion",version},{"arguments",args},{"result",root}}};
                }
                Task<JsonNode> Routes(string version,bool error)=>client.Tool("workspace_stage",new{scopeId,projectId=project,revision=2,
                    changes=new[]{RouteRoom("Left","Toggle"),RouteRoom("Right","Offer",version),RouteRoom("Guest","Accept")}},error);
                await Routes("2",true);
                await AdoptRoom(await Routes("0.1.0",false),3);
                That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==3,"Room bindings split");
                widgetRoom=await GetRoom();
                await AdoptRoom(await client.Tool(bind,new{scopeId,projectId=project,revision=3,root,id="Compute",label="합산",key="KeyB",
                    y=widgetRoom["add"]!["freeY"]![0].I(),source=root,type="int",function="Calculate",input="n",expression="n + 0"}),4);
                widgetRoom=await GetRoom();
                That(widgetRoom["compose"]!["linear"]!["serverCalls"]!.GetValue<bool>(),"Missing seat policy");
                const string add="Confectory.IntegerOffset::Apply",name="Combine";
                var offset=widgetRoom["functions"]!.AsArray().Single(x=>x!["id"].S()==add)!;
                JsonNode Add(int i,object from)=>Parse(J(new{cell="step_"+i,id=add,signature=offset["signature"].S(),packVersion="1",
                    arguments=new{amount=from,step=new{constant=i+1}}}));
                var pins=new JsonArray(Add(1,new{input="amount"}),Add(2,new{node="step_1"}));
                pins[0]!["parameters"]=Parse(J(new[]{new{name="amount",type="int"}}));
                Task<JsonNode> DeclareSeat(bool fail)=>client.Tool("workspace_stage_function",new{scopeId,projectId=project,
                    site=root,revision=4,name,type="int",calls=pins},fail);
                string destination=duplex?"client":"server";
                if(duplex)That(widgetRoom["compose"]!["linear"]!["ownerCalls"]!.GetValue<bool>(),"Missing owner policy");
                pins[0]!["executionTarget"]=destination;await DeclareSeat(true);
                pins[0]!["async"]=true;
                foreach(string wrong in new[]{"multicast","other"}){
                    pins[0]!["executionTarget"]=wrong;await DeclareSeat(true);
                }
                pins[0]!["executionTarget"]=destination;
                if(hostTarget==null){pins[0]!.AsObject().Remove("executionTarget");pins[0]!.AsObject().Remove("async");}
                await AdoptRoom(await DeclareSeat(false),5);
                string fn=ns+name;
                if(hostTarget==null){
                    await ReviewPanel(p,false);
                    string item=LayoutElement("#linear-target"),body=Page.State(fn+"_Body","$graph");
                    await p.Eval(ChainInside(Page.OpenAction(fn+"_Body")));
                    for(int r=6;r<=8;r++){
                        await p.Wait(ChainInside("callFinder.body("+J(fn+"_Body")+")?.revision")+"==="+model+".info.revision");
                        var edit=ChainInside(body+"?.row.blueprintUI?.containers.get('node:step_1')?.box.querySelector('[data-execution-step]')");
                        await p.Wait(edit);await p.Click(edit);await p.Wait(item);
                        That((await p.Eval(item+".value")).S()==(r==7?destination:"local"),"Location lost");
                        if(r==6){
                            await p.Fill(item,destination);
                            await p.Wait(LayoutElement("#linear-async")+".checked");
                            await p.Capture(Path.Combine(tools.Evidence,"seat-setting.png"));
                        }
                        await FlowPointer(p,LayoutElement(r==6?"#chain-save":"#chain-undo"),"seat settings");
                        await p.Wait(model+".info.revision==="+r+"&&!"+LayoutElement("#chain-editor"));
                        var receipt=Frames(store).Last().Commit;
                        That(receipt["Changes"]!.AsArray().Count==2&&receipt["WorkerOrigin"]==null,"Not an owner location pair");
                        revisionExpected=r;
                    }
                    await ReviewPanel(p,true);
                }
                widgetRoom=await GetRoom();
                var linked=widgetRoom["outputFunctions"]!.AsArray().Single(x=>x!["id"].S()==fn)!;
                That(linked["calls"]![0]!["executionTarget"].S()==destination,"Execution target lost");
                if(duplex){
                    var remote=linked["calls"]!.DeepClone();
                    remote[0]!["executionTarget"]="remote";
                    async Task<JsonNode> AddFlow(string functionName,JsonNode sequence){
                        await AdoptRoom(await client.Tool("workspace_stage_function",new{scopeId,projectId=project,
                            site=root,revision=revisionExpected,name=functionName,type="int",calls=sequence}),revisionExpected+1);
                        widgetRoom=await GetRoom();
                        return widgetRoom["outputFunctions"]!.AsArray().Single(x=>x!["id"].S()==ns+functionName)!;
                    }
                    var across=await AddFlow("Across",remote);
                    JsonNode Call(int i,JsonNode f,object from)=>Parse(J(new{cell="step_"+i,id=f["id"].S(),
                        signature=f["signature"].S(),frameContract=f["frame"]!["contract"].S(),arguments=new{amount=from}}));
                    var pair=new JsonArray(Call(1,linked,new{input="amount"}),Call(2,across,new{node="step_1"}));
                    pair[0]!["parameters"]=pins[0]!["parameters"]!.DeepClone();
                    pair[0]!["async"]=true;
                    linked=await AddFlow("Travel",pair);
                    fn=linked["id"].S();
                    Console.WriteLine("PEERS Client then Remote connected in ordinary public frame");
                }
                var button=widgetRoom["controls"]!.AsArray().Single(x=>x!["id"].S()==root+"__Compute")!;
                var invoke=new JsonObject{["$ref"]=fn,["signature"]=linked["signature"].S(),["result"]=root,
                    ["arguments"]=Parse(J(new[]{new{name="amount",source=root}})),["frameContract"]="stale"};
                Task<JsonNode> ConnectSeat(bool fail)=>client.Tool("workspace_stage",new{scopeId,projectId=project,revision=revisionExpected,
                    changes=new[]{new{id=button["id"].S(),field="Action",version=button["version"].I(),value=invoke}}},fail);
                await ConnectSeat(true);
                invoke["frameContract"]=linked["frame"]!["contract"].S();
                await AdoptRoom(await ConnectSeat(false),revisionExpected+1);
                Console.WriteLine("SEAT approved route, unsupported locations and stale contracts rejected");
                await p.Wait("!"+UI("run")+".disabled");
                await Play(host,p,0);
                Same(source,original);pass("Blank project, local MCP and owner approval, real room actions on Widget inputs and isolated Play");
                return;
            }
            Task<JsonNode> Declare(string other="Reset")=>editableInput?
                StageInputs(client,scopeId,anchor,other):Stage(false,other:other,revision:revisionExpected-1);
            if(editableInput)await CheckInputs(client,scopeId,anchor,spec);
            var cancel=(await (editableInput?Declare():Stage(false)))["task"].S();
            await Review(cancel);await p.Click(UI("worker-reject"));await p.Wait(model+".mcpState.proposals.some(x=>x.rejected)");
            That(Frames(store).Count==0,"Cancellation changed empty project");
            if(viewReuse){
                string f=ns+"Measure",oneId=ns+"First",twoId=ns+"Second";
                async Task ConfirmViewTask(string key,int revision){
                    await Review(key);
                    That(Frames(store).Count==revision-1,"Unexpected early write");
                    await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision==="+revision);
                    Console.WriteLine("VIEW confirmed r"+revision);
                }
                var record=await client.Tool("workspace_stage_object",new{scopeId,projectId=project,revision=0,schema="Record",name="First",
                    fieldTypes=new{Count="int",Enabled="bool"},values=new{Count=2,Enabled=false}});
                await ConfirmViewTask(record["task"].S(),1);
                var meter=await client.Tool("workspace_stage_object",new{scopeId,projectId=project,revision=1,schema="Meter",name="Second",
                    fieldTypes=new{Units="int",Total="int",Spare="int",Enabled="bool"},values=new{Units=4,Total=0,Spare=0,Enabled=false}});
                await ConfirmViewTask(meter["task"].S(),2);
                var newFunction=await client.Tool("workspace_stage_function",new{scopeId,projectId=project,revision=2,site=anchor,
                    name="Measure",parameters=new[]{new{name="n",type="int"},new{name="delta",type="int"}},type="int",expression="n + delta",
                    outputs=new[]{new{name="bonus",type="int",expression="n * 2 - delta"},new{name="active",type="bool",expression="n > delta"}}});
                var measureTask=newFunction["task"].S();
                await ConfirmViewTask(measureTask,3);revisionExpected=3;
                await p.Fill(Inside(text+".input"),"return 987654;");
                async Task<string[]> ViewDlls(HomeHost ownerHost,Page ownerPage){
                    await ownerPage.Click(UI("build"));
                    string outputRoot=await ownerHost.Artifact(await Job(ownerHost,ownerPage,"build"));
                    string dir=Path.GetDirectoryName(Directory.GetFiles(outputRoot,"Confectory.App.dll",SearchOption.AllDirectories).Single())!;
                    var dlls=Directory.GetFiles(dir,"*.dll").Select(path=>Path.GetFileName(path)+"="+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))).Order(StringComparer.Ordinal).ToArray();
                    That(dlls.Length>0,"No game DLLs to check");
                    Console.WriteLine("LAYOUT r"+revisionExpected+" compiled "+ownerHost.ViewBuildTiming().Last()["compiled"].I()+" DLLs "+J(dlls));
                    return dlls;
                }
                var gameCode=await ViewDlls(host,p);
                Task<JsonNode> Act(object action,bool fail=false)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action},fail);
                async Task<string> FindObject(string name)=>(await client.Tool("workspace_list",new{scopeId,projectId=project,objectName=name}))["matches"]!.AsArray().Single()!["id"].S();
                var firstObject=await FindObject("First");var secondObject=await FindObject("Second");
                That(firstObject==oneId&&secondObject==twoId,"Wrong direct objects");
                Task<JsonNode> FindViews(string example,string query)=>client.Tool("workspace_changes",new{scopeId,projectId=project,example,query,target});
                var offers=await FindViews(firstObject,"panel meaSURE bonus");
                var selectedOffer=offers["matches"]!.AsArray().Single()!;
                That(selectedOffer["registration"]!["task"].S()==measureTask&&selectedOffer["function"].S()==f&&
                    !offers.ToJsonString().Contains("987654")&&(await FindViews(firstObject,"unrelated"))["matches"]!.AsArray().Count==0,
                    "Owner-confirmed function discovery or draft isolation failed");
                await client.Tool("workspace_changes",new{scopeId,projectId=project,example=firstObject,startAt=-1},true);
                That((await client.Tool("workspace_changes",new{scopeId,projectId=project,example=secondObject,target="unknown"}))["matches"]!.AsArray().Count==0,
                    "Target filter ignored");
                var tool=(await Act(selectedOffer["registration"]!.DeepClone()))["actionId"].S();
                Task<JsonNode> CurrentView()=>client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool});
                Task<JsonNode> PreviewView(object preview)=>client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,preview});
                async Task<JsonNode> FieldsFor(string example)=>(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,example}))["bindings"]!;
                var fields=await FieldsFor(oneId);
                var controls=fields["inputs"]!.AsArray().Select(pin=>pin!["editor"]!.DeepClone()).ToArray();
                controls.Single(c=>c["name"].S()=="n")["field"]="Count";
                var declaration=new{operation="registerView",actionId=tool,example=oneId,schema=fields["schema"].S(),title="계산",layout="base-ui-stack",
                    button="계산",output="Count",resultSource="bonus",controls,readouts=new[]{new{source="active",label="사용 여부"}}};
                That(fields["layouts"]!.AsArray().Select(v=>v.S()).SequenceEqual(new[]{"element-view-card","element-view-table","base-ui-grid","base-ui-stack"}),"Layout discovery differs");
                await Act(declaration with{layout="html"},true);
                var origin=(await Act(declaration))["viewId"].S();
                var reverse=(await FindViews(secondObject,"계산"))["matches"]!.AsArray().Single()!;
                var template=reverse["templates"]!.AsArray().Single()!["viewId"].S();
                That(reverse["actionId"].S()==tool&&template==origin&&reverse["next"].S()=="adaptView"&&
                    reverse["views"]!.AsArray().Count==0&&reverse["registration"]==null&&!reverse.ToJsonString().Contains(oneId),"Cross-schema search");
                var destination=(await FieldsFor(secondObject))["schema"].S();
                object Adapt(string fieldName="Units",string other="$result",string? schema=null)=>new{operation="adaptView",actionId=tool,viewId=template,
                    example=secondObject,schema=schema??destination,links=new[]{new{port="n",field=fieldName},new{port=other,field="Total"}}};
                foreach(var bad in new[]{Adapt("Enabled"),Adapt(other:"n"),Adapt(other:"delta"),Adapt(schema:fields["schema"].S())}){
                    That(!(await PreviewView(bad))["valid"]!.GetValue<bool>(),"Invalid projection");await Act(bad,true);
                }
                var check=await PreviewView(Adapt());
                That(check["valid"]!.GetValue<bool>()&&check["impact"]!["effect"].S()=="add_session_view"&&(await CurrentView())["views"]!.AsArray().Count==1,"Preview wrote a view");
                await using(var outsider=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env))){
                    await outsider.Initialize();await outsider.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
                    var privateSearch=await outsider.Tool("workspace_changes",new{scopeId,projectId=project,example=secondObject});
                    That(privateSearch["matches"]!.AsArray().Count==0&&!privateSearch.ToJsonString().Contains(origin),"Other client saw a private View");
                    await outsider.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool},true);
                    await outsider.Tool("workspace_stage",new{scopeId,projectId=project,action=Adapt()},true);
                    await outsider.Tool("workspace_stage",new{scopeId,projectId=project,action=new{operation="removeView",actionId=tool,viewId=origin}},true);
                }
                var omitted=new{operation="adaptView",actionId=tool,viewId=origin,example=twoId,schema=destination,links=new[]{new{port="n",field="Units"}}};
                await Act(omitted,true);
                var copyId=(await Act(Adapt()))["viewId"].S();
                object Retire(string handle)=>new{operation="removeView",actionId=tool,viewId=handle};
                var bound=(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,example=twoId,viewId=copyId}))["action"]!.AsObject();
                bound["inputs"]!["delta"]=1;
                var waiting=(await Act(bound))["requestId"].S();
                var swap=new{operation="rebindView",actionId=tool,viewId=copyId,links=new[]{new{port="$result",field="Spare"}}};
                var freshId=(await Act(swap))["viewId"].S();await Act(swap,true);await Act(Retire(copyId),true);
                await Act(bound,true);
                var retiredCall=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,requestId=waiting});
                That(retiredCall["status"].S()=="stale"&&retiredCall["value"]==null&&(await p.Eval(model+".jobs.length")).I()==1,
                    "Pending object call survived rebind");
                Console.WriteLine("VIEW queued call invalidated on rebind without starting a job");
                That((await CurrentView())["views"]!.AsArray().Count==2,"Lost original view");
                var usable=await FindViews(secondObject,"Measure");
                var exact=usable["matches"]!.AsArray().Single()!;
                That(exact["next"].S()=="reuse"&&exact["views"]!.AsArray().Single()!["viewId"].S()==freshId&&
                    !usable.ToJsonString().Contains(copyId)&&Frames(store).Count==3,"Search returned stale View or wrote project");
                Console.WriteLine("DISCOVER object name / own approved registration / compatible template / rebind / live View. Peer isolated, no drafts. UTF8 bytes "+
                    System.Text.Encoding.UTF8.GetByteCount(offers.ToJsonString())+" "+System.Text.Encoding.UTF8.GetByteCount(usable.ToJsonString()));
                Console.WriteLine("VIEW adapted explicit pins, replaced output, rejected wrong schema/type/ports, peer and stale handle");
                if((await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                string Query(string sel)=>"document.querySelector("+J(sel)+")";
                async Task PopupPointer(string selector){
                    var pos=(await p.Eval("(()=>{const frame=document.querySelector('iframe[data-project=shared]'),el="+Inside(Query(selector))+
                        ";el.scrollIntoView({block:'nearest'});const a=frame.getBoundingClientRect(),b=el.getBoundingClientRect();return {x:a.x+frame.clientLeft+b.x+b.width/2,y:a.y+frame.clientTop+b.y+b.height/2}})()"))!;
                    Console.WriteLine("VIEW pointer "+pos.ToJsonString()+" "+(await p.Eval("document.elementFromPoint("+pos["x"]!.ToJsonString()+","+pos["y"]!.ToJsonString()+")?.tagName")).S());
                    await p.PointerClickAt(pos["x"].D(),pos["y"].D());
                }
                async Task ViewMenuPointer(Page page,string id){
                    // Opening a floating panel scrolls its header into view. Let the
                    // frame process the deferred scroll before hitting the real menu.
                    if((await page.Eval(UI("logs")+".hidden"))!.GetValue<bool>())await page.Click(UI("logs-toggle"));
                    await page.Viewport(780,493);
                    await page.Eval(Inside("focusPanel(windows.get("+J(id)+"),true)"));
                    var menu="windows.get("+J(id)+").menu";
                    await page.Eval(Inside(menu+".scrollIntoView({block:'nearest',inline:'nearest'});new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(true))))"));
                    await page.Capture(Path.Combine(tools.Evidence,"menu-"+(id==oneId?"one":"two")+".png"));
                    Console.WriteLine("VIEW menu hit "+(await page.Eval(Inside("(()=>{const el="+menu+",b=el.getBoundingClientRect();return [b.x,b.y,b.width,b.height,innerWidth,innerHeight,document.elementFromPoint(b.x+b.width/2,b.y+b.height/2)?.outerHTML.slice(0,155),$('workspace-surface').getBoundingClientRect()]})()")))?.ToJsonString());
                    await page.Wait(Inside("(()=>{const el="+menu+",b=el.getBoundingClientRect();return b.width>0&&el.contains(document.elementFromPoint(b.x+b.width/2,b.y+b.height/2))})()"));
                    var pos=(await page.Eval("(()=>{const frame=document.querySelector('iframe[data-project=shared]'),a=frame.getBoundingClientRect(),b="+Inside(menu)+".getBoundingClientRect();return {x:a.x+frame.clientLeft+b.x+b.width/2,y:a.y+frame.clientTop+b.y+b.height/2}})()"))!;
                    That((await page.Eval("document.elementFromPoint("+pos["x"]!.ToJsonString()+","+pos["y"]!.ToJsonString()+")===document.querySelector('iframe[data-project=shared]')"))!.GetValue<bool>(),"Menu obscured outside the project");
                    await page.PointerClickAt(pos["x"].D(),pos["y"].D());
                }
                async Task Menu(string id,string handle){
                    await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));
                    await ViewMenuPointer(p,id);
                    await p.Wait(Inside(Query("[data-private-views]")+"!=null"));
                    await PopupPointer("[data-private-views]");
                    try{await p.Wait(Inside(Query("[data-private-open='"+handle+"']")+"!=null"));}
                    catch{
                        Console.WriteLine("VIEW menu "+(await p.Eval(Inside("JSON.stringify([$ ('window-popup').hidden,$('window-popup').innerText,homeActive,connected])"))).S());
                        await p.Capture(Path.Combine(tools.Evidence,"private-views.png"));throw;
                    }
                    That((await p.Eval(Inside("document.querySelectorAll('[data-private-open]').length"))).I()==1,"Incompatible view offered");
                }
                async Task RunIn(string id,string handle,int value){
                    await Menu(id,handle);
                    if(id==twoId)await p.Capture(Path.Combine(tools.Evidence,"private-views.png"));
                    await PopupPointer("[data-private-open='"+handle+"']");
                    var obj=Query("[data-helper-object='"+id+"']");
                    await p.Wait(Inside(obj+"!=null"));
                    await CheckBoundView(p,Inside,obj,id,"base-ui-stack");
                    await p.Fill(Inside(obj+".querySelector('[data-helper-input=delta]')"),"-5");
                    if(id==twoId)await p.Capture(Path.Combine(tools.Evidence,"private-stack.png"));
                    await p.Click(Inside(obj+".querySelector('[data-helper-run]')"));await Job(host,p,"context");
                    await p.Wait(Inside(obj+".textContent.includes('bonus · 반환값 "+value+"')"));
                    await p.Wait(Inside(obj+".textContent.includes('사용 여부 [active] true')"));
                    await p.Click(Inside(obj+".querySelector('[data-helper-apply]')"));
                    Console.WriteLine("VIEW "+id+" bonus "+value);
                }
                // Promote a display port without resubmitting the rest of the
                // template. Invalid members must not consume any handle.
                string Picker(string sel)=>Inside(Query("#window-popup "+sel));
                JsonNode? DeltaField(JsonNode v)=>v["controls"]!.AsArray().Single(c=>c!["name"].S()=="delta")!["field"];
                var viewPair=new{operation="rebindView",actionId=tool,viewId=origin,links=new[]{new{port="delta",field="Count"}},
                    also=new[]{new{actionId=tool,viewId=freshId,links=new[]{new{port="delta",field="Total"}}}}};
                That((await PreviewView(viewPair))["valid"]!.GetValue<bool>(),"Group preview");
                var grouped=(await Act(viewPair))["views"]!;
                await Act(viewPair,true);
                origin=grouped[0]!["viewId"].S();freshId=grouped[1]!["viewId"].S();
                await Menu(twoId,freshId);
                foreach(var direction in new[]{"undo","redo","undo"}){
                    var sel="[data-private-history='"+direction+"']";
                    await p.Wait(Picker(sel)+"?.textContent.includes('2개 창')");
                    await PopupPointer(sel);
                    await p.Wait(Picker("[data-private-open]")+"?.dataset.privateOpen && "+Picker("[data-private-open]")+".dataset.privateOpen!=="+J(freshId));
                    var updated=(await CurrentView())["views"]!.AsArray();
                    var leftSchemaView=updated.Single(v=>v!["example"].S()==oneId)!;
                    var rightSchemaView=updated.Single(v=>v!["example"].S()==twoId)!;
                    That(origin!=leftSchemaView["viewId"].S()&&freshId!=rightSchemaView["viewId"].S()&&
                        (direction=="redo"?DeltaField(leftSchemaView).S()=="Count"&&DeltaField(rightSchemaView).S()=="Total":
                        DeltaField(leftSchemaView)==null&&DeltaField(rightSchemaView)==null)&&Frames(store).Count==3,"Non-atomic history");
                    origin=leftSchemaView["viewId"].S();freshId=rightSchemaView["viewId"].S();
                }
                await p.Eval(Inside("closeWindowPopup()"));
                Console.WriteLine("GROUP MCP 2 schema Views, Home pointer undo/redo/undo, no stale handle or journal write.");
                var promoteLinks=new[]{new{port="$result",field="Enabled",source="active"}};
                var promoteDisplay=new[]{new{source="bonus",label="가산"}};
                var promote=new{operation="rebindView",actionId=tool,viewId=freshId,links=promoteLinks,readouts=promoteDisplay};
                var badBatch=new{operation="rebindView",actionId=tool,viewId=freshId,links=promoteLinks,readouts=promoteDisplay,
                    also=new[]{new{actionId=tool,viewId=origin,links=Array.Empty<object>(),readouts=new[]{new{source="bonus",label="중복"}}}}};
                foreach(var rejected in new object[]{badBatch,
                    new{operation="rebindView",actionId=tool,viewId=freshId,links=promoteLinks},
                    new{operation="rebindView",actionId=tool,viewId=freshId,links=Array.Empty<object>(),readouts=new[]{new{source="Missing",label="이전"}}},
                    new{operation="rebindView",actionId=tool,viewId=freshId,links=new[]{new{port="$result",field="Units",source="active"}},readouts=promoteDisplay}}){
                    That(!(await PreviewView(rejected))["valid"]!.GetValue<bool>(),"Invalid display preview");
                    await Act(rejected,true);
                }
                var projected=await PreviewView(promote);
                That(projected["valid"]!.GetValue<bool>()&&projected["impact"]!["proposed"]!["output"].S()=="Enabled","Display plan wrong");
                var promoted=(await Act(promote))["viewId"].S();await Act(promote,true);
                await Menu(twoId,promoted);
                await PopupPointer("[data-private-edit]");
                await p.Wait(Picker("[data-private-bindings]")+"!=null");
                await p.Fill(Picker("[data-pin='delta']"),"Total");
                await p.Fill(Picker("[data-pin='$source']"),"bonus");
                That((await p.Eval(Picker("[data-private-apply]")+".disabled"))!.GetValue<bool>(),"Guessed target");
                await p.Fill(Picker("[data-pin='$result']"),"Spare");
                await PopupPointer("[data-display=active]");
                await p.Wait(Picker("[data-display=active]")+".checked");
                await p.Fill(Picker("[data-display-label=active]"),"사용 여부");
                await p.Wait("!"+Picker("[data-private-apply]")+".disabled");
                await p.Capture(Path.Combine(tools.Evidence,"helper-view-routes.png"));
                await PopupPointer("[data-private-apply]");
                await p.Wait(Picker("[data-private-open]")+"!=null");
                freshId=(await p.Eval(Picker("[data-private-open]")+".dataset.privateOpen")).S();
                That(freshId!=promoted&&Frames(store).Count==3,"Unexpected save or stale handle");
                var rerouted=(await CurrentView())["views"]!.AsArray().Single(v=>v!["viewId"].S()==freshId)!;
                That(rerouted["output"].S()=="Spare"&&rerouted["resultSource"].S()=="bonus"&&
                    rerouted["readouts"]![0]!["source"].S()=="active"&&rerouted["readouts"]![0]!["label"].S()=="사용 여부"&&
                    rerouted["controls"]!.AsArray().Single(c=>c!["name"].S()=="n")!["field"].S()=="Units","Owner mapping mismatch");
                That(rerouted["controls"]!.AsArray().Single(c=>c!["name"].S()=="delta")!["field"].S()=="Total","Pointer bind failed");
                await PopupPointer("[data-private-edit]");
                await p.Wait(Picker("[data-pin='delta']")+"?.value==='Total'");
                await p.Fill(Picker("[data-pin='n']"),"");
                await p.Fill(Picker("[data-pin='delta']"),"");
                That((await p.Eval(Picker("[data-private-apply]")+".disabled"))!.GetValue<bool>(),"All manual object editor");
                await p.Fill(Picker("[data-pin='n']"),"Units");
                await PopupPointer("[data-private-apply]");
                await p.Wait(Picker("[data-private-open]")+"!=null");
                freshId=(await p.Eval(Picker("[data-private-open]")+".dataset.privateOpen")).S();
                That(DeltaField((await CurrentView())["views"]!.AsArray().Single(v=>v!["viewId"].S()==freshId)!)==null,"Still bound");
                await Act(Retire(promoted),true);
                await PopupPointer("#window-popup button");
                await p.Eval(Inside("closeWindowPopup()"));
                Console.WriteLine("ROUTE active -> Enabled (MCP), bonus -> Spare (Home), active label restored. Atomic batch, missing/duplicate display and type rejection; no commit.");
                string AdaptedShelf(string key)=>Query("[data-shelf="+key+"]");
                await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
                await p.Wait(model+".helperState?.state==='ready'",120);
                await p.Click(Query("[data-chat-command=bind]"));await p.Wait(model+".chatTool?.chat?.actor==='chief'");
                var originalChat=(await CurrentView())["chat"]!;
                var chatPins=fields["inputs"]!.AsArray().Select(pin=>pin!["chat"]!.DeepClone()).ToArray();
                object Configure(string actionId,JsonNode panel,bool revised)=>new{operation="setChat",actionId,
                    binding=panel["binding"].S(),version=panel["version"].I(),controls=chatPins,
                    title=revised?"현재 판정":"처음 구성",button="판정",result=revised?"사용 여부":"가산",
                    resultSource=revised?"active":"bonus",readouts=new[]{new{source=revised?"bonus":"active",label=revised?"가산":"사용 여부"},
                        new{source="$return",label="합계"}}};
                var firstPanel=Configure(tool,originalChat,false);
                That((await PreviewView(firstPanel))["valid"]!.GetValue<bool>(),"Chat preview refused");
                await Act(firstPanel);await p.Wait(Query("[data-chat-field=n]"));
                await p.Fill(UI("helper-chat-input"),"not-a-tool-argument");
                await p.Click(AdaptedShelf("open"));await p.Fill(AdaptedShelf("name"),"다른 유형");
                await p.Fill(AdaptedShelf("editor"),freshId);await p.Click(AdaptedShelf("store"));await p.Click(AdaptedShelf("confirm"));
                await p.Wait(AdaptedShelf("pick")+"?.options.length===2");
                string kept=(await p.Eval(AdaptedShelf("pick")+".options[1].value")).S();
                await p.Click(UI("helper-panel-close"));
                Console.WriteLine("VIEW saved chat + adapted template");
                await RunIn(oneId,origin,9);await RunIn(twoId,freshId,13);
                var count="documents.get("+J(oneId)+").fields.get('Count')";
                var spare="documents.get("+J(twoId)+").fields.get('Spare')";
                await p.Wait(Inside(count+".dirty&&"+count+".input.value==='9'&&"+spare+".dirty&&"+spare+".input.value==='13'"));
                That(Frames(store).Count==3,"View auto-saved");
                var times=host.ActionTiming();
                That(times.Length==2&&times[0]["Compiled"].I()>0&&times[1]["Compiled"].I()==0&&times[1]["Reused"].I()==times[0]["Compiled"].I()&&times[0]["Code"].S()==times[1]["Code"].S(),"Code reuse failed");
                foreach(var timing in times)Console.WriteLine("HOME_ACTION_TIMING "+timing.ToJsonString());
                That(times[0]["saved"].S()=="saved"&&times[1]["UnitSource"].S()=="memory","Shelf cache not published");
                string memo=Directory.GetFiles(Path.Combine(store,"build-images-v2"),"action-*.memo").Single();
                var signed=File.ReadAllBytes(memo);
                string lineage=Directory.GetFiles(Path.GetDirectoryName(memo)!,"closure-*.memo")
                    .Single(path=>JsonNode.Parse(File.ReadAllBytes(path).AsSpan(64))?["LinkDigest"]!=null);
                var proofBytes=File.ReadAllBytes(lineage);
                var proof=JsonNode.Parse(proofBytes.AsSpan(64))!.AsObject();
                That(proof.Count==5&&proof["Revision"].I()==3&&proof["JournalLength"]!.GetValue<long>()>0&&
                    new[]{"Snapshot","Compiler","LinkDigest"}.All(key=>proof[key].S().Length==64),
                    "Only lineage + executable fingerprints may persist");
                var inventory=JsonNode.Parse(signed.AsSpan(64))!.AsArray();
                That(inventory.Count==3&&inventory.All(u=>u!.AsObject().Count==3&&
                    u["Key"].S().Length==64&&u["Hash"].S().Length==64&&
                    Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(u["Image"].S()))).Equals(u["Hash"].S(),StringComparison.OrdinalIgnoreCase)),
                    "Unexpected content in personal DLL inventory");
                Console.WriteLine("ACTION inventory "+inventory.Count+" units, "+signed.Length+" bytes, keys + DLLs + hashes only");
                That(!(await PreviewView(Retire(freshId)))["impact"]!["removed"]!.GetValue<bool>(),"Preview removed view");
                await Act(Retire(freshId));await Act(Retire(freshId),true);
                That((await CurrentView())["views"]!.AsArray().Single()!["viewId"].S()==origin,"Retired wrong view");
                await Menu(oneId,origin);
                await PopupPointer("[data-private-remove]");
                await p.Wait(Inside(Query("[data-confirm-remove]")+"!=null"));
                await PopupPointer("[data-confirm-remove]");
                await p.Wait(Inside(Query("#window-popup")+"?.textContent.includes('호환되는 개인 편집창이 없습니다')"));
                That((await CurrentView())["views"]!.AsArray().Count==0,"Owner removal failed");
                var checkInvoke=await PreviewView(new{operation="invoke",actionId=tool,inputs=new{n=2,delta=-5}});
                That(checkInvoke["valid"]!.GetValue<bool>(),"Unregistered Action with View");
                await p.Click(Inside(Query("#window-popup button")));
                await p.Click(Inside("windows.get("+J(oneId)+").menu"));
                Console.WriteLine("VIEW owner removed one session template via pointer. Action remains available.");
                // The other live editors are now gone. A chat-only change must
                // keep the stored view and cannot require its old session handle.
                var secondPanel=Configure(tool,(await CurrentView())["chat"]!,true);
                await Act(secondPanel);await Act(firstPanel,true);
                await p.Click(UI("helper-toggle"));
                await p.Wait(model+".chatTool?.chat?.panel?.title==='현재 판정'");
                await p.Fill(Query("[data-chat-field=n]"),"946721");await p.Fill(Query("[data-chat-field=delta]"),"-5");
                await p.PointerClick(Query("[data-chat-command=invoke]"));await Job(host,p,"context");
                await p.Wait(Query("[data-chat-result]")+"?.textContent.includes('가산 [bonus] 1893447')");
                await p.PointerClick(AdaptedShelf("open"));await p.Wait(AdaptedShelf("pick")+"?.options.length===2");
                await p.Fill(AdaptedShelf("pick"),kept);await p.PointerClick(AdaptedShelf("replace-chat"));
                await p.Wait(UI("tool-library")+".textContent.includes('객체 편집창은 그대로 유지')");
                await p.Hover(AdaptedShelf("confirm"));await p.Capture(Path.Combine(tools.Evidence,"helper-chat-change.png"));
                await p.PointerClick(AdaptedShelf("confirm"));
                await p.Wait(UI("tool-library")+".textContent.includes('대화 도구만 갱신 완료')");
                await p.Fill(AdaptedShelf("pick"),kept);
                That((await p.Eval("!"+AdaptedShelf("replace-chat")+"&&"+UI("tool-library")+".textContent.includes('Spare')"))!.GetValue<bool>()&&
                    Frames(store).Count==3&&host.ActionTiming().Last()["Compiled"].I()==0,"Changed project, mapping or compiled code");
                await p.Click(UI("helper-panel-close"));
                Console.WriteLine("CHAT updated same shelf item after removing live object views. 1893447 visible, no compile or commit.");
                await p.Click(Inside(spare+".save"));await p.Wait(model+".info.revision===4");
                That(Frames(store).Count==4&&(await p.Eval(Inside(count+".dirty&&"+count+".input.value==='9'&&"+text+".dirty&&"+text+".input.value==='return 987654;'&&!documents.get("+J(twoId)+").fields.get('Total').dirty")) )!.GetValue<bool>(),"Sibling draft lost");
                await Act(Adapt(),true);revisionExpected=4;
                That(gameCode.SequenceEqual(await ViewDlls(host,p)),"Value changed game DLLs");
                var builds=host.ViewBuildTiming();
                foreach(var b in builds)Console.WriteLine("VIEW BUILD "+b["Revision"].I()+" "+b["compiled"].I());
                That(builds.Last()["Revision"].I()==4&&builds.Last()["compiled"].I()==0,"Data recompiled");
                await p.Click(UI("mcp-toggle"));await p.Wait("!"+model+".mcpSending");
                await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool},true);
                That((await p.Eval(Inside(count+".dirty&&"+count+".input.value==='9'")))!.GetValue<bool>(),"Revoke cleared draft");
                Same(source,original);await host.GracefulQuit();
                var invalidPanels=OlderToolDeclarations(instances,displays:true);
                await using(var restarted=await StartHome(config,environment:env))
                await using(var fresh=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env)))
                {
                    await using var page=await Owner(restarted);
                    await fresh.Initialize();
                    var available=await fresh.Tool("confectory_instances",new{});
                    await fresh.Tool("confectory_connect",new{instanceId=available["instances"]![0]!["instanceId"].S()});
                    await page.Click(UI("mcp-toggle"));await page.Wait(model+".mcpState!=null");
                    That(!(await page.Eval(model+".mcpState.active||!!"+model+".mcpState.objectViewCount"))!.GetValue<bool>(),"Restored a grant");
                    await page.Click(UI("mcp-readonly"));await page.Click(UI("mcp-share-status"));await page.Click(UI("mcp-actions"));
                    await page.Click(UI("mcp-grant"));await page.Wait(model+".mcpState.allowActions");
                    var newScope=(await fresh.Tool("confectory_status",new{}))["scope"]!["id"].S();
                    var code=(await fresh.Tool("workspace_stage",new{scopeId=newScope,projectId=project,action=new{operation="requestPair"}}))["pairCode"].S();
                    var pairing=new{scopeId=newScope,projectId=project,pairCode=code};
                    async Task<JsonArray> Discovered()=>(await fresh.Tool("workspace_changes",pairing))["tools"]!.AsArray();
                    await page.Click(UI("helper-toggle"));await page.Click(UI("helper-start"));
                    await page.Wait(model+".helperState?.state==='ready'",120);
                    await page.Click(AdaptedShelf("open"));await page.Wait(AdaptedShelf("pick")+"?.options.length==="+(invalidPanels.Length+2));
                    await page.Fill(AdaptedShelf("pick"),kept);await page.Fill(AdaptedShelf("code"),code);
                    await page.Click(AdaptedShelf("restore"));await page.Click(AdaptedShelf("confirm"));
                    await page.Wait(UI("tool-library")+".textContent.includes('연결 거부')");
                    That((await Discovered()).Count==0,"Reopened without fresh Build");
                    await page.Click(UI("build"));await Job(restarted,page,"build");
                    foreach(var obsolete in invalidPanels){
                        await page.Fill(AdaptedShelf("pick"),obsolete);await page.Fill(AdaptedShelf("code"),code);
                        await page.Click(AdaptedShelf("restore"));await page.Click(AdaptedShelf("confirm"));
                        await page.Wait(UI("tool-library")+".textContent.includes('연결 거부')");
                        That((await Discovered()).Count==0,"Partial restoration");
                    }
                    Console.WriteLine("CHAT rejected stale signature, destination, port, duplicate and changed readout types with no partial restoration");
                    await page.Fill(AdaptedShelf("pick"),kept);await page.Fill(AdaptedShelf("code"),code);
                    await page.PointerClick(AdaptedShelf("restore"));await page.PointerClick(AdaptedShelf("confirm"));
                    await page.Wait(model+".chatTool?.chat?.actor==='chief'");
                    var paired=(await Discovered()).Single()!;
                    That(paired["toolId"].S()==kept&&paired["function"].S()==f&&paired["actionId"].S()!=tool,"Wrong identity");
                    var readback=new{scopeId=newScope,projectId=project,actionId=paired["actionId"].S()};
                    var state=await fresh.Tool("workspace_changes",readback);
                    var chat=state["chat"]!;
                    var restoredPorts=chat["panel"]!["readouts"]!;
                    That(chat["fixedPanel"]!.GetValue<bool>()&&chat["binding"].S()!=originalChat["binding"].S()&&
                        chat["panel"]!["title"].S()=="현재 판정"&&restoredPorts[0]!["source"].S()=="bonus"&&
                        restoredPorts[1]!["source"].S()=="$return"&&!state.ToJsonString().Contains("946721"),"Old grant, value or wrong layout");
                    var forbidden=Configure(paired["actionId"].S(),chat,false);
                    await fresh.Tool("workspace_stage",new{scopeId=newScope,projectId=project,action=forbidden},true);
                    await fresh.Tool("workspace_stage",new{scopeId=newScope,projectId=project,
                        action=new{operation="removeChat",actionId=paired["actionId"].S(),binding=chat["binding"].S(),version=chat["version"].I()}},true);
                    await page.Wait(Query("[data-chat-field=n]")+"?.value===''");
                    var view=state["views"]!.AsArray().Single()!;
                    var handle=view["viewId"].S();
                    That(handle!=freshId&&view["example"].S()==twoId&&view["schema"].S()==destination&&view["output"].S()=="Spare"&&
                        view["resultSource"].S()=="bonus"&&view["readouts"]![0]!["source"].S()=="active"&&view["readouts"]![0]!["type"].S()=="bool"&&view["readouts"]![0]!["value"]==null&&view["controls"]!.AsArray().Any(x=>x!["name"].S()=="n"&&x["field"].S()=="Units")&&
                        !state.ToJsonString().Contains("not-a-tool-argument")&&state["chat"]!["snapshot"]==null,"Private state or wrong mapping restored");
                    await page.Click(UI("helper-panel-close"));
                    if((await page.Eval(model+".mcpOpen"))!.GetValue<bool>())await page.Click(UI("mcp-toggle"));
                    await page.Eval(Inside(Page.OpenAction(twoId)));await page.Wait(Inside("windows.has("+J(twoId)+")"));await page.Wait(Inside(spare+".saved.value===13"));
                    await ViewMenuPointer(page,twoId);
                    await page.Click(Inside(Query("[data-private-views]")));
                    var openView=System.Diagnostics.Stopwatch.StartNew();
                    await page.Click(Inside(Query("[data-private-open='"+handle+"']")));
                    var obj=Query("[data-helper-object='"+twoId+"']");
                    var control=obj+".querySelector('[data-helper-input=delta]')";
                    await page.Wait(Inside(obj+"!=null&&"+control+".value!=='-5'"));
                    Console.WriteLine("VIEW ready after click ms "+openView.ElapsedMilliseconds);openView.Restart();
                    await page.Fill(Inside(control),"-8");
                    await page.Click(Inside(obj+".querySelector('[data-helper-run]')"));await Job(restarted,page,"context");
                    await page.Wait(Inside(obj+".textContent.includes('bonus · 반환값 16')"));
                    await page.Wait(Inside(obj+".textContent.includes('사용 여부 [active] true')"));
                    Console.WriteLine("VIEW restored typed display ports only, fresh approved result bonus 16 / active true");
                    Console.WriteLine("VIEW ready to first visible result including input + approval ms "+openView.ElapsedMilliseconds);
                    await page.Fill(Inside(control),"-7");
                    await page.Click(Inside(obj+".querySelector('[data-helper-run]')"));await Job(restarted,page,"context");
                    await page.Wait(Inside(obj+".textContent.includes('bonus · 반환값 15')"));
                    var warmed=restarted.ActionTiming();
                    foreach(var sample in warmed)Console.WriteLine("HOME_ACTION_TIMING "+sample.ToJsonString());
                    That(warmed.Length==2&&warmed.All(sample=>sample["Compiled"].I()==0&&sample["Reused"].I()==3&&
                        sample["Code"].S()==times[0]["Code"].S())&&warmed[0]["UnitSource"].S()=="disk"&&
                        warmed[0]["valueDeltas"].I()==1&&warmed[0]["stages"]!["rebound"]!.GetValue<bool>()&&
                        warmed[0]["stages"]!["stagedFiles"].I()==0&&warmed[0]["stages"]!["replay"].I()==0&&warmed[1]["UnitSource"].S()=="memory"&&warmed[1]["stages"]!["replay"].I()==1&&
                        signed.SequenceEqual(File.ReadAllBytes(memo)),"Cold reauthorization reused dispatch or regenerated DLLs");
                    await page.Click(Inside(obj+".querySelector('[data-helper-apply]')"));
                    await page.Wait(Inside(spare+".dirty&&"+spare+".input.value==='15'"));
                    await page.Click(UI("helper-toggle"));
                    await page.Wait(Query("[data-chat-field=n]")+"?.value===''");
                    await page.Fill(Query("[data-chat-field=n]"),"3");await page.Fill(Query("[data-chat-field=delta]"),"3");
                    await page.PointerClick(Query("[data-chat-command=invoke]"));await Job(restarted,page,"context");
                    await page.Wait(Query("[data-chat-result]")+"?.textContent.includes('합계 [$return] 6')");
                    var freshResult=(await fresh.Tool("workspace_changes",readback))["chat"]!["snapshot"]!["invocation"]!;
                    await page.Hover(Query("[data-chat-result]"));await page.Capture(Path.Combine(tools.Evidence,"helper-chat-restored.png"));
                    var chatTiming=restarted.ActionTiming().Last();
                    That(!freshResult["value"]!.GetValue<bool>()&&freshResult["readouts"]![0]!["value"].I()==3&&
                        freshResult["readouts"]![1]!["value"].I()==6&&chatTiming["Compiled"].I()==0&&chatTiming["Code"].S()==times[0]["Code"].S()&&
                        Frames(store).Count==4,"Restored chat leaked data, changed project or compiled");
                    Console.WriteLine("CHAT restored exact panel, set/remove refused, fresh result false/3/6 after approval. "+chatTiming.ToJsonString());
                    await page.Click(UI("helper-panel-close"));
                    // Corrupt an authenticated, otherwise well-formed inventory
                    // in this disposable project. Drop the old registration too.
                    await page.Click(UI("helper-toggle"));
                    await page.Click(Query("[data-chat-command=revoke]"));
                    await page.Wait("!"+model+".chatTool?.chat");
                    That((await Discovered()).Count==0,"Revoked registration still callable");
                    // A corrupt lineage proof cannot take the direct path, even
                    // when the independently authenticated DLL inventory is still valid.
                    var damaged=proofBytes.ToArray();damaged[^1]^=1;File.WriteAllBytes(lineage,damaged);
                    await page.Click(AdaptedShelf("open"));await page.Fill(AdaptedShelf("pick"),kept);
                    await page.Fill(AdaptedShelf("code"),code);
                    await page.Click(AdaptedShelf("restore"));await page.Click(AdaptedShelf("confirm"));
                    await page.Wait(model+".chatTool?.chat?.actor==='chief'");
                    string withoutProof=(await Discovered()).Single()!["actionId"].S();
                    That(withoutProof!=paired["actionId"].S(),"Handle survived disconnect");
                    await page.Click(UI("helper-panel-close"));
                    if(!(await page.Eval(model+".mcpOpen"))!.GetValue<bool>())await page.Click(UI("mcp-toggle"));
                    var retry=(await fresh.Tool("workspace_stage",new{scopeId=newScope,projectId=project,
                        action=new{operation="invoke",actionId=withoutProof,inputs=new{n=4,delta=-11}}}))["requestId"].S();
                    var allowRetry=Query("#mcp-invocations [data-action-request='"+retry+"'] [data-accept=true]");
                    await page.Wait(allowRetry+"!==null");await page.Click(allowRetry);await Job(restarted,page,"context");
                    var checkedAgain=restarted.ActionTiming().Last();
                    That(checkedAgain["UnitSource"].S()=="disk"&&checkedAgain["Compiled"].I()==0&&
                        checkedAgain["Reused"].I()==3&&checkedAgain["stages"]!["stagedFiles"].I()>0&&
                        checkedAgain["valueDeltas"].I()==0&&File.ReadAllBytes(lineage).SequenceEqual(damaged)&&
                        (await fresh.Tool("workspace_changes",new{scopeId=newScope,projectId=project,
                            actionId=withoutProof,requestId=retry}))["outputs"]!["bonus"].I()==19,
                        "Bad lineage accepted, overwritten or failed safe reconstruction");
                    Console.WriteLine("ACTION corrupted lineage rejected, checked reconstruction with 3 valid DLLs, bonus 19");
                    File.WriteAllBytes(lineage,proofBytes);
                    await page.Click(UI("helper-toggle"));await page.Click(Query("[data-chat-command=revoke]"));
                    await page.Wait("!"+model+".chatTool?.chat");
                    That((await Discovered()).Count==0,"Old Action survived new revocation");
                    var corrupt=signed.ToArray();corrupt[0]^=1;File.WriteAllBytes(memo,corrupt);
                    await page.Click(AdaptedShelf("open"));await page.Fill(AdaptedShelf("pick"),kept);
                    await page.Fill(AdaptedShelf("code"),code);
                    await page.Click(AdaptedShelf("restore"));await page.Click(AdaptedShelf("confirm"));
                    await page.Wait(model+".chatTool?.chat?.actor==='chief'");
                    string nextAction=(await Discovered()).Single()!["actionId"].S();
                    That(nextAction!=paired["actionId"].S(),"Handle survived disconnect");
                    await page.Click(UI("helper-panel-close"));
                    if(!(await page.Eval(model+".mcpOpen"))!.GetValue<bool>())await page.Click(UI("mcp-toggle"));
                    var invokeAgain=(await fresh.Tool("workspace_stage",new{scopeId=newScope,projectId=project,
                        action=new{operation="invoke",actionId=nextAction,inputs=new{n=4,delta=-9}}}))["requestId"].S();
                    var acceptAgain=Query("#mcp-invocations [data-action-request='"+invokeAgain+"'] [data-accept=true]");
                    await page.Wait(acceptAgain+"!==null");await page.Click(acceptAgain);await Job(restarted,page,"context");
                    var rebuilt=restarted.ActionTiming().Last();
                    Console.WriteLine("HOME_ACTION_TIMING "+rebuilt.ToJsonString());
                    That(rebuilt["UnitSource"].S()=="rejected"&&rebuilt["Compiled"].I()==3&&rebuilt["Reused"].I()==0&&
                        rebuilt["saved"].S()=="skipped"&&File.ReadAllBytes(memo).SequenceEqual(corrupt),
                        "Invalid MAC accepted or foreign bytes replaced");
                    That((await fresh.Tool("workspace_changes",new{scopeId=newScope,projectId=project,actionId=nextAction,requestId=invokeAgain}))["outputs"]!["bonus"].I()==17,
                        "Fallback execution did not use the new arguments");
                    Console.WriteLine("ACTION replaced registration, corrupt memo rejected, fresh compile, preserved bytes, bonus 17");
                    await page.Click(UI("mcp-toggle"));
                    await page.Click(UI("helper-toggle"));await page.Click(AdaptedShelf("open"));await page.Fill(AdaptedShelf("pick"),kept);
                    await page.Click(AdaptedShelf("delete"));await page.Click(AdaptedShelf("confirm"));
                    await page.Wait("!"+model+".chatTool?.chat");
                    That((await Discovered()).Count==0&&Frames(store).Count==4&&
                        (await page.Eval(Inside(spare+".saved.value===13&&"+spare+".dirty&&"+spare+".input.value==='15'")))!.GetValue<bool>(),"Removal leaked grant or changed data");
                    Console.WriteLine("VIEW cold restart, denied before approval, paired new IDs, same schema and output. Saved 13 and draft 15 survived removal.");
                    await page.Click(UI("helper-panel-close"));
                    if(!(await page.Eval(model+".mcpOpen"))!.GetValue<bool>())await page.Click(UI("mcp-toggle"));
                    string firstPack="View.Left::Display",secondPack="View.Right::Display",publicView=ns+"Readout";
                    Task<JsonNode> Inspection(string id)=>fresh.Tool("workspace_inspect",new{scopeId=newScope,projectId=project,id});
                    var inspected=await Inspection(twoId);
                    That(inspected["viewAuthoring"].S()=="workspace_stage_view"&&inspected["schemaId"].S()==destination,"Missing authoring contract "+inspected["viewAuthoring"]);
                    var leftTemplate=(await Inspection(firstPack))["viewTemplate"]!;
                    var rightTemplate=(await Inspection(secondPack))["viewTemplate"]!;
                    That(leftTemplate["version"].S()=="1"&&rightTemplate["version"].S()=="2"&&leftTemplate["renderer"].S()=="element-view-card"&&rightTemplate["renderer"].S()=="element-view-table","Collapsed pack templates");
                    const string viewTool="workspace_stage_view";
                    var proposal=new{scopeId=newScope,projectId=project,revision=4,name="Readout",title="공동 보기",@object=twoId,schema=destination,
                        renderer=rightTemplate["renderer"].S(),template=rightTemplate["id"].S(),templateVersion=rightTemplate["version"].S()};
                    foreach(var bad in new[]{proposal with{template=firstPack},proposal with{templateVersion="1"},proposal with{renderer="element-view-card"},
                        proposal with{@object=oneId},proposal with{revision=3},proposal with{template="Unknown.Pack::Display"},proposal with{template=freshId}})
                        await fresh.Tool(viewTool,bad,true);
                    await fresh.Tool(viewTool,new{scopeId=newScope,projectId=project,revision=4,name="Readout",title="공동 보기",@object=twoId,schema=destination,
                        renderer="element-view-table",actionId=tool},true);
                    var viewTask=(await fresh.Tool(viewTool,proposal))["task"].S();
                    await page.Wait("!"+model+".mcpSending");await page.Click(UI("mcp-refresh"));
                    await page.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(viewTask)+")");
                    await page.Fill(UI("mcp-proposals"),viewTask);await OpenFreshReview(page,"mcp-review-open",viewTask,model+".workerReview.native");
                    var reviewed=(await page.Eval(UI("worker-group-review")+".textContent")).S();
                    That(reviewed.Contains(secondPack)&&reviewed.Contains(twoId)&&!reviewed.Contains(firstPack)&&!reviewed.Contains(tool)&&Frames(store).Count==4,"Wrong project View review "+reviewed);
                    Console.WriteLine("VIEW reviewed "+reviewed);
                    await page.Click(UI("worker-approve"));await page.Wait(model+".info.revision===5");
                    var resultView=(await Inspection(publicView))["projectView"]!;
                    That(resultView["template"].S()==secondPack&&resultView["target"].S()==twoId&&resultView["renderer"].S()=="element-view-table","Incorrect published metadata");
                    string leaf=ns+"Details",desk=ns+"Workspace",layoutTool="workspace_stage_view_layout",targetTool="workspace_stage_view_target";
                    var exposedNames=await fresh.Names();
                    That(exposedNames.Contains(layoutTool)&&exposedNames.Contains(targetTool)&&resultView["compose"].S()==layoutTool,"No project composition discovery");
                    async Task Publish(string operation,object spec,int expected,params string[] check){
                        string job=(await fresh.Tool(operation,spec))["task"].S();
                        await page.Wait("!"+model+".mcpSending");await page.Click(UI("mcp-refresh"));
                        await page.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(job)+")");
                        await page.Fill(UI("mcp-proposals"),job);
                        await OpenFreshReview(page,"mcp-review-open",job,model+".workerReview.native");
                        string caption=(await page.Eval(UI("worker-group-review")+".textContent")).S();
                        Console.WriteLine("LAYOUT r"+expected+" "+caption);
                        That(check.All(caption.Contains)&&!caption.Contains(freshId)&&Frames(store).Count==expected-1,"Incorrect review or early save");
                        await page.Click(UI("worker-approve"));await page.Wait(model+".info.revision==="+expected);
                        That(Frames(store).Count==expected,"Missing atomic View receipt");
                    }
                    await Publish(viewTool,proposal with{revision=5,name="Details",template=firstPack,templateVersion="1",renderer="element-view-card"},6,firstPack,twoId);
                    var groupSpec=new{scopeId=newScope,projectId=project,revision=6,name="Workspace",title="함께 보기",layout="base-ui-grid",children=new[]{publicView,leaf}};
                    foreach(var bad in new[]{groupSpec with{children=[publicView,publicView]},groupSpec with{children=[freshId]},groupSpec with{children=[secondPack]},
                        groupSpec with{children=[oneId]},groupSpec with{layout="element-view-card"},groupSpec with{revision=5}})
                        await fresh.Tool(layoutTool,bad,true);
                    await Publish(layoutTool,groupSpec,7,publicView,leaf,firstPack,secondPack);
                    That((await Inspection(desk))["projectView"]!["edit"].S()==layoutTool&&
                        (await Inspection(leaf))["projectView"]!["parents"]![0].S()==desk,"Missing composition mapping");
                    var ordered=new{scopeId=newScope,projectId=project,revision=7,id=desk,title="두 항목",layout="base-ui-stack",children=new[]{leaf,publicView}};
                    await fresh.Tool(layoutTool,ordered with{children=[desk]},true);
                    await fresh.Tool(layoutTool,ordered with{id=leaf},true);
                    await Publish(layoutTool,ordered,8,"격자","세로",firstPack,secondPack);
                    var changeTarget=new{scopeId=newScope,projectId=project,revision=8,id=leaf,from=twoId,@object=oneId,schema=(await Inspection(oneId))["schemaId"].S()};
                    foreach(var bad in new[]{changeTarget with{from=oneId},changeTarget with{schema=destination},changeTarget with{id=desk},changeTarget with{revision=7}})
                        await fresh.Tool(targetTool,bad,true);
                    await Publish(targetTool,changeTarget,9,oneId,twoId,desk);
                    That((await Inspection(leaf))["projectView"]!["target"].S()==oneId,"Rebind failed");
                    await fresh.Tool(layoutTool,ordered,true);
                    Console.WriteLine("LAYOUT rejected duplicates, stale, cycle, private, unknown and wrong schema mappings");
                    await page.Click(UI("mcp-revoke"));await page.Wait("!"+model+".mcpState.active");
                    await fresh.Tool(viewTool,proposal with{revision=9,name="Another"},true);
                    await page.Click(UI("mcp-toggle"));
                    await fresh.Tool(targetTool,changeTarget with{revision=9,id=publicView},true);
                    await page.Viewport(1440,1020);
                    if(!(await page.Eval(UI("logs")+".hidden"))!.GetValue<bool>())await page.Click(UI("logs-toggle"));
                    var instance="[...viewInstances.values()].find(v=>v.instanceView==="+J(desk)+")";
                    string slot=instance+"?.compositionView?.slots.get("+J(publicView)+")";
                    string firstSlot=instance+"?.compositionView?.slots.get("+J(leaf)+")";
                    await BrowseView(page,desk,inside:Inside);
                    await page.Wait(Inside(slot+"?.mirrors.get('Spare')?.input.value==='15'&&"+firstSlot+"?.source.id==="+J(oneId)));
                    async Task Tap(string expression){
                        await page.Wait(Inside("(()=>{const e="+expression+";e.scrollIntoView({block:'nearest',inline:'nearest'});const b=e.getBoundingClientRect();return b.width>0&&e.contains(document.elementFromPoint(b.x+b.width/2,b.y+b.height/2))})()"));
                        var pos=(await page.Eval("(()=>{const frame=document.querySelector('iframe[data-project=shared]'),el="+Inside(expression)+
                            ";el.scrollIntoView({block:'nearest',inline:'nearest'});const a=frame.getBoundingClientRect(),b=el.getBoundingClientRect();return {x:a.x+frame.clientLeft+b.x+b.width/2,y:a.y+frame.clientTop+b.y+b.height/2}})()"))!;
                        That((await page.Eval("document.elementFromPoint("+pos["x"]!.ToJsonString()+","+pos["y"]!.ToJsonString()+")===document.querySelector('iframe[data-project=shared]')"))!.GetValue<bool>(),"Control outside the active frame");
                        await page.PointerClickAt(pos["x"].D(),pos["y"].D());
                    }
                    That((await page.Eval(Inside(instance+".detached&&activePanel==="+instance+".id")))!.GetValue<bool>(),
                        "New View must open above existing floating editors");
                    await page.Capture(Path.Combine(tools.Evidence,"group-open.png"));
                    await Tap(instance+".collapse");
                    await page.Wait(Inside(instance+".body.hidden&&activePanel==="+instance+".id"));
                    await Tap(instance+".collapse");await page.Wait(Inside("!"+instance+".body.hidden"));
                    await page.Viewport(820,860);
                    await page.Eval(Inside("focusPanel("+instance+",true)"));
                    await page.Wait(Inside(slot+".title.textContent.includes("+J(secondPack)+")&&"+firstSlot+".title.textContent.includes("+J(firstPack)+")"));
                    await page.Capture(Path.Combine(tools.Evidence,"group-narrow.png"));
                    await page.Viewport(1360,860);
                    Console.WriteLine("LAYOUT folded and reopened via pointer, distinct pack captions, including narrow viewport");
                    await page.Eval(Inside(Page.OpenAction(desk)));
                    var configField=Page.State(desk,"$view-composition");
                    await page.Wait(Inside("windows.has("+J(desk)+")&&"+configField+"?.compositionPicker?.list.children.length===2"));
                    await page.Click(Inside(configField+".compositionPicker.list.querySelector('[data-composition-child-id=\""+publicView+"\"] [data-part=composition-child-up]')"));
                    await page.Fill(Inside(configField+".viewForm.name"),"직접 편집");
                    await page.Fill(Inside(configField+".viewForm.layout"),"base-ui-grid");
                    await page.Click(Inside(configField+".save"));await page.Wait(model+".info.revision===10");
                    await page.Wait(Inside(instance+".compositionView.grid.querySelector('.composite-child').dataset.compositeChild==="+J(publicView)+"&&"+configField+".dataUndo&&!"+configField+".dataUndo.disabled"));
                    await page.Click(Inside(configField+".dataUndo"));await page.Wait(model+".info.revision===11");
                    await page.Wait(Inside(instance+".compositionView.grid.querySelector('.composite-child').dataset.compositeChild==="+J(leaf)+"&&"+slot+".mirrors.get('Spare').input.value==='15'"));
                    That(Frames(store).Count==11,"Direct layout and inverse changed unrelated data");
                    Console.WriteLine("LAYOUT direct title + grid + order in one revision, grouped Undo and child draft 15");
                    await BrowseView(page,publicView,inside:Inside);
                    await page.Wait(Inside("[...viewInstances.values()].some(v=>v.instanceView==="+J(publicView)+"&&v.mirrors.get('Spare')?.input.value==='15')"));
                    That((await page.Eval(Inside(spare+".saved.value===13&&"+spare+".dirty")))!.GetValue<bool>(),"Shared window overwrote private data");
                    await page.Eval(Inside(Page.OpenAction(publicView)));
                    var retarget=Page.State(publicView,"$view-target");
                    await page.Wait(Inside("windows.has("+J(publicView)+")"));await page.Wait(Inside(retarget+"?.saved.value==="+J(twoId)));
                    await page.Fill(Inside(retarget+".input"),oneId);
                    await page.Click(Inside(retarget+".save"));await page.Wait(model+".info.revision===12");
                    await page.Wait(Inside("[...viewInstances.values()].filter(v=>v.instanceView==="+J(publicView)+").every(v=>v.mirrors.size===0)"));
                    That((await page.Eval(Inside(spare+".dirty&&"+spare+".input.value==='15'")))!.GetValue<bool>(),"Retarget moved the draft");
                    revisionExpected=12;
                    That(gameCode.SequenceEqual(await ViewDlls(restarted,page))&&restarted.ViewBuildTiming().Last()["compiled"].I()==0,
                        "Rebinding the layout changed game code or forced compilation");
                    Console.WriteLine("VIEW owner approved inert project declaration. Survived MCP revocation. Direct Save retargeted without moving draft.");
                    await restarted.GracefulQuit();
                }
                await using(var resumed=await StartHome(config,environment:env)){
                    await using var page=await Owner(resumed);
                    await page.Wait(model+".info.revision===12");
                    await page.Wait(Inside("availableProjectViews().some(v=>v.id==='Blank.Panel::Readout'&&v.template==='View.Right::Display'&&v.target==="+J(oneId)+"&&v.renderer==='element-view-table')"));
                    await page.Click(UI("mcp-toggle"));await page.Wait(model+".mcpState!==null");
                    That(!(await page.Eval(model+".mcpState.active"))!.GetValue<bool>(),"Implicit execution scope after restart");
                    await page.Eval(Inside(Page.OpenAction(twoId)));await page.Wait(Inside("windows.has("+J(twoId)+")"));await page.Wait(Inside(spare+".saved.value===13&&!"+spare+".dirty"));
                    await page.Wait(Inside("availableProjectViews().some(v=>v.id==='Blank.Panel::Workspace'&&v.title==='두 항목'&&v.renderer==='base-ui-stack'&&v.children.join(',')==='Blank.Panel::Details,Blank.Panel::Readout')"));
                    Same(source,original);
                    revisionExpected=12;
                    That(gameCode.SequenceEqual(await ViewDlls(resumed,page)),
                        "View composition changed game DLLs on fresh manual-approval host");
                    Console.WriteLine("VIEW restart r12 inherited correct pack template on first object. No private grant or draft in project.");
                    await resumed.GracefulQuit();
                }
                pass("Private editor discovery, cross-schema reuse, isolated replacement/removal and data-only build");return;
            }
            if(arrayTypes){
                string id=ns+"Inspect";
                var request=await client.Tool("workspace_stage_function",new{scopeId,projectId=project,revision=0,site=anchor,name="Inspect",
                    parameters=new[]{new{name="values",type="int[]"},new{name="flags",type="bool[]"},new{name="labels",type="string[]"}},
                    type="int",expression="values.Length + (labels.Length > 0 ? labels[0].Length : 0)",
                    outputs=new[]{new{name="matched",type="bool",expression="flags.Length > 1 && flags[1] && labels.Length > 2 && labels[0] == labels[2]"}}});
                var key=request["task"].S();
                await Review(key);await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===1");
                await p.Click(UI("build"));await Job(host,p,"build");
                Task<JsonNode> SendArray(object action,bool fail=false)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action},fail);
                var toolId=(await SendArray(new{operation="register",task=key,revision=1,target,owner=id,function=id,provider=id+"_Body"}))["actionId"].S();
                object Call(object values,object flags,object labels)=>new{operation="invoke",actionId=toolId,inputs=new{values,flags,labels}};
                var empty=Array.Empty<int>();var mask=new[]{false,true,false};var words=new[]{"ab","","ab"};
                await SendArray(Call(empty,new[]{0},words),true);
                await SendArray(Call(empty,mask,new string?[]{null}),true);
                await SendArray(Call(empty,mask,new[]{new string('a',4097)}),true);
                await SendArray(Call(empty,mask,new[]{new Dictionary<string,string>{{"$ref",id}}}),true);
                var exact=new int[128];exact[0]=int.MinValue;exact[127]=int.MaxValue;
                var pre=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=toolId,preview=Call(exact,mask,words)});
                That(pre["valid"]!.GetValue<bool>()&&!(pre["executed"]!.GetValue<bool>()),"Array boundary preview");
                var call=Call(empty,mask,words);
                var job=(await SendArray(call))["requestId"].S();
                var allow="document.querySelector("+J("[data-action-request='"+job+"'] [data-accept=true]")+")";
                await p.Wait(allow);await p.Click(allow);await Job(host,p,"context");
                var done=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=toolId,requestId=job});
                That(done["value"].I()==2&&done["outputs"]!["matched"]!.GetValue<bool>(),"Array types or position lost");
                // Same signature in the private chat. Author the three typed
                // lists without serializing an argument in the browser.
                var controlsForChat=new[]{"values","flags","labels"}.Zip(new[]{"int[]","bool[]","string[]"},(name,kind)=>new{name,label=name,kind}).ToArray();
                await SendArray(new{operation="requestChat",actionId=toolId,title="목록",button="확인",result="일치",resultSource="matched",controls=controlsForChat});
                if((await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
                string Chat(string selector)=>"document.querySelector("+J(selector)+")";
                string approveList=Chat("[data-chat-command=approve-panel]");
                await p.Wait(approveList,120);await p.PointerClick(approveList);
                foreach(string name in new[]{"flags","labels"}){
                    string list=Chat("[data-chat-field="+name+"]");
                    await p.Wait(list+"?.tagName==='FIELDSET'");
                    foreach(string raw in name=="flags"?mask.Select(t=>t?"true":"false"):words.AsEnumerable()){
                        await p.PointerClick(list+".querySelector(':scope > button')");
                        await p.Fill(list+".querySelector('div > div:last-child > "+(name=="flags"?"select":"textarea")+"')",raw);
                    }
                }
                await p.Capture(Path.Combine(tools.Evidence,"typed-chat.png"));
                await p.PointerClick(Chat("[data-chat-command=invoke]"));await Job(host,p,"context");
                await p.Wait(Chat("[data-chat-result]")+"?.textContent.includes('[matched] true')");
                await p.Click(UI("helper-panel-close"));await p.Click(UI("mcp-toggle"));
                await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                await SendArray(call,true);
                Console.WriteLine("ARRAY typed empty int[], bool mask, duplicate strings and empty string -> 2, matched true. 128 + Int32 bounds preview. Revocation blocks reuse.");
                Same(source,original);
                return;
            }
            if(named){
                string identifier=ns+"Measure",body=identifier+"_Body",example=ns+"First";
                const string api="workspace_stage_function";
                Task<JsonNode> Inspect()=>client.Tool("workspace_inspect",new{scopeId,projectId=project,id=identifier});
                async Task Confirm(string key,int revision){
                    await Review(key);
                    That(Frames(store).Count==revision-1,"Unexpected early write");
                    await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision==="+revision);
                }
                var record=await client.Tool("workspace_stage_object",new{scopeId,projectId=project,revision=0,schema="Record",name="First",
                    fieldTypes=new{Count="int",Enabled="bool"},values=new{Count=consumer?13:2,Enabled=false}});
                await Confirm(record["task"].S(),1);
                async Task Receive(int registration){
                    if(binary){
                        var file=Directory.GetFiles(Path.Combine(tools.Root,"transfer"),"*.zip").Single();
                        using var zip=System.IO.Compression.ZipFile.OpenRead(file);
                        using var reader=new StreamReader(zip.GetEntry("reusable-pack.json")!.Open());
                        var meta=Parse(reader.ReadToEnd())["binary"]!;
                        binaryId=meta["namespace"].S()+"::Measure";
                        That(meta["closure"]!["target"].S()==target,"Target not pinned");
                        await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=identifier},true);
                        await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=binaryId},true);
                        await RejectDamagedPack(p,file,registration-1);
                        That(Frames(store).Count==registration-1,"Rejected pack committed");
                    }
                    await p.Click(UI("mcp-toggle"));
                    var installed=await InstallLocalEditor(p,registration);
                    That(Frames(store).Count==registration,"Unexpected registration history");
                    await p.Click(UI("mcp-toggle"));
                    var template=(await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=installed}))["viewTemplate"]!;
                    var place=new{scopeId,projectId=project,revision=registration,name="Receiver",title="다른 객체",@object=example,schema=ns+"Record",
                        renderer=template["renderer"].S(),template=installed,templateVersion=template["version"].S()};
                    foreach(var bad in new[]{place with{templateVersion="0"},place with{template="Other.Pack::Editor"},place with{revision=registration-1},
                        place with{schema="Blank.Panel::Record"},place with{@object="Blank.Panel::First"},place with{renderer="element-view-card"}})
                        await client.Tool("workspace_stage_view",bad,true);
                    var taskId=(await client.Tool("workspace_stage_view",place))["task"].S();
                    await Confirm(taskId,registration+1);revisionExpected=registration+1;
                    if(binary)revisionExpected=await ProviderGame(client,scopeId,store,target,binaryId!,Review,p,host,async r=>{
                        revisionExpected=r;
                        await p.Click(UI("build"));return await host.Artifact(await Job(host,p,"build"));
                    });
                    await host.GracefulQuit();
                    await using var second=await StartHome(config,environment:env);
                    await using var ui2=await Owner(second);
                    await ReopenWorkshop(second,ui2,Job,instances,ns+"Receiver",binaryId??identifier,example,target,"expired",revisionExpected,13);
                    if(binary){
                        var timing=second.ActionTiming().Last();
                        That(timing["Compiled"].I()==0&&timing["Reused"].I()==3&&timing["UnitSource"].S()=="registered-pack","Provider was recompiled "+timing);
                        Console.WriteLine("TRANSFER typed call from pack, 3 reused, 0 compiled, no local function source");
                    }
                    await ui2.Click(UI("mcp-toggle"));
                    await ui2.Click(Inside(UI("finder-create")));
                    await ui2.Click(Inside("document.querySelector('[data-create-field=\"view:new\"]')"));
                    await ui2.Wait(Inside("activePanel!==null&&documents.get(activePanel)?.fields.has('view:new')"));
                    var formOwner=(await ui2.Eval(Inside("activePanel"))).S();
                    string Part(string key)=>Inside(Page.Field(formOwner,"view:new")+".querySelector('[data-part=view-"+key+"]')");
                    await ui2.Fill(Part("id"),"Localview");
                    await ui2.Fill(Part("target"),example);
                    await ui2.Fill(Part("template"),installed);
                    await ui2.Wait(Part("menu")+".value==='@inherit'");
                    await ui2.Click(Inside(Page.State(formOwner,"view:new")+".save"));
                    await ui2.Wait(Inside("availableProjectViews().some(v=>v.id==="+J(ns+"Localview")+"&&v.template==="+J(installed)+"&&v.renderer==='base-ui-grid')"));
                    That(Frames(store).Count==revisionExpected+1,"Owner save needs one confirmed edit");
                    Console.WriteLine("TRANSFER owner Finder, inherited layout, direct Save r"+(++revisionExpected));
                    if(binary&&buildTarget==null){
                        // Wait for the outer Home to observe the editor's Save before Run.
                        await ui2.Wait(model+".info.revision==="+revisionExpected);
                        await Play(second,ui2,5);
                    }
                    Same(source,original);
                    pass("Local View pack installed and bound with independently approved function and new project data");
                    return;
                }
                if(binary&&consumer){await Receive(2);return;}
                var sample=(await client.Tool("workspace_list",new{scopeId,projectId=project}))["declareFunction"]!;
                That(sample["outputs"]!=null&&sample["site"].S()==anchor,"Missing output contract");
                string Expr(string value)=>arrays?value.Replace("delta",linkedResults?"(n == 0 ? delta[0] : delta.Length > 1 ? delta[1] : 0)":"(delta.Length > 1 ? delta[1] : 0)"):value;
                var pins=new[]{new{name="n",type="int"},new{name="delta",type=arrays?"int[]":"int"}};
                var bonus=new{name="bonus",type="int",expression=Expr("n - delta")};
                var active=new{name="active",type="bool",expression=Expr("n > delta")};
                Task<JsonNode> Create(object outs,bool fail=true)=>client.Tool(api,new{scopeId,projectId=project,revision=1,
                    name="Measure",site=anchor,parameters=pins,type="int",expression=Expr("n + delta"),outputs=outs},fail);
                await Create(new[]{bonus,bonus});await Create(new[]{bonus,active,bonus});await Create(new[]{bonus with{name="n"}});
                await Create(new[]{bonus,active with{expression="bonus > 0"}});
                await Create(new[]{bonus with{expression="System.Math.Abs(n)"}});await Create(new[]{active with{expression="n + 1"}});
                if(arrays){
                    await Create(new[]{bonus with{expression="delta[128]"}});
                    await Create(new[]{bonus with{expression="delta[n]"}});
                    await Create(new[]{active with{expression="delta == delta"}});
                    That(sample["arrays"]!["elementLimit"].I()==128,"Array contract absent");
                }
                var draft=await Create(new[]{bonus,active},false);
                await Confirm(draft["task"].S(),2);
                var info=(await Inspect())["projectExpression"]!;
                That(info["edit"]!=null&&info["site"].S()==body&&info["bodyVersion"].I()==1&&info["outputs"]!.AsArray().Count==2&&
                    info["parameters"]!.AsArray().Count==2&&info["buttons"]!.AsArray().Count==0&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==4,
                    "Incomplete typed declaration "+info);
                string signature=info["signature"].S();
                if(consumer){
                    var file=Directory.GetFiles(Path.Combine(tools.Root,"transfer"),"*.zip").Single();
                    var data=Convert.ToBase64String(File.ReadAllBytes(file));
                    That((await p.Eval("request('/home/view-packs',{id:'shared',revision:2,bytes:"+J(data)+"}).then(()=>false,e=>e.status===409)"))!.GetValue<bool>()&&Frames(store).Count==2,
                        "Different implementation with the same function name and signature was accepted");
                    Console.WriteLine("TRANSFER different reviewed implementation refused");
                }
                var next=new[]{bonus with{expression=Expr("n * 2 - delta")},active with{expression=Expr("n + delta > 0")}};
                Task<JsonNode> Edit(object outs,bool fail=true,string? site=null,string? abi=null,int version=1,int revision=2)=>
                    client.Tool(api,new{scopeId,projectId=project,revision,name="Measure",function=identifier,site=site??body,signature=abi??signature,
                        bodyVersion=version,type="int",expression=Expr("n + delta"),outputs=outs},fail);
                await Edit(next,site:entry);await Edit(next,abi:"wrong");await Edit(next,version:0);
                await Edit(new[]{bonus});await Edit(next.Reverse().ToArray());await Edit(new[]{bonus,active});
                await Edit(new[]{bonus with{expression="n; return n"},active});
                await Edit(new[]{bonus with{expression="n > 3"},active});await Edit(new[]{bonus,active with{name="other"}});
                var change=(await Edit(next,false))["task"].S();
                var conflict=(await Edit(new[]{bonus,next[1]},false))["task"].S();
                Task<JsonNode> Summary(string key)=>client.Tool("workspace_changes",new{scopeId,projectId=project,task=key});
                await p.Fill(Inside(text+".input"),"return 987654;");
                await Confirm(change,3);
                revisionExpected=3;
                var updated=Expr("bonus = n * 2 - delta;\nactive = n + delta > 0;\nreturn n + delta;");
                var confirmed=(await Inspect())["projectExpression"]!;
                That(confirmed["signature"].S()==signature&&confirmed["bodyVersion"].I()==2&&
                    Frames(store).Last().Commit["Changes"]!.AsArray().Count==1&&
                    (await client.Tool("workspace_read",new{scopeId,projectId=project,id=body,field}))["value"].S()==updated&&
                    (await Summary(change))[0]!["actionOptions"]!.AsArray().Count==0&&!(await Summary(conflict))[0]!["review"]!["current"]!.GetValue<bool>()&&
                    (await p.Eval(Inside(text+".dirty&&"+text+".input.value==='return 987654;'")))!.GetValue<bool>(),"Wrong body revision, grant, draft or conflict");
                if(consumer){await Receive(4);return;}
                if(linkedResults){
                    async Task TestBindings(){
                    await p.Viewport(1440,1020);
                    string dest=ns+"Adjust";
                    var extra=await client.Tool(api,new{scopeId,projectId=project,revision=3,site=anchor,name="Adjust",type="int",
                        parameters=new[]{new{name="baseValue",type="int"},new{name="delta",type="int"},new{name="add",type="bool"}},
                        expression="add ? baseValue + delta : baseValue - delta"});
                    await Confirm(extra["task"].S(),4);revisionExpected=4;
                    await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                    await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
                    await p.PointerClick(UI("mcp-context-list"));
                    await p.Wait(model+".contextChoices?.some(c=>c.function==="+J(identifier)+")");
                    var index=(await p.Eval(model+".contextChoices.findIndex(c=>c.function==="+J(identifier)+")")).I();
                    await p.Fill(UI("mcp-context"),index.ToString());
                    string Query(string selector)=>"document.querySelector("+J(selector)+")";
                    var second=Query("[data-mcp-additional='"+dest+"']");
                    await p.Wait(second);await p.PointerClick(second);await p.Wait(model+".mcpAdditional.length===1");
                    await p.Capture(Path.Combine(tools.Evidence,"helper-choices.png"));
                    await p.PointerClick(UI("mcp-grant"));await p.Wait(model+".mcpState.additional?.length===1");
                    scopeId=await Scope();
                    Task<JsonNode> SendBound(object action,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action},error);
                    Task<JsonNode> Loans()=>client.Tool("workspace_changes",new{scopeId,projectId=project,contextAction=true});
                    var candidates=(await Loans())["choices"]!.AsArray();
                    That(candidates.Count==2&&candidates.All(x=>x!["approvedTargets"]!.AsArray().Count==0),"Inherited approval");
                    object OfferFor(JsonNode row)=>new{operation="registerContext",owner=row["owner"].S(),function=row["function"].S(),
                        provider=row["provider"].S(),signature=row["signature"].S(),revision=row["revision"].I(),target};
                    await SendBound(OfferFor(candidates[0]!),true);
                async Task<string[]> Fingerprint(HomeHost ownerHost,Page ownerPage){
                    await ownerPage.Click(UI("build"));
                    string outputRoot=await ownerHost.Artifact(await Job(ownerHost,ownerPage,"build"));
                    string dir=Path.GetDirectoryName(Directory.GetFiles(outputRoot,"Confectory.App.dll",SearchOption.AllDirectories).Single())!;
                    var dlls=Directory.GetFiles(dir,"*.dll").Select(path=>Path.GetFileName(path)+"="+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))).Order(StringComparer.Ordinal).ToArray();
                    That(dlls.Length>0,"No game DLLs to check");
                    Console.WriteLine("WIRE DLL r"+revisionExpected+" compiled "+ownerHost.ViewBuildTiming().Last()["compiled"].I()+" DLLs "+J(dlls));
                    return dlls;
                }
                    var gameCode=await Fingerprint(host,p);
                    candidates=(await Loans())["choices"]!.AsArray();
                    That(candidates.All(x=>x!["approvedTargets"]!.AsArray().Single().S()==target),"Missing build receipt");
                    var from=(await SendBound(OfferFor(candidates.Single(x=>x!["function"].S()==identifier)!)))["actionId"].S();
                    var to=(await SendBound(OfferFor(candidates.Single(x=>x!["function"].S()==dest)!)))["actionId"].S();
                    That(from!=to&&(await client.Descriptor("workspace_stage")).ToJsonString().Contains("linkInputs"),"Wrong registration or descriptor");
                    async Task<JsonNode> Execute(string id,string token){
                        string button=Query("[data-action-request='"+token+"'] [data-accept=true]");
                        await p.Wait(button);await p.Click(button);await Job(host,p,"context");
                        return await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=id,requestId=token});
                    }
                    var ticket=(await SendBound(new{operation="invoke",actionId=from,inputs=new{n=2,delta=new[]{9,-5,9}}}))["requestId"].S();
                    object Edge(string input,string source,string? origin=null)=>new{input,source,actionId=origin??from,requestId=ticket};
                    object Link(params object[] links)=>new{operation="linkInputs",actionId=to,links};
                    var inc=Edge("delta","bonus");var dir=Edge("add","active");
                    await SendBound(Link(inc,dir),true);
                    var anotherRequest=await SendBound(new{operation="invoke",actionId=from,inputs=new{n=4,delta=new[]{3,1,3}}});
                    var alternateTicket=anotherRequest["requestId"].S();
                    object PairOf(string id)=>Link(new{input="delta",source="bonus",actionId=from,requestId=id},
                        new{input="add",source="active",actionId=from,requestId=id});
                    await SendBound(PairOf(alternateTicket),true);
                    var newerResult=await Execute(from,alternateTicket);
                    var initial=await Execute(from,ticket);
                    That(initial["callNumber"].I()==1&&anotherRequest["callNumber"].I()==2&&newerResult["callNumber"].I()==2&&
                        newerResult["outputs"]!["bonus"].I()==7&&newerResult["outputs"]!["active"]!.GetValue<bool>(),"Call labels or second result changed on out-of-order approval");
                    foreach(var terminal in new[]{"cancelled","failed","rejected"}){
                        var invalidReceipt=(await SendBound(new{operation="invoke",actionId=from,inputs=new{n=0,delta=Array.Empty<int>()}}))["requestId"].S();
                        var decideCall=Query("[data-action-request='"+invalidReceipt+"'] [data-accept="+(terminal=="rejected"?"false":"true")+"]");
                        await p.Wait(decideCall);await p.Click(decideCall);
                        if(terminal=="failed")await VerifyJob(host,p,"context",true);
                        if(terminal=="cancelled"){
                            string pendingCtx=model+".jobs.find(j=>j.kind==='context'&&!"+J(observedJobs)+".includes(j.id)&&j.state==='awaiting-approval')";
                            await p.Wait("!!"+pendingCtx,100);
                            var stopJob=(await p.Eval(pendingCtx+".id")).S();
                            observedJobs.Add(stopJob);
                            await p.Eval("request('/home/stop',{job:"+J(stopJob)+"}).then(()=>true)");
                        }
                        var invalidResult=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=from,requestId=invalidReceipt});
                        That(invalidResult["status"].S()==terminal&&invalidResult["value"]==null&&invalidResult["outputs"]==null,"Wrong terminal receipt "+terminal);
                        await SendBound(PairOf(invalidReceipt),true);
                        Console.WriteLine("RECEIPT "+terminal+" no value or link");
                    }
                    var alternateResult=await SendBound(PairOf(alternateTicket));
                    var alternateAction=alternateResult["actionId"].S();
                    That(alternateResult["spec"]!["inputLinks"]!.AsArray().All(pin=>pin!["callNumber"].I()==2),"MCP source metadata");
                    That(initial["value"].I()==-3&&initial["outputs"]!["bonus"].I()==9&&!initial["outputs"]!["active"]!.GetValue<bool>(),"Wrong source result");
                    await SendBound(Link(dir,dir),true);
                    await SendBound(Link(inc,Edge("add","bonus")),true);
                    await SendBound(Link(inc,Edge("add","missing")),true);
                    await SendBound(Link(inc,Edge("add","active",to)),true);
                    var jobs=(await p.Eval(model+".jobs.length")).I();
                    var plan=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=to,preview=Link(inc,dir)});
                    That(plan["valid"]!.GetValue<bool>()&&!plan["executed"]!.GetValue<bool>(),"Missing connection preview");
                    var linked=await SendBound(Link(dir,inc));
                    var keyLinked=linked["actionId"].S();
                    That((await SendBound(Link(inc,dir)))["actionId"].S()==keyLinked&&linked["spec"]!["sessionOnly"]!.GetValue<bool>()&&
                        linked["spec"]!["inputs"]!.AsArray().Single()!["name"].S()=="baseValue"&&(await p.Eval(model+".jobs.length")).I()==jobs,
                        "Non-idempotent, overwrite or execution during binding");
                    await using(var alien=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env))){
                        await alien.Initialize();var hostId=(await alien.Tool("confectory_instances",new{}))["instances"]![0]!["instanceId"].S();
                        await alien.Tool("confectory_connect",new{instanceId=hostId});
                        await alien.Tool("workspace_stage",new{scopeId,projectId=project,action=Link(dir,inc)},true);
                        await alien.Tool("workspace_changes",new{scopeId,projectId=project,actionId=keyLinked},true);
                    }
                    await SendBound(new{operation="invoke",actionId=keyLinked,inputs=new{baseValue=13,add=true}},true);
                    object Bound(int x)=>new{operation="invoke",actionId=keyLinked,inputs=new{baseValue=x}};
                    var final=await Execute(keyLinked,(await SendBound(Bound(13)))["requestId"].S());
                    That(final["value"].I()==4,"Wrong downstream action");
                    var alternateOutput=await Execute(alternateAction,(await SendBound(new{operation="invoke",actionId=alternateAction,inputs=new{baseValue=15}}))["requestId"].S());
                    That(alternateAction!=keyLinked&&alternateOutput["value"].I()==22,"Wrong second result");
                    var guide=(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=keyLinked,example}))["bindings"]!;
                    var remaining=guide["inputs"]!.AsArray().Single()!;
                    var control=remaining["editor"]!.DeepClone();control["field"]="Count";
                    var viewKey=(await SendBound(new{operation="registerView",actionId=keyLinked,example,schema=guide["schema"].S(),title="연결 확인",
                        layout="element-view-card",button="계산",output="Count",controls=new[]{control}}))["viewId"].S();
                    object Redirect(string view,string owner,string variant)=>new{
                        operation="rebindView",actionId=owner,viewId=view,inputActionId=variant,links=Array.Empty<object>()};
                    await SendBound(Redirect(viewKey,keyLinked,from),true);
                    var dry=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=keyLinked,preview=Redirect(viewKey,keyLinked,to)});
                    That(dry["valid"]!.GetValue<bool>()&&!dry.ToJsonString().Contains(ticket),"Stale receipt leaked or release refused");
                    await p.Click(UI("mcp-toggle"));
                    await p.Eval(Inside(Page.OpenAction(example)));await p.Wait(Inside("windows.has("+J(example)+")"));
                    string Pin(string sel)=>Inside(Query("#window-popup "+sel));
                    async Task Hit(string control){
                        var xy=(await p.Eval("(()=>{const frame=document.querySelector('iframe[data-project=shared]'),el="+control+
                            ";el.scrollIntoView({block:'nearest',inline:'nearest'});const a=frame.getBoundingClientRect(),b=el.getBoundingClientRect();return {x:a.x+frame.clientLeft+b.x+b.width/2,y:a.y+frame.clientTop+b.y+b.height/2}})()"))!;
                        await p.PointerClickAt(xy["x"].D(),xy["y"].D());
                    }
                    await p.Eval(Inside("focusPanel(windows.get("+J(example)+"),true);new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(true))))"));
                    await Hit(Inside("windows.get("+J(example)+").menu"));
                    await p.Wait(Pin("[data-private-views]")+"!=null");
                    await Hit(Pin("[data-private-views]"));
                    foreach(var ownerKey in new[]{alternateAction,to,keyLinked}){
                        await p.Wait(Pin("[data-private-edit]")+"?.dataset.privateEdit==="+J(viewKey));
                        await Hit(Pin("[data-private-edit]"));
                        var variantSelector=Pin("[data-pin='$mode']");
                        await p.Wait(variantSelector+"?.options.length===3");
                        var optionText=(await p.Eval(variantSelector+".textContent")).S();
                        That(optionText.Contains("호출 1 · "+identifier+".bonus")&&optionText.Contains("호출 2 · "+identifier+".bonus")&&
                            !optionText.Contains(ticket)&&!optionText.Contains(alternateTicket)&&!optionText.Contains(" = "),"Picker leaked or ambiguous");
                        var wanted=ownerKey==to?"결과 연결 해제":ownerKey==keyLinked?"호출 1 ·":"호출 2 ·";
                        var idx=(await p.Eval("Array.from("+variantSelector+".options).findIndex(o=>o.textContent.includes("+J(wanted)+"))")).I();
                        await p.Fill(variantSelector,idx.ToString());
                        var previous=ownerKey!=to;
                        await p.Wait("!"+Pin("[data-private-apply]")+".disabled");
                        That((await p.Eval(Pin("[data-pin=delta]")+"==null"))!.GetValue<bool>()==previous,"Incorrect visible pins");
                        if(previous)await p.Capture(Path.Combine(tools.Evidence,ownerKey==keyLinked?"helper-linked-ports.png":"helper-alternate.png"));
                        await Hit(Pin("[data-private-apply]"));
                        await p.Wait(Pin("[data-private-open]")+"?.dataset.privateOpen && "+Pin("[data-private-open]")+".dataset.privateOpen!=="+J(viewKey));
                        await SendBound(Redirect(viewKey,ownerKey==keyLinked?to:ownerKey==to?alternateAction:keyLinked,ownerKey),true);
                        viewKey=(await p.Eval(Pin("[data-private-open]")+".dataset.privateOpen")).S();
                        var wireStatus=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=ownerKey});
                        var actualView=wireStatus["views"]!.AsArray().Single()!;
                        That(actualView["viewId"].S()==viewKey&&actualView["controls"]!.AsArray().Count==(previous?1:3),"MCP mismatch");
                        if(previous)That(actualView["inputLinks"]!.AsArray().All(pin=>pin!["callNumber"].I()==(ownerKey==keyLinked?1:2)&&
                            pin["value"]==null&&pin["requestId"]==null),"View disclosed receipt contents or changed identity");
                    }
                    await p.Eval(Inside("closeWindowPopup()"));
                    await p.Click(UI("mcp-toggle"));
                    Console.WriteLine("DISTINCT approvals 2 then 1, Measure.bonus/active 7,true vs 9,false, Adjust 22 vs 4. Selected 2 / manual / 1 without disclosing receipts.");
                    Console.WriteLine("MODE Owner pointer released and reselected Measure.bonus/active on Adjust, same Action IDs. Foreign root and stale handle rejected.");
                    await SendBound(new{operation="requestChat",actionId=keyLinked,title="연결 계산",button="계산",result="결과",controls=new[]{remaining["chat"]!.DeepClone()}});
                    await p.Click(UI("mcp-toggle"));await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
                    string approve=Query("[data-chat-command=approve-panel]");
                    await p.Wait(approve,120);await p.Wait(UI("chat-tool")+".textContent.includes('호출 1 · "+identifier+".active')");
                    await p.PointerClick(approve);await p.Fill(Query("[data-chat-field=baseValue]"),"17");
                    await p.PointerClick(Query("[data-chat-command=invoke]"));await Job(host,p,"context");
                    await p.Wait(Query("[data-chat-result]")+"?.textContent.includes('8')");
                    await p.Hover(Query("[data-chat-result]"));
                    await p.Capture(Path.Combine(tools.Evidence,"helper-result-chat.png"));
                    await p.Fill(UI("helper-chat-input"),"only-draft");
                    await p.PointerClick(Shelf("open"));await p.Wait(Shelf("name"));
                    await p.Fill(Shelf("name"),"새 결과 계산");await p.Fill(Shelf("editor"),viewKey);
                    await p.PointerClick(Shelf("store"));await p.Hover(Shelf("confirm"));
                    await p.Capture(Path.Combine(tools.Evidence,"helper-wire-store.png"));
                    await p.PointerClick(Shelf("confirm"));await p.Wait(Shelf("pick")+"?.options.length===2");
                    var toolId=(await p.Eval(Shelf("pick")+".options[1].value")).S();
                    Console.WriteLine("WIRE stored declaration via Home");
                    await p.Click(UI("helper-panel-close"));await p.Click(UI("mcp-toggle"));
                    await OpenPrivateDocument(p,example,viewKey);
                    var box=Query("[data-helper-object='"+example+"']");
                    await p.Wait(Inside(box+"?.querySelectorAll('[data-result-input]').length===2"));
                    await p.Click(Inside(box+".querySelector('[data-helper-run]')"));await Job(host,p,"context");
                    await p.Wait(Inside(box+".textContent.includes('반환값 -7')"));
                    await p.Eval(Inside(box+".querySelector('[data-helper-apply]').scrollIntoView({block:'nearest'})"));
                    await p.Capture(Path.Combine(tools.Evidence,"helper-result-view.png"));
                    await p.Click(Inside(box+".querySelector('[data-helper-apply]')"));
                    var local="documents.get("+J(example)+").fields.get('Count')";
                    await p.Wait(Inside(local+".dirty&&"+local+".input.value==='-7'"));
                    That(Frames(store).Count==4&&await p.Eval(Inside(text+".input.value==='return 987654;'")) is {} kept&&kept.GetValue<bool>(),"Draft changed");
                    Console.WriteLine("LINK Measure(2,[9,-5,9]) -> -3, bonus 9, active false. Adjust(headless 13/chat 17/field 2) -> 4/8/-7. Duplicate, type, pending, foreign, overwrite refused.");
                    await p.Eval(Inside(Page.OpenAction(example)));
                    await p.Click(Inside(local+".save"));await p.Wait(model+".info.revision===5");
                    await SendBound(Bound(9),true);await SendBound(Link(dir,inc),true);
                    That(Frames(store).Count==5,"Unexpected writes");
                    revisionExpected=5;
                    var dataOnlyCode=await Fingerprint(host,p);
                    That(dataOnlyCode.SequenceEqual(gameCode)&&host.ViewBuildTiming().Last()["compiled"].I()==0,"Changing Count recompiled code");
                    Console.WriteLine("WIRE r4 to r5 data Save, verified identical DLLs, compiler/link count 0");
                    await host.GracefulQuit();
                    var folder=Directory.EnumerateDirectories(instances,"tools-v1-*").Single();
                    var key=new RevisionTarget("personal","tools");
                    var oldEntries=new List<string>();
                    using(var stream=File.Open(Path.Combine(folder,"confirmed.journal"),FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                        var state=new RevisionJournal(stream,false,"personal-helper-tools-v1/"+Path.GetFileName(folder)["tools-v1-".Length..],
                            new Dictionary<RevisionTarget,RevisionValue>{{key,new(0,System.Text.Json.JsonSerializer.SerializeToElement(Array.Empty<object>()))}},
                            (t,v)=>t==key,()=>{},recoverIncompleteTail:false);
                        var raw=state.Get(key).Value.GetRawText();
                        var saved=JsonNode.Parse(raw)![0]!;
                        That(saved["wiring"]!["calls"]!.AsArray().Count==1&&saved["wiring"]!["ports"]!.AsArray().Count==2&&
                            saved["wiring"]!["ports"]!.AsArray().All(x=>x!.AsObject().Count==4&&x["call"].I()==0)&&
                            !new[]{viewKey,ticket,alternateTicket,alternateAction,"callNumber",from,to,keyLinked,scopeId,secret,"987654","only-draft","requestId","actionId","\"value\"","[9,-5,9]"}.Any(raw.Contains),
                            "Wrong static mapping or private shelf leakage");
                        // Historical declarations only in this transient shelf, through its normal journal.
                        var rows=JsonNode.Parse(raw)!.AsArray();
                        foreach(string change in new[]{"signature","provider","port","type"}){
                            var copy=saved.DeepClone();
                            var staleId=Guid.NewGuid().ToString("N");oldEntries.Add(staleId);
                            copy["id"]=staleId;copy["name"]="old-"+change;
                            if(change=="port"||change=="type")
                                copy["wiring"]!["ports"]![0]![change=="port"?"source":"type"]=change=="port"?"removed":"string";
                            else copy["wiring"]!["calls"]![0]![change]=change=="provider"?"Other.Package::Missing":"old signature";
                            rows.Add(copy);
                        }
                        state.Commit(Guid.NewGuid(),"owner",[new(key,state.Get(key).Version,System.Text.Json.JsonSerializer.SerializeToElement(rows))]);
                    }
                    Console.WriteLine("WIRE verified on-disk declaration, one source call and two named ports, no previous receipts or inputs");
                    await using var restarted=await StartHome(config,environment:env);
                    await using var fresh=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
                    await fresh.Initialize();
                    var engines2=await fresh.Tool("confectory_instances",new{});
                    await fresh.Tool("confectory_connect",new{instanceId=engines2["instances"]![0]!["instanceId"].S()});
                    await using var page=await Owner(restarted);
                    await page.Viewport(1440,1020);
                    await page.Click(UI("mcp-toggle"));await page.Wait(model+".mcpState!=null");
                    That(!(await page.Eval(model+".mcpState.active"))!.GetValue<bool>(),"Scope inherited");
                    await page.Click(UI("mcp-readonly"));await page.Click(UI("mcp-share-status"));await page.Click(UI("mcp-actions"));
                    await page.PointerClick(UI("mcp-context-list"));
                    await page.Wait(model+".contextChoices?.some(c=>c.function==="+J(identifier)+")");
                    var i=(await page.Eval(model+".contextChoices.findIndex(c=>c.function==="+J(identifier)+")")).I();
                    await page.Fill(UI("mcp-context"),i.ToString());
                    await page.Wait(second);await page.PointerClick(second);
                    await page.PointerClick(UI("mcp-grant"));await page.Wait(model+".mcpState.additional?.length===1");
                    var freshId=(await fresh.Tool("confectory_status",new{}))["scope"]!["id"].S();
                    Task<JsonNode> OfferAgain(object action,bool err=false)=>fresh.Tool("workspace_stage",new{scopeId=freshId,projectId=project,action},err);
                    await OfferAgain(Bound(123),true);
                    var code=(await OfferAgain(new{operation="requestPair"}))["pairCode"].S();
                    Task<JsonNode> InspectPair()=>fresh.Tool("workspace_changes",new{scopeId=freshId,projectId=project,pairCode=code});
                    await page.Click(UI("helper-toggle"));await page.Click(UI("helper-start"));
                    await page.Wait(model+".helperState?.state==='ready'",120);
                    await page.Wait(Shelf("open"));await page.PointerClick(Shelf("open"));
                    await page.Wait(Shelf("pick")+"?.options.length===6");
                    await page.Fill(Shelf("pick"),toolId);await page.Fill(Shelf("code"),code);
                    async Task Share(){
                        await page.PointerClick(Shelf("share-wiring"));await page.PointerClick(Shelf("confirm"));
                    }
                    await Share();await page.Wait(UI("tool-library")+".textContent.includes('연결 거부')");
                    That((await InspectPair())["wiring"]==null,"Disclosure before a new Build");
                    var freshCode=await Fingerprint(restarted,page);
                    // This token-authenticated test host lacks the paired owner's private compiler cache.
                    That(gameCode.SequenceEqual(freshCode),"Different code after independent cold restart");
                    Console.WriteLine("WIRE new non-paired host, first build after restart = "+restarted.ViewBuildTiming().Last()["compiled"].I());
                    foreach(var staleId in oldEntries){
                        await page.Fill(Shelf("pick"),staleId);await page.Fill(Shelf("code"),code);
                        await Share();await page.Wait(UI("tool-library")+".textContent.includes('연결 거부')");
                        That((await InspectPair())["wiring"]==null,"Stale source or obsolete port shared");
                    }
                    Console.WriteLine("WIRE obsolete source ABI, missing provider, deleted output and wrong input type refused before disclosure");
                    await page.Fill(Shelf("pick"),toolId);await page.Fill(Shelf("code"),code);
                    await Share();await page.Wait(UI("tool-library")+".textContent.includes('명세 전달 완료')");
                    var pair=await InspectPair();
                    var routePlan=pair["wiring"]!;
                    var routes=routePlan["routes"]!;
                    That(pair["tools"]!.AsArray().Count==0&&routes["calls"]!.AsArray().Count==1&&routes["ports"]!.AsArray().Count==2&&
                        !new[]{"\"requestId\":","\"value\":","only-draft",ticket,viewKey,toolId}.Any(routePlan.ToJsonString().Contains),"Private plan leaked");
                    await page.PointerClick(Shelf("match-wiring"));await page.Wait(UI("tool-library")+".textContent.includes('일치하는 새 호출이 없습니다')");
                    await using(var other=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env))){
                        await other.Initialize();await other.Tool("confectory_connect",new{instanceId=engines2["instances"]![0]!["instanceId"].S()});
                        await other.Tool("workspace_changes",new{scopeId=freshId,projectId=project,pairCode=code},true);
                        var alt=(await other.Tool("workspace_stage",new{scopeId=freshId,projectId=project,action=new{operation="requestPair"}}))["pairCode"].S();
                        That((await other.Tool("workspace_changes",new{scopeId=freshId,projectId=project,pairCode=alt}))["wiring"]==null,"Other client read routePlan");
                    }
                    var current=(await fresh.Tool("workspace_changes",new{scopeId=freshId,projectId=project,contextAction=true}))["choices"]!.AsArray();
                    async Task<string> Pick(JsonNode ep){
                        var contract=current.Single(c=>new[]{"owner","provider","function","signature"}.All(k=>ep[k].S()==c![k].S()))!;
                        return (await OfferAgain(OfferFor(contract)))["actionId"].S();
                    }
                    string producer=await Pick(routes["calls"]![0]!),consumer=await Pick(routePlan["destination"]!);
                    object Route(string receipt)=>new{operation="linkInputs",actionId=consumer,links=routes["ports"]!.AsArray().Select(
                        x=>new{input=x!["input"].S(),actionId=producer,requestId=receipt,source=x["source"].S()}).ToArray()};
                    await OfferAgain(Route(ticket),true);
                    var anotherFresh=(await OfferAgain(new{operation="invoke",actionId=producer,inputs=new{n=2,delta=new[]{9,-5,9}}}))["requestId"].S();
                    var freshTicket=(await OfferAgain(new{operation="invoke",actionId=producer,inputs=new{n=4,delta=new[]{3,1,3}}}))["requestId"].S();
                    await OfferAgain(Route(freshTicket),true);
                    var approval=Query("[data-action-request='"+freshTicket+"'] [data-accept=true]");
                    await page.Click(UI("helper-panel-close"));await page.Click(UI("mcp-toggle"));
                    var otherApprove=Query("[data-action-request='"+anotherFresh+"'] [data-accept=true]");
                    await page.Wait(otherApprove);await page.Click(otherApprove);await Job(restarted,page,"context");
                    await OfferAgain(Route(anotherFresh));
                    await page.Wait(approval);await page.Click(approval);await Job(restarted,page,"context");
                    await OfferAgain(new{operation="linkInputs",actionId=consumer,links=new[]{new{input="delta",actionId=producer,requestId=freshTicket,source="$return"},
                        new{input="add",actionId=producer,requestId=freshTicket,source="active"}}});
                    var freshAction=(await OfferAgain(Route(freshTicket)))["actionId"].S();
                    await page.Click(UI("mcp-toggle"));await page.Click(UI("helper-toggle"));
                    if(!(await page.Eval("!!"+Shelf("pick")))!.GetValue<bool>()){
                        await page.PointerClick(Shelf("open"));await page.Wait(Shelf("pick")+"?.options.length===6");
                    }
                    await page.Fill(Shelf("pick"),toolId);await page.Fill(Shelf("code"),code);
                    await page.PointerClick(Shelf("match-wiring"));await page.Wait(Shelf("restore"));
                    var restoreChoices="Array.from(document.querySelectorAll('[data-shelf=restore]'))";
                    var restoredText=(await page.Eval(UI("tool-library")+".textContent")).S();
                    That((await page.Eval(restoreChoices+".length")).I()==2&&restoredText.Contains("호출 1 · "+identifier+".bonus")&&
                        restoredText.Contains("호출 2 · "+identifier+".bonus")&&!restoredText.Contains(freshTicket)&&
                        !restoredText.Contains("bonus = "),"Wrong port, ambiguous label or private receipt");
                    await page.PointerClick(restoreChoices+".find(el=>el.textContent.includes('호출 2 결과'))");await page.Hover(Shelf("confirm"));
                    await page.Capture(Path.Combine(tools.Evidence,"helper-wire-review.png"));
                    await page.PointerClick(Shelf("confirm"));await page.Wait(model+".chatTool?.chat?.actor==='chief'");
                    var bound=(await InspectPair())["tools"]!.AsArray().Single()!;
                    That(bound["toolId"].S()==toolId&&bound["actionId"].S()!=freshAction&&bound["actionId"].S()!=keyLinked&&
                        (await InspectPair())["wiring"]==null,"Wrong restoration identity");
                    var newId=bound["actionId"].S();
                    var detail=await fresh.Tool("workspace_changes",new{scopeId=freshId,projectId=project,actionId=newId});
                    var newView=detail["views"]!.AsArray().Single()!["viewId"].S();
                    That(newView!=viewKey&&detail["chat"]!["snapshot"]==null&&!detail.ToJsonString().Contains("only-draft"),"Old UI input retained");
                    await page.Wait(UI("chat-tool")+".textContent.includes('호출 2 · "+identifier+".active')");
                    await page.Fill(Query("[data-chat-field=baseValue]"),"12");
                    await page.PointerClick(Query("[data-chat-command=invoke]"));await Job(restarted,page,"context");
                    await page.Wait(Query("[data-chat-result]")+"?.textContent.includes('결과 19')");
                    await page.Hover(Query("[data-chat-result]"));await page.Capture(Path.Combine(tools.Evidence,"helper-wire-chat.png"));
                    await page.Click(UI("helper-panel-close"));await page.Click(UI("mcp-toggle"));
                    await OpenPrivateDocument(page,example,newView);
                    await page.Wait(Inside(box+"?.querySelectorAll('[data-result-input]').length===2"));
                    await page.Click(Inside(box+".querySelector('[data-helper-run]')"));await Job(restarted,page,"context");
                    await page.Wait(Inside(box+".textContent.includes('반환값 0')"));
                    await page.Capture(Path.Combine(tools.Evidence,"helper-wire-editor.png"));
                    await page.Click(UI("mcp-toggle"));await page.Click(UI("mcp-revoke"));await page.Wait("!"+model+".mcpState.active");
                    await fresh.Tool("workspace_changes",new{scopeId=freshId,projectId=project,actionId=newId},true);
                    await page.Click(UI("mcp-share-status"));await page.Click(UI("mcp-actions"));
                    await page.PointerClick(UI("mcp-context-list"));
                    await page.Wait(model+".contextChoices?.some(c=>c.function==="+J(identifier)+")");
                    await page.Fill(UI("mcp-context"),(await page.Eval(model+".contextChoices.findIndex(c=>c.function==="+J(identifier)+")")).I().ToString());
                    await page.Wait(second);await page.PointerClick(second);
                    await page.Fill(UI("mcp-minutes"),"1");
                    var grantTime=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    await page.PointerClick(UI("mcp-grant"));await page.Wait(model+".mcpState.additional?.length===1");
                    var expiringScope=(await fresh.Tool("confectory_status",new{}))["scope"]!;
                    freshId=expiringScope["id"].S();
                    var deadline=expiringScope["expiresAt"]!.GetValue<long>();
                    That(deadline-grantTime is >=60000 and <65000,"Wrong expiry");
                    await page.Click(UI("build"));await Job(restarted,page,"build");
                    producer=await Pick(routes["calls"]![0]!);consumer=await Pick(routePlan["destination"]!);
                    var lastCall=await OfferAgain(new{operation="invoke",actionId=producer,inputs=new{n=4,delta=new[]{3,1,3}}});
                    That(lastCall["callNumber"].I()==1,"Scope counter leaked");
                    var lastReq=lastCall["requestId"].S();
                    var acceptLast=Query("[data-action-request='"+lastReq+"'] [data-accept=true]");
                    await page.Wait(acceptLast);await page.Click(acceptLast);await Job(restarted,page,"context");
                    var expiresAction=(await OfferAgain(Route(lastReq)))["actionId"].S();
                    long until=deadline-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    That(until>0,"Scope expired before completed binding");
                    await Task.Delay((int)until+100);
                    await OfferAgain(Route(lastReq),true);
                    await OfferAgain(new{operation="invoke",actionId=expiresAction,inputs=new{baseValue=5}},true);
                    await fresh.Tool("workspace_changes",new{scopeId=freshId,projectId=project,actionId=producer,requestId=lastReq},true);
                    Console.WriteLine("EXPIRE completed receipt, link and derived invocation unavailable after real scope expiry, elapsed ms "+(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-grantTime));
                    That(Frames(store).Count==5,"Restoration changed project");
                    Console.WriteLine("WIRE fresh signature, client, grant and Build. Old/pending/wrong port refused, 7/true -> chat 19, object 0; no inherited input, no extra commits, revoked.");
                    Same(source,original);pass("Exact completed call to multiple Action, chat and editor inputs, owner Save invalidates linked results");
                    }
                    await TestBindings();
                    return;
                }
                Console.WriteLine("EXPR blank schema r1, four-part declaration r2, body only r3, exact inputs + ordered named outputs, stale/unsupported rejected");
                await p.Click(UI("build"));await Job(host,p,"build");
                var choice=(await Summary(change))[0]!["actionOptions"]!.AsArray().Single()!;
                That(choice["outputs"]!.AsArray().Count==2&&choice["signature"].S()==signature,"Output contract changed");
                Task<JsonNode> Act(object action,bool fail=false)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action},fail);
                var tool=(await Act(new{operation="register",task=change,revision=3,target,owner=identifier,function=identifier,provider=body}))["actionId"].S();
                if(arrays){
                    That(info["parameters"]![1]!["collection"]!["ordered"]!.GetValue<bool>(),"No ordered pin");
                    foreach(object? wrong in new object?[]{null,-5,new[]{true},new[]{"2"},new[]{2147483648L},new[]{1.2},new[]{new[]{1}},new int[129],
                        new[]{new Dictionary<string,string>{{"$ref",example}}}})
                        await Act(new{operation="invoke",actionId=tool,inputs=new{delta=wrong,n=2}},true);
                    await Act(new{operation="invoke",actionId=tool,inputs=new{n=2}},true);
                    Console.WriteLine("ARRAY rejected missing/null, scalar, bool, text, overflow, fraction, nested, reference masquerade, 129 items");
                }
                var invoke=new{operation="invoke",actionId=tool,inputs=new{delta=arrays?(object)new[]{9,-5,9}:-5,n=2}};
                var call=(await Act(invoke))["requestId"].S();
                string Q(string sel)=>"document.querySelector("+J(sel)+")";
                var accept=Q("[data-action-request='"+call+"'] [data-accept=true]");
                await p.Wait(accept);await p.Click(accept);await Job(host,p,"context");
                var done=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,requestId=call});
                That(done["value"].I()==-3&&done["outputs"]!["bonus"].I()==9&&!done["outputs"]!["active"]!.GetValue<bool>(),"Wrong output bundle");
                Console.WriteLine(arrays?"ARRAY Measure(2,[9,-5,9]) = -3, bonus 9, active false":"EXPR approved headless Measure(2,-5) = -3, bonus 9, active false");
                var fields=(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,example}))["bindings"]!;
                var binding=fields["inputs"]!.AsArray();
                var controls=binding.Select(pin=>pin!["editor"]!.DeepClone()).ToArray();
                controls.Single(c=>c["name"].S()=="n")["field"]="Count";
                var sumPin=new{source="$return",label="합계"};
                var bonusPin=new{source="bonus",label="가산"};
                object Panel(object readouts)=>new{operation="requestChat",actionId=tool,title="확인",button="계산",result="판정",resultSource="active",
                    controls=binding.Select(pin=>pin!["chat"]!.DeepClone()).ToArray(),readouts};
                foreach(var invalid in new object[]{new[]{bonusPin,bonusPin},new[]{bonusPin with{source="active"}},
                    new[]{bonusPin with{source="Bonus"}},new[]{new{source="bonus",label="가산",field="Count"}},Array.Empty<object>()})
                    await Act(Panel(invalid),true);
                var editor=(await Act(new{operation="registerView",actionId=tool,example,schema=fields["schema"].S(),title="계산",layout=workshop?"base-ui-grid":"element-view-card",
                    button="계산",output="Count",resultSource="bonus",controls,readouts=new[]{sumPin with{label="기본값"}}}))["viewId"].S();
                if(workshop){
                    await Workshop(host,p,Job,client,instances,scopeId,tool,editor,example,store);
                    var declaration=new{scopeId,projectId=project,revision=3,name="Dashboard",title="공유 계산기",
                        @object=example,schema=fields["schema"].S(),renderer="base-ui-grid",actionId=tool,viewId=editor};
                    const string stageView="workspace_stage_view";
                    await client.Tool(stageView,declaration with{viewId=tool},true);
                    await client.Tool(stageView,declaration with{renderer="element-view-card"},true);
                    var queued=(await client.Tool(stageView,declaration))["task"].S();
                    await Review(queued);
                    var detail=(await p.Eval(UI("worker-group-review")+".textContent")).S();
                    That(detail.Contains(identifier)&&detail.Contains("Count")&&detail.Contains("bonus")&&
                        !detail.Contains(editor)&&!detail.Contains(tool)&&Frames(store).Count==3,"Unexpected review "+detail);
                    await p.PointerClick(UI("worker-approve"));await p.Wait(model+".info.revision===4");revisionExpected=4;
                    var journalText=File.ReadAllText(Path.Combine(store,"confirmed.journal"));
                    foreach(var hidden in new[]{editor,tool,call,"기본값","987654"})
                        That(!journalText.Contains(hidden),"Private state serialized in View");
                    await Act(invoke,true);
                    await host.GracefulQuit();
                    Console.WriteLine("WORKSHOP r4 inert project View reviewed, exact bindings, no private state");
                    await using var nextHost=await StartHome(config,environment:env);
                    await using var ui=await Owner(nextHost);
                    string[] sensitive=[secret,scopeId,tool,editor,call,"987654","Blank.Panel","First","기본값"];
                    if(!binary){
                        await ExportLocalEditor(ui,sensitive);
                        await ui.Click(UI("resolution-close"));
                    }
                    await ReopenWorkshop(nextHost,ui,Job,instances,ns+"Dashboard",identifier,example,target,tool);
                    if(binary){
                        Console.WriteLine("TRANSFER published "+nextHost.ActionTiming().Last()["publication"]);
                        await ui.Click(UI("mcp-toggle"));
                        await ExportLocalEditor(ui,sensitive,true);
                    }
                    Same(source,original);
                    pass("Shared workshop commands, private adoption, chat review, Finder and revocation");
                    return;
                }
                await Act(Panel(new[]{bonusPin,sumPin}));
                if((await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
                var approve=Q("[data-chat-command=approve-panel]");
                await p.Wait(approve,120);await p.Wait(Q("[data-panel-impact]")+"?.textContent.includes('표시 전용 가산 ← bonus (int)')");
                await p.Click(approve);await p.Wait(Q("[data-chat-field=n]"));
                await p.Fill(Q("[data-chat-field=n]"),"5");
                if(arrays){
                    string list=Q("[data-chat-field=delta]");
                    await FillOrderedValues(p,list,false,9,-5);
                    string first=list+".querySelector('input')";
                    await p.Fill(first,"2147483648");await p.PointerClick(Q("[data-chat-command=publish]"));
                    await p.Wait(Q("[data-chat-feedback]")+".textContent.includes('32비트')");
                    That((await ChatState())["snapshot"]==null,"Invalid draft published");
                    await p.Fill(first,"9");
                    await p.Capture(Path.Combine(tools.Evidence,"chat-values.png"));
                }else await p.Fill(Q("[data-chat-field=delta]"),"-5");
                await p.PointerClick(Q("[data-chat-command=invoke]"));await Job(host,p,"context");
                await p.Wait(Q("[data-chat-result]")+"?.textContent.includes('[active] false')");
                await p.Wait(Q("[data-chat-result]")+"?.textContent.includes('가산 [bonus] 15') && "+Q("[data-chat-result]")+"?.textContent.includes('합계 [$return] 0')");
                var snapshot=(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool}))["chat"]!["snapshot"]!["invocation"]!;
                That(snapshot["outputs"]==null&&!snapshot["value"]!.GetValue<bool>()&&snapshot["readouts"]![0]!["value"].I()==15&&
                    snapshot["readouts"]![1]!["value"].I()==0,"Chat selection or order changed");
                await p.Hover(Q("[data-chat-result]"));
                await p.Wait("(()=>{const e="+Q("[data-chat-result]")+",b=e.getBoundingClientRect();return b.height>0&&e.contains(document.elementFromPoint(b.x+b.width/2,b.y+b.height/2))})()");
                await p.Capture(Path.Combine(tools.Evidence,"helper-readouts.png"));
                async Task<JsonNode> ChatState()=>(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool}))["chat"]!;
                await p.Viewport(1360,920);
                var paired=await ChatState();
                object Placement(string label,int menuVersion)=>new{operation="requestMenu",actionId=tool,viewId=editor,label,
                    binding=paired["binding"].S(),version=paired["version"].I(),menuVersion};
                var found=await client.Tool("workspace_changes",new{scopeId,projectId=project,example,query="계산",target});
                That(found["matches"]!.AsArray().Any(x=>x!["actionId"].S()==tool&&x["views"]!.AsArray().Any(v=>v!["viewId"].S()==editor)),
                    "Private command source not discoverable");
                var menuPlan=Placement("처음 제안",0);
                var check=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,preview=menuPlan});
                That(check["valid"]!.GetValue<bool>()&&(await ChatState())["proposedMenu"]==null,"Menu preflight changed chat");
                await Act(menuPlan);await Act(menuPlan,true);
                var reviewMenu=Q("[data-object-menu]");
                await p.Wait(reviewMenu+"?.textContent.includes('처음 제안')");
                await p.PointerClick(Q("[data-chat-command=decline-menu]"));
                await p.Wait(reviewMenu+"?.hidden");
                That((await ChatState())["menu"]==null,"Rejected menu activated");
                await Act(Placement("이 객체 계산",2));
                var approveMenu=Q("[data-chat-command=approve-menu]");
                await p.Wait(approveMenu);await p.PointerClick(approveMenu);
                await p.Wait(Q("[data-chat-command=revoke-menu]"));
                await p.Fill(Q("[data-chat-field=n]"),"987654");
                if(arrays)await p.Fill(Q("[data-chat-field=delta]")+".querySelector('input')","77");
                await Act(Placement("확정값 계산",4));
                await p.Wait(reviewMenu+"?.textContent.includes('확정값 계산')");
                That((await ChatState())["menu"]!["label"].S()=="이 객체 계산","Unapproved replacement");
                await p.Hover(approveMenu);await p.Capture(Path.Combine(tools.Evidence,"helper-menu-review.png"));
                await p.PointerClick(approveMenu);await p.Wait("!"+approveMenu);
                var oldPlacement=Placement("이전 창",6);
                editor=(await Act(new{operation="rebindView",actionId=tool,viewId=editor,links=Array.Empty<object>(),readouts=new[]{sumPin}}))["viewId"].S();
                await p.Wait(reviewMenu+"?.hidden");
                That((await ChatState())["menu"]==null,"Menu approval followed editor replacement");
                await Act(oldPlacement,true);
                await Act(Placement("확정값 계산",7));await p.Wait(approveMenu);
                await p.Wait(reviewMenu+"?.textContent.includes('표시 전용 합계')");
                await p.PointerClick(approveMenu);await p.Wait("!"+approveMenu);
                Console.WriteLine("MENU edited readout invalidated placement, approved again with new editor");
                await p.Click(UI("helper-panel-close"));
                await p.Fill(Inside(Q("#catalog-search")),example);
                var finderCommand=Q("[data-context-for='"+example+"']");
                await p.Wait(Inside("!!"+finderCommand));await p.Click(Inside(finderCommand));
                var personal=Q("[data-personal-menu='"+editor+"']");
                await p.Wait(Inside(personal+"?.textContent.includes('확정값 계산')"));
                await p.Wait(Inside("(()=>{const e="+personal+",b=e.getBoundingClientRect();return b.height>0&&e.contains(document.elementFromPoint(b.x+b.width/2,b.y+b.height/2))})()"));
                await p.Capture(Path.Combine(tools.Evidence,"helper-finder-menu.png"));
                var center=(await p.Eval("(()=>{const frame=document.querySelector('iframe[data-project=shared]'),el="+Inside(personal)+
                    ";const a=frame.getBoundingClientRect(),b=el.getBoundingClientRect();return {x:a.x+frame.clientLeft+b.x+b.width/2,y:a.y+frame.clientTop+b.y+b.height/2}})()"))!;
                await p.PointerClickAt(center["x"].D(),center["y"].D());
                var obj=Q("[data-helper-object='"+example+"']");
                await p.Wait(Inside(obj+"!=null"));
                var deltaInput=Inside(obj+".querySelector('[data-helper-input=delta]')");
                if(arrays){
                    await FillOrderedValues(p,deltaInput,true,9,-5);
                    await p.Capture(Path.Combine(tools.Evidence,"object-values.png"));
                }else await p.Fill(deltaInput,"-5");
                await p.Click(Inside(obj+".querySelector('[data-review-chat]')"));
                var importButton=Q("[data-import-inputs]");
                await p.Wait(importButton);await p.Wait(Q("[data-chat-field=n]")+".value==='987654'");
                await p.Capture(Path.Combine(tools.Evidence,"helper-input-review.png"));
                await p.PointerClick(importButton);await p.Wait(Q("[data-chat-field=n]")+".value==='2'");
                if(arrays)await p.Wait("Array.from("+Q("[data-chat-field=delta]")+".querySelectorAll('input'),e=>e.value).join(',')==='9,-5,9'");
                else await p.Wait(Q("[data-chat-field=delta]")+".value==='-5'");
                That((await ChatState())["snapshot"]!["inputs"]!["n"].I()==5&&Frames(store).Count==3&&
                    (await p.Eval(model+".jobs.length")).I()==3,"Local handoff leaked, ran or saved");
                await p.PointerClick(Q("[data-chat-command=publish]"));
                await p.Wait(Q("[data-chat-result]")+"?.textContent.includes('n = 2')");
                var posted=(await ChatState())["snapshot"]!;
                That(posted["inputs"]!["n"].I()==2&&posted["invocation"]==null&&
                    posted["inputs"]!["delta"]!.ToJsonString()==(arrays?"[9,-5,9]":"-5"),"Explicit input publication failed");
                await p.Click(UI("helper-panel-close"));await p.Viewport(820,860);
                Console.WriteLine("MENU discovery, dry run, decline, stale edit refused, approved replacement, Finder, typed private copy. Published n=5 until explicit share of n=2.");
                await p.Click(Inside(obj+".querySelector('[data-helper-run]')"));await Job(host,p,"context");
                await p.Wait(Inside(obj+".textContent.includes('bonus · 반환값 9')"));
                await p.Wait(Inside(obj+".textContent.includes('합계 [$return] -3')&&!"+obj+".textContent.includes('[active]')"));
                await p.Wait(Inside("(()=>{const e="+obj+".querySelector('[data-helper-result]');e.scrollIntoView({block:'center',inline:'nearest'});const b=e.getBoundingClientRect();return b.height>0&&e.contains(document.elementFromPoint(b.x+b.width/2,b.y+b.height/2))})()"));
                await p.Capture(Path.Combine(tools.Evidence,"helper-object-readouts.png"));
                await p.Click(Inside(obj+".querySelector('[data-helper-apply]')"));
                var count="documents.get("+J(example)+").fields.get('Count')";
                await p.Wait(Inside(count+".dirty&&"+count+".input.value==='9'"));
                await p.Click(UI("helper-toggle"));
                var revokeMenu=Q("[data-chat-command=revoke-menu]");
                await p.Wait(revokeMenu);await p.PointerClick(revokeMenu);await p.Wait("!"+revokeMenu);
                await p.Click(UI("helper-panel-close"));
                await p.Click(Inside(obj+".querySelector('[data-review-chat]')"));
                await p.Wait(Inside(obj+".textContent.includes('요청 거부')"));
                That((await ChatState())["menu"]==null,"Menu still active");
                Console.WriteLine("MENU revoked. Open window refused stale handoff. Independent View retained.");
                That(Frames(store).Count==3,"View auto-saved");
                Console.WriteLine("EXPR approved chat active=false bonus=15 return=0, object bonus=9 return=-3 no active, Count draft only");
                var changeFields=(await client.Descriptor("workspace_changes"))["inputSchema"]!["properties"]!;
                var actionChoices=(await client.Descriptor("workspace_stage"))["inputSchema"]!["properties"]!["action"]!["oneOf"]!.AsArray();
                That(changeFields["viewId"]!=null&&actionChoices.Any(o=>o!["properties"]!["operation"]!["const"]!.GetValue<string>()=="invokeView"),
                    "Missing MCP call descriptor");
                var viewPlan=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,example,viewId=editor});
                var command=viewPlan["action"]!.AsObject();
                var pin=viewPlan["source"]!["pins"]!.AsArray().Single()!;
                var manual=viewPlan["manual"]!.AsArray().Single()!;
                That(command["operation"].S()=="invokeView"&&pin["field"].S()=="Count"&&pin["name"].S()=="n"&&
                    pin["value"]==null&&manual["name"].S()=="delta"&&manual["schema"]!["type"].S()==(arrays?"array":"integer")&&
                    command["inputs"]!.AsObject().Count==0&&!viewPlan.ToJsonString().Contains("987654"),"Wrong object contract");
                command["inputs"]!["delta"]=arrays?JsonNode.Parse("[1,-1]"):JsonValue.Create(-1);
                Task<JsonNode> PreviewCall(object preview)=>client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,preview});
                foreach(string failure in new[]{"override","missing","wrongType","oldVersion","wrongId","wrongRevision","extra"}){
                    var bad=command.DeepClone();
                    switch(failure){
                        case "override":bad["inputs"]!["n"]=9;break;
                        case "missing":bad["inputs"]!.AsObject().Remove("delta");break;
                        case "wrongType":bad["inputs"]!["delta"]=true;break;
                        case "oldVersion":bad["versions"]!["n"]=pin["version"].I()+1;break;
                        case "wrongId":bad["objectId"]=body;break;
                        case "wrongRevision":bad["revision"]=2;break;
                        case "extra":bad["write"]=true;break;
                    }
                    That(!(await PreviewCall(bad))["valid"]!.GetValue<bool>(),"Bad view call "+failure);
                    await Act(bad,true);
                }
                var previewCall=await PreviewCall(command);
                That(previewCall["valid"]!.GetValue<bool>()&&!previewCall["executed"]!.GetValue<bool>()&&
                    previewCall["impact"]!["viewSource"]!["objectId"].S()==example&&previewCall["impact"]!["inputs"]![0]!["value"]==null,
                    "Preview executed or disclosed state");
                var request=(await Act(command))["requestId"].S();
                Task<JsonNode> Receipt(string requestId)=>client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,requestId});
                await using(var guest=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env))){
                    await guest.Initialize();await guest.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
                    await guest.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,example,viewId=editor},true);
                    await guest.Tool("workspace_stage",new{scopeId,projectId=project,action=Placement("금지",10)},true);
                    await guest.Tool("workspace_stage",new{scopeId,projectId=project,action=command},true);
                    await guest.Tool("workspace_changes",new{scopeId,projectId=project,actionId=tool,requestId=request},true);
                }
                string Row(string key)=>"[data-action-request='"+key+"']";
                if(!(await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                var provenance=Q(Row(request)+" [data-view-source='"+editor+"']");
                await p.Wait(provenance+"?.textContent.includes("+J(example)+") && "+provenance+".textContent.includes('n ← 확정 Count v')");
                That((await Receipt(request))["status"].S()=="pending"&&(await p.Eval(model+".jobs.length")).I()==4,
                    "Preflight or submission caused automatic execution");
                await p.Click(Q(Row(request)+" [data-accept=false]"));
                await p.Wait(Q(Row(request))+"?.textContent.includes('rejected')");
                That((await Receipt(request))["status"].S()=="rejected","Owner rejection ignored");
                var accepted=(await Act(command))["requestId"].S();
                var allow=Q(Row(accepted)+" [data-accept=true]");
                await p.Wait(Q(Row(accepted))+"?.textContent.includes('모든 공개 출력')");
                await p.Wait(allow);await p.Hover(allow);
                await p.Wait("(()=>{const e="+allow+",b=e.getBoundingClientRect();return b.height>0&&e.contains(document.elementFromPoint(b.x+b.width/2,b.y+b.height/2))})()");
                await p.Capture(Path.Combine(tools.Evidence,"helper-confirmed-call.png"));
                await p.PointerClick(allow);
                await p.Wait(model+".jobs.some(j=>j.kind==='context'&&j.state==='awaiting-approval')",100);
                await Act(new{operation="removeView",actionId=tool,viewId=editor},true);
                await Job(host,p,"context");
                var receipt=await Receipt(accepted);
                That(receipt["value"].I()==1&&receipt["outputs"]!["bonus"].I()==5&&receipt["outputs"]!["active"]!.GetValue<bool>()&&
                    receipt["inputs"]![0]!["value"].I()==2&&receipt["viewSource"]!["objectId"].S()==example&&
                    (await p.Eval(Inside(count+".dirty&&"+count+".input.value==='9'")))!.GetValue<bool>()&&Frames(store).Count==3,
                    "View call did not isolate confirmed inputs, local draft and outputs");
                var enabled=await client.Tool("workspace_read",new{scopeId,projectId=project,id=example,field="Enabled"});
                var proposal=await PreviewCall(new{operation="stageOutputs",actionId=tool,bindings=new[]{
                    new{actionId=tool,requestId=accepted,source="bonus",id=example,schema=fields["schema"].S(),field="Count",version=pin["version"].I()},
                    new{actionId=tool,requestId=accepted,source="active",id=example,schema=fields["schema"].S(),field="Enabled",version=enabled["version"].I()}}});
                That(proposal["valid"]!.GetValue<bool>()&&proposal["impact"]!["calls"].I()==1&&Frames(store).Count==3,
                    "Receipt unavailable to grouped output review "+proposal);
                Console.WriteLine("VIEW CALL confirmed Count 2 (draft 9 retained), result 1, bonus 5, active true. Rejected forged and foreign inputs. Two-field review preview only.");
                await p.Eval(Inside(Page.OpenAction(body)));var edit=Page.State(body,field);
                await p.Wait(Inside(edit+"?.saved.value==="+J(updated)));
                await p.Fill(Inside(edit+".input"),updated.Replace("n * 2","n * 3"));
                await p.Click(Inside(edit+".save"));await p.Wait(model+".info.revision===4");
                await Act(invoke,true);await Act(command,true);
                That((await Receipt(accepted))["status"].S()=="stale","Previous revision usable after owner Save");
                await p.Wait(Inside("!"+edit+".bodyUndo.disabled"));await p.Click(Inside(edit+".bodyUndo"));
                await p.Wait(Inside(edit+".dirty&&"+edit+".input.value==="+J(updated)));
                await p.Click(Inside(edit+".save"));await p.Wait(model+".info.revision===5");
                await Act(invoke,true);await Edit(next,revision:5);
                That(Frames(store).Skip(3).All(f=>f.Commit["WorkerOrigin"]==null)&&
                    (await p.Eval(Inside(count+".dirty&&"+count+".input.value==='9'")))!.GetValue<bool>(),"Direct edit changed ownership or other draft");
                await p.Click(Inside(text+".reset"));
                if(!(await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                revisionExpected=6;
                Console.WriteLine("EXPR direct owner Save r4, explicit body Undo/Save r5, obsolete tool rejected, unrelated Count kept");
            }
            if(firstTool){
                var specFunction=catalog["declareFunction"]!;
                string identifier=ns+"Evaluate",body=identifier+"_Body",site=specFunction["site"].S();
                var inputs=new[]{new{name="start",type="int"},new{name="step",type="int"},new{name="forward",type="bool"}};
                string api=specFunction["operation"].S(),expression="forward ? start + step : start - step";
                Task<JsonNode> Create(string code,bool fail=true,int revision=0,string? at=null,object? parameters=null)=>
                    client.Tool(api,new{scopeId,projectId=project,revision,site=at??site,name="Evaluate",type="int",parameters=parameters??inputs,expression=code},fail);
                await Create("start && step");await Create("start + missing");await Create("System.Math.Abs(start)");
                await Create(expression,at:"Other::Entry");await Create(expression,revision:1);
                await Create("start",parameters:new[]{inputs[0],inputs[0]});
                var pending=(await Create(expression,false))["task"].S();
                var alternative=(await Create("start - step",false))["task"].S();
                Task<JsonNode> Summary(string key)=>client.Tool("workspace_changes",new{scopeId,projectId=project,task=key});
                await Review(pending);
                await p.Wait(UI("worker-group-review")+".textContent.includes('Evaluate')");
                That(Frames(store).Count==0,"Unapproved declaration persisted");
                await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===1");
                That(Frames(store).Single().Commit["Changes"]!.AsArray().Count==4&&
                    !(await Summary(alternative))[0]!["review"]!["current"]!.GetValue<bool>()&&
                    (await Summary(pending))[0]!["actionOptions"]!.AsArray().Count==0&&
                    (await client.Tool("workspace_list",new{scopeId,projectId=project}))["blankPanel"]!=null&&
                    (await client.Tool("workspace_read",new{scopeId,projectId=project,id=anchor,field}))["value"].S().Trim()=="return 0;",
                    "Wrong declaration unit or grant");
                await Create(expression,revision:1);
                Console.WriteLine("DECLARE empty entry, type, duplicate, arbitrary call, target, revision, stale sibling refused; four approved fields, no screen or execution");
                await p.Click(UI("build"));await Job(host,p,"build");
                var choice=(await Summary(pending))[0]!["actionOptions"]!.AsArray().Single()!;
                That(choice["function"].S()==identifier&&choice["provider"].S()==body,"Wrong approved tool");
                Task<JsonNode> Act(object action,bool fail=false)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action},fail);
                var handle=(await Act(new{operation="register",task=pending,revision=1,target,owner=identifier,function=identifier,provider=body}))["actionId"].S();
                var invoke=new{operation="invoke",actionId=handle,inputs=new{step=3,forward=false,start=7}};
                var request=(await Act(invoke))["requestId"].S();
                var accept="document.querySelector('#mcp-invocations [data-action-request="+J(request)+"] [data-accept=true]')";
                await p.Wait(accept);await p.Click(accept);await Job(host,p,"context");
                var done=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=handle,requestId=request});
                That(done["value"].I()==4,"Wrong result from independent declaration");
                Console.WriteLine("DECLARE approved Build before screen; registered exact public tool, named (7,3,false) returned 4");
                await p.Eval(Inside(Page.OpenAction(body)));var sourceState=Page.State(body,field);
                await p.Wait(Inside(sourceState+"?.saved.value==="+J("return "+expression+";")));
                await p.Fill(Inside(sourceState+".input"),"return start + step;");
                await p.Click(Inside(sourceState+".save"));await p.Wait(model+".info.revision===2");
                That(Frames(store).Last().Commit["WorkerOrigin"]==null&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1,"Direct Save escalated");
                await Act(invoke,true);
                await p.Wait(Inside("!"+sourceState+".bodyUndo.disabled"));
                await p.Click(Inside(sourceState+".bodyUndo"));
                await p.Wait(Inside(sourceState+".dirty&&"+sourceState+".input.value==="+J("return "+expression+";")));
                That(Frames(store).Count==2,"Restore automatically saved");
                await p.Click(Inside(sourceState+".save"));
                await p.Wait(model+".info.revision===3");
                await p.Wait(Inside(sourceState+".saved.value==="+J("return "+expression+";")));
                await Act(invoke,true);
                revisionExpected=4;
                Console.WriteLine("DECLARE direct body Save r2, Undo r3, old invocation refused even after Undo");
            }
            if(firstSchema){
                That(catalog["schemaCreation"]?["operation"].S()=="workspace_stage_object","No schema contract on blank project");
                var types=new{Count="int",Label="string",Enabled="bool"};
                var initial=new{Count=0,Label="첫 자료",Enabled=false};
                Task<JsonNode> Create(object fields,object data,bool fail=true,string schema="Record",string name="First",int revision=0)=>
                    client.Tool("workspace_stage_object",new{scopeId,projectId=project,revision,schema,name,fieldTypes=fields,values=data},fail);
                await Create(types,initial,name:"Record");await Create(types,initial,schema:"Foreign::Record");
                await Create(types,initial,name:"Entry");await Create(types,initial,revision:1);
                await Create(types,new{Count="0",Label="bad",Enabled=false});
                await Create(types,new{Count=0,Label="bad",Other=false});
                await Create(new JsonObject{["Count"]="int",["count"]="int"},new JsonObject{["Count"]=2,["count"]=3});
                await Create(new{Bad="reference"},new{Bad=anchor});
                var request=(await Create(types,initial,false))["task"].S();
                var pending=(await Create(types,initial,false,name:"Other"))["task"].S();
                await Review(request);
                That((await p.Eval(UI("worker-review-title")+".textContent.includes('Record')&&"+UI("worker-group-review")+".textContent.includes('bool')"))!.GetValue<bool>()&&Frames(store).Count==0,"Review omitted schema or wrote early");
                await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===1");
                That(Frames(store).Single().Commit["Changes"]!.AsArray().Count==6&&
                    !(await client.Tool("workspace_changes",new{scopeId,projectId=project,task=pending}))[0]!["review"]!["current"]!.GetValue<bool>(),"Partial pair or stale proposal");
                await Create(types,initial,name:"Other",revision:1);
                var contract=(await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=ns+"Record"}))["objectCreation"];
                That(contract?["fieldTypes"]?["Enabled"].S()=="bool","Confirmed schema not reusable");
                var reuse=await client.Tool("workspace_stage_object",new{scopeId,projectId=project,revision=1,schema=ns+"Record",name="Second",values=new{Count=7,Label="첫 자료",Enabled=true}});
                await Review(reuse["task"].S());await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===2");
                await p.Eval(Inside(Page.OpenAction(ns+"First")));
                string count=Page.State(ns+"First","Count");
                await p.Wait(Inside(count+"?.saved.value===0"));await p.Fill(Inside(count+".input"),"4");
                await p.Click(Inside(count+".save"));await p.Wait(model+".info.revision===3");
                var read=await client.Tool("workspace_read",new{scopeId,projectId=project,id=ns+"First",field="Count"});
                That(read["value"].I()==4&&Frames(store).Last().Commit["WorkerOrigin"]==null,"Direct save lost");
                Console.WriteLine("SCHEMA blank → typed pair r1 → second instance r2 → direct owner Save r3 and MCP read");
                var firstId=ns+"First";var secondId=ns+"Second";var alpha=ns+"Alpha";var beta=ns+"Beta";
                Task<JsonNode> InspectUses(string id,bool fail=false)=>client.Tool("workspace_inspect",new{scopeId,projectId=project,id,referenceImpact=true},fail);
                Task<JsonNode> Addition(int rev,string fieldName,bool fail=false)=>client.Tool("workspace_inspect",new{scopeId,projectId=project,id=ns+"Record",referenceImpact=true,
                    impactRevision=rev,checkAddition=new{name=fieldName,type="int",value=0}},fail);
                var allowed=await Addition(3,"Extra");
                That(allowed["addition"]!["compatible"]!.GetValue<bool>()&&allowed["instances"].I()==2,"Addition preview rejected "+allowed);
                That(!(await Addition(3,"Count"))["addition"]!["compatible"]!.GetValue<bool>(),"Duplicate field accepted");
                await InspectUses("Foreign::First",true);
                async Task CheckUses(string id,string[] current,string[] prior)
                {
                    var report=await InspectUses(id);
                    bool Matches(string name,string[] expected)=>report[name]!.AsArray().Where(x=>x!["field"].S()=="Link").Select(x=>x!["source"].S()).Order().SequenceEqual(expected.Order());
                    That(Matches("current",current)&&Matches("history",prior)&&!report.ToJsonString().Contains("private-draft")&&
                        !report.ToJsonString().Contains("첫 자료"),"Bad impact projection "+report);
                }
                await CheckUses(firstId,[],[]);
                JsonObject Ref(string key)=>new(){["$ref"]=key};
                Task<JsonNode> InspectObject(string id)=>client.Tool("workspace_inspect",new{scopeId,projectId=project,id});
                var refSpec=(await InspectObject(firstId))["referenceTarget"]??throw new IOException("No reference contract");
                var refType=refSpec["type"].S();
                That(refSpec["value"]!["$ref"].S()==firstId&&!refSpec.ToJsonString().Contains("첫 자료"),"Reference copied fields");
                var listType=refSpec["listType"].S();
                That(listType=="native:multiple:reference:"+ns+"Record","Missing list declaration "+refSpec);
                var fields=new{Link=refType,Text="string",Members=listType};
                var initialList=new[]{Ref(secondId),Ref(firstId),Ref(secondId)};
                await Create(fields,new{Link=Ref(firstId),Text=firstId},true,"Holder","Alpha",3);
                foreach(object invalid in new object[]{new[]{firstId},new[]{Ref(firstId),Ref("Foreign::Other")},new[]{Ref(alpha)},new[]{Ref(ns+"Record")},Enumerable.Range(0,129).Select(_=>Ref(firstId)).ToArray()})
                    await Create(fields,new{Link=Ref(firstId),Text=firstId,Members=invalid},true,"Holder","Alpha",3);
                await Create(new{Members="native:multiple:reference:Foreign::Record"},new{Members=Array.Empty<object>()},true,"Holder","Alpha",3);
                Task<JsonNode> Holder(object link,bool fail=true)=>Create(fields,new{Link=link,Text=firstId,Members=initialList},fail,"Holder","Alpha",3);
                await Holder(firstId);await Holder(Ref("Foreign::First"));await Holder(Ref(ns+"Missing"));
                await Holder(Ref(alpha));await Holder(Ref(ns+"Record"));await Holder(new JsonObject{["$ref"]=firstId,["Label"]="x"});
                var linkRequest=(await Holder(Ref(firstId),false))["task"].S();
                await Review(linkRequest);
                That(Frames(store).Count==3&& (await p.Eval(UI("worker-group-review")+".textContent.includes('구조 고정')"))!.GetValue<bool>(),"No impact shown");
                await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===4");
                That((await InspectObject(ns+"Record"))["objectCreation"]!["referenceLocked"]!.GetValue<bool>(),"Target remains evolvable");
                Task<JsonNode> ReuseHolder(string id,bool fail=true)=>client.Tool("workspace_stage_object",new{scopeId,projectId=project,revision=4,schema=ns+"Holder",name="Beta",values=new{Link=Ref(id),Text=firstId,Members=Array.Empty<object>()}},fail);
                await ReuseHolder(alpha);await ReuseHolder(beta);
                await Review((await ReuseHolder(secondId,false))["task"].S());
                await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===5");
                Task<JsonNode> ReadLink(string id)=>client.Tool("workspace_read",new{scopeId,projectId=project,id,field="Link"});
                object Relink(string id,int version,string next)=>new{id,field="Link",version,value=Ref(next)};
                Task<JsonNode> BatchLinks(bool fail,params object[] changes)=>client.Tool("workspace_stage",new{scopeId,projectId=project,changes},fail);
                Task<JsonNode> Pair(string id,string relationshipTarget,bool fail=false)=>client.Tool("workspace_inspect",new{scopeId,projectId=project,id,relationshipTarget},fail);
                await Pair(alpha,"Foreign::First",true);
                var preview=await Pair(alpha,secondId);
                That(preview["referenceFields"]!.AsArray().Single()!["canPropose"]!.GetValue<bool>()&&
                    !preview.ToJsonString().Contains(firstId)&&!preview.ToJsonString().Contains("첫 자료")&&
                    preview["relations"]!.AsArray().All(x=>!x!["canPropose"]!.GetValue<bool>())&&
                    (await Pair(alpha,ns+"Holder"))["directSchema"]!.GetValue<bool>()&&
                    (await Pair(alpha,beta))["referenceFields"]!.AsArray().Count==0,"Relation check leaked or confused identity");
                await Addition(3,"Extra",true);
                var blocked=await Addition(5,"Extra");
                That(blocked["declarations"]!.AsArray().Count==2&&blocked["declarations"]!.AsArray().All(x=>x!["schema"].S()==ns+"Holder")&&
                    blocked["schemaGuard"].S()=="reference"&&!blocked["addition"]!["compatible"]!.GetValue<bool>(),"Missed reference guard "+blocked);
                await CheckUses(firstId,[alpha],[]);await CheckUses(secondId,[beta],[]);
                async Task<JsonNode> ReadList(string id)=>await client.Tool("workspace_read",new{scopeId,projectId=project,id,field="Members"});
                var roster=await ReadList(alpha);
                That(roster["value"]!.ToJsonString()==J(initialList)&&(await ReadList(beta))["value"]!.ToJsonString()=="[]"&&
                    (await InspectUses(secondId))["current"]!.AsArray().Single(x=>x!["field"].S()=="Members")!["positions"]!.ToJsonString()=="[0,2]","List missing");
                Console.WriteLine("LIST blank schema, exact record list, explicit empty reuse and duplicate reverse positions verified");
                await p.Click(Inside("windows.get("+J(firstId)+").menu"));
                await p.Click(Inside("document.querySelector('[data-impact-owner]')"));
                const string impactView="document.querySelector('#reference-uses[data-impact]')";
                await p.Wait(Inside(impactView+"?.textContent.includes('Alpha · Link')"));
                That((await p.Eval(Inside("!"+impactView+".textContent.includes('Beta')")))!.GetValue<bool>()&&Frames(store).Count==5,"Home leaked unrelated link");
                await p.Click(Inside(impactView+".querySelector('button:last-child')"));
                var oldLink=await ReadLink(alpha);
                That(oldLink["value"]!["$ref"].S()==firstId&&oldLink["type"].S()==refType,"Reference lost");
                var oldChange=Relink(alpha,oldLink["version"].I(),secondId);
                await p.Eval(Inside(Page.OpenAction(alpha)));
                var selector=Page.Field(alpha,"Link")+"?.querySelector('[data-object-reference]')";
                var hits=await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=ns+"Record",referenceSearch=new{query="Second"}});
                That(hits["options"]!.AsArray().Single()!["id"].S()==secondId&&!hits.ToJsonString().Contains("private-draft"),"Reference lookup");
                await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=ns+"Record",referenceSearch=new{within="Foreign::Missing"}},true);
                await p.Click(Inside(selector));
                const string picker="document.querySelector('[data-member-picker]')";
                string choices=Inside(picker+".querySelector('select[size]')");
                await p.Wait(choices+"?.options.length===2");
                await p.Fill(choices,secondId);
                await p.Click(Inside(picker+".querySelector('[data-member-connect]')"));
                var linkField=Page.State(alpha,"Link");
                await p.Wait(Inside(linkField+".dirty"));
                await p.Click(Inside(linkField+".save"));await p.Wait(model+".info.revision===6");
                That(Frames(store).Last().Commit["WorkerOrigin"]==null&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1,"Home link save scope");
                That((await Pair(alpha,secondId))["referenceFields"]![0]!["connected"]!.GetValue<bool>(),"Confirmed pair missing");
                await CheckUses(firstId,[],[alpha]);await CheckUses(secondId,[alpha,beta],[]);
                await BatchLinks(true,oldChange);
                var linkA=Relink(alpha,(await ReadLink(alpha))["version"].I(),firstId);
                var versionB=(await ReadLink(beta))["version"].I();
                await BatchLinks(true,linkA,Relink(beta,versionB,alpha));
                await BatchLinks(true,linkA,linkA);
                await BatchLinks(true,linkA,new{id=beta,field="Link",version=versionB,value=firstId});
                var textState=Page.State(alpha,"Text");
                await p.Fill(Inside(textState+".input"),"private-draft");
                var linkJob=(await BatchLinks(false,linkA,Relink(beta,versionB,firstId)))["task"].S();
                await Review(linkJob,false);
                await CheckUses(firstId,[],[alpha]);
                That(Frames(store).Count==6,"Proposal changed references");
                await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===7");
                await CheckUses(firstId,[alpha,beta],[]);await CheckUses(secondId,[],[alpha,beta]);
                foreach(var id in new[]{alpha,beta})That((await ReadLink(id))["value"]!["$ref"].S()==firstId,"Link group split");
                if(!(await p.Eval(Inside("!document.getElementById('history').hidden")))!.GetValue<bool>())await p.Click(Inside(UI("history-toggle")));
                var undoLink=Inside("document.querySelector('[data-field-undo=\"7\"]')");
                await p.Wait(undoLink);await p.Click(undoLink);await p.Wait(model+".info.revision===8");
                That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2&&
                    (await p.Eval(Inside(textState+".dirty&&"+textState+".input.value==='private-draft'")))!.GetValue<bool>(),"Undo lost peer draft");
                foreach(var id in new[]{alpha,beta})That((await ReadLink(id))["value"]!["$ref"].S()==secondId,"Undo changed wrong object");
                That((await client.Tool("workspace_read",new{scopeId,projectId=project,id=alpha,field="Text"}))["value"].S()==firstId,"Text coerced or draft exposed");
                await p.Click(Inside(textState+".reset"));
                await CheckUses(firstId,[],[alpha,beta]);await CheckUses(secondId,[alpha,beta],[]);
                Console.WriteLine("IMPACT exact direct consumers, retained prior links, no drafts, Home window menu and MCP; r3 add allowed, duplicate, stale, r5 dependent field blocked; r6-r8 Save, group approval and Undo");
                if(suppliers){
                    var shape=(await InspectObject(firstId))["referenceAuthoring"]??throw new IOException("Missing supply offer");
                    var lst=(await InspectObject(alpha))["referenceAuthoring"]??throw new IOException("Missing list offer");
                    That(shape["fields"]!.AsArray().Count==3&&lst["lists"]![0]!["schema"].S()==ns+"Record"&&
                        !shape.ToJsonString().Contains("첫 자료"),"Unexpected reference contract");
                    var site=shape["site"].S();
                    Task<JsonNode> DeclareReference(int revision,string name,object reference,bool deny=true)=>
                        client.Tool("workspace_stage_function",new{scopeId,projectId=project,revision,name,site,reference},deny);
                    object Supply(string owner,object initial)=>new{owner,schema=ns+"Record",operation="supply",field="Count",initial};
                    await DeclareReference(8,"Firstsource",Supply(firstId,true));
                    await DeclareReference(8,"Firstsource",Supply(alpha,1));
                    await DeclareReference(8,"Firstsource",Supply("Other::First",1));
                    await DeclareReference(8,"Compare",new{owner=alpha,schema=ns+"Holder",operation="same",field="Members"});
                    async Task AddReference(int revision,string name,object reference){
                        var proposed=await DeclareReference(revision,name,reference,false);
                        await Review(proposed["task"].S());
                        That(Frames(store).Count==revision&&(await p.Eval(UI("worker-group-review")+".textContent.includes("+J(name)+")"))!.GetValue<bool>(),"Missing reference review");
                        await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision==="+(revision+1));
                        That((await InspectObject(ns+name))["referenceDeclaration"]!=null,"No public reference declaration");
                        Console.WriteLine("SUPPLIER approved "+name+" r"+(revision+1));
                    }
                    await AddReference(8,"Firstsource",Supply(firstId,17));
                    await DeclareReference(8,"Secondsource",Supply(secondId,19));
                    await AddReference(9,"Secondsource",Supply(secondId,19));
                    await AddReference(10,"Compare",new{owner=alpha,schema=ns+"Record",operation="same",field="Members"});
                    await Review((await Stage(false,revision:11))["task"].S());
                    await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===12");
                    revisionExpected=12;
                    goto RestartSuppliers;
                }
                async Task VerifyGrowth()
                {
                    string metric=ns+"Metric",north=ns+"North",south=ns+"South";
                    var zero=new{name="Rank",type="int",value=0};
                    async Task ApproveGrowth(JsonNode job,int revision)
                    {
                        await Review(job["task"].S());await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision==="+revision);
                    }
                    Task<JsonNode> Field(string schema,int revision,object field,bool fail=true)=>
                        client.Tool("workspace_stage_field",new{scopeId,projectId=project,revision,schema,field},fail);
                    Task<JsonNode> Value(string id,string field)=>client.Tool("workspace_read",new{scopeId,projectId=project,id,field});
                    Task<JsonNode> Existing(string name,int revision,object values,bool fail=false)=>
                        client.Tool("workspace_stage_object",new{scopeId,projectId=project,revision,schema=metric,name,values},fail);
                    That((await client.Names()).Contains("workspace_stage_field"),"No field staging");
                    await Field(ns+"Record",8,zero);await Field(ns+"Holder",8,zero);
                    await ApproveGrowth(await Create(new{Label="string"},new{Label="same"},false,"Metric","North",8),9);
                    var staleAdd=await Field(metric,9,zero,false);
                    await ApproveGrowth(await Existing("South",9,new{Label="same"}),10);
                    That(!(await client.Tool("workspace_changes",new{scopeId,projectId=project,task=staleAdd["task"].S()}))[0]!["review"]!["current"]!.GetValue<bool>(),"Missed changed consumers");
                    await Field(metric,9,zero);await Field(north,10,zero);await Field("Foreign::Metric",10,zero);
                    await Field(metric,10,new{name="Rank",type="int"});await Field(metric,10,new{name="Rank",type="int",value=(object?)null});
                    await Field(metric,10,new{name="Rank",type="int",value="0"});await Field(metric,10,new{name="Rank",type=refType,value=Ref(firstId)});
                    await Field(metric,10,new{name="Rank",type="bool",value=0});await Field(metric,10,new{name="Label",type="int",value=1});
                    var checkedField=(await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=metric,referenceImpact=true,impactRevision=10,checkAddition=zero}))["addition"]!;
                    That(checkedField["operation"].S()=="workspace_stage_field"&&checkedField["affected"]!.AsArray().Select(n=>n.S()).SequenceEqual([north,south]),"Wrong impact "+checkedField);
                    await p.Eval(Inside(Page.OpenAction(north)));
                    var label=Page.State(north,"Label");await p.Wait(Inside(label+"?.saved.value==='same'"));await p.Fill(Inside(label+".input"),"unsent");
                    var declined=(await Field(metric,10,zero,false))["task"].S();
                    await Review(declined);await p.Click(UI("worker-reject"));await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(declined)+"&&x.rejected)");
                    var selected=(await Field(metric,10,zero,false))["task"].S();
                    await Review(selected);
                    var summary=(await p.Eval(UI("worker-group-review")+".textContent")).S();
                    That(summary.Contains(north)&&summary.Contains(south)&&summary.Contains("Rank")&&!summary.Contains("unsent")&&Frames(store).Count==10,"Wrong review "+summary);
                    await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===11");
                    That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==4&&Frames(store).Last().Commit["WorkerOrigin"]!["Helper"].S()=="local-mcp","Split addition");
                    var rank=Page.State(north,"Rank");await p.Wait(Inside(rank+"?.saved.value===0"));
                    That((await Value(south,"Rank"))["value"].I()==0&&(await p.Eval(Inside(label+".dirty&&"+label+".input.value==='unsent'")))!.GetValue<bool>(),"Lost zero or private input");
                    await p.Fill(Inside(rank+".input"),"6");await p.Click(Inside(rank+".save"));await p.Wait(model+".info.revision===12");
                    That(Frames(store).Last().Commit["WorkerOrigin"]==null&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1&&(await Value(north,"Rank"))["value"].I()==6,"User Save included wrong fields");
                    var edits=new[]{new{id=north,field="Rank",version=(await Value(north,"Rank"))["version"].I(),value=7},
                        new{id=south,field="Rank",version=(await Value(south,"Rank"))["version"].I(),value=8}};
                    var update=(await client.Tool("workspace_stage",new{scopeId,projectId=project,changes=edits}))["task"].S();
                    await Review(update,false);await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===13");
                    That((await Value(north,"Rank"))["value"].I()==7&&(await Value(south,"Rank"))["value"].I()==8,"Wrong per-instance values");
                    await p.Wait(Inside("!historyBusy"));
                    await p.Click(Inside("$('history').hidden?$('history-toggle'):$('history-refresh')"));
                    var undo=Inside("document.querySelector('[data-field-undo=\"13\"]')");
                    await p.Wait(Inside("!historyBusy&&document.querySelector('[data-field-undo=\"13\"]')"));
                    await p.Click(undo);await p.Wait(model+".info.revision===14");
                    That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2&&(await Value(north,"Rank"))["value"].I()==6&&
                        (await Value(south,"Rank"))["value"].I()==0&&(await Value(north,"Label"))["value"].S()=="same","Wrong Undo group");
                    await ApproveGrowth(await Field(metric,14,new{name="Ready",type="bool",value=false},false),15);
                    await ApproveGrowth(await Field(metric,15,new{name="Note",type="string",value=""},false),16);
                    await Existing("East",16,new{Label="same",Rank=1,Ready=true},true);
                    await ApproveGrowth(await Existing("East",16,new{Label="same",Rank=1,Ready=true,Note="given"}),17);
                    That(!(await Value(north,"Ready"))["value"]!.GetValue<bool>()&&(await Value(south,"Note"))["value"].S()==""&&
                        (await Value(ns+"East","Note"))["value"].S()=="given"&&(await p.Eval(Inside(label+".dirty&&"+label+".input.value==='unsent'")))!.GetValue<bool>(),"Explicit values or private draft lost");
                    await p.Click(Inside(label+".reset"));await CheckUses(secondId,[alpha,beta],[]);
                    Console.WriteLine("GROWTH r9-10 same label, stale, locked, wrong type, omitted, null and refusal; r11 approved Rank=0; r12 direct Save 6; r13 two values and r14 group Undo 6/0; r15 false, r16 empty, r17 explicit reuse, unchanged links and draft");
                }
                await VerifyGrowth();
                revisionExpected=18;
                Console.WriteLine("REFERENCE r4-r5 exact typed links and reuse; r6 Home selector Save, stale/foreign/missing/self/extra/mixed denied; r7 grouped links r8 Undo, private draft retained");
            }
            if(instancesOnly)await DeclareStates(client,p,scopeId,store,anchor,Review);
            string task=(await Declare(editableInput?"Reset":"Triple"))["task"].S(),stale=(await Declare("Double"))["task"].S();
            Task<JsonNode> Status(string key)=>client.Tool("workspace_changes",new{scopeId,projectId=project,task=key});
            await p.Fill(Inside(text+".input"),"return 987654;");
            await Review(task);
            await p.Wait(UI("worker-group-review")+".textContent.includes("+J(editableInput?"Reset":"Triple")+")");
            if(editableInput)await p.Wait(UI("worker-group-review")+".textContent.includes('step')");
            await p.Click(UI("worker-approve"));await p.Wait(UI("worker-review-status")+".textContent.includes('미저장 초안')");
            That(Frames(store).Count==revisionExpected-1,"Draft conflict bypassed");
            Console.WriteLine("PANEL empty entry; grant, type, dependency, duplicate, invalid key, stale, cancel and conflict checks passed");
            await p.Click(Inside(text+".reset"));await p.Click(UI("worker-approve"));
            await p.Wait(UI("worker-review-status")+".textContent.includes('구조 확정 r"+revisionExpected+"')");
            await p.Wait(Inside(text+".saved.value.includes("+J(widgets?"widget-document-v1":"calls.Triple.Invoke(state_Points)")+")"));
            var commit=Frames(store).Last().Commit;
            That(commit["WorkerOrigin"]!["Helper"].S()=="local-mcp"&&commit["Changes"]!.AsArray().Count==(widgets?60:9)&&
                !(await Status(stale))[0]!["review"]!["current"]!.GetValue<bool>()&&
                (await Status(task))[0]!["actionOptions"]!.AsArray().Count==0&&(await p.Eval(model+".jobs.length")).I()==(named?5:firstTool?2:0),"Atomic receipt mismatch");
            await Stage(revision:1,name:"Extra",other:"Other");
            That((await client.Tool("workspace_list",new{scopeId,projectId=project}))["blankPanel"]==null,"Not blank anymore");
            foreach(string name in new[]{"Boost",editableInput?"Reset":"Triple"}){
                string id=ns+name;
                That((await client.Tool("workspace_inspect",new{scopeId,projectId=project,id}))["function"]!["provider"].S()==id+"_Body","Missing function "+id);
            }
            await p.Wait(model+".info.revision==="+revisionExpected+"&&!"+UI("build")+".disabled");
            if(firstTool){
                var specBody=(await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=function}))["projectExpression"]!;
                That(specBody["edit"]!=null&&specBody["buttons"]!.AsArray().Single()!["button"].S()=="Left","Missing direct panel use");
                var bodyChange=await client.Tool("workspace_stage_function",new{scopeId,projectId=project,revision=revisionExpected,
                    function,site=specBody["site"].S(),name=specBody["name"].S(),signature=specBody["signature"].S(),
                    bodyVersion=specBody["bodyVersion"].I(),type="int",expression="amount + 2"});
                task=bodyChange["task"].S();
                await Review(task);await p.Click(UI("worker-approve"));
                revisionExpected++;
                await p.Wait(model+".info.revision==="+revisionExpected);
                That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==1&&
                    (await client.Tool("workspace_read",new{scopeId,projectId=project,id=provider,field}))["value"].S()=="return amount + 2;",
                    "Changed caller or wrong body");
                Console.WriteLine("EXPR inspected inline Left → Boost, reviewed amount + 1 to + 2, invocation and ABI retained");
            }
            if(widgets){
                string otherBody=ns+(editableInput?"Reset_Body":"Triple_Body");
                await p.Eval(Inside(Page.OpenAction(otherBody)));
                text=Page.State(otherBody,field);
                await p.Wait(Inside(text+"?.saved.value==="+J(editableInput?"return n * 0;":"return n * 3;")));
            }
            await p.Fill(Inside(text+".input"),"return 987654;");
            if(packLinks){
                var choices=(await client.Tool("workspace_list",new{scopeId,projectId=project}))["widget"]!["functions"]!.AsArray();
                That(choices.Any(x=>x!["id"].S()==MathId),"Eligible dependency absent: "+choices.ToJsonString());
            }
            Console.WriteLine("PANEL approved atomic bundle in r"+revisionExpected+"; two new public declarations and providers, no automatic job");
            if(projectSlot){
                await p.Click(Inside(text+".reset"));
                revisionExpected=await ConnectProjectSlot(client,p,scopeId,store,Review);
                await p.Click(UI("build"));await Job(host,p,"build");
                await Play(host,p,2);Same(source,original);await host.GracefulQuit();
                pass("ProjectPack method through a reviewed receiver and graphical Play, no managed dependency");
                return;
            }
            if(paced){
                revisionExpected=await AuthorPaced(p,client,scopeId,store,Review);
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                await Play(host,p,0);Same(source,original);await host.GracefulQuit();
                pass("Public timed group, owner edit + Undo, live cancellation and successful state publication in detached Play");
                return;
            }
            if(editableInput){
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                var registered=await client.Tool("workspace_stage",new{scopeId,projectId=project,
                    action=new{operation="register",task,revision=1,target,owner=function,function,provider}});
                privateTool=registered["actionId"].S();
                That(privateTool.Length==32,"Missing private Action isolation marker");
                await Play(host,p,0);
                await Offline(true);
                await EditInputs(p,client,scopeId,store,text,Review,extraPacks);
                if(eventFlow)await AuthorEvent(p,client,scopeId,store,text,!blocks);
                if(blocks)await EditBlocks(p,client,scopeId,store,text,Review);
                if(extractFlow)await ExtractFlow(p,client,scopeId,store,text,Review);
                revisionExpected=extractFlow?19:blocks?12:eventFlow?8:6;
            }else if(joinCalls){
                var receipt=await CreateJoin(client,p,scopeId,store,Review,text,branchJoin,pinMaps,nested,repeat,linear);
                revisionExpected=linear?27:repeat?21:nested?15:9;
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                Task<JsonNode> Send(object action)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action});
                privateTool=(await Send(new{operation="register",task=receipt,revision=revisionExpected,target,owner=ChainId,function=ChainId,provider=ChainId+"_Body"}))["actionId"].S();
                object inputs=branchJoin?new{a0=2,a1=1,g0=false}:new{a0=2,a1=1,b0=2,b1=1};
                int expected=repeat?5:nested?8:pinMaps?9:branchJoin?5:6;
                var invocation=(await Send(new{operation="invoke",actionId=privateTool,inputs}))["requestId"].S();
                string item="document.querySelector('#mcp-invocations [data-action-request=\""+invocation+"\"]')";
                await p.Wait(item);await p.Click(item+".querySelector('[data-accept=true]')");
                await Job(host,p,"context");await p.Wait(item+".textContent.includes('반환값 "+expected+"')");
                That((await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=privateTool,requestId=invocation}))["value"].I()==expected,"Wrong private join");
                Console.WriteLine(repeat?"REPEAT approved private Action Combine(2,1,false) = 5":nested?"NEST approved private Action Combine(2,1,false) = 8":pinMaps?"PINS approved private Action Combine(2,1,false) = 9":branchJoin?"BRANCH approved private Action Combine(2,1,false) = 5":"JOIN approved private Action Combine(2,1,2,1) = 6");
            }else{
            await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
            var toolsForTask=(await Status(task))[0]!["actionOptions"]!.AsArray();
            That(firstTool?toolsForTask.Count==1&&toolsForTask.Single()!["function"].S()==function:
                toolsForTask.Count==2&&toolsForTask.Any(x=>x!["function"].S()==ns+"Triple"),"Wrong action grant scope");
            Task<JsonNode> Submit(object action,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action},error);
            string actionId=(await Submit(new{operation="register",task,revision=revisionExpected,target,owner=function,function,provider}))["actionId"].S();
            privateTool=actionId;await Submit(new{operation="invoke",actionId,inputs=new{amount=true}},true);
            string requestId=(await Submit(new{operation="invoke",actionId,inputs=new{amount=4}}))["requestId"].S();
            string row="document.querySelector('#mcp-invocations [data-action-request=\""+requestId+"\"]')";
            await p.Wait(row+"?.textContent.includes('int amount = 4')");await p.Click(row+".querySelector('[data-accept=true]')");
            await Job(host,p,"context");await p.Wait(row+"?.textContent.includes('반환값 6')");
            var actual=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId,requestId});
            That(actual["value"].I()==6&&actual["status"].S()=="completed"&&(await p.Eval(Inside(text+".dirty&&"+text+".input.value==='return 987654;'")))!.GetValue<bool>(),"Result or unrelated draft changed");
            Console.WriteLine("PANEL approved private Action Boost(4)=6, private source draft excluded");
            if(firstSchema){
                var example=ns+"First";
                var links=(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId,example}))["bindings"]!;
                var input=links["inputs"]!.AsArray().Single()!;
                var countField=links["fieldsByType"]![input["type"].S()]!.AsArray().Single().S();
                That(countField=="Count"&&links["schema"].S()==ns+"Record"&&!links.ToJsonString().Contains("첫 자료"),"Wrong dynamic object bindings");
                object Editor(string output)=>new{operation="registerView",actionId,example,schema=links["schema"].S(),
                    title="자료 편집",layout="element-view-card",button="계산",caption="Label",output,
                    controls=new[]{new{name=input["name"].S(),label="수량",field=countField}}};
                await Submit(Editor("Enabled"),true);
                var viewId=(await Submit(Editor(countField)))["viewId"].S();
                foreach(var (item,expected) in new[]{("First",4),("Second",7)}){
                    if(!(await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                    await p.Click(UI("mcp-refresh"));await p.Wait("!"+model+".mcpSending");
                    await OpenPrivateDocument(p,ns+item,viewId);
                    var editor="document.querySelector("+J("[data-helper-object='"+ns+item+"']")+")";
                    await p.Wait(Inside(editor+"?.textContent.includes('Count 확정값 "+expected+"')"));
                    await p.Wait("!"+model+".mcpOpen");
                }
                That(Frames(store).Count==revisionExpected,"Opening a View wrote to the project");
                Console.WriteLine("SCHEMA dynamic Action View on First=4 and Second=7, wrong output type denied; no automatic save");
                var metric=ns+"Metric";
                var metricView=(await Submit(new{operation="registerView",actionId,example=ns+"North",schema=metric,
                    title="등급 편집",layout="element-view-card",button="계산",caption="Label",output="Rank",
                    controls=new[]{new{name=input["name"].S(),label="등급",field="Rank"}}}))["viewId"].S();
                var otherAction=(await Submit(new{operation="register",task,revision=revisionExpected,target,
                    owner=ns+"Triple",function=ns+"Triple",provider=ns+"Triple_Body"}))["actionId"].S();
                var otherView=(await Submit(new{operation="registerView",actionId=otherAction,example=ns+"South",schema=metric,
                    title="등급 편집",layout="element-view-card",button="계산",caption="Label",output="Rank",
                    controls=new[]{new{name="n",label="등급",field="Rank"}}}))["viewId"].S();
                object Swap(string source)=>new{operation="rebindView",actionId,viewId=metricView,links=new[]{new{port="$caption",field="Note"}},
                    also=new[]{new{actionId=otherAction,viewId=otherView,links=new[]{new{port="$result",field="Rank",source}}}}};
                await Submit(Swap("unknown"),true);
                object Both(string caption)=>new{operation="rebindView",actionId,viewId=metricView,links=new[]{new{port="$caption",field=caption}},
                    also=new[]{new{actionId=otherAction,viewId=otherView,links=new[]{new{port="$caption",field="Note"}}}}};
                await Submit(Both("Ready"),true);
                var combined=Both("Note");
                var previewViews=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId,preview=combined});
                That(previewViews["valid"]!.GetValue<bool>()&&previewViews["impact"]!["views"]!.AsArray().Count==2,"Wrong pair plan");
                var changedPair=(await Submit(combined))["views"]!;
                That(changedPair[0]!["caption"].S()=="Note"&&changedPair[1]!["caption"].S()=="Note"&&
                    changedPair[1]!["actionId"].S()==otherAction,"Wrong cross-registration edit");
                await Submit(combined,true);
                metricView=(await Submit(new{operation="rebindView",actionId,viewId=changedPair[0]!["viewId"].S(),
                    links=new[]{new{port="$caption",field="Label"}}}))["viewId"].S();
                Console.WriteLine("RELINK same title, two distinct Actions; invalid second or first leaves both unchanged, atomic preview, stale replay denied");
                await Submit(new{operation="requestChat",actionId,title="등급",button="계산",result="결과",
                    controls=new[]{new{name=input["name"].S(),label="등급",kind="integer"}}});
                await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
                await p.Wait(model+".helperState?.state==='ready'&&"+model+".helperSelected==='chief'",120);
                string accept="document.querySelector('[data-chat-command=approve-panel]')";
                await p.Wait(accept);await p.Click(accept);
                string control="document.querySelector('[data-chat-field=amount]')";
                await p.Wait(control);await p.Fill(control,"1234567");
                var extra=new{name="Bonus",type="int",value=4};
                Task<JsonNode> Impact(string id,object checkAddition,bool fail=false)=>
                    client.Tool("workspace_changes",new{scopeId,projectId=project,actionId,example=id,checkAddition},fail);
                await Impact("Other::North",extra,true);
                var blocked=await Impact(example,extra);
                That(blocked["impact"]!["addition"]!["operation"]==null&&blocked["views"]!.AsArray().Single()!["viewId"].S()==viewId,"Reference guard bypass");
                var plan=await Impact(ns+"South",extra);
                var used=plan["views"]!.AsArray().Single()!;
                That(used["viewId"].S()==metricView&&used["inputs"]![0]!["field"].S()=="Rank"&&used["result"]!["field"].S()=="Rank"&&
                    plan["impact"]!["addition"]!["operation"].S()=="workspace_stage_field"&&plan["chat"]!["fieldBindings"].I()==0&&
                    plan["requiredRebindings"].I()==0&&!plan.ToJsonString().Contains("1234567")&&!plan.ToJsonString().Contains("987654")&&
                    !plan.ToJsonString().Contains(viewId)&&Frames(store).Count==18,"Port projection mixed clients, schemas or values");
                await Submit(new{operation="rebindView",actionId,viewId=metricView,links=new[]{new{port="amount",field="Bonus"}}},true);
                await p.Click(Shelf("open"));await p.Fill(Shelf("name"),"등급 도구");await p.Fill(Shelf("editor"),metricView);
                await p.Click(Shelf("store"));await p.Click(Shelf("confirm"));await p.Wait(Shelf("pick")+"?.options.length===2");
                savedMetric=(await p.Eval(Shelf("pick")+".options[1].value")).S();
                Console.WriteLine("PORTS r18 two templates, scoped impact on sibling, reference guard, private chat excluded, future binding refused, owner saved one template");
                await p.Click(UI("helper-toggle"));
                if(!(await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                var proposal=await client.Tool("workspace_stage_field",new{scopeId,projectId=project,schema=metric,revision=18,field=extra});
                await Review(proposal["task"].S());await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===19");
                revisionExpected=19;
                await Impact(ns+"North",extra,true);
                await Submit(new{operation="invoke",actionId,inputs=new{amount=4}},true);
                That((await p.Eval(Inside(text+".dirty&&"+text+".input.value==='return 987654;'")))!.GetValue<bool>(),"Addition lost private draft");
                Console.WriteLine("PORTS r19 approved Bonus=4, old Action and impact refused, unrelated unsent draft retained");
            }
            if(compose){
                await ComposeFunctions(client,p,scopeId,store,Review,text);revisionExpected=7;
                if(rewire){
                    var chainTask=await EditCalls(client,p,scopeId,store,Review,text);
                    revisionExpected=12;
                    await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                    var chainTool=(await Submit(new{operation="register",task=chainTask,revision=12,target,owner=ChainId,function=ChainId,provider=ChainId+"_Body"}))["actionId"].S();
                    var invocation=(await Submit(new{operation="invoke",actionId=chainTool,inputs=new{a0=2,b0=1}}))["requestId"].S();
                    string item="document.querySelector('#mcp-invocations [data-action-request=\""+invocation+"\"]')";
                    await p.Wait(item);await p.Click(item+".querySelector('[data-accept=true]')");
                    await Job(host,p,"context");await p.Wait(item+".textContent.includes('반환값 9')");
                    That((await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=chainTool,requestId=invocation}))["value"].I()==9,"Wrong private Action");
                    Console.WriteLine("REWIRE approved compiled private Action Combine(2,1)=9");
                    privateTool=chainTool;
                    await Offline(true);
                    await RestoreFirst(client,p,scopeId,store,Review,text,chainTool);
                    revisionExpected=13;
                    await Submit(new{operation="invoke",actionId=chainTool,inputs=new{a0=2,b0=1}},true);
                }
            }else if(screensOnly){
                if(multi&&OperatingSystem.IsLinux()){
                    // The combined screen and editor scenarios exceed the
                    // per-grant proposal budget. Test an actual handoff at
                    // the boundary, including expiry of the first Action.
                    await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                    await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId},true);
                    if((await p.Eval(UI("mcp-readonly")+".checked"))!.GetValue<bool>())await p.Click(UI("mcp-readonly"));
                    foreach(var item in new[]{"mcp-share-status","mcp-actions"})
                        if(!(await p.Eval(UI(item)+".checked"))!.GetValue<bool>())await p.Click(UI(item));
                    await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.allowActions&&"+model+".mcpState.shareStatus");
                    scopeId=await Scope();
                    That(scopeId!=privateScope,"Reused revoked scope");
                    privateScope=scopeId;
                }
                string? publishedAction=null;
                async Task Published(string taskId){
                    revisionExpected=24;
                    var offer=new{operation="register",task=taskId,revision=24,target,owner=MultiId,function=MultiId,provider=MultiId+"_Body"};
                    await Submit(offer,true);
                    await p.Click(UI("build"));await host.Artifact(await Job(host,p,"build"));
                    publishedAction=(await Submit(offer))["actionId"].S();
                    var early=(await Submit(new{operation="invoke",actionId=publishedAction,inputs=new{n=2,delta=-5}}))["requestId"].S();
                    var decision="document.querySelector("+J("[data-action-request='"+early+"'] [data-accept=true]")+")";
                    await p.Wait(decision);await p.Click(decision);await Job(host,p,"context");
                    var beforeChange=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=publishedAction,requestId=early});
                    That(beforeChange["value"].I()==4&&beforeChange["outputs"]!["bonus"].I()==8&&beforeChange["outputs"]!["active"]!.GetValue<bool>(),"Wrong original output "+beforeChange["outputs"]);
                    Console.WriteLine("PUBLIC r24 original graph body -> 4,8,true");
                    Console.WriteLine("MULTI ACTION original declaration: unavailable before Build, registered from approved creation r24");
                }
                await ReviewWidgetScreens(client,p,scopeId,store,Review,text,packLinks,gates,fork,buttons,lifetime,outputs,multi,
                    multi&&OperatingSystem.IsLinux()?Published:null);revisionExpected=multi?31:outputs||lifetime?23:buttons?18:fork?24:gates?18:packLinks?11:7;
                if(outputs&&OperatingSystem.IsLinux()){
                    await Submit(new{operation="invoke",actionId,inputs=new{amount=4}},true);
                    if(!multi)That((await Status(packTask!))[0]!["actionOptions"]!.AsArray().Count==0,"Pack offered before approved build");
                    await p.Click(UI("build"));await host.Artifact(await Job(host,p,"build"));
                    if(multi)await Submit(new{operation="invoke",actionId=publishedAction,inputs=new{n=2,delta=-5}},true);
                    privateTool=await MultiOutputAction(p,client,scopeId,target,fail=>VerifyJob(host,p,"context",fail),false,!multi);
                    if(multi){
                        var sourceView=(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=privateTool}))["views"]!.AsArray().Single()!;
                        string editorId=sourceView["viewId"].S();
                        var proposal=new{scopeId,projectId=project,revision=31,name="Distribution",title="공용 계산",
                            @object=ns+"Example",schema=ns+"ExampleSchema",renderer="element-view-card",actionId=privateTool,viewId=editorId};
                        await client.Tool("workspace_stage_view",proposal with{revision=30},true);
                        await client.Tool("workspace_stage_view",proposal with{schema=ns+"Unknown"},true);
                        var pending=(await client.Tool("workspace_stage_view",proposal))["task"].S();
                        await p.Click(UI("helper-panel-close"));
                        if(!(await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                        await Review(pending);
                        string reviewText=(await p.Eval(UI("worker-group-review")+".textContent")).S();
                        That(reviewText.Contains(MultiId)&&reviewText.Contains("bonus")&&!reviewText.Contains("18427")&&
                            !reviewText.Contains(editorId)&&!reviewText.Contains(privateTool),"Unexpected graph review "+reviewText);
                        await p.PointerClick(UI("worker-approve"));await p.Wait(model+".info.revision===32");
                        revisionExpected=32;
                        await Submit(new{operation="invoke",actionId=privateTool,inputs=new{n=2,delta=-5}},true);
                        await GraphViewContract(client,scopeId,target);
                        Console.WriteLine("GRAPH VIEW r32 declaration persisted, old Action expired, outputs and target intact");
                    }
                    That((await p.Eval(Inside(text+".dirty&&"+text+".input.value==='return 987654;'")))!.GetValue<bool>(),"Other draft changed");
                }
                if(restoreState){
                    var restore=await client.Tool("workspace_stage_membership",new{scopeId,projectId=project,revision=23,id=TwinId,operation="restore"});
                    await Review(restore["task"].S());await p.Click(UI("worker-approve"));
                    await p.Wait(model+".info.revision===24");
                    await OpenScreen(p);
                    await DraftBlocksRemoval(p);
                    var widget=(await client.Tool("workspace_list",new{scopeId,projectId=project}))["widget"]!;
                    var state=widget["states"]!.AsArray().Single(x=>x!["id"].S()==TwinId)!;
                    var item=widget["membership"]!["items"]!.AsArray().Single(x=>x!["id"].S()==TwinId)!;
                    That(!state["initial"]!.GetValue<bool>()&&item["uses"]!.AsArray().Count==0&&Frames(store).Count==24,
                        "False initial lost or private connection published");
                    revisionExpected=24;
                }
            }else if(instancesOnly){
                if(batch){
                    await using var observer=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
                    await observer.Initialize();
                    await observer.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
                    await BatchResults(client,p,scopeId,store,Review,actionId,requestId,toolsForTask,task,()=>Job(host,p,"context"),text,observer,changeSource);
                    if(changeSource){
                        Same(source,original);
                        pass("BATCH changed function invalidates only dependent task, independent result conflicts on same field");
                        return;
                    }
                }
                await BindStates(client,p,scopeId,store,Review,text,batch);revisionExpected=batch?8:7;
            }else if(widgets){
                await OpenScreen(p);
                async Task Change(int rev){
                    await p.Fill(Prop(root,"Initial"),"3");
                    await p.Fill(Prop(left,"Text"),"두 점 획득");
                    await p.Fill(Prop(left,"Y"),"90");
                    if(rev==2)await p.Fill(Prop(left,"Action"),ns+"Triple");
                    Console.WriteLine("WIDGET form "+(await p.Eval(Inside("JSON.stringify([layoutDirty().map(f=>f.name),$('layout-status').textContent,$('layout-canvas').dataset.invalid])"))).S());
                    await p.Wait(Inside("layoutDirty().length==="+(rev==2?4:3)+"&&!$('layout-save').disabled"));
                    That(Frames(store).Count==rev-1,"Unexpected auto-save");
                    await p.Click(Inside(UI("layout-save")));
                    await p.Wait(model+".info.revision==="+rev+"&&!"+Inside(UI("layout-undo"))+".disabled");
                    That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==(rev==2?4:3),"Only selected fields");
                }
                await Change(2);
                await p.Click(Inside(UI("layout-undo")));
                await p.Wait(model+".info.revision===3&&"+Prop(root,"Initial")+".value==='2'&&"+Prop(left,"Text")+".value==='두 점 더하기'&&"+Prop(left,"Y")+".value==='100'");
                await p.Wait(Prop(left,"Action")+".value==="+J(function));
                await Change(4);
                await p.Wait(Inside(text+".dirty&&"+text+".input.value==='return 987654;'"));
                await p.Click(Inside(UI("layout-close")));
                var changed=await client.Tool("workspace_read",new{scopeId,projectId=project,id=right,field="Text"});
                That(changed["value"].S()=="세 배"&&changed["proposalKind"].S()=="scalar","MCP field not editable");
                var labelChange=await client.Tool("workspace_stage",new{scopeId,projectId=project,changes=new[]{new{id=right,field="Text",version=changed["version"].I(),value="세 배로"}}});
                That(Frames(store).Count==4,"Helper bypassed approval");
                await Review(labelChange["task"].S(),false);await p.Click(UI("worker-approve"));
                await p.Wait(model+".info.revision===5");
                async Task<JsonNode> ListWidget()=> (await client.Tool("workspace_list",new{scopeId,projectId=project}))["widget"]??throw new IOException("No widget spec");
                var widget=await ListWidget();
                That(widget["root"].S()==root&&widget["states"]![0]!["initial"].I()==3&&
                    widget["controls"]![1]!["action"].S()==ns+"Triple"&&widget["add"]!["tool"].S()==bind,"Missing bindings");
                Console.WriteLine("WIDGET standalone editor initial + caption + position r2, grouped Undo r3, Save r4; unrelated draft preserved");
                // Follow-up: keep the score, add an independent switch and a message.
                // Make room using a separate reviewed scalar change only.
                var yInfo=await client.Tool("workspace_read",new{scopeId,projectId=project,id=left,field="Y"});
                var move=await client.Tool("workspace_stage",new{scopeId,projectId=project,changes=new[]{new{id=left,field="Y",version=yInfo["version"].I(),value=100}}});
                await Review(move["task"].S(),false);await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===6");
                widget=await ListWidget();
                That(widget["add"]!["freeY"]!.AsArray().Any(n=>n.I()==64),"No space");
                Task<JsonNode> Toggle(bool error=true,int revision=6,string projectId=project,string? screen=null,string state="Ready",
                    string key="KeyA",int y=64,string name="Flip",string expr="!ready",object? initial=null)=>
                    client.Tool(bind,new{scopeId,projectId,revision,root=screen??root,id="Toggle",label="상태 전환",key,y,state,type="bool",initial=initial??false,
                        function=name,input="ready",expression=expr},error);
                await Toggle(revision:5);await Toggle(projectId:"other");await Toggle(screen:root+"x");await Toggle(state:"Points");
                await Toggle(key:"Enter");await Toggle(y:100);await Toggle(name:"Triple");await Toggle(expr:"ready + 2");await Toggle(initial:0);
                await client.Tool(bind,new{scopeId,projectId=project,revision=6,root,id="Toggle",label="Bad",key="KeyA",y=64,source=root,type="bool",
                    function="Flip",input="ready",expression="!ready"},true);
                var reuse=await client.Tool(bind,new{scopeId,projectId=project,revision=6,root,id="Other",label="기존 상태 사용",key="KeyB",y=158,source=root,type="int",
                    function="Dec",input="n",expression="n-1"});
                await Review(reuse["task"].S());await p.Click(UI("worker-reject"));
                await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(reuse["task"].S())+"&&x.rejected)");
                That(Frames(store).Count==6,"Rejected addition persisted");
                string flip=(await Toggle(false))["task"].S(),old=(await Toggle(false,name:"Switch"))["task"].S();
                await Review(flip);await p.Wait(UI("worker-group-review")+".textContent.includes('Flip')");
                await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===7");
                That(!(await Status(old))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale binding review");
                await Toggle(revision:7);
                var updated=await ListWidget();
                That(updated["states"]!.AsArray().Count==2&&updated["states"]![1]!["id"].S()==flag&&
                    !updated["states"]![1]!["initial"]!.GetValue<bool>()&&updated["controls"]![2]!["compatible"]!.AsArray().Count==1,"Wrong state identity");
                Console.WriteLine("WIDGET bool r7 exact ID, cancellation, stale review, type, source, key, overlap and grant checks passed");
                var say=await client.Tool(bind,new{scopeId,projectId=project,revision=7,root,id="Say",label="문구 변경",key="KeyB",y=158,state="Message",type="string",
                    initial="대기",function="Answer",input="prior",literal="완료"});
                await Review(say["task"].S());await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===8");
                var full=await ListWidget();
                That(full["add"]==null&&full["states"]!.AsArray().Count==3&&full["controls"]!.AsArray().Count==4&&
                    full["states"]![2]!["initial"].S()=="대기"&&full["controls"]![3]!["action"].S()==ns+"Answer"&&
                    (await p.Eval(Inside(text+".dirty&&"+text+".input.value==='return 987654;'")))!.GetValue<bool>(),"Draft or widget changed");
                foreach(var frame in Frames(store).Skip(6))
                    That(frame.Commit["Changes"]!.AsArray().All(c=>c!["BaseVersion"]!.GetValue<long>()==0),"Touched an existing target");
                Console.WriteLine("WIDGET string r8, three confirmed states and four exact public action IDs, original targets and local draft preserved");
                await ReviewWidgetCalls(client,p,scopeId,store,Review,Status,text,()=>OpenScreen(p,true));
                revisionExpected=16;
            }
            }
        }
        RestartSuppliers:
        Same(source,original);
        // Search by the parameter and follow its caller, independently of the initial workspace.
        string gain=Inside("[...document.querySelectorAll('#browse-list .browse-open')].find(b=>b.textContent.includes('획득')&&b.textContent.includes('Enter'))");
        string stepInput=LayoutElement("dialog[data-call-port=step] input");
        async Task FindStep(Page p,int expected,int? draft=null){
            if((await p.Eval(Inside(UI("finder")+".hidden")))!.GetValue<bool>())
                await p.Click(Inside(UI("finder-toggle")));
            await p.Fill(Inside(UI("catalog-search")),"Step");
            await p.Wait(gain+"?.textContent.includes('step = "+expected+"')");
            await p.Click(gain);
            await p.Click(LayoutElement("[data-event-call='"+gainId+"'] [data-input-pin=step]"));
            await p.Wait(stepInput+"?.value==='"+(draft??expected)+"'&&"+Inside("!layoutState.open"));
        }
        int restartPort=0;
        var stepProfile=Path.Combine(tools.Root,"step-profile");
        await using(var host=await StartHome(config,environment:env))
        await using(var profile=extractFlow?await Browser.Launch(tools,persistentProfile:stepProfile):null)
        await using(var p=await Owner(host,profile))
        {
            await p.Wait(model+".info.revision==="+revisionExpected);
            if(suppliers){
                await using var reader=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
                await reader.Initialize();var instancesList=await reader.Tool("confectory_instances",new{});
                await reader.Tool("confectory_connect",new{instanceId=instancesList["instances"]![0]!["instanceId"].S()});
                await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
                await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active");
                string scopeId=(await reader.Tool("confectory_status",new{}))["scope"]!["id"].S();
                string owner=ns+"Alpha";
                var spec=await reader.Tool("workspace_inspect",new{scopeId,projectId=project,id=ns+"First"});
                That(spec["referenceAuthoring"]==null,"Reader offered declaration");
                await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
                await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active&&"+model+".mcpState.shareStatus");
                scopeId=(await reader.Tool("confectory_status",new{}))["scope"]!["id"].S();
                var list=await reader.Tool("workspace_read",new{scopeId,projectId=project,id=owner,field="Members"});
                var v=list["version"].I();
                var picked=new[]{owner,ns+"First",ns+"Second"};
                Task<JsonNode> Sources(string[] selection,bool deny=false)=>reader.Tool("workspace_changes",new{
                    scopeId,projectId=project,referenceOwner=owner,selection,target,revision=12,
                    collectionInput=new{field="Members",version=v,function=ns+"Compare",input="items"}},deny);
                await Sources(picked,true); // scope does not own a matching approved Build yet
                await p.Click(UI("build"));await Job(host,p,"build");
                Console.WriteLine("SUPPLIER before Build refused, new scope Build approved");
                await Sources(picked[..2],true);
                var options=await reader.Tool("workspace_changes",new{scopeId,projectId=project,referenceOwner=owner,selection=picked,target,revision=12});
                That(options.ToJsonString().Contains("Firstsource")&&options.ToJsonString().Contains("Secondsource"),"Missing authored suppliers "+options);
                var choices=await Sources(picked);
                JsonObject Supply(string fn)=>new(){["$reference"]=choices["members"]!.AsArray()
                    .SelectMany(row=>row!["choices"]!.AsArray()).Single(x=>x!["function"].S()==ns+fn)!.DeepClone()};
                object Register(int at)=>new{operation="registerRefs",referenceOwner=owner,selection=picked,target,revision=12,
                    function=ns+"Compare",provider=choices["provider"].S(),signature=choices["signature"].S(),
                    pins=new{items=new JsonObject{["$collection"]=new JsonObject{["field"]="Members",["version"]=at,
                    ["suppliers"]=new JsonArray(Supply("Firstsource"),Supply("Secondsource"))}}}};
                Task<JsonNode> Tool(object action,bool deny=false)=>reader.Tool("workspace_stage",new{scopeId,projectId=project,action},deny);
                await Tool(Register(v+1),true);
                Console.WriteLine("SUPPLIER replayed r12, incomplete selection and stale list refused");
                var token=(await Tool(Register(v)))["actionId"].S();
                foreach(var pos in new[]{2,1}){
                    var call=(await Tool(new{operation="invoke",actionId=token,inputs=new{left=0,right=pos}}))["requestId"].S();
                    string prompt="document.querySelector("+J("[data-action-request='"+call+"']")+")";
                    await p.Wait(prompt+"?.textContent.includes('Alpha')");await p.Click(prompt+".querySelector('[data-accept=true]')");
                    await Job(host,p,"context");
                    var receipt=await reader.Tool("workspace_changes",new{scopeId,projectId=project,actionId=token,requestId=call});
                    That(receipt["value"]!.GetValue<bool>()==(pos==2),"Wrong handle identity");
                    Console.WriteLine("SUPPLIER real approved Action items[0] vs items["+pos+"] = "+receipt["value"]);
                }
                await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                await Tool(new{operation="invoke",actionId=token,inputs=new{left=0,right=1}},true);
                await Play(host,p,2);
                Same(source,original);
                Console.WriteLine("SUPPLIER revoked, separate Play with authored panel and original preserved");
                return;
            }
            if(named){
                await p.Eval(Inside(Page.OpenAction(ns+"Measure_Body")));
                await p.Wait(Inside(Page.State(ns+"Measure_Body",field)+"?.saved.value.includes("+J(arrays?"bonus = n * 2 - (delta.Length > 1 ? delta[1] : 0);":"bonus = n * 2 - delta;")+")"));
                Console.WriteLine("EXPR restart restored revised public implementation");
            }
            if(firstTool){
                await p.Eval(Inside(Page.OpenAction(ns+"Evaluate_Body")));
                await p.Wait(Inside(Page.State(ns+"Evaluate_Body",field)+"?.saved.value==='return forward ? start + step : start - step;'"));
                Console.WriteLine("DECLARE prior independent public function retained after panel creation and restart");
            }
            if(editableInput){
                await using(var reader=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env))){
                    await reader.Initialize();var list=await reader.Tool("confectory_instances",new{});
                    await reader.Tool("confectory_connect",new{instanceId=list["instances"]![0]!["instanceId"].S()});
                    await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
                    await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active");
                    string scopeId=(await reader.Tool("confectory_status",new{}))["scope"]!["id"].S();
                    var args=new{scopeId,projectId=project,goal=GainRequest};
                    var inspect=await reader.Descriptor("workspace_inspect");
                    That(inspect["inputSchema"]!["properties"]!["preview"]==null,"Preview advertised without grant");
                    var match=await reader.Tool("workspace_list",args);
                    var read=await reader.Tool("workspace_inspect",new{scopeId,projectId=project,id=gainId,bindingRevision=revisionExpected});
                    That(match["access"]!["readOnly"]!.GetValue<bool>()&&!read["canPropose"]!.GetValue<bool>()&&
                        read["binding"]!["arguments"]![1]!["literal"].I()==3,"Incorrect scope after restart");
                    await reader.Tool("workspace_inspect",new{scopeId,projectId=project,id=gainId,bindingRevision=revisionExpected,preview=new{name="step",literal=4}},true);
                    await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                    await reader.Tool("workspace_list",args,true);
                    await p.Click(UI("mcp-toggle"));
                    Console.WriteLine("DISCOVERY restart read-only, preview refused, grant revoked");
                }
                string action=Page.State(gainId,"Action");
                await FindStep(p,3);
                Console.WriteLine("LITERAL restart via Browser > Step > 획득 > step = 3, no layout or catalog ID entry");
                await p.Click(LayoutElement("dialog[data-call-port=step] button:first-of-type"));
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                if(extractFlow){
                    string[] Published(int value){
                        string dir=Path.GetDirectoryName(Directory.GetFiles(artifact,"Confectory.App.dll",SearchOption.AllDirectories).Single())!;
                        var data=JsonNode.Parse(File.ReadAllText(Path.Combine(dir,"public-linkage.json")))!;
                        That(data["instanceValues"]![gainId+"#argument:step"].I()==value,"Button value missing from publication");
                        return Directory.GetFiles(dir,"*.dll").Select(path=>Path.GetFileName(path)+"="+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))).Order(StringComparer.Ordinal).ToArray();
                    }
                    var binaries=Published(3);
                    foreach(int value in new[]{4,3}){
                        await FindStep(p,value==4?3:4);
                        await p.Fill(stepInput,value.ToString());
                        await p.Click(LayoutElement("dialog[data-call-port=step] button:last-child"));
                        await p.Wait(Inside(action+".dirty&&!layoutState.open"));
                        await p.Click(Inside(action+".save"));revisionExpected++;
                        await p.Wait(model+".info.revision==="+revisionExpected+"&&"+Inside("!"+action+".dirty"));
                        await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                        var timing=host.ViewBuildTiming().Last();
                        That(timing["Revision"].I()==revisionExpected&&timing["compiled"].I()==0&&Published(value).SequenceEqual(binaries),
                            "Button data recompiled or relinked "+timing);
                        Console.WriteLine("EXTRACT r"+revisionExpected+" step="+value+" compile/link 0, identical "+binaries.Length+" game DLLs");
                    }
                }
            }else if(joinCalls){
                await CheckJoin(p,branchJoin?"a1":"second",PackMerge,"return value + 1;",branchJoin);
                if(pinMaps){
                    string row=Page.State(ChainId+"_Body","$graph");
                    if(linear){
                        await p.Wait(Inside(row+".saved.graph.nodes.some(n=>n.id==='first'&&n.feature==="+J(LineId)+"&&n.arguments.y.constant===-1)"));
                        await p.Eval(Inside(Page.OpenAction(LineId+"_Body")));
                        string nodes=Page.State(LineId+"_Body","$graph")+"?.saved.graph.nodes";
                        await p.Wait(Inside(nodes+"?.filter(n=>n.kind==='call').length===8&&"+nodes+".find(n=>n.id==='step_sum').arguments.right.node==='step_1'"));
                        Console.WriteLine("LINEAR restart r27 eight cells with inserted pin");
                    }else if(repeat)await p.Wait(Inside(row+".saved.graph.entry==='before'&&['first','second'].every((id,i)=>"+row+
                        ".saved.graph.nodes.some(n=>n.id===id&&n.feature==="+J(DuoId)+"&&n.arguments.b0.constant===[-1,2][i]))"));
                    else await p.Wait(Inside(row+".saved.graph.entry==='before'&&"+row+".saved.graph.nodes.find(n=>n.id==='first').arguments.delta.constant==="+(nested?4:3)));
                    if(nested)await p.Wait(Inside(row+".saved.graph.nodes[0].feature==="+J(LevelId)));
                }
                if(!linear)Console.WriteLine(repeat?"REPEAT restart r21 exact cells and independent bindings":nested?"NEST restart r15 exact merge and nested call verified":"JOIN restart r9 exact merge call and saved result verified");
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
            }else if(compose){
                if(rewire){
                    string obj=ChainId+"_Body";
                    await p.Eval(Inside(Page.OpenAction(obj)));
                    await p.Wait(Inside(Page.State(obj,"node:result")+"?.saved.value==='return value + 1;'&&"+Page.State(obj,"$graph")+".saved.graph.nodes[0].feature==='Blank.Panel::Boost'"));
                    Console.WriteLine("REWIRE re-open r13 with changed graph and saved result cell");
                }else await CheckCombined(p,"return value + 1;");
                if(!rewire)Console.WriteLine("COMPOSE restart and Home graph re-open r7");
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
            }else if(screensOnly){
                if(restoreState){
                    await OpenScreen(p);
                    await p.Wait(Inside("layoutState.gameCalls.states.some(s=>s.id==="+J(TwinId)+"&&s.initial===false)&&!layoutState.gameCalls.controls.some(c=>c.id==="+J(MoreExtra)+")"));
                    Same(source,original);
                    pass("Widget state restore exact ID, false initial, local Action draft guard and host restart");
                    return;
                }
                if(lifetime){
                    await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                    await Play(host,p,2);
                    await Offline(true);

                    await OpenScreen(p);
                    await MembershipDialog(p,MoreExtra);await p.Click(LifeElement("#membership-save"));
                    await p.Wait(model+".info.revision===24");
                    revisionExpected=24;
                    await p.Click(Inside(UI("layout-close")));
                    Console.WriteLine("LIFE restored confirmed ID and archived Action r24");
                }
                if(buttons)await ReopenButtons(p);
                await OpenScreen(p);
                await p.Click(Inside("document.querySelector("+J("[data-call-edit='"+left+"']")+")"));
                await p.Wait(Inside("$('widget-call-next')?.value==="+J(ns+"Widget__More")));
                if(outputs)await p.Wait(Inside("document.querySelector('[data-call-output=bonus]')?.value==="+J(ns+"Widget__More")+"&&document.querySelector('[data-call-output=active]')?.value==="+J(FlagId)+"&&document.querySelector('[data-call-literal=delta]')?.value==="+J(multi?"-5":"3")+""));
                if(gates)await p.Wait(Inside("$('widget-call-enabled').value==="+J(FlagId)+"&&$('widget-call-when').value==="+J(FlagId)));
                await p.Click(Inside(UI("widget-call-cancel")));
                if(fork){
                    await p.Click(Inside("document.querySelector("+J("[data-call-edit='"+right+"']")+")"));
                    await p.Wait(Inside("$('widget-call-next')?.value==="+J(ns+"Widget__More")+"&&$('widget-call-when').value==='$result'&&$('widget-call-else').value==="+J(ns+"Widget__Alternate")+"&&document.querySelector('[data-call-input=prior]').value==="+J(FlagId)));
                    await p.Click(Inside(UI("widget-call-cancel")));
                }
                await p.Click(Inside(UI("layout-close")));
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                Console.WriteLine("SCREENS confirmed transition reopened and built r"+revisionExpected);
                if(outputs&&OperatingSystem.IsLinux()){
                    await using var fresh=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
                    await fresh.Initialize();var list=await fresh.Tool("confectory_instances",new{});
                    await fresh.Tool("confectory_connect",new{instanceId=list["instances"]![0]!["instanceId"].S()});
                    await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
                    await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
                    if(multi){
                        await p.Click(UI("mcp-context-list"));
                        await p.Wait(model+".contextChoices?.some(c=>c.function==="+J(MultiId)+")");
                        await p.Click(UI("mcp-context-filter"));
                        await p.Fill(UI("mcp-context-filter"),"no such function");
                        await p.Wait(UI("mcp-context")+".options.length===1");
                        await p.Fill(UI("mcp-context-filter"),"panel DISTRIBUTE");
                        await p.Wait(UI("mcp-context")+".options.length===2");
                        string pos=(await p.Eval(UI("mcp-context")+".options[1].value")).S();
                        await p.Fill(UI("mcp-context"),pos);
                        await p.Fill(UI("mcp-context-filter"),"no such function");
                        await p.Wait(model+".mcpContext?.function==="+J(MultiId)+"&&"+UI("mcp-context")+".options.length===2");
                        await p.Capture(Path.Combine(tools.Evidence,"public-search.png"));
                        Console.WriteLine("DISCOVER Home visible selected contract kept across empty filter");
                    }
                    await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.allowActions");
                    var scope=(await fresh.Tool("confectory_status",new{}))["scope"]!["id"].S();
                    await fresh.Tool("workspace_changes",new{scopeId=scope,projectId=project,actionId=privateTool},true);
                    await p.Click(UI("build"));await host.Artifact(await Job(host,p,"build"));
                    if(multi){
                        var c=await fresh.Tool("workspace_changes",new{scopeId=scope,projectId=project,contextAction=true});
                        That(c["blueprint"]!.GetValue<bool>()&&c["outputs"]!.AsArray().Count==2&&c["approvedTargets"]!.AsArray().Single().S()==target,"Composite context missing");
                        Task<JsonNode> Offer(object action)=>fresh.Tool("workspace_stage",new{scopeId=scope,projectId=project,action});
                        var id=(await Offer(new{operation="registerContext",revision=revisionExpected,target,owner=MultiId,function=MultiId,provider=MultiId+"_Body",signature=c["signature"].S()}))["actionId"].S();
                        await GraphViewPeer(p,fresh,instances,scope,id,target,()=>Job(host,p,"context"));
                        var token=(await Offer(new{operation="invoke",actionId=id,inputs=new{n=2,delta=-5}}))["requestId"].S();
                        string accept="document.querySelector("+J("[data-action-request='"+token+"'] [data-accept=true]")+")";
                        await p.Wait(accept);await p.Click(accept);await Job(host,p,"context");
                        var result=await fresh.Tool("workspace_changes",new{scopeId=scope,projectId=project,actionId=id,requestId=token});
                        That(result["value"].I()==5&&result["outputs"]!["bonus"].I()==9&&result["outputs"]!["active"]!.GetValue<bool>(),"Composite context results");
                        Console.WriteLine("LINK reopened composite public contract via fresh context (2,-5) -> 5,9,true");
                        var linkedGraph=(await Offer(new{operation="linkInputs",actionId=id,
                            links=new[]{new{input="delta",actionId=id,requestId=token,source="bonus"}}}))["actionId"].S();
                        var nextTicket=(await Offer(new{operation="invoke",actionId=linkedGraph,inputs=new{n=2}}))["requestId"].S();
                        var nextButton="document.querySelector("+J("[data-action-request='"+nextTicket+"'] [data-accept=true]")+")";
                        await p.Wait(nextButton);await p.Click(nextButton);await Job(host,p,"context");
                        var routed=await fresh.Tool("workspace_changes",new{scopeId=scope,projectId=project,actionId=linkedGraph,requestId=nextTicket});
                        That(routed["inputs"]![1]!["value"].I()==9&&routed["value"].I()==19&&routed["outputs"]!["bonus"].I()==9&&
                            routed["outputs"]!["active"]!.GetValue<bool>(),"Wrong graph output reuse");
                        Console.WriteLine("LINK composite output bonus=9 to new invocation delta, (2,9) -> 19,9,true");

                    }
                    await MultiOutputAction(p,fresh,scope,target,fail=>VerifyJob(host,p,"context",fail),true,!multi);
                    revisionExpected+=2;
                    if(multi)await GraphViewContract(fresh,scope,target);
                    await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                }
            }else if(instancesOnly){
                await OpenScreen(p,true);
                var launch=Inside("document.querySelector("+J("[data-call-edit='"+left+"']")+")");
                await p.Click(launch);
                await p.Wait(Inside("$('widget-call-editor')?.open&&$('widget-call-result').value.endsWith('___One')&&$('widget-call-result').options.length===4"));
                await p.Click(Inside("document.querySelector('#widget-call-editor summary')"));
                await p.Click(Inside("document.querySelector('[data-open-state$=___Two]')"));
                await p.Wait(Inside(Page.State(ns+"Widget__State___Two","Initial")+"?.saved.value==="+(batch?12:10)));
                await p.Click(Inside(UI("layout-close")));
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                Console.WriteLine("INSTANCE restart Home opened Two via Widget editor, confirmed typed initial and independent targets");
            }else if(widgets){
                await OpenScreen(p,true);
                await using var fresh=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
                await fresh.Initialize();var list=await fresh.Tool("confectory_instances",new{});
                await fresh.Tool("confectory_connect",new{instanceId=list["instances"]![0]!["instanceId"].S()});
                await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
                await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active");
                async Task<JsonNode> Pending(bool readOnly){
                    string scopeId=(await fresh.Tool("confectory_status",new{}))["scope"]!["id"].S();
                    var button=(await fresh.Tool("workspace_list",new{scopeId,projectId=project}))["widget"]!["controls"]![0]!;
                    var value=button["binding"]!.DeepClone();
                    That(value["arguments"]![2]!["literal"].I()==6,"Restart lost follow-up binding");
                    value["arguments"]![2]!["literal"]=7;
                    return await fresh.Tool("workspace_stage",new{scopeId,projectId=project,revision=16,
                        changes=new[]{new{id=left,field="Action",version=button["version"].I(),value}}},readOnly);
                }
                await Pending(true);await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active");
                string race=(await Pending(false))["task"].S();
                await p.Click(UI("mcp-toggle"));
                await p.Wait(Prop(root,"Initial")+".value==='3'&&"+Prop(left,"Y")+".value==='100'&&"+Prop(left,"Text")+".value==='두 점 획득'&&"+Prop(right,"Text")+".value==='세 배로'");
                foreach(string ctrl in new[]{flag,word}){
                    var select=Inside("document.querySelector("+J("[data-layout-select='"+ctrl+"']")+")");
                    await p.Wait(select+"!=null");
                    if(!(await p.Eval(select+".checked"))!.GetValue<bool>())await p.Click(select);
                    await p.Wait(Prop(ctrl,"Initial")+"!=null");
                }
                await p.Wait(Prop(left,"Action")+".value==="+J(ns+"Adjust")+"&&"+Prop(right,"Action")+".value==="+J(ns+"Flip"));
                await p.Wait(Prop(flag,"Initial")+".type==='checkbox'&&!"+Prop(flag,"Initial")+".checked&&"+Prop(word,"Initial")+".value==='대기'");
                await p.Click(Prop(flag,"Initial"));await p.Fill(Prop(word,"Initial"),"편집");
                await p.Wait(Inside("layoutDirty().length===2&&!$('layout-save').disabled"));await p.Click(Inside(UI("layout-save")));
                await p.Wait(model+".info.revision===17&&!"+Inside(UI("layout-undo"))+".disabled");
                await p.Click(Inside(UI("layout-undo")));await p.Wait(model+".info.revision===18&&!"+Prop(flag,"Initial")+".checked&&"+Prop(word,"Initial")+".value==='대기'");
                string activeScope=(await fresh.Tool("confectory_status",new{}))["scope"]!["id"].S();
                var stale=await fresh.Tool("workspace_changes",new{scopeId=activeScope,projectId=project,task=race});
                That(!stale[0]!["review"]!["current"]!.GetValue<bool>(),"Initial changed and restored but stale review remained");
                Console.WriteLine("ROUTES read-only denied, pending literal-only change invalidated by owner Initial Save and Undo");
                revisionExpected=18;
                await p.Click(Inside(UI("layout-close")));
                Console.WriteLine("WIDGET restart r16, user Save r17 and grouped typed Undo r18");
                await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
            }
            if(firstSchema){
                foreach(var (item,expected) in new[]{("First",4),("Second",7)}){
                    await p.Eval(Inside(Page.OpenAction(ns+item)));
                    await p.Wait(Inside(Page.State(ns+item,"Count")+"?.saved.value==="+expected));
                }
                foreach(var item in new[]{"Alpha","Beta"}){
                    await p.Eval(Inside(Page.OpenAction(ns+item)));
                    var fieldState=Page.State(ns+item,"Link");
                    await p.Wait(Inside(fieldState+"?.saved.value&&JSON.parse("+fieldState+".saved.value).$ref==="+J(ns+"Second")));
                }
                var replayUses=await p.Eval(Inside("call('/api/reference-uses?kind=impact&source='+encodeURIComponent("+J(ns+"First")+"))"));
                That(replayUses!["history"]!.AsArray().Count==2&&replayUses["current"]!.AsArray().Single()!["positions"]!.ToJsonString()=="[1]","Incorrect reverse replay");
                Console.WriteLine("REFERENCE restart both stable links and reverse history retained");
                foreach(var (item,expected) in new[]{("North",6),("South",0),("East",1)}){
                    await p.Eval(Inside(Page.OpenAction(ns+item)));
                    await p.Wait(Inside(Page.State(ns+item,"Rank")+"?.saved.value==="+expected));
                }
                Console.WriteLine("GROWTH restart 6, 0, 1 preserved");
                await using var peer=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
                await peer.Initialize();var engines=await peer.Tool("confectory_instances",new{});
                var endpoint=new{instanceId=engines["instances"]![0]!["instanceId"].S()};
                await peer.Tool("confectory_connect",endpoint);
                await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
                await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
                await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.allowActions");
                string scopeId=(await peer.Tool("confectory_status",new{}))["scope"]!["id"].S();
                Task<JsonNode> StageTool(object action,bool fail=false)=>peer.Tool("workspace_stage",new{scopeId,projectId=project,action},fail);
                var pairCode=(await StageTool(new{operation="requestPair"}))["pairCode"].S();
                await p.Click(UI("mcp-toggle"));await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
                await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
                await p.Wait(model+".helperState?.state==='ready'&&"+model+".helperSelected==='chief'",120);
                await p.Click(Shelf("open"));await p.Wait(Shelf("pick")+"?.options.length===2");
                await p.Fill(Shelf("pick"),savedMetric);await p.Fill(Shelf("code"),pairCode);
                await p.Click(Shelf("restore"));await p.Click(Shelf("confirm"));
                string control="document.querySelector('[data-chat-field=amount]')";
                await p.Wait(control);
                var paired=(await peer.Tool("workspace_changes",new{scopeId,projectId=project,pairCode}))["tools"]!.AsArray().Single()!;
                string actionId=paired["actionId"].S();
                Task<JsonNode> Details()=>peer.Tool("workspace_changes",new{scopeId,projectId=project,actionId});
                var saved=await Details();
                var view=saved["views"]!.AsArray().Single()!;
                var old=view["viewId"].S();
                That(view["output"].S()=="Rank"&&view["controls"]![0]!["field"].S()=="Rank"&&saved["chat"]!["snapshot"]==null&&
                    (await p.Eval(control+".value===''"))!.GetValue<bool>(),"Restore silently changed bindings or persisted chat state");
                var example=ns+"North";
                var bindings=(await peer.Tool("workspace_changes",new{scopeId,projectId=project,actionId,example}))["bindings"]!;
                That(bindings["fieldsByType"]!["int"]!.AsArray().Any(x=>x.S()=="Bonus"),"Missing new field");
                object Edit(string id,params (string port,string field)[] changes)=>new{operation="rebindView",actionId,viewId=id,
                    links=changes.Select(x=>new{x.port,x.field}).ToArray()};
                await StageTool(Edit(old,("amount","Bonus"),("$result","Ready")),true);
                await StageTool(Edit(old,("amount","Bonus"),("amount","Bonus")),true);
                await StageTool(Edit(old,("bad","Bonus")),true);
                var edit=Edit(old,("amount","Bonus"));
                await using(var other=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env))){
                    await other.Initialize();await other.Tool("confectory_connect",endpoint);
                    await other.Tool("workspace_stage",new{scopeId,projectId=project,action=edit},true);
                    await other.Tool("workspace_changes",new{scopeId,projectId=project,actionId,example,checkAddition=new{name="Other",type="int",value=1}},true);
                }
                var preview=await peer.Tool("workspace_changes",new{scopeId,projectId=project,actionId,preview=edit});
                That(preview["valid"]!.GetValue<bool>()&&(await Details())["views"]![0]!["viewId"].S()==old,"Preview changed view");
                await p.Fill(control,"34567");
                var rebound=await StageTool(edit);
                await StageTool(edit,true);
                var active=rebound["viewId"].S();
                That(rebound["controls"]![0]!["field"].S()=="Bonus"&&rebound["output"].S()=="Rank"&&rebound["caption"].S()=="Label"&&
                    JsonNode.DeepEquals(saved["chat"],(await Details())["chat"])&&(await p.Eval(control+".value==='34567'"))!.GetValue<bool>(),"Sibling binding or chat changed");
                Console.WriteLine("PORTS restored after restart and new Build; wrong type, partial, duplicate, foreign client, stale rejected; explicit input only");
                await p.Click(UI("helper-toggle"));await p.Click(UI("mcp-toggle"));await p.Click(UI("mcp-refresh"));
                await OpenPrivateDocument(p,example,active);
                var box="document.querySelector("+J("[data-helper-object='"+example+"']")+")";
                await p.Wait(Inside(box+"?.textContent.includes('Bonus 확정값 4')"));
                await p.Click(Inside(box+".querySelector('[data-helper-run]')"));await Job(host,p,"context");
                await p.Wait(Inside(box+".textContent.includes('반환값 6 · Rank')"));
                var outputEdit=await StageTool(Edit(active,("$result","Bonus")));
                That(outputEdit["output"].S()=="Bonus"&&outputEdit["controls"]![0]!["field"].S()=="Bonus"&&Frames(store).Count==19,
                    "Output rebind lost input or saved automatically");
                Console.WriteLine("PORTS Home reopened Bonus=4 → approved Boost(4)=6 → Rank, then explicit result-only edit to Bonus, no project Save");
                Console.WriteLine("SCHEMA restart both objects and user field retained");
            }
            await p.Eval(Inside(Page.OpenAction(provider)));
            await p.Wait(Inside(Page.State(provider,field)+"?.saved.value==="+J(editableInput?"return amount + step;":"return amount + 2;")));
            await Play(host,p,editableInput?0:widgets&&!instancesOnly&&!screensOnly?3:2);
            if(firstSchema){
                var rosterField=Page.State(ns+"Beta","Members");
                await p.Eval(Inside(Page.OpenAction(ns+"Beta")));
                await p.Click(Inside(rosterField+".section.querySelector('[data-add-reference]')"));
                const string select="document.querySelector('[data-member-picker] select')";
                await p.Wait(Inside(select+"?.options.length>=2"));
                await p.Fill(Inside(select),ns+"First");
                await p.Click(Inside("document.querySelector('[data-member-connect]')"));
                await p.Wait(Inside(rosterField+".dirty&&!"+rosterField+".save.disabled"));
                await p.Click(Inside(rosterField+".save"));await p.Wait(model+".info.revision===20");
                That(Frames(store).Last().Commit["WorkerOrigin"]==null&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1,"Owner list Save scope");
                await p.Wait(Inside("!"+rosterField+".dataUndo.disabled"));
                await p.Click(Inside(rosterField+".dataUndo"));await p.Wait(model+".info.revision===21");
                await p.Wait(Inside(rosterField+".saved.value==='[]'"));
                Console.WriteLine("LIST Home append, direct Save and Undo after restart");
            }
            if(batch){
                if(!(await p.Eval(Inside("!document.getElementById('history').hidden")))!.GetValue<bool>())
                    await p.Click(Inside(UI("history-toggle")));
                await p.Click(Inside("document.querySelector('[data-field-undo=\"5\"]')"));
                await p.Wait(model+".info.revision===9");
                var undo=Frames(store).Last().Commit["Changes"]!.AsArray();
                That(undo.Count==2&&undo[0]!["Value"].I()==0&&undo[1]!["Value"].I()==10,"Batch Undo lost basis");
                Console.WriteLine("BATCH restart approved Play, Undo r5 as one group r9 after unrelated route edits");
            }
            if(extractFlow){
                restartPort=host.Port;
                await FindStep(p,3);
                await p.Fill(stepInput,"8");
                await p.Click(LayoutElement("dialog[data-call-port=step] button:last-child"));
                await p.Wait(Inside(Page.State(gainId,"Action")+".dirty&&privateSave.Safe()"));
            }
        }
        if(extractFlow){
            await using var host=await StartHome(config,restartPort,environment:env,traceLinux:false);
            await using var profile=await Browser.Launch(tools,persistentProfile:stepProfile);
            await using var p=await Owner(host,profile);
            await FindStep(p,3,8);
            var action=Page.State(gainId,"Action");
            await p.Wait(Inside(action+".dirty&&"+action+".checkpointRecovered"));
            var saved=await p.Eval(Inside("readSnapshot("+J(gainId)+").then(r=>r.fields.Action.value)"));
            That(Frames(store).Count==revisionExpected&&JsonNode.DeepEquals(saved,await p.Eval(Inside(action+".saved.value"))),
                "Private caller draft changed confirmed action on restart");
            Console.WriteLine("STEP restart Home and Chromium: confirmed Finder and server unchanged at 3, private pin restored to 8");
        }
        Same(source,original);
        await Offline(false);
        if(multi&&OperatingSystem.IsLinux()){
            await using var host=await StartHome(config,environment:env);
            await using var p=await Owner(host);
            await using var peer=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
            await peer.Initialize();var list=await peer.Tool("confectory_instances",new{});
            await peer.Tool("confectory_connect",new{instanceId=list["instances"]![0]!["instanceId"].S()});
            await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
            await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
            await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.allowActions");
            var scopeId=(await peer.Tool("confectory_status",new{}))["scope"]!["id"].S();
            await GraphViewContract(peer,scopeId,target);
            var widget=(await peer.Tool("workspace_list",new{scopeId,projectId=project}))["widget"]!;
            var fn=widget["outputFunctions"]!.AsArray().Single(r=>r!["id"].S()==MultiId)!;
            var calls=fn["calls"]!.DeepClone();
            calls[0]!["arguments"]!["delta"]!["constant"]=8;
            var request=new{scopeId,projectId=project,site=root,revision=revisionExpected,name="Distribute",function=MultiId,
                signature=fn["signature"].S(),type="int",calls};
            string pending=(await peer.Tool("workspace_stage_function",request))["task"].S();
            await p.Click(UI("mcp-refresh"));
            await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(pending)+")");
            await p.Fill(UI("mcp-proposals"),pending);
            await OpenFreshReview(p,"mcp-review-open",pending,model+".workerReview.native");
            await GraphViewContract(peer,scopeId,target);
            await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision==="+(revisionExpected+1));
            var view=(await peer.Tool("workspace_inspect",new{scopeId,projectId=project,id=GraphViewId}))["projectView"]!;
            That(view["binding"]==null&&view["target"].S()==ns+"Example","Changed implementation reused prior View proof");
            Console.WriteLine("GRAPH VIEW same signature, pending harmless, confirmed changed body disabled binding and kept document");
            Same(source,original);
        }
        async Task Offline(bool retired){
        // The owner-enrolled catalog forbids export. Exercise only this disposable
        // developer-owned build's real modular payload, with no project or host.
        var app=Directory.GetFiles(artifact,"Confectory.App.dll",SearchOption.AllDirectories).Single();
        var output=Path.GetDirectoryName(app)!;
        var standalone=Path.Combine(tools.Root,retired?(rewire?"r12-only":"retired-only"):"player-only");
        Directory.CreateDirectory(standalone);
        foreach(var path in Directory.GetFiles(output))
        {
            string file=Path.GetFileName(path);
            if(!(file.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)||file is "run" or "Confectory.App.runtimeconfig.json" or "public-linkage.json" or "connection-preview-v1.json"))continue;
            var bytes=File.ReadAllBytes(path);
            foreach(var marker in new[]{privateScope,privateTool,secret,hash,"987654","Confectory.Mcp","tools-v1-","personal-helper-tools-v1",instances,"LocalWebProbe","NativeAcceptance","chatFixture"})
                That(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker))<0&&bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(marker))<0,"Unexpected private artifact "+file);
            File.Copy(path,Path.Combine(standalone,file));
        }
        var linkage=File.ReadAllText(Path.Combine(standalone,"public-linkage.json"));
        That(linkage.Contains(function)&&linkage.Contains(provider)&&linkage.Contains(ns+(editableInput?"Reset_Body":"Triple_Body"))&&Directory.GetFiles(standalone,"Pack_*.dll").Length>0,"Missing runtime declarations");
        if(eventFlow&&!retired)That(linkage.Contains(ns+"Twosteps"),"Missing composed event");
        if(multi)That(linkage.Contains(MultiId)&&linkage.Contains(ns+"Relay")&&linkage.Contains(CheckId)&&!linkage.Contains(SplitId),"Wrong multi closure");
        else if(outputs)That(linkage.Contains(SplitId)&&linkage.Contains("Test.Numeric::Divide"),"Output provider absent");
        if(gates)That(linkage.Contains(FlipId)&&linkage.Contains("Test.Numeric::Invert"),"Missing compiled boolean function");
        if(repeat)That(new[]{DuoId,TwiceId,LevelId,ScaleId,PackMerge,TraceId}.All(id=>linkage.Contains(id))&&!linkage.Contains("Test.Idle::"),"Missing repeat dependency");
        else if(packLinks)That(linkage.Contains(MathId)&&linkage.Contains("Test.Numeric::Compute")&&
            (joinCalls?linkage.Contains(PeerBoost)&&linkage.Contains(PackMerge):!linkage.Contains("Test.Second::"))&&!linkage.Contains("Test.Idle::"),"Wrong active pack");
        var info=new System.Diagnostics.ProcessStartInfo(tools.Dotnet){WorkingDirectory=standalone,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        info.ArgumentList.Add("Confectory.App.dll");
        info.Environment.Clear();info.Environment["DOTNET_ROOT"]=Path.GetDirectoryName(tools.Dotnet);
        info.Environment["TMPDIR"]=tools.BuildTemp;
        using var playerOnly=System.Diagnostics.Process.Start(info)!;
        if(editableInput){
            foreach(string key in new[]{"Enter","Enter","Space"})await playerOnly.StandardInput.WriteLineAsync(key);
        }else if(compose){
            foreach(string key in new[]{"Enter","Space","Enter","Enter"})await playerOnly.StandardInput.WriteLineAsync(key);
        }else if(retired){
            foreach(string key in new[]{"KeyA","Enter","KeyA"})await playerOnly.StandardInput.WriteLineAsync(key);
        }else if(buttons){
            foreach(string key in new[]{"KeyB","KeyA","Enter","KeyA","KeyB","Enter"})await playerOnly.StandardInput.WriteLineAsync(key);
        }else if(fork){
            foreach(string key in new[]{"Enter","Enter","Space","Enter","Space","Enter","Space","Enter","Space"})
                await playerOnly.StandardInput.WriteLineAsync(key);
        }else if(gates){
            foreach(string key in new[]{"Enter","Enter","Space","Enter","Enter","Space","Enter","Space","Enter"})
                await playerOnly.StandardInput.WriteLineAsync(key);
        }else if(screensOnly){
            foreach(string key in new[]{"Enter","Enter","Space","Enter","Space"})await playerOnly.StandardInput.WriteLineAsync(key);
        }else{await playerOnly.StandardInput.WriteLineAsync("Space");await playerOnly.StandardInput.WriteLineAsync("Enter");}
        if(widgets&&!instancesOnly&&!screensOnly&&!editableInput){await playerOnly.StandardInput.WriteLineAsync("KeyA");await playerOnly.StandardInput.WriteLineAsync("KeyB");await playerOnly.StandardInput.WriteLineAsync("KeyA");}
        playerOnly.StandardInput.Close();
        await playerOnly.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        string stdout=await playerOnly.StandardOutput.ReadToEndAsync();
        if(editableInput){
            if(blocks&&!retired){
                var tests=stdout.Split('\n').Select(x=>x.Trim()).Where(x=>x.StartsWith("Test ")).ToArray();
                That(tests.SequenceEqual(new[]{"Test 3","Test -1",extractFlow?"Test 8":"Test 7"}),"Wrong branching "+stdout);
                var named=stdout.Split('\n').Select(x=>x.Trim()).Where(x=>x.StartsWith("Split ")||x.StartsWith("Finish ")).ToArray();
                That(named.SequenceEqual(extractFlow?new[]{"Split 4","Finish 5 False","Finish 37 True","Split 9","Finish 10 False"}:new[]{"Split 3","Finish 4 True","Split 7","Finish 8 False"}),"Named output mismatch "+stdout);
                Console.WriteLine("PORTS separate player "+string.Join(", ",named));
                Console.WriteLine("BLOCKS standalone outer true, nested false, outer false "+string.Join(", ",tests));
            }
            var values=stdout.Split('\n').Select(x=>x.Trim()).Where(x=>x.StartsWith("Board  /  Points = ")).ToArray();
            int step=retired?2:extractFlow?5:eventFlow?4:3;
            That(playerOnly.ExitCode==0&&values.SequenceEqual(new[]{0,step,step*2,0}.Select(n=>"Board  /  Points = "+n)),"Unexpected player results "+stdout);
            Console.WriteLine("LITERAL isolated player "+string.Join(" | ",values));
            if(!retired)pass("Editable Widget inputs: blank project, approved MCP, Save Undo, follow-up, restart, detached Play and isolated players");
            return;
        }
        if(branchJoin){
            var actual=stdout.Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).Where(x=>
                x.StartsWith("Nested ")||x.StartsWith("Guard ")||x.StartsWith("Arm ")||x.StartsWith("Merge ")||x.StartsWith("Board  /")).ToArray();
            Console.WriteLine("BRANCH standalone "+string.Join(" | ",actual));
            if(linear){
                That(linkage.Contains(LineId)&&playerOnly.ExitCode==0&&actual.SequenceEqual(new[]{"Board  /  Points = 2 / 조건 [Flag] = False",
                    "Nested 4","Nested 3","Guard true","Nested 2","Nested 1","Nested 3","Merge 0,2,-1","Nested 3","Nested 4","Merge 3,2,1","Board  /  Points = 5 / 조건 [Flag] = False",
                    "Guard true","Board  /  Points = 5 / 조건 [Flag] = True",
                    "Nested 7","Nested 6","Guard false","Nested 5","Nested 4","Nested 2","Nested 1","Merge 3,3,0","Merge 6,5,1","Board  /  Points = 11 / 조건 [Flag] = True",
                    "Nested 13","Nested 12","Guard false","Nested 11","Nested 10","Nested 2","Nested 1","Merge 9,9,0","Merge 18,11,1","Board  /  Points = 29 / 조건 [Flag] = True"}),"Linear invocation trace "+stdout);
                pass("LINEAR one producer to two consumers, eight cells, selective branch, deployment and private exclusions");return;
            }
            if(repeat){
                That(playerOnly.ExitCode==0&&actual.SequenceEqual(new[]{"Board  /  Points = 2 / 조건 [Flag] = False",
                    "Nested 4","Nested 3","Guard true","Nested 2","Nested 1","Nested -1","Nested -2","Merge 0,0,-3","Merge 3,2,1","Board  /  Points = 5 / 조건 [Flag] = False",
                    "Guard true","Board  /  Points = 5 / 조건 [Flag] = True",
                    "Nested 7","Nested 6","Guard false","Nested 5","Nested 4","Nested 2","Nested 1","Merge 3,3,0","Merge 6,5,1","Board  /  Points = 11 / 조건 [Flag] = True",
                    "Nested 13","Nested 12","Guard false","Nested 11","Nested 10","Nested 2","Nested 1","Merge 9,9,0","Merge 18,11,1","Board  /  Points = 29 / 조건 [Flag] = True"}),"Repeated invocation trace "+stdout);
                pass("REPEAT same pack twice, same composition twice, one arm, per-cell return reuse, no private data");return;
            }
            if(nested){
                That(linkage.Contains(LevelId)&&linkage.Contains(ScaleId)&&linkage.Contains(TraceId)&&playerOnly.ExitCode==0&&
                    actual.SequenceEqual(new[]{"Board  /  Points = 2 / 조건 [Flag] = False",
                    "Nested 4","Nested 3","Guard true","Arm true 2","Merge 6,2,1","Board  /  Points = 8 / 조건 [Flag] = False",
                    "Guard true","Board  /  Points = 8 / 조건 [Flag] = True",
                    "Nested 10","Nested 9","Guard false","Arm false 8","Merge 6,8,1","Board  /  Points = 14 / 조건 [Flag] = True",
                    "Nested 16","Nested 15","Guard false","Arm false 14","Merge 12,14,1","Board  /  Points = 26 / 조건 [Flag] = True"}),"Nested call order or linkage "+stdout);
                pass("NEST Combine -> Level -> Scale, each explicit call once, separate deployment without private data");
                return;
            }
            if(pinMaps){
                That(playerOnly.ExitCode==0&&actual.SequenceEqual(new[]{"Board  /  Points = 2 / 조건 [Flag] = False",
                    "Guard true","Arm true 4","Merge 7,2,1","Board  /  Points = 9 / 조건 [Flag] = False",
                    "Guard true","Board  /  Points = 9 / 조건 [Flag] = True",
                    "Guard false","Arm false 9","Merge 7,9,1","Board  /  Points = 16 / 조건 [Flag] = True",
                    "Guard false","Arm false 16","Merge 14,16,1","Board  /  Points = 30 / 조건 [Flag] = True"}),"Wrong branch arguments/count "+stdout);
                pass("PINS before return + constant, independent false input + constant, one arm and one join, private data excluded");
                return;
            }
            That(playerOnly.ExitCode==0&&actual.SequenceEqual(new[]{"Board  /  Points = 2 / 조건 [Flag] = False",
                "Guard true","Arm true 2","Merge 3,2,1","Board  /  Points = 5 / 조건 [Flag] = False",
                "Guard true","Board  /  Points = 5 / 조건 [Flag] = True",
                "Guard false","Arm false 5","Merge 4,5,1","Board  /  Points = 9 / 조건 [Flag] = True",
                "Guard false","Arm false 9","Merge 8,9,1","Board  /  Points = 17 / 조건 [Flag] = True"}),"Wrong branch count or result "+stdout);
            pass("BRANCH guard once, only selected arm, assigned result into merge, private tools excluded");
            return;
        }
        if(joinCalls){
            var trace=stdout.Split('\n',StringSplitOptions.RemoveEmptyEntries).Where(x=>x.StartsWith("Join ")||x.StartsWith("Board  /")).Select(x=>x.Trim()).ToArray();
            That(playerOnly.ExitCode==0&&trace.SequenceEqual(new[]{"Board  /  Points = 2 / 조건 [Flag] = False","Board  /  Points = 2 / 조건 [Flag] = True",
                "Join A 2+1","Join B 2-1","Join C 3,1,1","Board  /  Points = 6 / 조건 [Flag] = True",
                "Join A 6+1","Join B 6-1","Join C 7,5,5","Board  /  Points = 18 / 조건 [Flag] = True"}),"Join trace "+stdout+await playerOnly.StandardError.ReadToEndAsync());
            Console.WriteLine("JOIN standalone "+string.Join(" | ",trace));
            using var failure=System.Diagnostics.Process.Start(info)!;
            foreach(string key in new[]{"Space","Enter","Enter","Enter"})await failure.StandardInput.WriteLineAsync(key);
            failure.StandardInput.Close();
            await failure.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            var failed=await failure.StandardOutput.ReadToEndAsync();var err=await failure.StandardError.ReadToEndAsync();
            That(failure.ExitCode!=0&&failed.Trim().EndsWith("Join C 19,17,17")&&(err+failed).Contains("Deliberate join failure"),"Unexpected join exception "+failed+err);
            pass("JOIN two producers once, three input merge, shared return reused, exception before assignment, private tools excluded");
            return;
        }
        if(compose){
            var events=stdout.Split('\n',StringSplitOptions.RemoveEmptyEntries).Where(x=>x.StartsWith("Second#")||x.StartsWith(rewire?"Board [":"Board  /")).Select(x=>x.Trim());
            That(playerOnly.ExitCode==0&&events.SequenceEqual(rewire?new[]{"Board [Board] = 2 / 조건 [Flag] = False","Board [Board] = 2 / 조건 [Flag] = True",
                retired?"Second#1 input=6":"Second#1 input=4","Board [More] = 8 / 조건 [Flag] = True",retired?"Second#2 input=27":"Second#2 input=9",retired?"Board [Board] = 30 / 조건 [Flag] = True":"Board [Board] = 12 / 조건 [Flag] = True"}:new[]{"Board  /  Points = 2 / 조건 [Flag] = False","Board  /  Points = 2 / 조건 [Flag] = True",
                "Second#1 input=4","Board  /  Points = 7 / 조건 [Flag] = True","Second#2 input=9","Board  /  Points = 12 / 조건 [Flag] = True"}),"Composition output "+stdout+await playerOnly.StandardError.ReadToEndAsync());
            Console.WriteLine("COMPOSE offline "+string.Join(" | ",events));
            using var failure=System.Diagnostics.Process.Start(info)!;
            foreach(string key in new[]{"Space","Enter","Enter","Enter"})await failure.StandardInput.WriteLineAsync(key);
            failure.StandardInput.Close();
            await failure.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            var failed=await failure.StandardOutput.ReadToEndAsync();var err=await failure.StandardError.ReadToEndAsync();
            That(failure.ExitCode!=0&&failed.Trim().EndsWith(rewire&&retired?"Second#3 input=90":"Second#3 input=14")&&(err+failed).Contains("Deliberate second call failure"),"Unexpected exception boundary "+failed+err);
            pass("COMPOSE native Blueprint + project and pack calls, isolated offline result, second call throws before assignment");
            return;
        }
        if(screensOnly){
            var titles=stdout.Split('\n',StringSplitOptions.RemoveEmptyEntries).Where(x=>x.StartsWith("Board [",StringComparison.Ordinal)).Select(x=>x.Trim());
            if(buttons){
                string Summary(string screen,int n)=>"Board ["+screen+"] = "+n+" / 허용 [On] = True";
                if(retired){
                    That(playerOnly.ExitCode==0&&titles.SequenceEqual(new[]{Summary("Board",2),Summary("Board",4),Summary("More",5)}),"Archived button ran "+stdout);
                    Console.WriteLine("LIFE removed module-only "+stdout.Trim());return;
                }
                That(playerOnly.ExitCode==0&&titles.SequenceEqual(new[]{Summary("Board",2),Summary("Board",4),Summary("More",5),
                    Summary("More",15),Summary("Board",7),Summary("More",18)}),"Added button offline mismatch "+stdout);
                Console.WriteLine("BUTTON offline "+stdout.Trim());
                if(lifetime)pass("Widget membership exact ID, remove/restore, guards, batch Undo, Home and standalone");
                pass("MCP add existing project and pack calls on sibling screen and same key on first, owner Save Undo restart Play offline");return;
            }
            if(gates){
                string Line(string screen,int n,bool flag)=>"Board ["+screen+"] = "+n+" / 조건 [Flag] = "+flag+" / 조건 [Twin] = True";
                if(outputs){
                    var actual=stdout.Split('\n').Select(x=>x.Trim()).Where(x=>x.StartsWith("Board [")||x.StartsWith(multi?"Check ":"Split "));
                    That(playerOnly.ExitCode==0&&actual.SequenceEqual(multi?new[]{Line("Board",2,false),Line("Board",2,true),
                        "Check 2","Check 0","Check 1","Check 3","Check 6","Check 3",Line("More",9,true),"Check 9",Line("More",14,true),Line("More",14,false),"Check 14",Line("More",19,false),
                        Line("Board",5,true),"Check 5",Line("Board",8,false)}:new[]{Line("Board",2,false),Line("Board",2,true),
                        "Split 2 9 True",Line("More",9,true),Line("More",14,true),Line("More",14,false),Line("More",19,false),
                        Line("Board",5,true),"Split 5 12 False",Line("Board",8,false)}),"Output state or duplicate call "+stdout);
                    Console.WriteLine("OUTPUTS offline "+string.Join(" | ",actual));
                    using var failure=System.Diagnostics.Process.Start(info)!;
                    foreach(string key in new[]{"Space","Enter","Space","Space","Enter","Space","Enter"})
                        await failure.StandardInput.WriteLineAsync(key);
                    failure.StandardInput.Close();
                    await failure.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
                    var failed=await failure.StandardOutput.ReadToEndAsync();var err=await failure.StandardError.ReadToEndAsync();
                    That(failure.ExitCode!=0&&failed.Trim().EndsWith(multi?"Check 8":"Split 8 15 False")&&(failed+err).Contains(multi?"Deliberate check failure":"Deliberate failure after outputs"),
                        "Unexpected publication after provider failure "+failed+err);
                    pass(multi?"MULTI sequential call returns to named exports, stable caller, Save and Undo, restart, two calls, offline, exception before publication":
                        "OUTPUTS approved pack, Home Save Undo, independent states, true/false transition, two calls, restart, isolated deployment, failure before publication");return;
                }
                if(fork){
                    That(playerOnly.ExitCode==0&&titles.SequenceEqual(new[]{Line("Board",2,false),Line("More",5,true),Line("Board",2,true),
                        Line("Alternate",7,false),Line("Board",2,false),Line("More",10,true),Line("Board",2,true),Line("Alternate",9,false)})&&
                        stdout.Split('\n').Where(x=>x.StartsWith("Flip#",StringComparison.Ordinal)).Select(x=>x.Trim())
                            .SequenceEqual(new[]{"Flip#1","Flip#2","Flip#3","Flip#4"}),"Wrong branches or call count "+stdout);
                    Console.WriteLine("FORK offline "+stdout.Trim());
                    pass("MCP two-way bool result, owner edits, Undo, restart, keyboard and mouse, four calls and standalone");return;
                }
                That(playerOnly.ExitCode==0&&titles.SequenceEqual(new[]{Line("Board",2,false),Line("Board",2,true),
                    Line("More",5,true),Line("More",10,true),Line("More",10,false),Line("More",15,false),
                    Line("Board",5,true),Line("More",15,true)}),"Unexpected conditional output "+stdout);
                Console.WriteLine("GUARD offline "+stdout.Trim());
                pass("MCP boolean state and result guards, approved pack, Home Undo, restart, keyboard and mouse, standalone");return;
            }
            That(playerOnly.ExitCode==0&&titles.SequenceEqual(packLinks?
                new[]{"Board [Board] = 2","Board [More] = 5","Board [More] = 10","Board [Board] = 15","Board [More] = 10","Board [Board] = 54"}:
                new[]{"Board [Board] = 2","Board [More] = 5","Board [More] = 7",
                "Board [Board] = 12","Board [More] = 7","Board [Board] = 42"}),"Separate player mismatch "+stdout);
            Console.WriteLine("SCREENS standalone "+stdout.Trim());
            pass("MCP independent documents, approved transitions and saved layout, shared and local values, Undo and offline Play");return;
        }
        if(instancesOnly){
            var captions=stdout.Split('\n',StringSplitOptions.RemoveEmptyEntries).Where(x=>x.Contains("Points = ")).Select(x=>x.Trim());
            That(playerOnly.ExitCode==0&&captions.SequenceEqual(new[]{"0","1","2"}.Select(i=>
                "Board  /  Points = 2 / 값 [One] = "+(batch?(i=="2"?8:6):(i=="2"?5:3))+" / 값 [Two] = "+(batch?(i=="0"?12:14):(i=="0"?10:12)))),"Independent output mismatch "+stdout);
            Console.WriteLine("INSTANCE standalone "+stdout.Trim());
            pass("MCP independent states before Widget, typed reuse, owner Save, review, Undo, restart, Play and offline output");return;
        }
        That((!widgets||stdout.Contains("두 점 획득")&&stdout.Contains("세 배로"))&&playerOnly.ExitCode==0&&stdout.Split('\n',StringSplitOptions.RemoveEmptyEntries).Where(x=>x.Contains("Points = ")).Select(x=>x.Trim())
            .SequenceEqual(widgets?new[]{"3 / Ready = False / Message = 대기","3 / Ready = True / Message = 대기","-3 / Ready = True / Message = 대기","-3 / Ready = False / Message = 대기","-3 / Ready = False / Message = 완료","-3 / Ready = True / Message = 완료"}.Select(x=>"Board  /  Points = "+x):new[]{"Board  /  Points = 2","Board  /  Points = 6","Board  /  Points = 8"}),"Offline mismatch "+stdout+await playerOnly.StandardError.ReadToEndAsync());
        Console.WriteLine("PANEL offline module folder files="+Directory.GetFiles(standalone).Length+" reverse inputs Space Enter: "+stdout.Trim());
        if(widgets){
            // A second store with identical qualified names cannot resolve
            // another project's fields or inherit its approved values.
            var sibling=source+"-sibling";Copy(blank,sibling);
            foreach(var pack in new[]{"ui-order","window-placement","base-ui","runtime-base","run-surface","frame-control"})
                Copy(Path.Combine(tools.Repo,"packs",pack),Path.Combine(sibling,"packs",pack));
            Copy(Path.Combine(tools.Repo,"targets","dotnet"),Path.Combine(sibling,"dotnet"));
            Write(sibling,"project.cproj",File.ReadAllText(Path.Combine(source,"project.cproj")));
            var secondStore=sibling+"-store";var(secondApproval,_)=await tools.Inspect(sibling,secondStore);
            string path=sibling+"-home.json";
            File.WriteAllText(path,J(new{mcpInstances=instances,projects=new[]{new{id=project,label="Sibling",root=sibling,
                store=secondStore,projectFile=Path.Combine(sibling,"project.cproj"),approval=secondApproval,collaborationOwnerHash=hash,frameRuntime=true,localSupervision=channel||outputs||firstSchema||named}}}));
            {
            await using var host=await StartHome(path,environment:env);
            await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await using var page=await Owner(host);await page.Click(UI("mcp-toggle"));await page.Wait(model+".mcpState!==null");
            await page.Click(UI("mcp-readonly"));await page.Click(UI("mcp-grant"));await page.Wait(model+".mcpState.active");
            var scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            await client.Tool("workspace_read",new{scopeId=privateScope,projectId=project,id=root,field="Initial"},true);
            var pending=await client.Tool("workspace_stage_widget",new{scopeId,projectId=project,revision=0,entry,screen="Board",state="Points",type="int",initial=17,
                buttons=new[]{new{id="Left",key="Enter",label="A",function="Boost",input="x",expression="x + 1"},
                    new{id="Right",key="Space",label="B",function="Triple",input="x",expression="x - 1"}}});
            var task=pending["task"].S();
            await page.Wait("!"+model+".mcpSending");await page.Click(UI("mcp-refresh"));
            await page.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
            await page.Fill(UI("mcp-proposals"),task);
            await OpenFreshReview(page,"mcp-review-open",task,model+".workerReview.native");
            await page.Click(UI("worker-approve"));await page.Wait(model+".info.revision===1");
            await OpenScreen(page);
            await page.Wait(Prop(root,"Initial")+".value==='17'&&"+Prop(left,"Text")+".value==='A'");
            That(Frames(store).Count==18&&Frames(secondStore).Count==1,"Same-name stores not isolated");
            await page.Click(Inside(UI("layout-close")));
            var reuse=await client.Tool(bind,new{scopeId,projectId=project,revision=1,root,id="Minus",label="A",key="KeyA",y=64,
                source=root,type="int",function="Dec",input="n",expression="n-1"});
            task=reuse["task"].S();
            await page.Wait("!"+model+".mcpSending");await page.Click(UI("mcp-refresh"));
            await page.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
            await page.Fill(UI("mcp-proposals"),task);
            await OpenFreshReview(page,"mcp-review-open",task,model+".workerReview.native");
            await page.Click(UI("worker-approve"));await page.Wait(model+".info.revision===2");
            var saved=(await client.Tool("workspace_list",new{scopeId,projectId=project}))["widget"]!;
            That(saved["states"]!.AsArray().Count==1&&saved["controls"]![2]!["state"].S()==root&&
                saved["controls"]![2]!["id"].S()==root+"__Minus"&&saved["controls"]![2]!["label"].S()==saved["controls"]![0]!["label"].S(),"State copied or label identity");
            }
            revisionExpected=2;reuseStore=secondStore;
            await using(var again=await StartHome(path,environment:env))
            await using(var next=await Owner(again)){
                await next.Wait(model+".info.revision===2&&!"+UI("build")+".disabled");
                await next.Click(UI("build"));await again.Artifact(await Job(again,next,"build"));await Play(again,next,17);
                That(Frames(store).Count==18,"Sibling changed original project");
            }
            Console.WriteLine("WIDGET independent project, identical qualified IDs, distinct values, expired scope denied");
        }
        pass("MCP blank entry to two public functions, independent bindings, private Action, Play and offline player");
        }
    }
}
