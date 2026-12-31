using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task NativePresentationIcons()
    {
        string source=Path.Combine(tools.Root,"presentation-icons"),store=source+"-store",category=Id("Iconcategory"),concept=Id("Iconconcept"),module=Id("Iconmodule"),fn=Id("Iconfn"),provider=Id("Iconbody"),graph=Id("FirstBody"),anchor=Id("Anchorone");
        const string icon="$editor-icon",node="$node-icon:before";
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element Iconcategory category "icon-category.celem";
            element Iconconcept concept "icon-concept.celem";
            element Iconmodule module "icon-module.celem";
            element Iconfn function "icon-fn.celem";
            element Iconbody implementation "icon-body.celem";
            """);
        Write(source,"icon-category.celem",$"category {category} {{ description \"Native category\"; value editorBrowserGroup = \"concept\"; value editorIcon = \"◆\"; }}");
        Write(source,"icon-concept.celem",$"concept {concept} {{ description \"Native concept\"; }}");
        Write(source,"icon-fn.celem",$"function {fn} (int amount, out int result) -> int {{ }}");
        Write(source,"icon-body.celem",$"implementation {provider} for {fn} (int amount, out int result) -> int {{ body common \"icon-body.csbody\"; }}");
        Write(source,"icon-body.csbody","result=amount; return amount+1;");
        Write(source,"icon-module.celem",$"module {module} {{ require {fn} (int, out int) -> int; default {fn} with {provider}; }}");
        string Pin(string position)=>"$module-pin-icon:editorModulePinIcon_f"+Convert.ToHexString(Encoding.UTF8.GetBytes(fn)).ToLowerInvariant()+"_"+position;
        var before=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string State(string id,string field)=>Page.State(id,field);
        int revision;string chosen="";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var reader=await Login(server,"reader");
            await Monitor(p);await Monitor(q);
            foreach(string id in new[]{category,concept,module,fn,anchor,graph})
            {await p.Open(id);await q.Open(id);}
            await reader.Open(category);await p.Open("Integrated.Lib::External");await reader.Open(module);
            That((await p.Eval(State(category,icon)+".saved.value==='◆'&&"+State("Integrated.Lib::External",icon)+".input.disabled&&"+State(category,icon)+".iconControls.choose!==null"))!.GetValue<bool>(),"Existing declared icon/read-only presentation not projected");
            That((await reader.Eval(State(category,icon)+".input.disabled&&"+State(module,Pin("a0"))+".input.disabled"))!.GetValue<bool>(),"Reader can edit native metadata");
            await p.Fill(State(category,icon)+".input","★");await q.Fill(State(category,icon)+".input","🌿");
            await Rebut(p,q,category,icon,category,icon,store);
            await q.Button(category,icon,"초안 취소");
            await p.Button(category,icon);await q.Confirm(category,icon,"★");
            await q.Wait("catalogEntries.get("+J(category)+").icon==='★'");
            await p.Wait("windows.get("+J(category)+").titleElement.querySelector('[data-declaration-icon]')?.textContent==='★'");
            // Native type and ownership are unchanged, while independent
            // declaration and actual module signature-position drafts merge.
            await p.Fill(State(concept,icon)+".input","🔧");await q.Save(module,Pin("a0"),"📘","📘");await p.Button(concept,icon);await q.Confirm(concept,icon,"🔧");
            await p.Save(module,Pin("a1"),"⚙","⚙");await p.Save(module,Pin("return"),"◆","◆");
            await p.Save(fn,icon,"👑","👑");
            const string nestedIcon="$node-icon:group/inner";
            await p.Save(graph,nestedIcon,"●","●");await q.Confirm(graph,nestedIcon,"●");
            await q.Fill(State(graph,nestedIcon)+".input","◆");
            await p.Fill(State(graph,"group")+".input","false");
            await Rebut(p,q,graph,"group",graph,"group",store,"복합 셀 삭제 저장");
            await q.Button(graph,nestedIcon,"초안 취소");
            await p.Button(graph,"group","복합 셀 삭제 저장");await p.Confirm(graph,"group",false);
            await ProposeRefusal(p,graph,nestedIcon,1,403);
            await p.Fill(State(graph,"group")+".input","true");await p.Button(graph,"group","그룹 Undo 저장");await p.Confirm(graph,"group",true);
            await p.Wait("windows.get("+J(graph)+").card.querySelector('[data-cell-icon=\"group/inner\"]')?.textContent==='●'");
            // A direct owned graph card (not a function call or wrapper)
            // maps to the captured native qualified path and journal target.
            await p.Save(graph,node,"🌿","🌿");await q.Confirm(graph,node,"🌿");
            await p.Wait("windows.get("+J(graph)+").card.querySelector('[data-cell-icon=before]')?.textContent==='🌿'");
            byte[] journal=ReadObservedBytes(Path.Combine(store,"confirmed.journal"));
            await p.Fill(State(anchor,icon)+".input","data:image/svg+xml;base64,PHN2Zz4=");await p.Button(anchor,icon);
            await p.Wait("!"+State(anchor,icon)+".pending&&"+State(anchor,icon)+".dirty");
            That(journal.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(store,"confirmed.journal"))),"Invalid image committed");
            await p.Button(anchor,icon,"초안 취소");
            string jpeg=Path.Combine(tools.Root,"presentation.jpg");
            HostTools.WriteFixture(jpeg,Convert.FromBase64String((await p.Eval("(()=>{const c=document.createElement('canvas');c.width=24;c.height=16;const g=c.getContext('2d');g.fillStyle='#48a2bd';g.fillRect(0,0,24,16);return c.toDataURL('image/jpeg',.9).split(',')[1]})()")).S()));
            await p.ChooseFile(".window[data-id='"+anchor+"'] .field[data-field='$editor-icon'] input[data-icon-file]",jpeg);
            await p.Wait(State(anchor,icon)+".input.value.startsWith('data:image/webp;base64,')");
            chosen=(await p.Eval(State(anchor,icon)+".input.value")).S();
            await p.Button(anchor,icon);await p.Wait("!"+State(anchor,icon)+".pending");
            That((await p.Eval("JSON.stringify("+State(anchor,icon)+".saved.value)===JSON.stringify("+J(chosen)+")"))!.GetValue<bool>(),
                "Raster Save refused: "+(await p.Eval(State(anchor,icon)+".state.textContent")).S());
            await q.Confirm(anchor,icon,chosen);
            await p.Wait("windows.get("+J(anchor)+").titleElement.querySelector('[data-declaration-icon] img')?.naturalWidth===128");
            await p.Save(category,icon,"","");
            await q.Confirm(category,icon,"");
            revision=Frames(store).Count;
            That(revision==12,"Presentation fields were not one delta each");
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal)&&!log.Contains(source+"/",StringComparison.Ordinal),"Ordinary icon Save accessed original/compiler");
            }
            Same(source,before);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(anchor);await p.Open(module);await p.Open(graph);await p.Open(category);
            await p.Confirm(anchor,icon,chosen);await p.Confirm(module,Pin("a1"),"⚙");await p.Confirm(graph,node,"🌿");await p.Confirm(category,icon,"");
        }
        var build=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            string output=build["output"].S();
            That(File.ReadAllText(Path.Combine(output,"icon-category.celem")).Contains("Native category")&&!File.ReadAllText(Path.Combine(output,"icon-category.celem")).Contains("editorIcon"),"Cleared icon lost original description or persisted incorrectly");
            That(File.ReadAllText(Path.Combine(output,"icon-module.celem")).Contains("editorModulePinIcon_f")&&File.ReadAllText(Path.Combine(output,"icon-module.celem")).Contains("require "+fn),"Module pin metadata/contract missing");
            var nodes=JsonNode.Parse(File.ReadAllText(Path.Combine(output,"alpha","graph.json")))!.AsObject()["nodes"]!.AsArray();
            That(nodes.Single(n=>n!["id"]!.S()=="before")!["icon"]!.S()=="🌿"&&nodes.Single(n=>n!["id"]!.S()=="group")!["graph"]!["nodes"]!.AsArray().Single(n=>n!["id"]!.S()=="inner")!["icon"]!.S()=="●","Native graph action icon not materialized after grouped Undo");
        }
        finally{DeleteBuild(build,tools.BuildTemp);}
        Same(source+"-offline",before);
        pass("native captured declaration glyph and real local raster icons, direct module input/out/return metadata and owned Blueprint action icon and grouped removal/Undo, target-only independent edits/rebuttal, invalid and read-only refusal, offline restart and actual Build/Run");
    }
}
