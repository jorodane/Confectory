# Existing declaration compatibility

The optional `LegacyFormat` library and `LegacyDemo` console consumer connect
the new core to the existing repository formats. They reference
`src/Confectory.Core/Confectory.Core.csproj` for the actual Parser, Documents,
Registry, PackPaths, SchemaContracts and RegistryValidation. They do not
reference EditorHome, the old Save/Review, WebView or the execution host.
The standalone `Core` and `ConsoleDemo` retain their previous independent
project references.

## Open and inspect

Build the adapter from the repository's `headless-core` directory:

```text
dotnet build LegacyDemo/LegacyDemo.csproj -c Release
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll smoke
```

The smoke creates a unique disposable existing-format project. For a chosen new
directory, pass `smoke /path/to/new-directory` (Windows paths also accepted by
the CLI; native execution has not been tested).

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll inspect-source /path/to/project.cproj
```

Existing `.cpack` ProjectPacks work the same way. For an ordinary `.cpack`
library, inspect-source reads its declared `.celem` files and their syntax.
A standalone library lacks a selected project registry, so effective
cross-pack resolution and edits require a ProjectPack. Inspect returns every
registered element, raw UTF-8 text, byte hash, parsed fields, values, bodies,
references, and manifest metadata. The original parser reports unsupported syntax
or locator/registration errors rather than skipping declarations. Registered
packs are read-only. The adapter uses an exact source reader to prevent the
legacy Documents cache from creating files during inspection.

## Data Save and reopen

This milestone uses an explicit **separate editable workspace**. Its saved
source candidates are the actual edited declaration bytes, recorded in the
workspace's `legacy-overlay.json`. Original project and registered pack files
are read-only throughout this adapter. A new workspace must be disjoint from
each declared pack directory.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll inspect /path/to/project.cproj /path/to/new-workspace
```

Copy the returned `Revision` into REVISION below. The example IDs are from the
smoke project. Use the actual declared object and field in another fixture.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll save-scalar /path/to/project.cproj /path/to/new-workspace Fixture.App::Parent Count 9 REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll inspect /path/to/project.cproj /path/to/new-workspace
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll export-candidate /path/to/project.cproj /path/to/new-workspace Fixture.App::Parent
```

Save is limited to a directly declared existing general single primitive data
field (bool, int, long, float, double, string) on a project-owned object.
The original parser locates its scalar token. Only that token changes.
Candidate metadata is checked by the existing GUI-independent validators
without creating a target tool. Reopening re-proves that each candidate differs
only in allowed scalar tokens. Edits retain BOM, newline style, comments,
spacing, other fields and unmodified declarations. Unset/inherited overrides,
reference, enum, compound or array writes, schema definitions, and manifest
changes fail explicitly. Inherited values can be resolved for reads.

A cooperative single-writer workspace lease, expected snapshot revision, exact
source byte observation, fresh registry resolution and atomic sidecar
replacement protect the saved overlay. Exterior source changes invalidate the
workspace instead of silently rebasing. A generated candidate can be exported
for inspection, but the adapter does not apply it to original sources.
In-place source transactions and non-cooperative cross-process writes,
multi-file schema registration, permissions/metadata replication, and power-loss
recovery require a subsequent design and verification step.

## Explicit compile and Run

The compatibility compiler accepts one explicit existing function/provider,
whose signatures are synchronous `(long) -> long` with no inherited
implementation, imported function calls or additional structural bindings.
The provider must satisfy existing registered dependency and signature checks.
When the function declares its own provider, the requested provider must match.
The named target must be declared by the ProjectPack. Target-specific C# body
wins and common is consulted only when the target body is absent.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll compile /path/to/project.cproj /path/to/new-workspace Fixture.Library::Increment Fixture.Library::IncrementBody portable
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll run-from-object /path/to/project.cproj /path/to/new-workspace ARTIFACT_ID Fixture.App::Parent Count
```

Copy `Artifact.Artifact.Id` from the compile result as ARTIFACT_ID. The adapter
wraps the selected exact C# statements in the new core's fixed invocation
contract, retaining the implementation parameter name and authored diagnostic
source path. It calls the new Roslyn seam once; the old buildtarget tool
is inspected as metadata but never invoked. The compiled artifact receipt
records the function, provider, selected target, actual body target and body
hash. Run chooses the explicit artifact and supplies a current saved integral
scalar as its argument. It does not compile or rewrite data. Subsequent edits
can feed the same artifact different input. A failed compile leaves earlier
receipts available. Arbitrary C# code must be trusted; no sandbox is asserted.

The original long-only bridge does not support the general legacy entry signature `() -> int/void`, imports, Blueprint,
full module/nominal invocation and original build/package/link behavior are
outside this bridge. Source body edits are not part of this milestone, and
body bytes are re-read only at explicit compile. Ordinary metadata/Save
observations do not touch or execute body or build artifacts.

## Executable evidence

The Linux smoke fixture opens a `.cproj`, its legacy-extension ProjectPack
copy, two registered packs and all ten declarations. It tests direct scalar
edits, inherited effective values, byte-exact exported candidates, reopening,
stale and unsupported edit refusal, and explicit portable/common and
linux-targeted compilation/Run. It checks unchanged bytes for the entire
original source tree. It also rejects a sidecar edit that changed a comment
outside the permitted token scope. The project contains a non-existent
buildtarget tool, demonstrating that the adapter did not rely on legacy
tool execution.

Linux process/file tracing observed exactly three Roslyn compiler starts in the complete smoke (two successful target builds and one intentionally invalid body). A separate CLI scalar Save observed zero compiler starts and zero project artifact DLL reads. The original source tree remained byte-identical. The standalone ConsoleDemo smoke also passed.

Native Windows, generalized existing function compilation, authoring
directly back to the original files and integration with the old editor have
not been verified.

## Explicit one-file direct scalar Save (Linux)

The overlay interface remains read-only with respect to original sources.
The separate `DirectScalarSave.Save(source, owner, field, value, expectedRevision)`
API (and CLI below) explicitly updates one existing serialized primitive
literal in a project-owned registered object .celem. No schema, manifest,
other declaration or artifact is written. Missing/inherited-only values,
arrays, references, foreign packs, stale revisions and invalid types are
rejected; there is no broad save fallback.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll inspect-source PROJECT.cproj
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-save PROJECT.cproj Fixture.App::O0 Count 9 REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-smoke NEW_EMPTY_DIRECTORY
```

Use the inspected Revision, and after success use the returned Revision.
Strict UTF-8 (with or without BOM) is retained; the parsed literal location
is checked and the candidate is validated by the existing metadata reader.
The writer holds the existing source-transaction.lock convention exclusively
through validation, same-directory atomic rename, directory fsync and reopen.
It checks exact source bytes and selected file identity immediately before
replacement, and rejects linked/nonordinary targets, non-owner-writable files,
special permission bits and extended attributes rather than dropping metadata.
The staging file is flushed and ordinary ownership/mode must match. A no-op
does not replace the destination.

This is a cooperative writer protocol, not a filesystem compare-and-swap.
A non-cooperating writer can race the last check and rename, change a directory,
or edit immediately after verification; no protection against such concurrent
writers is claimed. Do not mix with uncoordinated source writers. A failure
before rename leaves declaration files unchanged; an error after rename is
reported separately as DirectSaveOutcomeException and must be inspected before
retrying. File and directory flushes are requested; power-loss durability and
native Windows direct-write support have not been tested. Windows direct Save
is explicitly blocked; the existing overlay/export remains available.

## Explicit typed direct C# function invocation

The original long-only `compile`, `run` and `run-from-object` commands and
their receipts remain unchanged. The additional `CompileTyped` / `RunTyped`
API supports direct synchronous legacy C# bodies with zero to 32 positional
parameters, by value, using bool, int, long, float, double, string, void
(return only), flat primitive information structs and named kind enums.
The function and provider must agree exactly on their signature (parameter
names may differ). A registered target and dependency-visible declarations
are required; target-specific body wins over common.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll compile-typed PROJECT.cproj WORKSPACE Qualified.Pack::Function Qualified.Pack::Body portable
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll run-typed PROJECT.cproj WORKSPACE ARTIFACT_ID '[2,3,"text",true]'
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll typed-smoke NEW_EMPTY_DIRECTORY
```

