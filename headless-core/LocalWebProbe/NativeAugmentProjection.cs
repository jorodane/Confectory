// Actual native Augment Open/Command/Select over a deliberately read-only
// consumer-selected workspace projection. No old source mutator is linked.
internal static class NativeAugmentProjection
{
    internal static readonly (string Folder,string Namespace)[] Packs=
    [
        ("augment","Confectory.Augment"),("edit-workspace","Confectory.EditWorkspace"),
        ("schema-editing","Confectory.SchemaEditing"),("change-set","Confectory.ChangeSet"),
        ("save","Confectory.Save"),("yogi-box","Confectory.YogiBox")
    ];
    internal static readonly (string Alias,string Function,string Signature)[] Calls=
    [
        ("AugmentOpen","Open","(string,string,string,string,string,string[],string[]) -> string"),
        ("AugmentCommand","Command","(string,string,string,string) -> string"),
        ("AugmentReroll","Reroll","(string,string,string,string) -> string"),
        ("AugmentSelect","Select","(string,string,string,string) -> string"),
        ("AugmentSnapshot","Snapshot","(string) -> string"),
        ("AugmentClose","Close","(string) -> void")
    ];
    internal sealed record Provider(string Name,string Function,string Contract,string Body);
    internal static readonly Provider[] Providers=
    [
        new("ProjectionIdentity","Confectory.EditWorkspace::Identity","(string handle) -> string[]","""
            if(handle!="revision-projection")throw new ArgumentException("Read-only projection");
            return new[]{(string)AppDomain.CurrentDomain.GetData("Example.Supervision.Project")!,"local-owner","augment",(string)AppDomain.CurrentDomain.GetData("Example.Supervision.ProjectionRoot")!};
            """),
        new("ProjectionRead","Confectory.EditWorkspace::Read","(string handle,string id) -> string[]","""
            if(handle!="revision-projection")throw new ArgumentException("Read-only projection");
            string text=(string)AppDomain.CurrentDomain.GetData("Example.Supervision.ProjectionText")!;
            var basis=System.Text.Json.Nodes.JsonNode.Parse(text)!;
            if(id!=basis["id"]!.ToString())throw new ArgumentException("Target outside explicit projection");
            string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
            return new[]{id,"object","projection.json",text,basis["version"]!.ToString(),hash,"clean"};
            """),
        new("ProjectionInspect","Confectory.SchemaEditing::Inspect","(string text) -> string","""
            if(text!=(string?)AppDomain.CurrentDomain.GetData("Example.Supervision.ProjectionText"))throw new ArgumentException("Exact revision projection required");
            var basis=System.Text.Json.Nodes.JsonNode.Parse(text)!;
            return new System.Text.Json.Nodes.JsonObject{["values"]=new System.Text.Json.Nodes.JsonObject{[basis["field"]!.ToString()]=basis["before"]!.DeepClone()}}.ToJsonString();
            """),
        new("NoSetText","Confectory.EditWorkspace::SetTextIfRevision","(string handle,string id,string text,long expected) -> bool","throw new InvalidOperationException(\"Read-only Augment scope\");"),
        new("NoSetValue","Confectory.SchemaEditing::SetValue","(string text,string field,string value) -> string","throw new InvalidOperationException(\"Read-only Augment scope\");"),
        new("NoBeginScope","Confectory.SchemaEditing::BeginScope","(string owner) -> void","return;"),
        new("NoEndScope","Confectory.SchemaEditing::EndScope","() -> void","return;"),
        new("NoSchemaCancel","Confectory.SchemaEditing::Cancel","(string owner) -> void","return;"),
        new("NoSourceConfirm","Confectory.ChangeSet::Confirm","(string handle,string[] selected,string target) -> string[]","throw new InvalidOperationException(\"No source mutation\");"),
        new("LocalAugmentProvider","Confectory.Augment::Provider","(string operation,string requestID,string payload) -> string","""
            if(operation=="cancel")return "{}";
            if(operation!="generate")throw new ArgumentException("Local deterministic provider only");
            var request=System.Text.Json.Nodes.JsonNode.Parse(payload)!;string direction=request["direction"]!.ToString();
            var target=request["targets"]![0]!;string field=System.Linq.Enumerable.First(target["metadata"]!.AsObject()).Key;
            var cards=new System.Text.Json.Nodes.JsonArray();
            for(int i=0;i<3;i++)cards.Add(new System.Text.Json.Nodes.JsonObject{
              ["title"]=new[]{"Inspect current value","Consider small variation","Check another approach"}[i],
              ["summary"]="Local idea for "+target["id"]+" / "+field+"; approach "+(i+1)+"; direction: "+direction,
              ["rarity"]=new[]{"standard","variation","discovery"}[i],["effort"]="small",["risk"]="explicit implementation and verification required",
              ["tags"]=new System.Text.Json.Nodes.JsonArray("local","review"),["changes"]=new System.Text.Json.Nodes.JsonArray()});
            // Only the variation offers the host's existing deterministic
            // Worker candidate. No interpretation of free-form directions.
            var value=System.Text.Json.Nodes.JsonNode.Parse((string)AppDomain.CurrentDomain.GetData("Example.Supervision.Variation")!)!;
            if(value.ToJsonString().Length<=4096){
              cards[1]!["title"]="검토 가능한 단일 속성 변경";
              cards[1]!["changes"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject{
                ["id"]=target["id"]!.DeepClone(),["field"]=field,["value"]=value});
            }
            return new System.Text.Json.Nodes.JsonObject{["cards"]=cards}.ToJsonString();
            """)
    ];
}
