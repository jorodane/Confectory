using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class NativePresentation
{
    // Both the preview and detached builds use the admitted translation and
    // its noun forms. Slot samples only exist in the local editing window.
    internal bool LanguageWrite(RevisionTarget t)=>language?.IOTrack(t)==true||CaptionTarget(t)||BoundSurface(t)||LanguageTarget(t)&&!IsStyle(t)&&
        language?.LanguageKind(t.ObjectId) is "Noun" or "Sentence"&&
        (PartsKey(t)||t.FieldId=="Name"||WidgetLayouts.Translations.Contains(t.FieldId));
    internal bool ReviewedLanguage(RevisionCommit frame)=>frame.Author=="owner"&&
        frame.WorkerOrigin is {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}&&
        frame.Changes.Length is >=1 and <=8&&frame.Changes.All(c=>LanguageWrite(c.Target)&&c.Value.ValueKind==JsonValueKind.String);
    internal bool LabelLinks(string id,out HashSet<string> refs)=>TryReferences(ConceptValue(id)??"",out refs);
    internal bool MatchesTerm(RevisionTarget target,string raw,Func<string?,bool> matches)=>
        ReadParts(target,raw,out var parts)&&parts is not null&&
        (parts.Forms?.Values.Any(matches)==true||parts.Items.Any(x=>x.SlotName!=null&&matches(x.SlotName)));
    internal bool AllowedWords(RevisionTarget target,string raw,Func<string,bool> visible,Func<string,bool> element)=>
        ReadParts(target,raw,out var parts)&&(parts==null||parts.Items.All(i=>i.SlotName!=null||(i.Object?element(i.Id)&&(ObjectWord(i.Id,_=>null) is not {} noun||visible(noun)):visible(i.Id))));

    internal (string Column,string Text) PreviewLanguage(string id,string column,Func<RevisionTarget,string?> read)
    {
        var preferred=read(new(id,"DefaultLocale"))!;
        foreach(var key in new[]{column,char.ToUpperInvariant(preferred[0])+preferred[1..]}.Concat(WidgetLayouts.Translations.Skip(1)).Distinct()){
            var text=read(new(id,key))!;
            var t=PartsTarget(id,key);
            if(ReadParts(t,read(t)??"",out var parts)&&parts is {Items.Length:>0})
                text=Expand(parts,key,read);
            if(!string.IsNullOrWhiteSpace(text))return (key,text);
        }
        return ("",language?.LanguageKind(id)=="Noun"?"⟦단어 표기 없음⟧":"");
    }
}

