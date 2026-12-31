using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task RigVariant()
    {
        const string rig="Example.RigAsset::Rig";
        const double middle=.137369;
        string source=Path.Combine(tools.Root,"variant-test"),store=source+"-store",config=source+"-home.json";
        WriteRigFixture(source);
        const string slot="Example.RigAsset::Variant";
        var pack=Path.Combine(source,"packs","bone-variant");
        Directory.CreateDirectory(pack);
        foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs","bone-variant")).Where(f=>Path.GetExtension(f) is ".celem" or ".csbody" or ".cpack"))
            HostTools.WriteFixture(Path.Combine(pack,Path.GetFileName(file)),File.ReadAllBytes(file));
        Append(source,"project.cproj","""
            registry Confectory.BoneVariant "packs/bone-variant/pack.cpack";
            dependency Confectory.BoneVariant version "0.1.0";
            element Variant object "Variant.celem";
            always Example.RigAsset::Variant;
            """);
        Write(source,"Variant.celem","""object Example.RigAsset::Variant extends Confectory.BoneVariant::VariantDocument { value document = ""; }""");
        Append(source,"Main.celem","use object Example.RigAsset::Variant; provide Confectory.BoneVariant::ResolveBind with Confectory.BoneVariant::ResolveBindBody;");
        Append(source,"MainBody.celem","import Confectory.BoneVariant::ResolveBind as ResolveBind (string, string, string) -> string;");
        Write(source,"MainBody.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string Read(string id)=>System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            string original=Read("Example.RigAsset::Rig");
            string pose=calls.ResolveBind.Invoke("Example.RigAsset::Rig",original,Read("Example.RigAsset::Variant"));
            if(calls.Evaluate.Invoke(original,"Open",.06,false)!=calls.Evaluate.Invoke(pose,"Open",.06,false))return 1;
            Console.WriteLine("POSE_PROOF "+pose);
            return 0;
            """);
        // An uneven clip with a held tail and duplicate labels. Only the disposable fixture is authored.
        var path=Path.Combine(source,"Rig.celem");
        string text=File.ReadAllText(path);
        var model=Parse(Parse(text.Split("document = ")[1].Split(';')[0]).S());
        var open=model["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!;
        open["deltas"]![0]!["duration"]=middle;open["deltas"]![1]!["duration"]=1.187654;
        open["duration"]=2;
        foreach(var j in model["joints"]!.AsArray())
            if(j!["id"].S() is "tower" or "boom")j["name"]="Twin";
        File.WriteAllText(path,text.Split("document = ")[0]+"document = "+J(model.ToJsonString())+"; }");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Motion keys",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string K(string part)=>C("[data-part=rig-"+part+"]");
        string v=Page.State(slot,"document"),f=Page.State(rig,"document");
        string V(string key)=>C("dialog[data-rig-variant][open] [data-part="+key+"]");
        string joint=V("variant-joint"),x=V("rig-bind-translation-0"),keep=V("variant-keep");
        string edit=C("[data-part=variant-edit]"),undo=C("[data-part=variant-undo]");
        for(int step=0;step<5;step++)
        {
            await using var host=await StartHome(config,traceLinux:false);
            await host.ParticipantReply("owner rig "+secret,true);
            await using var p=await browser.NewPage(host.Url);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=rig]"));await p.Wait("editors.get('rig')?.ready");
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Click(C("#finder-areas [data-area=visual]"));
            await p.Fill(C("#visual-kind"),"BoneVariant");
            await p.Click(C("[data-visual-source='"+slot+"']"));
            await p.Wait(edit+"&&!"+edit+".disabled");
            async Task Open()
            {
                await p.Click(edit);await p.Wait(joint+"?.options.length===5");
                await p.Wait(joint+".textContent.includes('Twin · tower')&&"+joint+".textContent.includes('Twin · boom')");
                await p.Fill(joint,"tower");
            }
            async Task Save(int revision)
            {
                await p.Wait(E(v+".dirty&&!"+v+".pending"));await p.Click(E(v+".save"));
                await p.Wait(E("!"+v+".dirty&&!"+v+".pending"));That(Frames(store).Count==revision,"Unexpected journal");
            }
            Console.WriteLine("Home opened variant at restart "+step);
            await p.Wait(E(v+".saved.version==="+(step+1)));
            if(step==0){
                await Open();
                await p.Fill(x,"3");await p.Click(V("variant-cancel"));
                await p.Wait(E("!"+v+".dirty"));
                await p.Fill(K("mode"),"bind");await p.Fill(K("joint"),"tower");await p.Fill(K("bind-translation-0"),"8.5");
                string draft=(await p.Eval(E(f+".input.value"))).S();
                await Open();await p.Wait(x+".value==='0'");
                await p.Fill(V("rig-bind-scale-0"),"0");await p.Wait(keep+".disabled");
                await p.Fill(V("rig-bind-scale-0"),"2");await p.Fill(x,"3");
                await p.Fill(joint,"boom");await p.Fill(x,"4");
                await p.Click(keep);await p.Wait(E(v+".dirty"));
                That(Frames(store).Count==0&&host.Results==0,"Unexpected apply write");
                var invite=await host.ParticipantReply("invite rig Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/rig/")){
                    await guest.Fill(Q("#token"),invite["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected");
                    await guest.Open(slot);await guest.Wait(Q("[data-part=variant-edit]")+".disabled&&!"+v+".input.value");
                }
                var artist=await host.ParticipantReply("invite rig Artist editor",true);
                await using(var peer=await browser.NewPage(host.Url+"project/rig/")){
                    await peer.Fill(Q("#token"),artist["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
                    await peer.Open(slot);await peer.Click(Q("[data-part=variant-edit]"));
                    await peer.Wait(Q("[data-part=variant-keep]")+"?.isConnected");
                    await peer.Eval("window.oldKeep=document.querySelector('[data-part=variant-keep]');true");
                    Console.WriteLine("Two private sessions and viewer verified. Saving only variant.");
                    await Save(1);
                    await peer.Wait("!"+Q("dialog[data-rig-variant]")+"&&"+v+".saved.version===2");
                    await peer.Eval("oldKeep.click()");await peer.Wait("!"+v+".dirty");
                }
                That((await p.Eval(E(f+".input.value"))).S()==draft,"Base draft changed");
                Console.WriteLine("Variant only revision 1. Cancel, invalid scale, protected source draft, viewer, stale peer.");
            }else if(step==1){
                await Open();await p.Wait(x+".value==='3'");
                await p.Click(V("variant-reset"));await p.Wait(x+".value==='0'");
                await p.Click(keep);await p.Wait(E(v+".dirty"));
                That(Frames(store).Count==1,"Reset wrote to store");
                That(host.Results==0,"Unexpected automatic Build");
                string target=OperatingSystem.IsLinux()?"linux":"windows";
                await p.Fill("document.querySelector('#run-target')",target);await p.Click("document.querySelector('#run')");
                await p.Wait("editors.get('rig').jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval("editors.get('rig').jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);That(review["revision"].I()==1,"Exact confirmed asset revision not selected");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job="editors.get('rig').jobs.find(j=>j.id==="+J(id)+")";
                await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()=="completed","Actual native Build/Run failed: "+(await p.Eval(job+".message")).S());
                string artifact=await host.Artifact(id);
                var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
                string result=receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("POSE_PROOF ",StringComparison.Ordinal))[11..];
                var expected=model.DeepClone();
                var joints=expected["joints"]!.AsArray();
                var tower=joints.Single(j=>j!["id"].S()=="tower")!["bind"]!;
                tower["translation"]![0]=3;tower["scale"]![0]=2;
                joints.Single(j=>j!["id"].S()=="boom")!["bind"]!["translation"]![0]=4;
                That(JsonNode.DeepEquals(Parse(result),expected),"Independent bind or original motion mismatch");
                Console.WriteLine("Approved isolated Run r1 matched all joints and actions, identical Open .06 pose despite local reset");
                await p.Click(E(v+".reset"));await p.Wait(E("!"+v+".dirty"));
                await p.Fill(K("mode"),"bind");await p.Fill(K("joint"),"tower");
                await p.Click(K("remove"));
                await p.Wait(K("remove-status")+".textContent.includes('뼈대 변형')&&"+K("remove-apply")+".hidden");
                await p.Click(K("remove-cancel"));
                await p.Click(undo);await p.Wait(E(v+".dirty&&!"+v+".input.value"));await Save(2);
            }else if(step==2){
                await p.Wait(E("!"+v+".input.value"));
                await Open();await p.Wait(x+".value==='0'");
                await p.Click(V("variant-cancel"));
                That(JsonNode.DeepEquals(Parse((await p.Eval(E(f+".input.value"))).S()),model),"Source changed");
                await p.Click(undo);await p.Wait(E(v+".dirty&&"+v+".input.value.length>0"));await Save(3);
            }else if(step==3){
                await Open();await p.Wait(x+".value==='3'");
                await p.Click(V("variant-reset"));await p.Click(keep);
                await Save(4);
            }else{
                await Open();await p.Wait(x+".value==='0'");
                await p.Fill(joint,"boom");await p.Wait(x+".value==='4'");
                await p.Click(V("variant-cancel"));
                That(Frames(store).Count==4&&host.Results==0,"Unexpected change after restart");
                Console.WriteLine("Reference guard, Undo to empty, restore, single override reset and sibling preservation verified.");
            }
            Same(source,original);
        }
        pass("Home BoneVariant bind creation, confirmed resolution, revision isolation, Undo and restart");
    }
}
