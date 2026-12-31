using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task MixedPrivateTypedOwner()
    {
        string source=Path.Combine(tools.Root,"mixed-private-typed-owner"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",slot="$module-override:"+feature,root="$data:Data",leaf="$path:Data/Nested/Label";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        Append(source,"project.cproj","element LeafSchema schema \"leaf-schema.celem\"; element CompoundSchema schema \"compound-schema.celem\";");
        Write(source,"leaf-schema.celem",$"schema {Id("LeafSchema")} {{ field Label single general string; field Wide single general long; }}");
        Write(source,"compound-schema.celem",$"schema {Id("CompoundSchema")} {{ field Flag single general bool; field Nested single compound {Id("LeafSchema")}; field Many multiple general int; }}");
        Append(source,"other-schema.celem",$"field Data single compound {Id("CompoundSchema")};");
        Append(source,"other.celem","data Data = { Flag = false; Nested = { Label = \"original\"; Wide = 9007199254740993; }; Many = [1, 2]; };");
        const string initial="{\"Flag\":false,\"Nested\":{\"Label\":\"original\",\"Wide\":9007199254740993},\"Many\":[1,2]}",
            changed="{\"Flag\":true,\"Many\":[7,8]}";
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("typed-private-owner="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string control=Page.Field(feature,form),state=Page.State(feature,form);
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module})await page.Open(id);
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Confirm(owner,root,Datum(true,initial));
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
            await p.Input(owner,root,changed);await q.Input(owner,leaf,J("peer"));await q.Close(owner);
            await Monitor(p);
            int before=Frames(store).Count;await MixedChoose(p,(feature,form),(owner,root));await MixedClick(p);
            try{await q.Wait("documents.get("+J(owner)+").fields.get("+J(leaf)+").incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Typed private preflight: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(owner);await q.Button(owner,leaf,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Private typed root rebut partially committed");
            await q.Button(owner,leaf,"초안 취소");
            await MixedChoose(p,(feature,form),(owner,root));await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,slot,copy);await r.Confirm(owner,root,Datum(true,changed));await r.Confirm(owner,leaf,Datum(false,null));
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Any(change=>change!["Target"]!["FieldId"].S()==leaf),"Compound owner exact derived leaf missing");
            await MixedTargetOnly(p);revision=Frames(store).Count;Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool restored)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                var data=Element(built,owner)["typedData"]!["Data"]!["members"]!;
                That(data["Flag"]!["scalar"]!.GetValue<bool>()!=restored&&(data["Nested"] is not null)==restored&&built["stdout"].S().Contains("typed-private-owner=7",StringComparison.Ordinal),"Typed private owner reconstruction differs");
                if(restored)That(data["Nested"]!["members"]!["Wide"]!["scalar"]!.GetValue<long>()==9007199254740993L,"Wide owner value lost");
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["implementation"].S()==(restored?donor:copy)),"Private typed slot differs");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);
            await MixedUndoClick(p,revision);await MixedDone(p,revision+1);
            await p.Confirm(owner,slot,"");await p.Confirm(owner,root,Datum(true,initial));
        }
        await Run(true);Same(source+"-offline",original);
        pass("native private copy with complete owner compound root and named leaf group, hidden peer conflict and exact wide-long inverse, detached Build/Run");
    }
}