Copy Artifact.Id from the successful compile receipt. Arguments are an exact
JSON array in declaration order. Information structs accept an object with
exact declared field names and primitive values; kind enums accept the stable
member ID string (empty string denotes Unselected). Results use the same JSON
representation; void returns null. Numeric inputs must fit their declared
type, floating-point inputs must be finite, and strings must not be null.

For nominal signatures, the existing InformationStructs and InformationEnums
generators supply the actual legacy CLR type names, field types and stable
enum member mapping. The bridge compiles this selected value layout with the
body into one independent artifact, not the original shared pack-contract
assembly layout. No cross-artifact CLR object identity or original compiled
DLL ABI compatibility is promised. Arrays, ref/out, compound/nested
information, information reference handles, module interfaces, object
handles, imports, inheritance, async, execution branches and Blueprint are
explicitly outside this slice. No legacy buildtarget executable is invoked.

Only explicit compile reads authored body text and invokes Roslyn. Exact
generated source, qualified function/provider, selected target/body and
compiler fingerprint identify the cache receipt. Changing only one body
recompiles only that selected function, while another function or unchanged
target reuses its verified artifact. Failed compilation never replaces a
successful receipt; Run selects an explicit immutable artifact and checks its
hash and reflected signature. Source edits do not implicitly compile or run.
The existing overlay rejects declaration-source drift; it does not rebase
a workspace or migrate artifacts across changed declaration contracts.

Run loads from verified bytes in a collectible context and returns plain JSON,
not live CLR instances. This is trusted-code execution, not a sandbox; context
unloading is requested, not guaranteed for arbitrary user code. Source files
are not written by either operation. Windows native execution remains untested.

## Shared pack contracts and explicit imported function closures

The additional `CompileShared(function, target)` and `RunShared(closureId,
arguments)` API selects a **complete bounded executable closure**, not a
replacement for the existing typed or long-only APIs. The original legacy
Planner resolves the function's self-declared provider and the declared
imports; no provider is inferred from file names or registration alone.
A registered target is mandatory, and target-specific C# wins over common.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll compile-shared PROJECT.cproj WORKSPACE Qualified.Pack::Function portable
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll run-shared PROJECT.cproj WORKSPACE CLOSURE_ID '[{"Count":10,"Text":"keep"},"ready"]'
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll shared-smoke NEW_EMPTY_DIRECTORY
```

Copy Closure.Id from the successful compile result. The selected definitions
and public function interfaces are generated by the original
InformationStructs, InformationEnums, ModuleInterfaces and Generation code.
They are grouped by **owning pack** and compiled to one contract DLL per
selected pack, in dependency order. Each selected implementation is then
compiled independently against its contract dependencies. A separate
generated link assembly connects the exact planner bindings through
IImports, so authored `calls.Alias.Invoke(...)` invokes the other
implementation directly with CLR values, not JSON.

A Run creates one collectible assembly load context for the exact verified
closure. All its implementations resolve a shared nominal type from the
same owning assembly instance. JSON is only used at the outer entry boundary.
The smoke explicitly compares the reflected parameter Type objects of both
implementations and verifies that the generated Module interface belongs to
the same owning assembly and has the same Information and Kind method types.
It does not construct or transport a live Module instance from JSON.

The tested scope is direct synchronous self-provided functions, unscoped
declared imports without cycles, by-value primitive/flat Information/Kind
entry arguments and results. Scoped imports, inherited providers,
module-based provider selection, structural bindings, live module/object
handles, arrays, ref/out, general Blueprint profiles and flow metadata are outside this
slice. The selected contract subset is specific to a closure; a different
selection from the same pack may produce a different contract artifact.
There is no claim of global CLR identity across closures, full production
pack DLL compatibility, arbitrary C# dependency isolation or code sandboxing.

Cache receipts key the exact generated source, owning identity, compiler
fingerprint and referenced binary IDs/hashes. Body-only edits leave unchanged
contract and implementation artifacts reusable. A successful compile
publishes an exact closure receipt only after all binaries and source
observations are verified. A failed compilation or validation does not
replace prior receipts; partial files without receipts are not executable
closures. Run explicitly selects a receipt and validates every binary hash.
The scope is the existing overlay workspace: declaration drift is rejected,
not silently rebased. No source text is rewritten or automatically executed,
and no hot swap or persistence across a live invocation is claimed.

## Bound Module interface execution

The additional `CompileModule(owner, module, target)` and
`RunModule(closureId, function, arguments)` API materializes a concrete
generated C# class implementing the selected legacy Module interface.
The owner must be an existing declared object with an effective attachment
to the selected module, including an attachment inherited from its parent. The original Planner resolves each
required function using that exact owner scope. Explicit owner providers,
function providers, unique module defaults, and ambiguity/missing-provider
errors therefore retain the existing implementation-selection rules.
Other directly attached module requirements visited by the Planner remain
part of the selected dependency closure.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll compile-module PROJECT.cproj WORKSPACE Mod.App::Default Mod.Lib::Rules portable
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll run-module PROJECT.cproj WORKSPACE CLOSURE_ID Mod.Lib::Adjust '[{"Count":10,"Text":"keep"},"ready"]'
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll module-smoke NEW_EMPTY_DIRECTORY
```

The persisted closure identifies the owner, module, target, exact slot
function/provider IDs and argument/return contracts, and the verified
binary identities. Each invocation creates a concrete bound module instance
inside the explicit collectible load context, invokes the generated CLR
interface method and dispatches to the selected implementation through
the existing function contract. JSON conversion occurs only at the outer
slot boundary. Ordinary function-closure and module-closure execution APIs
cannot be interchanged. Returned receipt objects are detached from the
persisted in-memory state.