internal sealed partial class TargetCollaborationProbe
{
    static string DescribeTrack(string raw,Func<string,string> name)
    {
        if(raw=="")return "끄기";
        using var doc=JsonDocument.Parse(raw);
        string Describe(JsonElement cue){
            var who=cue.GetProperty("speaker");
            string speaker=who.GetProperty("mode").GetString() switch{
                "word"=>name(who.GetProperty("wordId").GetString()!),
                "text"=>who.GetProperty("text").GetString()!,_=>""};
            string line=cue.GetProperty("source").GetString()=="sentence"?
                "문장 "+name(cue.GetProperty("sentenceId").GetString()!):cue.GetProperty("text").GetString()!;
            if(who.GetProperty("mode").GetString()=="variable")
                speaker=who.GetProperty("variableName").GetString()+(who.GetProperty("typeId").GetString() switch{WidgetLayouts.Button=>" (호출 버튼)",WidgetLayouts.Panel=>" (호출 화면)",var id=>" ("+name(id!)+")"});
            if(cue.TryGetProperty("sources",out var sources)){
                line+=" · "+string.Join(", ",sources.EnumerateObject().Select(s=>
                    NativePresentation.SpokenSource(s.Value.GetString())!.Label));
            }
            return (speaker==""?"":speaker+": ")+line;
        }
        var track=doc.RootElement;
        var mode=track.GetProperty("mode").GetString();
        var lines=new List<string>{mode switch{"single"=>"단일 자막","segments"=>"구간별 자막",_=>"끄기"}};
        string single=Describe(track.GetProperty("single"));
        if(single!="")lines.Add((mode=="single"?"":"보관 · ")+single);
        foreach(var cue in track.GetProperty("cues").EnumerateArray())
            lines.Add((mode=="segments"?"":"보관 · ")+cue.GetProperty("start")+"–"+cue.GetProperty("end")+"초 · "+Describe(cue));
        return string.Join(" / ",lines);
    }
    static string LocaleField(string field)=>field.StartsWith("$language-parts:",StringComparison.Ordinal)?field[16..]:field;
    static int[] LanguageUnits(RevisionChange[] changes)
    {
        var units=new Dictionary<string,int>(StringComparer.Ordinal);
        return changes.Select(c=>units.TryGetValue(c.Target.ObjectId,out var n)?n:units[c.Target.ObjectId]=units.Count).ToArray();
    }
    bool LanguageVisible(Role role,string id)
    {
        if(!WidgetOwner(role)||Widgets?.Named!=true||Widgets.LanguageKind(id) is not ("Sentence" or "Noun")||
           !WidgetLayouts.NamedFields.All(k=>McpTargetVisible(role,new(id,k))))return false;
        foreach(var key in WidgetLayouts.Translations.Skip(1)){
            var part=NativePresentation.PartsTarget(id,key);
            if(!presentation.LanguageMetadata(part)||!CanReceive(role,part))return false;
            if(Widgets.LanguageKind(id)=="Sentence"&&!presentation.AllowedWords(part,presentation.Value(part,journal).Value.GetString()!,
                noun=>Widgets.LanguageKind(noun)=="Noun"&&LanguageVisible(role,noun),o=>CanName(role,o,true)))return false;
        }
        return true;
    }
    internal object LanguageSearch(string? id,string? locale,string? query,string? after,bool missing,bool readOnly)
    {
        lock(gate){
            var role=McpRole();
            if(!WidgetOwner(role)||Widgets?.Named!=true)throw new InvalidOperationException("Named language pack required");
            var requested=(locale??"ko").Split('-');
            if(requested.Any(p=>p.Length==0||!p.All(char.IsAsciiLetterOrDigit)))throw new InvalidOperationException();
            var key=WidgetLayouts.Translations.Skip(1).SingleOrDefault(k=>string.Equals(k,requested[0],StringComparison.OrdinalIgnoreCase))
                ??throw new InvalidOperationException("Unsupported content language");
            string? Read(RevisionTarget t)=>journal.Contains(t)?journal.Get(t).Value.GetString():
                presentation.LanguageMetadata(t)?presentation.Value(t,journal).Value.GetString():null;
            var term=query?.Normalize(System.Text.NormalizationForm.FormKC).Trim();
            bool Match(string? s)=>string.IsNullOrEmpty(term)||s?.Normalize(System.Text.NormalizationForm.FormKC).Contains(term,StringComparison.OrdinalIgnoreCase)==true;
            bool Matches(string item){
                if(Match(item)||Match(Widgets.Title(item))||Match(Read(new(item,key))))return true;
                var part=NativePresentation.PartsTarget(item,key);
                return presentation.MatchesTerm(part,Read(part)??"",Match)||Match(presentation.PreviewLanguage(item,key,Read).Text);
            }
            object Row(string item){
                var column=new RevisionTarget(item,key);
                var value=journal.Get(column);
                var resolved=presentation.PreviewLanguage(item,key,Read);
                return new{id=item,kind=Widgets.LanguageKind(item),name=Widgets.Title(item),field=key,value.Version,
                    text=value.Value,missing=resolved.Column!=key,source=resolved.Column,preview=resolved.Text};
            }
            if(id==null){
                var ids=Widgets.LanguageEntries.Select(e=>e.Id).Where(k=>(after==null||StringComparer.Ordinal.Compare(k,after)>0)&&
                    LanguageVisible(role,k)&&(!missing||presentation.PreviewLanguage(k,key,Read).Column!=key)&&
                    Matches(k)).Order(StringComparer.Ordinal).Take(17).ToArray();
                return new{revision=journal.Revision,locales=WidgetLayouts.Translations.Skip(1),rows=ids.Take(16).Select(Row).ToArray(),
                    after=ids.Length>16?ids[15]:null,detail="Repeat workspace_list with language=true, languageId and locale."};
            }
            if(after!=null||query!=null||missing)throw new InvalidOperationException();
            if(!LanguageVisible(role,id)){
                var labels=new RevisionTarget(id,NativePresentation.ConceptLabels);
                if(!role.Read.Contains(id)||!CatalogContains(id)||!presentation.Target(labels)||!CanReceive(role,labels)||
                   !presentation.LabelLinks(id,out var links)||links.Any(k=>!LanguageVisible(role,k)))
                    throw new InvalidOperationException("Definition unavailable");
                var value=presentation.ConceptValue(id);
                return new{captions=CaptionChoices(role,id,readOnly),display=SentenceChoices(role,id,readOnly),callUses=presentation.ValueConsumers(id).Where(k=>DisplayAccess(role,new(k,NativePresentation.Display))).ToArray(),revision=journal.Revision,id,field=labels.FieldId,version=Version(labels),
                    bindings=string.IsNullOrEmpty(value)?null:JsonSerializer.Deserialize<JsonElement?>(value),
                    definitions=links.Select(Row).ToArray(),detail="Open a linked languageId to edit its translations. Owner edits name and description links in Home."};
            }
            var parts=NativePresentation.PartsTarget(id,key);
            object Field(RevisionTarget t){
                var v=journal.Contains(t)?journal.Get(t):presentation.Value(t,journal);
                return new{id,field=t.FieldId,v.Version,value=t==parts&&v.Value.GetString()!=""?JsonSerializer.Deserialize<JsonElement>(v.Value.GetString()!):v.Value,
                    writable=!readOnly&&CurrentTableTarget(new Session("",role),t,false)};
            }
            var uses=presentation.WordUses(id).Where(t=>LanguageVisible(role,t.ObjectId)).Select(t=>new{id=t.ObjectId,field=LocaleField(t.FieldId),kind="noun"})
                .Concat(presentation.ConsumersOf(id).Where(k=>role.Read.Contains(k)&&CatalogContains(k)&&CanReceive(role,new(k,NativePresentation.ConceptLabels)))
                    .Select(k=>new{id=k,field=NativePresentation.ConceptLabels,kind="concept"}))
                .Concat(presentation.DisplaysOf(id).Where(k=>role.Read.Contains(k)&&CatalogContains(k)&&CanReceive(role,new(k,NativePresentation.Display)))
                    .Select(k=>new{id=k,field=NativePresentation.Display,kind="display"}))
                .Concat(Widgets.CaptionSites(id,journal,t=>McpTargetVisible(role,t)).Select(t=>new{id=t.ObjectId,field=t.FieldId,kind="caption"})).ToArray();
            return new{revision=journal.Revision,definition=Row(id),uses,
                slots=Widgets.LanguageKind(id)=="Sentence"?presentation.SlotContract(id,Read):null,
                program=Widgets.LiveLanguage&&Widgets.LanguageKind(id)=="Sentence"?presentation.CompileSentence(id,Read):null,
                fields=new[]{Field(new(id,"Name")),Field(new(id,"DefaultLocale")),Field(new(id,key)),Field(parts)},
                edit=readOnly?null:"workspace_stage with language=true, revision, changes [{id,field,version,value}]. Choose 1-8 changed fields. Owner selects by definition. Pair changed literal and affected parts. No auto-translation.",
                partsContract=Widgets.LanguageKind(id)=="Sentence"?
                "Empty string clears parts. Otherwise {text,parts:[{at,kind:noun,nounId,number:singular|plural,gender?} or {at,kind:object,objectId} for a readable object or concept, or {at,kind:slot,slotId,name,type?:number}]}. at = ordered UTF-16 boundary in exact text. 1-32 items. Each occurrence may include style (e.g. {bold:true,italic:false,underline:true,color:#aabbcc,fontScale:1.2}); nouns and objects may set showIcon true or false. Omit to inherit. Presentation is separate from scalar Play text. Reuse 32 hex slot IDs across languages, same name and type. Unbound samples omitted in Play.":
                "Empty string clears forms. Otherwise {gender?,plural?,masculineSingular?,masculinePlural?,feminineSingular?,femininePlural?,neuterSingular?,neuterPlural?}. Only explicit forms."};
        }
    }

