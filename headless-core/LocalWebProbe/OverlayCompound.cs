using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

// Fixed graph admission for the collaboration proof. A journal value is the
// presence of this actual owned compound subtree, including its incident edges.
internal sealed record OverlayCompound(string Graph, Dictionary<string, byte[]> Sources)
{
    public const string Id = "Probe.Overlay::CompoundBlueprint";
    public const string Field = CompoundDraft.Cell;
    public const string Type = "compound";

    public static OverlayCompound Create() =>
        new(CompoundDraft.Read().ToJsonString(), CompoundDraft.SourceRecords());

    public void Verify()
    {
        var expected = Create();
        if (Graph != expected.Graph || Sources.Count != expected.Sources.Count ||
            expected.Sources.Any(pair => !Sources.TryGetValue(pair.Key, out var bytes) ||
                !pair.Value.AsSpan().SequenceEqual(bytes)))
            throw new InvalidDataException("Unexpected compound graph or retained source");
        _ = View(false);
    }

    public TargetProjectObject Descriptor() => new(Id,
        [new(Field, Type, true, JsonSerializer.SerializeToElement(true))]);

    public JsonObject View(bool present)
    {
        var graph = JsonNode.Parse(Graph)!.AsObject();
        return present ? graph : BlueprintCellRemoval.Remove(graph, Field);
    }
}
