using static Check;

sealed partial class Scenarios
{
    public async Task ViewNestedLifecycle()
    {
        string source=Path.Combine(tools.Root,"view-nested"),store=source+"-store",anchor=Id("Anchorone"),other=Id("Anchortwo"),
            leaf=Id("Firstleaf"),second=Id("Secondleaf"),inner=Id("Nestedinner"),outer=Id("Nestedouter");
        const string field="$view-composition",presence="$view-presence";
        await tools.Emit(source);
        Write(source,"start.csbody","return 0;"); // positive closed-source deletion proof
        Append(source,"project.cproj",$"element Firstleaf view \"firstleaf.celem\"; element Secondleaf view \"secondleaf.celem\";");
        Write(source,"firstleaf.celem",$"view {leaf} {{ use object {anchor}; value editorName = \"First leaf\"; value editorWindow = \"element-view-card\"; }}");
        Write(source,"secondleaf.celem",$"view {second} {{ use object {other}; value editorName = \"Second leaf\"; value editorWindow = \"base-ui-stack\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string Create(string part)=>Page.Field(anchor,"view:new")+".querySelector('[data-part="+J(part)+"]')";
        string Edit(string id,string part)=>Page.Field(id,field)+".querySelector('[data-part="+J(part)+"]')";
        async Task CreateView(Page p,string id,string[] children)
        {
            await p.Fill(Create("view-mode"),"composition");await p.Fill(Create("view-id"),id);await p.Fill(Create("view-name"),id);
            foreach(string child in children){await p.Fill(Create("composition-child-choice"),child);await p.Click(Create("composition-child-add"));}
            await p.Button(anchor,"view:new");await p.Wait("catalogEntries.has("+J(Id(id))+")");
        }
        async Task Refused(Page p,string id,string form,int before)
        {
            await p.Button(id,form,form==presence?"선언 그룹 Undo 저장":"저장");
            await p.Wait("!"+Page.State(id,form)+".pending&&"+Page.State(id,form)+".dirty&&"+Page.State(id,form)+".state.textContent.includes('Invalid View')");
            That(Frames(store).Count==before,"Invalid View edit committed");
        }
        string Instance(string id)=>"viewInstances.get("+J(id)+")";
        string Mirror(string expr)=>expr+"?.compositionView?.slots.get("+J(inner)+")?.compositionView?.slots.get("+J(leaf)+")?.mirrors.get('Count')";
        string activeOuter="availableProjectViews().some(v=>v.id==="+J(outer)+")";
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var reader=await Login(server,"reader");
            await Monitor(p);await Monitor(q);await p.Open(anchor);
            await CreateView(p,"Nestedinner",[leaf,second]);await CreateView(p,"Nestedouter",[inner,second]);
            await p.Open(inner);await p.Open(outer);await q.Open(inner);await q.Open(outer);await reader.Open(outer);
            await p.Wait(activeOuter);
            // Two genuinely independent local composition windows include
            // nested leaf controls borrowing exactly one canonical draft.
            for(int i=0;i<2;i++){await p.Click("document.querySelector('#project-views')");await p.Click("document.querySelector('[data-view-instance="+J(outer)+"]')");await p.Wait("viewInstances.size==="+(i+1));}
            var instances=(await p.Eval("[...viewInstances.keys()]"))!.AsArray().Select(x=>x.S()).ToArray();
            string m1=Mirror(Instance(instances[0])),m2=Mirror(Instance(instances[1]));
            await p.Wait(m1+"?.input&&"+m2+"?.input");
            await p.Fill(m1+".input","23");await p.Wait(m2+".input.value==='23'");
            await q.Open(anchor);await p.Click(m2+".actions.get('save')");await q.Confirm(anchor,"Count",23);
            await p.Wait("!"+Page.State(anchor,"Count")+".dirty");
            // Inner cannot contain its ancestor; leave failed input private.
            await p.Fill(Edit(inner,"composition-children"),outer);
            await Refused(p,inner,field,3);
            await p.Button(inner,field,"초안 취소");
            // A referenced inner root cannot retire. No new receipt.
            await ProposeRefusal(p,inner,presence,0,403);
            That(Frames(store).Count==3,"Cycle or referenced root deletion wrote a receipt");
            await q.Fill(Edit(outer,"composition-name"),"Peer nested name");
            await p.Fill(Page.State(outer,presence)+".input","false");
            await Rebut(p,q,outer,presence,outer,presence,store,"선언 삭제 저장");
            await q.Button(outer,field,"초안 취소");
            await p.Button(outer,presence,"선언 삭제 저장");await p.Wait("!"+activeOuter+"&&"+Instance(instances[0])+".compositionView===null&&"+Instance(instances[1])+".compositionView===null");
            That(Frames(store).Count==4,"Outer retirement not one receipt");
            await p.Fill(Page.State(inner,presence)+".input","false");await p.Button(inner,presence,"선언 삭제 저장");await p.Confirm(inner,presence,false);await p.Wait("!availableProjectViews().some(v=>v.id==="+J(inner)+")");
            // Undo the outer while its child is retired: refused, not
            // a partial repair or resurrection of unrelated declarations.
            await p.Fill(Page.State(outer,presence)+".input","true");await Refused(p,outer,presence,5);await p.Button(outer,presence,"초안 취소");
            await p.Fill(Page.State(inner,presence)+".input","true");await p.Button(inner,presence,"선언 그룹 Undo 저장");await p.Confirm(inner,presence,true);await p.Fill(Page.State(outer,presence)+".input","true");await p.Button(outer,presence,"선언 그룹 Undo 저장");await p.Confirm(outer,presence,true);
            await p.Wait(activeOuter+"&&"+m1+"?.input.value==='23'&&"+m2+"?.input.value==='23'");
            That(Frames(store).Count==7,"Nested Undo lost or duplicated confirmed state");
            await p.Click(Instance(instances[0])+".header.querySelector('button:last-child')");await p.Wait("viewInstances.size===1");
            That((await p.Eval(m2+"?.input.value==='23'"))!.GetValue<bool>(),"Independent close lost second instance");
            await TargetOnly(p);
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("viewInstances.size===1&&"+Instance(instances[1])+"!==undefined&&"+m2+"?.input.value==='23'");
            That((await p.Eval("!viewInstances.has("+J(instances[0])+")"))!.GetValue<bool>(),"Closed independent instance was incorrectly restored");
            Same(source,original);
            revision=Frames(store).Count;
            if(server.Trace is { } trace)
            {
                string log=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal)&&!log.Contains(source+"/",StringComparison.Ordinal),"Nested ordinary Save accessed original or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(outer);await p.Wait(activeOuter);
            await p.Wait(Mirror("windows.get("+J(outer)+")")+"?.input.value==='23'");
        }
        var built=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            var output=built["output"].S();string a=File.ReadAllText(Path.Combine(output,"overlay-view-Nestedouter.celem")),b=File.ReadAllText(Path.Combine(output,"overlay-view-Nestedinner.celem"));
            That(a.Contains("contain view "+inner)&&b.Contains("contain view "+leaf),"Nested native declaration not materialized");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        // Explicit isolated native Build at the retired revision omits
        // only the root registration; the surviving child remains.
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(outer);
            await p.Fill(Page.State(outer,presence)+".input","false");await p.Button(outer,presence,"선언 삭제 저장");await p.Confirm(outer,presence,false);
        }
        var removed=await Build(store,revision+1,digest,"portable",execute:true);
        try
        {
            string output=removed["output"].S();
            That(!File.Exists(Path.Combine(output,"overlay-view-Nestedouter.celem"))&&File.Exists(Path.Combine(output,"overlay-view-Nestedinner.celem")),"Retired composition native declaration was not isolated from independent children");
        }
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(outer);
            await p.Fill(Page.State(outer,presence)+".input","true");await p.Button(outer,presence,"선언 그룹 Undo 저장");await p.Confirm(outer,presence,true);
            await p.Wait(activeOuter+"&&"+Mirror("windows.get("+J(outer)+")")+"?.input.value==='23'");
        }
        Same(source+"-offline",original);
        pass("native nested composition, two independent same-composition windows sharing canonical drafts and local layout restoration, cycle/reference/rebuttal refusal, single root deletion/Undo with dependency guard, restart and actual removed/restored Build/Run");
    }
}
