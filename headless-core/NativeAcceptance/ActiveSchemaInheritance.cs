using static Check;

sealed partial class Scenarios
{
    public async Task ActiveSchemaInheritance()
    {
        string source=Path.Combine(tools.Root,"active-schema-parent"),store=source+"-store",schema=Id("ActiveSchema"),parent=Id("ExactParent"),bad=Id("ExpandingParent"),first=Id("Activeone"),second=Id("Activetwo"),child=Id("Activechild");
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element ActiveSchema schema "active-schema.celem";
            element ExactParent schema "exact-parent.celem";
            element ExpandingParent schema "expanding-parent.celem";
            element Activeone object "active-one.celem";
            element Activetwo object "active-two.celem";
            element Activechild object "active-child.celem";
            always Integrated.App::Activeone;
            always Integrated.App::Activetwo;
            always Integrated.App::Activechild;
            """);
        Write(source,"active-schema.celem",$"schema {schema} {{ field Score single general int; field Wide single general long; }}");
        Write(source,"exact-parent.celem",$"schema {parent} {{ field Score single general int; }}");
        Write(source,"expanding-parent.celem",$"schema {bad} {{ field Extra single general bool; }}");
        Write(source,"active-one.celem",$"object {first} {{ use schema {schema}; data Score = 5; data Wide = 9007199254740993; }}");
        Write(source,"active-two.celem",$"object {second} {{ use schema {schema}; data Score = 7; data Wide = 10; }}");
        Write(source,"active-child.celem",$"object {child} extends {first} {{ data Score = 6; }}");
        const string field="$schema-extends";
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{schema,parent,bad,first,second,child})await page.Open(id);
            await Monitor(p);await Monitor(q);
            await p.Confirm(schema,field,"");
            await p.Input(schema,field,bad);var before=Snapshot(store);await p.Button(schema,field);await p.Wait(Page.State(schema,field)+".state.textContent.includes('schema_inheritance_invalid')");Same(store,before);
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
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==2,"Expected active parent and independent data commit");
        Directory.Move(source,source+"-offline");
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            var output=receipt["output"].S();
            That(File.ReadAllText(Path.Combine(output,"active-schema.celem")).Contains("extends "+parent,StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"active-one.celem"))==File.ReadAllText(Path.Combine(source+"-offline","active-one.celem"))&&
                Element(receipt,second)["typedData"]!["Score"]!["scalar"].I()==8&&
                Element(receipt,child)["typedData"]!["Wide"]!["scalar"]!.GetValue<long>()==9007199254740993L,
                "Active schema exact contract, values or inherited consumer differed");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r})foreach(var id in new[]{schema,second,child})await page.Open(id);
            await p.Confirm(schema,field,parent);await p.Button(schema,field,"상속 Undo 저장");await r.Confirm(schema,field,"");await r.Confirm(second,"Score",8);
        }
        var restored=await Build(store,revision+1,digest,"portable");
        try
        {
            That(File.ReadAllText(Path.Combine(restored["output"].S(),"active-schema.celem"))==File.ReadAllText(Path.Combine(source+"-offline","active-schema.celem")),"Active schema Undo changed native bytes");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("active local schema exact field/origin-preserving parent change with existing direct and inherited consumers, expansion and unsafe derived refusal, independent data, restart and native Build/Undo");
    }
}
