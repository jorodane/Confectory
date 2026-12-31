using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task OwnedInformation()
    {
        string source=Path.Combine(tools.Root,"owned-information"),store=source+"-store",
            owner=Id("Other"),rootSchema=Id("OtherSchema"),anchor=Id("Anchorone"),named=Id("NamedRoot");
        await tools.Emit(source);Write(source,"start.csbody","return 0;");
        Directory.CreateDirectory(Path.Combine(source,"elements"));
        string local(string id)=>id.Split("::")[1];
        string PrivateId(string root,params string[] path)=>root+"_Properties_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(path))))[..24].ToLowerInvariant();
        string child=PrivateId(owner,"Data"),leaf=PrivateId(owner,"Data","Nested"),archive=PrivateId(owner,"Gone"),namedChild=PrivateId(named,"Inner"),malformed=Id("Pretend");
        void Declared(string id,string declaration)
        {
            string relative="elements/"+local(id)+".celem";Append(source,"project.cproj",$"element {local(id)} schema {J(relative)};");
            Write(source,relative,declaration);
        }
        void Private(string id,string root,string[] path,string fields)=>Declared(id,$"schema {id} {{ value editorOwnedDefinition = {J(J(new object[]{"owned-nested-v1",root,path}))}; {fields} }}");
        Private(child,owner,["Data"],$"field Level single general int; field Nested single compound {leaf};");
        Private(leaf,owner,["Data","Nested"],"field Label single general string; value editorFieldIcon_Label = \"★\";");
        Private(archive,owner,["Gone"],"field Old single general bool;");
        Private(namedChild,named,["Inner"],"field Score single general int;");
        Declared(named,$"schema {named} {{ field Inner single compound {namedChild}; }}");
        Private(malformed,owner,["Pretend"],"field X single general int;");
        Append(source,"other-schema.celem",$"field Data single compound {child};");
        Append(source,"other.celem","data Data = { Level = 3; Nested = { Label = \"before\"; }; };");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        const string root="$data:Data",level="$path:Data/Level",label="$path:Data/Nested/Label";
        const string merged="{\"Level\":4,\"Nested\":{\"Label\":\"after\"}}";
        string Meta(string id)=>"catalogEntries.get("+J(id)+").ownedDefinition";
        string Candidate(string id)=>"nominalAuthoringChoices.some(choice=>choice.type.includes("+J(":"+id)+"))";
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await Monitor(p);await Monitor(q);
            foreach(var page in new[]{p,q,r})await page.Open(owner);
            await p.Wait(Meta(child)+".owner==="+J(owner)+"&&"+Meta(child)+".active&&JSON.stringify("+Meta(leaf)+".path)==='"+J(new[]{"Data","Nested"})+"'&&"+Meta(archive)+".active===false&&!"+Meta(malformed));
            That((await p.Eval("!"+Candidate(child)+"&&!"+Candidate(leaf)+"&&!"+Candidate(archive)+"&&!"+Candidate(malformed)+"&&!"+Candidate(rootSchema)+"&&"+Candidate(named)))!.GetValue<bool>(),"Owned/private versus public named schema choices differ");
            await p.Open(anchor);
            That((await p.Eval("![...windows.get("+J(anchor)+").schemas.values()].some(s=>s.id==="+J(rootSchema)+")"))!.GetValue<bool>(),"Unrelated object creation offered the owner-specific source");
            await ProposeRefusal(p,anchor,"reuse:create:OtherSchema:Forbidden",0,403);
            await p.Click("windows.get("+J(owner)+").schemaPreview.querySelector("+J("[data-owned-schema-link='"+child+"']")+")");
            await p.Wait("windows.has("+J(child)+")");
            await p.Wait("windows.get("+J(child)+").schemaPreview.querySelector('[data-owned-definition]')?.textContent.includes('Data')");
            int preP=(await p.Eval("recorded.length")).I(),preQ=(await q.Eval("recorded.length")).I();
            await p.Input(owner,level,"4");await q.Input(owner,label,J("after"));
            That((await p.Eval("recorded.length")).I()==preP&&(await q.Eval("recorded.length")).I()==preQ,"Private compound leaf drafts transmitted");
            await p.Button(owner,level);await q.Button(owner,label);await r.Confirm(owner,root,Datum(true,merged));
            await p.Confirm(owner,level,Datum(true,"4"));await q.Confirm(owner,label,Datum(true,J("after")));
            revision=Frames(store).Count;That(revision==2&&Frames(store).All(frame=>frame.Commit["Changes"]!.AsArray().Count==1),"Owned values did not use exact existing named leaf deltas");
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Owned member Save accessed original/compiler");
            }
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var r=await Login(server,"reader");await r.Open(owner);await r.Confirm(owner,root,Datum(true,merged));await r.Wait(Meta(leaf)+".owner==="+J(owner));
        }
        var built=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            string output=built["output"].S();
            foreach(string id in new[]{child,leaf,archive,namedChild,named,malformed})
            {
                string relative="elements/"+local(id)+".celem";
                That(File.ReadAllBytes(Path.Combine(output,relative)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(source+"-offline",relative))),"Native owned type identity/source changed");
            }
            var data=Element(built,owner)["typedData"]!["Data"]!["members"]!;
            That(data["Level"]!["scalar"].I()==4&&data["Nested"]!["members"]!["Label"]!["scalar"].S()=="after","Owned member runtime data differs");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native owned Information marker/path admission, active and detached child identity, public named versus private source reuse guard and owner navigation, independent named leaf Save, restart and Build/Run");
    }
}