The module smoke covers actual flat Information/Kind input/output, two
slots and an authored import from one slot to another. It compares the
resolved provider IDs and failure codes to the existing Planner, verifies
that owner/function explicit providers win over defaults, unique defaults
run, conflicting/missing defaults and unavailable targets are rejected,
and a selected invalid target body does not fall back to common.
A body-only edit compiles the changed implementation and link, retaining
the shared contract and other implementation; unchanged closures reuse
all assemblies. Source body edits and failed compilation leave previously
successful closures runnable, including on restart.

For an additional compiler/runtime oracle, after producing a synthetic
module-smoke directory and building the repository's existing Release
legacy CLI and dotnet target, run:

```text
python LegacyDemo/module_legacy_oracle.py REPO_PATH MODULE_SMOKE_DIRECTORY NEW_ORACLE_DIRECTORY
```

This copies the synthetic fixture, invokes the unchanged legacy compiler
and executable using the real portable and Linux targets, and checks
the default/explicit/inherited/child-choice/cross-pack-child results: portable
27,110,27,110,27,27; Linux 27,210,27,210,27,27.

Current boundary: effective object attachment (including inheritance),
synchronous by-value supported slot contracts, schema uses only, no headless
scoped-import transport, no arbitrary live Module argument/return across JSON,
and no persistent object instance state. Existing Planner may resolve included
module requirements, but complex module-inheritance/include combinations are
not covered by this smoke. This is an explicit invocation adapter, not a
whole-project build, live swap or a general object-runtime implementation.
Native Windows is unverified.

## Inherited object attachments and typed reference reads

`CompileModule` resolves the object through the existing Registry.Effective
before consulting its module attachments. The selected attachment's original
declaration origin is retained for dependency validation. The Planner still
selects providers for the actual child owner; the parent does not become the
execution owner. Inherited explicit bindings, inherited default selection and
child explicit overrides match the original Planner and compiler. Nothing is
written or flattened into child declarations. Object schema uses are permitted
as validated metadata, but other object uses/containment remain outside this
execution slice.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll read-reference PROJECT.cproj WORKSPACE Mod.App::InheritedDefault Link
```

`ReadReference(owner, field)` returns the effective serialized single reference's
qualified target object ID, required schema ID and original datum owner
(`DatumOrigin`). The original SchemaContracts validator checks the effective
owner data, declared target dependency and applied/derived schema, including
schema inherited by the target object. It does not materialize a runtime object
reference handle, alter data, invoke a provider, or compile. Existing
`ReadScalar` may separately read a scalar from the returned target ID.

The smoke compares inherited default/explicit and child override choices,
valid direct and inherited references, cross-pack parent/target identities,
missing/cyclic inheritance and incorrect target kind/schema/identity against
legacy Planner and SchemaContracts. A separate valid copied fixture performs
an ordinary direct scalar Save on the referenced object and reopens the
reference without modifying source ancestry or unrelated files. The existing
overlay workspace's declaration-drift refusal is unchanged; the copied fixture
uses a fresh workspace after direct Save. No reference-write API, implicit
inherited-value materialization, persistent runtime object lifecycle or
cross-invocation reference identity has been introduced.

## Explicit final pack Build (original .NET ABI)

`LegacyFinalBuild.Build(source, target, expectedRevision)` is a separate
operation from `CompileTyped`, `CompileShared`, `CompileModule` and Save.
It accepts a saved ProjectPack on disk, not an overlay revision. Use a
disposable trusted project copy for experimentation. The selected target
must be the existing Confectory.Build.DotNet Portable or Linux declaration.
The adapter delegates selected C# and Blueprint bodies to the original Builder; Linux execution is verified.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll inspect-source PROJECT.cproj
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll build-final PROJECT.cproj portable REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll final-smoke NEW_EMPTY_DIRECTORY REPO/targets/dotnet/pack.cpack
```

The adapter pre-observes declared source and selected body/graph files with the original
Planner, holds the same cooperative source lease used by direct scalar Save,
then calls the original `Confectory.Core.Builder.Build` with desktop preview
generation disabled. The original Builder owns target fingerprinting,
content-addressed caches, reference assemblies, grouping, public linkage,
final link and packaging. The returned JSON report is the original report,
including `run`, `output`, `publicCatalog`, physical artifact mappings
and target invocation statistics. Build does not run the packaged entry.
An explicit caller may execute the reported command separately.

The original Builder puts generated files under the selected project's
`.confectory` directory. Saved declaration and body bytes are not rewritten.
This operation does not publish an overlay or flatten source: an overlay
revision is not a valid source revision. Declaration revision identifies
the saved metadata snapshot; explicit Build reads current selected body/graph
bytes and checks them again after the legacy build. Blueprint node selection,
ownership, missing inputs, typed lowering and compiler validation remain the
original BlueprintCompilation; the adapter rechecks its actual observation
receipt before acknowledging success. It is not a protection
against uncooperative source writers: a concurrent edit during compilation
can leave generated output/report files even when the adapter refuses the
result afterward. The original build's generated cache/workspace and tool
are trusted; this is not a filesystem transaction or sandbox.

The smoke uses two functions in one library pack and one consumer entry in
a separate project pack. The produced application contains precisely two
contract DLLs, two implementation pack DLLs and Confectory.App.dll for
this fixture, no deployed reference DLLs. Both selected library functions
share their physical owner pack DLL; an unselected missing body is not
compiled. The emitted catalog keeps the original ABI and actual physical
mapping. The entry is run through the real target command.

The measured invalidation layers are distinct:

| Action | Incremental typed compilations | Final contract / pack / link target calls |
| --- | ---: | ---: |
| Cold two-function compile, then explicit final Build | 2 | 2 / 2 / 1 |
| Unchanged repeat | 0 | 0 / 0 / 0 |
| One selected library body edit, explicit compile and Build | 1 | 0 / 1 / 1 |
| Ordinary direct data Save | 0 | 0 / 0 / 0 |
| Explicit final Build after that data edit | not requested | 0 / 0 / 1 |
| Selected public parameter rename, explicit final Build | not requested | 1 / 2 / 1 |

The zero-link warm result is the existing final-link reuse on this fixture,
not a guarantee that every target or every warm project can skip linking.
A failed final compilation leaves the previous successful report and outputs
runnable. Incremental artifacts are intentionally a separate cache and are
not promoted into the final pack build's ABI or cache.

The saved-source adapter forwards an explicit `modsEnabled` Boolean to
the final Builder. The default is false. The catalog exposes each linked
object's own `externalModInheritanceAllowed` opt-in independently of mode.
The [compile-time contract](../docs/MOD_EXTENSION_BOUNDARY.md) retains
`coreProvidesRuntimeModLoader: false` in both builds. No runtime external
inheritance, patching, policy enforcement or discovery is provided.

## Existing Blueprint execution through explicit final Build

