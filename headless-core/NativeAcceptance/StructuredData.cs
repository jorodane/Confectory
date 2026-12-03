using static Check;

sealed partial class Scenarios
{
    static string DataTarget(string field)=>"$data:"+field;
    static object Datum(bool local,string? text)=>new {local,text};
    static async Task DataDraft(Page page,string owner,string field,bool local,string? text)
    {
        var target=DataTarget(field);
        await page.Fill(Page.Field(owner,target)+".querySelector('[data-part=\"typed-mode\"]')",local?"local":"inherit");
        if(local)await page.Input(owner,target,text??"");
    }
    static async Task DataSave(Page page,string owner,string field,bool local,string? text)
    {
        await DataDraft(page,owner,field,local,text);
        var target=DataTarget(field);await page.Button(owner,target);await page.Confirm(owner,target,Datum(local,text));
        await page.Wait("!"+Page.State(owner,target)+".dirty&&!"+Page.State(owner,target)+".pending");
    }
    static string Visual(string id,string field,string part,params string[] path)=>
        Page.Field(id,DataTarget(field))+".querySelectorAll('[data-typed-"+part+"]')";
    static string VisualControl(string id,string field,string part,params string[] path)=>
        "[..."+Visual(id,field,part,path)+"].find(e=>e.getAttribute('data-typed-"+part+"')==="+J(J(path))+")";
    public async Task StructuredData()
    {
        string source=Path.Combine(tools.Root,"structured-data"),store=source+"-store";
        await tools.Emit(source);
        string other=Id("Other"),child=Id("Child"),parent=Id("Base"),inherited=Id("Inheritedonly"),target=Id("Child");
        Append(source,"project.cproj","""
            element PointSchema schema "point-schema.celem";
            element ConfigSchema schema "config-schema.celem";
            element Inheritedonly object "inherited-only.celem";
            always Integrated.App::Inheritedonly;
            """);
        Write(source,"point-schema.celem",$$"""
            schema {{Id("PointSchema")}} {
                field X single general double;
                field Tag single general string;
                value editorInformationDefaults = "typed-json-v1";
                // preserve the marker and unrelated metadata
                value editorFieldDefault_Tag = "\"old-default\"";
            }
            """);
        Write(source,"config-schema.celem",$"schema {Id("ConfigSchema")} {{ field Level single general int; field Nested single compound {Id("PointSchema")}; field Link single reference {Id("BaseSchema")}; field Flags multiple general bool; }}");
        Append(source,"other-schema.celem",$"field Numbers multiple general long; field Points multiple compound {Id("PointSchema")}; field Config single compound {Id("ConfigSchema")}; field Links multiple reference {Id("BaseSchema")}; field Unset single general string;");
        Append(source,"other.celem",$$"""
            // preserve unrelated declaration trivia
            data Numbers = [9007199254740993, -4];
            data Points = [{ X = 1.25; Tag = "initial"; }];
            data Config = { Level = 1; Nested = { X = 2.5; Tag = "nested"; }; Link = {{parent}}; Flags = [true]; };
            data Links = [{{parent}}, {{target}}];
            """);
        Write(source,"inherited-only.celem",$"object {inherited} extends {parent} {{ // no direct data\n }}");
        Write(source,"start.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var e in catalog.RootElement.GetProperty("elements").EnumerateArray())
            {
                var id=e.GetProperty("id").GetString();
                if(id=="Integrated.App::Other")
                {
                    var d=e.GetProperty("typedData");
                    Console.WriteLine("long="+d.GetProperty("Numbers").GetProperty("items")[0].GetProperty("scalar").GetInt64());
                    Console.WriteLine("nested="+d.GetProperty("Config").GetProperty("members").GetProperty("Nested").GetProperty("members").GetProperty("Tag").GetProperty("scalar").GetString());
                    Console.WriteLine("link="+d.GetProperty("Links").GetProperty("items")[0].GetProperty("reference").GetString());
                    Console.WriteLine("unset="+d.TryGetProperty("Unset",out _));
                }
                if(id=="Integrated.App::Child"||id=="Integrated.App::Inheritedonly")
                {
                    var v=e.GetProperty("typedData").GetProperty("Count");
                    Console.WriteLine(id+"="+v.GetProperty("scalar").GetInt32()+":"+v.GetProperty("origin").GetString());
                }
            }
            return 0;
            """);
        const string numbers="[9223372036854775807,0]",points="[{\"X\":1.25,\"Tag\":\"edited\"},{\"X\":-3.0,\"Tag\":\"second\"}]";
        string config="{\"Level\":2,\"Nested\":{\"X\":3.5,\"Tag\":\"changed\"},\"Link\":{\"$ref\":"+J(target)+"},\"Flags\":[false,true]}";
        string links="[{\"$ref\":"+J(target)+"}]";
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{other,child,inherited,Id("OtherSchema"),Id("PointSchema")})await page.Open(id);
            await Monitor(p);await Monitor(q);
            await p.Confirm(other,DataTarget("Numbers"),Datum(true,"[9007199254740993,-4]"));
            await p.Confirm(child,DataTarget("Count"),Datum(true,"6"));
            await p.Confirm(inherited,DataTarget("Count"),Datum(false,"5"));
            await p.Confirm(other,DataTarget("Unset"),Datum(false,null));
            That((await p.Eval(Page.State(inherited,"Count")+".input.disabled&&"+Page.State(inherited,DataTarget("Count"))+".input.disabled"))!.GetValue<bool>(),"Inherited effective view or explicit override mode not protected");
            // Visual scalar edit retains the original exact 64-bit token.
            await p.Fill(VisualControl(other,"Numbers","path","1"),"0");
            await p.Fill(VisualControl(other,"Numbers","path","1"),"-4");
            That((await p.Eval("!"+Page.State(other,DataTarget("Numbers"))+".dirty"))!.GetValue<bool>(),"Visual net revert became dirty");
            await p.Fill(VisualControl(other,"Numbers","path","0"),"9223372036854775807");
            await p.Fill(VisualControl(other,"Numbers","path","1"),"0");
            await q.Fill(VisualControl(other,"Numbers","path","1"),"3");
            await Rebut(p,q,other,DataTarget("Numbers"),other,DataTarget("Numbers"),store);
            await Consent(p,q,other,DataTarget("Numbers"),other,DataTarget("Numbers"));
            await r.Confirm(other,DataTarget("Numbers"),Datum(true,numbers));
            That((await q.Eval(Page.State(other,DataTarget("Numbers"))+".input.value")).S()=="[9007199254740993,3]","Array peer draft lost");
            await q.Button(other,DataTarget("Numbers"));await q.Wait(Page.State(other,DataTarget("Numbers"))+".state.textContent.includes('stale_revision')");
            await q.Button(other,DataTarget("Numbers"),"초안 취소");
            await DataDraft(p,other,"Numbers",true,"[1]");await RejectSubmit(p,other,DataTarget("Numbers"),Datum(true,"[9223372036854775808]"),store,"Invalid field value");
            await RejectSubmit(p,other,DataTarget("Numbers"),Datum(true,"[null]"),store,"Invalid field value");await p.Button(other,DataTarget("Numbers"),"초안 취소");
            // Actual array and compound controls maintain a local draft;
            // these independent top-level fields merge, but changing two
            // positions in the same array remains an atomic conflict.
            await p.Fill(VisualControl(other,"Points","path","0","Tag"),"edited");
            await p.Click(VisualControl(other,"Points","add"));
            await p.Click(VisualControl(other,"Points","add","1","X"));
            await p.Fill(VisualControl(other,"Points","path","1","X"),"-3.0");
            await p.Click(VisualControl(other,"Points","add","1","Tag"));
            await p.Fill(VisualControl(other,"Points","path","1","Tag"),"second");
            await q.Fill(VisualControl(other,"Config","path","Level"),"2");
            await q.Fill(VisualControl(other,"Config","path","Nested","X"),"3.5");
            await q.Fill(VisualControl(other,"Config","path","Nested","Tag"),"changed");
            await q.Fill(VisualControl(other,"Config","path","Link"),target);
            await q.Fill(VisualControl(other,"Config","path","Flags","0"),"false");
            await q.Click(VisualControl(other,"Config","add","Flags"));
            await q.Fill(VisualControl(other,"Config","path","Flags","1"),"true");
            // Compare transport text before Save. No Number round-trip.
            That((await p.Eval(Page.State(other,DataTarget("Points"))+".input.value")).S()==points,"Visual array draft differs");
            That((await q.Eval(Page.State(other,DataTarget("Config"))+".input.value")).S()==config,"Visual compound draft differs");
            await RejectSubmit(q,other,DataTarget("Config"),Datum(true,"{\"Level\":2,\"Level\":3}"),store,"Invalid field value");
            await RejectSubmit(q,other,DataTarget("Config"),Datum(true,"{\"Unknown\":true}"),store,"Invalid field value");
            await p.Button(other,DataTarget("Points"));await q.Button(other,DataTarget("Config"));
            await r.Confirm(other,DataTarget("Points"),Datum(true,points));await r.Confirm(other,DataTarget("Config"),Datum(true,config));
            await p.Click(VisualControl(other,"Links","remove","0"));
            await RejectSubmit(p,other,DataTarget("Links"),Datum(true,"[{\"$ref\":"+J(other)+"}]"),store,"Invalid field value");
            await p.Button(other,DataTarget("Links"));await r.Confirm(other,DataTarget("Links"),Datum(true,links));
            await DataSave(p,child,"Count",false,"5");await r.Confirm(child,"Count",5);
            await DataSave(p,child,"Count",true,"5");await r.Confirm(child,"Count",5);
            await DataSave(q,inherited,"Count",true,"5");await r.Confirm(inherited,"Count",5);
            await DataSave(p,other,"Unset",true,J(""));await r.Confirm(other,DataTarget("Unset"),Datum(true,J("")));
            await ProposeRefusal(r,other,DataTarget("Numbers"),2,403);
            await ProposeRefusal(p,inherited,"Count",1,403);
            // Schema defaults are independent metadata, not an object-value
            // migration. The existing consumers must stay byte-identical.
            string defaultTarget="$default:Numbers",tagDefault="$default:Tag";
            await p.Confirm(Id("OtherSchema"),defaultTarget,Datum(false,null));
            await p.Confirm(Id("PointSchema"),tagDefault,Datum(true,J("old-default")));
            await p.Fill(Page.Field(Id("OtherSchema"),defaultTarget)+".querySelector('[data-part=\"typed-mode\"]')","local");
            await p.Input(Id("OtherSchema"),defaultTarget,"[9223372036854775807]");
            await q.Input(Id("PointSchema"),tagDefault,J("new-default"));
            await p.Button(Id("OtherSchema"),defaultTarget);await q.Button(Id("PointSchema"),tagDefault);
            await r.Confirm(Id("OtherSchema"),defaultTarget,Datum(true,"[9223372036854775807]"));
            await r.Confirm(Id("PointSchema"),tagDefault,Datum(true,J("new-default")));
            await r.Confirm(other,DataTarget("Numbers"),Datum(true,numbers));
            await ProposeRefusal(r,Id("OtherSchema"),defaultTarget,2,403);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==10,"Expected ten typed-value/override/default commits");
        Directory.Move(source,source+"-offline");
        var first=await Build(store,revision,digest,"portable");
        try
        {
            string output=first["output"].S(),text=File.ReadAllText(Path.Combine(output,"other.celem")),stdout=first["stdout"].S();
            That(text.Contains("data Numbers = [9223372036854775807, 0];",StringComparison.Ordinal)&&text.Contains("// preserve unrelated declaration trivia",StringComparison.Ordinal)&&
                text.Contains("data Unset = \"\";",StringComparison.Ordinal),"Native array/text data not reconstructed");
            That(File.ReadAllText(Path.Combine(output,"child.celem")).Contains("data Count = 5;",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"inherited-only.celem")).Contains("data Count = 5;",StringComparison.Ordinal),"Same effective value override was not explicitly materialized");
            That(stdout.Contains("long=9223372036854775807",StringComparison.Ordinal)&&stdout.Contains("nested=changed",StringComparison.Ordinal)&&
                stdout.Contains("link="+target,StringComparison.Ordinal)&&stdout.Contains("unset=True",StringComparison.Ordinal)&&
                stdout.Contains(child+"=5:"+child,StringComparison.Ordinal),"Actual native linked data differs");
            That(File.ReadAllText(Path.Combine(output,"other-schema.celem")).Contains("editorFieldDefault_Numbers",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"point-schema.celem")).Contains("new-default",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"point-schema.celem")).Contains("// preserve the marker",StringComparison.Ordinal),
                "Native default metadata not reconstructed or trivia lost");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(first,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r})foreach(var id in new[]{other,child,inherited,Id("OtherSchema"),Id("PointSchema")})await page.Open(id);
            await p.Confirm(other,DataTarget("Numbers"),Datum(true,numbers));await p.Confirm(child,DataTarget("Count"),Datum(true,"5"));
            await p.Button(child,DataTarget("Count"),"값 그룹 Undo 저장");await r.Confirm(child,DataTarget("Count"),Datum(false,"5"));await r.Confirm(child,"Count",5);
            await p.Button(other,DataTarget("Numbers"),"값 그룹 Undo 저장");await r.Confirm(other,DataTarget("Numbers"),Datum(true,"[9007199254740993,-4]"));
            await p.Button(other,DataTarget("Unset"),"값 그룹 Undo 저장");await r.Confirm(other,DataTarget("Unset"),Datum(false,null));
            await p.Confirm(other,DataTarget("Config"),Datum(true,config));
            await p.Button(Id("OtherSchema"),"$default:Numbers","값 그룹 Undo 저장");await r.Confirm(Id("OtherSchema"),"$default:Numbers",Datum(false,null));
            await p.Button(Id("PointSchema"),"$default:Tag","값 그룹 Undo 저장");await r.Confirm(Id("PointSchema"),"$default:Tag",Datum(true,J("old-default")));
        }
        That(Frames(store).Count==revision+5,"A whole value/default Undo must be one confirmed delta");
        var restored=await Build(store,revision+5,digest,"portable");
        try
        {
            string output=restored["output"].S(),text=File.ReadAllText(Path.Combine(output,"other.celem")),stdout=restored["stdout"].S();
            That(text.Contains("data Numbers = [9007199254740993, -4];",StringComparison.Ordinal)&&!text.Contains("data Unset",StringComparison.Ordinal),
                "Group Undo did not restore exact native data/absence");
            That(!File.ReadAllText(Path.Combine(output,"child.celem")).Contains("data Count",StringComparison.Ordinal)&&
                stdout.Contains(child+"=5:"+parent,StringComparison.Ordinal)&&stdout.Contains(inherited+"=5:"+inherited,StringComparison.Ordinal)&&
                stdout.Contains("unset=False",StringComparison.Ordinal)&&stdout.Contains("nested=changed",StringComparison.Ordinal),"Override release or unrelated data differs");
            That(!File.ReadAllText(Path.Combine(output,"other-schema.celem")).Contains("editorFieldDefault_Numbers",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"point-schema.celem")).Contains("old-default",StringComparison.Ordinal),"Default Undo differs");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("native visual arrays/compound/reference transport, schema defaults and whole-field Undo, explicit inherited/unset values, exact signed64 and schema validation, conflict/stale/authority, offline Build/Run");
    }
}
