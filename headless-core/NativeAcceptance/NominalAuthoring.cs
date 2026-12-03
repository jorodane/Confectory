using static Check;

sealed partial class Scenarios
{
    public async Task NominalAuthoring()
    {
        string source=Path.Combine(tools.Root,"nominal-authoring"),store=source+"-store",anchor=Id("Anchorone"),
            kind=Id("Mood"),part=Id("PartSchema"),targetSchema=Id("Targetkind"),target=Id("Targetobject"),
            ownerSchema=Id("Ownerkind"),owner=Id("Ownerobject"),second=Id("Secondtarget"),partObject=Id("Partobject"),other=Id("Other");
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element Mood enum "mood.celem";
            element PartSchema schema "part-schema.celem";
            """);
        var members=new[]{new{id="ready",name="Ready"},new{id="done",name="Done"}};
        var numbers=new Dictionary<string,int>{{"ready",12},{"done",23}};
        Write(source,"mood.celem",$"enum {kind} {{ value editorEnumProfile=\"nominal-members-native-v2\"; value editorEnumValues={J(J(members))}; value editorEnumNumbers={J(J(numbers))}; }}");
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
        string nested="{\"Mood\":\"ready\",\"Part\":"+initialPart+"}",link="{\"$ref\":"+J(target)+"}",linkSecond="{\"$ref\":"+J(second)+"}";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(anchor);
            await Monitor(p);await Monitor(q);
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
            await p.Input(owner,"Link",linkSecond);await RejectSubmit(p,owner,"Link","{\"$ref\":"+J(Id("Other"))+"}",store,"Invalid field value");
            await p.Button(owner,"Link");await r.Confirm(owner,"Link",linkSecond);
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
            await using var p=await Login(server,"writerA");await p.Open(owner);await p.Open(target);await p.Open(second);
            await p.Confirm(owner,"Link",linkSecond);await p.Confirm(owner,"Nested",nested);await p.Confirm(target,"Mood",J("ready"));
            await p.Save(second,"Mood",J("ready"),J("ready"));
        }
        var receipt=await Build(store,revision+1,digest,"portable");
        try
        {
            string output=receipt["output"].S();
            string targetDeclaration=File.ReadAllText(Path.Combine(output,"overlay-object-Targetkind.celem")),ownerDeclaration=File.ReadAllText(Path.Combine(output,"overlay-object-Ownerkind.celem"));
            That(targetDeclaration.Contains("field Mood single enum "+kind,StringComparison.Ordinal)&&targetDeclaration.Contains("field Part single compound "+part,StringComparison.Ordinal)&&
                ownerDeclaration.Contains("field Link single reference "+targetSchema,StringComparison.Ordinal)&&ownerDeclaration.Contains("field Nested single compound "+targetSchema,StringComparison.Ordinal)&&
                ownerDeclaration.Contains("field Kinds multiple enum "+kind,StringComparison.Ordinal),"Native authored schema grammar differs");
            var actual=Element(receipt,owner)["typedData"]!;
            That(actual["Link"]!["reference"].S()==second&&actual["Nested"]!["members"]!["Part"]!["members"]!["Code"]!["scalar"]!.GetValue<long>()==long.MaxValue&&
                actual["Kinds"]!["items"]![1]!["scalar"].S()=="done"&&Element(receipt,second)["typedData"]!["Mood"]!["scalar"].S()=="ready"&&
                Element(receipt,other)["typedData"]!["Links"]!["items"]![0]!["reference"].S()==partObject,
                "Actual native authored data differs");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native new compound/reference/Kind schema contracts, prior confirmed dynamic schema and object reference identity, incompatible/stale lifetime refusal, replay and actual native Build");
    }
}
