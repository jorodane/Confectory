using static Check;
sealed partial class Scenarios
{
    public async Task CreatedBlueprints()
    {
        string source=Path.Combine(tools.Root,"created-blueprints"),store=source+"-store";await tools.Emit(source);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string caller=Id("StartBody"),calc=Id("Compute_Body"),label=Id("Label_Body"),flag=Id("Toggle_Body"),pulse=Id("Pulse_Body"),imported=Id("FirstBody");
        string[] sequence=[];
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await Monitor(p);await Monitor(q);
            await TypedFunction(p,caller,"Compute",[("value","int"),("enabled","bool")],"int","return enabled ? value + 10 : -1;",true);
            await TypedFunction(q,caller,"Label",[("name","string")],"string","return name + \"!\";",true);
            await p.Button(caller,"function:new");await q.Button(caller,"function:new");
            await p.Open(calc);await q.Open(label);
            await TypedFunction(p,caller,"Toggle",[],"bool","return false;",true);
            await TypedFunction(q,caller,"Pulse",[],"void","return;",true);
            await p.Button(caller,"function:new");await q.Button(caller,"function:new");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{calc,label,flag,pulse,imported})await page.Open(id);
            await r.Confirm(flag,"node:result","return false;");await r.Confirm(pulse,"node:result","return;");
            var voidGraph=await Graph(r,pulse,"$graph",1);That(voidGraph["exits"]!["return"] is null,"Native void exit");
            That((await Graph(r,calc,"$graph",1))["nodes"]![0]!["arguments"]!["value"]!["input"].S()=="value","Native typed input binding");
            await p.Save(flag,"node:result","return true;","return true;");
            await q.Save(pulse,"node:result",LogBody("pulse"),LogBody("pulse"));
            string slot="insert:result:exit:return";
            await p.Input(calc,slot,LogBody("A"));await q.Input(calc,slot,LogBody("conflict"));
            await Rebut(p,q,calc,slot,calc,slot,store);await q.Button(calc,slot,"초안 취소");await p.Button(calc,slot);await r.Confirm(calc,slot,LogBody("A"));
            string a=Order(await Graph(r,calc,"$graph",2))[^1],left="insert:result:"+a,right="insert:"+a+":exit:return";
            await p.Input(calc,left,LogBody("B"));await q.Input(calc,right,LogBody("C"));
            await p.Button(calc,left);await q.Button(calc,right);await r.Confirm(calc,left,LogBody("B"));await r.Confirm(calc,right,LogBody("C"));
            var graph=await Graph(r,calc,"$graph",4);var order=Order(graph);string b=order[1],c=order[3];
            string staleSlot="insert:"+b+":"+a;
            await q.Input(calc,staleSlot,LogBody("stale"));
            var stale=await q.Eval("(()=>{const f="+Page.State(calc,staleSlot)+";return {id:"+J(calc)+",field:"+J(staleSlot)+",version:f.saved.version,basis:currentBasis(f)}})()");
            await p.Input(calc,"cell:presence:"+a,"false");await Consent(p,q,calc,"cell:presence:"+a,calc,"cell:presence:"+a,"셀 삭제 저장");
            await r.Confirm(calc,"cell:presence:"+a,false);
            await ProposeRefusal(p,calc,"insert:"+b+":"+c,0,403);
            await p.Input(calc,"cell:presence:"+a,"true");await Consent(p,q,calc,"cell:presence:"+a,calc,"cell:presence:"+a,"셀 Undo 저장");
            await r.Confirm(calc,"cell:presence:"+a,true);
            That((await ApiResult(q,"/api/propose",stale!))[0].I()==409,"Reopened edge accepted old basis");
            await q.Button(calc,staleSlot,"초안 취소");
            await p.Save(calc,"insert:"+c+":exit:return",LogBody("D"),LogBody("D"));
            await p.Save(calc,"insert:result:"+b,LogBody("E"),LogBody("E"));
            await p.Save(calc,"insert:"+a+":"+c,LogBody("F"),LogBody("F"));
            sequence=Order(await Graph(r,calc,"$graph",9));That(sequence.Length==7&&sequence[0]=="result","Six dynamic cells");
            string move=await RelocationChoice(p,calc,"move",sequence[2],sequence[^1],"exit:return");
            await p.Save(calc,"$cell-relocate",move,move);await Graph(r,calc,"$graph",10);
            await q.Close(calc);await q.Open(calc);
            string output=Page.State(calc,"$return-binding");
            await q.Wait(output+"?.bindingForm.choice.disabled");
            await p.Save(imported,"insert:after:exit:return",LogBody("P"),LogBody("P"));
            string undo=await RelocationChoice(p,calc,"undo","","","");
            await p.Save(calc,"$cell-relocate",undo,undo);
            await q.Wait(output+"?.bindingForm.choice.disabled===false");
            That(Order(await Graph(r,calc,"$graph",11)).SequenceEqual(sequence),"Created graph relocation Undo changed independent serial cells");
            const string main="Console.WriteLine(\"compute=\" + calls.Compute.Invoke(7,true)); Console.WriteLine(\"label=\" + calls.Label.Invoke(\"hello\")); Console.WriteLine(\"flag=\" + calls.Toggle.Invoke()); calls.Pulse.Invoke(); Console.WriteLine(\"first=\" + calls.First.Invoke()); return 0;";
            await p.Save(caller,"body:common",main,main);await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var r=await Login(server,"reader");await r.Open(calc);await r.Open(pulse);
            That(Order(await Graph(r,calc,"$graph",11)).SequenceEqual(sequence),"Restored serial order");
            await r.Confirm(pulse,"node:result",LogBody("pulse"));
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string text=receipt["stdout"].S().Replace("\r","");
            That(text.Contains("E\nB\nA\nF\nC\nD\ncompute=17\nlabel=hello!\nflag=True\npulse",StringComparison.Ordinal)&&text.Contains("P\nfirst=11",StringComparison.Ordinal),"Actual typed and dynamic cell order: "+text);
            var reviewed=await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest);
            That(reviewed["functionDeclarations"]!.AsArray().Count==4&&reviewed["functionDeclarations"]!.AsArray().All(x=>x!["sourceKind"].S()=="blueprint"),"Native typed declaration receipts");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("created int/bool/string/void typed Blueprint contracts and native entry/return, six dynamic serial positions, same-edge rebuttal and stale restored edge, independent graphs and actual ordered Build");
    }
}