The same `build-final` operation accepts existing `blueprint common
"feature.graph.json";` bodies. No new graph grammar, runtime scheduler,
editor representation, graph mutation or Undo path is introduced.
The original BlueprintCompilation and FeatureBlueprint perform selection,
typed validation, lowering, node source mapping and compilation through
the existing .NET build target. The adapter checks the published graph/node
input hashes and missing-node observations before acknowledging a result.
The existing cooperative-lock and non-cooperating writer limits still apply.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll blueprint-smoke NEW_EMPTY_DIRECTORY REPO/targets/dotnet/pack.cpack REPO/packs/object-model/pack.cpack
```

The smoke creates a trusted synthetic legacy-format project using the
existing property profile and private graph grammar. A typed bool branch
guards a composite that writes a real ObjectModel field, reads the field at
the reached property node and calls an ordinary imported C# int function.
A counted Read provider records actual getter execution. The false branch
receives a null object and succeeds without a Read or other composite side
effect; the true branch produces write, Read, C# call and typed return in
that order, on each invocation. Both the adapter and direct original
Builder produce the same executable output, build key and physical artifact
mapping. Graph and node bytes are not rewritten.

Malformed/cyclic graph, invalid typed exit and invalid node C# are refused
by the original lowering/compiler; a prior successful report and executable
remain usable. An ordinary data Save does not publish a build or compile;
a subsequent explicit final Build reuses implementation packs. The graph
node body change is admitted only on explicit Build, through the original
owning-pack invalidation.

The verified execution scope is synchronous acyclic branch/private composite,
structural property read, typed object/int/bool input, int output and a
declared C# function call. Other original Blueprint profiles and advanced
async, switch, ref/out, public execution-exit, native conversion and
property-set/ref combinations are delegated unchanged but not newly verified
by this slice. Unsupported original profiles/graphs are rejected by the
original target/compiler. The independent typed/module adapters do not lower graph bodies; the
shared function adapter supports the explicitly bounded synchronous call/composite slice below. Explicit graph/node source
editing and independent per-node compilation remain outside this headless
adapter; final Build does not run the entry automatically.

## Selected Blueprint compiler proof versus independently runnable closure

The original public `Builder.CompilePack(namespace, implementations)` accepts
a singleton implementation selection. It invokes the same internal
`BlueprintCompilation.Assemble`, typed lowering, generated implementation
source and original target compiler as final Build. The extended
`blueprint-smoke` exercises that seam without introducing a second graph
reader or interpreter. The selected Evaluate implementation is compiled
alone, while its imported function contracts are available. The declared
Double dependency is separately compiled as another singleton. Repetition
checks the original content-addressed cache; malformed graph, invalid typed
exit and invalid node C# must fail without changing the prior singleton
assembly. Changing only the graph node must compile only Evaluate and
reuse contracts and the independent Double artifact. Neither singleton
publishes a final executable.

This remains a compiler proof, not a standalone incremental execution API.
Both singletons in the same pack have the same CLR assembly identity
(`Pack_<namespace symbol>`), despite different bytes and cache paths.
The smoke checks that actual identity. The existing shared-execution
adapter instead generates unique content-addressed implementation assembly
names and a typed link with a different contract assembly selection.
The existing Blueprint assembler is internal to the original Builder
and its public CompilePack path does not export an independent lowered
source/observation/compiler-validation bundle. Combining pack singleton
DLLs or inserting them into a shared closure would not establish correct
CLR binding; the full Build continues to be the execution oracle.
General independent Blueprint closures require an explicit lowering
and proof boundary plus consistent contract/implementation identity and
linkage, not a copied graph assembler or renamed DLL. The bounded public
call/composite lowering seam described next does not need node file observations. No node-by-node
compile or new runtime is introduced here.

## Independently runnable synchronous call/composite Blueprint closure

The public pure `FeatureBlueprint.Execute(featureBlueprintAssemble)` seam
returns generated C# before emission. For the original `sync-acyclic-v1`
profile with call nodes, and the existing `sync-acyclic-nested-v1` profile
with private composites containing only supported call/composite nodes,
direct implementation and declared typed
unscoped imports, `CompileShared` now reuses that lowering and the existing
`Generation.ImplementationSource` wrapper. The adapter accepts no code
arbitrary node records, node helpers, general property profiles, ref/out composites, async,
public execution branches or advanced profiles. These exclusions mean
the internal Builder's node-file ownership and target-only node source
syntax checks are not bypassed. Those cases still require final Build.

The selected original .NET target is verified and its identity is checked
again before publication. Graph bytes, generator/body hash, target identity
and qualified feature ID augment the existing content-addressed Roslyn
implementation key (which already includes compiler, sources and contract
references). Each implementation is emitted under its own deterministic
CLR assembly name, not renamed afterward. All implementations in a selected
pack share the same contract assembly. The old pack-level final ABI is not
modified. Graph and imported declaration sources participate in LegacyRead's
existing before-publication byte verification; cooperative/noncooperative
writer limits remain unchanged. Linux trusted sources only.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll shared-blueprint-smoke NEW_EMPTY_DIRECTORY REPO/targets/dotnet/pack.cpack
```

This separate test constructs a same-pack Blueprint with two explicitly
ordered calls to a typed C# function. Cold compile invokes Roslyn four times
(one selected pack contract, two implementations and one link), repeated
compile zero, changing a graph call argument two (Blueprint and link),
and changing the C# dependency two (dependency and link). Both independent
implementation identities are read from emitted DLL metadata. The unrelated
final entry implementation is excluded from the shared closure. Explicit
Run produces the same ordered trace and typed result as the original final
Build; malformed graph and invalid dependency C# leave old closures usable,
including after reopen. A code node without an owned record is explicitly refused.
No live replacement, graph authoring, generalized node-source proof or
promotion of shared incremental binaries into the final pack cache is claimed.

The branch/composite regression uses the existing nested graph profile.
A C# predicate is invoked once; its false branch returns -1 without invoking
either function in the composite. The true branch invokes Step(5) then
Step(6), returning 7. Both traces match the original final executable.
Changing the nested second call argument to 20 yields 21 and rebuilds
only the graph implementation and link; the guard/Step DLLs and shared
contract are unchanged. Cold compile uses five Roslyn invocations,
warm zero. A cycle within the child graph is rejected by original lowering,
and an external code record inside a child is explicitly refused.
Old runnable closures retain their output and reopen correctly.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll shared-composite-smoke NEW_EMPTY_DIRECTORY REPO/targets/dotnet/pack.cpack
```

The admission check applies recursively (up to eight levels and 256 total
nodes); the original lowering, not the admission check, defines graph
execution, type checks and diagnostics. There is no automatic final Build
fallback, no new graph syntax and no general independent property/ObjectModel
ABI. The bounded scalar property session below is supported.

## Independent scalar ObjectModel property session

The shared function pipeline supports a bounded existing
`sync-acyclic-property-set-v1` graph with get/set nodes for single general
scalar fields and the prior call/branch/private composite subset. It uses
`RuntimeObjectContracts.ForGraph` and the existing FeatureBlueprint lowering,
including the exact owner, field ID and field contract hash. Graph and
property descriptor evidence augment the immutable implementation key.
The existing registry source observations are rechecked before publication.

An explicit C# session entry accepts ordinary primitive input, invokes the
registered original ObjectModel Create implementation, and passes the actual
CLR object into the graph. Read/Set/Access are the original registered
implementations, compiled as ordinary selected dependencies. No native
object instance is reconstructed by the JSON bridge. A selected function
closure involving Create may pass opaque object references internally;
string[]/object[] arguments are admitted only for the Create function.
The existing entry JSON boundary refuses object, object[] and string[]
values. The module API is unchanged. Authored session C# is trusted; no
sandbox, cross-session handles, instance lifetime or persistence protocol,
or live replacement is implied.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll shared-property-smoke NEW_EMPTY_DIRECTORY REPO/targets/dotnet/pack.cpack REPO/packs/object-model/pack.cpack
```

