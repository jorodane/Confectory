using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class ProjectConfiguration
{
    // A journal inverse checks the version of every target. After *another*
    // edit of that exact field, the inverse can no longer restore its edge.
    // Do not use time, history pagination or unrelated revisions as evidence.
    internal sealed record Usage(RevisionTarget Target,long Revision,string Kind,string? Function,
        long? Replaced=null,bool Superseded=false);
    readonly Dictionary<(string Owner,RevisionTarget Target),Usage> latestUse=new();
    readonly Dictionary<(string Owner,RevisionTarget Target),Usage> priorUse=new();
    internal IEnumerable<Usage> UsageOf(string owner)=>latestUse.Concat(priorUse)
        .Where(x=>x.Key.Owner==owner).Select(x=>x.Value);
    internal bool OptionalRetained(string owner)=>UsageOf(owner).Any(u=>!u.Superseded);

    void ObserveOptional(RevisionCommit commit)
    {
        foreach(string owner in activeOptional)
        foreach(var c in commit.Changes){
            var key=(owner,c.Target);
            bool action=c.Target.FieldId=="Action"&&c.BaseVersion>0&&
                widgetFunctions?.WidgetSchemas.GetValueOrDefault(c.Target.ObjectId)==WidgetLayouts.Button;
            if(action&&priorUse.TryGetValue(key,out var old))priorUse[key]=old with{Superseded=true};
            if(latestUse.TryGetValue(key,out var live)){
                // Keep an opaque/structural reason even when its field changes.
                if(!action||live.Kind is not ("button" or "media"))continue;
                priorUse[key]=live with{Replaced=commit.Revision};
                latestUse.Remove(key);
            }
            bool owned=c.Target.ObjectId.StartsWith(owner+"::",StringComparison.Ordinal);
            bool opaque=c.Target.FieldId.StartsWith("body:",StringComparison.Ordinal)||
                c.Target.FieldId.StartsWith("node:",StringComparison.Ordinal)||c.Target.FieldId.StartsWith("node-helper:",StringComparison.Ordinal);
            if(!owned&&!opaque&&!Mentions(c.Value,owner))continue;
            string? fn=action&&c.Value.ValueKind==JsonValueKind.Object&&c.Value.TryGetProperty("$ref",out var id)&&
                id.ValueKind==JsonValueKind.String&&id.GetString()!.StartsWith(owner+"::",StringComparison.Ordinal)&&
                c.Value.TryGetProperty("packVersion",out _)?id.GetString():null;
            string kind=owned?"object":opaque?"source":fn==null?"reference":
                FunctionCreation.IsManagedCall(c.Value)?"media":"button";
            latestUse[key]=new(c.Target,commit.Revision,kind,fn);
        }
    }
}

internal sealed partial class FunctionCreation
{
    internal IEnumerable<object> CompositionUses(string owner,Func<RevisionTarget,bool> visible)
    {
        foreach(var (caller,steps) in composed){
            if(!CanUseFunction(caller,visible)||Replacement(caller,steps,visible)==null)continue;
            if(steps[0].TryGetProperty("localFunctions",out var defs))
                foreach(var def in defs.EnumerateArray())
                    if(def.TryGetProperty("calls",out var inner))
                        foreach(var row in inner.EnumerateArray())
                            if(StringAt(row,"id") is {} feature&&feature.StartsWith(owner+"::",StringComparison.Ordinal))
                                yield return new{caller,cell=StringAt(def,"id")+"/"+StringAt(row,"cell"),function=feature};
            var cells=LinearCalls(steps)?steps.EnumerateArray().Select(s=>StringAt(s,"cell")!).ToArray()
                :CompositionCells(steps.GetArrayLength());
            int i=0;
            foreach(var step in steps.EnumerateArray()){
                string id=StringAt(step,"id")!;
                if(id.StartsWith(owner+"::",StringComparison.Ordinal))
                    yield return new{caller,cell=cells[i],function=id};
                i++;
            }
        }
    }

    // Match mode and exact type in declaration order. Show pin names on
    // both sides before the client submits the ordinary widget-call delta.
    internal IEnumerable<PackCall> CompatiblePacks(BoundButton button,Func<RevisionTarget,bool> visible)=>
        packCalls.Values.Where(p=>p.Frame==null&&!button.Binding.TryGetProperty("frameContract",out _)&&p.Id!=StringAt(button.Binding,"$ref")&&!referenceCalls.ContainsKey(p.Id)&&
            p.Signature.Matches(button.Signature)&&CanUseFunction(p.Id,visible))
        .OrderBy(p=>p.Id,StringComparer.Ordinal);

