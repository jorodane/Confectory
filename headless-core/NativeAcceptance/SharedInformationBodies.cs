using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task SharedInformationBodies()
    {
        string source=Path.Combine(tools.Root,"shared-information-bodies"),store=source+"-store";
        string owner=Id("MethodOwner"),otherOwner=Id("OtherMethodOwner"),first=Id("MethodOwner_Function_FirstBody"),
            second=Id("MethodOwner_Function_SecondBody"),third=Id("OtherMethodOwner_Function_ThirdBody"),included=Id("IncludedBody");
        const string field="body:common";
        const string originalBody="return checked(nativeAmount+nativeCount); // 원본 9223372036854775806 😀",
            left="return checked(nativeAmount-nativeCount); // 첫 번째 본문 😀",
            right="return checked(nativeAmount*nativeCount); // 두 번째 본문 😀",
            independent="return checked(nativeAmount-nativeCount); // 독립 본문";
        await tools.Emit(source);
        Append(source,"project.cproj","element MethodOwner schema \"method-owner.celem\"; element OtherMethodOwner schema \"other-method-owner.celem\"; always Integrated.App::MethodOwner; always Integrated.App::OtherMethodOwner;");
        string Fn(string body)=>body[..^"Body".Length];
        Write(source,"method-owner.celem",$"schema {owner} {{ field Count single general int; contain function {Fn(first)}; contain function {Fn(second)}; contain function {Fn(included)}; }}");
        Write(source,"other-method-owner.celem",$"schema {otherOwner} {{ field Count single general int; contain function {Fn(third)}; }}");
        foreach(var (id,alias) in new[]{(first,"Firstowned"),(second,"Secondowned"),(third,"Thirdowned"),(included,"Included")})
        {
            string local=Fn(id).Split("::").Last(),implementation=id.Split("::").Last();
            Append(source,"project.cproj",$"element {local} function \"{local}.celem\"; element {implementation} implementation \"{implementation}.celem\";");
            Write(source,local+".celem",$"function {Fn(id)} (long amount, long count) -> long {{ provide {Fn(id)} with {id}; }}");
            Write(source,implementation+".celem",$"implementation {id} for {Fn(id)} (long nativeAmount, long nativeCount) -> long {{ body common \"{implementation}.csbody\"; }}");
            Write(source,implementation+".csbody",originalBody);
            Append(source,"start-body.celem",$"import {Fn(id)} as {alias} (long, long) -> long;");
        }
        Write(source,"start.csbody","Console.WriteLine($\"owned={calls.Firstowned.Invoke(20L,3L)},{calls.Secondowned.Invoke(8L,2L)}; other={calls.Thirdowned.Invoke(9L,4L)}; included={calls.Included.Invoke(4L,1L)}\"); return 0;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string S(string id)=>Page.State(id,field);
        async Task Open(Page p){foreach(string id in new[]{first,second,third,included})await p.Open(id);}
        object Basis(string a,string b,long av=1,long bv=1)=>new{targets=new[]{new{id=a,field,version=av},new{id=b,field,version=bv}}};
        async Task Select(Page p)=>await MixedChoose(p,(first,field),(second,field));
        int groupedRevision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await Open(page);
            foreach(string id in new[]{first,second,third,included})await p.Confirm(id,field,originalBody);
            That((await p.Eval(S(first)+".bodyGroupOwner==="+J(owner)+"&&"+S(second)+".bodyGroupOwner==="+J(owner)+"&&"+S(third)+".bodyGroupOwner==="+J(otherOwner)+"&&"+S(included)+".bodyGroupOwner===null"))!.GetValue<bool>(),
                "Direct native Information owner not distinguished from merely included function");
            That((await r.Eval("!"+S(first)+".canWrite&&!"+S(second)+".canWrite"))!.GetValue<bool>(),"Reader can edit owned bodies");
            That(await Api(r,"/api/mixed-save-basis",Basis(first,second))==403&&
                await Api(p,"/api/mixed-save-basis",Basis(first,third))==409&&
                await Api(p,"/api/mixed-save-basis",Basis(first,included))==409,"Unauthorized or cross-owner/included body group admitted");
            await Monitor(p);await Monitor(q);
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Input(first,field,left);await p.Input(second,field,right);await q.Input(second,field,"return 99L;");
            await q.Close(second);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>()&&Frames(store).Count==0,"Body typing crossed network or journal");
            await Select(p);await MixedClick(p);
            try{await q.Wait("documents.get("+J(second)+").fields.get("+J(field)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Sameowner body preflight: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(second);await q.Button(second,field,"반박");
            await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==0&&(await p.Eval(S(first)+".dirty&&"+S(second)+".dirty"))!.GetValue<bool>(),"Rebuttal lost or partially committed body group");
            await q.Button(second,field,"초안 취소");
            // A malformed final value is tested at the actual submit boundary,
            // after the same target-only preflight and consent. No partial Save.
            await p.Eval("(()=>{const f=window.fetch;window.invalidGroupStatus=null;window.fetch=async(path,options)=>{if(path==='/api/submit'&&options?.body){const req=JSON.parse(options.body);if(req.saveGroup){const item=req.saveGroup.find(x=>x.id==="+J(second)+");item.value=42;if(req.id==="+J(second)+")req.value=42;window.fetch=f;const reply=await f(path,{...options,body:JSON.stringify(req)});window.invalidGroupStatus=reply.status;return reply}}return f(path,options)}})()");
            await Select(p);await MixedClick(p);await p.Wait("tableGroup===null&&window.invalidGroupStatus===409&&"+MixedStatus+".includes('보존')");
            That(Frames(store).Count==0&&(await p.Eval(S(first)+".dirty&&"+S(second)+".dirty"))!.GetValue<bool>(),"Invalid final value partly committed or lost body group");
            await Select(p);await MixedClick(p);await MixedDone(p,1);
            await r.Confirm(first,field,left);await r.Confirm(second,field,right);
            var receipt=Frames(store).Single().Commit;
            That(receipt["WorkerOrigin"] is null&&receipt["Changes"]!.AsArray().Count==2&&
                receipt["Changes"]!.AsArray().Select(ch=>ch!["Target"]!["ObjectId"].S()).ToHashSet().SetEquals(new[]{first,second}),
                "Same Information direct Save was not one exact two-body receipt");
            groupedRevision=1;
            await q.Save(third,field,independent,independent);await p.Confirm(third,field,independent);
            That(await Api(p,"/api/mixed-save-basis",Basis(first,second))==409,"Stale body group admitted");
            await MixedTargetOnly(p);
            That((await q.Eval("notices.some(n=>n.kind==='proposal'&&n.group&&n.affected.some(t=>t.id==="+J(second)+"&&t.field==="+J(field)+"))"))!.GetValue<bool>(),
                "Second exact target absent from group notice");
            Same(source,original);
            if(server.Trace is {} trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal),"Owned body Save accessed original or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Actual(string expected)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");
            try{That(built["stdout"].S().Trim()==expected,"Exact native alias/contract execution differs: "+built["stdout"].S());}
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Actual("owned=17,16; other=5; included=5");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);
            await p.Confirm(first,field,left);await p.Confirm(second,field,right);await p.Confirm(third,field,independent);
            await MixedUndoClick(p,groupedRevision);await MixedDone(p,3);
            await p.Confirm(first,field,originalBody);await p.Confirm(second,field,originalBody);await p.Confirm(third,field,independent);
            That(Frames(store).Count==3&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Group Undo was not one exact inverse");
        }
        await Actual("owned=23,10; other=5; included=5");
        Same(source+"-offline",original);
        pass("same native Information owner direct multiple C# bodies: exact aliases and contracts, cross-owner and included-function refusal, private typing, closed-peer rebuttal, invalid atomic submission, direct one-frame Save, stale/reader refusal, independent body, grouped Undo, source-offline replay and actual Build/Run");
    }
}
