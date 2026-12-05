# Core requirements and current evidence

Source baseline: e1a1fa48. The main specifications used for this slice are
[FORMAT](../docs/FORMAT.md), [requirement/test map](../docs/REQUIREMENT_TEST_MAP.md),
[pack DLL boundaries](../docs/PACK_DLL_BOUNDARIES.md),
[information structs](../docs/V666_INFORMATION_STRUCTS.md),
[module CLR contracts](../docs/V666_MODULE_NOMINAL.md),
[mod extension boundary](../docs/MOD_EXTENSION_BOUNDARY.md), and the recently
clarified separation of owner Save, explicit compile and execution.

| Requirement | Status | Implemented and exercised in the new core | Pending / limitations |
| --- | --- | --- | --- |
| CORE01, DECL01 | Partial | Persisted pack declarations, version, project selection, entry, explicit provider/target. Explicit typed legacy invocation supports `() -> int/void`. Explicit final Build uses the original Builder and entry command, including existing Blueprint lowering. | The independent format remains JSON; optional LegacyFormat adapter reads actual structure syntax, project/pack distinction and registration paths. Scoped direct primitive/reference, named-schema field additions and existing C# body text Save on Linux are supported; full native-source write-back is deferred. Automatic execution on Save remains intentionally unsupported. |
| ID01, LINK01 | Partial | Qualified element IDs, namespace uniqueness, duplicate ID rejection, direct dependency/version checks, provider-function identity and target checks. Same local function ID in two namespaces runs independently. | Complete resolver, all legacy kinds, locator/path validation, version-compatibility warnings (this slice requires exact version or `*`). |
| CONTRACT01/02, nominal types | Partial | Separate selected nominal/function contract DLL per owning pack in the compiled closure. Distinct information structs for equal shapes, long-based kind enum, module interface accepting nominal input, function-specific interface extends fixed typed ABI. Actual compiled implementation invokes the module interface. Typed legacy direct C# invocation supports zero/multiple by-value primitive parameters/results, flat information structs and kind enums using existing generators. Shared legacy closures compile selected nominal and function contracts by owning pack, and actual imported CLR calls share those types. Blueprint final Build is separate from the incremental typed ABI. | Full ref/out/array contracts, contract-only check without provider, automatic info value transport from typed named objects, compound information, general generated imports, reference DLLs. |
| MODULE01/02, INHERIT01, CYCLE01 | Partial | Nominal module interface with typed methods; explicit provider selection. Cross-pack contract-generation dependency cycles rejected. Bound legacy Module instances dispatch real CLR methods through Planner-selected slots on a direct or inherited object scope (including cross-pack parent). Explicit owner and function providers, inherited overrides, unique defaults and conflicting/missing defaults match legacy selection. Typed single object references resolve via effective schema and datum origin, including derived target schema; missing/wrong target and inheritance cycle diagnostics match legacy validation. | Structural/complex provider closures, explicit scoped imports in the headless execution route, module instance transport into authored entry functions, live runtime reference handles, collection/compound reference mutation and containment. Category/navigation independent from inheritance remains a requirement. |
| TARGET01, TOOL01 | Working (portable/Linux); broader targets partial | Target-specific body wins, missing target body falls back to common, missing both rejected, invalid selected body never falls back. Real Roslyn compiler with fingerprint and diagnostics. The legacy final adapter invokes the original .NET portable/Linux target protocol and reports its package/entry command. | Other target tools and native runtime platforms remain deferred. Windows-labelled selection is metadata only until native validation. |
| GRAPH01, VERSION01 | Partial | Walk explicit nominal uses and their method-signature closure. Registered namespace without dependency is rejected. Shared legacy closure uses real Planner bindings for direct self-provided functions and unscoped imports. | Full entry usage/call graph, always-include, version conflict/warning model and general provider resolution. Raw C# is trusted; compiler refs include transitive contract closure and do not enforce direct dependency policy against arbitrary C# type references. |
| LOCAL01–03, CACHE01 | Partial | Exact source/body target/contract pack/build-tool keys and integrity checks. Warm compile 0, data edit 0, provider body edit rebuilds one implementation, changed information shape rebuilds its contract pack, dependent module contract pack and implementation. Corrupt implementation is rejected before load and rebuilt on explicit compile. Typed legacy artifact receipts reuse exact selected body and layout, with old successful artifacts retained. Shared closure body-only changes rebuild just the changed implementation plus link, and retain old closures. Explicit legacy final Build uses the original pack grouping, reference assemblies, public linkage and target cache. It is separate from incremental per-function artifacts; the independent JSON/typed ABI is not a production pack artifact. Selected existing Blueprint graph and node records use the original Builder/compiler proof and pack invalidation; tested branch/composite, node-time property read, typed C# call and prior output retention. | General Blueprint function and independent node compile beyond synchronous call/composite closures, general target coverage, promotion of incremental artifacts into final cache and cross-ABI compatibility remain deferred. |
| Owner Save, reopen | Working (scoped Linux data) | Typed shared and instance-private fields, per-owner same-name different-type values; ordinary value/definition/source Save zero compiler and dynamic artifact loads. CAS revision and single writer, persisted data and receipts reopened without load. Linux direct data Save replaces an existing primitive/reference token or inserts one explicit local value into an existing effective single primitive/reference schema field. Exact revision, cooperative source lock, validated atomic replacement and reopen are tested. Existing owned C# body variants have a separate exact body revision and direct UTF-8 text-only Save, including invalid C#; explicit compile/run remain independent. Object creation in a new validated self-contained source copy registers and creates one object without altering original source. | The opt-in approved revision overlay also exposes dynamically added int/string/bool fields for subsequent edits and explicit reconstruction, including eligible imported local shared primitive schemas with explicit local leaf consumers, alongside independently owned schema/object pairs. Imported shared additions are one target-only journal transaction, replayable and reconstructed by explicit Build; original source is read-only. Eligible imported local shared-schema objects also support grouped deletion/Undo under a closed reference proof; uncertain dependency graphs remain refused. Noncooperative writers and Windows direct Save are unsupported. In-place schema/object creation, field removal and migration, general multi-file source transactions, Undo and power-loss recovery remain deferred. |
| SCOPE01 | Working (core isolation); integration deferred | Separate GUI/network-free API library; precompiled behavior pack is independent and consumes two instance snapshots. Both compile and execution explicit. | Existing editor migration and production adapter. |
| META01/MOD01–06 | Partial; policy unsettled | Versioned per-artifact catalog lists function/provider IDs, generated contract type/assembly maps, selected target and body, `CoreProvidesRuntimeModLoader=false`. Legacy final catalog retains `coreProvidesRuntimeModLoader=false`. | Serialized mod-enabled/disabled mode and object-specific external-mod inheritance policy are not yet defined in legacy grammar. Those requirements, optional main-game DLL references, loader ABI, security, conflict and activation mechanics. No runtime mod loader implemented. |
| Windows native verification | Deferred / unverified | Linux execution and direct-write tests; Windows-labelled managed target selection is not Windows execution. | Native Windows runtime and safe direct atomic Save/coordination. |
| Scoped schema / element mutation | Working (named primitive field addition and staged-copy object creation on Linux); broader scope partial/deferred | Existing field/instance definition operations in the independent format. Explicit legacy named-schema addition preserves consumers, inherits through effective schema and uses one atomic file transaction, no compiler. Explicit final Build verifies changed CLR Information shape. Object creation into an independent source copy publishes a complete validated manifest plus object together with Linux no-replace directory rename. | The approved revision overlay supports repeated field additions with stable field targets, atomic definition/initial values and explicit Build reconstruction; a separate approved mode creates local objects from one unchanged eligible existing primitive schema, with atomic initial fields, stable editable field identities and confirmed-revision Build/Run. A further scoped mode creates a new local schema and its first object atomically, claims both declaration IDs, and supports repeated independent pairs and typed ordinary edits. Confirmed overlay-created schemas can be reused by additional local objects, and new primitive fields can be added atomically with one explicit initial value per verified local consumer, including shared overlay-created schemas. The same field-add command also admits proven existing local shared schemas with at least two exclusively local, direct leaf consumers, complete explicit primitive values, and no uncertain nominal/inheritance dependencies; confirmed added values remain editable after restart and explicit Build uses intact original declarations plus the journal. This imported subset supports addition and, for a closed reference-proof project with no incoming semantic references, object deletion and grouped Undo. External/inherited declarations and unsupported type evolution remain refused. Overlay-created primitive fields can be removed and restored atomically only in a closed reference-proof scope (literal-return-only immutable C#; no Blueprint or external project pack). The same closed proof now admits repeated overlay-created object deletion and grouped Undo with stable declaration identity, exact archived values and active schema consumer index. Closed-reference imported shared-schema objects can be removed/restored with the same journal archive and active index; explicit reconstruction omits/restores original registration, source and matching always directives in the private build tree. Unknown/authored references, unproven imported declaration deletion, rename/type migration and broader grouped Undo remain rejected. In-place legacy schema/element creation remains blocked at the shared writer/recovery boundary (see creation recovery probe); rename/delete, registration and multi-file atomic transactions remain deferred; no automatic schema creation. |
| Standalone Blueprint incremental compile | Partial (runnable call/composite/scalar property/authored node closure) | Original public FeatureBlueprint lowering and Generation produce accepted C# before emission. CompileShared compiles selected synchronous call/branch/private-composite graph and same-pack C# dependency into unique implementation DLLs sharing one pack contract; explicit Run matches final Build, unchanged compile 0, graph-node/dependency edits rebuild affected binary plus link; failures preserve old closure. Nested branch traces match final Build, untaken composite makes no Step calls. Existing ObjectModel Create/Set/Read/Access execute a single general scalar field in an explicit primitive-input session; runtime wrong owner and stale graph hash are refused. Direct owned scalar C# node records compile via original target node validation in a unique shared implementation DLL; untaken composite, warm cache, invalid C# and prior closure retention verified. DirectNodeSave replaces one existing owned JSON source token, preserving all other bytes; no compilation or activation on Save. | General node source records, general property/ObjectModel transport and advanced profiles require original final Build; independent graph editing, standalone node compile and full lowering/observation boundary remain deferred. |
| Mod behavior specification | Partial / unspecified policy | Settled: namespace-qualified linkage, separated future loader responsibilities, no active core loader, and intent for enabled/disabled mode plus object-specific external inheritance opt-in. | Serialized mode/opt-in syntax, defaults beyond no implicit grant, external mod identity/policy enforcement, loader/activation mechanics are not settled or implemented. |
| Loaded declaration read session | Partial | LegacyLoadedProject holds an explicit saved-source revision, selected effective object/field/reference reads reuse the loaded registry with no new source reads/parses, explicit refresh returns a new isolated snapshot. SaveData publishes the existing verified post-save registry without an additional reload, retaining stale-source conflicts and prior snapshot. Exact transaction-local declaration parse reuse on object data Save leaves all physical checks and final independent parse intact. A bounded intermediate equivalence proof retains two full byte observations and registration checks without rebuilding a redundant semantic registry. | Overlay view integration, incremental refresh of external changes, complex value projection and native Windows verification; existing Save/Compile freshness checks unchanged. |
| Approved nominal type catalog and existing Kind value edit | Partial | Native enum/Kind and Module declarations admitted; exact existing enum-generator member identities/int32 map and generated CLR enum type, Information value/reference distinct generated struct identities, and canonical Module interface method descriptors. One local direct leaf object's existing single mapped enum field is an independent stable-ID journal target with local/registered Kind membership, no compiler/DLL/source IO on Save; explicit reconstruction validates the exact literal and original registry. Actual Build/Run consumes edited values across two distinct C# enum contracts (23 + 17 = 40) and verifies separate reference/value structs and Module interface CLR identity. Conflict/stale/restart and read-only boundaries tested. | No enum definition or inherited/collection/unsupported enum edits, nominal schema creation, live Information-reference or Module-binding mutation, live nominal binding lifetimes, arbitrary nominal Blueprint authoring, or native Windows execution. Exact nominal Blueprint call/return binding is described below. Unmapped older enum profile remains read-only. |
| Approved Blueprint structural editing | Partial | Existing selected registered serial compound removal/grouped Undo; approved authored child text Save; fixed root serial-edge insertion of one new parameterless void code cell per admitted position, stable target and separate code target in a single journal commit, client-local conflict resolution and replay. Explicit native Build reconstructs graph and node record with exact source approval. Repeated single-revision deletion/Undo for inserted and eligible original nonadjacent root serial void cells retains latest body; source/presence and incident slots have versioned target-only overlap checks. Two independent insertion positions and explicit Build/Run after replay are tested. Integrated admission indexes each eligible locally owned implementation separately, with namespaced node/edge identities, per-graph structural revisions, and verified independent edits, deletion/Undo, replay and actual Build of two graphs with coincident local IDs. Created typed Blueprint functions join that same index at confirmation; dynamic indexed invariant root serial split edges (within the native 256-node bound), individual presence and one retained serial group removal/Undo preserve the mandatory result and typed bindings. More than four cells, distinct same-graph positions, stale edge basis/Undo and imported split-edge insertion are verified. Two created graphs, restart and actual Build/Run are verified. Native compound creation on an eligible qualified serial edge uses the same slot target and a three-target confirmed receipt, with two ordered editable void children, qualified inner serial insertion positions, independent sibling edits, target-only group/child conflicts, and single group removal/Undo retaining confirmed descendant bodies and edges across restart and native Build/Run. Recursive generated compounds use the existing private graph depth budget and qualified edge/ancestor index; two levels, innermost insert/edit, ancestor presence conflicts, and subtree Undo are verified. Native call-cell insertion uses the admitted local/dependency or newly confirmed function contract, canonical typed int/bool/string constants or exact root inputs, primitive/void result descriptor, one journal marker and canonical imports reconstructed only during approved Build. Local and registered-pack execution, nested private call, independent edge merge, invalid bindings, restart and group lifecycle verified. Independent versioned call arguments and the generated root return use same-frame exact-type earlier return, constant or eligible root input bindings; native validation, potential dependency target-only conflict routing, actual orphan refusal, grouped lifecycle, private/root execution chains and restart are verified. Canonical registered nominal types extend exact call/return bindings; mapped Kind member cells use the generated enum return and immutable native source, exact prior/root Information reference and Module interface bindings pass already typed inputs/outputs, imported serial nominal return, incompatible same-shape refusal, restart and actual CLR Build/Run verified. | General graph edits, existing imported call graph admission and arbitrary imported exits, arbitrary typed cells/ports, branching or multiple outputs, complex binding and numeric promotion, removal of adjacent or referenced original cells, slot reuse and native Windows verification remain deferred. |
| Approved function declaration creation | Partial | Native local function and common C# implementation with 0–4 int/bool/string inputs, primitive/void return, explicit entry import, atomic four-target confirmed journal and editable body. Integrated scope also supports native Blueprint-backed function creation with the original typed one-code-cell entry/return graph, five-target atomic receipt, editable node source, cross-kind name conflict, restart and native lowering/Build/Run. Target-only conflict handling, independent creation, restart and original Builder linkage/Run with exact authored-source approval verified. | Arbitrary caller, standalone unlinked functions, signature mutation/deletion, imported/nominal/ref/out/array declarations, general newly created graph topology beyond bounded native serial and recursive generated compound editing, branch creation and native Windows verification remain deferred. Bounded serial tail insertion, presence and group Undo use the common per-graph journal. |
| Approved target-specific function bodies | Partial | Local direct common C# implementation, including newly created functions, admits missing Windows/Linux body targets on the same contract and provider. Independent text journal revisions, replay and exact explicit reconstruction use the existing Builder target/common selection; Linux, portable and Windows-labelled managed runs, invalid selected-body failure and previous artifacts verified. | Missing target mappings, target-body deletion, arbitrary caller selection, inherited/Blueprint specialization and native Windows verification remain deferred. |
| Common approved project catalog and editor | Partial | Permission-filtered semantic catalog metadata and read-only local schema/function definition views; combined object/schema pair creation, function creation, authored source and selected Blueprint under one approved project journal. Exact cross-kind declaration reservations, local draft conflict routing, shared-schema updates, replay and actual Builder/Run verified. | Opt-in automatic admission derives the local leaf creation anchor, direct entry caller and all eligible locally owned serial Blueprints from exact authorized source; registered-pack and inherited object descriptors are read-only. Each editable implementation has a separate graph/target index and structural revision. Authorized schema bootstrap and version reuse avoid repeated broad metadata responses. External graphs remain read-only; arbitrary callers/graphs, inherited implementation admission, sole-consumer mode composition, broader declaration kinds, production editor and native Windows execution remain deferred. See the semantic slices below. |

| Integrated Category / Concept and typed references | Partial | Native catalog classification and separate use/contain/extends links, local existing explicit compatible single references, restricted visibility, restart and actual build. Local new Category/Concept declarations are created atomically with shared namespace claims and native registration, and new descriptions can be saved independently. Two-browser conflict/rebut, disjoint creation, restart and explicit reconstruction verified. Direct existing/new local descriptions, category/concept classification moves (same-group/owner, cycle refusal), local use/contain lifecycle and native structural cycle validation. Metadata-only local same-kind native parent reparent/detach, one versioned Undo, atomic variation creation; eligible directly owned local object–Category/Concept edge editing without mutating schema use. Isolated existing/new declarations can be retired and group-restored in the closed literal-only scope (no opaque authored code/pack references), retaining latest metadata and stable ID. | Existing metadata for other declaration kinds, category group change, execution/data-bearing inheritance and broader relationship targets, linked/subtree retirement and general authored-project dependency proof, dynamic object-reference eligibility, native Windows execution of these new slices. |
| Integrated wider scalar/typed implementation reference | Partial | Existing direct single long/float/double in local leaf objects use bounded exact number-token text; native signed64/finite range validated and private Build decodes native number, no browser precision loss. Existing direct single function reference fields use the native implementation ID and validated exact contract with no imported body context; actual final linked metadata and existing default provider remain separate. | Imported wide-typed schema reuse and compound/nominal creation, mutable inheritance contracts, dynamic reference choices and arbitrary imported binding context, live function execution through a field, native Windows runtime of this new slice. |
| Integrated structured fields and explicit override | Partial | Native typed JSON-text envelope retains local vs inherited/unset state. Direct local compound roots have bounded named leaf subpath targets, array-valued leaves remain atomic, independent member changes are single durable deltas, root changes/Undo group structural and affected leaf revisions. Fresh nominal/fixed created object roots initialize the same named paths in their creation transaction and later save independent member deltas. Schema-derived visual member and array controls retain exact numeric tokens, with raw-text fallback. Existing arrays and compound data, including nested object reference and exact wide numbers, validated by captured native SchemaContracts; explicit local leaf override, same-inherited-value materialization, release/Undo and authoritative read-only effective projection, restart and native actual Build/Run verified. No public direct saved-source scope widening. | Nested structural subcompound targets, inherited/default path editing and stable collection item policies, general dynamic parent/effective data updates, function-reference nested runtime semantics and native Windows runtime. |
| Integrated typed new-object creation and native defaults | Partial | New local schema/object pairs and reuse accept exact native wide numeric scalars and bounded primitive arrays; later field edits, independent creation, field evolution, restart and explicit Build verified. Existing fixed local schema typed-json-v1 default metadata for pure scalar/compound/array contracts is editable, clearable and undoable independently of object data. Captured fixed local schema reuse copies explicit confirmed default snapshots into new object forms and validates compound/reference/array values using native schema contracts, in a closed-to-removal scope; original source read-only, explicit Build reconstructs metadata. | General compound/reference/enum contract evolution, dynamic and reference-bearing defaults, inherited path revisions and Windows native runtime. |
| New native nominal schema authoring and dynamic reference lifetime | Partial | New local schema/object pairs declare native compound, reference and mapped Kind enum fields with single/multiple cardinality. Types select immutable captured schemas or previously confirmed immutable nominal schemas and existing or newly confirmed native Kind definitions. New Kind creation and stable-ID display reorder/rename retain exact generated CLR source and numeric reservations. Fresh baselines allow adding member IDs while preserving all earlier reservations and nominal CLR type; explicit Build materializes the changed shape. The native Registry validates exact typed data against confirmed in-memory declarations; new objects from these schemas/fixed reusable schemas can be reference targets, including in existing structured fields. No-removal scope and immutable nominal contracts prevent dangling dynamic references; restart and native reconstruction verified. | Existing Kind edits and removing member identities, mutable nominal contract evolution, generated CLR function signature authoring for new types, direct reference picker for new objects, reference-aware deletion and creation-with-forward-references. |
| Active schema inheritance | Partial | Restricted root local primitive schema with multiple direct local consumers and at least one inherited consumer, no other known reference/ABI consumers or structural schema mutation. Reparent to admitted unbound parent preserving original field/cardinality/kind/type/origin; exclusively bound local transitive consumers may acquire/remove additional single primitive optional fields, projected as unset values. Fresh eligible direct leaf consumers can write/release an optional value using a parent-revision-scoped target; populated values prevent ancestry mutation until cleared, and affected client drafts receive target-only conflict notices. Ancestor objects remain read-only; no data migration. Mixed contracts and changes to original fields refused; native Build and Undo verify. | Ancestor optional inherited fields and general bound schema shape/contract rebinding, reference ancestry and defaults propagation, object/module/provider inheritance mutation and native Windows runtime. |
| Integrated schema inheritance | Partial | Unbound existing local primitive schema definitions: single parent reparent/detach and Undo, exact native overlapping cardinality/kind/type equality, versioned effective field preview and reverse navigation. The source has no data/ABI/static consumers or current derived children, and candidate parent ancestry is likewise unbound; native final validation verifies fields and origins. | Bound schema changes, inherited object reparent/variation with effective data validation, CLR ABI rebind and module/provider contracts, dynamic schema creation with parent, native Windows runtime. |

See [SAVE_VALIDATION_DECISION.md](SAVE_VALIDATION_DECISION.md) for the checked decision to retain full candidate validation and the missing receipt/invalidation boundary. See [LEGACY_FORMAT.md](LEGACY_FORMAT.md) for the separately scoped existing-format adapter and its tested limits. Run the executable tests using the commands in README. `smoke` verifies the
original prototype's save/compile/execute separation, failure retention,
reopen and context release. `composition-smoke` verifies the composed path,
actual CLR nominal contracts, explicit entry, local owner fields, dependency
rejection, target fallback, cache invalidation/reuse and corrupted artifact
handling. These are Linux tests; Windows execution is unverified.

**Local web validation adapter (partial):** [LocalWebProbe](LocalWebProbe/README.md)
demonstrates a single loaded registry, permission-filtered schema bootstrap,
per-object reads, scoped Save and confirmed delta delivery to independent
browser contexts. It is synthetic loopback-only, not production networking,
existing editor integration, or Windows validation.

The complete reconstruction/parity goal and ordered implementation ledger are
tracked in [RECONSTRUCTION_ROADMAP.md](RECONSTRUCTION_ROADMAP.md). The earlier
Windows-unverified rows above refer to the scoped direct-write prototype, not
the later approved overlay's owner-reported native Windows acceptance at
8829830b. New feature slices still require their own platform evidence.


| Additional bounded capability | Status | Evidence | Remaining |
|---|---|---|---|
| Closed integrated data-only reference lifetime | Partial | Explicit host opt-in requires closed local literal-only proof, no opaque metadata/external packs or editable authored body. Reverse native datum index updates only affected direct reference or compound/array roots from confirmed state. Eligible imported complete primitive leaf consumers (including reference-target schemas) support deletion after last incoming reference is retargeted, atomic archive/Undo, retired-target write refusal, source-offline restart and actual Build. | Arbitrary authored references remain unknown; do not extend retirement to those stores. Complex outgoing reference-bearing object lifecycle, external/inherited dependencies, dynamic object picker and general schema/Kind/Module declaration retirement remain pending. |

**Workspace collaboration correction:** the confirmed revision web adapter
now negotiates by authorized connected session, not by open panels. Missing
selected document reads are stateless, cached panel lifecycle is local-only,
and client-local dirty-object/virtual-claim indexes narrow overlap checks
to stable affected targets. Closed drafts participate without disclosure;
snapshot-bound event replay and same-tab reconnect preserve stale inputs.
Production permission revocation and browser-restart draft persistence are
not part of this proof.


**Independent native contract authoring (partial):** fresh integrated
baselines create standalone Information schemas with canonical separate
value/reference types and additive fields before structured use, reuse
them for native objects, and generate their typed C# function signatures.
Native Module declarations select exact captured required function
contracts and target-compatible direct defaults; defaults are independent
versioned targets, without changing interface shape. One explicit module
attachment on a new standalone-schema object is validated by the original
Planner; reconstruction and actual existing CompileModule/RunModule
dispatch verify the chosen implementations. Original sources and ordinary
Save compiler/DLL guarantees are unchanged. Existing contract migration,
general required-slot mutation, module include/detach, new nominal
Blueprint signatures and broader provider scopes remain deferred; see
the scoped evolution checkpoint below.


**Scoped contract evolution (partial):** the original shared field-add
transaction supports a standalone Information with complete directly
created local object consumers, explicit primitive initial values and
no nominal type-use dependency. Confirmed compound/reference or typed
signature users disable this route. Newly authored Module contracts may
append exact captured requirements before typed signature use with native
Planner revalidation of current owners; unused children may extend a
shape-locked local parent with disjoint required slots. Independent
per-owner provider targets override or fall back to native defaults,
including inherited slots. Actual native reconstruction and module
dispatch are tested. General removal/ABI migration, arbitrary authored
references, module inclusion/reparenting, inherited/existing owner mutation
and nominal Blueprint signatures remain unsupported.


**Native Module composition / scoped lifecycle and unbound function
signature evolution (partial):** multi-include of disjoint shape-locked
native Module contracts, compatible descendant reconnection of eligible
original/direct local object owners with overrides retained, and own
required member remove/Undo on never-used new Modules are implemented
under the existing exact journal. The unbound C# creation command avoids
an automatic import, allows primitive signature edits before first
confirmed native Blueprint call, preserves body text, and validates
the exact selected signature when the call commits. Linked calls, even
archived for Undo, lock subsequent contract mutation. General used ABI
migration, arbitrary caller source rewrites, detach/reparent, existing
provider-bearing/inherited owner mutation and nonprimitive/async contract
changes remain outside this slice.

**Connected contract permutation / native branch (partial):** new
unbound-origin primitive function contracts in positively proven closed
source scopes may reorder unchanged named typed parameters; every
confirmed call marker, including archived cells, migrates in the same
grouped revision and native affected-graph lowering validates it.
Undo restores order without overwriting separate bindings. The positive
source inventory now admits uniquely captured registered local parameter
arithmetic with exact int result and exact primitive identity returns,
and retains the same narrow proof after confirmed body edits. Migration
also covers a linked mixed bool/int identity-return function; no arbitrary
C# dependency guesses. Opaque source confirmation closes the scope and
the UI explains the blocker. Existing imported function contracts and
original call-site mutation, parameter rename/type/arity and schema field
type migration remain refused. Active schema parent validation explains
incompatible identity/type and unproven consumer shape without changing
the exact field preservation rules.
Native private bool branch insertion, individual condition/true/false
source edits and grouped removal/Undo preserve the original serial
profile and actual exclusive execution. General connected ABI migration,
parameter renaming/type/arity changes, arbitrary branching topology,
ref/out lvalue and definite-assignment bindings remain unsupported.

Native ref/out I/O checkpoint: explicit primitive roles in created
C# and Blueprint declarations, typed native serial call inputs, real
shared ref storage, named out snapshot choices and independent generated
root export bindings are implemented. Single CLR return remains
separate from named out fields; the existing native lowering supplies
all execution semantics. Source-only Save accepts invalid C#; explicit
Build rejects definite-assignment errors. Uncertain or incompatible
bindings and removal of a live producer are rejected; imported
arbitrary export authoring, locals/aliases, linked role changes,
nominal/array ref/out and execution-enum/async editing remain partial
or deferred. Evidence: NativeAcceptance native-io and full regression.

Imported native root checkpoint: integrated admission accepts proven
direct owned roots without a compound removal target. Serial supported
roots offer return/uniquely named out binding edits, existing primitive
local initializer/alias source and set-value edits, exact local storage
selection on calls, and existing native insertion/lifecycle. Nonserial
native switch/async roots admit validated code records and immutable
topology for source-only editing and real separate Build/Run. New local/
alias/set declaration lifecycle, arbitrary private or imported call
contract editing and execution-enum/async topology authoring remain
unimplemented. No automatic profile conversion or new flow syntax.

Native storage and route lifetime checkpoint: serial local/alias
creation with explicit primitive initial/source, stable-ID tombstones,
reference-protected removal and exact latest-state Undo; existing
native switch and async root explicit route destination edit with
lowering-proven choices and restartable Undo. No new control-flow
model or ordinary compile. New set cells, alias metadata/type migration,
new enum/async contracts and port lifecycle, private/opaque/general
structural editing remain partial/deferred.

Native Set and optional edge checkpoint: root Set insertion, independent
typed value binding, real local/alias mutation and grouped cell
remove/Undo with retained storage dependencies; lowerer-proven optional
case/default/completion connection creation, removal and Undo. Local
types/storage kind remain fixed under original native specification
(new explicitly typed declaration and compatible binding selection).
Actual enum member metadata and async contract/declared-port lifecycle
require explicit source/definition reapply and remain deferred.

Execution enum definition checkpoint (partial): one member addition or
unconnected removal on a bounded admitted native synchronous root code
enum; stable primary/unchanged members, archived identity reservations,
explicit current definition and body hash receipt, exact source reapply
and grouped Undo, native lowering and private Build record rebind.
Existing async completion connection behavior remains separate; creating
async declarations, private wrappers and arbitrary graphs remains
unsupported. No compiler or original source reads/writes in ordinary
Save; C# semantic diagnostics are deferred to explicit Build.

Functional editor presentation checkpoint (partial): the integrated
authorized semantic catalog drives separate direct classification,
inheritance and namespace browsing, short names with stable IDs,
Compact/Preview/Data contract summary and default schema/property
editing. Client-local panel order/width/collapse/focus and restoration
do not change persisted domain state or send layout/dirty data. Ordinary
Save remains the exact confirmed delta with client-local overlap
handling; explicit host Build/Run remains independent.

Floating/vertical document checkpoint (partial): browser-only bounded
panel position, dimensions, drag/resize/snap, focus stacking and
scroll/layout restoration plus independent topmost popup. Native
confirmed Blueprint cells/nested paths/ports control the logical
document; the same existing typed fields and exact commands remain
available in native view. No new graph grammar, hidden draft
transmission, file scan, compiler or DLL work on ordinary Save.

Functional project home/runtime checkpoint (partial): explicit
host-configured approved project catalog and deterministic new
template slots, browser-only recent IDs and independent real editor
lifecycle. Build/Run captures and validates a separate exact confirmed
physical snapshot, requires exact host console approval and rechecks
the snapshot in the native child Build entry. Logs reports actual
final state/output and diagnostics; Stop cancels owned jobs. No
browser path authority, implicit execution, server draft comparison,
or ordinary Save source scans/compiler/DLL work. Native host picker,
production authentication, runtime window/frame/graphics/live logs,
artifact cleanup and native Windows execution remain separate.

**Approved compiled pack View forms (partial):** the optional v2
ElementView client bundle links two actual native pack providers:
ElementView's reusable borrowed card/table and BaseUI's bounded pure
Grid/Stack lane geometry. Explicit inert View settings or a registered
template can select the permitted host layout adapter; actual typed
property controls share one canonical client draft and ordinary
confirmed Save. No per-window compilation, user-defined code loading,
source access or model duplication; private placement and close/restore
remain local. Arbitrary composed native control modules, generalized
pack renderer ABI and native Windows/IME verification remain incomplete.

**Approved native InstantTable projection (partial):** the v3 client
bundle additionally invokes the original native InstantTable
Create/Definition/Poll/SnapshotVersioned/Close on bounded explicitly
selected authorized rows. A browser-local adapter supplies exact
canonical confirmed schema paths, typed datum text and visibility
filtered metadata. Actual native `cellInfo.valueJson` backs the
confirmed display and optional value filter; wide numerics are never
converted to JS Number. Existing shared drafts, typed edits, group
Save/rebuttal/Undo are authoritative and unchanged. No old
source-writing table providers, arbitrary filters/computed columns,
browser-provided execution, direct source Save or positional array
journal targets are admitted. Snapshot hashes refer to local observed
projection only. Native Windows execution remains unverified.
