using static Check;

sealed partial class Scenarios
{
    public async Task TypedRegions()
    {
        foreach(bool timed in new[]{false,true}){
            string kind=timed?"await":"values",source=Path.Combine(tools.Root,"typed-"+kind),store=source+"-store";
            string graph=timed?Id("StartBody"):"Integrated.LiveReference::EvaluateBody";
            await tools.Emit(source,"--emit-region-"+kind);
            var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
            await using(var server=await tools.Server(source,store,digest)){
                await using var p=await Login(server,"writerA");await p.Open(graph);
                var state=Page.State(graph,BlueprintMarker);
                var declare=await RelocationChoice(p,graph,"extract","first","second","Local_1");
                await p.Save(graph,BlueprintMarker,declare,declare);
                string Q(string css)=>"document.querySelector("+J(css)+")";
                string Item(string key)=>Q("[data-region="+key+"]");
                string Pin(string key)=>Q("[data-region-pin][data-port='"+key+"']");
                await p.Wait("!"+Item("replace")+".hidden");
                await p.Click(Item("replace"));
                await p.Wait(Pin("old"));
                async Task Wire(string pin,string choice){
                    await p.Fill(Pin(pin),choice);
                    await p.Wait(Pin(pin)+".value==="+J(choice));
                }
                if(timed){
                    await Wire("first.amount","old.amount");await Wire("old","second");await Wire("old.side","first.side");
                    That((await p.Eval(Pin("old.side")+".selectedOptions[0].textContent.includes('완료 후')"))!.GetValue<bool>(),"Unmarked await");
                }else{
                    foreach(string arg in new[]{"recordValue","actor","team","totals"})await Wire("first."+arg,"old."+arg);
                    foreach(string suffix in new[]{"",".who",".members",".items"})await Wire("old"+suffix,"second"+suffix);
                    That((await p.Eval("[..."+Pin("first.actor")+".options].every(o=>!['old.team','old.recordValue','old.totals'].includes(o.value))"))!.GetValue<bool>(),"Reference contract collapsed");
                }
                await p.Capture(Path.Combine(tools.Evidence,"region-"+kind+".png"));
                await p.Click(Item("save"));
                try{await p.Wait(state+".saved.version===2&&!"+state+".pending",8);}
                catch{Console.WriteLine("Region failed "+await p.Eval(state+".state.textContent+' '+document.querySelector('[data-region-editor] output')?.textContent"));throw;}
                That(Frames(store).Count==2&&Frames(store)[1].Commit["Changes"]!.AsArray().Count==1,"Partial region write");
            }
            Same(source,original);
            var result=await Build(store,2,digest,"portable");
            try{
                var actual=result["stdout"].S().Trim().ReplaceLineEndings("\n");
                Console.WriteLine("TYPED "+kind+" "+actual.Replace("\n"," → "));
                That(actual==(timed?"done=20\ndone=70\nvalue=10/70":"mapped=22"),"Unexpected region output");
            }finally{DeleteBuild(result,tools.BuildTemp);}
            pass("Typed region "+kind+" after journal replay and independent Build");
        }
    }
}