    internal static JsonElement Rebind(JsonElement binding,PackCall pack)
    {
        var obj=JsonNode.Parse(binding.GetRawText())!.AsObject();
        obj["$ref"]=pack.Id;
        obj["signature"]=pack.Signature.Format();
        obj["packVersion"]=pack.Version;
        int input=0,output=0;
        foreach(var pin in pack.Signature.Args){
            var row=pin.IsOut?obj["outputs"]![output++]!:obj["arguments"]![input++]!;
            row["name"]=pin.Name;
        }
        return JsonSerializer.SerializeToElement(obj);
    }
}

internal sealed partial class TargetCollaborationProbe
{
    // Project-wide read scope never includes a local draft, a resource
    // identifier, a helper identity, a proposal or a previous argument value.
    internal object PackImpact(string owner,bool home=false)
    {
        lock(gate){
            var role=McpRole();
            if(projectConfig==null||functions==null||HomeSettings(null) is not {} settings||
                !settings.Packs.Any(p=>p.Namespace==owner&&p.Registered))
                throw new LocalMcpBridge.McpRefusal("operation_refused");
            bool Visible(RevisionTarget t)=>McpTargetVisible(role,t);
            var parents=settings.Packs.Where(p=>p.Required&&p.Dependencies.Any(d=>d.Namespace==owner))
                .Select(p=>p.Namespace).Order(StringComparer.Ordinal).ToArray();
            var selected=settings.Packs.Single(p=>p.Namespace==owner);
            var uses=new List<object>();
            var author=new Session("",role);
            var seen=new HashSet<RevisionTarget>();
            var canUndo=new Dictionary<long,bool>();
            bool restricted=false;
            var calls=functions.VisibleBindings(journal,Visible,discover:true)
                .Where(b=>b.External&&b.Binding.GetProperty("$ref").GetString()!.StartsWith(owner+"::",StringComparison.Ordinal))
                .ToArray();
            var direct=calls.ToDictionary(b=>b.Id,StringComparer.Ordinal);
            // Only resolve live, readable contracts. Do not use a current
            // control to guess the pins of a historical binding.
            static object Edges(FunctionCreation.BoundButton b)
            {
                var value=b.Binding;
                var links=new List<object>();
                foreach(var a in value.GetProperty("arguments").EnumerateArray()){
                    if(a.TryGetProperty("source",out var source))
                        links.Add(new{pin=a.GetProperty("name"),kind="read",id=source});
                }
                if(value.TryGetProperty("outputs",out var outputs))
                    foreach(var a in outputs.EnumerateArray())
                        links.Add(new{pin=a.GetProperty("name"),kind="write",id=a.GetProperty("state")});
                foreach(string key in new[]{"result","enabledWhen","nextWhen","next","nextElse"})
                    if(value.TryGetProperty(key,out var dest)&&dest.GetString()!="$result")
                        links.Add(new{pin=key,kind=key switch{"result"=>"write","next" or "nextElse"=>"screen",_=>"read"},id=dest});
                return new{b.Screen,links,resources=FunctionCreation.ReferencesOf(value).Select(r=>new{r.Id,r.Format}).ToArray()};
            }
            foreach(var u in projectConfig.UsageOf(owner).OrderByDescending(x=>x.Revision)){
                var t=u.Target;
                if(u.Replaced==null)seen.Add(t);
                if(!journal.Contains(t)||!McpTargetVisible(role,t,home)||!home&&u.Kind=="media"){
                    restricted=true;continue;
                }
                bool button=u.Kind is "button" or "media";
                direct.TryGetValue(t.ObjectId,out var bound);
                if(button&&u.Replaced==null&&(bound==null||!home&&FunctionCreation.IsManagedCall(bound.Binding))){
                    restricted=true;continue;
                }
                string reason=u.Superseded?"superseded":!button?"conservative":"current";
                if(!u.Superseded&&u.Replaced is long r){
                    if(!canUndo.ContainsKey(r))canUndo[r]=UndoPlan(author,r)!=null;
                    reason=canUndo[r]?"undo":"retained";
                }
                var text=new RevisionTarget(t.ObjectId,"Text");
                uses.Add(new{kind=u.Kind,reason,id=t.ObjectId,field=t.FieldId,u.Function,u.Revision,
                    edges=reason=="current"?Edges(bound!):null,replacedAt=u.Replaced,label=button&&Visible(text)?journal.Get(text).Value.GetString():null});
            }
            foreach(var b in calls){
                if(seen.Contains(new(b.Id,"Action")))continue;
                bool managed=FunctionCreation.IsManagedCall(b.Binding);
                if(managed&&!home){restricted=true;continue;}
                uses.Add(new{kind=managed?"media":"button",reason="current",id=b.Id,field="Action",
                    function=b.Binding.GetProperty("$ref").GetString(),label=b.Label,edges=Edges(b)});
            }
            var compositions=functions.CompositionUses(owner,Visible).Take(65).ToArray();
            return new{revision=journal.Revision,pack=owner,selected.Direct,parents,restricted,
                retained=projectConfig.OptionalRetained(owner),uses=uses.Take(64).ToArray(),more=uses.Count>64||compositions.Length>64,
                compositions=compositions.Take(64).ToArray(),
                next="For a visible non-media Action use workspace_inspect with id, bindingRevision and alternatives=true. Managed inputs require separate grants. Replace before withdrawal. Undo or opaque history can still block removal."};
        }
    }

