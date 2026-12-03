using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;
using System.Text.Json.Serialization;

// Fixed graph admission for the collaboration proof. A journal value is the
// presence of this actual owned compound subtree, including its incident edges.
internal sealed record OverlayCompound(string Graph, Dictionary<string, byte[]> Sources, ObservedBlueprint? Imported = null)
{
    public const string Id = "Probe.Overlay::CompoundBlueprint";
    public const string Field = CompoundDraft.Cell;
    public const string Type = "compound";

    [JsonIgnore] public string ObjectId => Imported?.Implementation ?? Id;
    [JsonIgnore] public bool Plain => Imported?.Cell=="";
    [JsonIgnore] public string TargetCell => Plain?"$graph":Imported?.Cell ?? Field;

    public static OverlayCompound FromProject(ObservedBlueprint blueprint) => new("", [], blueprint);

    public static OverlayCompound Create() =>
        new(CompoundDraft.Read().ToJsonString(), CompoundDraft.SourceRecords());

    public void Verify()
    {
        if (Imported is not null)
        {
            if (Graph != "" || Sources.Count != 0) throw new InvalidDataException("Conflicting compound sources");
            Imported.Verify();
            return;
        }
        var expected = Create();
        if (Graph != expected.Graph || Sources.Count != expected.Sources.Count ||
            expected.Sources.Any(pair => !Sources.TryGetValue(pair.Key, out var bytes) ||
                !pair.Value.AsSpan().SequenceEqual(bytes)))
            throw new InvalidDataException("Unexpected compound graph or retained source");
        _ = View(false);
    }

    public TargetProjectObject Descriptor() => new(ObjectId,
        Plain?[new(TargetCell,"string",false,JsonSerializer.SerializeToElement("native"))]:
        [new(TargetCell, Type, true, JsonSerializer.SerializeToElement(true))]);

    public JsonObject View(bool present)
    {
        var graph = Imported is null ? JsonNode.Parse(Graph)!.AsObject() : ObservedBlueprint.ParseObject(Imported.GraphBytes);
        return present||Plain ? graph : BlueprintCellRemoval.Remove(graph, TargetCell);
    }
}
