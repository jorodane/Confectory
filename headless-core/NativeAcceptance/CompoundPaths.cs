using static Check;

sealed partial class Scenarios
{
    public async Task CompoundPaths()
    {
        string source=Path.Combine(tools.Root,"compound-paths"),store=source+"-store",owner=Id("Other");
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element LeafSchema schema "leaf-schema.celem";
            element CompoundSchema schema "compound-schema.celem";
            """);
        Write(source,"leaf-schema.celem",$"schema {Id("LeafSchema")} {{ field Label single general string; field Wide single general long; }}");
        Write(source,"compound-schema.celem",$"schema {Id("CompoundSchema")} {{ field Flag single general bool; field Nested single compound {Id("LeafSchema")}; field Many multiple general int; }}");
        Append(source,"other-schema.celem",$"field Data single compound {Id("CompoundSchema")};");
        Append(source,"other.celem","""
            // stable native names, not synthetic positions
            data Data = { Flag = false; Nested = { Label = "original"; Wide = 9007199254740993; }; Many = [1, 2]; };
            """);
        const string root="$data:Data",flag="$path:Data/Flag",label="$path:Data/Nested/Label",wide="$path:Data/Nested/Wide",many="$path:Data/Many";
        const string initial="{\"Flag\":false,\"Nested\":{\"Label\":\"original\",\"Wide\":9007199254740993},\"Many\":[1,2]}";
        const string merged="{\"Flag\":true,\"Nested\":{\"Label\":\"changed\",\"Wide\":9007199254740993},\"Many\":[1,2]}";
        const string removed="{\"Flag\":true,\"Many\":[1,2]}";
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(owner);
            await Monitor(p);await Monitor(q);
            await p.Confirm(owner,root,Datum(true,initial));await p.Confirm(owner,label,Datum(true,J("original")));
            That((await p.Eval("!"+Page.State(owner,many+"/0")+"&&!"+Page.State(owner,many+"/1")))!.GetValue<bool>(),"Positional array identity exposed");
            await p.Input(owner,flag,"true");await q.Input(owner,label,J("changed"));
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>()&&(await q.Eval("recorded.length===0"))!.GetValue<bool>(),"Named drafts transmitted");
            var mergeClock=System.Diagnostics.Stopwatch.StartNew();
            await p.Button(owner,flag);await q.Button(owner,label);
            await r.Confirm(owner,root,Datum(true,merged));await r.Confirm(owner,wide,Datum(true,"9007199254740993"));
            foreach(var page in new[]{p,q,r})
            {
                await page.Confirm(owner,root,Datum(true,merged));
                await page.Confirm(owner,label,Datum(true,J("changed")));await page.Confirm(owner,flag,Datum(true,"true"));
            }
            Console.WriteLine("MERGE two writers to three confirmed clients ms "+mergeClock.ElapsedMilliseconds);
            var frames=Frames(store);
            That(frames.Count==2&&frames.All(frame=>frame.Commit["Changes"]!.AsArray().Count==1&&
                frame.Commit["Changes"]![0]!["Target"]!["FieldId"].S().StartsWith("$path:",StringComparison.Ordinal)),
                "Leaf commits are not genuine single semantic deltas");
            // A named array is one leaf; different positions are not assumed
            // to be stable independent identities.
            await p.Input(owner,many,"[3,2]");await q.Input(owner,many,"[1,4]");
            await Rebut(p,q,owner,many,owner,many,store);
            await p.Button(owner,many,"초안 취소");await q.Button(owner,many,"초안 취소");
            // Reassert the original root bytes: the root itself was not
            // rewritten by member deltas. The group must nevertheless undo
            // both changed descendant values in one new structural revision.
            await p.Input(owner,root,initial);await p.Button(owner,root);await r.Confirm(owner,root,Datum(true,initial));
            foreach(var page in new[]{p,q,r})
            {
                await page.Confirm(owner,root,Datum(true,initial));
                await page.Confirm(owner,flag,Datum(true,"false"));await page.Confirm(owner,label,Datum(true,J("original")));
            }
            frames=Frames(store);That(frames.Count==3&&frames[^1].Commit["Changes"]!.AsArray().Count==3,"Root reassertion did not group both descendant edits");
            await p.Input(owner,flag,"true");await p.Button(owner,flag);
            foreach(var page in new[]{p,q,r})await page.Confirm(owner,flag,Datum(true,"true"));
            // Parent/child overlap in both directions: consent cannot make
            // an older parent basis valid after an independent leaf commit.
            await p.Input(owner,root,removed);await q.Input(owner,label,J("latest"));
            await Rebut(q,p,owner,label,owner,label,store);
            await Consent(q,p,owner,label,owner,label);
            foreach(var page in new[]{p,q,r})await page.Confirm(owner,label,Datum(true,J("latest")));
            await p.Button(owner,root);await p.Wait(Page.State(owner,root)+".state.textContent.includes('stale_revision')");
            await p.Button(owner,root,"초안 취소");
            await q.Input(owner,wide,"9223372036854775807");await p.Input(owner,root,removed);
            await Rebut(p,q,owner,root,owner,root,store);
            await Consent(p,q,owner,root,owner,root);
            foreach(var page in new[]{p,q,r}){await page.Confirm(owner,root,Datum(true,removed));await page.Confirm(owner,wide,Datum(false,null));}
            That((await q.Eval(Page.State(owner,wide)+".dirty&&"+Page.State(owner,wide)+".input.disabled&&"+Page.State(owner,wide)+".input.value==='9223372036854775807'"))!.GetValue<bool>(),"Removed descendant draft not preserved");
            await ProposeRefusal(q,owner,wide,1,403);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        var deleted=await Build(store,revision,digest,"portable");
        try
        {
            var data=Element(deleted,owner)["typedData"]!["Data"]!["members"]!.AsObject();
            That(!data.ContainsKey("Nested")&&data["Flag"]!["scalar"]!.GetValue<bool>(),"Removed subtree remained in native Build");
        }
        finally{DeleteBuild(deleted,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r})await page.Open(owner);
            await p.Confirm(owner,root,Datum(true,removed));await p.Button(owner,root,"값 그룹 Undo 저장");
            await r.Confirm(owner,label,Datum(true,J("latest")));await r.Confirm(owner,wide,Datum(true,"9007199254740993"));await r.Confirm(owner,flag,Datum(true,"true"));
        }
        That(Frames(store).Count==revision+1,"Structural restoration must be one confirmed transaction");
        var restored=await Build(store,revision+1,digest,"portable");
        try
        {
            var data=Element(restored,owner)["typedData"]!["Data"]!["members"]!["Nested"]!["members"]!;
            That(data["Label"]!["scalar"].S()=="latest"&&data["Wide"]!["scalar"]!.GetValue<long>()==9007199254740993L,"Grouped Undo did not restore latest confirmed native members");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("stable named compound leaf-only journal deltas, simultaneous independent merge, array atomicity, parent/child rebuttal and stale structural guards, absence and grouped Undo after restart, native Build");
    }
}