    internal object PackAlternatives(string id,long revision,string? after,string? replacement,bool readOnly,string[] others,Dictionary<string,string>? byCaller)
    {
        lock(gate){
            var role=McpRole();
            bool Visible(RevisionTarget t)=>McpTargetVisible(role,t);
            string[] ids=[id,..others];
            if(functions==null||revision!=journal.Revision||ids.Length>4||ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length)
                throw new LocalMcpBridge.McpRefusal("operation_refused");
            var targets=ids.Select(key=>new RevisionTarget(key,"Action")).ToArray();
            if(targets.Any(t=>!Visible(t)||!GameButton(t)))throw new LocalMcpBridge.McpRefusal("operation_refused");
            // Only confirmed, readable non-media bindings participate. Never
            // silently drop an unavailable caller or fill in a sibling pin.
            var found=functions.VisibleBindings(journal,Visible).Where(b=>ids.Contains(b.Id,StringComparer.Ordinal))
                .ToDictionary(b=>b.Id,StringComparer.Ordinal);
            if(found.Count!=ids.Length)throw new LocalMcpBridge.McpRefusal("operation_refused");
            var callers=ids.Select(key=>found[key]).ToArray();
            var current=callers[0];
            var options=functions.CompatiblePacks(current,Visible).Where(p=>callers.All(b=>
                b.Binding.GetProperty("$ref").GetString()!=p.Id&&p.Signature.Matches(b.Signature)));
            var author=new Session("",role);
            bool write=!readOnly&&WidgetOwner(role)&&functions.GameWidgets==Widgets&&targets.All(t=>MayWrite(author,t));
            var versions=targets.Select(t=>journal.Get(t).Version).ToArray();
            object Pins(FunctionCreation.PackCall p,FunctionCreation.BoundButton b)=>p.Signature.Args.Zip(b.Signature.Args,(to,from)=>
                new{from=from.Name,to=to.Name,to.Type,to.IsOut}).ToArray();
            object Describe(FunctionCreation.PackCall p)=>new{p.Id,p.Version,p.Implementation,p.Targets,
                signature=p.Signature.Format(),mapping=Pins(p,current),
                additionalMappings=callers.Skip(1).Select(b=>new{b.Id,mapping=Pins(p,b)}).ToArray()};
            var additional=callers.Skip(1).Select((b,i)=>new{b.Id,b.Screen,b.Label,version=versions[i+1],b.Binding}).ToArray();
            if(replacement==null&&byCaller==null){
                var page=options.Where(p=>after==null||string.CompareOrdinal(p.Id,after)>0).Take(9).ToArray();
                return new{revision,id,current.Screen,current.Label,version=versions[0],current.Binding,additional,
                    alternatives=page.Take(8).Select(Describe).ToArray(),after=page.Length>8?page[7].Id:null,
                    next=write?"Preview via same request with replacement=exact ID, without after. For distinct functions inspect each ID separately and specify replacements by ID. Confirm every mapping.":null};
            }
            if(!write||after!=null||byCaller!=null&&(byCaller.Count!=ids.Length||!ids.All(byCaller.ContainsKey)))
                throw new LocalMcpBridge.McpRefusal("operation_refused");
            // Resolve by exact caller ID, never by request order. Each caller can
            // have a different ABI. Validate the resulting actions together.
            var chosen=callers.Select(b=>functions.CompatiblePacks(b,Visible)
                .SingleOrDefault(p=>p.Id==(byCaller==null?replacement:byCaller[b.Id]))??
                throw new LocalMcpBridge.McpRefusal("operation_refused")).ToArray();
            var delta=callers.Select((b,i)=>new McpChange(b.Id,"Action",versions[i],FunctionCreation.Rebind(b.Binding,chosen[i]))).ToArray();
            if(NativeMcpPlan("widget-call",targets[0],JsonSerializer.SerializeToElement(delta),role)==null)
                throw new LocalMcpBridge.McpRefusal("operation_refused");
            var proposal=new{revision,changes=delta.Select(c=>new{id=c.Id,field=c.Field,version=c.Version,value=c.Value}).ToArray()};
            if(byCaller!=null)return new{revision,id,before=current.Binding,additional,stage="workspace_stage",proposal,
                replacements=callers.Select((b,i)=>{
                    var p=chosen[i];
                    return new{id=b.Id,function=p.Id,p.Version,p.Implementation,p.Targets,signature=p.Signature.Format(),mapping=Pins(p,b)};
                }).ToArray()};
            return new{revision,id,before=current.Binding,additional,replacement=Describe(chosen[0]),stage="workspace_stage",proposal};
        }
    }
}
