using static Check;

sealed partial class Scenarios
{
    public async Task NominalAuthoring()
    {
        string source=Path.Combine(tools.Root,"nominal-authoring"),store=source+"-store",anchor=Id("Anchorone"),
            kind=Id("Newkind"),part=Id("PartSchema"),targetSchema=Id("Targetkind"),target=Id("Targetobject"),
            ownerSchema=Id("Ownerkind"),owner=Id("Ownerobject"),second=Id("Secondtarget"),partObject=Id("Partobject"),other=Id("Other");
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element PartSchema schema "part-schema.celem";
            """);
        string members=J(new[]{new{id="ready",name="Ready"},new{id="done",name="Done"}});
        string renamed=J(new[]{new{id="done",name="Completed"},new{id="ready",name="Ready now"}});
        string expanded=J(new[]{new{id="paused",name="Paused"},new{id="done",name="Completed"},new{id="ready",name="Ready now"}});
        Write(source,"part-schema.celem",$"schema {part} {{ field Code single general long; field Name single general string; value editorInformationDefaults = \"typed-json-v1\"; }}");
        // The original compound use makes its type contract immutable for
        // the captured admission proof. It is not a generic CLR name.
        Append(source,"other-schema.celem",$"field Part single compound {part}; field Links multiple reference {part};");
        Append(source,"other.celem","data Part = { Code = 1; Name = \"baseline\"; }; data Links = [];");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string enumType="native:single:enum:"+kind,compoundType="native:single:compound:"+part,
            dynamicRef="native:single:reference:"+targetSchema,dynamicCompound="native:single:compound:"+targetSchema,
            enumArray="native:multiple:enum:"+kind;
        const string initialPart="{\"Code\":9223372036854775807,\"Name\":\"new\"}";
        string nested="{\"Mood\":\"ready\",\"Part\":"+initialPart+"}",merged="{\"Mood\":\"done\",\"Part\":{\"Code\":9223372036854775807,\"Name\":\"changed\"}}",link="{\"$ref\":"+J(target)+"}",linkSecond="{\"$ref\":"+J(second)+"}";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(anchor);
            await Monitor(p);await Monitor(q);
            string kindForm=Page.Field(anchor,"kind:new");
            await p.Fill(kindForm+".querySelector('[data-part=\"kind-name\"]')","Newkind");
            await p.Fill(kindForm+".querySelector('[data-part=\"kind-members\"]')",members);
            await FormMode(q,anchor,"pair","Newkind","Collisionobject");await Define(q,anchor,0,"Count","int","1");
            await Rebut(p,q,anchor,"kind:new",anchor,"object:new",store);
            await q.Button(anchor,"object:new","초안 취소");
            await p.Button(anchor,"kind:new");await r.Wait(Listed(kind));
            foreach(var page in new[]{p,q,r})await page.Open(kind);
            await r.Confirm(kind,"$kind-members",members);
            var initialContract=Parse((await p.Eval(Page.State(kind,"$definition")+".input.value")).S())["contract"]!;
            string shape=initialContract["shapeHash"].S();
            await p.Input(kind,"$kind-members",renamed);
            await RejectSubmit(p,kind,"$kind-members",J(new[]{new{id="different",name="Different"}}),store,"Invalid field value");
            await p.Button(kind,"$kind-members");await r.Confirm(kind,"$kind-members",renamed);
            await r.Wait("JSON.parse("+Page.State(kind,"$definition")+".input.value).contract.members.some(m=>m.name==='Completed')");
            var afterContract=Parse((await r.Eval(Page.State(kind,"$definition")+".input.value")).S())["contract"]!;
            That(afterContract["shapeHash"].S()==shape&&afterContract["members"]!.AsArray().Single(row=>row!["id"].S()=="ready")!["value"].I()==1&&
                afterContract["members"]!.AsArray().Single(row=>row!["id"].S()=="done")!["value"].I()==2,"Kind display reorder changed CLR identity");
            await p.Wait("nominalAuthoringChoices.some(choice=>choice.type==="+J(enumType)+")");
            await FormMode(p,anchor,"pair","Targetkind","Targetobject");
            await Define(p,anchor,0,"Mood",enumType,J("wrong-member"));
            await Define(p,anchor,1,"Part",compoundType,initialPart);
            var before=Snapshot(store);await p.Button(anchor,"object:new");await p.Wait(Page.State(anchor,"object:new")+".state.textContent.includes('Invalid field value')");Same(store,before);
            await Define(p,anchor,0,"Mood",enumType,J("ready"));
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await r.Open(target);
            await r.Confirm(target,"Mood",J("ready"));await r.Confirm(target,"Part",initialPart);
            await q.Wait("schemaEditBootstrap.get('Targetkind')?.nominal===true");
            // A new schema can refer to a previously confirmed nominal
            // declaration and its object. No forward/placeholding target.
            await FormMode(q,anchor,"pair","Ownerkind","Ownerobject");
            await Define(q,anchor,0,"Link",dynamicRef,"{\"$ref\":"+J(Id("Missing"))+"}");
            await Define(q,anchor,1,"Nested",dynamicCompound,nested);
            await Define(q,anchor,2,"Kinds",enumArray,"[\"ready\",\"done\"]");
            before=Snapshot(store);await q.Button(anchor,"object:new");await q.Wait(Page.State(anchor,"object:new")+".state.textContent.includes('Invalid field value')");Same(store,before);
            await Define(q,anchor,0,"Link",dynamicRef,link);await q.Button(anchor,"object:new");await FormReady(q,anchor);await r.Open(owner);
            await r.Confirm(owner,"Link",link);await r.Confirm(owner,"Nested",nested);await r.Confirm(owner,"Kinds","[\"ready\",\"done\"]");
            await p.Wait("schemaEditBootstrap.get('Ownerkind')?.nominal===true");
            await FormMode(p,anchor,"reuse","Targetkind","Secondtarget");
            await Initial(p,anchor,"Mood",J("done"));await Initial(p,anchor,"Part","{\"Code\":-9223372036854775808,\"Name\":\"second\"}");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await r.Open(second);await r.Confirm(second,"Mood",J("done"));
            await p.Open(owner);await q.Open(owner);
            // Add a native member to a Kind with already-confirmed typed
            // consumers. Old identities keep their values and generated
            // type; only the added member changes the explicit build ABI.
            await p.Input(kind,"$kind-members",expanded);
            await RejectSubmit(p,kind,"$kind-members",J(new[]{new{id="ready",name="Ready now"}}),store,
                "사용 중인 종류 항목입니다. 연결된 값 또는 호출을 먼저 변경하세요. 초안을 유지했습니다.",409);
            Console.WriteLine("KIND rejected deleting a selected array member with no journal mutation");
            await p.Button(kind,"$kind-members");await r.Confirm(kind,"$kind-members",expanded);
            // Same member ID in a different nominal contract is not a use.
            var parallel=Id("Parallelkind");
            await p.Fill(kindForm+".querySelector('[data-part=kind-name]')","Parallelkind");
            await p.Fill(kindForm+".querySelector('[data-part=kind-members]')",members);
            await p.Button(anchor,"kind:new");await r.Wait(Listed(parallel));
            await p.Open(parallel);await r.Open(parallel);
            var retained=J(new[]{new{id="ready",name="Ready"}});
            await p.Save(parallel,"$kind-members",retained,retained);await r.Confirm(parallel,"$kind-members",retained);
            await r.Confirm(owner,"Kinds","[\"ready\",\"done\"]");
            Console.WriteLine("KIND same member ID in unrelated contract retired without changing the live array");
            await r.Wait("JSON.parse("+Page.State(kind,"$definition")+".input.value).contract.members.length===3");
            var grown=Parse((await r.Eval(Page.State(kind,"$definition")+".input.value")).S())["contract"]!;
            That(grown["shapeHash"].S()!=shape&&grown["clrType"].S()==initialContract["clrType"].S()&&
                grown["members"]!.AsArray().Single(row=>row!["id"].S()=="ready")!["value"].I()==1&&
                grown["members"]!.AsArray().Single(row=>row!["id"].S()=="done")!["value"].I()==2&&
                grown["members"]!.AsArray().Single(row=>row!["id"].S()=="paused")!["value"].I()==3,"Additive Kind changed existing member mapping");
            await p.Open(target);await p.Save(target,"Mood",J("paused"),J("paused"));await r.Confirm(target,"Mood",J("paused"));
            await p.Input(owner,"Link",linkSecond);await RejectSubmit(p,owner,"Link","{\"$ref\":"+J(Id("Other"))+"}",store,"Invalid field value");
            await p.Button(owner,"Link");await r.Confirm(owner,"Link",linkSecond);
            // The just-created native compound root uses the same stable
            // path journal as captured compound values, not a special
            // whole-value save. Both browsers may submit independent leaves.
            const string moodPath="$path:Nested/Mood",namePath="$path:Nested/Part/Name",widePath="$path:Nested/Part/Code";
            foreach(var page in new[]{p,q,r})await page.Confirm(owner,"Nested",nested);
            await p.Input(owner,moodPath,J("done"));await q.Input(owner,namePath,J("changed"));
            await p.Button(owner,moodPath);await q.Button(owner,namePath);
            foreach(var page in new[]{p,q,r})
            {
                await page.Confirm(owner,"Nested",merged);await page.Confirm(owner,widePath,Datum(true,"9223372036854775807"));
            }
            var memberFrames=Frames(store).TakeLast(2).ToArray();
            That(memberFrames.All(frame=>frame.Commit["Changes"]!.AsArray().Count==1&&frame.Commit["Changes"]![0]!["Target"]!["FieldId"].S().StartsWith("$path:Nested/",StringComparison.Ordinal)),
                "New compound member save rewrote the root");
            // Parent/child conflict is still explicit. Remove the subtree
            // only after consent, and keep the unsaved child draft intact.
            await p.Input(owner,"Nested","{\"Mood\":\"done\"}");await q.Input(owner,widePath,"-1");
            await Rebut(p,q,owner,"Nested",owner,"Nested",store);
            await Consent(p,q,owner,"Nested",owner,"Nested");
            foreach(var page in new[]{p,q,r})await page.Confirm(owner,"Nested","{\"Mood\":\"done\"}");
            That((await q.Eval(Page.State(owner,widePath)+".dirty&&"+Page.State(owner,widePath)+".input.disabled"))!.GetValue<bool>(),"New compound removed member draft lost");
            // The same confirmed registry index also resolves the target
            // through an existing structured reference field's native proof.
            await FormMode(p,anchor,"reuse","PartSchema","Partobject");
            await Initial(p,anchor,"Code","77");await Initial(p,anchor,"Name",J("part"));
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await r.Open(partObject);
            await p.Open(other);await r.Open(other);
            await DataSave(p,other,"Links",true,"[{\"$ref\":"+J(partObject)+"}]");
            await r.Confirm(other,DataTarget("Links"),Datum(true,"[{\"$ref\":"+J(partObject)+"}]"));
            // Contract lifetime is immutable; a referenced dynamic object
            // cannot be removed under a fabricated reverse-proof shortcut.
            await ProposeRefusal(p,anchor,"object:presence:Targetkind:Secondtarget",0,409,"reference_unverified");
            await ProposeRefusal(p,anchor,"schema:field:Targetkind:Extra",1,409,"reference_unverified");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(owner);await p.Open(target);await p.Open(second);await p.Open(kind);await p.Confirm(kind,"$kind-members",expanded);
            await p.Confirm(owner,"Link",linkSecond);await p.Confirm(owner,"Nested","{\"Mood\":\"done\"}");await p.Confirm(target,"Mood",J("paused"));
            await p.Button(owner,"Nested","값 그룹 Undo 저장");await p.Confirm(owner,"Nested",merged);
            await p.Save(second,"Mood",J("ready"),J("ready"));
        }
        var receipt=await Build(store,revision+2,digest,"portable");
        try
        {
            string output=receipt["output"].S();
            string kindDeclaration=File.ReadAllText(Path.Combine(output,"overlay-kind-Newkind.celem"));
            That(kindDeclaration.Contains("Completed",StringComparison.Ordinal)&&kindDeclaration.Contains("Paused",StringComparison.Ordinal)&&kindDeclaration.Contains("editorEnumNumbers",StringComparison.Ordinal),"Native Kind metadata not reconstructed");
            string targetDeclaration=File.ReadAllText(Path.Combine(output,"overlay-object-Targetkind.celem")),ownerDeclaration=File.ReadAllText(Path.Combine(output,"overlay-object-Ownerkind.celem"));
            That(targetDeclaration.Contains("field Mood single enum "+kind,StringComparison.Ordinal)&&targetDeclaration.Contains("field Part single compound "+part,StringComparison.Ordinal)&&
                ownerDeclaration.Contains("field Link single reference "+targetSchema,StringComparison.Ordinal)&&ownerDeclaration.Contains("field Nested single compound "+targetSchema,StringComparison.Ordinal)&&
                ownerDeclaration.Contains("field Kinds multiple enum "+kind,StringComparison.Ordinal),"Native authored schema grammar differs");
            var actual=Element(receipt,owner)["typedData"]!;
            That(actual["Link"]!["reference"].S()==second&&actual["Nested"]!["members"]!["Part"]!["members"]!["Code"]!["scalar"]!.GetValue<long>()==long.MaxValue&&
                actual["Nested"]!["members"]!["Part"]!["members"]!["Name"]!["scalar"].S()=="changed"&&actual["Nested"]!["members"]!["Mood"]!["scalar"].S()=="done"&&
                actual["Kinds"]!["items"]![1]!["scalar"].S()=="done"&&Element(receipt,target)["typedData"]!["Mood"]!["scalar"].S()=="paused"&&Element(receipt,second)["typedData"]!["Mood"]!["scalar"].S()=="ready"&&
                Element(receipt,other)["typedData"]!["Links"]!["items"]![0]!["reference"].S()==partObject,
                "Actual native authored data differs");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native Kind creation and stable display/additive member edit, new compound/reference/Kind schema contracts, independent new compound member deltas and grouped Undo, prior confirmed dynamic schema and object reference identity, incompatible/stale lifetime refusal, replay and actual native Build");
    }
}