The test supplies null on the false branch, which succeeds without any
property operation. On the true branch an actual instance initialized to
10 is changed to 20, the read feeds the typed C# Step (return 40) and a
subsequent explicit Read in the same C# session observes 20. The final Build
oracle has the same trace; a separate invocation with different input proves
the instance is not a persisted declaration value. Wrong owner is refused
by the original runtime, stale field hash and cyclic graph by lowering.
Warm compile is zero; changing the set argument recompiles the graph and
link only, preserving previous runnable closures and selected dependency
DLLs. No automatic final Build fallback occurs. General external node source,
non-scalar/ref cells, arbitrary CLR object transport and advanced profiles
remain outside this slice.

## Selected authored C# node compilation

A direct project-owned Blueprint can now include an authored code leaf
with by-value primitive inputs and primitive or void return, including
inside a private composite. The existing graph grammar stores the body
in a separate schema-1 `.node.json` record (stable node ID, definition hash,
source). It is **not** a `.csbody` implementation body and the existing
DirectBodySave operation must not be used to rewrite it. The direct node text Save described below updates only this record
without graph authoring. The smoke initially creates its disposable record
using the existing format.

Ownership is conservatively proven before lowering: the selected graph
and node are direct unlinked project-owned files; scan registered raw body
variants and reject shared record paths or aliases to declarations,
manifests or implementation bodies. For authored graphs only, missing or
unreadable unrelated registered graph files block the proof. The node
record must be ordinary owner-writable with one link on Linux; helper
records, imported node sources, native context, ref/out and other advanced
profiles are excluded. LegacyRead verifies source bytes before publication.
No guarantee against noncooperating external writers is introduced.

The original FeatureBlueprint lowering validates record definition hashes,
and returns the exact generated node source payload. For authored graph
cache misses, the original .NET target receives that payload via
`compile-pack`, with the same unique content-addressed implementation
assembly name used by the shared pipeline, supplied **before** emission.
Original syntax, reserved-name and mapping checks therefore remain intact.
No extra node compiler or shadow C# parser is used. The shared contract and
all unrelated implementation binaries remain unchanged.

The extended `shared-composite-smoke` executes a composite containing a
typed ordinary call followed by authored C# (multiply its input by three).
The false branch executes only the predicate; the true branch returns 18
with the same trace as final Build. Zero compiler calls on warm reuse.
Changing only the node text to multiply by four returns 24 after an explicit
compile (implementation and link only); the old closure still returns 18.
Invalid C# and reserved identifiers fail only when explicitly compiled;
aliased node paths are refused and immutable old closures remain runnable.
The original target request count is exposed separately as
`TargetCompileRequests`: failed requests may reject before invoking Roslyn,
so `CompilerInvocations` includes direct Roslyn calls and successful target
compilations, not unobservable compiler launches inside failed requests.

## Direct authored Blueprint node text Save

`DirectNodeSave.Inspect(source, implementation, bodyTarget, node)` returns
the text and revision. `DirectNodeSave.Save(..., text, expectedRevision)`
replaces exactly one existing JSON string token. The node argument is the
existing stable private path (for example `box/second`), not a filesystem
path. The explicit body variant must be directly declared and project-owned;
there is no target fallback. The current node definition is independently
computed by the original pure `featureBlueprintNodes` operation without
passing authored source or invoking a compiler, and its hash must match
the record.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll inspect-node PROJECT.cproj Qualified::Implementation common box/second
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-node-save PROJECT.cproj Qualified::Implementation common box/second TEXT_FILE REVISION
```

The schema-1 envelope must contain exactly one each of schema, node,
definitionHash and source, with the existing expected types. Duplicate
properties (even escaped equivalents), malformed JSON, stale definition,
shared paths, cross-pack owners and unsupported records are refused.
UTF-8 JSON without BOM is the original compiler-compatible boundary.
The exact source string token is identified by byte offsets; all surrounding
bytes (including CRLF, whitespace and the original property spelling) are
retained. An unchanged decoded string is a byte-exact no-op.

The shared direct text-file transaction is used by both existing body Save
and node Save: same cooperative source lease, ordinary Linux file metadata
and one-link checks, staging, fsync, re-observation, atomic single-file
replacement and read-back verification. For the node, the observed
declarations, graph and other ownership inputs are included in the revision
and independently checked after replacement. No noncooperating-writer
or power-loss guarantee beyond the existing transaction is claimed.
An uncertain post-replacement acknowledgement requires fresh inspection,
not automatic retry.

Node Save performs no C# validation, compile, DLL load, Review or execution.
Syntactically invalid text remains saved and reopens; an explicit later
Compile can reject it while a prior artifact is still runnable. The
extended composite smoke verifies exact JSON token replacement, unrelated
source and compiled artifact bytes, stale revision, no-op, shared path,
duplicate property, cross-pack refusal, explicit failure and corrected
text Compile/Run. Graph topology/ports, node creation/deletion, helpers
and general authoring remain outside this operation.

## Explicit loaded-project read snapshot

The existing `LegacyWorkspace.ReadScalar` and `ReadReference` intentionally
call the full fresh LegacyRead path on every query: read all registered
declarations/pack manifests, parse them, verify source bytes and check the
workspace revision. The reference path also rechecks source bytes after
validation. That is unnecessary for a view of an already opened snapshot.

`LegacyLoadedProject.Open(projectPath)` instead captures one saved-source
model with the existing parser, registry, full declaration inventory and
byte verification. It has a fixed Source and Revision. `ReadObject(id)`
returns a detached selected-object projection with effective description,
parent, declared field kind/cardinality/type/origin, serialized value
presence, scalar/reference and datum origin. No missing values are invented,
and complex values are not yet transported by this projection.
`ReadScalar` and `ReadReference` reuse the captured registry and its
effective-declaration cache; reference and object projection use the existing
schema validator. These view queries never reopen or poll the disk; the
raw source reader is sealed after the initial load, so an accidental
unobserved input is refused. No mutable Element or Registry escapes.
Each instance has private state, including same-named IDs in other projects.

`Refresh()` returns a new snapshot from the same saved project, or throws
without altering the prior snapshot. Old views deliberately retain their
old revision and values. This is **not** an automatically current view, a
watcher, a transaction, a runtime object instance, or an overlay/draft view.
Existing overlay workspace, direct Save and explicit compilation APIs
continue to perform their original fresh-source validation and conflicts.
This new view is not connected to the legacy editor.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll loaded-read NEW_EMPTY_DIRECTORY 400 smoke
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll loaded-read NEW_EMPTY_DIRECTORY 400 before
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll loaded-read NEW_EMPTY_DIRECTORY 400 after
```

