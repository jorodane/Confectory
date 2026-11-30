# Save validation receipt: bounded investigation and decision

Baseline: `e34230275f47b9daad2497e588a230db201ee071`.
**Decision: retain full candidate semantic validation.** No new receipt,
incremental authority, cache or Save behavior is introduced in this pass.
The existing implementation permits a future exact-revision receipt in
principle, but no existing public seam establishes the complete validation
scope and invalidation rules needed to use it safely.

## Evidence that already exists

| Boundary | Evidence actually retained | Not established |
| --- | --- | --- |
| `LegacyRead` / `LegacyLoadedProject.Open` or `Refresh` | Canonical manifest, pack and element locations, exact source bytes in the private read inventory, source hashes, revision, parsed registry and sealed reader. Initial load and byte reread; declaration IDs/kinds and manifest registration/dependency checks. | Global structural or schema-data validity; current disk/permission state after opening. |
| `ReadObject` / `ReadReference` | Selected effective declaration and schema validation in the captured registry. | Every other registered validation root. |
| Direct object Save | Fresh expected revision, ownership/path and selected file Capture, exact prepared candidate bytes, full `RegistryValidation.Validate` on candidate, physical source reverification. | A reusable externally queryable validation receipt. |
| Intermediate equivalence | Two full physical byte observations, exact registered topology, selected current identity/metadata/bytes and lease checks. | Semantic validity of a merely opened revision. |
| Final Save / published view | Independent saved-source registry load and destination check; `SameProjection` matches ordered manifest/element paths, IDs and source hashes against accepted candidate. Replacement bytes and inode/metadata verified. The published view is the final registry, sealed. | No explicit flag or dependency proof separating fully validated Save publication from ordinary Open/Refresh. |

The successful Save path therefore has useful evidence of global **metadata**
validation for the accepted candidate and corresponding final source
projection. This is not a compiler, build or runtime receipt. In the
no-op case the full candidate validation still runs before fresh
acknowledgement. The current public Save call passes a revision string
only; a caller cannot claim validation authority by supplying that string.

## What the existing validator actually reads

`src/Confectory.Core/RegistryValidation.cs` runs over **all registered packs
and elements**, not just the selected object or the project-owned pack.
It computes effective declarations, runs `Planner.Structural`, validates
schemas/data, checks implementation signatures/import scopes, module
requirements/defaults, uses/contains/provides. The underlying calls:

- `Registry.Get`: registration, ID/kind, direct dependency authority and
  function contract metadata; `Registry.Effective`: inherited fields,
  data, bindings and declarations, cycles and incompatible inherited schema
  field contracts.
- `Planner.Structural`: raw parent/contains/includes/modules/compound
  schema edges and cycle constraints. `Planner.Module` and
  `Registry.Implementation`: contract and provider requirements.
- `SchemaContracts.Validate`: effective schema field kind/type/arity and
  all serialized object data, recursively nested/multiple values,
  reference target schema lineage and function references, enum membership,
  and schema editor-default records. General scalar values are checked by
  the existing `Primitive` predicate: exact JSON kind, int/long range and
  integral representation, finite float/double, etc. A changed primitive
  may invalidate an object without changing any dependency edge.
- An object's inherited value can affect descendants that do not override
  the field. A reference to the object checks the target's applied schema,
  not its arbitrary scalar value in the current validator. This is a
  statement about the inspected implementation, not a documented stable
  validator contract.

The old element-authoring `EffectiveMetadata.Query` uses
`Registry.TrackValidationReads` with fresh per-root planners for its
request-local selected metadata checks. It is **not** the full
`RegistryValidation.Validate` operation: it scopes owned roots and calls
schema/module/implementation operations selected for that query. The
public `TrackValidationReads` observer records `Get` and effective
ancestry, but the full validator exposes no per-root success/read-set
contract; its shared Planner caches can suppress duplicate traversals.
`ExactReadCandidate` only reuses registration; it does not carry
validation results. No dependency receipt/affected-root rebind API exists
for this full Save validator under the headless-only boundary.

## Checked differential characterization

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll validation-scope-smoke NEW_EMPTY_DIRECTORY
```

The synthetic project has a registered library, a parent object and an
inherited consumer. It uses the existing prepared literal patch and
fresh registries for full and selected-object-plus-child schema checks.
Both accept a valid integer and reject integer overflow, wrong primitive
kind and nonintegral values as `SCHEMA_TYPE`.

After a real full Save, the fixture modifies an unrelated declaration.
A Refresh and selected-object read succeed, and selected/child
validation of the next literal patch succeeds. Full validation and the
actual Save API reject an unrelated missing reference, an unrelated
wrong scalar type **with unchanged graph topology**, and an unrelated
inheritance cycle. The old revision is refused and the destination and
prior view remain unchanged. A registered schema type change also changes
the revision and the inherited contract; restoring the exact source
recovers the old revision. These are characterization tests, not a
production partial validator.

## Required boundary for a future receipt

A possible design would emit a private in-process receipt **only** after
a complete successful validation and independent final equivalent
publication (including no-op). It would bind the validator implementation
and selected target, full registration and original source-byte inventory
and exact accepted revision. A later Save would independently observe
current source paths/bytes/permissions and require equality to that
receipt; changed/uncertain inputs, alternative target, Open/Refresh,
unsupported field or patch, graph/schema/registration/ownership changes
or missing proof would take the existing full path. It must not weaken
lease, physical replacement or final independent publication.

For an existing primitive literal substitution with exact unchanged
graph, the inspected current value check is local to effective objects
consuming that datum. But authorizing only those roots requires an explicit
validator-owned contract for completeness and invalidation, including
inherited consumers and future value-dependent constraints. Reproducing
the full validator's implicit root/edge semantics in the adapter would
create a second validator/authority that could diverge. The existing
partial metadata query is not an equivalent substitute. A public reusable
full-validator per-root receipt/invalidation contract would need
coordinated design in the shared core, outside this slice. Do not carry
arbitrary previous validation by revision or infer it from a graph hash.

This decision closes the current bounded Save performance investigation.
No claim about Windows native execution, noncooperating writer isolation,
power-loss durability or runtime validity is made.
