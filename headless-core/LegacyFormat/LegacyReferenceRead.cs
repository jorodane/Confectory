using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record LegacyObjectReference(string Owner, string Field, string Schema, string Target, string DatumOrigin);

public sealed partial class LegacyWorkspace
{
    // A declaration-level identity, not a live CLR handle. The legacy
    // metadata validator owns reference type and dependency semantics.
    public LegacyObjectReference ReadReference(string owner, string field)
    {
        lock (gate)
        {
            var read = Read();
            var registry = read.Registry!;
            var effective = registry.Effective(registry.Get(owner, "object",
                registry.Project.Namespace + "::<project>").Id);
            var fields = SchemaContracts.Fields(registry, owner);
            if (!fields.TryGetValue(field, out var contract) || contract.Kind != "reference" || contract.Cardinality != "single")
                throw new InvalidOperationException("Single object reference field required");
            if (!effective.Data.TryGetValue(field, out var datum))
                throw new InvalidOperationException("Reference field has no effective serialized value");
            // Validates the selected datum's kind, dependency origin, target
            // object and applied/derived schema without selecting execution.
            _ = SchemaContracts.Validate(registry, owner);
            read.VerifySources();
            return new(owner, field, contract.Type, datum.Reference!, datum.Origin);
        }
    }
}
