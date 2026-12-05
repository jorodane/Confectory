// Named focused units for a practical native Windows handoff. They
// partition the cumulative runner; there is no replacement mock harness.
internal static class AcceptanceGroups
{
    internal static readonly IReadOnlyDictionary<string,string[]> All = new Dictionary<string,string[]>(StringComparer.Ordinal)
    {
        ["workflow"]=["new-project","local-authoring-journey","project-home","editor-example","local-launch"],
        ["workspace"]=["local-workspace","history-workspace","functional-workspace","instant-table","floating-blueprint","workspace-3d","finder-context","project-views","compiled-element-view","view-lifecycle","private-draft-recovery"],
        ["data"]=["integrated","schema-scopes","object-scopes","closed-lifecycle","imported-lifecycle","reference-lifetime","pair-reuse","semantic-navigation","semantic-creation","semantic-metadata","semantic-relationships","semantic-lifecycle","semantic-group","native-declaration-groups","semantic-inheritance"],
        ["types"]=["nominal","wide-data","typed-relationships","structured-data","compound-paths","fixed-typed-creation","nominal-authoring","contract-authoring","schema-inheritance","active-schema-inheritance"],
        ["functions"]=["approved-base","legacy-authored","target-dependencies","function-variants","typed-calls","function-evolution","connected-contract-migration","incremental-pack-build","development-function-build","development-function-invalidation"],
        ["blueprints"]=["nested-compound","serial-lifecycle","native-relocation","branch-transfer","cross-private-copy","created-blueprints","native-branch","native-io","imported-storage","imported-control-flow","local-lifecycle","flow-routes","execution-enum-lifecycle","set-cells"],
        ["properties"]=["native-property-cells","native-property-lifecycle","native-property-scope","native-property-values","native-property-references"],
        ["resources"]=["resource-layout","resource-preview","runtime-package","home-runtime-export","rig-workbench","rig-picture-timeline","rig-picture-runtime"],
        ["runtime"]=["pack-configuration","local-pack-import","local-pack-graph","stage-lifecycle","stage-interactive","frame-runtime","run-output","surface-profiles","surface-profiles-large"],
        ["collaboration"]=["negotiation","group-negotiation-archive","local-participants","local-chat-transport","yogi-box","confirmed-checkpoint","performance"],
        ["helpers"]=["local-supervision","helper-workspace","agent-connections","agent-authorization","agent-turns","global-helper","worker-scalar-proposal","public-projection","worker-source-graph"]
    };

    internal static void Validate(IEnumerable<string> sections)
    {
        var expected=sections.ToArray();
        var assigned=All.Values.SelectMany(names=>names).ToArray();
        Check.That(expected.Length==expected.Distinct(StringComparer.Ordinal).Count() &&
            assigned.Length==expected.Length&&assigned.Length==assigned.Distinct(StringComparer.Ordinal).Count()&&
            expected.ToHashSet(StringComparer.Ordinal).SetEquals(assigned),
            "Focused groups must partition the cumulative acceptance sections exactly");
    }
}
