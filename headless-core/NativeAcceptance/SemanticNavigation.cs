using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static object Ref(string id)=>new Dictionary<string,string>{{"$ref",id}};
    static string Nav(string id,string relation,string target)=>"document.querySelector("+J(".window[data-id=\""+id+"\"] [data-relation=\""+relation+"\"][data-nav-id=\""+target+"\"]")+")";
    public async Task SemanticNavigation()
    {
        string source=Path.Combine(tools.Root,"semantic-navigation"),store=source+"-store";await tools.Emit(source);
        string root=Id("RootCategory"),nested=Id("NestedCategory"),parent=Id("ParentConcept"),member=Id("MemberConcept"),
            one=Id("Anchorone"),two=Id("Anchortwo"),baseId=Id("Base"),child=Id("Child"),derived=Id("DerivedTarget"),foreign="Integrated.Lib::External",mirror=Id("ForeignMirror"),wrong=Id("Other"),inherited=Id("RefChild");
        Append(source,"project.cproj","""
            element RootCategory category "root-category.celem";
            element NestedCategory category "nested-category.celem";
            element ParentConcept concept "parent-concept.celem";
            element MemberConcept concept "member-concept.celem";
            element DerivedSchema schema "derived-schema.celem";
            element DerivedTarget object "derived-target.celem";
            element ForeignMirror object "foreign-mirror.celem";
            element RefParent object "ref-parent.celem";
            element RefChild object "ref-child.celem";
            always Integrated.App::RootCategory; always Integrated.App::DerivedTarget; always Integrated.App::ForeignMirror;
            always Integrated.App::RefParent; always Integrated.App::RefChild;
            """);
        Write(source,"root-category.celem",$"category {root} {{ description \"Root category\"; value editorBrowserGroup = \"concept\"; contain concept {member}; }}");
        Write(source,"nested-category.celem",$"category {nested} {{ value editorBrowserGroup = \"concept\"; value editorFolder = {J(root)}; contain object {derived}; contain object {wrong}; }}");
        Write(source,"parent-concept.celem",$"concept {parent} {{ description \"Parent concept\"; }}");
        Write(source,"member-concept.celem",$"concept {member} extends {parent} {{ value editorFolder = {J(nested)}; use object {one}; }}");
        Write(source,"derived-schema.celem",$"schema {Id("DerivedSchema")} extends {Id("BaseSchema")} {{ field Label single general string; }}");
        Write(source,"derived-target.celem",$"object {derived} {{ use schema {Id("DerivedSchema")}; data Count = 9; data Label = \"derived\"; }}");
        Write(source,"foreign-mirror.celem",$"object {mirror} {{ use schema Integrated.Lib::ExternalSchema; data Count = 21; }}");
        Append(source,"pair-schema.celem",$"field Link single reference {Id("BaseSchema")}; field ForeignLink single reference Integrated.Lib::ExternalSchema;");
        Append(source,"anchorone.celem",$"data Link = {baseId}; data ForeignLink = {foreign};");
        Append(source,"anchortwo.celem",$"data Link = {child}; data ForeignLink = {mirror};");
        Write(source,"ref-parent.celem",$"object {Id("RefParent")} {{ use schema {Id("PairSchema")}; data Count = 5; data Link = {baseId}; data ForeignLink = {foreign}; }}");
        Write(source,"ref-child.celem",$"object {inherited} extends {Id("RefParent")} {{ data Count = 6; }}");
        Write(source,"start.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var e in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if(e.GetProperty("id").GetString()=="Integrated.App::Anchorone")
                    Console.WriteLine("link="+e.GetProperty("typedData").GetProperty("Link").GetProperty("reference").GetString());
            Console.WriteLine("external="+calls.Externalfn.Invoke()); return 0;
            """);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Node(string id)=>"document.querySelector("+J("[data-map-node='"+id+"']")+")";
        string Edge(string from,string to,string kind)=>"mapState.snapshot.edges.some(e=>e.source==="+J(from)+"&&e.target==="+J(to)+"&&e.relation==="+J(kind)+")";
        string Reverse(string id,string kind)=>"document.querySelector("+J("[data-map-direction='incoming'][data-map-link='"+id+"'][data-map-role='"+kind+"']")+")";
        async Task Map(Page page)
        {
            await page.Click(E("map-open"));await page.Wait("mapState.snapshot!==null&&!mapState.loading");
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            // No folders inferred from containment; both relations are exposed
            // distinctly, and link buttons open the native declaration IDs.
            await p.Fill("document.querySelector('#catalog-kind')","category");
            await p.Fill("document.querySelector('#catalog-search')","root");
            That((await p.Eval("[...document.querySelectorAll('#browse-list [data-browse-id]')].map(o=>o.dataset.browseId)"))!.AsArray().Select(x=>x.S()).SequenceEqual([root]),"Category filter");
            await p.Click("document.querySelector('#browse-list [data-browse-id]')");await p.Wait("windows.has("+J(root)+")");
            await p.Click(Nav(root,"contain",member));await p.Wait("windows.has("+J(member)+")");
            await p.Click(Nav(root,"classified-member",nested));await p.Wait("windows.has("+J(nested)+")");
            await p.Click(Nav(member,"extends",parent));await p.Wait("windows.has("+J(parent)+")");
            await p.Click(Nav(member,"use",one));await p.Wait("windows.has("+J(one)+")");
            That((await p.Eval(Nav(member,"editor-folder",nested)+"!==null&&"+Nav(member,"contained-by",root)+"!==null&&"+Nav(member,"editor-folder",root)+"===null"))!.GetValue<bool>(),"Classification was conflated with containment");
            That((await p.Eval(Page.State(member,"$definition")+".input.disabled"))!.GetValue<bool>(),"Concept unexpectedly editable");
            await p.Fill("document.querySelector('#catalog-kind')","");await p.Fill("document.querySelector('#catalog-search')","");
            foreach(var page in new[]{q,r})await page.Open(one);
            await p.Open(two);await q.Open(two);await r.Open(two);await p.Open(inherited);
            await limited.Open(two);
            That((await limited.Eval("!"+Page.State(two,"Link")+"&&!"+Page.State(two,"ForeignLink")))!.GetValue<bool>(),"Restricted observer saw reference data or choices");
            That(await Api(limited,"/api/read",new{id=root})==403,"Restricted observer opened category");
            That((await p.Eval(Page.State(inherited,"Link")+".input.disabled"))!.GetValue<bool>(),"Inherited reference writable");
            That((await r.Eval(Page.State(one,"Link")+".input.disabled"))!.GetValue<bool>(),"Reader reference writable");
            var choices=(await p.Eval("[..."+Page.State(one,"Link")+".input.options].map(o=>o.value)"))!.AsArray().Select(x=>x.S()).ToHashSet();
            That(choices.SetEquals([baseId,child,derived]),"Native derived-schema reference choices");
            var foreignChoices=(await p.Eval("[..."+Page.State(one,"ForeignLink")+".input.options].map(o=>o.value)"))!.AsArray().Select(x=>x.S()).ToHashSet();
            That(foreignChoices.SetEquals([foreign,mirror]),"Registered dependency reference choices");
            const string route="/api/reference-choices";
            string schema=Id("BaseSchema");
            That(await Api(limited,route,new{schema,within=root,query="Derived"})==403&&
                await Api(r,route,new{schema,candidate=derived})==403,"Restricted reference discovery");
            That(await Api(p,route,new{schema,within=root,candidate=wrong})==409&&
                await Api(p,route,new{schema,within=root,candidate=baseId})==409&&
                await Api(p,route,new{schema,within=baseId,candidate=child})==200,"Scope must not grant type or siblings");
            await p.Open(one);
            const string dialog="document.querySelector('[data-member-picker]')";
            string list=dialog+".querySelector('select[size]')",scope=dialog+".querySelector('select:not([size])')";
            await p.PointerClick(Page.State(one,"Link")+".referencePicker");
            await p.Wait(list+"?.options.length===3");
            await p.Fill(scope,baseId);
            await p.Wait(list+".options.length===2&&[..."+list+".options].some(o=>o.value==="+J(child)+")");
            await p.Fill(scope,root);
            await p.Wait(list+".options.length===1&&"+list+".options[0].value==="+J(derived));
            await p.Fill(dialog+".querySelector('input')","Derived");
            await p.Wait("!"+list+".disabled&&"+list+".options.length===1");
            await p.Capture(Path.Combine(tools.Evidence,"reference-ancestry.png"));
            await p.Fill(list,derived);
            await p.PointerClick(dialog+".querySelector('[data-member-connect]')");
            await p.Wait(Page.State(one,"Link")+".dirty&&"+Page.State(one,"Link")+".input.value==="+J(derived));
            await p.Button(one,"Link","초안 취소");
            Console.WriteLine("REFERENCE inherited object, category containment, derived type, rejected wrong schema, limited and read-only scopes");
            await Monitor(p);await Monitor(q);
            var before=Snapshot(store);
            await Map(p);
            That((await p.Eval(Edge(member,nested,"editor-folder")+"&&"+Edge(member,parent,"extends")+"&&"+Edge(root,member,"contain")+"&&"+Edge(one,baseId,"data")+"&&!"+Edge(member,root,"editor-folder")))!.GetValue<bool>(),"Map conflated declared relation kinds or omitted current reference");
            That((await limited.Eval(E("map-open")+".hidden"))!.GetValue<bool>()&&await Api(limited,"/api/relations-map",null)==403,"Scoped observer was offered full map");
            await p.Click(Node(member));await p.Wait("document.querySelector('[data-map-relevant=objects]')?.querySelector("+J("[data-map-relevant-id='"+one+"']")+")!==null");
            await p.Click(Node(parent));await p.Wait("document.querySelector('[data-map-relevant=variation]')?.querySelector("+J("[data-map-relevant-id='"+member+"']")+")!==null");
            await p.Click(Node(nested));await p.Wait("document.querySelector('[data-map-relevant=classification]')?.querySelector("+J("[data-map-relevant-id='"+member+"']")+")!==null");
            That((await p.Eval("!document.querySelector('[data-map-relevant=variation]')?.querySelector("+J("[data-map-relevant-id='"+member+"']")+")"))!.GetValue<bool>(),"Classification appeared as a Variation");
            await p.Click(Node(baseId));await p.Click(E("map-focus"));await p.Click(E("map-fit"));
            await p.Wait(Reverse(one,"data")+"!==null&&"+Node(one)+"!==null");
            // Native browser pointer drag and wheel camera. Edges follow the
            // moved node without changing the selected declaration or source.
            var initialPoint=(await p.Eval("JSON.stringify(mapState.positions.get("+J(baseId)+"))")).S();
            await p.PointerDrag(Node(baseId),22,16);
            await p.Wait("JSON.stringify(mapState.positions.get("+J(baseId)+"))!=="+J(initialPoint));
            var movedPoint=(await p.Eval("JSON.stringify(mapState.positions.get("+J(baseId)+"))")).S();
            That((await p.Eval("[...mapState.lines].every(item=>item.path.getAttribute('d')===mapEdgePath(item.edge))"))!.GetValue<bool>(),"Dragged node's lines did not follow");
            var beforePan=(await p.Eval("JSON.stringify(mapState.camera)")).S();
            await p.PointerDragBackground(E("map-viewport"),18,12);
            await p.Wait("JSON.stringify(mapState.camera)!=="+J(beforePan));
            var beforeZoom=(await p.Eval("mapState.camera.scale")).D();
            // Zoom out around the visible node; then Fit gets exact visible
            // endpoints for the native hover/Shift test.
            await p.Wheel(Node(baseId),160);
            await p.Wait("mapState.camera.scale<"+J(beforeZoom)+"||mapState.camera.scale===.15");
            await p.Click(E("map-fit"));await p.Hover(Node(baseId));
            await p.Wait("document.querySelector('[data-map-hover-direction=outgoing]')!==null");
            await p.Shift(true);
            await p.Wait("document.querySelector('[data-map-hover-direction=incoming]')?.textContent.includes('역참조')&&document.querySelector("+J("[data-map-relation='data'][data-map-source='"+one+"'][data-map-target='"+baseId+"'][data-map-hover='incoming']")+")!==null");
            await p.Shift(false);await p.Hover(E("map-fit"));
            await p.Wait("!document.querySelector('.map-reference-tip')");
            var storedPosition=(await p.Eval("JSON.stringify(mapState.positions.get("+J(baseId)+"))")).S();
            That(storedPosition==movedPoint,"Local map point changed while filtering/zooming");
            await p.Click(Reverse(one,"data"));await p.Wait("windows.has("+J(one)+")&&mapState.selected==="+J(one));
            // Local map operations do not post any panel state or draft.
            await p.Click(E("map-close"));await p.Click(E("map-open"));
            That((await p.Eval("JSON.stringify(mapState.positions.get("+J(baseId)+"))==="+J(movedPoint)+"&&recorded.length===0"))!.GetValue<bool>(),"Map navigation sent a write or reset private position");
            await p.Input(one,"Link",derived);await p.Input(one,"Link",baseId);
            That((await p.Eval("recorded.length===0&&!"+Page.State(one,"Link")+".dirty"))!.GetValue<bool>(),"Reference net revert emitted data");Same(store,before);
            await p.Input(one,"Link",derived);await q.Input(one,"Link",child);
            await Rebut(p,q,one,"Link",one,"Link",store);await Consent(p,q,one,"Link",one,"Link");
            await r.Confirm(one,"Link",Ref(derived));await p.Confirm(one,"Link",Ref(derived));
            await p.Wait("mapState.stale&&"+E("map-status")+".textContent.includes('변경됨')");
            await p.Click(E("map-refresh"));await p.Wait("!mapState.loading&&"+Edge(one,derived,"data")+"&&!"+Edge(one,baseId,"data"));
            await p.Click(Page.Field(one,"Link")+".querySelector('[data-part=\"reference-open\"]')");await p.Wait("windows.has("+J(derived)+")");
            That((await q.Eval(Page.State(one,"Link")+".input.value")).S()==child,"Reference draft lost after consent");
            await q.Button(one,"Link");await q.Wait(Page.State(one,"Link")+".state.textContent.includes('stale_revision')");await q.Button(one,"Link","초안 취소");
            await p.Input(one,"Link",child);
            await RejectSubmit(p,one,"Link",Ref(wrong),store,"Invalid field value");
            await RejectSubmit(p,one,"Link",Ref(Id("Missing")),store,"Invalid field value");
            await RejectSubmit(p,one,"Link",new{value=derived},store,"Invalid field value");
            await p.Button(one,"Link","초안 취소");
            await p.Input(one,"ForeignLink",mirror);await q.Input(one,"Count","31");
            await p.Button(one,"ForeignLink");await q.Button(one,"Count");
            await r.Confirm(one,"ForeignLink",Ref(mirror));await r.Confirm(one,"Count",31);
            await q.Save(two,"ForeignLink",foreign,Ref(foreign));await r.Confirm(two,"ForeignLink",Ref(foreign));
            await ProposeRefusal(r,one,"Link",2,403);
            await ProposeRefusal(p,inherited,"Link",1,403);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            var layout=(await p.Eval("sessionStorage.getItem(layoutKey+':concept-map-v1')")).S();
            await p.Click(E("disconnect"));await p.Wait(E("workspace")+".hidden");
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));await Map(p);
            That((await p.Eval("JSON.stringify(mapState.positions.get("+J(baseId)+"))==="+J(movedPoint)+"&&JSON.stringify(mapState.camera)===JSON.stringify(JSON.parse("+J(layout)+").current)&&JSON.stringify(mapState.baseCamera)===JSON.stringify(JSON.parse("+J(layout)+").camera)"))!.GetValue<bool>(),"Local map layout not restored after same-tab reopen");
        }
        int revision=Frames(store).Count;That(revision==4,"Only valid reference/independent scalar changes should commit");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");await p.Open(one);await p.Open(two);await p.Open(root);
            await p.Confirm(one,"Link",Ref(derived));await p.Confirm(one,"ForeignLink",Ref(mirror));await p.Confirm(one,"Count",31);await p.Confirm(two,"ForeignLink",Ref(foreign));
            await Map(p);
            That((await p.Eval(Edge(one,derived,"data")+"&&"+Edge(member,nested,"editor-folder")+"&&"+Edge(member,parent,"extends")))!.GetValue<bool>(),"Confirmed map not restored after restart");
            That((await p.Eval(Nav(root,"contain",member)+"!==null&&"+Nav(root,"classified-member",nested)+"!==null"))!.GetValue<bool>(),"Navigation not replayed from approved declarations");
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["output"].S();
            string saved=File.ReadAllText(Path.Combine(output,"anchorone.celem"));
            That(saved.Contains("data Link = "+derived+";",StringComparison.Ordinal)&&saved.Contains("data ForeignLink = "+mirror+";",StringComparison.Ordinal)&&saved.Contains("data Count = 31;",StringComparison.Ordinal),"Explicit native build did not reconstruct references");
            Same(source+"-offline",original);
            That(Element(receipt,one)["typedData"]!["Link"]!["reference"].S()==derived&&
                Element(receipt,one)["typedData"]!["ForeignLink"]!["reference"].S()==mirror,"Linked catalog lost native references");
            That(receipt["stdout"].S().Contains("external=30",StringComparison.Ordinal)&&
                receipt["stdout"].S().Contains("link="+derived,StringComparison.Ordinal),"Actual approved build/run did not consume the reference");
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("semantic category/classification/containment and concept inheritance navigation, confirmed graphical relationship map, pointer pan/zoom/drag, independent classification/Variation lists and Shift reverse references, local layout recovery, stable typed reference selection, conflict/stale/authority refusal, exact revision replay and actual Build/Run");
    }
}