The 40/400-object synthetic fixture includes a registered library with
schema/reference target and an inherited object. Each benchmark performs
nine scalar-plus-reference query pairs against the actual GUI-free APIs.
Measure Open separately; the first selected lookup includes lazy effective
model construction/JIT. The smoke verifies field projection, detached
results, project isolation, explicit refresh including registered-pack
schema change, failed refresh retaining the original, and fresh Save
rejecting a stale snapshot revision. Measured on Linux .NET 10.0.401 (one process per mode, nine query
pairs, elapsed milliseconds; trace counts are from separate invocations):

| Objects | API | Open | First pair | Median pair | Source-file read opens incl. Open |
| --- | --- | ---: | ---: | ---: | ---: |
| 40 | Workspace fresh | 143.863 | 58.286 | 23.636 | 2,068 |
| 40 | Loaded | 124.457 | 29.712 | 0.007 | 88 |
| 400 | Workspace fresh | 180.019 | 229.199 | 219.873 | 18,988 |
| 400 | Loaded | 176.309 | 27.620 | 0.007 | 808 |

The loaded API parser counters at Open were 45/405; source reads and
parse counts do not increase after Open. Separate Linux syscall traces
confirmed no compiler process or project DLL open in either mode. These
are in-process timings, not UI performance; the tiny warm readings are
near timer resolution and depend on the environment.

Opening is still a full declaration
load. Refresh remains a full explicit load, and Save/Compile still
reobserve sources. No editor/window performance or physical storage latency
is claimed by this in-process benchmark.

## Publishing a loaded view from validated direct Save

`LegacyLoadedProject.SaveData(owner, field, value)` calls the same
`DirectDataSave` transaction with the snapshot's expected revision and
returns a receipt plus a **new** loaded view. It retains the current four
registry observations for changed data (baseline, candidate, fresh
pre-replace, final reopened source), and three for a no-op. The old snapshot
does not supply physical bytes, validation results or permissions for Save.
Only the final reopened registry whose exact projection matches the
accepted candidate is published. No-op publication uses the verified fresh
registry. Neither result contains candidate overlays; the raw reader is
sealed as in an ordinary opened saved snapshot.

Any source drift, including an unrelated registered element change, refuses
the stale expected revision. The caller can explicitly Refresh to inspect
the changed state and then submit a new request. Failed validation or
uncertain persistence never updates the old view. The same source lease,
permissions, atomic file replacement and post-replace verification remain
in effect. A successful published view describes the verified commit point,
not a guarantee that disk state will remain unchanged after acknowledgement.
The API returns observed source-read and parse counts and registry-load
counts for the transaction (not including separate low-level Capture calls).

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll loaded-save NEW_EMPTY_DIRECTORY 400 smoke
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll loaded-save NEW_EMPTY_DIRECTORY 400 reverse
```

The synthetic inherited object reads the newly committed scalar and
reference immediately; old objects retain their original revision and
value. The 40/400 smoke also checks reference validation, no-op,
cross-project isolation, unrelated bytes and stale external edits. The
paired/reverse benchmark alternates two changed saves of each type between
the former Save+Refresh and the new SaveData path. Six samples per mode,
Linux .NET 10.0.401:

| Objects | Path | Save + immediate selected query median ms | Save median ms | Separate refresh/publication remainder median ms |
| --- | --- | ---: | ---: | ---: |
| 40 | Save+Refresh | 45.50 | 38.47 | 6.92 |
| 40 | SaveData | 38.35 | 38.06 | 0.02 |
| 400 | Save+Refresh | 394.92 | 334.37 | 57.32 |
| 400 | SaveData | 362.47 | 360.37 | 0.02 |

The new publication includes only wrapping and sealing the result; its
small measured remainder is the caller-side dispatch after SaveData returns.
The transaction itself still incurs 396/3,636 source observations and
180/1,620 parses in these fixtures (40/400). The eliminated separate
refresh would have added 88/808 reads and 45/405 parses per save.
Timing fluctuates, especially at 400 objects: a separate noninterleaved run
showed worse total time despite removing refresh, so no consistent
whole-flow speedup is asserted from these samples. No Win32 or GUI
performance is claimed. Further work should address transaction
observation/validation cost without weakening its physical checks.

## Transaction-local exact parsing reuse on direct data Save

The four physical observations remain independent. On scalar/reference
object Save only, the first three may use the existing core
`ExactDocumentReadMemo`. It keys an element parse by canonical path and
exact independently observed bytes, copies mutable declarations, and
does not retain validation/ownership decisions. Each registry independently
loads manifests, registers all paths and performs the same semantic checks.
`LegacyRead` additionally revalidates exact registrations before its
existing full byte verification. Existing Linux file identity,
permissions, lease, candidate validation, fresh pre-replacement and
final physical checks are unchanged. The final reopened registry is
deliberately parsed without the memo: it is both an independent proof
and an immutable published view that must not retain the transaction
cache. No-op likewise publishes a freshly parsed final registry.
The memo is bounded by the existing implementation, and does not cross
transactions or projects. Schema Save does not opt in.

Profiled using the actual `loaded-save ... after` API, baseline and
candidate binaries both carrying the same counters, six mixed scalar/ref
saves per run in two opposite orders. Linux .NET 10.0.401:

| Objects | Run | Baseline whole ms | Memo whole ms |
| --- | --- | ---: | ---: |
| 40 | 1 | 39.04 | 36.12 |
| 40 | 2 | 39.28 | 40.63 |
| 400 | 1 | 423.95 | 364.39 |
| 400 | 2 | 437.84 | 343.35 |

Each changed Save retains four registry loads and 396/3,636 raw-source
observations (40/400). Element/manifest parser counts fall from 180 to 97
and 1,620 to 817 respectively. The remaining exact registry observation
stage includes parsing, path resolution, snapshot construction, hashing
and I/O; it is not a pure parser timer. For 400 objects, its paired medians
were 377.19 → 316.61 and 367.76 → 314.79 ms. Physical raw-reader medians
were 61.63 → 61.89 and 64.65 → 57.47 ms; counts remain unchanged.
The separate candidate validation interval was 35.75 → 17.70 and
42.74 → 19.94 ms (includes its final byte reread; the exact memo also
uses the existing detached element copy implementation instead of JSON
clone). These intervals overlap in the physical-reader counter, and
are not additive categories. No validation was omitted.
Publication remains a sub-millisecond remainder. Small-project timing
is effectively mixed; the reproducible gain is the 400-object scope.
The full observation/ownership path still dominates and remains the next
bottleneck; no timestamp or watcher shortcuts are introduced.

Regression includes changed registered schema (new long type accepted
only with new revision), dependency expectation, manifest target and
target declaration, external unrelated edits, invalid typed references,
old immutable views, different project with identical IDs, no-op and
direct source Save conflict/protection tests.

## Intermediate physical equivalence checkpoint

Changed single-object data Save now uses a bounded existing-registration
proof at the **pre-replacement intermediate checkpoint only**. The
initial registry and candidate still materialize independently, and the
final post-replacement registry still materializes and parses independently.
The original revision must already match; no old published view supplies
authority. For no-op, schema Save, more than 2,048 declared locators, or
an inventory whose exact original source set does not match its registered
manifests and elements, use the full existing registry path instead.

The proof reads the project manifest and all registered pack manifests
as exact bytes before following their previously parsed locators. It
re-resolves every pack registration and declaration's owned path,
checks the canonical path against the original observed inventory, and
performs the same Linux regular-file snapshot read on every source,
including size limits and fd/path identity checks. It refuses changed
bytes or redirected paths, even if alternate files contain equal bytes.
The existing Registry exact registration proof performs a fresh
independent locator recheck (complete within the 2,048 bound), followed
by the original second full physical read and byte comparison.
No path evidence is retained between those two passes, and no timestamps,
watchers or validation-result heuristics are used. The destination's
fresh ownership check and exact Capture identity/metadata/bytes check,
lease, staged fsync, replacement and final projection check remain
unchanged. Changed inputs fail closed; no automatic rebase or retry.

The physical proof is tested directly between initial load and the
intermediate checkpoint, with object, schema, project manifest/dependency,
registered pack manifest and same-byte symlink redirection changes. The
actual loaded Save API tests also verify stale inputs, prior view retention,
reference validation, no-op, project isolation and fresh final publication.

The paired/reversed synthetic benchmark uses six mixed scalar/reference
saves per process, Linux .NET 10.0.401. The final candidate retains
396/3,636 raw-source reads per changed Save (40/400), but constructs three
full registries plus one equivalence checkpoint instead of four. Parsed
manifest/element counts become 94/814 rather than 97/817; the gain is
mainly avoided reconstruction and redundant semantic representation,
not parse reuse. Whole Save + immediate inherited object query medians:

| Objects | Run | Full intermediate registry ms | Equivalence ms |
| --- | ---: | ---: | ---: |
| 40 | 1 | 39.08 | 32.46 |
| 40 | 2 | 36.48 | 32.92 |
| 400 | 1 | 366.92 | 321.66 |
| 400 | 2 | 373.24 | 379.03 |
| 400 | 3 | 363.30 | 321.25 |
| 400 | 4 | 367.82 | 307.25 |

Pooled medians are 36.92 → 32.46 ms and 363.30 → 329.95 ms.
One 400-object comparison increased by about 1.6%; timing variability
remains. The physical read calls do not decrease and the final independent
check remains the primary publication boundary. No stronger guarantee
against noncooperating writers or power loss is claimed.

## Scoped direct reference replacement and explicit local data insertion

`DirectDataSave.Save(source, owner, field, value, expectedRevision)` extends
the direct single-file transaction without changing the existing
`DirectScalarSave` API or the scalar-only overlay. Its result carries the
same owner/field, changed flag, byte hashes and new source revision.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-data-save PROJECT.cproj Data.App::Child Link '{"$ref":"Data.App::LocalChild"}' REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-data-save PROJECT.cproj Data.App::Child Count 9 REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-data-smoke NEW_EMPTY_DIRECTORY
```

