using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task PrivateDraftRecovery()
    {
        string source=Path.Combine(tools.Root,"private-draft-source"),store=source+"-store",profile=source+"-browser";
        await tools.Emit(source);
        Append(source,"other-schema.celem","field Numbers multiple general long;");
        Append(source,"other.celem","data Numbers = [9007199254740993, -4];");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string obj=Id("Anchorone"),other=Id("Other"),graph=Id("FirstBody"),otherAnchor=Id("Anchortwo"),num="$data:Numbers",body="node:before";
        string Closed(string id,string name)=>"documents.get("+J(id)+")?.fields.get("+J(name)+")";
        string field=Closed(obj,"Count"),sourceField=Closed(graph,body),numField=Closed(other,num);
        const string marker="private local source marker";
        const string wide="[9223372036854775807,0]";
        async Task<Page> LoginPersistent(Browser b,ProbeServer s,string role)
        {
            var p=await b.NewPersistentPage(s.Url);await p.Login(s.Token(role));
            await p.Wait(role=="reader"?"connected":"privateSave?.key&& !restoringDrafts");
            return p;
        }
        async Task Expect(Page p,string condition)=>await p.Wait(condition,30);
        int port;string firstKey="";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;
            await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
            {
                await using var p=await LoginPersistent(persistent,server,"writerA");
                await p.Open(obj);await p.Open(other);await p.Open(graph);await Monitor(p);
                int traffic=(await p.Eval("recorded.length")).I();
                await p.Input(obj,"Count","71");await p.Input(other,"Name","to revert");await p.Input(other,"Name","initial");
                await p.Input(graph,body,"return 17; // "+marker);await p.Input(other,num,wide);
                That((await p.Eval("privateSave.entries.size===3&&privateSave.Safe()&&!closeNeedsWarning()&&recorded.length==="+traffic))!.GetValue<bool>(),"Net checkpoint, exact typing isolation or durable close differs");
                firstKey=(await p.Eval("privateSave.key")).S();
                var record=(await p.Eval("JSON.parse(localStorage.getItem(privateSave.key))"))!;
                var entries=record["changes"]!.AsArray();
                That(entries.Count==3&&entries.Any(d=>d!["id"].S()==obj&&d["candidate"].I()==71&&d["original"].I()==3&&d["base"].I()==1)&&
                    entries.Any(d=>d!["field"].S()==num&&d["candidate"]!["text"].S()==wide)&&
                    !record.ToJsonString().Contains("to revert")&&!record.ToJsonString().Contains(server.Token("writerA")),"Typed checkpoint or private identity contents differ");
                await p.Close(graph);await p.Close(other);
                That(Frames(store).Count==0,"Local checkpoint touched project journal");
                // Same origin and profile, different participant: no record discovery.
                await using(var peer=await LoginPersistent(persistent,server,"writerB"))
                    That((await peer.Eval("privateSave.entries.size===0&&checkpointCandidates.length===0&&dirtyObjects.size===0"))!.GetValue<bool>(),"Different participant recovered foreign draft");
                // Same participant, live first page owns the record. Never
                // overwrite or copy it silently into the second page.
                await using(var twin=await LoginPersistent(persistent,server,"writerA"))
                {
                    That((await twin.Eval("privateSave.entries.size===0&&privateSave.key!=="+J(firstKey)+"&&checkpointCandidates.length===1"))!.GetValue<bool>(),"Active checkpoint was recovered by second tab");
                    That((await twin.Eval("checkpointProblem.includes('사용 중')"))!.GetValue<bool>(),"Active record lock refusal missing");
                }
            } // actual browser process closed, persistent profile retained
            await using var q=await Login(server,"writerB");await q.Open(obj);await q.Open(graph);
            await q.Save(obj,"Count","88",88);
            await q.Save(graph,body,"return 17; // "+marker,"return 17; // "+marker);
            That(Frames(store).Count==2,"Peer confirmed changes absent");
        }
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        {
            await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
            {
                await using var p=await LoginPersistent(persistent,server,"writerA");
                await Expect(p,"!restoringDrafts&&privateSave.entries.size===2&&dirtyObjects.size===2&&privateSave.key==="+J(firstKey));
                That((await p.Eval(field+".dirty&&"+field+".input.value==='71'&&"+field+".base===1&&"+field+".saved.version===2&&"+field+".saved.value===88&&"+field+".save.disabled&&!"+field+".rebase.hidden"))!.GetValue<bool>(),"Cold stale draft was rebased implicitly");
                That((await p.Eval(numField+".dirty&&"+numField+".input.value==="+J(wide)+"&&"+numField+".base===1"))!.GetValue<bool>(),"Exact wide typed input failed cold recovery");
                That((await p.Eval("!"+sourceField+".dirty&&"+sourceField+".saved.value.includes("+J(marker)+")"))!.GetValue<bool>(),"Already confirmed matching value not acknowledged");
                That(Frames(store).Count==2,"Cold recovery submitted or rewrote project");
                // Cold parked input participates in normal client-local overlap.
                await using(var peer=await Login(server,"writerB"))
                {
                    await peer.Open(obj);await peer.Input(obj,"Count","89");await peer.Button(obj,"Count");
                    await Expect(p,field+".incoming?.needsDecision===true&&!windows.has("+J(obj)+")");
                    await p.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
                    await peer.Wait("!"+Page.State(obj,"Count")+".pending");That(Frames(store).Count==2,"Recovered overlap automatically passed");
                }
                await p.Open(obj);await p.Button(obj,"Count","기준 갱신");
                That((await p.Eval(field+".base===2&&!"+field+".save.disabled"))!.GetValue<bool>(),"Explicit rebase failed");
                await p.Button(obj,"Count");await p.Confirm(obj,"Count",71);await Expect(p,"privateSave.entries.size===1");
                // The retained checkpoint may not be blindly overwritten on
                // a noncooperating same-origin modification.
                await p.Open(other);
                var expected=(await p.Eval("privateSave.raw")).S();
                await p.Eval("localStorage.setItem(privateSave.key,privateSave.raw+' ')");
                await p.Input(other,num,"[9223372036854775806,1]");
                That((await p.Eval("privateSave.failed&&closeNeedsWarning()&&localStorage.getItem(privateSave.key)==="+J(expected+" ")))!.GetValue<bool>(),"Checkpoint CAS conflict overwrote evidence or lost warning");
                await p.Eval("localStorage.setItem(privateSave.key,"+J(expected)+")");
                await p.Click("document.querySelector('#checkpoint-retry')");await Expect(p,"privateSave.Safe()&&!closeNeedsWarning()");
                // Leave two independent inactive checkpoints with the same
                // participant; next launch must offer explicit choice.
                await using(var twin=await LoginPersistent(persistent,server,"writerA"))
                {
                    await twin.Open(otherAnchor);await twin.Input(otherAnchor,"Count","99");
                    await twin.Open(obj);await DraftObject(twin,obj,"RecoverySchema","RecoveryObject","Level","5");
                    That((await twin.Eval("privateSave.entries.size===2&&privateSave.Safe()"))!.GetValue<bool>(),"Independent tab draft not durable");
                    string twinKey=(await twin.Eval("privateSave.key")).S();
                    await twin.Click("document.querySelector('#checkpoint-close')");await twin.Wait("!connected&&privateSave===null");
                    That((await twin.Eval("localStorage.getItem("+J(twinKey)+")!==null"))!.GetValue<bool>(),"Explicit draft-close removed checkpoint");
                }
            }
            // Ambiguous recovery is explicitly chosen; records never merge.
            await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
            {
                await using var p=await LoginPersistent(persistent,server,"writerA");await Expect(p,"checkpointCandidates.length===2");
                That((await p.Eval("privateSave.entries.size===0&&dirtyObjects.size===0"))!.GetValue<bool>(),"Multiple records implicitly merged");
                await p.Eval("restoreCheckpoint("+J(firstKey)+")");await Expect(p,"privateSave.entries.size===1&&!restoringDrafts");
                That((await p.Eval(numField+".input.value==='[9223372036854775806,1]'&&"+numField+".dirty"))!.GetValue<bool>(),"Explicit selected checkpoint recovery differed");
                await p.Open(other);await p.Button(other,num);await p.Confirm(other,num,Datum(true,"[9223372036854775806,1]"));await Expect(p,"privateSave.entries.size===0");
                // The separate tab's exact draft remains available.
                await p.Click("document.querySelector('#checkpoint-refresh')");await Expect(p,"checkpointCandidates.length===1");
                await p.Eval("restoreCheckpoint(checkpointCandidates[0].key)");await Expect(p,"!restoringDrafts&&privateSave.entries.size===2&&parkedDrafts.size===1");
                That((await p.Eval(Closed(otherAnchor,"Count")+".dirty&&"+Closed(otherAnchor,"Count")+".input.value==='99'"))!.GetValue<bool>(),"Unrelated checkpoint lost");
                That((await p.Eval("!"+Closed(obj,"object:new")+".dirty&&[...parkedDrafts.values()][0].entry.raw.object.name==='RecoveryObject'"))!.GetValue<bool>(),
                    "Unsupported creation draft was dropped or silently reissued");
                // Leave both for the cross-store identity check.
            }
            That(Frames(store).Count==4,"Unexpected local checkpoint commit count");
        }
        string secondStore=store+"-second";var(secondDigest,_)=await tools.Inspect(source,secondStore);
        await using(var server=await tools.Server(source,secondStore,secondDigest,trace:true,port:port))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await LoginPersistent(persistent,server,"writerA"))
        {
            That((await p.Eval("privateSave.entries.size===0&&checkpointCandidates.length===0&&dirtyObjects.size===0"))!.GetValue<bool>(),"Same origin different project store leaked private drafts");
            That(Frames(secondStore).Count==0,"Cross-store recovery wrote project");
        }
        Same(source,original);
        // Actual Home entry: AI-free new project close/reopen with the
        // explicit private-save close command, then a direct confirmed edit.
        string fresh=source+"-fresh",freshStore=fresh+"-store",config=fresh+"-home.json";
        File.WriteAllText(config,J(new{projects=new[]{new{id="fresh",label="AI-free private draft",root=fresh,store=freshStore,templateName="Freshdraft"}}}));
        await using(var home=await StartHome(config))
        await using(var p=await browser.NewPage(home.Url))
        {
            await p.Fill("document.querySelector('#home-token')",home.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=fresh]')");await p.Wait("editors.get('fresh')?.ready===true");
            string main="Project.Freshdraft::MainBody",mainField=Closed(main,"body:common"),text="Console.WriteLine(\"private restored\"); return 0;";
            string Inside(string expr)=>"document.querySelector('iframe[data-project=fresh]').contentWindow.eval("+J(expr)+")";
            await p.Eval(Inside(Page.OpenAction(main)));await p.Wait(Inside("windows.has("+J(main)+")"));
            await p.Fill(Inside(mainField+".input"),text);
            var freshOriginal=Snapshot(fresh);
            await p.Click("document.querySelector('#project-close')");await p.Wait("document.querySelector('#status').textContent.includes('미저장')");
            await p.Click("document.querySelector('#project-checkpoint-close')");await p.Wait("!editors.has('fresh')");
            That(Frames(freshStore).Count==0,"Private Home close submitted a draft");
            await p.Click("document.querySelector('#project-list [data-open-project=fresh]')");await p.Wait("editors.get('fresh')?.ready===true");
            await p.Wait(Inside(mainField+"?.dirty&&"+mainField+".input.value==="+J(text)));
            await p.Eval(Inside(Page.OpenAction(main)));await p.Wait(Inside("windows.has("+J(main)+")"));
            await p.Click(Inside(mainField+".save"));await p.Wait(Inside("!"+mainField+".dirty&&"+mainField+".saved.value==="+J(text)+"&&privateSave.entries.size===0"));
            That(Frames(freshStore).Count==1&&!Directory.Exists(Path.Combine(freshStore,"supervision")),"AI-free direct Save boundary changed");
            Same(fresh,freshOriginal);
        }
        pass("native Save declaration adapter, actual persistent browser full restart, typed net local deltas and exact base recovery, same value acknowledgment, stale rebase and closed-draft rebuttal, independent tab lease and explicit selection, scope isolation, local CAS conflict and no implicit project writes");
    }
}
