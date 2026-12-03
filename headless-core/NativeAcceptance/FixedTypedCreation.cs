using static Check;

sealed partial class Scenarios
{
    public async Task FixedTypedCreation()
    {
        string source=Path.Combine(tools.Root,"fixed-typed-creation"),store=source+"-store",anchor=Id("Anchorone"),schema=Id("FixedSchema"),existing=Id("Sourceobject"),first=Id("Typedfirst"),second=Id("Typedsecond"),reference=Id("Base");
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element CompoundPart schema "compound-part.celem";
            element FixedSchema schema "fixed-schema.celem";
            element Sourceobject object "sourceobject.celem";
            always Integrated.App::Sourceobject;
            """);
        Write(source,"compound-part.celem",$"schema {Id("CompoundPart")} {{ field Tag single general string; field Enabled single general bool; }}");
        Write(source,"fixed-schema.celem",$$"""
            schema {{schema}} {
                field Count single general int;
                field Nested single compound {{Id("CompoundPart")}};
                field Link single reference {{Id("BaseSchema")}};
                field Many multiple general long;
                value editorInformationDefaults = "typed-json-v1";
                value editorFieldDefault_Count = "7";
                value editorFieldDefault_Nested = "{\"Tag\":\"default\",\"Enabled\":true}";
                value editorFieldDefault_Many = "[9223372036854775807]";
            }
            """);
        Write(source,"sourceobject.celem",$$"""
            object {{existing}} {
                use schema {{schema}};
                data Count = 1;
                data Nested = { Tag = "existing"; Enabled = false; };
                data Link = {{reference}};
                data Many = [1,2];
            }
            """);
        const string nested="{\"Tag\":\"default\",\"Enabled\":true}",edited="{\"Tag\":\"edited\",\"Enabled\":false}",many="[9223372036854775807]";
        string referenceText="{\"$ref\":"+J(reference)+"}";
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string FormControl(string field)=>Page.Field(anchor,"object:new")+".querySelector("+J("[data-initial-field=\""+field+"\"]")+")";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{anchor,schema,existing})await page.Open(id);
            await Monitor(p);await Monitor(q);
            await FormMode(p,anchor,"reuse","FixedSchema","Typedfirst");
            That((await p.Eval(FormControl("Count")+".value")).S()=="7"&&(await p.Eval(FormControl("Nested")+".value")).S()==nested&&
                (await p.Eval(FormControl("Many")+".value")).S()==many,"Native default snapshots did not populate the actual creation form");
            await Initial(p,anchor,"Link",referenceText);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Initial typed/default draft disclosed");
            // Updating the schema default cannot override a visible draft.
            await q.Input(schema,"$default:Count","8");await q.Button(schema,"$default:Count");await r.Confirm(schema,"$default:Count",Datum(true,"8"));
            await p.Wait("schemaEditBootstrap.get('FixedSchema')?.defaults.Count==='8'");
            That((await p.Eval(FormControl("Count")+".value")).S()=="7","Default update silently changed active creation input");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await r.Open(first);
            await r.Confirm(first,"Count","7");await r.Confirm(first,"Nested",nested);await r.Confirm(first,"Link",referenceText);await r.Confirm(first,"Many",many);
            await q.Wait("schemaEditBootstrap.get('FixedSchema')?.version===1");
            await FormMode(q,anchor,"reuse","FixedSchema","Typedsecond");
            That((await q.Eval(FormControl("Count")+".value")).S()=="8","New form did not consume current default");
            await Initial(q,anchor,"Link","{\"$ref\":"+J(existing)+"}");
            var before=Snapshot(store);await q.Button(anchor,"object:new");await q.Wait(Page.State(anchor,"object:new")+".state.textContent.includes('Invalid field value')");Same(store,before);
            await Initial(q,anchor,"Link",referenceText);await q.Button(anchor,"object:new");await FormReady(q,anchor);
            await r.Open(second);await r.Confirm(second,"Count","8");
            await p.Open(first);await q.Open(first);await p.Input(first,"Nested",edited);
            await RejectSubmit(p,first,"Nested","{\"Unknown\":true}",store,"Invalid field value");
            await p.Button(first,"Nested");await r.Confirm(first,"Nested",edited);
            await q.Open(second);await q.Save(second,"Many","[-9223372036854775808]","[-9223372036854775808]");
            await r.Confirm(existing,"Count",1);await r.Confirm(first,"Count","7");await r.Confirm(second,"Count","8");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var r=await Login(server,"reader");await r.Open(first);await r.Open(second);
            await r.Confirm(first,"Nested",edited);await r.Confirm(second,"Many","[-9223372036854775808]");await r.Confirm(second,"Link",referenceText);
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            var a=Element(receipt,first)["typedData"]!;var b=Element(receipt,second)["typedData"]!;
            That(a["Count"]!["scalar"].I()==7&&b["Count"]!["scalar"].I()==8&&a["Nested"]!["members"]!["Tag"]!["scalar"].S()=="edited"&&
                b["Link"]!["reference"].S()==reference&&b["Many"]!["items"]![0]!["scalar"]!.GetValue<long>()==long.MinValue,
                "Native fixed schema creation/reconstruction differs");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("fixed admitted schema reuse with explicit current native default snapshots, compound/reference/array initial values and edits, incompatible reference refusal, source-offline restart and Build");
    }
}
