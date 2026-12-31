using static Check;

sealed partial class Scenarios
{
    public async Task ActiveSchemaInheritance()
    {
        string source=Path.Combine(tools.Root,"active-schema-parent"),store=source+"-store",schema=Id("ActiveSchema"),parent=Id("ExactParent"),bad=Id("ExpandingParent"),first=Id("Activeone"),second=Id("Activetwo"),child=Id("Activechild"),optional=Id("OptionalParent"),alias=Id("OptionalAlias"),mixed=Id("MixedActive");
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element ActiveSchema schema "active-schema.celem";
            element ExactParent schema "exact-parent.celem";
            element ExpandingParent schema "expanding-parent.celem";
            element OptionalParent schema "optional-parent.celem";
            element OptionalAlias schema "optional-alias.celem";
            element MixedActive schema "mixed-active.celem";
            element Auxiliary schema "auxiliary.celem";
            element Mixedone object "mixed-one.celem";
            element Mixedtwo object "mixed-two.celem";
            element Mixedchild object "mixed-child.celem";
            element Activeone object "active-one.celem";
            element Activetwo object "active-two.celem";
            element Activechild object "active-child.celem";
            always Integrated.App::Activeone;
            always Integrated.App::Activetwo;
            always Integrated.App::Activechild;
            always Integrated.App::Mixedone;
            always Integrated.App::Mixedtwo;
            always Integrated.App::Mixedchild;
            """);
        Write(source,"active-schema.celem",$"schema {schema} {{ field Score single general int; field Wide single general long; }}");
        Write(source,"exact-parent.celem",$"schema {parent} {{ field Score single general int; }}");
        Write(source,"expanding-parent.celem",$"schema {bad} {{ field Score single general string; }}");
        Write(source,"optional-parent.celem",$"schema {optional} {{ field Score single general int; field Extra single general bool; }}");
        Write(source,"optional-alias.celem",$"schema {alias} extends {optional} {{ }}");
        Write(source,"mixed-active.celem",$"schema {mixed} {{ field Score single general int; }}");
        Write(source,"auxiliary.celem",$"schema {Id("Auxiliary")} {{ field Extra single general string; }}");
        Write(source,"mixed-one.celem",$"object {Id("Mixedone")} {{ use schema {mixed}; data Score = 1; }}");
        Write(source,"mixed-two.celem",$"object {Id("Mixedtwo")} {{ use schema {mixed}; data Score = 2; }}");
        Write(source,"mixed-child.celem",$"object {Id("Mixedchild")} extends {Id("Mixedone")} {{ use schema {Id("Auxiliary")}; data Extra = \"retained\"; }}");
        Write(source,"active-one.celem",$"object {first} {{ use schema {schema}; data Score = 5; data Wide = 9007199254740993; }}");
        Write(source,"active-two.celem",$"object {second} {{ use schema {schema}; data Score = 7; data Wide = 10; }}");
        Write(source,"active-child.celem",$"object {child} extends {first} {{ data Score = 6; }}");
        const string field="$schema-extends",extra="$inherited-value:3:Extra";
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{schema,parent,bad,first,second,child,optional,mixed})await page.Open(id);
            await Monitor(p);await Monitor(q);
            await p.Confirm(schema,field,"");
            await p.Input(schema,field,bad);var before=Snapshot(store);await p.Button(schema,field);await p.Wait(Page.State(schema,field)+".state.textContent.includes('schema_inheritance_invalid')&&"+Page.State(schema,field)+".state.textContent.includes('incompatible field')");Same(store,before);
            await p.Button(schema,field,"초안 취소");
            await p.Input(schema,field,parent);await q.Input(second,"Score","8");
            await p.Button(schema,field);await q.Button(second,"Score");
            await r.Confirm(schema,field,parent);await r.Confirm(second,"Score",8);
            await r.Confirm(child,DataTarget("Score"),Datum(true,"6"));
            await r.Wait(DefinitionFields(schema)+".length===2&&"+DefinitionFields(schema)+".every(f=>f.origin==="+J(schema)+")");
            await p.Wait(Page.State(parent,field)+".input.disabled");
            // Source cannot be selected as a parent of a previously unbound
            // schema; a new derived contract would invalidate our proof.
            await p.Input(bad,field,schema);before=Snapshot(store);await p.Button(bad,field);await p.Wait(Page.State(bad,field)+".state.textContent.includes('schema_inheritance_invalid')");Same(store,before);
            await p.Button(bad,field,"초안 취소");
            // Mixed applied schemas cannot acquire optional fields because
            // the inherited object already consumes another field contract.
            await p.Input(mixed,field,optional);before=Snapshot(store);await p.Button(mixed,field);
            await p.Wait(Page.State(mixed,field)+".state.textContent.includes('schema_inheritance_invalid')&&"+Page.State(mixed,field)+".state.textContent.includes('outside the proven optional primitive consumer scope')");Same(store,before);
            await p.Button(mixed,field,"초안 취소");
            // Exact active parent proof can now expand only absent optional
            // primitive fields across all exclusively bound consumers.
            await q.Input(second,"Score","9");await p.Input(schema,field,optional);await p.Button(schema,field);
            foreach(var page in new[]{p,q,r})await page.Confirm(schema,field,optional);
            await r.Wait(Page.State(first,"$inherited-unset:Extra")+".input.disabled");
            foreach(var id in new[]{second,child})await r.Confirm(id,extra,Datum(false,null));
            That((await q.Eval(Page.State(second,"Score")+".dirty&&"+Page.State(second,"Score")+".input.value==='9'"))!.GetValue<bool>(),"Optional schema edit overwrote unrelated input");
            await q.Button(second,"Score","초안 취소");await ProposeRefusal(p,first,"$inherited-unset:Extra",0,403);
            // Existing local leaf objects can independently save the newly
            // inherited field, not an implicit ancestor-derived value.
            foreach(var (page,id,value) in new[]{(p,second,"true"),(q,child,"false")})
            {
                await page.Confirm(id,extra,Datum(false,null));
                await page.Fill(Page.Field(id,extra)+".querySelector('[data-part=\"typed-mode\"]')","local");
                await page.Input(id,extra,value);
            }
            await p.Button(second,extra);await q.Button(child,extra);
            await r.Confirm(second,extra,Datum(true,"true"));await r.Confirm(child,extra,Datum(true,"false"));
            // A populated inherited value may only survive an equivalent
            // ancestry with the exact same declaring origin.
            await p.Input(schema,field,alias);
            await RejectSubmit(p,schema,field,parent,store,"Clear confirmed optional inherited values before changing their declaring contract",expectedStatus:409);
            await p.Button(schema,field);await r.Confirm(schema,field,alias);
            await r.Confirm(second,extra,Datum(true,"true"));await r.Confirm(child,extra,Datum(true,"false"));
            await r.Wait(DefinitionFields(schema)+".some(f=>f.name==='Extra'&&f.origin==="+J(optional)+")");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==6,"Expected exact/optional active parent, independent data, two leaf values and equivalent ancestry");
        Directory.Move(source,source+"-offline");
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            var output=receipt["output"].S();
            That(File.ReadAllText(Path.Combine(output,"active-schema.celem")).Contains("extends "+alias,StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"active-one.celem"))==File.ReadAllText(Path.Combine(source+"-offline","active-one.celem"))&&
                Element(receipt,second)["typedData"]!["Score"]!["scalar"].I()==8&&
                Element(receipt,child)["typedData"]!["Wide"]!["scalar"]!.GetValue<long>()==9007199254740993L&&
                Element(receipt,second)["typedData"]!["Extra"]!["scalar"]!.GetValue<bool>()&&
                !Element(receipt,child)["typedData"]!["Extra"]!["scalar"]!.GetValue<bool>()&&
                Element(receipt,first)["typedData"]!["Extra"] is null,
                "Active schema exact contract, values or inherited consumer differed");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r})foreach(var id in new[]{schema,second,child})await page.Open(id);
            await q.Open(child);await Monitor(p);await Monitor(q);
            await p.Confirm(schema,field,alias);await r.Confirm(second,extra,Datum(true,"true"));await q.Confirm(child,extra,Datum(true,"false"));
            await p.Button(schema,field,"상속 Undo 저장");await r.Confirm(schema,field,optional);
            await r.Confirm(second,extra,Datum(true,"true"));await q.Confirm(child,extra,Datum(true,"false"));
            // Releasing local values is explicit. No parent command may
            // discard confirmed data. Once unset, local draft negotiation
            // protects peers even without the schema window.
            await p.Fill(Page.Field(second,extra)+".querySelector('[data-part=\"typed-mode\"]')","inherit");await p.Button(second,extra);
            await q.Fill(Page.Field(child,extra)+".querySelector('[data-part=\"typed-mode\"]')","inherit");await q.Button(child,extra);
            foreach(var id in new[]{second,child})await r.Confirm(id,extra,Datum(false,null));
            await q.Confirm(child,extra,Datum(false,null));await q.Fill(Page.Field(child,extra)+".querySelector('[data-part=\"typed-mode\"]')","local");await q.Input(child,extra,"true");
            // Parent Undo must route the proposal to the affected child
            // field and retain the old epoch draft if consent is given.
            await p.Confirm(schema,field,optional);await p.Input(schema,field,parent);
            await Rebut(p,q,schema,field,child,extra,store);
            await Consent(p,q,schema,field,child,extra);
            await r.Confirm(schema,field,parent);await r.Wait("!"+Page.State(second,extra));
            That((await q.Eval(Page.State(child,extra)+".dirty&&"+Page.State(child,extra)+".input.disabled"))!.GetValue<bool>(),"Old inherited epoch draft lost");
            await ProposeRefusal(q,child,extra,2,403);
            await p.Confirm(schema,field,parent);await p.Save(schema,field,"","");await r.Confirm(second,"Score",8);
        }
        var restored=await Build(store,revision+5,digest,"portable");
        try
        {
            That(File.ReadAllText(Path.Combine(restored["output"].S(),"active-schema.celem"))==File.ReadAllText(Path.Combine(source+"-offline","active-schema.celem")),"Active schema Undo changed native bytes");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("active local schema exact parent and equivalent same-origin ancestry with populated inherited values, stable field identities and inverse, optional-field expansion, incompatible parent refusal, independent data, restart and native Build/Undo");
    }
}
