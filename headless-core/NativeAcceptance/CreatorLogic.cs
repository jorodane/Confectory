using static Check;

sealed partial class Scenarios
{
    async Task<string> CheckAction(string output,int delta)
    {
        const string chord="Ctrl+Shift+KeyA";
        var proof=await tools.Command(tools.Dotnet,[Path.Combine(output,"Confectory.App.dll"),"--check-input",chord,chord],30,useTemp:true);
        That(proof.Code==0&&proof.Out.Contains("key="+chord+" button=1,1 value="+delta+" pcm=")&&
             proof.Out.Contains("key="+chord+" button=1,1 value="+(2*delta)+" pcm="),"Unexpected detached behavior "+proof.Out+proof.Err);
        return proof.Out;
    }

    // Continue the actual imported Sprite, caption, sound and key setup in
    // CreatorJourney. No editor state is injected and no build files are edited.
    async Task ExerciseAction(HomeHost host,Page p,string source,string store,string detached)
    {
        const string model="editors.get('screens')",body="Sample.Screens::ActivateBody",key="body:common";
        const string edited="return value+3;",invalid="return MissingCounter;";
        string original=File.ReadAllText(Path.Combine(source,"Activate.csbody"));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string Inside(string expr)=>Q("iframe[data-project=screens]")+".contentWindow.eval("+J(expr)+")";
        var field=Page.State(body,key);
        string Element(string name)=>Inside(field+"?."+name);
        var observations=new List<object>();
        await p.Click(Inside(Q("[data-layout-properties='Sample.Screens::Start'] [data-open-action='"+body+"']")));
        await p.Wait(Inside(field+"?.saved.value==="+J(original)+"&&!"+field+".input.disabled"));
        await p.Click(Inside(Q("[data-open-implementation=common][data-body-owner='"+body+"']")));
        await p.Wait(Inside("document.activeElement==="+field+".input"));
        async Task Save(int revision,string value){
            await p.Click(Element("save"));
            await p.Wait(model+".info.revision==="+revision+"&&"+Inside(field+".saved.value==="+J(value)+"&&!"+field+".dirty&&!"+field+".pending"));
            var frames=Frames(store);
            var changes=frames.Last().Commit["Changes"]!.AsArray();
            That(frames.Count==revision&&changes.Count==1&&changes[0]!["Target"]!["ObjectId"].S()==body&&
                changes[0]!["Target"]!["FieldId"].S()==key&&changes[0]!["Value"].S()==value,"Expected one exact common body delta");
        }
        async Task Undo(int revision){
            await p.Click(Element("bodyUndo"));
            await p.Wait(Inside(field+".dirty&&"+field+".input.value==="+J(TextareaValue(original))));
            That(Frames(store).Count==revision-1,"Undo submitted before explicit Save");
            await Save(revision,original);
        }
        async Task<string> Job(int revision,bool run=false,bool failure=false){
            int results=host.Results;
            await p.Click(Q(run?"#run-preview":"#build"));
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);
            That(review["revision"].I()==revision&&review["resourceRevision"].I()==2&&!review["includeResources"]!.GetValue<bool>()&&review["frameRuntime"]!.GetValue<bool>()==run,"Wrong gameplay snapshot");
            await host.Command("approve "+id+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(id)+")",state=failure?"failed":run?"running":"completed";
            await p.Wait("['"+state+"','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()==state,"Game job failed "+host.FailureReason(id));
            if(failure){
                That(host.Results==results&&(await p.Eval(job+".message.includes('CS0103')"))!.GetValue<bool>(),"Failed Build published an artifact or lost the compiler error");
                observations.Add(new{revision,diagnostic="CS0103",newResults=host.Results-results});
            }
            return id;
        }
        async Task<string> Build(int revision,int delta){
            string job=await Job(revision);
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(job),"reconstruction-receipt.json")));
            string output=receipt["report"]!["output"].S();
            observations.Add(new{revision,delta,output=await CheckAction(output,delta)});
            return output;
        }
        async Task Play(int revision,int delta){
            string job=model+".jobs.find(j=>j.id==="+J(await Job(revision,run:true))+")",canvas=Q("#run-surface");
            await p.Wait("runOutput?.surfaceCursor&&"+job+".frame.inputEnabled&&"+job+".frame.mode==='running'&&"+canvas+".width===300",60);
            await p.Eval(canvas+".focus()");await p.Wait("document.activeElement==="+canvas);
            await p.KeyPress("A","KeyA",65,10);
            string pixel(int x,int y)=>canvas+".getContext('2d').getImageData("+x+","+y+",1,1).data.join(',')";
            int width=1+(delta-1)*6;
            await p.Wait(job+".frame.inputAck===1&&"+pixel(75,90)+"==='32,208,112,255'&&"+pixel(57,84)+"==='12,32,150,255'&&"+
                pixel(width-1,0)+"==='32,208,112,255'&&"+pixel(width,0)+"==='22,33,45,255'");
            observations.Add(new{revision,delta,width,edge=await p.Eval(pixel(width-1,0)),next=await p.Eval(pixel(width,0)),sprite=await p.Eval(pixel(57,84))});
            await p.Click(Q("#stop"));await p.Wait(job+".state==='cancelled'&&!runOutput",120);
        }
        await p.Fill(Element("input"),edited);
        await p.Wait(Inside(field+".dirty&&"+field+".bodyUndo.disabled"));
        string baseline=await Build(2,1);
        That(Frames(store).Count==2&&(await p.Eval(Inside(field+".dirty&&"+field+".input.value==="+J(edited))))!.GetValue<bool>(),"Build consumed the private draft");
        pass("Widget action opens its local Module implementation. A +3 draft survives the original +1 Build and detached 1,2 calls");
        await Save(3,edited);
        string good=await Build(3,3);
        var prior=Snapshot(good);
        foreach(string path in Directory.GetFiles(good,"*",SearchOption.AllDirectories)){
            string copy=Path.Combine(detached,Path.GetRelativePath(good,path));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(path));
        }
        await Play(3,3);
        await CheckAction(baseline,1);
        pass("Explicit body Save and Build produced 3,6 and a 13-pixel live counter with the original Sprite. Older build remains 1,2");
        await Undo(4);await Play(4,1);
        pass("Single-body Undo returned the exact original as a draft. Explicit Save restored the one-pixel live counter");
        await p.Fill(Element("input"),invalid);await Save(5,invalid);
        await Job(5,failure:true);
        Same(good,prior);
        observations.Add(new{afterFailure=await CheckAction(good,3),filesCompared=prior.Count});
        await Undo(6);await Build(6,1);
        Same(good,prior);
        File.WriteAllText(Path.Combine(tools.Evidence,"creator-logic.json"),J(observations));
        pass("CS0103 reported without publishing. Prior explicit Build unchanged and executable. Undo of broken body restored 1,2");
    }
}