    bool DisplayAccess(Role role,RevisionTarget t)=>WidgetOwner(role)&&role.Read.Contains(t.ObjectId)&&CatalogContains(t.ObjectId)&&CanReceive(role,t);
    object? SentenceChoices(Role role,string id,bool readOnly)
    {
        var target=new RevisionTarget(id,NativePresentation.Display);
        if(!presentation.BoundSurface(target)||!DisplayAccess(role,target))return null;
        var current=presentation.Value(target,journal);
        string? Read(RevisionTarget t)=>presentation.LanguageMetadata(t)?presentation.Value(t,journal).Value.GetString():null;
        return new{id,field=target.FieldId,current.Version,current.Value,writable=!readOnly&&CurrentTableTarget(new Session("",role),target,false),
            sources=presentation.DisplaySources(id).ToArray(),context=NativePresentation.CallContext,
            calls=Widgets!.LanguageSwitch(id)?Widgets.ValueCalls.Values.Where(c=>VisibleReference(role,c.Function)&&VisibleReference(role,c.Provider)).ToArray():Array.Empty<WidgetLayouts.ValueCall>(),
            callContract="Optional display.call = {alias,function,proof,inputs:{pin:{source} or {constant}}}. Copy the exact listed alias, public ID and proof. Use typed display sources except empty or input-only context (program, locale). Bind at least one matching slot to out/$return or out/<named output>. Runs once after Activate on the selected button, never on paint. Original and imports stay unchanged.",

            onPressLocales=Widgets!.LanguageSwitch(id)?WidgetLayouts.Translations.Skip(1).Select(s=>s.ToLowerInvariant()).ToArray():Array.Empty<string>(),
            sentences=Widgets!.LanguageEntries.Where(x=>Widgets.LanguageKind(x.Id)=="Sentence"&&LanguageVisible(role,x.Id))
                .Select(x=>new{x.Id,name=Widgets.Title(x.Id),slots=presentation.SlotContract(x.Id,Read)}).ToArray(),
            edit="workspace_stage language=true. Value {sentence:id,sources:{slotId:sourceId}}. Use exact IDs for every slot or clear with empty string. Optional onPressLocale from onPressLocales switches all live labels after the button action. After one confirmed display change and approved Build check session actionOptions. Format requires exact sentenceProgram, requested locale and values as JSON text keyed by slot ID. Null is explicit empty, number is an exact decimal with 0-12 fractional digits."};
    }