The target must be one project-owned, registered object declaration. The
field must already exist unambiguously in its effective schema and be a
single primitive (bool, int, long, float, double, string) or single typed
object reference. The existing SchemaContracts transport and validator
define the reference ID, direct dependency origin, required schema and
derived-schema compatibility. A reference is stored as the existing
qualified identifier syntax, not as JSON or a string literal.

When a local value exists the exact primitive/reference literal alone is
replaced. When absent, exactly one explicit local data declaration is
inserted before the outer object closing brace (using the adjacent line
ending and indentation or inline spacing). Strings, line comments and
nested compound braces are distinguished; all original bytes outside the
insertion or replacement, including BOM and formatting, remain unchanged.
The parser reopens the candidate, checks the selected local value and all
other direct values, and the existing full RegistryValidation proves
effective schema/inheritance/reference semantics without compilation.

An explicitly requested inherited override or previously unset/default
field is allowed; inheritance, schema defaults and other pending values
are never silently materialized. The request uses the saved source revision,
not an overlay revision. A separate overlay remains byte-identical and
becomes stale after the direct source change; it is not consolidated or
discarded. There is no automatic schema creation, implicit element
registration, deletion/unset operation, enum/array/compound/function field
edit or reference runtime lifecycle change.

This uses the unchanged Linux direct-write lease, ownership/permissions,
stale-source recheck, atomic replacement, reopen and post-replacement
uncertainty behavior described above. Windows and non-cooperating writers
remain unsupported. The smoke covers exact UTF-8 BOM/CRLF/comment/inline
bytes, derived and foreign targets, inherited and unset fields, unrelated
source and pending overlay preservation, wrong/missing/undeclared targets,
ambiguity, foreign ownership and stale/lease refusal.

## Explicit named-schema primitive field addition

`DirectSchemaSave.AddField(source, schema, field, primitiveType,
expectedRevision)` adds one declaration to an existing project-owned
named schema. It uses the same Linux direct single-file transaction,
cooperative lease, exact source revision, ownership/mode checks, atomic
replacement and reopen as direct data Save. The scalar-only persisted
overlay remains unchanged; the schema candidate is ephemeral and restricted
to one registered schema file.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-schema-add PROJECT.cproj Schema.App::Stats Bonus long REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-schema-smoke NEW_EMPTY_DIRECTORY REPO/targets/dotnet/pack.cpack
```

The author explicitly names the schema, new field and primitive type
(bool, int, long, float, double or string), and supplies the current saved
source revision. This operation adds only `field NAME single general TYPE;`
using the existing parser and field-authoring grammar, with the existing
InformationStructs member-name boundary. It refuses existing effective
fields, descendant same-name declarations or CLR type-name collision,
foreign ownership, unsupported types and any new global consumer ambiguity.
Both baseline and candidate declaration metadata must validate. It does not
invent a schema, default value, object data, new registration or migration.
The new statement alone is inserted; original BOM, line endings, comments
and bytes outside the insertion remain unchanged. Inherited consumers keep
their original declarations and effective previous values; the added field
can be saved explicitly via DirectDataSave when wanted.

Removal is deliberately unsupported, including a field with no currently
serialized object value. Metadata cannot prove the absent use of a public
field in opaque authored C#, reflection, external consumers or runtime
contracts, and this operation cannot delete values or rewrite consumers.
`direct-schema-remove` rejects rather than pretending an absence of
serialized values is sufficient proof.

The smoke builds a synthetic schema used by a generated Information struct
and two inherited consumers, then edits only the named schema and saves one
new local value. It checks source bytes, separate pending draft preservation,
stale revision/lease, duplicate/inherited/descendant/ambiguity rejection,
and no automatic build or execution. The real original final Build is
invoked separately and its entry observes the new field in the generated
CLR contract; the old successful packaged executable still observes the
old shape. No compiler or project DLL access occurs during the edits.
Windows native direct writes, removals, schema/object creation, multi-file
transactions and consumer migration remain outside this slice.

## Explicit existing C# body text Save

`DirectBodySave.Inspect(source, implementation, bodyTarget)` returns the
exact existing C# text, BOM flag, hash and body-specific revision.
`DirectBodySave.Save(source, implementation, bodyTarget, text,
expectedRevision)` replaces only the selected existing `.csbody` file.
The legacy .celem implementation declaration stores the body locator, not
the C# text itself; neither the locator nor any other declaration is rewritten.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll inspect-body PROJECT.cproj Body.App::FirstBody common
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-body-save PROJECT.cproj Body.App::FirstBody common NEW_UTF8_TEXT_FILE BODY_REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll direct-body-smoke NEW_EMPTY_DIRECTORY
```

