using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

static class CompoundDraft
{
    public const string Cell = "other";

    // Adapt the serial sibling compound in v821_cell_removal_history_ui.py.
    // This exercise has no registered graph or source files and cannot run.
    const string Graph = """
        {
          "schema":1,"profile":"sync-acyclic-nested-v1","entry":"before",
          "nodes":[
            {"id":"before","kind":"code","control":"next","implementation":"before.node.json",
             "signature":{"args":[],"return":"int"},"arguments":{}},
            {"id":"other","kind":"graph","control":"next","signature":{"args":[],"return":"void"},
             "arguments":{},"graph":{
               "schema":1,"profile":"sync-acyclic-nested-v1","entry":"inner",
               "nodes":[
                 {"id":"inner","kind":"code","control":"next","implementation":"other-inner.node.json",
                  "signature":{"args":[],"return":"void"},"arguments":{}},
                 {"id":"tail","kind":"code","control":"next","implementation":"other-tail.node.json",
                  "signature":{"args":[],"return":"void"},"arguments":{}}
               ],
               "edges":[{"from":"inner","to":"tail","port":"next"},{"from":"tail","to":"exit:return","port":"next"}],
               "exits":{"return":null}
             }},
            {"id":"after","kind":"code","control":"next","implementation":"after.node.json",
             "signature":{"args":[],"return":"void"},"arguments":{}}
          ],
          "edges":[{"from":"before","to":"other","port":"next"},{"from":"other","to":"after","port":"next"},
                   {"from":"after","to":"exit:return","port":"next"}],
          "exits":{"return":{"node":"before"}}
        }
        """;

    public static string Revision(string project, string node) =>
        JsonData.Digest(new { graph = Graph, project, node });

    public static JsonObject Read() => JsonNode.Parse(Graph)!.AsObject();

    public static Dictionary<string, byte[]> SourceRecords() => BlueprintTree.Nodes(Read())
        .Where(cell => cell.Node["implementation"] is not null)
        .ToDictionary(cell => cell.Node["implementation"]!.GetValue<string>(), cell =>
            JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1, node = cell.Key,
                source = cell.Key == "before" ? "return 0;" : "return;"
            }), StringComparer.Ordinal);

    public static IResult Remove(string revision)
    {
        var before = Read();
        var sources = BlueprintCellRemoval.SourceKeys(before, Cell);
        var after = BlueprintCellRemoval.Remove(before, Cell);
        return Results.Json(new { revision, graph = after, removed = sources });
    }
}
