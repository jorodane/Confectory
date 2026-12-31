using static Check;
sealed partial class Scenarios
{
    public Task TableOrigin()=>TableOrigin(false);
    public Task TableWindows()=>TableOrigin(true);
    async Task TableOrigin(bool windows)
    {
        string source=Path.Combine(tools.Root,windows?"table-windows":"table-origin"),store=source+"-store";
        string common=Id("Shared"),left=Id("Tableleft"),right=Id("Tableright"),other=Id("Tableother");
        await tools.Emit(source);
        Append(source,"project.cproj",$"""
            element Shared schema "shared.celem";
            element LeftSchema schema "left-schema.celem";
            element RightSchema schema "right-schema.celem";
            element UnrelatedSchema schema "table-other-schema.celem";
            element Tableleft object "table-left.celem";
            element Tableright object "table-right.celem";
            element Tableother object "table-other.celem";
            always {left}; always {right}; always {other};
            """);
        Write(source,"shared.celem",$"schema {common} {{ field Score single general int; }}");
        Write(source,"left-schema.celem",$"schema {Id("LeftSchema")} extends {common} {{ field Label single general string; }}");
        Write(source,"right-schema.celem",$"schema {Id("RightSchema")} extends {common} {{ field Enabled single general bool; }}");
        Write(source,"table-other-schema.celem",$"schema {Id("UnrelatedSchema")} {{ field Score single general int; }}");
        Write(source,"table-left.celem",$"object {left} {{ use schema {Id("LeftSchema")}; data Score = 1; data Label = \"left\"; }}");
        Write(source,"table-right.celem",$"object {right} {{ use schema {Id("RightSchema")}; data Score = 2; data Enabled = true; }}");
        Write(source,"table-other.celem",$"object {other} {{ use schema {Id("UnrelatedSchema")}; data Score = 3; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        if(windows)
        {
            await ExerciseTableWindows(source,store,digest,left,right,other,common);
            Same(source,original);return;
        }
        string Field(string id)=>"Array.from(documents.get("+J(id)+").fields.values()).find(f=>tableEligible(f.row,f)&&nativeTablePath(f)?.join('/')==='Score')";
        string Key(string id)=>"tableKey("+Field(id)+")";
        string Native(string id,string key)=>"nativeInstantTable?.cells.get("+J(id+"\n")+ "+"+key+")?.cell";
        bool native=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE") is not null;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            foreach(string id in new[]{left,right,other}){await p.Open(id);await q.Open(id);}
            await p.Eval("openInstantTable("+J(new[]{left,right,other})+")");
            await p.Wait("tableState.open&&!tableState.loading&&tableState.ids.length===3");
            string first=(await p.Eval(Key(left))).S(),second=(await p.Eval(Key(right))).S(),unrelated=(await p.Eval(Key(other))).S();
            That(first==second&&first!=unrelated,"Same native origin not shared or distinct origin conflated");
            That((await p.Eval("(()=>{const prior=tableState.columns,ids=tableState.ids,sort=tableState.sort,key=legacyTableKey("+Field(left)+");try{tableState.columns=[{key,label:'Score',width:170}];upgradeTableColumns();if(tableState.columns[0].key!==key)return false;tableState.ids=["+J(left)+","+J(right)+"];upgradeTableColumns();return tableState.columns[0].key==="+J(first)+"}finally{tableState.columns=prior;tableState.ids=ids;tableState.sort=sort}})()"))!.GetValue<bool>(),"Old ambiguous layout guessed a declaration or a uniquely provable layout failed to migrate");
            That((await p.Eval("tableOrigin("+Field(left)+",['Score'])==="+J(common)+"&&tableOrigin("+Field(right)+",['Score'])==="+J(common)))!.GetValue<bool>(),"Missing parent schema identity");
            foreach(string key in new[]{first,unrelated})
            {
                await p.Fill("document.querySelector('#table-column')",key);await p.Click("document.querySelector('#table-add-column')");
                await p.Wait("tableState.columns.some(c=>c.key==="+J(key)+")");
            }
            That((await p.Eval("!!tableField("+J(left)+","+J(first)+")&&!!tableField("+J(right)+","+J(first)+")&&!tableField("+J(other)+","+J(first)+")&&!!tableField("+J(other)+","+J(unrelated)+")&&!tableField("+J(left)+","+J(unrelated)+")"))!.GetValue<bool>(),"Semantic table path crossed declarations");
            if(native)
            {
                await p.Wait(Native(left,J(first))+"?.schemaOrigin==="+J(common)+"&&"+Native(right,J(first))+"?.schemaOrigin==="+J(common)+"&&"+Native(other,J(unrelated))+"?.schemaOrigin==="+J(Id("UnrelatedSchema")),120);
                That((await p.Eval("!"+Native(other,J(first))+"&&!"+Native(left,J(unrelated))))!.GetValue<bool>(),"Native projection leaked unrelated column");
            }
            await Monitor(p);await Monitor(q);
            string name=(await p.Eval(Field(left)+".name")).S();
            await p.Save(left,name,"7",7);await q.Confirm(left,name,7);
            if(native)await p.Wait(Native(left,J(first))+"?.valueJson==='7'");
            await TargetOnly(p);Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(left);await p.Open(right);await p.Open(other);
            That((await p.Eval(Key(left)+"==="+Key(right)+"&&"+Key(left)+"!=="+Key(other)+"&&"+Field(left)+".saved.value===7&&"+Field(right)+".saved.value===2&&"+Field(other)+".saved.value===3"))!.GetValue<bool>(),"Projection replay differs");
        }
        Same(source+"-offline",original);
        pass(native?"actual native InstantTable shared inherited field origin across distinct schemas; unrelated name separated, confirmed edit and restart":"InstantTable shared inherited field identity, unrelated name separated, confirmed edit and restart");
    }
}
