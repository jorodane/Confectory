using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalPackGraph()
    {
        string source=Path.Combine(tools.Root,"graph-pack-project"),store=source+"-store",config=source+"-home.json";
        await LegacyFixture(source,closed:true);
        const string app="Local.GraphApp",math="Local.GraphMath",leaf="Local.GraphBase",entry=app+"::Start";
        var roots=new List<string>();
        object Make(string id,string version,int delta,bool missing=false,bool cycle=false,bool badVersion=false,bool badContract=false)
        {
            string root=Path.Combine(tools.Root,"graph-"+id+"-app"),middle=Path.Combine(tools.Root,"graph-"+id+"-math"),last=Path.Combine(tools.Root,"graph-"+id+"-base");
            foreach(string path in new[]{root,middle,last}){Directory.CreateDirectory(path);roots.Add(path);}
            void Pair(string path,string ns,string name,string parameters,string ret,string imports,string body)
            {
                Write(path,name+".celem",$"function {ns}::{name} ({parameters}) -> {ret} {{ provide {ns}::{name} with {ns}::{name}Body; }}");
                Write(path,name+"-body.celem",$"implementation {ns}::{name}Body for {ns}::{name} ({parameters}) -> {ret} {{ {imports} body common \"{name}.csbody\"; }}");
                Write(path,name+".csbody",body);
            }
            string Elements(string name)=>$"element {name} function \"{name}.celem\"; element {name}Body implementation \"{name}-body.celem\";";
            Write(root,"pack.cpack",$"pack {app} version \"{version}\" {{ dependency {math} version \"{(badVersion?"999":version)}\"; {Elements("Start")} {Elements("Echo")} }}");
            Pair(root,app,"Start","","int",$"import {math}::Double as Double (int) -> int;","Console.WriteLine(\"graph-result=\"+calls.Double.Invoke(5)); return 0;");
            Pair(root,app,"Echo","int n",badContract?"long":"int","","return n;");
            Write(middle,"pack.cpack",$"pack {math} version \"{version}\" {{ dependency {leaf} version \"{version}\"; {Elements("Double")} }}");
            Pair(middle,math,"Double","int n","int",$"import {leaf}::Increment as Increment (int) -> int;","return calls.Increment.Invoke(n)*2;");
            Write(last,"pack.cpack",$"pack {leaf} version \"{version}\" {{ {(cycle?$"dependency {app} version \"{version}\";":"")} {Elements("Increment")} }}");
            Pair(last,leaf,"Increment","int n","int","","return n+"+delta+";");
            object Dep(string path)=>new{root=path,packFile=Path.Combine(path,"pack.cpack")};
            return new{id,root,packFile=Path.Combine(root,"pack.cpack"),entry,dependencies=missing?new[]{Dep(middle)}:new[]{Dep(middle),Dep(last)}};
        }
        var candidates=new[]{Make("first","1",1),Make("second","2",3),Make("missing","3",4,missing:true),
            Make("cycle","3",4,cycle:true),Make("version","3",4,badVersion:true),Make("contract","3",4,badContract:true),
            Make("reuse","1",999)};
        var allOriginals=roots.ToDictionary(path=>path,Snapshot,StringComparer.Ordinal);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="sample",label="Local graph",root=source,store,projectFile=Path.Combine(source,"project.cproj"),
            approval,configurationPack=app,localPacks=candidates}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=sample]').contentWindow.eval("+J(expression)+")";
        async Task LoginOpen(Page p,HomeHost host)
        {
            await p.Navigate(host.Url);await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=sample]')");
            await p.Wait("editors.get('sample')?.ready===true");await p.Click("document.querySelector('#settings-toggle')");
            await p.Wait("!!editors.get('sample').settings");
        }
        async Task Import(HomeHost host,string candidate,int revision)
        {
            var inspection=await host.PackReply($"inspect-pack sample {candidate} {revision}","INSPECT");
            That(inspection["pack"]!["dependencies"]!.AsArray().Count==2,"Inspection omitted transitive graph");
            await host.PackReply($"approve-pack sample {candidate} {revision} "+inspection["approval"].S(),"COMMITTED");
        }
        JsonNode? pendingReview=null;
        async Task<string> Prepare(Page page,HomeHost host,int revision,string version)
        {
            await page.Click("document.querySelector('#run')");
            await page.Wait("editors.get(selected).jobs.some(j=>j.state==='awaiting-approval')");
            string id=(await page.Eval("editors.get(selected).jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);
            var graph=review["authored"]!["projectConfiguration"]!["source"]!;
            That(review["revision"].I()==revision&&graph["version"].S()==version&&graph["dependencies"]!.AsArray().All(part=>part!["version"].S()==version),"Graph review omitted versions");
            pendingReview=review;
            return id;
        }
        // One active approved job per project, hence the last review is
        // unambiguous; retain a previous review across version replacement.
        int port;
        await using var p=await browser.NewPage("about:blank");
        await using(var host=await StartHome(config))
        {
            port=host.Port;await LoginOpen(p,host);
            foreach(string bad in new[]{"missing","cycle","version"})await host.PackReply("inspect-pack sample "+bad+" 0","REFUSED");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await Import(host,"first",0);
            await p.Wait("editors.get('sample').settings?.packs.filter(p=>p.namespace.startsWith('Local.Graph')&&p.version==='1'&&!p.registered).length===3");
            await p.Wait(Inside("catalogEntries.get("+J(math+"::Double")+")?.ownership==='approved-candidate'"));
            await p.Eval(Inside("openObject("+J(math+"::Double")+")"));await p.Wait(Inside("windows.has("+J(math+"::Double")+")"));
            That((await p.Eval(Inside("!"+Page.State(math+"::Double","$definition")+".canWrite")))!.GetValue<bool>(),"Dependency acquired writable editor");
            await host.PackReply("inspect-pack sample contract 1","REFUSED");
            await host.PackReply("inspect-pack sample reuse 1","REFUSED");
            await host.Configuration("configure sample 1 entry portable",true);
            await p.Wait("editors.get('sample').info.revision===2&&editors.get('sample').settings?.packs.filter(p=>p.namespace.startsWith('Local.Graph')&&p.registered).length===3");
            That((await p.Eval("editors.get('sample').settings.packs.filter(p=>p.namespace.startsWith('Local.Graph')&&p.direct).length===1"))!.GetValue<bool>(),"Transitive pack became invented direct dependency");
            That((await p.Eval("(()=>{const packs=editors.get('sample').settings.packs.filter(p=>p.namespace.startsWith('Local.Graph'));return packs.length===3&&packs.every(p=>p.required&&p.sourceDigest&&p.declarations.length===2)&&packs.find(p=>p.namespace==="+J(leaf)+").requiredBy.includes("+J(math)+")&&packs.find(p=>p.namespace==="+J(math)+").requiredBy.includes("+J(app)+")})()"))!.GetValue<bool>(),"Imported dependency closure or manifest metadata missing");
            if(host.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),
                    "Graph admission or configuration compiled or reread original project");
            }
            string old=await Prepare(p,host,2,"1");var oldReview=pendingReview!;
            await Import(host,"second",2);
            await p.Wait("editors.get('sample').info.revision===3&&editors.get('sample').settings?.packs.filter(p=>p.namespace.startsWith('Local.Graph')&&p.version==='2').length===3");
            var oldReport=await RunGraph(p,host,old,oldReview,"1","12");
            string current=await Prepare(p,host,3,"2");var currentReport=await RunGraph(p,host,current,pendingReview!,"2","16");
            string warm=await Prepare(p,host,3,"2");var warmReport=await RunGraph(p,host,warm,pendingReview!,"2","16");
            foreach(var stat in new[]{oldReport,currentReport})
                That(stat["compiledPacks"]!.AsArray().Select(x=>x.S()).ToHashSet().SetEquals([app,math,leaf]),"Changed native pack graph did not compile selected new implementations");
            That(warmReport["reusedPacks"]!.AsArray().Select(x=>x.S()).ToHashSet().SetEquals([app,math,leaf])&&warmReport["compiledPacks"]!.AsArray().Count==0&&
                warmReport["targetInvocations"]!["compile-pack"] is null,"Warm native three-pack graph still invoked pack compiler");
            That(Frames(store).Count==3&&Frames(store).All(frame=>frame.Commit["Changes"]!.AsArray().Count==1),"Graph version not atomic");
            Same(source,original);foreach(var row in allOriginals)Same(row.Key,row.Value);
        }
        Directory.Move(source,source+"-offline");
        foreach(string root in roots)Directory.Move(root,root+"-offline");
        await using(var host=await StartHome(config,port))
        {
            await LoginOpen(p,host);await p.Wait("editors.get('sample').info.revision===3&&editors.get('sample').settings?.packs.filter(p=>p.namespace.startsWith('Local.Graph')&&p.version==='2').length===3");
            string current=await Prepare(p,host,3,"2");await RunGraph(p,host,current,pendingReview!,"2","16");
            Same(source+"-offline",original);foreach(var row in allOriginals)Same(row.Key+"-offline",row.Value);
        }
        pass("native local explicit transitive dependency graph capture/version replacement, missing/version/cycle/contract/reuse refusal, exact prepared old and new Build/Run, read-only catalog and offline replay");

        async Task<JsonNode> RunGraph(Page page,HomeHost host,string id,JsonNode review,string version,string output)
        {
            await host.Command("approve "+id+" "+review["approval"].S());
            await page.Wait("editors.get(selected).jobs.some(j=>j.id==="+J(id)+"&&['completed','failed','cancelled'].includes(j.state))",120);
            var result=(await page.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(id)+")"))!;
            That(result["state"].S()=="completed","Graph execution failed: "+result["message"].S());
            await page.Wait("jobLogs.get("+J(id)+")?.includes("+J("graph-result="+output)+")");
            string artifact=await host.Artifact(id);string manifest=File.ReadAllText(Path.Combine(artifact,"project.cproj"));
            That(manifest.Contains("entry "+entry+";",StringComparison.Ordinal)&&
                manifest.Contains("dependency "+app+" version "+J(version)+";",StringComparison.Ordinal)&&
                !manifest.Contains("dependency "+math+" ",StringComparison.Ordinal)&&
                new[]{app,math,leaf}.All(ns=>manifest.Contains("registry "+ns+" ",StringComparison.Ordinal)),"Materialized graph registration differs");
            return Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")))["report"]!["statistics"]!;
        }
    }
}