The body target is the actual declared variant (e.g. common or linux), not
a requested build target with implicit fallback. Only a directly declared,
project-owned, unlinked, existing .csbody file is accepted. Registered
declaration aliases, multiple effective implementation/variant users and
observed Blueprint node source aliases are refused. Graph source ownership
must be readable/provable where an existing graph is registered.
The revision binds the current declaration snapshot, implementation,
variant, resolved path and exact body bytes. A different independent body
text is not a change to this body revision. Linux cooperative lease, exact
file identity, mode/ownership, staged atomic replacement and post-write
reopen checks retain the direct data Save boundary; noncooperating writers
and Windows native writes remain unsupported.

Save accepts strict UTF-8 representable text, excluding NUL and an embedded
leading BOM; the existing BOM is retained. The supplied text (including
line endings) is stored exactly. No C# syntax or semantic validation,
compilation, dynamic load, artifact selection or execution is performed.
Invalid C# can therefore be saved and reopened as text. An explicit subsequent
compile reports its own diagnostics and retains earlier executable receipts;
a later valid body can be separately compiled and explicitly run. Other
body/target artifacts and independent data overlays remain unchanged.
The existing source declaration metadata revision does not include body bytes,
so an unrelated data overlay remains valid following a body-only Save.

Creation/deletion, inherited/shared body rewrites, Blueprint-node editing,
source-body overlay merge/rebase and inline container conversion are outside
this narrow operation.

## Explicit object creation in a new staged project copy

`CopyObjectCreate.Create(source, destination, name, schema,
expectedRevision)` creates one named object in a new independent source
directory, not in the original project. The existing FileStream Commit/
CommitPlan supports cooperative optimistic batch writes and attempted
rollback, but its documented crash boundary is not a durable two-file
transaction. DurableLocalDataExchange is an experimental existing-file
single-exchange primitive, not a manifest-plus-new-file transaction.
Neither is treated as a safe in-place element creation mechanism here.

```text
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll create-object-copy ORIGINAL.cproj NEW_DIRECTORY NewObject Create.App::Settings REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll create-object-copy ORIGINAL.cproj NEW_DIRECTORY Bare - REVISION
dotnet LegacyDemo/bin/Release/net10.0/LegacyDemo.dll create-object-smoke NEW_EMPTY_DIRECTORY
```

Both creation invocations require the current declaration REVISION after
the schema argument (use `-` for no schema). The source and destination
must be disjoint unlinked directories; the destination must not exist and
its parent must exist. The local name is an explicit simple legacy ID.
The optional schema is an existing dependency-visible qualified schema
ID, not a request to create a schema. The new file is NAME.celem at the
copied project root; both registered ID and unregistered filename
collisions are refused.

The copy is intentionally a self-contained relocatable **source** copy.
All registered pack manifests/elements must reside in the source tree;
absolute or parent-traversing registrations, element/body/tool locators
are rejected. Source symlinks are rejected. Generated/VCS metadata,
bin/obj directories and DLL/EXE/PDB/APK files are excluded as with the
original source-copy convention (VCS/metadata marker files are also
excluded). No target installation or generated build artifact is copied.
A source-only copy may require its tool installation before explicit Build.
Opaque authored code and graph contents are copied byte-for-byte, not
rewritten or proven relocatable at execution time; this is declaration
creation, not a complete build/package migration.
Source bytes are preserved, not original ownership or filesystem metadata.
The source declaration revision is checked; all copied source bytes,
including body files, are observed at Create time and rechecked before
publication. No source lease is created in or written to the original
project. Noncooperating edits racing those observations are not a
filesystem snapshot guarantee; the original is never modified.

The private sibling staging directory is created exclusively. It receives
unchanged source files and the new object first, then the exact manifest
insertion. The existing parser, registry, semantic validator and relocated
inventory proof run on the complete copy. After rechecking source bytes,
a Linux renameat2 NOREPLACE publishes the directory as one operation, with
directory flushes. No destination or existing source file is replaced.
If publication succeeds but acknowledgement fails, inspect the destination
rather than retrying automatically. A process interruption before publish
may leave a private .pending sibling; it is not returned as a project
and a later Create never adopts or deletes unknown stages. There is no
in-place recovery journal or power-loss guarantee.

The smoke verifies original and unrelated copied source bytes, manifest
BOM/trivia, schema and bare creation, reopened field editing, collisions,
stale source, permissions and preservation of an unrelated abandoned
stage. No compile, DLL load, automatic schema creation, destructive deletion,
or in-place registration is introduced. Windows remains unverified.

## Why in-place creation remains deferred

The manifest is the logical registration boundary: the existing Registry
and LegacyWorkspace inspection enumerate registered declarations, not every
.celem file found on disk. A manifest-last protocol can therefore leave an
unregistered payload without exposing it as a registered object.

That fact alone is insufficient for a crash-recoverable shared-project
writer. The existing FileStream CommitPlan acquires the same
`.confectory/source-transaction.lock` as the new headless direct writers.
It performs optimistic byte checks and rollback during its own process
lifetime, but it has no startup pending-creation journal check. The existing
DurableLocalDataExchange guards one already-existing .celem exchange, not
a new payload plus a project manifest. A headless-only pending-marker check
could block newly updated headless writers, but would not block the existing
lease-participating FileStream writers. No change to those legacy writers is
authorized in this slice.

A reproducible synthetic boundary probe builds the unchanged FileStream
CommitPlan with the original .NET target. A separate child acquires the
shared lease, fsyncs simulated pending evidence and an unregistered payload,
then is terminated with SIGKILL before any registration. The headless reader
does not include the payload. While the lease is held, the existing writer
does not change the manifest; after SIGKILL it acquires the lease and commits
an unrelated manifest edit, leaving the simulated pending evidence and
payload unchanged. This demonstrates the missing cross-process recovery
obligation, not a bug in an existing creation journal (none is implemented).
It is not evidence that a separately isolated fully recovery-aware headless
protocol would be impossible. It shows why the existing shared-project
writer boundary cannot presently be claimed as such a protocol.

```text
CONFECTORY_DOTNET=/absolute/path/to/dotnet python probes/creation_recovery_boundary.py REPO_PATH NEW_EVIDENCE_DIRECTORY
```

The probe requires built LegacyDemo and the original .NET target in REPO_PATH
and a trusted synthetic Linux environment. Its simulated marker is only test
evidence, not a production format or new recovery contract.

No partial in-place creator, automatic orphan deletion, journal recovery,
or power-loss guarantee is shipped. The independently published source-copy
creation API remains the supported path until all relevant shared-project
writers can enforce an agreed recovery/blocking protocol. The process-kill
probe does not simulate OS power loss or guarantee noncooperating writer
isolation.