    internal WorkerScalarProposal StageLanguage(McpChange[] rows,long revision)
    {
        lock(gate){
            if(rows.Length is <1 or >8)throw new InvalidOperationException();
            return CaptureNativeMcp("language",new(rows[0].Id,rows[0].Field),JsonSerializer.SerializeToElement(rows),revision);
        }
    }
    RevisionChange[]? PlanLanguage(Session author,JsonElement data)
    {
        if(data.Deserialize<McpChange[]>() is not {Length:>=1 and <=8} rows||
            rows.Select(x=>(x.Id,x.Field)).Distinct().Count()!=rows.Length)return null;
        var edits=new List<RevisionChange>();
        foreach(var row in rows){
            var t=new RevisionTarget(row.Id,row.Field);
            if(!(Widgets?.IOTrack(t)==true?WidgetOwner(author.Role)&&McpTargetVisible(author.Role,t):presentation.CaptionTarget(t)?CaptionChoices(author.Role,row.Id,false)!=null:presentation.BoundSurface(t)?DisplayAccess(author.Role,t):LanguageVisible(author.Role,row.Id))||!presentation.LanguageWrite(t)||!CurrentTableTarget(author,t,false)||
               Version(t)!=row.Version)return null;
            var value=row.Value;
            if(Widgets?.IOTrack(t)==true){
                if(value.ValueKind==JsonValueKind.Object)value=JsonSerializer.SerializeToElement(value.GetRawText());
                if(value.ValueKind!=JsonValueKind.String||!Widgets.ReadableTrack(value,id=>LanguageVisible(author.Role,id))||!ValidSpokenLinks(author.Role,t,value))return null;
            }else if(presentation.LanguageMetadata(t)){
                if(value.ValueKind==JsonValueKind.Object)value=JsonSerializer.SerializeToElement(value.GetRawText());
                if(value.ValueKind!=JsonValueKind.String||!presentation.CaptionTarget(t)&&!presentation.BoundSurface(t)&&!presentation.AllowedWords(t,value.GetString()!,x=>LanguageVisible(author.Role,x),o=>CanName(author.Role,o,true)))return null;
            }
            if(value.ValueKind!=JsonValueKind.String||!Valid(t,value)||JsonElement.DeepEquals(value,presentation.Value(t,journal).Value))return null;
            edits.Add(new(t,row.Version,value));
        }
        return presentation.Blocker(edits,t=>journal.Contains(t)?journal.Get(t):null)==null&&
            ValidWidgetSave(author.Role,edits,false)?edits.ToArray():null;
    }
    WorkerScalarProposal SelectLanguage(WorkerScalarProposal proposal,int[]? selected)
    {
        var changes=proposal.Native!.Changes;
        if(selected is not {Length:>0}||selected.Distinct().Count()!=selected.Length||
           selected.Any(i=>i<0||i>=changes.Length)||!CurrentWorker(proposal))throw new InvalidOperationException();
        var units=LanguageUnits(changes);
        var chosen=selected.Select(i=>units[i]).ToHashSet();
        var subset=changes.Where((_,i)=>chosen.Contains(units[i])).ToArray();
        if(subset.Length!=selected.Length)throw new InvalidOperationException("Select entire definition");
        var part=StageLanguage(subset.Select(c=>new McpChange(c.Target.ObjectId,c.Target.FieldId,c.BaseVersion,c.Value)).ToArray(),proposal.Delta.Target.Revision);
        if(!SameChanges(part.Native!.Changes,subset))throw new InvalidOperationException();
        WithdrawWorkerReviews(proposal.Task);
        return proposal with{Native=part.Native,Delta=part.Delta};
    }
}
