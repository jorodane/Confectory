using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task CapturedInformationReturns()
    {
        string source=Path.Combine(tools.Root,"captured-information-returns"),store=source+"-store",owner=Id("ReturnOwner");
        string first=Id("ReturnOwner_Function_First"),second=Id("ReturnOwner_Function_Second"),firstBody=first+"Body",secondBody=second+"Body",
            caller=Id("StartBody"),other=Id("Other"),kind=Id("ReturnKind"),twin=Id("ReturnTwin");
        string Symbol(string id)=>"E"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(id)))).ToLowerInvariant()[..24];
        string Clr(string id)=>"Confectory.Information."+Symbol(id.Split("::")[0])+"."+Symbol(id);
        string ready="Member_"+Symbol("ready"),done="Member_"+Symbol("done");
        string kindType=Clr(kind),twinType=Clr(twin);
        const string body="body:common";
        const string beforeFirst="long nested = calls.Secondowned.Invoke(nativeAmount, out long childCount); nativeCount = childCount + 1L; return nested + 2L;",
            beforeSecond="nativeCount = 34L; return 40L;",
            beforeCaller="long selected = calls.Firstowned.Invoke(10L, out long count); long other = calls.Secondowned.Invoke(10L, out long childCount); Console.WriteLine(selected); Console.WriteLine(other); Console.WriteLine(count); Console.WriteLine(childCount); return 0;",
            afterFirst="double nested = calls.Secondowned.Invoke(nativeAmount, out long childCount); nativeCount = childCount + 4L; return nested + 0.5;",
            afterSecond="nativeCount = 34L; return 1.25;",
            afterCaller="double firstValue = calls.Firstowned.Invoke(10L, out long count); double secondValue = calls.Secondowned.Invoke(10L, out long childCount); long selected = count; long other = childCount; Console.WriteLine(firstValue); Console.WriteLine(secondValue); Console.WriteLine(selected); Console.WriteLine(other); return 0;";
        await tools.Emit(source);
        Append(source,"project.cproj","element ReturnOwner schema \"return-owner.celem\"; element ReturnKind enum \"return-kind.celem\"; element ReturnTwin enum \"return-twin.celem\"; always Integrated.App::ReturnOwner;");
        Write(source,"return-owner.celem",$"schema {owner} {{ field Count single general int; contain function {first}; contain function {second}; }}");
        string Enum(string id)=>$"enum {id} {{ value editorEnumProfile=\"nominal-members-native-v2\"; value editorEnumValues={J(J(new[]{new{id="ready",name="Ready"},new{id="done",name="Done"}}))}; value editorEnumNumbers={J(J(new Dictionary<string,int>{{"ready",12},{"done",23}}))}; }}";
        Write(source,"return-kind.celem",Enum(kind));Write(source,"return-twin.celem",Enum(twin));
        foreach(var (id,impl,code) in new[]{(first,firstBody,beforeFirst),(second,secondBody,beforeSecond)})
        {
            string fn=id.Split("::")[1],implementation=impl.Split("::")[1];
            Append(source,"project.cproj",$"element {fn} function \"{fn}.celem\"; element {implementation} implementation \"{implementation}.celem\";");
            Write(source,fn+".celem",$"function {id} (long amount, out long count) -> long {{ provide {id} with {impl}; }}");
            string imports=id==first?$"import {second} as Secondowned (long, out long) -> long;":"";
            Write(source,implementation+".celem",$"implementation {impl} for {id} (long nativeAmount, out long nativeCount) -> long {{ {imports} body common \"{implementation}.csbody\"; }}");
            Write(source,implementation+".csbody",code);
        }
        Append(source,"start-body.celem",$"import {first} as Firstowned (long, out long) -> long; import {second} as Secondowned (long, out long) -> long;");
        Write(source,"start.csbody",beforeCaller);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string marker="";
        async Task Open(Page p){foreach(string id in new[]{owner,first,second,firstBody,secondBody,caller,other})await p.Open(id);}
        async Task<JsonObject> Current(Page p)=>Parse((await p.Eval(Page.State(owner,marker)+".saved.value")).S()).AsObject();
        static void Change(JsonObject form,string type,string firstBody,string secondBody,string caller,string first,string second,string start)
        {
            foreach(var row in form["returns"]!.AsArray())row!["type"]=type;
            foreach(var row in form["bodies"]!.AsArray())row!["source"]=row["id"].S()==firstBody?first:row["id"].S()==secondBody?second:row["id"].S()==caller?start:throw new InvalidDataException("Unexpected caller");
        }
        async Task WaitType(Page p,string type)
        {
            await p.Wait("JSON.parse("+Page.State(owner,marker)+".saved.value).returns.every(r=>r.type==="+J(type)+")&&!"+Page.State(owner,marker)+".pending&&!"+Page.State(owner,marker)+".dirty");
            await p.Wait("catalogEntries.get("+J(first)+").document.returnType==="+J(type));
        }
        async Task Run(string expected)
        {
            var result=await Build(store,Frames(store).Count,digest,"portable");
            try{That(result["stdout"].S().Trim().Replace("\r\n","\n")==expected,"Native connected captured result differs: "+result["stdout"].S());}
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await Open(page);
            var ownerFields=(await p.Eval("[...windows.get("+J(owner)+").fields.keys()].filter(f=>f.startsWith('$information-returns:'))"))!.AsArray();
            That(ownerFields.Count==1,"Exact captured same-owner ABI group is missing");marker=ownerFields[0].S();
            await WaitType(p,"long");await r.Wait(Page.State(owner,marker)+".input.disabled");
            var change=await Current(p);
            That(change["bodies"]!.AsArray().Count==3,"Captured native direct caller closure differs");
            Change(change,"double",firstBody,secondBody,caller,afterFirst,afterSecond,afterCaller);
            string next=change.ToJsonString();
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            await p.Input(owner,marker,next);await q.Input(secondBody,body,"nativeCount = 99L; return 99L;");await q.Close(secondBody);await q.Close(owner);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Typing leaked proposed body or value");
            await p.Button(owner,marker);
            try{await q.Wait("documents.get("+J(secondBody)+").fields.get("+J(body)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Captured return preflight: "+(await p.Eval(Page.State(owner,marker)+".state.textContent")).S(),error);}
            await q.Open(secondBody);await q.Button(secondBody,body,"반박");await p.Wait(Pending(owner,marker));
            That(Frames(store).Count==0,"Rebutted return contract partly committed");await q.Button(secondBody,body,"초안 취소");
            var invalid=change.DeepClone().AsObject();invalid["bodies"]!.AsArray().Single(row=>row!["id"].S()==caller)!["source"]=beforeCaller;
            await RejectSubmit(p,owner,marker,invalid.ToJsonString(),store,"Invalid field value");
            await p.Input(owner,marker,next);await p.Button(owner,marker);await WaitType(p,"double");await WaitType(r,"double");
            await r.Confirm(firstBody,body,afterFirst);await r.Confirm(secondBody,body,afterSecond);await r.Confirm(caller,body,afterCaller);
            That(Frames(store).Count==1&&Frames(store).Single().Commit["Changes"]!.AsArray().Count==4,"Captured return and all exact bodies not one frame");
            await q.Save(other,"Name","retained","retained");await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            var lines=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset)).Split('\n');
            That(!lines.Any(line=>line.Contains(source+"/",StringComparison.Ordinal)||line.Contains("execve(",StringComparison.Ordinal)||line.Contains("csc.dll",StringComparison.Ordinal)||
                line.Contains(".dll",StringComparison.Ordinal)&&line.Contains(tools.Root,StringComparison.Ordinal)),"Captured contract Save opened source or compiler/project DLL");
        }
        Directory.Move(source,source+"-offline");await Run("1.75\n1.25\n38\n34");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);await WaitType(p,"double");
            await p.Button(owner,marker,"값 그룹 Undo 저장");await WaitType(p,"long");
            await p.Confirm(firstBody,body,beforeFirst);await p.Confirm(secondBody,body,beforeSecond);await p.Confirm(caller,body,beforeCaller);await p.Confirm(other,"Name","retained");
        }
        await Run("42\n40\n35\n34");
        string nominalFirst=$"var nested = calls.Secondowned.Invoke(nativeAmount, out long childCount); Console.WriteLine(nested); nativeCount = childCount + 4L; return global::{kindType}.{ready};",
            nominalSecond=$"nativeCount = 34L; return global::{kindType}.{done};",
            nominalCaller="var firstValue = calls.Firstowned.Invoke(10L, out long count); var secondValue = calls.Secondowned.Invoke(10L, out long childCount); Console.WriteLine(firstValue); Console.WriteLine(secondValue); Console.WriteLine(count); Console.WriteLine(childCount); return 0;";
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);
            await p.Button(owner,marker,"값 그룹 Undo 저장");await WaitType(p,"double");
            var change=await Current(p);Change(change,kindType,firstBody,secondBody,caller,nominalFirst,nominalSecond,nominalCaller);
            var invalid=change.DeepClone().AsObject();invalid["returns"]!.AsArray()[0]!["type"]=twinType;
            await p.Input(owner,marker,change.ToJsonString());await RejectSubmit(p,owner,marker,invalid.ToJsonString(),store,"Invalid field value");
            await p.Input(owner,marker,change.ToJsonString());await p.Button(owner,marker);await WaitType(p,kindType);
        }
        await Run(done+"\n"+ready+"\n"+done+"\n38\n34");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);await WaitType(p,kindType);
            await p.Button(owner,marker,"값 그룹 Undo 저장");await WaitType(p,"double");await p.Confirm(other,"Name","retained");
        }
        await Run("1.75\n1.25\n38\n34");Same(source+"-offline",original);
        pass("captured same-Information direct connected C# long/double and exact Kind return contract, explicit old-return consumer/out body replacement, target-only closed draft rebuttal, incompatible consumer/type refusal, one frame, restart, grouped Undo/redo and actual native Build/Run");
    }
}
