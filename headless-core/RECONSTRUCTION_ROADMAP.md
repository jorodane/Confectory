# Reconstructed Confectory: implementation and parity ledger

Goal: reconstruct the **entire existing functional engine/editor surface**, then
finish the outstanding product requirements. The reconstructed core is the
authoritative data/command layer; the previous editor and prototypes are
references and test oracles, **not** a replacement implementation. Neither a
successful legacy test nor a visible mockup is proof that the reconstructed
path implements a feature.

Order: **A local core → B functional editor → C local collaboration →
D internet/integration**. Work can be split into independently verified
vertical slices. Ordinary owner Save must commit only confirmed semantic
deltas; no whole-project scan, recompilation, DLL loading, or self-Review.
Drafts stay client-local. Explicit Build reconstructs a particular confirmed
revision into isolated output; no original source write. The older mockup's
Save/Confirm simulation does not override this subsequently clarified design.

## Inputs and evidence

- Native grammar, semantic identity, dependencies and build: [FORMAT](../docs/FORMAT.md),
  [TECHNICAL_DESIGN](../docs/TECHNICAL_DESIGN.md),
  [REQUIREMENT_TEST_MAP](../docs/REQUIREMENT_TEST_MAP.md).
- Reconstructed subfeatures: [REQUIREMENTS](REQUIREMENTS.md),
  [LEGACY_FORMAT](LEGACY_FORMAT.md), [LocalWebProbe](LocalWebProbe/README.md),
  [NativeAcceptance coverage](NativeAcceptance/COVERAGE.md).
- Legacy functional/UI inventory: [EDITOR_SPEC_IMPLEMENTATION_MAP](../docs/EDITOR_SPEC_IMPLEMENTATION_MAP.md),
  [V480_REMAINING_WORK](../docs/V480_REMAINING_WORK.md),
  [V536_REMAINING_BACKEND_MAP](../docs/V536_REMAINING_BACKEND_MAP.md),
  [V536_REMAINING_ACCEPTANCE](../docs/V536_REMAINING_ACCEPTANCE.md),
  [V666_ACCEPTANCE](../docs/V666_ACCEPTANCE.md),
  [V821_UI_BASELINE](../docs/V821_UI_BASELINE.md) and
  [V821_CELL_REMOVAL_CONTRACT](../docs/V821_CELL_REMOVAL_CONTRACT.md).
  Existing legacy backend packs are under `packs/` and their actual examples
  under `examples/`; those consumers must be ported/connected, not called
  parity merely because they still exist.
- UI reference: read the preserved `reference/site-ui/Confectory-Editor-Prototype-v666.zip`
  README (project shell, role/worker/office, browser/detail windows, schema,
  tables, augment, Review, Yogi, Run), and use the later v821 behavior as
  documented in V821_UI_BASELINE. The actual v821 archive is not present in
  this checkout's reference directory; exact pixels/assets remain an
  independent verification gate. UI mock state is not a backend requirement.
- 8829830b: owner-reported actual Windows test, 29 PASS / 402.9s, including
  administrator-group default owner detection and refusal. Linux native
  acceptance and actual Windows results must remain separate; new slices
  require separate native Windows verification, not cross-build alone.

Legend: **Verified slice** = stated scope exercised in reconstructed path,
not blanket parity. **Partial** = some real behavior, remaining explicit.
**Open** = no corresponding reconstructed product behavior verified.
**Decision/authorization** = requires semantic or external-use approval,
not silent assumption. Each row has an acceptance target; widen only after
the previous narrow scope's evidence and regression are known.

## A. Local core (first priority)

| ID/legacy authority | Reconstructed evidence now | Required next acceptance |
|---|---|---|
| A01 project/pack identities, admission and registries — CORE01, DECL01, ID01, LINK01 | Verified slice: initialized project, exact captured existing format, disjoint explicit root, multiple registered packs, portable/Windows/Linux target mappings and dependencies; host-selected isolated candidate native registration/dependency/entry and target-set revision; new exact local pack approval into existing store and compatible version replacement/rollback. | Bounded native function-only dependency DAG capture/replacement now supported; richer declaration-bearing package graphs, multiple independent import slots and standalone/package selection remain partial. Test every original declaration kind/target and typed error; keep source read-only. |
| A02 saved state and confirmed journal — owner Save, LOCAL01–03 | Verified slice: per-target revisions, atomic grouped changes, byte checksums, restart, exact build input proof; 15/405 synthetic ordinary warm reads/saves, native Windows reported at 8829830b. | General multi-target transaction/Undo and snapshots/compaction/export with explicit ownership and fault recovery; no whole-tree write on routine Save; no automatic migration or original merge. |
| A03 semantic catalog / namespace search / category and concept — V480, V536 Browser folders | Verified slice: existing category/concept admission, selected direct use/contain/extends/module/implementation edges and explicit same-group classification, stable-ID filtering/navigation. Atomic creation of new local category/concept declarations with native registrations, cross-kind namespace reservation, and subsequent description Save/replay/Build. Existing and new local category/concept description and direct editorFolder edits: same-owner/group, cycle guard, root and live reverse edges. Explicit local category/concept use/contain add/remove/restore, native structural cycle index (use cycles allowed), restart/Build. Metadata-only same-kind local extends reparent/detach, one versioned parent Undo, atomic native variation creation. Integrated eligible directly owned local object–category/concept use/contain with immutable schema edge. Existing scalar/schema/function/Blueprint catalog. | **Next:** data/schema/function/module/provider-bearing inheritance and broader relationship targets, not folder moves; metadata changes for other declaration kinds, rename/display name, general category group/membership edits and pack catalog. Keep unknown/dependency-bearing removals refused. |
| A04 inherited data and typed values — INHERIT01, SCHEMA_CONTRACT, V666 types | Partial: local leaf int/string/bool, mapped enum, and exact text-transport native long/float/double (signed64 range and finite floats) confirmed edits; inherited/external inspection. Native bounded top-level typed array/compound editing (nested primitive and object references) with schema-derived visible member/array controls and exact lossless numeric text transport; explicit local overrides/releases of inherited or initially unset values for owned leaves on immutable ancestry. Single whole-value Undo and native exact-source replay/Build. Existing direct local compound roots additionally index stable named leaf paths, including atomic array-valued leaves, and independent member deltas merge without reasserting the whole field. Parent structure changes group affected member revisions; absence, stale basis and restart guarded. Separate legacy core direct writable primitive/reference. | Fresh eligible new-object compound values now use the same named subpath index at creation. Extend named subpath deltas to inherited/default values and recursive/structural compound subtrees; arrays require deliberate identity design, not indices. Dynamic parent/effective value refresh and new schema nominal contracts remain open. New local schema/object pairs support exact wider scalars and primitive arrays, reuse and later confirmed editing. Use original typed transport and schema validator; never invent live CLR objects from serialized IDs. |
| A05 stable reference edit — FORMAT, V666_TYPED_REFERENCES | Verified slice: admitted existing explicit single object references, valid schema/derived target and direct dependency, restricted observer hides values/options, two browser conflict/stale, prior revision replay and real Build. Existing explicit single function-reference data admits stable implementation IDs of the exact native function contract, bounded direct context-free choices, independent Save/replay/private Build. This is declaration metadata, not a mod loader or live callable. | General import-context-dependent function-reference selection, dynamic reference choice selectors, typed reference selection UI, broader dynamic target deletion proof (including default/override and opaque authored references); closed integrated data-only scope has native direct/compound/array incoming-reference index and imported leaf delete/Undo and direct scalar reference picker updates, reference-valued defaults and mutable ancestry. In the no-removal integrated scope, confirmed new nominal/fixed-schema objects can be actual reference targets for newly authored schema data and existing structured reference fields; no forward target or guessed ID. Whole-field typed references in arrays/compounds and explicit owned-leaf ref override use the native validator; UI chooser parity for nested refs remains open. |
| A06 schema definitions and effective lifecycle — V536 information/defaults, V666 native schema contracts | Partial: named primitive field add (including wider numeric scalars), new schemas/objects with primitive arrays, shared consumer evolution, closed proof delete/Undo, new initialized schema reuse. Native typed-json-v1 default metadata edit/release/Undo for eligible fixed local schemas; no consumer mutation. Fixed local captured schema reuse creates new objects with explicit compound/reference/array and default snapshot values, later edits and native Build, in a closed-to-removal scope. New local schema/object pairs author native compound/reference/Kind enum fields (including multiple), using admitted immutable types and prior confirmed nominal schemas; private reconstruction validates exact native declarations and values, with later data edits and reuse. Unbound local primitive schema leaf parent change/Undo with exact native overlapping field cardinality/kind/type compatibility, preview versions and reverse ancestry. A restricted active schema scope allows exact effective field/type/cardinality/origin-preserving reparent with multiple direct local consumers and a derived consumer, excluding structural mutation, reference and ABI dependencies. Where all transitive local object consumers exclusively apply the active schema, optional primitive single fields can also be inherited/removed; new optional fields on directly owned leaf consumers use version-scoped writable override/release slots; ancestors remain read-only and ancestry cannot change while any slot is populated. | Complete field cardinality/kind/type edits, default consumption for dynamically created/inherited/reference-bearing contracts, ancestor inherited optional value slots and general schema/object ancestry changes with migration/rebind and cross-context schema consumers; exact native ABI change invalidation, object-only own Save, conflicts and atomic affected values. |
| A07 element lifetime/structural transactions — V536 retirement, DEC2 | Partial: local primitive object creation, eligible imported delete/grouped Undo with closed proof, schema field tombstones. Isolated existing/new Category/Concept deletion/Undo with the existing literal-only closed proof, retired ID reserved, latest metadata retained and private reconstruction omitted/restored; newly confirmed parent edges block retirement until detached. | Linked categories/concepts, non-isolated group retirement, authored-code dependency proof, function/module/Kind/schema lifecycle; identity preserving relocation/display label, dependent references and owner registration, explicit destructive protection. Unknown usages remain rejected; define safe replacement with exact affected set. |
| A08 functions, contracts, provider/module — CONTRACT01/02, MODULE01/02, V666 retained callers | Partial: primitive typed local function/common implementation, target variants, existing typed nominal enum/struct/interface, real module/provider in standalone core. New native Kind declarations with stable ID reservation and display-only reorder/rename preserve generated CLR enum source; additive member growth keeps all existing IDs/numbers/CLR identity and is materialized at explicit Build. | Incremental shared contract/provider editing, function contract change with existing caller/rebind, module include/require/default/explicit and inherited provider selection, reference/return/out/ref semantics; actual final/partial Compile tests. |
| A09 compile/build/cache — TARGET01 TOOL01 GRAPH01 CACHE01 | Partial: explicit per-function compile incl supported Blueprint closure, target/fallback, last-good on failure, final legacy Builder on private confirmed tree. | General per-function selected-target dependency closure with incremental contract reuse; full final Pack artifact strategy/reuse; native dependency/target handling, source approval, runtime package boundaries. Do not claim final rebuild cost is ordinary Save cost. |
| A10 Blueprint graph editing — V821 removal, V536 remainder | Verified slices: multiple admitted serial graphs and created functions, typed int/bool/string/void entry/return, dynamic positions/code/call, ordered/nested compound, grouped delete/Undo, argument/output binding, stable IDs, bounded same-scope serial movement and grouped typed compound copy/Undo, native switch root/case and case/case transfer, local drag and independent cross-private copy, actual Build. | Existing complete graph profile: branch/switch/loop where supported, mixed topology edits, stable qualified private-frame move and cross-scope data remap, wider composite copy, multiple selection, exec/data port rebind, invalid topology checks, return/out/ref/native mode, proper closure. No new graph grammar. |
| A11 Blueprint property and native ABI — V666 fields, nested property review | Partial: standalone and integrated actual native ObjectModel property read/set/ref graph execution for supported primitive single/array and native compound/compound-array read/set, original primitive single mutable ref; integrated native root/private/branch property lifecycle, typed output-consumer bindings including live reference receivers, and source edits, independent journal targets, descriptor dependency guard and source-offline explicit Build. Native switch enum member add/remove with exact body reapplication, dynamic case ports and grouped Undo verified. | Node-time property receivers/field identities, typed storage/multi/compound/list, native contract and special pins, retained C# boxes/copy/forwarding/all target contexts, async execution/branch parity. Reuse original Builder and exact type contracts. |
| A12 definition source/text, local history — V2 text recovery, V536 mixed Save | Partial: actual C# body and node text edits, invalid text accepted, explicit build failure retains prior artifact; checksum/replay and passive history. | Complete raw declaration editing with exact semantic delta, mixed owner/header/body/field atomic commit, rename/rebind, durable Undo/redo, unsaved/session recovery. Own local Save never invokes Review. |
| A13 runtime instances and mods — ObjectModel, runtime-base, MOD_EXTENSION_BOUNDARY | Partial: standalone precompiled behavior and separate data instances, real typed CLR contracts, explicit Build/Run; actual original Stage/RuntimeBase pack instance lifecycle in approved native Build/Run, bounded interactive native scalar Stage controls, exact two-epoch transition, explicit native fixed-step scheduling, non-owning model observation and read-only Stage composition metadata; metadata records no mod loader. | General runtime owner/instance APIs and interactive stage/View lifecycle, object reference binding, mod enable/opt-in boundary; extend only settled mod policies. Threading/async/ABI and lifetime require original semantics. |
| A14 runtime/build target packs and actual device execution — project-execution, frame-control, render-input, BaseUI, window, physics, audio | Partial actual native desktop approved Build/Run using original FrameControl, RenderInput, BaseUI and Window providers, real Linux X11 draw/input, independent Views, Pause/Step/Resume, lease and graceful close/owned Stop. Windows-target native pack compile and managed cross-build, not Windows execution. Actual native RunSurface pixels and optional profile-dependent resize/multipart transfer, RunAudio PCM in editor via native pack output. | Preset/auto UI, bounds overlay and device verification, broader generic engine/runtime authoring, 2D physics, wider rig/motion and asset/frame linkage, audio/render surface, native Windows/device/mobile verification. Build artifacts separate from edit. |
| A15 persistence/platform integrity | Partial: Linux trusted fixture validation and reported Windows overlay native run; explicit new file ownership, path/link rejection, journal partial tail recovery. | Same contract Windows/Linux across fresh+restart+faults, permission/file identity, child cleanup; optional Android/browser target actual execution separately. No power-loss claim without evidence. |

## B. Functional editor / product composition (after local commands)

| ID/legacy or prototype surface | Reconstructed status | Completion gate |
|---|---|---|
| B01 project entry/home, folder picker, Recent, create/open cards, settings/menu | Partial actual local home of host-configured approved projects/new native templates, recent IDs and independent editor navigation, exact source-offline restart, approved project/pack/target settings and local per-project target preferences. | Native launch, default local server lifecycle, project session switch/reopen, safe outside Recent/path with spaces/Korean, non-destructive project list actions and permissions. |
| B02 semantic Finder, Compact/Preview/Data, category tree/sidebar, relation map | Partial functional authorized Finder with separate classification/inheritance/namespace, area/kind/search and same-category Compact icon/name list, Preview semantic icon grid and Data shared canonical editable fields; native relationship links, capability-driven creation navigation and local multi-selection; confirmed graphical relation map with distinct edge roles, direct relevant-object/Variation lists, local camera/placement and Shift reverse known-reference navigation. | Broader authored relationship discovery, unrestricted large graphs, asset-backed previews when an admitted contract provides them, editable metadata for non-object declarations, and complete native visual fidelity. |
| B03 independent floating windows, layout, popups, keyboard focus/IME/hover | Partial independent floating local browser documents with actual drag/resize/snap, activation/stacking/order/collapse/wide, topmost popup, scroll/geometry restoration and exact input DOM retention, zero server open/close transitions. | Actual independent window layout, drag/drop/resize/collapse/snap/focus, layer/hover closure, 0/1/6/8 restore and unrelated input, native Windows/Linux cross-platform UI. |
| B04 object/Info/Kind/Module properties and reference pickers | Partial default schema-contract table and real typed property controls, native primitive/reference and schema forms; nominal contracts. | Original widget editor, stable field/display names, add/remove/Undo/default and nested data, proper typed picker; unsupported forms never data loss. |
| B05 function document / vertical cells / native preview | Partial default vertical confirmed native graph/cells/edges with nested qualified controls and native view toggle, exact draft/caret reuse, native typed function/provider/target contract document, on-demand confirmed generated C# preview, actual native commands and Build. | v821 logical code default, native preview and separate Blueprint view, cell controls/pin layout/wrapper/compound/copy, selection, drag, keyboard/IME, shared projected graph not separate representation. |
| B06 instant table / calculations / context actions | Partial native registered direct C# typed context invocation in local Project Home; actual borrowed local InstantTable with explicit authorized object selection/columns, exact scalar and wide sorting, shared per-cell drafts and explicit Save, stale/invalid all-or-nothing local fill and target-only rebuttal, local presentation/restart; shared native typed root/member and reference controls, explicit bounded atomic independent-scalar and complete multi-object native root/member-plan group Save. | Shared-object dependency groups, mixed structural/scalar transactions, independent typed-leaf groups, multiple independent table definitions and calculated columns only after defined contract. No arbitrary execution on browsing. |
| B07 material/resource files and folders — V6 | Partial local owner managed copy browser: native selected File item grammar, independent durable revisioned copy journal, explicit bounded import, exact receipt/retry and stale refusal, logical folders, rename/move and subtree tombstone/Undo, name search/metadata, verified literal UTF-8 and bounded decoded PNG preview and byte download source, project isolation and restart/corruption refusal. | Richer renderers, legacy layout/content/v2 migration, native typed general runtime asset references; separate guest permissions and actual native OS drop/download. Bounded explicit v1 migration and native WebUI runtime descriptor export below. Explicit native-source/active-copy package boundary below. No original path writes. |
| B08 project information, chat/log UI, Run, navigation | Partial actual local home shell, explicit exact confirmed snapshot Build/Run/Stop with separate host console approval, passive history and actual final Logs output, independent active-job states and concurrent approved Build/Run across projects; real native desktop frame control and native window input/close, bounded live logs, verified RunSurface profile/resize and PCM RunAudio. | Original project shell/menus, logs independent of chat, preset/auto and developer settings, broader platform process lifecycle; no fictional runtime output. |
| B09 workspace office/3D and private arrangement — V3 | Partial: original native Workspace3D pack Bundle explicitly built and verified, fixed local renderer, actual WebGL rooms and authorized declaration/Helper/Worker projection, private camera and native private furniture arrangement with cold browser restore, exact worker/element navigation and panel fallback. | Private child subworkspace lifecycle, remaining original renderer interactions and actual human explicitly observed work state, native Windows visual evidence; no simulated worker actions as real. |
| B10 project-owned/pack-provided custom View and editor windows — EDITOR_MULTIPLE_VIEWS | Partial: native approved project View inherits an inert direct-dependency template or binds an owned object; menu/opening card/table layout, native local name/menu/startup metadata editing, independent View instances borrowing one local object draft; native View creation/rebind including confirmed new objects, guarded imported and created View retirement/grouped Undo, typed compound/array projection. | Arbitrary approved renderer contract execution/lifetime, unknown-reference retirement, template reassignment and platform UI remain outstanding. |
| B10 visual assets, original UI fidelity and accessibility | Open; approved v821 behavior docs, v666 archive present. | Verify actual available original assets/layout, responsive rendering, text/pointer/accessibility, real native/Android/browser device environments; no mock screenshot equivalence claim. |

## C. Local collaboration and work management

| ID | Reconstructed status | Completion gate |
|---|---|---|
| C01 permission and project session | Partial actual creator-enrolled project home, immutable owner and durable participant permission/revocation journal, same-identity reconnect, fresh session fencing and host-opt-in TLS local participant listener. Independent one-time invited full editor/viewer and one-object scalar viewer. Legacy fixed roles and previous ephemeral enrollments remain separate. | Broader credential rotation/recovery, least privilege granular writer/object/schema scope, multi-project administration and physical two-device native LAN verification; never infer creator from arbitrary startup. |
| C02 target-only negotiation and confirmed delta | Verified local authorized connected-session delivery, client dirty-object broad phase then exact stable-target narrow phase (including hidden drafts), overlap/rebuttal/consent, disjoint commits, stale/retry, persisted output only after success; actual exact independent scalar/native typed InstantTable group handoff with fresh all-peer votes. No server panel subscriptions. | Complete semantic target groups, concurrent same-target proposals/deterministic human decision, reconnect/event replay/out-of-order, permissions and multi-user stress; never server draft comparison. |
| C03 local durable recovery and history | Partial verified history/restart/partial-tail refusal-recovery. | Journal compaction/checkpoints, bounded history+replay and cross-device recovery, clean handoff/multi-session; no guessing ambiguous writes. Owner-private bounded incident observations/dispositions now persist independently of confirmed project authority. |
| C04 Worker/Helper and review | Partial actual creator-only native Agent/Helper/WorkerTasks sidecar using the committed source packs and deterministic local mock: recruitment, own/team Worker tasks, explicit review of diagnostic result and one existing typed scalar delta through normal collaboration, confirmed provenance, temporary recovery/handoff and separate ChiefJournal; no live providers. | Every Helper supervises Workers, Main Helper additionally chief-executor; flexible teams, immutable recruitment profile, one current supervisor epoch, temporary recovery preserving tasks/live workers; explicit scoped Worker review separate from owner Save. No direct Worker chat/promotion. |
| C05 local chat, participants, grievance, Augment | Partial host-private durable shared text/attachment archive and guest current-session live delivery, no guest history on rejoin; explicit local recipient native-format YogiBox sealed EY references and bounded LaY historical capture with current authorization and durable own host records. Owner participant roster/audit and native local Helper profiles, status dots, conversation and actual chief-only native Augment narrative cards/selection to ready Task; broader social roles and implemented source proposals remain open. Latest role correction supersedes early egg/Worker-chat UI; the clarified EY/LaY contract remains valid. | Actual Helper conversation/participant profiles, Worker dots and hover under the responsible Helper, responsible Helper icon on edited objects; chief-only Augment and overall orders journal; real messages/status/acknowledgement, independent Logs, scoped shared context and review distinction; browser-local private unsent YogiBox checkpoint and actual collision/Worker issue inbox implemented below; bounded owner-private actual Build/Run failure and owner-involved rebuttal incident history/dispositions now durable; broader native private item/ticket continuity and general multi-recipient grievance authority/urgency policy remain outstanding. |

## D. Internet/integration (after local trust and collaboration)

| ID | Reconstructed status | Completion gate |
|---|---|---|
| D01 remote authenticated collaboration | Open, no production transport. | Approved identity/authentication, encrypted transport, service/project/role security, durable replay/reconnect, conflict and permission tests outside loopback. No automatic internet exposure. |
| D02 Agent/AI integration, Helper/Worker | Partial owner-private independent native Codex/Responses profile configuration, explicit bounded version-only installed CLI check, owned fixture protocol and local mock binding; no live external authority. | Explicit service consent and account connection, correct scopes/drafts, tool intent, rate/cost/usage and error handling; optional offline remains. No model/service call without authorization. |
| D03 external sharing, marketplace and pack publication/install | Open; legacy pack-manager/plugin metadata and MOD_EXTENSION docs. | Signed/approved source identity, permissions, explicit install/export/publish, reversible version/ownership gates. Unsettled mod loader policy remains decision, not invented. |
| D04 actual distribution/native device/hosted service | Authorization/environment gate. | Windows native full suite, Linux desktop, Android signing/install and browser deployment as applicable, packaging/upgrade/rollback. No development push to main or deployment without explicit authorization. |

## Work protocol

For each row: read the named legacy oracle and original design constraints;
define the exact supported subset, implement through the reconstructed
command/confirmed state, test with a real-format disposable project through
the user entry point and independent clients, verify explicit actual Build
where affected and compiler/DLL-zero ordinary Save. Record failure,
unverified platforms and remaining cases as well as success. Keep
`work/current` as the verified branch, no main or deployment. Do not transfer
old editor state into the new core by replacing the architecture.

Near-term order: A06–A08 extend the verified standalone Information/Module creation and default/attachment slice toward requirement-set evolution, module include/provider overrides, existing owner inheritance and ABI rebind; A04/A05 dynamic typed selectors, inherited/compound effective data, and broader reference lifetime → A10/A11 graph coverage. Closed A07 imported primitive object retirement after retargeting confirmed references is verified; complex source objects, linked semantic/type declarations and authored-project retirement must obtain stronger dependency proof. A02/A15 are concurrent correctness
gates on every slice, not deferred cleanup. Do not stop at this inventory:
the current implementation includes the A03/A05 navigation/reference, A03
metadata/relationship and closed A07 isolated lifecycle code and tests.
Subsequent commits must advance a concrete acceptance target.

### Current verified Linux checkpoint

A03/A05 vertical slice exercised by NativeAcceptance `semantic-navigation`
and the unchanged full command: 32 PASS, two PERF, 443.7s; no ordinary
compiler/project DLL or original-source opens after readiness, no remaining
children. Native Windows for this slice is still outstanding. Existing
15/405 scalar save frame remains 226 bytes; selected open response is
544 bytes for both (changed from 458 due to the direct relation link).
Warm reopen median 3.05/3.05 ms; durable ack 4.9/5.15 ms.

Latest semantic feature checkpoint: existing/new metadata and independent
classification, native local use/contain edge lifecycle and closed isolated
retirement/Undo are exercised by the three corresponding native acceptance
sections. Final cumulative Linux run 36 PASS / two PERF / 660.8s; zero
ordinary compiler/source/DLL access and zero remaining test descendants.
Confirmed scalar Save journal size remains 226 bytes at 15/405 objects.
Admission timing was noisier/slower than the prior checkpoint; no speedup
claim. Native Windows execution remains a separate gate.

Latest metadata inheritance/typed data checkpoint: A03 native bounded
same-kind parent mutation/Undo/atomic variation and eligible local
object-semantic relations; A04 exact native long/float/double field
transport; A05 native single function-implementation reference metadata;
A07 dynamic parent dependency retirement refusal. The final NativeAcceptance
run completed 39 PASS / two PERF / 531.0s on Linux with zero ordinary
compiler/project DLL/source access and zero remaining descendants. The
selected scalar frame remains 226B for 15/405 objects. Independent legacy
direct-data and validation-scope smoke paths passed. Native Windows runtime
for these new slices is a separate acceptance gate.

Latest structured data checkpoint: A04/A05 whole-field native array/compound
editing and exact inherited/unset value override/release/Undo, A06 unbound
schema inheritance with effective contract and reverse index. Final native
Linux acceptance 41 PASS / two PERF / 618.6s; ordinary source/compiler/DLL
access audit clean, scalar confirmed journal 226 bytes at 15/405 objects.
Visual nested/subpath edits, schema defaults, complex object creation,
mutable bound schema/object inheritance and provider/ABI rebind remain
partial or deferred; native Windows runtime requires separate acceptance.

Latest visual typed data and creation checkpoint: A04 schema-derived
compound/array controls with exact numeric tokens and field-wide conflict,
A06 native default metadata editing on fixed local schemas, A04/A06/A07
new primitive wider scalar and array schema/object creation and reuse.
Linux native acceptance 41 PASS / two PERF / 625.6s; no ordinary
source/compiler/DLL access, journal frame 226B at 15/405 objects.
Default consumption, stable individual subpath revisions, newly created
compound/reference contracts and bound schema/object inheritance remain
open; no Windows native runtime claim.

Latest granular compound/fixed schema/active ancestry checkpoint:
A04/A05 stable named member-only journal deltas and guarded parent groups;
A04/A06/A07 fixed existing typed schema reuse with explicit default
snapshots and compound/reference creation in the no-removal scope;
A06 exact-effective-contract active schema parent mutation. Linux
NativeAcceptance 44 PASS / two PERF / 750.3s; ordinary
source/compiler/DLL access audit clean, scalar journal 226B at 15/405.
General shape-changing contract rebind, reference lifetime for all
dynamic declarations, intermediate compound structure identities,
new schema nominal/compound/reference authoring and native Windows
runtime remain pending.

Latest nominal authoring and optional ancestry checkpoint: A05/A06/A07
new native compound/reference/Kind fields with confirmed dynamic
schema/object identity in the no-removal scope; existing structured refs
can select those confirmed objects; A06 guarded optional primitive
schema expansion with read-only unset consumer fields. Existing named
member deltas remain verified. Linux NativeAcceptance 45 PASS / two PERF /
706.6s; ordinary source/compiler/project DLL access audit clean, scalar
journal 226B at 15/405. Next: dynamic-created named member deltas, editable
optional inherited fields, direct reference selection and reference-aware
deletion proof, Kind declaration/contract creation and broader ABI
rebinding. Native Windows runtime unverified.

Latest created compound / optional inheritance / native Kind checkpoint:
A04/A05 created compound values initialize named paths atomically and
merge independent leaf deltas with structural Undo; A06 version-bound
optional inherited primitive values on direct local leaf consumers,
clear-before-reparent and target-only draft overlap; A06/A08 new Kind
declarations, stable member ID/numeric reservation and display-only
reorder/rename. The existing closed-literal deletion proof remains;
reference-aware deletion in the authored nominal scope is not complete.
Next boundaries: broader incoming reference/dependency proof for retirement,
dynamic reference selection, inherited ancestor/effective-value propagation,
and existing Kind/member-set/ABI evolution.

Linux NativeAcceptance: 45 PASS / two PERF / 715.1s, source/compiler/DLL
ordinary-operation syscall audit clean, zero remaining owned processes.
Median warm reopen 3.2/3.1ms, durable ack 5.35/4.8ms, scalar journal
226B for 15/405 objects. Not a native Windows measurement.

Latest closed reference lifetime / additive Kind checkpoint: an explicit
`--integrated-data-only` admission proves no opaque authored bodies or
metadata/external pack inputs, then allows eligible captured primitive
leaf retirement/Undo only when the confirmed reverse native datum index
has no incoming references. Mutable direct/compound/array roots update
incrementally; retired IDs cannot be reintroduced by stale drafts.
Newly created Kind contracts in fresh nominal-authoring baselines allow
additive IDs with stable existing numbers/type and native explicit Build.
General authored-project dependency proof, complex object retirement,
existing Kind member retirement, standalone Information declaration
creation and Module declaration/provider/ABI editing were still open at that checkpoint.

Cumulative Linux NativeAcceptance: 46 PASS / two PERF / 761.6s, ordinary
source/compile/DLL syscall audit passed, zero remaining owned test
processes. Existing 15/405-object scalar journal remains 226B. Windows
host runtime remains unverified for these new slices.

Workspace architecture refinement: the server no longer tracks visible panels;
read missing authorized data statelessly, receive confirmed and proposal
events by authenticated project session, and retain all draft detection in
the browser. The dirty-object/virtual-claim broad-phase index selects the
exact affected-target narrow phase, including hidden documents. A cached
panel close/reopen has no server request. Same-tab transport reconnect
refreshes requested documents, retains stale draft bases, and parks
incompatible fields. This is not persistent offline editing or production
authorization. Next local core features remain standalone Information and
Module declaration/contract/provider authoring.

Cumulative Linux NativeAcceptance 47 PASS / two PERF / 769.1s; no
ordinary source/compiler/DLL access, zero residual owned processes.
15/405 cached reopen 0.4/0.3ms with no panel network requests,
scalar journal 226B. Native Windows runtime unverified.

Latest native contract authoring checkpoint: local standalone Information
declarations share original native field contracts and distinct generated
value/reference identities, support additive fields before structured
use and object reuse; structured dependency locks and target-only schema
conflicts preserve old drafts. Module declarations select exact captured
required functions, typed interface and independent compatible default
providers. A new standalone-schema object may attach one confirmed module,
with native Planner execution selection. New C# function signatures may
use those confirmed nominal identities, and actual native final Build plus
existing independent module Compile/Run verifies interface dispatch.
Next: Module requirement-set growth, include/default/explicit provider
and inherited owner editing; Information defaults/contract migration,
nominal Blueprint signatures and remaining lifecycle proof.

Full Linux NativeAcceptance 48 PASS / 802.3s, 86 owned descendants
reaped and 0 remaining. Ordinary source/compiler/project DLL syscall
audit passed at 15 and 405 objects; cached reopen median 0.25/0.3ms
with zero panel traffic; scalar journal frame remains 226B.
Native Windows runtime remains unverified for this slice.

Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo builds passed
with zero warnings/errors.


Scoped native contract evolution checkpoint: standalone Information
direct local object consumers now participate in atomic shared primitive
field additions when the exact structured dependency index permits it.
Nominal references/compounds and typed signature users lock that route.
New Module requirement additions validate all known attached owners using
native Planner for each approved target. A fresh unattached child can
extend a shape-locked parent with disjoint required slots; explicit owner
provider override/reset follows existing native precedence. Descendant
metadata updates are indexed and permission-scoped. No unconfirmed values,
window presence, raw source writes or ordinary compiler access.
Next local roadmap priorities: Information defaults/field removal or
migration only under stronger dependency proof, module include and
existing/inherited owner lifecycle, provider creation, and broader typed
Blueprint contracts/graph editing. Keep general authored-code references
outside any unproven migration/retirement path.

Validation: Linux all 48 acceptance groups passed cumulatively across
the 42-PASS initial suite and focused remaining/retested sections.
Both interrupted suite runs exposed tests forming drafts before the
peer's confirmed schema/child projection; exact waits were added and
both affected sections passed. No uninterrupted full-suite pass claimed.
Successful focused processes reaped; ordinary source/compiler/DLL
audit passed, 226B scalar frame unchanged. Win-x64 NativeAcceptance,
LocalWebProbe and LegacyDemo builds passed, no native Windows run.
See NativeAcceptance/COVERAGE.md for precise evidence.


Native Module composition and scoped function evolution checkpoint:
multiple native include edges to disjoint shape-locked sources; indexed
descendant default projection; eligible captured direct object Module
attachment and compatible descendant rebind with exact owner overrides;
never-used own requirement removal and restartable Undo; then a native
unbound C# declaration and primitive signature update before the first
confirmed Blueprint call, exact call contract validation and monotonic
ABI lock including archived call cells. No source edits or compiler
work during Save. Explicit Build reconstructs native declarations and
executes them under the existing approval boundary. Existing linked ABI
migration, arbitrary source consumers and broader declaration reuse
remain refused. Next local roadmap: native field defaults/removal and
typed migrations only under explicit complete dependency proof, more
native graph branches/ports, function relationship and target variants.

Uninterrupted Linux NativeAcceptance: 49 PASS / 882.7s, 90 owned
descendants reaped, zero remaining. Ordinary source/compiler/project
DLL syscall audit passed; 15/405 median cached reopen 0.3/0.3ms, scalar
frame 226B. Win-x64 NativeAcceptance, LocalWebProbe, LegacyDemo builds
passed, zero warnings/errors. Native Windows runtime remains unverified.

Connected contract and control-flow checkpoint: exact named primitive
parameter permutation and grouped Undo for unbound-origin linked
functions only under a positive closed authored-source proof. Indexed
active and archived call sites carry exact current native signatures;
their typed bindings and execution edges remain unchanged. A confirmed
opaque body closes migration rather than inferring arbitrary source
dependencies. Native nested bool condition + exclusive true/false cells
insert at an eligible serial edge, retain three source records and one
grouped removal/Undo. Next: actual native ref/out local storage,
definite-assignment and return/export dataflow, wider control-flow
profiles, and explicit typed connected migration with stronger consumer
proof. Do not claim arbitrary authored-code ABI rewriting.

Validation: uninterrupted Linux NativeAcceptance **51 PASS / 1027.2s**,
96 descendants reaped and zero remaining. Ordinary syscall audit passed
(no source opens, compiler executions or project DLL opens after
readiness); 226B scalar frames and zero warm panel traffic. Win-x64
NativeAcceptance, LocalWebProbe and LegacyDemo builds passed with zero
warnings/errors; native Windows runtime not yet rerun. See
NativeAcceptance/COVERAGE.md for measured timings and concrete scope.

Native I/O checkpoint: created C# and Blueprint primitive value/ref/out
contracts now use the original native signature, typed caller storage
and named out exports. In serial admitted graphs an exact previously
executed output slot can supply a value or ref in an existing call;
new calls initially select mandatory/nominal/named-out storage; root input storage can
be passed by ref, and generated root named exports are separately
editable. No new execution-language model: one CLR return plus native
out fields. Dependent producer removal is refused, grouped lifecycle
retains the binding, and invalid C# is rejected only by explicit Build.
Remaining: existing arbitrary root/private output editing, local and
alias authoring, broader linked role migration under proven complete
dependency/storage rules, execution-enum/async and other native
vertical-cell profiles. Avoid inventing a freeform flow UI.

Validation: uninterrupted Linux 52 PASS / 1055.6s, 102 descendants
reaped, zero remaining. Ordinary syscall audit passed; 226B scalar
frames, zero cached panel traffic. Win-x64 NativeAcceptance,
LocalWebProbe and LegacyDemo compiled with zero warnings/errors,
native Windows runtime unverified. See NativeAcceptance/COVERAGE.md.

Imported native graph checkpoint: remove the artificial requirement for
a removable compound in integrated multi-scope admission. Native
proofs admit direct owned ordinary roots; existing serial roots expose
primitive initialized/alias storage and set/return/named export editing,
with true root ref binding and native execution. Nonserial code-only
switch/async roots preserve their exact topology and allow source-only
editing followed by explicit native Build/Run. Next: create/remove
stable local/alias declarations and native set cells, ordinary imported
and private typed call/output editing, execution enum and async
structure authoring only under existing native port/continuation/
completion contracts, not a freeform control-flow UI. Retain the
same confirmed-delta and client-local broad/narrow conflict model.

Validation: uninterrupted Linux NativeAcceptance 54 PASS / 1150.3s,
111 descendants reaped, zero remaining; ordinary source/compiler/DLL
syscall audit passed, scalar journal frame 226B and zero cached panel
traffic. Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo
cross-builds passed with zero warnings/errors; native Windows runtime
not yet checked. See NativeAcceptance/COVERAGE.md.

Native storage lifecycle and route checkpoint: stable root local and
alias declaration creation, independently confirmed initializer/source,
reference-protected atomic presence/Undo, replay and true slot semantics.
Existing small native switch/async roots expose proven destination
changes on their fixed next/case/default/completion ports with exact
previous-destination Undo, no new syntax or execution semantics.
Remaining next: native set cell creation/lifecycle, broader local
metadata/type and private scope editing; explicit enum/async member
and port authoring with native output/continuation proofs, not an
invented freeform flow model.

Validation: uninterrupted Linux NativeAcceptance 56 PASS / 1244.5s,
121 descendants reaped, zero remaining. Ordinary source/compiler/
project DLL syscall audit passed, 226B scalar frame and zero cached
panel traffic. Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo
cross-builds passed with zero warnings/errors; native Windows runtime
not checked. See NativeAcceptance/COVERAGE.md.

Native Set and port connection checkpoint: native structural value-set
cell on an eligible serial edge, fixed typed local/alias target,
independently editable input and retained-reference protection across
group removal/Undo. Existing declared native case/default/completion
ports can be connected or unbound, exact previous destination and
presence restored; no synthetic execution edges. Preserve native
fixed local type/storage-kind policy. Next native structural gap:
execution enum member metadata/source reapply with exact definition
hashes and dynamic stable port identity; explicit async contract
authoring, private frames and broader native declaration operations.

Validation: uninterrupted Linux NativeAcceptance 57 PASS / 1374.8s,
132 descendants reaped, zero remaining; ordinary source/compiler/DLL
audit passed, scalar frame 226B, zero cached panel traffic.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
passed with zero warnings/errors, native Windows runtime unverified.
See NativeAcceptance/COVERAGE.md.

Native execution enum definition slice: add or remove one stable
member in a bounded direct synchronous switch code contract, requiring
explicit source and definition binding; connected cases and primary
changes are refused. Grouped body reapplication and reversal, exact
private Build node record rebind and dynamic case ports use the same
confirmed journal and original native lowerer. Async definition authoring,
private frames and generalized graph operations remain open.
Next product priority after native semantic coverage: consolidate the
existing generic catalog/UI into practical editor workflows (readable
property, function, graph and relation editing, visual stable-ID
selection and local workspaces) rather than adding isolated fixture
forms. Preserve legacy UI/format and local collaboration boundaries.

Validation: uninterrupted Linux NativeAcceptance 58 PASS / 1410.7s,
140 descendants reaped, zero remaining; ordinary compiler/project DLL
and original source open syscall audit passed. Confirmed enum/body
transaction additionally has its own ordinary-save syscall audit,
consenting peer draft retention and native invalid-body diagnostic.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
passed with zero warnings/errors; native Windows runtime unverified.

Functional workspace parity slice (B02/B03/B04): integrated project
Finder based on the authorized native catalog, separate direct
classification/inheritance/namespace navigation, short names with
stable IDs, bounded Compact/Preview/Data contract browsing, default
schema/property projection and the actual existing editors. Local
panel activation/order/collapse/wide/close and tab-scoped restoration,
dirty/confirmed/pending/conflict display and passive history.
No server panel state or extra source reads. Keep explicit host-approved
Build/Run. Remaining: free-floating pointer placement/resize/snap,
multi-selection real data sheets, comprehensive function-cell visual
editor, native project home and explicit Run/Stop/output presentation.

Validation: uninterrupted Linux NativeAcceptance 59 PASS / 1402.9s,
140 owned descendants reaped, zero remaining. Unchanged scalar journal
frame 226B, zero cached panel traffic, ordinary original-source/compiler/
project DLL audit passed. The richer authorized catalog increases
initial metadata bytes; it does not add ordinary Save or open/close
source reads. Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo
cross-builds passed with zero warnings/errors; native Windows runtime
unverified. See NativeAcceptance/COVERAGE.md for measured payloads.

Floating workspace and vertical-cell checkpoint (B03/B05): local
pointer-captured window drag/resize, edge snapping, independent scroll,
focus/stacking and topmost dismissible menu, role/store-scoped geometry
and view restoration. Default native Blueprint vertical document
attaches existing exact field controls to confirmed qualified cell/
edge/port identities, nested scopes and I/O with native view toggle;
keyed presentation and focused draft preservation. No new authoring
model or server window state. Remaining B03/B05: broader device/IME
validation, native arbitrary cell topology moves/copy and unsupported
private/async graph contracts; richer product home/run/output surface.

Validation: uninterrupted Linux NativeAcceptance 60 PASS / 1438.7s,
143 owned descendants reaped, zero remaining; ordinary original-source,
compiler and DLL audit passed, unchanged 226B frame and zero cached
reopen traffic. Actual floating-pointer and nested branch visual
scenarios verified. New layout introduces small measured browser
presentation overhead (405 six-open median 53.1ms vs prior 19.15ms,
separate acceptance samples). Win-x64 NativeAcceptance, LocalWebProbe
and LegacyDemo cross-builds passed with zero warnings/errors; native
Windows runtime unverified. Exact v821 Library reference transfer
returned proxy tunnel HTTP 403, so no local archive/pixel comparison
is claimed; retain the v821 baseline and source behavior.

Local project home and runtime checkpoint (B01/B08): actual loopback
home lists only host-configured exact-approved project slots and
fixed native new templates; independent real editor documents retain
drafts across navigation, recent IDs local-only, dirty close refused,
source-offline store restart. Explicit Build/Run/Stop and passive Logs
use a separately read and verified exact physical confirmed snapshot,
host console approval of authored changes and the existing Builder.
No browser-specified filesystem paths or arbitrary execution. Remaining
B01/B08: native host picker/Recent management, broader project settings
and native runtime windows/frame/graphics/audio/live streaming logs,
artifact retention policy, real Windows execution and general
production identity. The host selects and trusts project code.

Validation: full uninterrupted Linux NativeAcceptance 61 PASS /
1519.7s, 145 descendants reaped, zero remaining. Home exact-snapshot
review, tamper/refusal, independent input, actual Logs/Build/Run and
ordinary source/compiler/DLL audit passed; scalar journal frame 226B
and cached reopen traffic zero. Win-x64 NativeAcceptance,
LocalWebProbe and LegacyDemo cross-builds passed with zero warnings/
errors; native Windows runtime unverified. See NativeAcceptance/
COVERAGE.md for exact regression samples.

Finder creation, native function document and context actions (B02/B05/B06):
the local Finder exposes the existing authorized creation capabilities,
opens the real editor form and uses unchanged confirmed journal commands.
New declarations appear in the same native catalog; classification after
creation remains an explicit relation edit. Function and implementation
windows display the native typed signature, provider/function relationship
and admitted target/source variants; this is a contract document, not a
generated C# preview. Context menus in host-selected Project Home discover
the existing `editorContextMenu` / `editorName` / `provide` metadata of
current-project and direct dependency objects. A bounded direct synchronous
C# self-provider with primitive by-value parameters and return is eligible
for explicit typed invocation (including exact Int64). Other discoverable
contracts are disabled. The selected object, declaration/provider/signature,
arguments, target and exact confirmed revision are bound into the existing
host-console approval and private snapshot; native Planner binding and
typed compile/run check that snapshot. No implicit receiver or source
argument injection, automatic application of results, graph/metadata
editing, or arbitrary source execution route is introduced. Results are
passive Logs output and never a Save. Browsing and Save do not compile.
Outstanding B02/B05/B06 includes original generated code previews,
multiselection/category creation presets, full typed context contracts,
receiver/parameter mapping, effect semantics, and instant calculation
tables. No visual archive comparison or native Windows execution claimed.

Validation of implementation `c51f05d5`: full uninterrupted Linux
NativeAcceptance **62 PASS**, 1563.4 seconds, 146 reaped descendants,
zero remaining. Targeted Finder test 23.6 seconds. Ordinary Save
syscall audit passed (no compiler/project DLL or original source reads).
15/405-object medians: first editable 23.15/31.2 ms, six parallel
37.8/59.45 ms, warm reopen 4.3/3.35 ms, durable ack 7.2/4.95 ms,
peer visible 173.25/171.65 ms, 226-byte journal frame in both.
The paired sample's durable-ack p95 was 829.4/807.1 ms; do not interpret
medians as latency guarantees. NativeAcceptance, LocalWebProbe and
LegacyDemo win-x64 cross-builds all passed; Windows native runtime
remains unverified for this slice.

Typed selection and generated-source preview (B02/B05/B06):
Finder selection is local only, bounded to 32 declarations, retained across
search filters, and supports opening selected documents together. A registered
editor function can bind a top-level nominal information value argument to an
eligible selected object. One exact compatible selected schema is chosen
automatically; multiple matches require an explicit choice. Manual nested
compound values and Kind member IDs use the existing nominal CLR contract,
including exact Int64 handling. The approved invocation carries selected
identities, not dirty data; the isolated confirmed snapshot independently
validates schema identity/origin and explicit values. Runtime live information
references, arrays, module/function handles and unsupported provider forms
remain explicitly unavailable in this context invocation path. The native
ObjectModel contract requires an actual caller-owned live instance and does
not define automatic construction from declaration IDs or snapshots (see
`docs/BLUEPRINT_NODE_TIME_PROPERTIES.md`); no such conversion is invented.
Editor registration is distinct from ordinary project Run and does not
authorize code automatically.

The Blueprint document has an on-demand generated C# snapshot using the
existing native assembler over confirmed graph and authored records, with
revision label and no compiler, DLL, or source reread. It does not export
unsaved local input or create a second draft; Save remains the normal
confirmed journal operation. Unsupported native lowering returns a refusal.
Outstanding: unsaved source preview without sending private edits, general
live reference/session input binding, original editor runtime/design
context distinction beyond existing registration, and unimplemented native
graph forms. Native Windows runtime still requires verification.

Validation of implementation `03729464`: full uninterrupted Linux
NativeAcceptance **62 PASS**, 1570.8 seconds, 148 descendants reaped,
zero remaining. Expanded focused Finder scenario 59.5 seconds, actual
primitive/compound invocation, selection ambiguity and wrong nominal
type refusal, preview request contains only ID, no compiler or original
source access in preview, explicit final Build/Run after Save. LegacyDemo
`typed-smoke` also passed. NativeAcceptance, LocalWebProbe and LegacyDemo
win-x64 cross-builds passed, zero warnings/errors. Native Windows runtime
unverified for this slice. 15/405-object medians: first usable
25.2/25.55ms, six parallel 49.8/53ms, warm reopen 4.9/3.8ms,
durable ack 6.5/5.25ms (p95 796.7/788.3ms), peer visible
162.1/170.65ms, unchanged 226-byte journal frame. No compiler, project
DLL or original source reads after ordinary-edit readiness in the syscall
audit. These are Linux samples, not Windows claims or latency guarantees.

Native project/pack View presentation (B01/B03/B04/B10): the approved
integrated import now accepts actual registered `view` declarations and
keeps the full native Builder validation/source approval. Existing
`editorName`, `editorWindow` and independent `editorMain` metadata select
card/table presentation. A project-owned View may use one explicit local
object and inherit one inert template from a declared direct dependency
pack under the existing native `extends` metadata semantics. Direct pack
View/object pairs are read-only according to the underlying pack role.
Unsupported layout strings, executable or more complex View structures,
missing targets, non-authorized identities and ambiguous opening assignments
do not get a runnable presentation. Universal remains available.

The selected View is a local presentation ID on the existing editor
document, not a second object or new draft. Card/table changes arrange the
same native property controls; all Save, conflict, permission, revision
and history behavior remains exactly that of the underlying object.
A View is not a write-authority grant. Opening/switching cached views is
local and layout selection is restored with ordinary local window state.
Distinct bound objects have independent windows. Same-object simultaneous
multiple presentation instances, direct View definition authoring, and
pack-defined arbitrary renderer/module execution (including the legacy
ElementView live workspace ABI) remain outside this slice. This does not
pretend the old single-field read-only card/table is an arbitrary UI
function compiler, nor does it redefine game/runtime View lifetime.

The synthetic real-format fixture uses a pack-defined table template and
multiple project-owned bound Views; its reusable pack function and native
View linkage are consumed only by a separately host-approved explicit
Build/Run. No compiler or project DLL is needed to construct/edit/show
the Views. Original source stays read-only; unapproved authored renderer
code never runs during UI activity.

Validation of implementation `1896350e` (View slice `25731a37` plus popup
command-order correction): first full run stopped at the existing pointer
collapse assertion after 57 PASS because the new menu item preceded the
ordinary collapse command. Preserved the original ordering and limited
the additional menu to eligible objects; focused floating-window
regression passed (53.9 s). Final full uninterrupted Linux NativeAcceptance
**63 PASS**, 1496.1 seconds, 149 descendants reaped, zero remaining.
Focused project-views passed (38.0 s). NativeAcceptance, LocalWebProbe and
LegacyDemo win-x64 cross-builds passed, zero warnings/errors; native Windows
runtime remains unverified. 15/405-object medians: first usable
26.95/26.4ms, six parallel 41.05/50.25ms, warm reopen 3.2/3ms,
durable ack 4.95/5.35ms (p95 728/790.1ms), peer visible 179.85/170.35ms,
unchanged 226-byte journal frame. Ordinary-edit syscall audit passed.

Native View editing and independent presentation instances (B10):
existing eligible locally owned inert View declarations expose a grouped
`$view-settings` command for native `editorName`, `editorWindow`, and
`editorMain` metadata. The virtual version-zero target preserves existing
journal baseline identity; exact typed settings, original dependency
ownership, active opening assignment and revision are validated on
commit and replay. Inherited metadata, explicit disabled menu and absent
startup key remain distinct. No unrelated View is silently modified to
change the opening assignment. The confirmed menu/name update follows
ordinary target-only proposal/vote/append and authorized deltas. Only
explicit Build reconstructs the selected metadata statement(s) in a
private native source tree, retaining the original template, object
relationship and unrelated source bytes.

Independent View windows use browser-local presentation IDs, dimensions
and focus. Multiple windows, including the Universal object window,
borrow the same canonical loaded document and field draft; concurrent
first openings share one read. Scalar/Kind/reference picker controls
mirror the canonical input, Save, rebase, reset and conflict decisions
without creating a second draft or sending View-instance state to the
server. Unsupported compound controls use Universal. Closing an
individual presentation does not discard the canonical draft; local
layout restores authorized instances, with Universal fallback for a
now-disabled presentation. Retained view names update from confirmed
metadata. Explicit disconnect clears presentation instances and session
references. No executable renderer is loaded or compiled by ordinary
opening, switching or Save.

Remaining B10: creation/rebinding/deletion of native View declarations,
full compound control projection and approved arbitrary pack renderer
ABI integration (the legacy ElementView uses actual runtime workspace
handles, not declarative IDs). The current narrow renderer vocabulary
is deliberately the existing card/table data layout; native runtime
instances and authored renderer execution need a separate, explicitly
authorized session rather than an automatic code path.

Validation of implementation `19966e89`: expanded focused project-views
passed (48.3 s); one intermediate test wait was corrected to tolerate the
brief intentionally absent mirror during disabling/re-enabling a View.
Full uninterrupted Linux NativeAcceptance **63 PASS**, 1565.3 seconds,
147 descendants reaped and zero remaining. All three win-x64 cross-builds
passed, zero warnings/errors; native Windows execution unverified.
15/405-object medians: first usable 23.2/27.15ms, six parallel
40.15/49.2ms, warm reopen 3.3/3.05ms, durable ack 6.4/5.35ms
(p95 842/917.5ms), peer visible 178.35/178.85ms, 226-byte journal
frames; ordinary-edit compiler/project DLL/original-source syscall audit
passed. The median is not a latency guarantee.


Native View lifecycle and typed editor projections (B10):
a local View can be created with an explicit name, an admitted inert
direct-dependency template and a captured active local object. Creation
reserves the native declaration ID atomically with its definition.
Rebinding preserves the old object's local draft; confirmed menu and
opening assignments update all presentations without moving or silently
saving that draft. The catalog exposes authorized eligible target
identities, not repeated object values. New Views can be retired and
restored as a single confirmed operation only with positive closed-source
dependency proof; retirement does not discard their confirmed settings
or target. Deleting an object bound by an active View is refused. Imported
View deletion, binding newly created overlay objects and switching
templates are not yet supported. Explicit Build reconstructs native
registered View declarations, metadata and object edges; the retired
declaration is omitted until Undo. Original inputs remain unchanged.

Independent card/table projections now share canonical compound member
and atomic array controls, including local/inherited mode, Save and
reset. No separate draft or per-window server state is introduced.
The existing approved declarative renderer vocabulary remains the limit:
arbitrary authored renderer invocation and runtime workspace-handle
lifetime require a separate trusted execution contract. No compilation
or renderer invocation occurs in ordinary editing or Save.

Historical function documentation / public algorithm projection gate
(B functional editor, C04 Worker/Helper, D02 integration; not yet
restored). Preserve the user's Oct 5 requirement, separate from
generated C# preview. Before restoring it, consult legacy checkpoint
`9d1c85bb` (docs/CHECKPOINT_9.md and CHECKPOINT_9_WORK_LOG.md;
implementation references `ab434f5` and `97e1d61`). The public
source-free semantic algorithm tree identifies qualified functions,
implementation/body-unit variants, typed signatures, branches/loops
and public calls, with bounded subtree/page/depth/node reads and
revision-qualified replacement deltas. Shared function/schema
descriptions and XML tag editor help must retain declaration/schema
origin and the exact accepted revision. Do not disclose private
source, equate generated C# preview with this tree, or present
unverified alias effects/behavior as known. Draft projection is local
to its participant/work context; stale or mismatched contract
publication is refused, not automatically approved.

Acceptance gate for the function/Worker/Helper phase: actual confirmed
human function changes coalesce at Save boundaries into deduplicated
optional Worker maintenance dispatch; not each keystroke or
non-function edit. AI authors supply their projection as part of
their existing task, with no duplicate Worker. Test qualified variant
identity, source-free permission-scoped reads, bounded delta and
recovery on missing/stale revisions, shared descriptions and
inherited XML help, conditional acknowledgment/deduplication and
failure recovery. Verify local draft privacy and ordinary Save
isolation (no source compilation or project-wide reads), correct
function-only batch dispatch, no invocation from metadata edits,
and explicit human review of mismatched contracts. Existing service
and account trust boundaries remain; this roadmap entry is not
permission to start a live Agent.

Validation of View lifecycle implementation `24f61889` (roadmap-only
historical projection gate `b42ca7a8`): focused lifecycle Chromium
acceptance passed (36.6 s); uninterrupted full Linux NativeAcceptance
**64 PASS**, 1629.2 s, 149 descendants reaped, zero remaining.
NativeAcceptance, LocalWebProbe and LegacyDemo win-x64 cross-builds
passed with zero warnings/errors; native Windows runtime not executed.
15/405 local-object medians: first editable 20.25/26.75ms, six parallel
40.85/66.85ms, warm reopen 3.25/3.45ms, durable ack 5.65/7.8ms
(p95 759.9/705.7ms), peer visible 182.6/173.35ms. The same 226-byte
journal frame, 132-byte Save response, zero-byte cached reopen;
ordinary-edit syscall audit passed. These are independent regression
samples, not a paired improvement claim. Evidence:
`/tmp/confectory-native-approved-84d636f0caef4ee5971b89453e7eec2e/status.json`
and `integrated-performance.json` in that directory.


Imported View lifetime and confirmed dynamic object binding (B10):
the existing closed-source proof now distinguishes the owner's single
native qualified declaration occurrence from additional references.
An imported local inert View is eligible for retirement only when the
admitted manifests and declarations establish no incoming registered
edge, no extra qualified occurrence, no entry/always/target reach,
known metadata and no opaque authored implementation. A referenced
imported View remains unablatable through both UI and request API.
This conservative slice does not accept arbitrary compiled-code
dependencies. Positive proof is invalidated by opaque body edits.
Created Views retain the existing rules. Retired settings and bindings
remain in the journal; Undo restores the latest confirmed definition,
registration and edge, not baseline settings. The private explicit
Build excludes retired imported View registrations/source and restores
them on Undo; original project files are untouched.

Confirmed local object creation updates the same View binding
eligibility index on append and replay. Catalog deltas update active
creation target pickers without discarding stale or dirty input. A
View bound to a live created object can open a shared editor, edit
data, retire and restore; replay publishes objects before its forward
and reverse edges. Active View prevents object retirement; restoration
requires the target still active, so ambiguous lifetimes are refused.
No ordinary compiler/project reread. The actual ElementView pack's
Create/Bind/Poll/Layout/Labels/Input/Info/Close contracts require borrowed
EditWorkspace/runtime handles, not an ID or arbitrary JSON renderer.
Do not call them as automatic browser code or invent a replacement
ABI. The admitted declarative card/table projection remains distinct.

Approved project settings / runtime job lifecycle (B01/B08/A01/A13):
the local host home now exposes a read-only projection of the exact
admitted project manifest, version, description, standalone entry,
native target mapping and registered pack identities/versions/direct
dependency relations. It is captured once from the approved baseline;
the browser gets no host file paths or source and settings navigation
does not write the journal. Target selection is a local per-project
preference, checked against admitted available targets on each open;
it does not alter the source manifest or authorize a Build. Pack
registration changes, package installation/version replacement,
editable manifest metadata and project/runtime object context
lifecycle remain open. Independent project's approved build/run
status is visible in its own tab, including while another project
is active; hidden active jobs alone receive bounded read-only status
polls, not editor-window or draft notifications. Console approval,
exact snapshot capture and isolated Stop semantics remain unchanged.

Validation of implementation `bb182113`: focused imported View
lifecycle (25.1 s) and home runtime/settings (74.1 s) passed; two
intermediate waits/replay ordering were corrected. Full uninterrupted
Linux NativeAcceptance **64 PASS**, 1514.6 s, 151 descendants reaped,
zero remaining, including concurrent real approved Build/Run.
NativeAcceptance, LocalWebProbe and LegacyDemo win-x64 cross-builds
passed, zero warnings/errors; native Windows not executed. Ordinary
syscall audit passed. 15/405-object medians: first editable
22.85/26.95 ms, six parallel 40.7/52.8 ms, warm reopen 4.65/3.25 ms,
durable ack 5.6/6.9 ms (p95 703.3/830.1 ms), peer visible
171.95/176.6 ms, stable 226-byte journal frame, 132-byte Save response,
zero cached reopen network bytes. Separate regression samples, not
a paired improvement claim. Evidence:
`/tmp/confectory-native-approved-00b5d96332c341788925eecbc6333cb8/status.json`
and `integrated-performance.json` in the same directory.


Host-selected native pack configuration (A01/B01/B08):
new host console command names exact project slot and expected
confirmed revision. One previously captured, explicitly selected
isolated entry pack can be registered-only, disabled, installed
with an exact native direct dependency or explicitly selected as
the entry. The selected approved target subset is recorded in the
same atomic journal target. No arbitrary path, download, source
migration or client role grant. Ordinary edits/drafts remain
independent; full-role readers see approved candidate status and
settings from the confirmed configuration. Browser cannot propose
or submit the host target. Replay reads the existing baseline
and journal, no original source. Explicit Build writes the native
manifest in a private tree, independently parses/verifies it and
requires the configured target. The host approval inspection names
the actual candidate/version, effective entry, mode and target
set; execution remains separate exact approval of that snapshot.

Current boundary: candidate registry locator and every source byte
must be within the already approved captured root; dependency must
be unused before activation and structurally isolated (one direct
zero-argument int/void function and matching common C# provider).
This is not general new-pack import into an existing store, package
version/update/installation management or arbitrary external
contracts. No new writable cross-pack capability is inferred from
the configuration. Source catalog remembers an inactive approved
candidate as read-only rather than pretending it is installed.

Native runtime Stage integration (A13/B08): allow admitted native
stage composition declarations as read-only semantic catalog
metadata, without inventing declaration-to-live-handle mapping.
The actual existing Stage, RuntimeBase, RealTimeUpdate,
ProjectExecution and FileStream pack contracts run through the
original Builder under explicit host approval. The trusted
fixture uses the original StageLab scoped provider selections,
two isolated scalar instances, explicit Enter/Stop/Close and
stale epoch handling, preserved return and value initialized from
confirmed native object field. No special host emulation of Stage
or auto execution on editing. Capture inactive external Android/
browser C# variants and allow shared alternate locator only on
one external implementation; actual target choices remain the
original admitted .NET portable/Windows/Linux mapping. No editable
shared path or new Android/browser execution support. Runtime
interaction/graphics/hosted instance control, general Stage
declaration authoring, external launches and mod loading remain
separate future gates.

Validation of implementation `db9a650b`: focused local pack
configuration (74.6 s); focused native Stage (46.5 s), after
restoring the original consumer-scope provider declarations rather
than inventing new defaults. Uninterrupted full Linux
NativeAcceptance **66 PASS**, 1618.9 s, 154 descendants reaped,
zero remaining. NativeAcceptance, LocalWebProbe and LegacyDemo
win-x64 cross-builds passed, zero warnings/errors. Native Windows
runtime not executed. Ordinary-edit syscall audit passed.
15/405 local-object medians: first editable 23.7/26.75 ms, six parallel
33.8/48 ms, warm reopen 4.65/3 ms, durable ack 8.05/5.85 ms
(p95 710.9/705.7 ms), peer visible 176.1/184.95 ms;
226-byte journal frame, 132-byte response, zero cached reopen bytes.
Independent regression samples, not paired performance claim.
Evidence: `/tmp/confectory-native-approved-cc830c94ae7e4f46b17da934b3c587d6/status.json`
and `integrated-performance.json` in the same directory.

New local pack capture and replacement (A01/B01/B08): host catalog
explicitly names disjoint local source roots and manifest identities
for one new isolated entry namespace, without requiring a baseline
registry locator. Host console inspection records candidate metadata
and exact content/physical observation approval. Separate approval
re-observes the same files, requires unchanged project revision and
identity, then appends bounded complete exact native bytes (64 KiB)
in one confirmed journal record. No source is compiled or copied
back to original roots. Compatible replacement preserves namespace,
entry/provider and public signature, rejects version reuse with
different bytes and supports explicitly approved exact rollback.
Already prepared snapshot uses its old accepted bytes even after
replacement. Reconstruct registers the current version's exact
private manifest and dependency only when configured. Local object
drafts unaffected; automatic editor capabilities not broadened.
Browser catalog and history project read-only accepted metadata,
never the raw source pack receipt. General dependency graphs and
new package acquisition remain restricted.

Interactive native Stage slice (A13/B08): host opt-in slot selects
the existing explicit approved Build/Run snapshot in a distinct
interactive mode. The native planner must resolve the exact
fixed adapter source and typed Stage API provider identities
before build/launch; changed entry text is refused. The actual
native runtime process owns two independently created Stage/
RuntimeBase scalar instances and returns their real lifecycle
status/epoch/value. Two browser controls issue bounded typed
commands through the host authority (not project tokens), with
one pending command, current sequence and sequence-correlated receipt, exact long
transport and stale epoch rejection. Native Finish closes all
instances; existing owned-process Stop cancels. Runtime values are
ephemeral and never mutate confirmed editor data. A concurrent
ordinary Save preserves the running snapshot revision. No arbitrary
runtime code injection or dynamic game-specific rendering. General
Stage transitions/scheduling/hook controls, runtime resources/
graphics/input streams, object model instance selection, longer
runtime ownership and native Windows verification remain open.

Validation of `496b30ed` + `246d1427`: final focused local pack
import/replacement/rollback (54.6 s) and interactive native Stage
(95.8 s) passed. An intermediate Stage native compiler diagnostic
required use of the actual available native imports (no LINQ
assumption); the changed-adapter refusal was then exposed with a
safe UI reason rather than raw child diagnostics. Full uninterrupted
Linux NativeAcceptance **68 PASS**, 1704.3 s, 158 descendants reaped,
zero remaining. NativeAcceptance, LocalWebProbe and LegacyDemo
win-x64 cross-builds passed, zero warnings/errors; Windows native
runtime remains unverified. Ordinary-edit syscall audit passed.
15/405 local-object medians: first editable 34.7/23 ms, six parallel
41.35/55.65 ms, warm reopen 3.15/3.1 ms, durable ack 4.75/5.1 ms
(p95 674.4/700.2 ms), peer visible 178.15/180.55 ms; stable 226-byte
journal frame, 132-byte Save response, zero cached reopen bytes.
Independent regression sample, not a paired speedup claim.
Evidence: `/tmp/confectory-native-approved-eccfe98b7d324b9fa7d0fa91b8f28f20/status.json`
and `integrated-performance.json` in the same directory.


Local pack graph and native Stage expansion (A01/A13/B08):
explicit host-selected root entry and disjoint selected dependencies
form one approved native function-only pack closure. Native Registry,
RegistryValidation and Planner prove exact dependency versions, all
declared provider/target bindings, and no unregistered sources.
Compatible replacement binds the entire graph in one confirmed
revision; previous namespace/version bytes cannot change. Transitive
catalog metadata is read-only, original input roots remain untouched,
and earlier prepared native execution snapshots stay independent.
The admitted closure is bounded to eight packs with direct functions,
primitive/array contracts, simple C# providers and target variants.
Broader native declaration kinds, external package acquisition and
multiple independently installed closures are not covered.

Interactive Stage uses the original typed Transition, Advance,
Subscribe, Poll and Unsubscribe contracts in the same approved owner
process. Both epochs and the sequence are checked for transitions;
fixed-step counts come from native RealTimeUpdate, not simulated UI
timers. The non-owning subscription remains valid across Stop/return,
can be released independently, and never owns the model. No new
runtime drawing, arbitrary callback registration, live resource
injection or graphical render surface is claimed. These are local
host-only bounded controls, not Internet collaboration.

### Historical collaboration criteria (October 4 correction; C04/C05)

This is a future acceptance gate, not a newly implemented feature.
Do not restore the superseded egg/YogiBox interface, Worker-to-Helper
promotion or direct user-facing Worker conversations. Every Helper
is a supervisor; the Main Helper also has chief-executor authority,
the exclusive Augment role and an overall orders journal, and may
recruit its own Workers. Teams are flexible, not a fixed hierarchy
of user-visible Worker chats. Present actual Worker status dots and
hover detail beneath their responsible Helper, and the responsible
Helper's icon on edited objects. Save the initial recruitment
profile (immutable personality/speciality) separately from scoped
memory; retain eligible shared task/project context without exposing
private memory or credentials.

Reuse the established native contracts rather than invent new
authority: [Helper](../packs/helper/README.md),
[WorkerTasks](../packs/worker-tasks/README.md),
[Checkpoint 6](../docs/CHECKPOINT_6.md) and
[chief-only Augment](../docs/CHECKPOINT_8.md).
When a supervisor is confirmed failed/ended and the chief remains
available, explicit chief-authorized temporary replacement from
the saved recruitment profile inherits the active Task and live
Worker identities, not copied execution. Advance the controller
epoch/lease atomically, reject stale commands and callbacks, and
allow an original returning supervisor to observe until an explicit
current handoff. No overlapping command authority, guessed death
from latency, implicit replay, duplicate Worker execution, or
automatic permanent promotion. Chief disappearance and provider
resume still need separate settled policies. Verify the authority,
recruitment and handoff chain with native acceptance; distinguish
real task lifecycle from simulated provider outputs and actual
approved external-provider integration. Worker source contribution
review remains separate from normal owner Save.

Validation of `3fab127a` + `fcbf4a7c`: graph-focused real browser
and Build/Run passed (72.8 s); Stage-focused passed (105.2 s)
after correcting an initial test expectation: native Subscribe begins
at the current revision and Poll returns only changed values, not an
immediate initial snapshot. Full Linux NativeAcceptance **69 PASS**,
1783.5 s, 163 descendants reaped, zero remaining. NativeAcceptance,
LocalWebProbe and LegacyDemo win-x64 cross-builds passed (zero
warnings/errors); native Windows runtime remains unverified.
Ordinary-edit syscall audit (15 and 405 objects): zero original source
opens, compiler execve, project DLL opens. Medians 15/405: first
editable 19.65/26.15 ms, six parallel 30.8/46.1 ms, warm reopen
3.9/3 ms, durable ack 7/6.2 ms (p95 695.6/713 ms), peer visible
172.85/175.5 ms. Confirmed frame 226 bytes, Save response 132 bytes,
warm cached reopen response 0 bytes. Independent regression sample,
not a paired performance improvement claim.
Evidence: `/tmp/confectory-native-approved-4d271b4b7cda477ebdd8cf55a1945924/status.json`
and its `integrated-performance.json`.

Next local collaboration entry gate: explicit host-admitted project
participant identities and least-privilege roles, with real isolated
browser sessions and scoped revoke/reconnect/replay. Existing local
target-only conflict/confirmed-delta transport is the foundation;
do not add panel presence, public Internet, or AI/Worker authority
before this boundary. Broader pack declaration admission and native
graphical Stage rendering remain expressly incomplete.

### Creator-enrolled local collaboration (C01/C02)

Opt-in at new managed overlay initialization, the host proves a
creator secret against its immutable baseline-bound digest. The
existing private OS-owned store and unchanged source admission
remain the authority boundary; a legacy unbound overlay cannot
be claimed by adding the hash, nor an enrolled one by omitting or
changing it. This is trusted local owner/caller proof, not
third-party authorship proof or Internet authentication. Owner
console alone issues bounded one-time invitations, distinct
participant credentials and explicit editor/viewer transitions
or revoke. Participant identities are stable during a process;
role transition cancels pending negotiation and forces same-ID
reconnect without submitting retained drafts. Scoped viewer sees
only a selected object's plain scalar data, no rich cross-object
schema/source/reference/history projection. Existing local
broad/narrow draft comparison and no server panel state remain.
Membership is intentionally ephemeral across restart; the creator
and confirmed project data persist. Fresh admission is required.
No LAN or Internet listener change.

Remaining C01/C02: durable owner-authorized membership and
credential retirement/reconnect, bounded scoped writer permissions
with structural dependencies, multi-project participant management
and real local-network transport with an approved security model.
C03 recovery and history remain their own boundary. Do not add
external provider or Internet collaboration prematurely.

Validation of `1e3cc382`: final focused native browser participant
lifecycle and exact owner Build/Run **PASS** (52.0 s). Initial
focused assertion identified a dirty field retaining its internal
write flag after downgrade; the field is now explicitly nonwritable
until authorized reconnect, with parked draft retained. Owner
identity binds the immutable baseline and journal scope rather than
a separate optional marker. Full uninterrupted Linux NativeAcceptance
**70 PASS**, 1916.8 s, 167 descendants reaped, zero remaining.
NativeAcceptance, LocalWebProbe and LegacyDemo win-x64 cross-builds
passed, zero warnings/errors. Native Windows execution not claimed.
Linux syscall audit: zero original source reads, compiler execve
and project DLL opens in ordinary edits. 15/405 object medians:
first editable 23.05/24.4ms, six parallel 39.55/59.5ms,
warm reopen 4.75/3.35ms, durable ack 5.1/6.3ms
(p95 885.2/796.5ms), peer visible 170.45/178.7ms, 226-byte
journal frame, 132-byte response, 0 warm-open response bytes.
Independent regression sample; not a paired speedup claim.
Evidence: `/tmp/confectory-native-approved-30e08aafa7eb423d946a39626c762529/status.json`
and `integrated-performance.json` in the same directory.

### Durable local collaboration continuity and private TLS transport (C01/C02/C05)

New creator-enrolled stores bind a separate required collaboration
journal to their immutable approved project baseline. Owner-issued
membership, digest-only credentials, scope, role and terminal
revocation persist independently of project edit revisions. Partial
authority history fails closed rather than truncating to an older
grant; original source and confirmed project data stay unchanged.
Fresh invitations are process-local. A reconnect within the existing
session lease fences the old generation, cancels unsettled consent
and obtains current authorized state without resubmitting a local
draft; after expiry or restart the durable credential admits a fresh
session. Prior ephemeral enrollment is not auto-migrated.

The optional second participant listener is exact host-configured
local private IPv4 TLS, concrete subnet and IP certificate, and only
explicit enabled creator-unlocked durable project routes. Owner
administrative routes and owner editor credentials remain loopback
only. Actual two independent Chromium contexts exercise the second
TLS listener at loopback with exact synthetic fixture certificate
trust, not physical two-device traffic. No public listener,
forwarding, trust installation or remote authentication. Actual
native LAN and native Windows execution remain acceptance gates.

Project shared chat and single opaque attachment use the same
owner-private collaboration journal, independently of project
declarations and Build/Run. Full participants get current-session
live messages, not historical pages or earlier-session attachments.
Only creator has the durable paged archive. Scoped observer does not
receive chat; no personal archive is automatic. Save remains the
same local broad/narrow collision/target-only workflow. Bounded
membership/chat retention limits, credential rotation and explicit
archive lifecycle, wider granular ACLs, and physical LAN validation
remain open. Helper/Worker/Augment roles are still separate gates.

Validation of `3bca5806`: focused persistent participant lifecycle
PASS (final authority/partial-tail gate 61.8 s); isolated second TLS
listener with actual Chromium chat/reconnect/attachment PASS
(18.2 s before final archive pagination; final suite includes it).
Full uninterrupted Linux NativeAcceptance **71 PASS**, 1875.0 s,
171 descendants reaped, zero remaining. NativeAcceptance,
LocalWebProbe and LegacyDemo win-x64 cross-builds passed, zero
warnings/errors. Native Windows and actual two-device private LAN
are unverified; only loopback second TLS port was bound in the
cloud test. No production certificate trust settings changed.
Linux ordinary-edit syscall audit: zero original source opens,
compiler execve and project DLL opens. 15/405 object medians:
first editable 25.2/38.2 ms, six parallel 71.8/63.1 ms,
warm reopen 4.95/3.3 ms, durable ack 8.7/5.75 ms
(p95 805.8/1020.7 ms), peer visible 168.2/181.6 ms,
226-byte journal frame, 132-byte Save response and zero cached
reopen response bytes. Connect response adds 83 bytes of session
capability flags. Independent regression sample, not a paired
improvement claim.
Evidence: `/tmp/confectory-native-approved-00e291dccd474de184d60cd7b1d2ce1a/status.json`
and `integrated-performance.json` in the same directory.

### Native local supervision and owner participant audit (C04/C05)

The host home projects current member role/revocation/connectivity
and the durable last-50 authority transitions without credential
digests, guest history or panel presence. Creator-only explicit
local supervision uses separate native process/storage, not the
project runtime entry. Fixed embedded original Helper, Agent,
WorkerTasks and FileStream sources plus the supervision example's
deterministic provider/policy/verifier are compiled only on
explicit start. No live model, project source payload, external
message or source mutation. Actual Helper profiles, current
responsible team, Worker dots/hover and native task goal/status/
progress/review are displayed with separate chief journal. Main
Helper own Worker and chief-only Augment authorization tested.
Ordinary Helper own Worker, explicit failed/ended temporary
recovery from immutable recruitment template, same active
Worker/task/run identity, stale actor/epoch refusal and explicit
original return use the original native contracts. Slow/unreachable
is not death. Helper Talk uses native Agent/Helper with deterministic
reply, never direct Worker chat or promotion. Diagnostic result
requires native VerifyCompletion; rejection retains it. No project
change, no Worker source proposal/adoption yet. Ordinary Save
remains separate while supervision is active; native reopening
retains task lineage without duplicate provider dispatch.

Next C04/C05 gates: actual Worker structured source/delta proposal
and owner review/accept/reject/Undo through confirmed revision
architecture (not the legacy global Apply loop); responsible icon
on truly edited objects; source-free public function/schema
projection callback only for confirmed human function changes,
batched at Save boundary, AI author supplies projection in same
existing task; real Augment native generation and selection into
ordinary tasks without automatic source commit; scoped shared
Helper context and durable conversation provider lifecycle.
No automatic callback/AI dispatch enabled now, no fictitious code
projection or generated idea cards. Native Windows runtime and
physical LAN remain separate acceptance gates.

Validation of `933b4770`: focused real owner browser/native
supervision PASS (69.5 s), direct fixed native sidecar startup and
graceful Close exit 0; first focused test supplied a missing query
parameter and received binder refusal instead of the expected
guest 401, corrected the normal request. Full uninterrupted Linux
NativeAcceptance **72 PASS**, 2094.3 s, 174 descendants reaped,
zero remaining. NativeAcceptance, LocalWebProbe and LegacyDemo
win-x64 cross-builds passed, zero warnings/errors; native Windows
runtime remains unverified. No live model invocation, external
messages or source changes. Linux ordinary edit trace has zero
original source opens, compiler execve and project DLL opens.
15/405 object medians: first editable 27.7/24.7 ms, six parallel
47.7/59.05 ms, warm reopen 4.15/3.6 ms, durable ack 6.85/7.05 ms
(p95 820.6/926 ms), peer visible 179.35/173 ms, journal frame
226 bytes, Save response 132 bytes and zero warm-open response bytes.
Independent regression sample, not a paired optimization claim.
Evidence: `/tmp/confectory-native-approved-12c0ce5a30434f0a9f82c9e853f43d7f/status.json`
and `integrated-performance.json`.


### Confirmed Worker scalar review and native Augment narrative tasks (C04/C05)

Fixed native local Worker task with one existing writable int/bool/string
object field: explicit task/start/release, current revision and typed
result, friendly owner before/after review, existing local-draft
protection, normal target-only preflight and closed-peer conflict,
confirmed journal receipt with Worker/Task/Helper provenance, exact
native completion verification. Withdrawal invalidates the outstanding
approval and cancels pending negotiation without touching confirmed
data. No ordinary Save review or compiler. Native Augment original
pack uses an explicit selected read-only projection of confirmed scalar
metadata, planner-proven provider bindings and deterministic local
narrative cards. Chief-only open/reroll/skip/select generates an
actual native ready Task, no automatic staging or commit. Field-version
stale selection fails, duplicate card selection does not duplicate
Task, history reopens. This slice does not authorize generated code,
multi-target Worker changes, automatic function projection callbacks,
live providers or Internet. General implementation/review of narrative
tasks remains open. The earlier diagnostic-only limitation above is
superseded for this narrow scalar/narrative scope.

Validation of `3fd5eee8`: uninterrupted Linux native C#
acceptance **73 PASS**, 2085.0 s, 177 owned descendants reaped,
zero remaining; both local-supervision and new Worker/Augment
browser tests passed. Linux ordinary edit trace still records zero
compiler process/project DLL/source opens after readiness. Integrated
15/405 objects median warm reopen 4.55/3.35 ms, six-panel editable
40.8/55.55 ms, durable ack 7.3/8.15 ms, peer visibility 167.15/165.2 ms
and 226-byte ordinary frames. Ack p95 947.1/1012.2 ms is reported,
not hidden; these are Linux local measurements, not a Windows claim.
NativeAcceptance, LocalWebProbe and LegacyDemo win-x64 cross-builds
all passed with zero warnings/errors. Native Windows execution is
not verified for this slice.

### Atomic Worker groups and confirmed public function projection (C04)

Native deterministic Worker can now propose 2–8 independently writable
primitive fields, with an exact owner-selected subset, shared grouped
target-only preflight, local dirty target comparison, one durable
confirmed group and explicit full-vs-partial completion receipt.
Dependency-coupled and source/structural changes remain refused.
The historical Checkpoint 9 source-free selected-C# syntax projector is
actually reused. Direct admitted function/schema descriptions and
XML help are shared as text; exact qualified local C# contract/body
variants have source-free bounded projections and a separate durable
derived journal. A creator-authorized explicit local callback drains
coalesced confirmed human body changes; host opt-in automatic local
callback does the same, never processing typing or unrelated data.
No compilation, source-file writes, behavior claim or live model.
Unsupported contract/import/source identity transitions must not serve
an old tree. Newly created/Blueprint functions, live dependency help,
description authoring/inherited help, AI-authored function plus own
projection in one existing task, full browse/delta pagination and
structural multi-target Worker proposals remain open. The queue does
not recruit duplicate maintenance for future Worker-origin function
revisions. The automatic callback is the deterministic local parser,
not automatic external Worker dispatch.

Validation of `b43ae8ea`: full uninterrupted Linux NativeAcceptance
**74 PASS**, 2202.9 s, 178 owned descendants reaped, zero remaining.
An earlier full attempt caught an extra metadata property on ordinary
structural notices; restored the original notice shape. Another caught
an overly broad affected-target intersection blocking independent
compound leaves; scoped the additional guard specifically to Worker
groups, and the existing compound-path focused acceptance passed
before the complete regression. Source-free and Worker group actual
browser scenarios passed, as did the ordinary Save Linux trace (no
compiler/project DLL/original source opens). 15/405-object median
warm window reopen 3.90/3.75 ms, six editable panels 46.95/49.65 ms,
durable ack 7.55/7.55 ms, peer visibility 170.60/171.05 ms,
226-byte ordinary frames; durable ack p95 910.9/848.2 ms.
These measurements are Linux only. All three win-x64 builds
(NativeAcceptance, LocalWebProbe, LegacyDemo) passed 0 warnings/errors;
native Windows execution for this revision remains unverified.

### Authored Worker projection, native graph projection and scoped Helper conversation (C04/C05)

Actual fixed native Worker task produces a narrow direct zero-input
int literal-return body change and its own exact source-free outline.
The existing owner review and target-only collaboration authorize
the combined result; one confirmed journal frame includes the body
and Worker projection receipt. No duplicate maintenance, source
write, compile or live provider. Reopen reconstructs the accepted
outline; explicit native Build consumes the changed body. Native
Blueprint public projection reads confirmed scoped graph identities,
typed ports/output bindings, ordered/control connections, local
types and safe intent without literals/source paths/code, and
explicitly labels authored cells behavior-unverified. Exact original
compound topology removal is a bounded dependency-coupled Worker
operation with child-version proof, human effect review, no partial
selection, group conflict and ordinary Undo; newly modified
topologies and arbitrary structural groups remain refused.

Use original native Helper ProjectContext and RememberScoped for
private project conversation and Worker preparation. No private
Inspect/Talk memory shortcut, always current durable project with
common/legacy memory excluded. Explicit remember/context commands,
a completed local mock user/reply turn persisted as one native
project-scoped memory entry, reopening without provider replay;
selected owning Helper context follows the original task even
under temporary supervision. More general source generation,
AI-generated behavior validation, Blueprint authored-cell algorithm
outlines, generalized coupled schema/reference/contract proposals,
editable/inherited descriptions, shared/common memory policy and real
authorized provider integration remain open. No direct Worker chat
or promotion, no external messages.

Validation of `34c920d3`: focused scoped Helper/Worker context
and conversation 126.6 s; authored Worker/Blueprint/compound
actual browser and Build/Run 109.9 s. Full uninterrupted Linux
NativeAcceptance **75 PASS**, 2266.9 s, 179 owned descendants
reaped, zero remaining. Ordinary Save syscall audit records zero
compiler/project DLL/original source opens; the Worker approval and
graph projection trace also verifies no new compiler process or
original source access. 15/405-object median warm reopen 3.5/3.3 ms,
six editable panels 44.4/54.75 ms, durable ack 6.8/7.3 ms,
peer visibility 175.95/181.3 ms, 226-byte ordinary frames;
durable ack p95 833.1/847.6 ms. Linux-only measurement.
NativeAcceptance, LocalWebProbe, LegacyDemo win-x64 cross-builds
passed 0 warnings/errors; Windows native runtime remains unverified.


### Independent Agent profiles and offline connection lifecycle (D02)

The native AIConnection and inherited Codex/Responses configuration
declarations supply the public connection-method/settings metadata.
An optional host-private profile journal is independent of project
stores and can be opened with zero projects. Save stores only typed
public setting values, credential binding names and installation IDs.
An explicit bounded, cancellable check uses a host-approved exact
native CLI executable for version only, or an owned protocol fixture.
No secret resolution, account read, login/device flow, live provider
request, tool execution or project content transfer is authorized.
The fixture's initialize/config-read and MCP/plugin refusal are
not a claim of live Codex protocol compatibility. Recorded supported
version is historical, not a current provider support promise.

Connection evidence is revision-specific, expiring and session-only;
disconnect/cancel and stale-result suppression are separate from
configuration persistence. Explicit current fixed local mock binding
is required to start native creator-only Helper supervision in the
opt-in host configuration. Active bound supervision fences changes.
The guest cannot see private profiles, and ordinary project saves
remain unaffected. Remaining D02: actual owner-approved installed
protocol compatibility, explicit account/device authentication,
credential storage/resolution policy, effective configuration/model
and MCP/tool permission, separately authorized per-request project
content and usage, real provider conversation/task integration and
native platform verification. Do not restore shared private sockets,
assume receipt means a Helper reply, or start live execution from
settings save.

Validation of `4da82658`: focused Agent browser acceptance passed
in 73.6 seconds (6 owned descendants reaped, 0 remaining); complete
Linux NativeAcceptance **76 PASS**, 2328.8 seconds, 184 descendants
reaped, 0 remaining. NativeAcceptance, LocalWebProbe, LegacyDemo and
the owned AgentVersionFixture win-x64 assembly cross-builds passed,
zero warnings/errors. Native Windows runtime and a real installed
external provider were not executed. Ordinary-edit syscall audit
reported no compiler process, project DLL access or original source
opens after readiness. 15/405-object warm reopen 4.6/3.15 ms,
six parallel editable 41.35/52.75 ms, durable Save acknowledgment
7.35/5.6 ms (p95 849.9/807.4 ms), peer visible 170.25/175.6 ms,
226-byte journal frames; regression samples, not a paired speedup.
Evidence: `/tmp/confectory-native-approved-8b815707616c4ebea498548b9db78423/status.json`
and `integrated-performance.json` in that directory.

### Owned fixture authentication and scoped project session (D02)

Separate explicit fixture-device begin and completion consent now
exercises the already approved owned local process's bounded
login/start, fixture consent and account/read sequence. The global
authenticated session is bound to the exact configuration version and
current checked receipt, expires, and never survives restart.
Legacy installed-CLI version-only evidence is not authentication.
No real device code, credential, controller, login or live provider
request is produced. The host's creator-enrolled project must be
independently bound and explicitly approve an exact eligible
local scalar read scope; optional candidate preview is separately
consented. Identical current scope is reusable without prompting,
expanded scope replaces the prior one, and scope identifiers cannot
cross project/object/field or privilege. Revoke/expiry/profile
revision/recheck/disconnect/restart invalidate authorization.
The fixture scope reads only native confirmed values; preview uses
the established deterministic Worker scalar recipe without generating
a commit-capable receipt, executing external tools, modifying drafts
or calling a real provider. It does not replace the existing native
Helper and Worker review pipeline. Real provider authentication,
actual account verification/scoped tool and usage grants, approved
live calls and integration remain deferred.

Consolidated native Windows acceptance entry is the original .NET
runner (optional checked-in PowerShell wrapper), with a documented
manual disposable new-project editor launch and explicit original
source import/Build/Run boundaries.

Validation of `50b413bf`: focused Agent authorization Chromium
acceptance passed, 55.8 seconds, 7 descendants reaped and 0 remaining.
Uninterrupted Linux NativeAcceptance **77 PASS**, 2374.4 seconds,
182 descendants reaped and 0 remaining. NativeAcceptance,
LocalWebProbe, LegacyDemo and AgentVersionFixture win-x64 assembly
cross-builds passed, zero warnings/errors. Actual native Windows
execution and the PowerShell wrapper were not executed here.
Ordinary-edit syscall audit passed (no compiler, project DLL, or
original-source opens after readiness). 15/405 object warm reopen
4.2/3.6 ms, six parallel editable 52.45/100.5 ms, durable Save ack
6.7/7.9 ms (p95 944.6/802 ms), peer visible 171.5/160.3 ms, both
226-byte journal frames; independent samples, not a paired speedup.
Evidence: `/tmp/confectory-native-approved-63d41598fd6e4c20a4d8e9fb2c10ea2b/status.json`
and `integrated-performance.json` therein.

### Owned fixture scoped subprocess turn (D02)

Building on fixture authentication and exact project permission,
an actual fresh owned stdio fixture performs a version/policy
handshake, requests only the authorized current confirmed scalar,
and optionally requests a typed unconfirmed candidate checked by
the existing Worker scalar recipe. Exact semantic target, basis,
message sequence, arguments, tool budget and result are checked;
unknown tool/target/invalid draft refusals, cancellation, expiration,
revocation and final version/value/type freshness are explicit.
No project snapshot, local draft, account secrets, live tools,
arbitrary network, commit capability or actual Codex inference.
The fixture is not the historical native live-provider adapter,
nor a Worker Task/receipt and cannot enter the confirmed journal.
Remaining provider parity still includes actual installed protocol
and account evidence, consent-bound tools/model/usage and real
Agent/Helper integration, which need separate real-provider
authorization and verification; do not infer those from fixture
success. The stable published Windows milestone is held at
`ba017b7a` until user results or explicit release.

Validation of local checkpoint `477c14a8`: focused owned-turn
Chromium acceptance passed (71.6 s before the test delay was
lengthened; final code included in full run). Uninterrupted Linux
NativeAcceptance **78 PASS**, 2434.3 s, 184 descendants reaped,
0 remaining. NativeAcceptance, LocalWebProbe, LegacyDemo and
AgentVersionFixture win-x64 assembly builds passed, zero warnings
or errors. Native Windows runtime not executed. Ordinary-edit
syscall audit passed; no compiler, project DLL or original-source
opens after readiness. 15/405-object warm reopen 3.75/3.85 ms,
six parallel editable 46.35/57.7 ms, durable Save ack 8.9/6.7 ms
(p95 904.5/950.5 ms), peer visible 179.6/171.45 ms, same 226-byte
journal frames. Independent regression samples, not a speedup.
Evidence: `/tmp/confectory-native-approved-367c0518a3d54c0eab0d124c0ad4a02b/status.json`
and `integrated-performance.json` therein.

### AI-free project and native global Helper (C04/C05/D02)

A project with no supervision opt-in remains the ordinary native
creation/editor/Save/Build/Run path regardless of independent global
Agent configuration. Actual Home labels the absence of supervision.
A separate opt-in private global Helper store and explicitly checked
local mock Agent session compile the original Helper, Agent and
FileStream contracts without project or Worker admission. Immutable
global recruitment, exact preview including only explicitly selected
common memory plus completed same-Helper history, separate approval,
cancel and actual completed local provider events, bounded per-Helper
hashed history CAS/restart, stale physical history and separate
project/global/case-distinct identity verified against synthetic
fixtures. Same visible Helper IDs across two project stores and
global context do not alias. Global scope does not bind a project.
No arbitrary provider, account, external credential or live call.
One Agent profile per current global session, not durable per-Helper
Agent assignment. Shared global-to-project membership/common-memory
permission, reassignment, richer history paging/recovery and actual
live provider integration are remaining requirements.

The shared editor Save boundary remains one confirmed semantic
journal independent of AI. Historic Confectory.Save's source-draft
Write/Read/Restore ABI is not the confirmed journal and is not
silently restored; client-private recovery/compatible shared Save
facade remains open. Global memory/history uses native FileStream
CAS independently; never submitted as project edits. See README
for explicit manual no-AI/new project and global workflow.

Validation of local checkpoint `6517d0e8`: focused global Helper
Chromium test passed 145.1 s; final additional AI-free source/Agent
access audit covered by uninterrupted full Linux NativeAcceptance
**79 PASS**, 2749.9 s, 186 descendants reaped, zero remaining.
All four NativeAcceptance, LocalWebProbe, LegacyDemo and
AgentVersionFixture win-x64 assembly builds passed, zero warnings
or errors. Native Windows runtime not executed. Ordinary-edit
syscall trace passed; separate AI-free Save trace found no compiler,
Agent/Helper or original-source opens. 15/405-object warm reopen
4.8/3.25 ms, six parallel editable 37.6/58.4 ms, durable ack
6.3/6.7 ms (p95 925.7/934.2 ms), peer visible 163.4/177.7 ms,
both 226-byte journal frames. Independent regression samples only.
Evidence: `/tmp/confectory-native-approved-a23b8e69fcf74eefa1b8ff9ce495bc42/status.json`
and `integrated-performance.json` therein. Published branch unchanged.

### Browser-private Save boundary and cold draft recovery (A02/A12/C02)

The original embedded Confectory.Save declarations are parsed with
the native parser and their exact signatures verified; the integrated
browser implements a local semantic adapter of Location, Read,
Write/WriteChecked, Restore and Acknowledge. It is independent of
AI and distinct from the new confirmed journal; legacy file-backed
EditWorkspace body execution or automatic migration is explicitly
not claimed. Record includes net typed candidate/raw input, exact
prior target version/value and dependency basis, compatible contract,
and local target identity. Origin/profile + managed-store +
participant identity and individually leased record IDs separate
users/projects/tabs. Cooperating Web Locks plus exact local-storage
checked write, bounded storage, failure warning and explicit
checkpoint close; no server draft upload. Single inactive record
cold restore before polling, multiple records explicit choice.
Only currently authorized selected documents are queried; matching
confirmed values acknowledge, stale values require explicit rebase,
parked creation/unknown or Worker-approved forms remain manual
rather than implicitly becoming new submissions. Restored dirty
closed panels participate in the existing local broad/narrow conflict
model. Actual private browser and server restart and AI-free Home
close/reopen are covered by NativeAcceptance. Remaining: native
legacy source-draft migration (not auto), generalized safe recovery
of dynamic creation forms/worker review receipts, encrypted local
storage/device transfer and workspace layout policy. No change to
the published Windows milestone.

Validation of local checkpoints `5d0fd04e` and `a42041e3`:
focused actual persistent-profile and AI-free Home browser recovery
passed (29.5 s before final readiness and fixed TLS asset refinements).
Uninterrupted final Linux NativeAcceptance **80 PASS**, 2668.1 s,
205 descendants reaped, 0 remaining. NativeAcceptance, LocalWebProbe,
LegacyDemo and AgentVersionFixture win-x64 assembly builds passed,
zero warnings/errors. Native Windows runtime not executed. Ordinary
edit syscall audit passed. 15/405-object warm reopen 4.85/3.45 ms,
six parallel editable 40.55/51.75 ms, durable ack 6.25/5.85 ms
(p95 849.5/921.5 ms), peer visible 170.95/176.05 ms, same
226-byte journal frames and 132-byte Save response; the native Save
metadata adds 521 bytes to the connect response, nothing to ordinary
Save. Independent samples, not a paired performance claim.
Evidence: `/tmp/confectory-native-approved-3e821530d2f54606a7cff7ba60ed2cce/status.json`
and `integrated-performance.json` therein. The published Windows
acceptance milestone is unchanged.

### Local Helper/participant workspace presentation (C01/C04/C05, editor parity)

The project Home uses compact Helper and participant tiles, native Worker
status dots, and an anchored profile card that can be entered without
closing and dismisses on leaving, Escape, pointer-outside, viewport
change, project switch or loss of visibility. A real active task's
typed semantic targets render current responsible Helper/controller
badges in the owner's Finder and object windows; when the assignment
ends the existing confirmed Worker provenance remains. Both views
consume the existing native runtime state, not a second task model.
The owner-only Helper sidebar floats over rather than reflows the
workspace, and detailed supervision commands are explicitly collapsed.
Awaiting-review tasks have a compact selection and still use the
existing Worker review/normal target-only conflict path. A human
property Save never opens review.

Direct project Helper conversation selects a real Helper, not a Worker,
uses Enter to send and Shift+Enter for line breaks, ignores IME
composition and repeated key events, and keeps per-project/per-Helper
input until an exact completed conversation response. The local
sidecar exposes the completed conversation sequence so unrelated
commands cannot create spurious unread responses. Hidden project or
Helper responses are indicated locally; returning to the selected
conversation marks it read. Existing global Helper Enter only prepares
the already required approval; it does not approve or start execution.
Human project chat is an independent local dock inside each workspace,
with unread counts on Home tabs and existing host/guest history
semantics. Neither visibility nor panel state is registered in the
server's edit conflict model. No external provider call or new
authority is enabled.

This is behavior parity against the existing legacy source
(`examples/editor-home/ui/v508-runtime.js` participant hover and
`helper-agents.js` composer); the v821 archive was not available in
this checkout for pixel comparison. Local unread and conversation
composer drafts are tab/workspace state, not a durable unread service
or cross-device chat-draft synchronization. Live-provider identity,
remote notifications and actual native Windows runtime remain separate.

Validation of local checkpoints `475a9319` and `75abc964`:
the new actual two-browser `helper-workspace` section passed on the final
implementation (72.7 s). The first consolidated Linux attempt completed
60 PASS lines before an existing chat recovery Save confirmation timed
out. Its journal did not record the attempted change. The identical
`local-chat-transport` section subsequently passed three independent
runs (24.6, 41.2, 18.2 s); that one timeout's precise cause is unproved,
not reclassified as success. During focused continuation,
`agent-connections` also exposed the native supervision closing
boundary: Observe could publish closed before its cleanup task completed
and while the Agent profile still held an active supervision lease.
The local status now reports finishing until that task completes, without
loosening the existing Agent disconnect/bind gate. The actual
Agent connection test then passed (160.9 s), and final focused continuation
completed all 18 remaining sections (19 PASS lines, 1602.7 s, 132
descendants reaped, zero remaining) including local supervision, global
Helper keyboard approval, Worker review, public projection, private
Save, pack/Stage, Views, and performance. Thus all 81 expected distinct
PASS lines were observed across the consolidated attempt and independent
focused completions, **not one uninterrupted final consolidated pass**.
NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
win-x64 assembly builds on the final code all passed with zero
warnings/errors. Native Windows runtime was not executed.

Final focused performance: 15/405-object warm reopen median 3.45/4.55 ms,
six parallel editable 54.3/71.85 ms, durable ack 8.25/11.45 ms
(p95 1764.9/1088.7 ms), peer visible 161.2/162.8 ms, same 226-byte
journal frame and 132-byte Save response. Linux syscall audit passed:
no compiler process/project DLL/source opens after readiness. Separate
samples, not a paired timing improvement claim.

Local evidence: failed consolidated
`/tmp/confectory-native-approved-88b12727e73042e4a14d026277e2301f/status.json`;
successful chat reruns
`/tmp/confectory-native-approved-90a94a5aa11c4ed08bb8e990868e9955/status.json`,
`/tmp/confectory-native-approved-8366faf27f32462bbadd615d2b03e9ce/status.json`,
`/tmp/confectory-native-approved-581c620c6350459aa12b3c1f44d25252/status.json`;
final Helper workspace
`/tmp/confectory-native-approved-c25175f7d58d4f90a9f8299fbbe7caa2/status.json`;
Agent closure
`/tmp/confectory-native-approved-29ecfcf71b544ddda3f3db8843925a96/status.json`;
performance
`/tmp/confectory-native-approved-708ecd82467a4841a9677fe75fa0dcc4/integrated-performance.json`.
Full focused run list: `/tmp/confectory-helper-final-focused.log`.
Final cross-build log: `/tmp/confectory-helper-final-win-builds.log`.
No push; the published Windows milestone remains intentionally pinned.

### Deterministic collaboration reconnect acceptance and local authority display

The chat transport timeout was traced to the test's temporary Home
credential bootstrap opening a real writer iframe. Closing the Home
browser context can lose the iframe's best-effort pagehide request;
the old generation remains a required consent participant until its
lease expires. A deterministic regression simulates loss of that
disconnect request at the transport boundary and observes the retained
writer through its actual authenticated session, the real owner vote,
the guest's unsent pending proposal, and zero journal frames. Explicit
release cancels that proposal, preserves its draft, and fences the old
generation. A new proposal with the actual connected writer commits
once without an expiry timer or blind retry. Both real test bootstrap
paths now wait for the normal explicit close and verify server release.
The product's conservative 40-second transport grace and all consent
requirements are unchanged.

Creator-enrolled local Home now offers explicit participant role
preview and confirmation. The host-only endpoint reuses existing
durable participant mutation under the current member version and
creator-unlocked slot. It can downgrade/upgrade an existing full
member or revoke; a scoped viewer can only be revoked (new scope
requires a new invitation). The TLS participant listener remains
restricted to participant routes, and guest credentials cannot access
the host controls. Stale versions, including away-and-back revisions,
are refused. The owner's result/audit is private; the old member
session loses its authority, and the member's own newly authenticated
role is displayed on reconnect. There is no broadcast of membership
audit or hidden project data. Ownership transfer, inviting through
browser UI and production networking remain separate.

The local character display preference follows `docs/helper-agents.md`:
it hides personality presentation without changing the native immutable
recruitment profile, scoped memory, exact local request context or
provider permission. Actual supervisor/work-controller relationships and
status remain visible regardless. The current native model has no
separate optional affinity/character relationship field, and none is
invented. The setting is per browser origin/profile, not shared project
state. No external provider execution.

Native Windows milestone `ba017b7a` owner-run result: 32 PASS in
587.9 s, then `semantic-relationships` stopped at the native acceptance
observer's `File.ReadAllBytes(confirmed.journal)`. This is not evidence
of a failed engine Save. The active Windows journal handle requests
read/write access with read-only sharing; the ordinary
`File.ReadAllBytes` observer also requests read-only sharing, which
cannot coexist with the already-open write access. NativeAcceptance's
quiescent receipt observer now requests read access only with
`FileShare.ReadWrite`, reads a bounded exact observed length, rejects
length changes without retry, and retains journal header, full frame
checksum and sequence assertions. The same observer handles the live
Agent journal and baseline reads; snapshot hashing rejects length
changes too. Deliberate offline corruption/recovery assertions retain
their original strict access. The engine's Windows writer and ACL
checks are unmodified. On actual Windows the semantic relationship
scenario additionally requires a second write handle to be refused
while read-only frame observation succeeds. This new assertion needs
native Windows execution; cross-build alone does not prove it.

### Validation and Windows rerun handoff

The prior chat timeout lacked a captured vote trace; its orphan-writer
mechanism was reproduced deterministically and the actual fixture's
unacknowledged bootstrap lifetime was eliminated rather than weakening
the production consent model. Focused transport passed (25.8 s), creator
role controls passed (95.7 s), and character presentation/actual native
context passed (101.5 s). Uninterrupted Linux NativeAcceptance of the
production code at `fb1d01ef`: **81 PASS**, 3601.0 s. After the Windows
test-only observer correction, uninterrupted Linux NativeAcceptance at
`dfdde71a`: **81 PASS**, 3724.0 s, 208 descendants reaped, 0 remaining.
All four final win-x64 assembly builds (NativeAcceptance, LocalWebProbe,
LegacyDemo, AgentVersionFixture) succeeded with zero warnings/errors.
Native Windows runtime is still to be retested on the new revision.

Final Linux 15/405-object warm reopen median 5.65/4.6 ms, six
parallel editable 63.4/83.55 ms, durable ack 12.05/7.45 ms
(p95 1059.7/1332.6 ms), peer visible 159.35/158.95 ms, identical
226-byte confirmed frames and 132-byte Save response. Linux syscall
audit confirmed zero compiler, project DLL and original source opens
after readiness. Not a paired timing improvement claim. Self-role
metadata adds 23 bytes to the non-enrolled connect response only.

Evidence:
`/tmp/confectory-native-approved-ea082f5137b548e9aa555262a51da7d3/status.json`;
`/tmp/confectory-native-approved-e07faf78a08246bdb46192f7a9f5cc59/status.json`;
`/tmp/confectory-native-approved-e07faf78a08246bdb46192f7a9f5cc59/integrated-performance.json`;
`/tmp/confectory-windows-observer-win-builds.log`.

Focused Windows rerun from repository root:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --section=semantic-relationships
```

Full Windows acceptance (same existing native entry point):

```powershell
& .\headless-core\NativeAcceptance\Run-Windows.ps1
```

The focused case verifies the live read-only observer and second-writer
exclusion as well as the actual relation edits, restart and Build/Run.
Only the full command checks the later scenarios not reached on the
previous native Windows run.

### B07 managed resource browser and AI-free example

Initial native resource copy/list/preview slice uses the existing
ProjectResources selected File item contract (stable ID, name, MIME
metadata, size, SHA-256, modified time, canonical padded base64url).
The legacy provider writes source-root `resources.v1.json`; the
reconstructed editor must preserve admitted original bytes, so the
managed store uses the same confirmed revision engine in an independent
`resources.journal`. This is not legacy format migration or a second
project declaration model. Only the local Home operator/creator
may read or import the copies from their approved project. No browser
path, guest upload, external URL, renderer execution, source mutation
or project build is triggered. One exact item/command/expected
resource revision at a time; 512 KiB file limit (fits existing 1 MiB
journal frame), 4 MiB decoded total, 64 items. List/open reads
do not create empty storage. The physical accepted copy journal and
post-append prefix are checked; corrupt frames, incomplete tails or
invalid directory/link occupants fail closed. As for the old optional
resource store, an externally deleted whole optional journal across
restart cannot be distinguished from never-created storage, so there
is no claim of recovery from arbitrary same-account deletion or power
loss. Cooperating private store and its existing exclusive writer
boundary apply; no automated repair.

The actual Home resource panel uses native File selection or one
dropped File, explicit import, name search/type/size metadata,
strict UTF-8 literal preview to 64 KiB, and explicit byte download
after verifying ID/size/hash. No HTML/image/archive/Office/PDF/3D
execution is introduced. Draft File and exact request stay client-side
until explicit submit, failure retains them, and stale revision
does not auto-rebase. Project switching and auxiliary panel
closure leave other inputs intact. Logical folders have stable independent IDs and parent edges; import
captures the selected destination. Explicit rename/move and subtree
removal are small metadata events, not repeated copy bytes. Removed
copies remain immutable tombstones counted against the storage budget.
Undo checks exact latest mutations (including ABA changes); independent
changes survive, and cycle, missing parent, stale revision and orphan
cases fail closed. Folder limit 64, layout history 256 commands and
physical resource journal limit 16 MiB. No garbage collection is
implied. The native ProjectResources contract has no established typed
runtime asset binding; no new one is invented.

The explicit local editor package path reconstructs native declaration
files at an exact approved confirmed revision, with a separately exact
resource revision. It includes active copied assets and folder edges,
not private drafts, history, deleted copies, credentials, participant
identities, or a runtime executable. A manifest binds every included
byte to the operator-selected receipt digest. Restore accepts only a
fresh disjoint directory and original project bytes are never written.
It creates native source and a new managed store/catalog (new revision
history); the catalog is published last. Creator-enrolled export is
not admitted by this offline path; no authority or collaboration
migration is implied. Partial destination after failure cannot be
opened through a published catalog and is not silently cleaned up.
No legacy `resources.v1.json` migration, guest asset permission,
power-failure guarantee, runtime asset use or OS-native drag/download
dialog verification is claimed.

`--prepare-local-editor-example NEW_DIRECTORY` generates a
self-contained native Counter Studio source with the existing .NET
targets, a schema/object and trusted Main function reading its
confirmed public catalog. It emits the exact local Home catalog
and disjoint managed path, with no optional AI or external
connection. No existing destination is accepted. The actual
Finder and field editing, resource import, explicit console-approved
Run and source-offline/restart behavior are documented in
[Counter Studio](examples/CounterStudio/README.md). The managed
asset journal is not an execution input.


Validation of local checkpoint `1e8bb1a7`: focused actual editor
example **PASS**, 70.5 s. Final uninterrupted Linux NativeAcceptance
**82 PASS**, 4229.6 s, 210 descendants reaped and 0 remaining.
Includes actual new resource import/receipt replay, source-offline
reopen and invalid occupant refusal, exact confirmed sample Run
(`Counter: 9`) while Count 99 remains a local unconfirmed input.
All four final win-x64 assembly builds succeeded with zero warnings
and errors; native Windows runtime not executed.

Final Linux performance 15/405 objects: warm reopen median
4.45/3.95 ms, six parallel editable 60.65/70.45 ms, durable ack
10.3/9.4 ms (p95 2285.4/994.8 ms), peer visible 156.05/167.1 ms,
same 226-byte confirmed delta and 132-byte Save response. Linux
syscall audit passed, zero compiler/project DLL/original-source
opens after readiness. Separate samples, not a paired gain claim.
Evidence:
`/tmp/confectory-native-approved-407ff6c75f4046ada5305cc10245d4bf/status.json`;
`/tmp/confectory-native-approved-75aca22de0d546b0b40b171d99ebc9eb/status.json`;
`/tmp/confectory-native-approved-75aca22de0d546b0b40b171d99ebc9eb/integrated-performance.json`;
`/tmp/confectory-resource-example-win-builds.log`.
The remote Windows targeted rerun milestone `00ae4630` remains
intentionally unchanged; this work is local only.

#### B07 folder and native source package acceptance

Local implementation checkpoint `9b21a21b050c0672da1ac801cdfefc89e43dcd29`.
The new native `--section=resource-layout` passed 2 groups in 73.6 s
on Linux Chromium, including active asset tampering with an unchanged
receipt, exact no-overwrite refusal, new managed history, and explicit
host-approved restored Counter Studio Run (`Counter: 7`).
Full uninterrupted native C# acceptance completed with 84 PASS lines in
3615.9 s (Linux Chromium, 213 owned descendants reaped, 0 remaining).
Evidence: `/tmp/confectory-native-approved-e505d68d973b4511bcdf645ef5675c30`
(`acceptance.log`, `status.json`, `integrated-performance.json`).
Four Release win-x64 cross-builds (NativeAcceptance, LocalWebProbe,
LegacyDemo, AgentVersionFixture) succeeded with 0 warnings/errors.
No native Windows execution of this change yet.

The separate integrated performance check for 15/405 objects retains
226-byte median journal frames, warm reopen medians 4.85/4.05 ms and
durable save ack medians 9.95/8.50 ms; p95 ack 888.6/2689.9 ms shows
substantial outliers. Linux syscall audit reports 0 original source
opens, compiler execve and project DLL opens after readiness for both.
Those are integrated scalar-edit timings, not resource layout or package
export benchmarks. Remote Windows rerun milestone remains untouched.

#### B07 native resource migration and runtime packaging

The legacy pack's `Request` is an owner-bound source-local copy
provider, not a runtime resource loader. Explicit read-only v1
migration to a new source package validates the original manifest
bytes, ProjectManager identity, selected catalog digest and canonical
per-item/last import receipts. Version 2, unsupported sidecars,
oversized copies and occupied managed resource history are refused.
No native identity or legacy update history is migrated.

Explicit exported native runtime packages use the already approved
Builder and .NET final target, and separate exact resource revision.
Only default runtime files are exported, along with a file receipt and
active copied bytes. Existing WebUI file-backed descriptor rows allow
an expressly authored consumer to select those stable IDs and verify
real bytes; MIME is inert octet-stream. No inferred general typed
asset field semantics, renderer execution, or pack/mod loader.
Portable and Windows target CLR artifacts require .NET 10; native
Linux launcher remains target-owned. No self-contained deployment,
installer or code signing. Native mod requirements remain bounded by
MOD_EXTENSION_BOUNDARY rather than inventing a loader or security
policy. See LocalWebProbe README for host-only commands and limits.

#### B07 native migration/runtime acceptance

Implementation checkpoint `f9f4f3b5cb937d49c8b5f3cff89cfbbd1ea071b6`.
Focused `runtime-package`: 2 PASS, 70.6 s; native v1 proof and
sidecar refusal, source package restore, portable CLR relocation,
Linux launcher, actual native WebUI file-backed resource lookup
and modified-byte rejection. Four win-x64 builds 0 warnings/errors.
The full suite continued in its original process despite a cancelled
monitoring call; it completed uninterrupted with **86 PASS** in
3645.0 s. Evidence: `/tmp/confectory-native-approved-895c288533f74296b88b814384ef1117`.
Both 15 and 405-object ordinary save audits had zero original source
opens, compiler execve, and project DLL opens; median durable ack
11.30/10.55 ms, p95 933.5/986.3 ms; journal frame 226 B. This is
Linux-only evidence, not Windows execution or package performance.

#### Local editor launch/build/export integration priority

The native runtime and resource slices are verified, but previously
required manual catalog construction and a disconnected offline
export. The next local product boundary is the host-only
`--prepare-local-editor-new` / `--prepare-local-editor-project`
preparation and the actual Home Export action integrated with the
existing approved Build job. Fresh workspace/source/store/output
locations stay separate. Resource revision is captured under the
same project gate as the detached confirmed declaration snapshot;
its exact digest and host-selected output path are part of the
approval. Later saves or resource edits cannot alter the approved
snapshot. No browser paths or bytes, automatic execution, ordinary
Save compile, creator-enrolled migration or mod policy.

Remaining high-priority local fidelity: host-native desktop/file
association and selection workflow (Windows native verification
required); actual v821 side-by-side visual and interaction validation
including multi-window/menu/popup details; richer resource presentation
and reference controls only where native contracts exist. Prefer these
real user-facing gaps over speculative mod loader or authorization
policy, which still require a separate user decision.

Launch/Export implementation checkpoint
`65ba5fea47c38b1e41c85b8485e829732620e0f3`.
Focused `home-runtime-export`: 1 PASS, 61.2 s
(`/tmp/confectory-native-approved-5e57bec7f4434de18942832686ddedbc`);
the actual browser requests the approved resource revision, a later
asset import remains live but is excluded from the earlier package,
and unsaved Count=99 is preserved while the exported program prints
confirmed Count=9. Exact path, stale revision and editor-credential
refusals pass, with native restart and both preparation paths.
Full uninterrupted Linux NativeAcceptance: **87 PASS**, 3508.3 s,
evidence `/tmp/confectory-native-approved-2382a6e8575e43ed97feedf12a33ebdf`.
Four win-x64 cross-builds succeeded (0 warnings/errors). Normal
15/405-object audits: original source opens, compiler execve and
project DLL opens 0; 226 B frames; median durable ack 9.15/8.25 ms,
p95 850.1/1175.7 ms. No native Windows execution or old desktop
visual claim. Publication remains pinned at `00ae4630`.

#### Local launch and v821 document hierarchy

The host-only PowerShell launcher prepares/opens a selected approved
project directly, invokes the OS default browser after the loopback
listener is ready, and uses a short-lived one-use launch fragment
removed before redemption (not a bearer URL). Replay is refused.
Graceful console quit and launch-mode stdin EOF stop the owned host
without implicit Save or run. Native Windows shell invocation remains
a separate verification gate; the same .NET launch/bootstrap can be
tested with the actual Chromium page using the no-browser switch.

For the v821 reference, the physical attachment was not present in
the accessible local reference/Library folders. The approved
`docs/V821_UI_BASELINE.md` and original repository editor source
(`examples/editor-home/ui/style.css`, existing Blueprint code) were
used to identify a concrete gap: the previously flat branch list and
one inline input/output string. Reconstructed native bool branch
scopes with provably disjoint linear arms use local condition tabs,
separate action titles, and actual left/right typed pins. Shared or
ambiguous routes retain the full explicit existing native projection.
Branch tab selection and local draft markers do not touch server
state or rewrite the graph. No attachment/pixel match or historical
WebView2 implementation claim; no source persistence path is revived.

Focused launch acceptance: 1 PASS 19.2 s (actual Chromium bootstrap,
foreign-origin/occupied-port refusal, graceful quit and EOF).
Supplementary Linux OS shell dispatch test invoked the actual default
launch path through a controlled BROWSER setting to an isolated
headless Chromium (CDP confirmed selected project readiness and fragment
removal), evidence `/tmp/confectory-shell-launch.2pl1QY/observed.log`.
This is not an OS desktop default association or native Windows test.

Full uninterrupted launch/v821 acceptance at
`86216c3a068cf81bf3c5b119370298016fe36917`: **88 PASS**,
3542.0 s, evidence `/tmp/confectory-native-approved-8a6bf294a792412a87cfc9111d96fd5e`.
The cancelled monitoring call did not terminate the suite. Four win-x64
cross-builds succeeded. Linux ordinary-save audits remain zero source
opens/compiler execve/project DLL opens; 226 B frames, median ack
6.85/8.75 ms (15/405), p95 834.7/852.9 ms. No native Windows
execution, no attachment pixel comparison.

#### v821 function document, nested presentation and typed pins

Follow-up local UI parity on the same native declarations and existing
client-owned draft model: function contract navigation focuses the
actual cached implementation document; the native field/vertical-cell
switch keeps the exact input DOM. Confirmed generated C# preview
invalidates and clears when its confirmed basis changes. Local
per-layout selected cell, nested collapse and condition port survive
view switch; collapsed or inactive branch drafts remain and receive
their normal target-only conflict handling. Explicit native bool
and provably separate switch arms use named condition tabs with
keyboard navigation; the switch's actually declared continuation
remains outside the tabs. Ambiguous/shared or unsupported routes
stay fully visible in the existing projection.

Input pins focus the canonical binding field; return/named-out pins
show only authoritative type/scope-compatible existing options with
qualified source cell/output identity. Selection updates only that
existing local draft, checks current option authority, and still needs
normal human Save. No new graph grammar, freeform wire editor,
project scan, source persist coupling, or compile. Unsettled locks
disable menu choices until the existing confirmation resolves.
Original reference source and documented v821 behavior guide this
slice; exact attachment graphics and Windows native remain unverified.

Implementation checkpoint `fc73c6c92e0e64723a38c528e863a1aa530b70bc`.
Focused final seven sections all passed: imported-control-flow 74.5 s,
native-branch 65.8 s, flow-routes 220.3 s, execution-enum-lifecycle
104.7 s, typed-calls 45.1 s, floating-blueprint 32.4 s, finder-context
70.9 s. Full uninterrupted NativeAcceptance **88 PASS**, 3257.0 s,
evidence `/tmp/confectory-native-approved-854ba74bcb1b4b168f3af4564a3efea0`.
Four win-x64 cross-builds 0 warnings/errors. Linux ordinary-save
audit reports 0 original source opens/compiler execve/project DLL
opens; 226 B frames, median durable acknowledgement 7.50/11.45 ms
(15/405), p95 1579.8/823 ms. This is not a Windows run or pixel match.
Remote `work/current` read-back remains `00ae4630`.


#### B06 actual borrowed InstantTable

The native original `packs/instant-table/README.md` and
`docs/V480_BROWSER_ATOMIC_FILL.md` describe a borrowed workspace
projection, explicit object/field selection, exact text, independent
row-selection state and atomic versioned **draft** fill. No concrete
sprite/timeline authoring contract was found in the original pack
catalog (the image animation documents are preview/codec work);
the proven table was prioritized over an invented animation model.

The reconstructed Finder now opens an actual docked InstantTable from
explicit authorized object selection. The current Finder selects up to
32 objects (table contract cap 64), with 16 explicitly chosen columns;
columns preserve exact name, scalar type and nominal reference/enum
identity. Only the chosen object read requests are needed and cached
canonical documents are reused without server panel state. Table and
object editors share one local draft; integer, bool, string, exact
long/float/double and existing scalar enum/reference controls mirror
the existing inputs, including Save, Cancel, rebase and target-only
approval/rebuttal. Structured typed paths remain in Universal editing
rather than guessing a table path model. Column order/width, confirmed
sort, query, explicit fill row IDs and original fill basis are tab-local
presentation; wide integer sorting uses BigInt. Closing releases
presentation controls without closing or discarding source documents.

Fill captures the exact selected currently clean, editable fields and
their displayed target/dependency versions before value entry. A changed
target, unavailable field, existing draft, invalid value or authority
loss refuses the whole **local staging** operation and retains its
raw input/selection. Hidden selected rows remain selected. All current
candidates must pass before the synchronous shared-draft staging loop.
No draft values/dirty list are transmitted, no compiler or file writes.
Final confirmation remains explicit per-cell ordinary Save; there is
no claim of atomic cross-object final commit. A pending unapplied fill
blocks ordinary close until Apply/Cancel; browser-tab layout storage
is not a new durable project or full-browser recovery contract.

Focused `instant-table` passed 1 group in 30.0 s on Linux Chromium:
exact long sort/max value, bidirectional shared table/object input,
hidden selection, stale and invalid fill refusal, target-only peer
rebuttal, independent explicit per-cell persistence, reader denial,
reopen and current native Build public catalog (exact long values).
Evidence `/tmp/confectory-native-approved-4e6215a00e8344fa9fe5eedbd8a94cac`.

Milestone verification: implementation `11d34f5c1e01e7694d8c7120997123214475c030`.
The first full run reached 29 PASS before exposing an existing delayed-scroll
output-pin menu race; `6e95fbaafcf4f3eba5090d01f4b1fb9572902093` keeps
that menu anchored to the live visible pin and tests actual pointer interaction
only after current confirmation unlock. Three focused `typed-calls` passes
(33.1/27.3/27.7 s) preceded the final full rerun. Final uninterrupted Linux
NativeAcceptance: **89 PASS, 3386.5 s**, including InstantTable, typed calls,
and the owned-process syscall audit (no compiler process, project DLL opens,
or original source opens after readiness during ordinary Save). Evidence:
`/tmp/confectory-native-approved-aab048c0d0c248ec8cf1d7a963e42431/status.json`
and `integrated-performance.json` in the same evidence directory.
NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture all built
for win-x64 with zero warnings/errors; this is cross-compilation, not a native
Windows execution result. No owned test/server/browser process remained.

Integrated timing regression (15/405 local objects, Linux; not table-specific):
median warm reopen 4.5/3.3 ms, six parallel editable 59.1/54.05 ms, durable
ack 7.4/7.8 ms (p95 838/889.5 ms), peer visible 178.45/178.55 ms; both
journal frames 226 B. Initial admission and catalog connection do scale with
project size (951.542/1648.895 ms and 86.25/201.3 ms); no stronger latency
claim is made. Published `work/current` remains pinned at `00ae4630` pending
native Windows user results; this milestone is local only.


#### B06 atomic direct field group and B02 native relation map

The prior B06 milestone remains historical; this slice replaces the
per-cell-only limitation for eligible direct fields. The table now
mirrors native typed root and stable member editors as well as direct
scalar references, retaining the same canonical local drafts. Exact
type identity includes native structured contracts; arrays are still
atomic. Scalar/nominal fill is unchanged. Explicit selected-row/column
Save may commit 2–64 independent materialized fields in one journal
transaction. The first request carries only exact target/version
metadata, never values. All group members are reserved and checked
against eligible current participants and dependency/version guards;
a rebuttal or validation/append failure retains the whole draft group.
The normal journal validates the full change set, flushes/verifies
one frame, then publishes individual confirmed deltas with the same
revision. Independent proposals remain independent. No preliminary
Worker review, raw source write or compilation is introduced.
Structured group/fill, arbitrary dynamic fields, and groups with
structural dependencies are explicitly not supported by this direct
group route; their individual native Save semantics remain intact.

The original `examples/editor-home/ui/relations.js` and
`docs/EDITOR_V480_STATUS.md` establish the native concept map.
The integrated editor now has a bounded explicit read-only graph from
current admitted declaration relationships and known native datum
references (not inferred C# dependencies). Distinct classification,
inheritance, containment, use, module/include, implementation and
value-reference roles have different edge styles; selection offers
outgoing and reverse navigation, local filtering and focused neighbors.
Data reference edges use the same effective typed representation as
the read model, including native compound members; both endpoints are
permission-filtered. Scoped readers receive neither the control nor
the map endpoint. Snapshots are identified by confirmed revision,
marked stale by later confirmed events, and explicitly refreshed;
local drafts are not read or transmitted. No map state is kept by the
server. Full legacy camera/drag layout and unknown authored reference
discovery remain outstanding.

Verified local implementation checkpoint
`118a088f6f2dd98cf356c83d2c6423627108e275`.
Final focused Linux Chromium:
`instant-table` 1 PASS, 65.2 s
(`/tmp/confectory-native-approved-a5d48ec5426440fbb65f216ae9823750`);
`semantic-navigation` 1 PASS, 27.1 s
(`/tmp/confectory-native-approved-75406c9d5c3a43d3968617c3faa281a7`).
The actual browser tests cover same-target group rebuttal, preservation
of both drafts, stale member refusal, disjoint scalar save concurrent
with the group, exact single-frame integer/wide/reference commits,
typed compound root and disjoint leaf editing, grouped structural
refusal, target-only request and notification metadata, reader
restrictions, restart, actual native Build and source-byte identity.
Map tests verify separate classification/inheritance/containment edges,
known direct and compound value-reference edges, reverse navigation,
local close/reopen, stale explicit refresh, scoped endpoint refusal and
source-offline replay.

Final uninterrupted NativeAcceptance **89 PASS, 3421.3 s**, Linux,
status and timing evidence:
`/tmp/confectory-native-approved-fa17abce3dae49c3b5cbec4e3860a1f3/status.json`,
`integrated-performance.json` in the same directory.
The owned-process audit reports zero residual processes and no compiler,
project DLL or original-source opens in ordinary single-field Save.
NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
all cross-built win-x64 with zero warnings and errors; native Windows
execution remains unverified. Integrated 15/405-object medians:
warm reopen 4.95/4.95 ms, durable single-field ack 9.35/12.05 ms
(p95 1433/1059.5 ms), peer visible 170.25/156.8 ms, frames 226 B.
Initial admission 987.794/2242.363 ms; six parallel editable
154.3/69.35 ms. Latency varies and this is not a table/map benchmark.
Remote `work/current` independently verified unchanged at
`00ae463030e3fe02cae2eb531e6a45b9614452f0`; no push.


#### B02 map interaction and B06 complete native compound plans

The original relation renderer has a camera, local node placement and
Shift-controlled reverse data-reference hover. The confirmed map
now preserves those interactions without making local presentation a
server operation: actual drag/pan/wheel and zoom/fit, moved-node edge
updates, bounded tab/project/role-scoped placement restoration,
separate direct classification and Variation lists, and an explicit
directly related object list (no transitive or inferred membership).
Hover shows authorized known reference targets, highlights visible
edges and lists hidden related names; Shift reverses direction. On
permission/session change the map snapshot and hover are discarded.
Only layout metadata is stored locally; source data is re-read from
the authorized confirmed model.

The previous B06 direct-field group now admits multiple complete
existing local native compound root plans on distinct objects. Before
values are transmitted, root and related member versions are explicit
target-only negotiation metadata (total at most 64). The journal
revalidates each entire native root plan against the same pre-state
and rejects any mixed scalar/structural, partial, or overlapping
plan. It appends one frame; after successful persistence, native
member projections and root receipts follow with a separate
per-object projection boundary. This retains exact ordinary leaf,
root, and reference-lifetime semantics; no generalized structural
transaction or global group Undo is claimed.

##### Broad next feature boundary (not more map polish)

- **B09** is the largest directly established missing local user
  surface: `packs/workspace-3d/README.md` documents the original
  bundled local renderer, rooms/owned declaration IDs, private camera,
  actual Helper/Worker state and non-WebGL fallback. Restore it as a
  bounded read-only projection first, not a fictitious office or
  invented activity. Its layout and actors must not create server
  open/close state or confer project write authority.
- **A02/A07**: general mixed transaction/Undo/checkpoint compaction
  remains a core boundary; complete individual native plans are not
  equivalent to arbitrary dependency-graph changes. Keep unknown
  authored dependencies refused. Existing original transaction
  and ownership contracts should govern any later expansion.
- **B10/A13–14**: approved arbitrary pack renderer/runtime lifecycle
  and real target/device execution remain separate, beyond the
  existing inert View and Stage proof. Reuse existing defined
  contracts, not a general code execution service. The unresolved
  mod-loader policy and Internet/live provider paths are not filled
  by this local milestone.

Milestone verification for `bcc5f1832d1f259ed96961859123343478b8484d`:
final focused Linux Chromium sections:
- InstantTable 1 PASS, 32.2 s, `/tmp/confectory-native-approved-50fb42e2c10843b980b1bd92bd59518c`.
- Semantic navigation/map actual pointer and Shift gesture 1 PASS,
  73.0 s, `/tmp/confectory-native-approved-49b3244b00814e338dd32d35c02dca86`.
- Compound paths 1 PASS, 43.8 s, `/tmp/confectory-native-approved-0cf9c4a596be4729ba022c3f0cb43b27`.
- Reference lifetime 1 PASS, 26.4 s, `/tmp/confectory-native-approved-854b6d4e65f747ab8522364691965813`.

Initial focus attempts exposed waits before cancellation/projection
delivery and a stale compiled server binary built while the response
contract was being edited. The latter's actual HTTP receipt still had
the old cursor-only shape; exact current build and observable wait
conditions resolved them. Final group test proves two native roots
and two changed named members in one durable frame, rejecting peer
member overlap, stale member revision and invalid second-root value
without partial confirmation; independently confirmed member value
retained in the reconstructed native catalog. Map tests verify separate
classification/Variation and directly related objects, real drag,
pan, wheel and Shift hover, local-only positions and same-tab restore.

Final uninterrupted Linux NativeAcceptance **89 PASS, 3399.2 s**;
`/tmp/confectory-native-approved-b0a7572a512149bfbaad4f92e9e77cba/status.json`
and `integrated-performance.json` in that directory.
Ordinary single-field Save syscall audit confirms no compiler process,
project DLL or original-source opens after readiness. All four win-x64
cross-builds passed without warnings/errors; native Windows is not
claimed. Integrated 15/405-object median warm reopen 5.95/4.75 ms,
durable ack 10.5/8.7 ms (p95 1419/1796.4 ms), six parallel editable
97.8/107.3 ms, peer visible 143.45/156.8 ms and 226 B frames. This is
the ordinary-edit regression, not a structured group/map performance
benchmark; no additional throughput inference. Owned child residue
zero. Remote `work/current` still `00ae4630`, verified read-only; no push.

#### B09 original compiled Workspace3D bundle and A02/B06 bounded inverse

The original native display pack is reused unchanged: explicit host
preparation calls its existing C# `Bundle` via the real Builder,
verifies its 11 manifest resources and stages the result separately
from the project. The optional loopback browser view mounts the
pack's own WebGL renderer with a read-only projection of authorized
local declaration/category and real Helper/Worker records. Only
private camera/view state is persisted in the browser; no server
window state, implicit compilation, artificial actors or new 3D core.
Unavailability falls back to the existing panels. Native Windows
execution and private room/arrangement/subworkspace authoring remain open.

The existing complete native grouped table Save now has a bounded
confirmed-history inverse (and inverse-of-inverse), exact author,
retained-history and affected-revision proof, using ordinary
target-only negotiation and one atomic confirmed frame. It does not
accept client asserted old values or reset unrelated commits. No
general mixed structural transaction, arbitrary dependency-coupled
Undo, or checkpoint compaction is implied.

Remaining larger boundaries: complete original private office
arrangement and nested workspace lifecycle; general proven native
dependency-coupled atomic changes/Undo and history checkpoints;
approved pack-specific renderer/runtime lifecycle and physical target
execution. Mod policy and external model/Internet integration still
require separate authorization and design.

Verification of implementation `bbd65212cf9d2e3f2f71cd842906cc50a223b652`:
- Actual native Bundle preparation verified 11 resources, fingerprint
  `6ff8af532e93a888b7606f1e` (content-addressed output name).
- Linux focused Workspace3D 1 PASS, 29.1 s, evidence
  `/tmp/confectory-native-approved-6da3e3d7e3974d798aad139f307f0142/status.json`.
  Actual Worker renderer projection 1 PASS, 109.7 s, evidence
  `/tmp/confectory-native-approved-f26a80ef0c874fbdb19b0fd809530589/status.json`.
- Linux focused InstantTable 1 PASS, 28.7 s, evidence
  `/tmp/confectory-native-approved-4405c13d56a74828b3e666bdeae26c6f/status.json`.
  Initial test waited on the previous success label before the second
  asynchronous inverse read finished. Waiting on current inverse completion
  resolved the observation race; no storage protection changed. Wide
  scalar and complete native compound group inverse/redo verified.
- Final uninterrupted NativeAcceptance **90 PASS / 3442.9 s**,
  Linux-owned process residue zero (221 reaped, 0 remaining).
  Evidence `/tmp/confectory-native-approved-b48fc7db0bbc4213b0c65b08c3176934/status.json`
  and `integrated-performance.json` in that directory. All four
  win-x64 cross-builds passed, zero warnings/errors. Native Windows
  execution remains unverified for this local revision.
- Ordinary single-field Save syscall audit: no compiler, project DLL or
  original-source opens after readiness. Integrated 15/405-object
  median warm reopen 4.8/3.45 ms, six parallel editable 43.95/59.65 ms,
  durable ack 8.6/7.25 ms (p95 810.5/894.3 ms), peer visible
  164.4/168.1 ms, unchanged 226 B frames. This is the ordinary Save
  regression, not a 3D throughput benchmark.
- No source pack or original project changes. Remote `work/current`
  independently compared with `00ae463030e3fe02cae2eb531e6a45b9614452f0`
  and confirmed identical (0 ahead/behind). No push.

#### B09 private arrangement / Oct 23 source requirements

The original V3 private arrangement contract is
[`docs/V3_PRIVATE_ARRANGEMENT.md`](../docs/V3_PRIVATE_ARRANGEMENT.md).
The user's October 23 semantic rule is category = room; concept =
object. A person's actual currently observed work should be visible
by semantic target; conversely selecting an element should show its
actual workers. A viewing/open window is not work and is not a
presence or task registration. Personal geometry changes never alter
Category, underlying declaration or Task. Current projection uses
actual authorized native WorkerTask identity/status/targets only;
no inference from local open panels, and no fabricated human work
record. If no actual observed target exists the renderer must not
invent a target (including multi-target work where no single
location is proven). Continue the worker-to-target / target-to-worker
navigation using native Finder/display contracts, and mark human
work observation incomplete until an established explicit work
signal exists.

The latest YogiBox clarification (do not revive superseded egg or
direct Worker-chat design) preserves the semantic delivery contract:
**EY** opens the exact authorized semantic target for the human
recipient; **LaY** presents the captured image. See existing
`packs/yogi-box/Exactly.celem`, `OpenBound.celem`, docs
`EDITOR_V318_YOGI.md`, `EDITOR_V424_INTEGRATION.md` Y01/Y02:
local box persistence and bounded capture are not the same as
recipient delivery. Reuse Exact stable identities and immutable
sealed receipt/capture, recheck current recipient authorization,
do not allow a reference to grant access. Existing host/guest chat
attachment transport does not by itself establish EY/LaY parity.
Record this as outstanding C05/B02 integration; no external
recipient or native desktop capture is authorized by the local
milestone.

The private arrangement slice now reuses the pack's actual geometry
editor and original checkpoint contract. Confirmed geometry is bounded
and stored only in scoped local browser storage with one cooperating
Web Locks owner and exact raw comparison; camera/panel choice are
private presentation. The browser and server are restarted in the
actual acceptance test, while a same-scope second tab is read-only.
No server panel/work registration, project journal entry or source
write. Native Finder navigates from a selected exact semantic object
to its actual authorized active Worker and back to the ordinary
editor; task-less viewing provides no work record. Physical/human
presence beyond actual native observations remains open.

Mixed selected-row group Save expands A02/B06 beyond homogeneous
plans: a fixed admitted native direct scalar/reference target plus
a complete native compound-root plan on a different owner may share
one frame. Exact fixed-field proof is captured from the admitted
native registry for replay and Build, root/member plan validation is
unchanged and current target versions are rechecked. History-derived
inverse uses exact prior values and native projection with all
affected revisions; unrelated changes are not reset. A general
dependency-coupled arbitrary structural operation, same-owner mixed
plans and independent typed leaf grouping are not yet equivalent.
In particular leaf groups must not reserve a shared ancestor beyond
the actual conflict scope just to obtain atomicity. Other native
structural operations still use their own proven validators.

#### B02 Finder density — original October 7 requirement (follow-up)

The owner specified one persistent category browser with a density
transition: small icon/name list → large preview grid → detailed
editable internal-information table, not an extra InstantTable
launch. Category behaves as a folder, concept as an object, and
inheritance is a separate expand arrow (never the classification
tree). The approved v821 baseline document remains authoritative;
the currently readable historic native code also establishes
`Compact` / `Preview` / `Data` density modes in
`workbench/v318/app.js` (`renderBrowser`, `renderBrowserItems`) and
`examples/editor-home/ui/browser-shell.js` / `v508-runtime.js`.
The recovered v821 directory here contains transfer scripts rather
than verified reference UI bytes; do not claim pixel comparison.

At the preceding arrangement milestone, reconstructed Finder's `browse-density` selector preserved
the active browser root and selection across rerender, but its Data
mode only prints schema contract summaries and Preview adds metadata
rather than actual enlarged previews. `table-open` is the separate
explicit InstantTable. At that point **B02 density parity was incomplete**.
The follow-up acceptance gate was: use the same authorized category/catalog
page and shared document/draft instances in all three modes; use
actual available preview assets, editable native fields in Data,
and distinct classification folder and Variation arrows. Preserve
category, selection, pending inputs and local camera/scroll, do
not create server panel state or re-read the project per row, and
reuse native typed/group Save without self-review. Test transitions
among all three modes and across independent windows/peers in
Chromium. Do not conflate an InstantTable query with this Explorer
view or invent a preview for missing assets.

Verification for `0d1d80f4d916c7afa140779e4f8d5e96e3754add`:
- Workspace3D focused actual browser/server cold restart and
  competing-tab arrangement check: 1 PASS, 85.2 s,
  `/tmp/confectory-native-approved-5fb479c3dfd6449ebd83176abb455391/status.json`.
- Actual existing Worker target navigation and review: 1 PASS,
  128.8 s, `/tmp/confectory-native-approved-fdb6733582b046e98127b1acf5c7a2f7/status.json`.
- Mixed fixed scalar/native root group and exact inverse: 1 PASS,
  43.7 s, `/tmp/confectory-native-approved-9e257e81173d484ca68ba61d051a675e/status.json`.
  Initial development test used stale previous frame count after the
  added mixed group, corrected exact frame observation, not storage
  validation. Actual placement needed a visible larger viewport and
  deterministic zoom-menu closure; disconnect still properly refused
  an uncommitted project input until explicitly saved.
- Uninterrupted full Linux NativeAcceptance **90 PASS, 3760.2 s**,
  `/tmp/confectory-native-approved-7fd2cbd1e7b84dff828729262069dba6/status.json`
  and `integrated-performance.json` in that directory, 227 owned
  processes reaped and zero remaining. Four win-x64 cross-builds
  passed with 0 warnings/errors; native Windows remains unverified.
- Ordinary single-field Save syscall proof remains no original
  source opens, project DLL opens or compiler process after readiness.
  Integrated 15/405 object median reopen 4.5/4.5 ms, six parallel
  editable 50.5/48.6 ms, durable ack 8.1/7.9 ms (p95 887.6/911.5 ms),
  peer visibility 174.8/163.45 ms, journal 226 B. This is the existing
  ordinary field benchmark, not a private geometry or mixed group
  performance measurement.
- Remote `work/current` compared independently with
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`: identical, no push.
  Original source packs and actual user projects remain unchanged.

#### B02 actual same-browser density and C05 explicit local EY/LaY delivery

Finder now retains one category/mode/query/page and local selection while
switching Compact → Preview → Data. The larger grid presents native semantic
kind icons (no fabricated asset thumbnails); category drilling and
Variation expansion are separate. Data is an actual bounded table of
the current authorized page, reusing the same canonical document,
typed controls, draft and consent path as an ordinary object panel.
Only missing page objects are read (up to 48; no new panel registration).
The 32-column bound is visible; additional fields remain available
through the ordinary object editor. Current authorized object fields
only, not arbitrary declaration metadata, no pretend image preview.
Independent InstantTable continues to use its separate row/column
selection and group actions. Density scroll positions are local and
restored on switching, canonical unsaved edits survive and the
existing direct Save/peer conflict path remains authoritative.

Local YogiBox integrates the existing native package contract:
`ValidatePackage.csbody` is incorporated **unchanged as the pure
validator at host build time**; the actual pinned-in-repository
`html2canvas.min.js` is embedded and served locally. The reconstructed
adapter creates exact currently authorized, project-local semantic
references from the confirmed catalog and retained journal values,
with an exact semantic-state digest (not the old source file hash).
No legacy EditWorkspace handle or old GUI is brought into the core.

The sender explicitly selects EY targets and a recipient from
currently connected authorized local users; the box remains local
until explicit sealed delivery. One visible clean ordinary object
card's upper-left maximum 256×256 DOM region may be captured as
RGB24; exact current confirmed revision and local edit epoch are
checked before/after capture and again at seal/send. Native package
validator verifies actual format, item identity, text and RGB length/
hash. The confirmed separate collaboration journal stores the sealed
native package after validation; its frame bound remains unchanged.
Only receipt metadata is delivered to the designated current session.
The receiver explicitly opens the historical image and can open the
exact currently authorized semantic element (read rechecks current
scope). No permission is granted by an EY. No unapproved source or
private draft upload, no project commit, compiler, DLL or external
provider at delivery. Exact retry after a lost acknowledgement reuses
the original delivery identity; guest rejoin has no archive, owner's
own sent/received records survive restart.

The current slice is narrower than the native original: one image,
up to 16 exact references, numeric native view 0 (primary object
panel), no arbitrary capture region/native device capture, no
text-only box, no native persistent private box/body restore across
browser restart, and no claim of server attesting a hostile client's
actual pixels. Same-scope in-memory private input is retained on
rejection; cold unsent persistence is an outstanding native lifecycle
requirement. Original `Exactly` / Reserve/Complete / Handoff
runtime ports are not directly called by this adapter; their
package semantics and pure validator are reused. The owner archive
is scoped to the owner's own sent/received messages; no automatic
delivery replay. The existing I01 grievance source/inbox/status/
urgency and recipient policy is not supplied by the actual native
record contracts: no fabricated grievance records/counts, no new
external report transmission. Continue that workflow only when
the established source/authority contract can be connected.

Verification for `629f9c9787d1309d33c9d29047a46613dabf96cf`:
- Focused Finder density/Save/rebuttal and scroll: **1 PASS, 33.9 s**,
  `/tmp/confectory-native-approved-c3c164c805a44cc4b6f3e08d25738174/status.json`.
- Focused native YogiBox capture/transient edit fencing, exact
  designated delivery/recipient, acknowledgement loss and replay,
  native-invalid text/hash rejection, original bytes and owner
  archive replay: **1 PASS, 53.3 s**,
  `/tmp/confectory-native-approved-6c7afffdfe8d4a819f4c4857f95722b9/status.json`.
- Existing local chat transport: **1 PASS, 39.9 s**,
  `/tmp/confectory-native-approved-7d2fd41ddfe84856a63d38fac0040f6c/status.json`.
  Initial native-validator MSBuild item-line generation transformed
  backslashes; direct build-time source read preserves the original
  code exactly. Generated source contains the unchanged validator,
  which actually rejects native-invalid text. Initial package as
  an escaped nested JSON string exceeded the chosen bound. Store
  the validated JSON object instead, retaining native package
  semantics and unchanged 1 MiB durable frame limit. No safety check
  or original source weakened. Initial Finder test reset the peer
  while the prior vote was still settling; exact observable wait
  retained the guard.
- Final uninterrupted Linux NativeAcceptance **91 PASS, 3668.0 s**,
  `/tmp/confectory-native-approved-0bedbade814d4bc08b04ebfc17a59ba1/status.json`
  and `integrated-performance.json` in that directory.
  230 owned processes reaped, zero remaining; all four win-x64
  cross-builds passed (zero warning/error); native Windows untested.
- Ordinary single-field Save syscall audit still confirms zero
  compiler processes, project DLL or original source opens after
  readiness. 15/405-object median warm reopen 4.3/11.1 ms,
  six parallel editable 75.35/50.95 ms, durable ack 7.45/15.65 ms
  (p95 2319.9/2204.3 ms), peer visible 166.45/137.05 ms, 226 B
  journal frames. Tail latency varies; no improvement claim and
  no direct density/capture throughput inference.
- Remote `work/current` independently compared against
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`: identical. No push,
  original packs/user projects/main unchanged; no external calls.

### Actual issue inbox and private (unsubmitted) YogiBox, managed PNG preview

Historical references: I01 in docs/EDITOR_V424_INTEGRATION.md,
docs/CHECKPOINT_17.md and CHECKPOINT_17_WORK_LOG.md do not establish
a universal escalation order or recipient/durability rule. The
established collision/vote and Worker verification paths are the
source of this bounded inbox. The local client continues to classify
actual overlaps; a new read-only endpoint exposes only the current
session's pending voting metadata and at most 64 of its own accepted
negative-vote receipts. An overlap can open the affected client
document (including a closed local draft), approve or rebut through
the same path; no proposed value or dirty set is sent, and a negative
vote never creates a project revision. Actual owner Worker
awaiting-verification tasks open the existing human-readable review.
The existing voting deadline provides remaining-time information;
Worker review has no defined deadline. Historical receipts are not
counted as pending incidents. No fictional issue source, escalation,
battle winner or implicit self-review. Durable general-purpose
incident records, other source/build/AI events, cross-recipient
requests, severity ordering and notification life cycle remain to
be defined/connected; no general I01 parity claim.

The original Yogi requirement in docs/EDITOR_V318_YOGI.md supplies
private recovery and CAS semantics; reconstruction uses a browser
adapter under the user-approved local workspace boundary rather
than server-owned drafts or arbitrary source writes. One exact
canonical record per project/participant/origin stores only
unsubmitted content (EY, one bounded LaY byte image/hash/revision,
description, seal and uncertain request ID). A Web Locks lease
and exact raw CAS protect cooperating tabs, cold restore rechecks
catalog permission and image bytes, and a restored seal requires
explicit current revalidation before delivery. No automatic replay,
recipient selection, recapture or project edit. Corrupt/foreign/
conflicting data is preserved. The previously approved chronological
workflow (no standalone delivered-box library) now uses a
lower-left personal tray; item X and whole-box X, compact seal,
double-click unfold/unseal, new collection auto-unseal except an
uncertain send, and explicit authorized chat-recipient drop.
Delivered immutable packages reopen only from chat message rows,
including the owner's permitted normal chat archive. This is a
bounded local browser adapter, not native file-pack storage, a
secret vault, multi-capture/reservation continuation or sidebar/
cross-device transfer; no unapproved external transmission.

Managed PNG preview reuses the existing exact current resource
read, owner access and client digest check. Bounded PNG signature,
dimensions/chunk envelope, actual raster decode and ephemeral Blob
URL; no active/SVG rendering or arbitrary URLs. No guessed semantic
object-to-asset relationship: B02 asset-backed Finder thumbnails
remain pending a native admitted mapping. Richer formats and guest
asset authorization remain outside this slice.

Focused final-source Linux native acceptance (actual Chromium,
existing C# harness; successful cases only):
- YogiBox: 1 PASS, 38.6 s — /tmp/confectory-native-approved-26e060d60c134da1a82ddf822a0f7174/status.json.
- Resource preview: 1 PASS, 21.6 s — /tmp/confectory-native-approved-5f248287f63f4de28f1f28e2b1d6a4fc/status.json.
- Local workspace / incident inbox: 1 PASS, 20.4 s — /tmp/confectory-native-approved-edb51306ff6540478108891b676b8fa7/status.json.
- Actual Worker scalar/group review / owner inbox: 1 PASS, 140.4 s — /tmp/confectory-native-approved-ae83ec849ed44910bfa8be048618d4a1/status.json.
- Local chat regression: 1 PASS, 28.8 s — /tmp/confectory-native-approved-ef7d5dda8d974585aa33bcf15b4406b7/status.json.
- Existing private Save recovery regression: 1 PASS, 44.2 s — /tmp/confectory-native-approved-ed1fe44cf76e49b0bf4561174a53365e/status.json.
- Existing resource layout/package/export/restored native Build/Run: 2 PASS, 31.8 s — /tmp/confectory-native-approved-ff424d2e6af5415f92fd1ebe402bc8db/status.json.
- Total **8 PASS**, 325.8 s of section runtime, 78 owned child
  processes reaped, zero remaining in every successful run. All
  four win-x64 builds succeeded with zero warnings/errors:
  /tmp/confectory-winx64-inbox-yogi-preview-1796469431.log.
- Earlier new Yogi test initially counted invitation admission as
  unsent activity; measured after actual admitted identity creation.
  Native two-click initially moved the summary on its first click;
  prevented default movement on the sealed chip. HTML native drag
  did not settle in the headless pointer harness; actual pointer
  capture and local ghost now provide the verified direct gesture.
  No approval/authorization/commit checks were relaxed.
- This is a focused validation boundary, not a new full 92-PASS
  suite or native Windows runtime claim. Last full suite remains the
  preceding 91-PASS record. No actual user project, main, legacy
  renderer, external model or public connection changed. Independent
  remote comparison verified work/current remains exactly
  00ae463030e3fe02cae2eb531e6a45b9614452f0; no push.

### Native human conflict/clash continuation, Worker contest rule boundary, actual issue dispositions

Reference audit: the archived original v536/v666 UI sources in
reference/site-ui (v666 dist/app.js: conflictContestActors,
initializeConflictContest, receiveConflictWorkerMessage,
evaluateConflictContest, requestConflictWinner, newspaperIssues,
issueUrgencies, setIssueDisposition) distinguish human participation
(no HP/turn contest) from a Worker-only shared maximum of 10 completed
turns, current-turn order, single survivor / highest remaining HP,
and an explicit human choice for tied highest HP or all-zero. They
also specify the critical/high/normal/low UI severity labels and
resolved/ignored/reopen presentation actions. See
docs/VALIDATION_V536_BATTLE_LOG.md: its old native read-only adapter
does not supply the actual negotiation/HP authority. The archived
example health numbers and invented dialogue are not source data.
Personal-context retrieval was unavailable; additional original
work-right/HP scoring policy is not inferred from demonstration data.

Actual human negotiation now bridges a bounded existing independent
primitive scalar veto. The old proposal is cancelled immediately as
before. A scoped session-local case holds only exact target ID/path,
base version, actual author/rebutter and unanswered original voting
sessions. A late original vote is only a case join/pass, never a
commit grant. Explicit overlap membership distinguishes 2 distinct
participants (conflict) from 3+ (clash); duplicate tabs do not add
persons. Unrelated clients continue their ordinary local automatic
pass. A pending invited client may explicitly pass or join; no
server dirty sets, proposed content or window state. Cases are
bounded (64), voluntary and do not acquire a target/global lock.
The existing scalar fresh negotiation is unchanged for ordinary
Save; grouped structural/Worker review/source/nominal targets keep
the existing veto and review path rather than assuming equivalence.

Because human HP policy does not exist, a human-only handoff slice
requires every actual participating person to individually select
the same next author (including the recipient accepting); this is
a voluntary fully explicit agreement, not a majority or forced
resolution policy. Withdrawal, stale target/current membership or
permission loss invalidates the offer. This is one exact
target/version/session continuation, not additional permanent write
authority. The selected author explicitly proposes its own local
draft, with the case identity; fresh existing permission/dependency/
revision and all current peer votes still apply. A yielding client
may answer automatically only when its own exact local scalar
draft/base is unchanged since its acknowledged explicit yield.
A changed draft, unknown response, other recipient/path/base, case
replay or reconnect cannot reuse that local proof. No draft is
discarded; ordinary journal acceptance alone records a confirmed
result. Case state and observations are session-local, not a durable
case journal or restored permission. Generalized multi-target
handoff, human moderation/ties, private negotiation dialogue and
persistent case history remain open.

A pure shared C# Worker contest rule reducer accepts explicit
verified participant/HP and completed-response inputs, enforces
the original shared limit, turn owner, distinct response ID,
bounded text, finite health range, survivor/maximum/tie/all-zero
rules. A tied choice must be an eligible leader and requires a
separate authority upstream. It does not determine starting HP,
score a message, calculate damage, authorize arbitrary input or
publish a result. No existing native Worker provider supplies
authenticated contest health/turn snapshots, so there is no live
contest route, synthetic HP, provider call or automatic winning
commit. Actual Worker-only contest admission and authority/score
policy remain unimplemented, not represented as an active feature.

Generic Newspaper now also observes actual terminal owner Build/
Run job failures from the existing Home job projection. Error
severity critical, overlap response high, Worker approval normal
are the archived v666 distinctions; no fake request or low urgency
issue is generated. Filter all/critical/high/normal/low/
acknowledged/ignored; owner can acknowledge/ignore/reopen a failed
job in the private current browser-session presentation, and open
its actual Logs. This disposition never repairs a source file,
executes or changes a job, dismisses a live Worker approval/vote,
or writes a project revision. The job source itself is the
existing bounded host-runtime job list, not a persistent incident
ledger. No invented task status or local presentation restoration
of nonexistent job records. Broad request/AI failure sources,
durable owner-shared incident disposition and cross-device
delivery remain separate authority contracts.

Verification of implementation checkpoint
2bdd29a8812b384fa39ba07bad6f18395ee69506:
- Focused actual three-browser negotiation + pure Worker rules:
  2 PASS, 18.2 s,
  /tmp/confectory-native-approved-924321ceb52b4bee91a3738d491e2a6f/status.json.
- Focused actual Home issue/build lifecycle: 1 PASS, 89.8 s,
  /tmp/confectory-native-approved-f43ccd7bdda642929e9c10f3fc3f46b1/status.json.
- **Uninterrupted full Linux NativeAcceptance: 94 PASS, 2894.9 s**,
  /tmp/confectory-native-approved-85c00aa859384716901c707df1c89498/status.json,
  including the prior 2304e2bb YogiBox and resource/inbox work.
  236 owned processes reaped, zero remaining. Actual native Linux,
  no Windows runtime assertion.
- Integrated 15/405-object performance report in the same evidence
  directory (integrated-performance.json): median warm reopening
  5.35/4.25 ms, six parallel editable 42.15/44.6 ms, durable ack
  7.9/6.0 ms, peer visible 163.85/173.05 ms, 226 B journal frames.
  Durable ack p95 934.9/891.0 ms; no improvement claim from timing
  variability. Linux syscall audit: zero project DLL/source opens
  after readiness and zero ordinary compiler processes.

#### Newspaper action and highest unresolved priority follow-up

The user's additional original criterion is implemented as a common
circular project action bar (Newspaper, Battle Log and Confirmed
History). Newspaper is the empty mailbox when there are no actual
unresolved incidents and the full mailbox when there are any. A
number badge shows only the current unresolved count, independent of
filter selection or already acknowledged/ignored history. Its
background is the highest current severity from the archived v666
palette: critical #ff8b95, high #f5b96f, normal #ffdba3, low #a4c2d8.
Resolved/ignored jobs and old negative-vote receipts do not count;
a live Worker approval or local actual overlap needing a response
still does. This is view state only; no new incident source or
authority. No synthetic low severity item is seeded.

Actual Linux browser badge test (same native Worker scalar
scenario): terminal stale explicit Build request supplies a real
critical failure; actual Worker awaiting-verification supplies normal;
a separate real peer overlap supplies high. Acknowledged critical is
retained in history, but the two unresolved high+normal produce
exact count 2 and high color even when the resolved filter is shown.
Rebuttal settles the high => 1 normal; actual Worker verification
settles the last => no badge and empty mailbox. The three project
action buttons have equal circular measured bounds. No case/job
acknowledgment writes project; the existing explicit Worker commit
and verification supply actual resolution.

Final badge-source focused regressions, not another full suite:
- Worker + exact severity/geometry/2→1→0 transitions: 1 PASS, 103.2 s,
  /tmp/confectory-native-approved-5ff0204453ee4204bf3c5298c7d5207d/status.json.
- local-workspace: 1 PASS, 19.8 s,
  /tmp/confectory-native-approved-7efc8c50774a417c8f899d6cb794f498/status.json.
- negotiation: 2 PASS, 18.0 s,
  /tmp/confectory-native-approved-bd96bdeafe9b455b9e322961dffe7c28/status.json.
- history-workspace: 1 PASS, 22.9 s,
  /tmp/confectory-native-approved-786ae6dfdb9a4b9ea8c2dc901f749dea/status.json.
- floating-blueprint: 1 PASS, 27.8 s,
  /tmp/confectory-native-approved-9d81115f80cc4455a434579d7a4e063d/status.json.
- project-home: 1 PASS, 91.5 s,
  /tmp/confectory-native-approved-7ef27d0082b14e369f4b60e2389660bc/status.json.
- yogi-box: 1 PASS, 24.8 s,
  /tmp/confectory-native-approved-9ac2876cce9d49efad066f7fb76e3946/status.json.
- 8 PASS in 7 focused sections, 308.0 s, 57 owned processes
  reaped, zero remaining in every successful run.
- Final-source win-x64 builds: NativeAcceptance, LocalWebProbe,
  LegacyDemo and AgentVersionFixture all succeeded, zero
  warning/error, /tmp/confectory-winx64-negotiation-mailbox-1796473698.log.
  Native Windows execution is not verified here.
- Independent remote comparison again returned identical
  work/current and 00ae463030e3fe02cae2eb531e6a45b9614452f0.
  No push or changes to main, actual user projects, external
  accounts/models or deployment.

### Exact grouped negotiation and owner-private durable incidents (C02/C03/C05)

This supersedes the earlier single-scalar/no-persistent-history limits,
but not the existing authority boundary. Human next-author agreement
now applies to the complete existing independent InstantTable group
with exact initial target versions and native typed dependency basis.
The client retains all local drafts, including closed windows; fresh
handoff cannot replace, reorder, partially commit or change the
agreed target set. Every current eligible peer must vote again.
An exact local signature covers the yielding peer's unchanged
matching drafts and bases; new overlap still requires its decision.
No values or dirty lists enter the proposal. The existing actual
group commit receipt is the sole authority for a saved result.

The separately bounded owner-private incident archive records observed
owner-involved vetoes and failed explicit Home jobs with exact
identities, metadata, and diagnostic codes. A historical negotiation
does not restore live permission, and is marked committed only when
the confirmed journal proves the exact continuation. Failed-job
disposition is owner CAS and visible in another enrolled owner tab;
guests receive neither archive nor disposition authority. The
archive never serves Build, changes a confirmed revision, or causes
ordinary Save reads/writes. Corruption is preserved and surfaced
without treating a failed observation as a successful project commit.
The archive has finite capacity (256 records/1024 frames/8 MiB),
no automatic deletion and no cross-file atomicity. General structural
or Worker negotiation and broader grievance routing/authority remain
open. No Worker HP source or scoring policy was found in the native
contract; pure input-driven rules are not a live HP service.

Next substantial editor parity gap: A11 native runtime property cells.
The original `FeatureBlueprint.Properties.cs` and
`RuntimeObjectContracts.ForGraph` already define property-owner,
field-origin and exact hash checks, receiver input at execution-node
time, canonical ObjectModel Read/Set/Ref imports and pure lowering.
The standalone `LegacyDemo/SharedPropertySmoke.cs` already executes
a real selected branch with Set -> Read -> C# call (untaken branch
has no receiver access). The integrated `ObservedBlueprint.Verify`
currently admits only the listed serial/switch/async code/export/set
profiles and rejects existing canonical imports. It cannot simply
admit a property by name. A complete next slice should derive the
native owner/field descriptor from exact admitted declarations (as
the existing typed/reference catalogs do), preserve canonical imports
and explicit runtime receiver binding, retain/revalidate those
contracts across confirmed schema evolution, and demonstrate actual
admitted project Build/Run before enabling native property cell
insertion/binding. No blanket conversion of declaration data into
a runtime object or inferred receiver. This is a core semantic gap,
not cosmetic cell rendering work.

Verification of implementation checkpoint
`d44808c99be79bc50c7d8f454b5652e7ddadbd65`:
- Focused native Linux actual browser sections, 10 PASS across nine
  sections, 436.0 seconds total; 75 owned processes reaped, zero
  remaining in every successful section. New group/archive:
  `/tmp/confectory-native-approved-da3bbc536ab742c9978dfc6bb7ec3512/status.json`;
  negotiation: 3ce9dd0c51a148b78e0f3c67c0dc8ced; local-participants:
  fb2f4689abf34672a657410c87cdf00a; project-home:
  509d4f7e615b40c183ccbbf9e7f09722; worker-scalar-proposal:
  6e8be4e370d84fc19e5a1d175269a0ce; instant-table:
  8a25e36a203a41bebe1d85993d4cab80; local-workspace:
  bc18f16630b9407da51ae1f1732208de; local-chat-transport:
  ca73c31d3f4846e889f142124193b0e4; yogi-box:
  8b92a4796eb94cefb50e7193ce4ef661 (same native evidence naming).
  Existing actual owner direct Save, Worker review, workspace local
  dirty, original-byte and archive separation checks remain passing.
  The previous full 94 PASS is at 2bdd29a8, not this later source.
- NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
  final-source win-x64 builds each succeeded with zero warnings/errors.
  Log `/tmp/confectory-winx64-group-incidents-Idvx9oXk.log`;
  no native Windows execution or external AI.
- A fresh standalone native property oracle ran successfully:
  `/tmp/confectory-property-oracle-jPTveJLr.log`. Native branch result
  -1 without runtime receiver access, 40 after Set(20) then Read/Step,
  60 for a different supplied object; explicit final Build agrees.
  Unchanged compile count 0, changed property graph count 2 and
  unrelated implementation binaries unchanged, wrong owner and stale
  contract hash refused, previous closure remains valid, restart
  executes updated result 50. This confirms a genuine reusable
  runtime implementation exists, not just a mock property display.
- The same trusted fixture, copied with in-root target and ObjectModel
  manifests, then passed through the actual integrated admission CLI.
  The request refused before creating a store:
  `Direct single-function common Blueprint required` at
  ObservedBlueprint.Verify (canonical imports not admitted).
  Evidence `/tmp/confectory-property-admission-2YXLNrfT/inspection.log`.
  This is the concrete editor integration gap; no fallback or silent
  profile/contract weakening was added.
- Independent remote comparison returned identical work/current and
  00ae463030e3fe02cae2eb531e6a45b9614452f0. No push.

### Native live ObjectModel property cells in integrated editor (A11)

The prior integration refusal at ObservedBlueprint.Verify is now resolved
for the bounded local common native Property/PropertySet/PropertyRef
profiles. Admission/replay derives the exact RuntimeObjectContracts
owner/field/hash and dependency descriptors from captured bytes,
validates native canonical declared imports, and invokes the existing
native FeatureBlueprint lowering. It never materializes a runtime
instance from a declaration value. The existing ObjectModel Read/Set/
RefCell pack owns runtime identity and storage. Explicit reconstructed
Build independently compares actual native property descriptors before
the existing Builder executes the approved graph. Ordinary Save stays
in the confirmed journal, with no original read or compiler/DLL open.

The vertical cells now identify runtime receiver bindings and live ref
outputs. A supported root property argument has a stable binding
target; exact-type inputs of the current feature and its original
binding are validated choices. Receiver selection is a binding to an
actual function object input, not a static named declaration. Disjoint
property argument targets can merge after pure current native lowering;
overlapping drafts still require normal client decisions. Schema/owner
and other descriptor dependencies are conservatively guarded against
structural mutation until a provable contract migration exists. The
guard also refuses project pack configuration changes in this scope.
Ordinary declaration scalar value changes and independent body edits
remain supported.

Actual native acceptance fixture uses the original pack bytes: the
untaken branch with a null receiver returns -1; first runtime instance
starts at 10, a Set(20) followed by ref mutation gives 21 and snapshot
result 1021, another instance stays 70. After confirmed setter input
rebind to replacement=30, read receiver rebind to the other runtime
instance, and authored ref body edit (+5), explicit Run produces 7035,
first live value 35 and second unchanged 70. An independent declaration
value edit 999 -> 1234 does not supply or mutate either runtime instance.
A wrong owner is rejected by the actual pack, wrong receiver CLR type
and stale field hash at admission. Browser source-offline restart
restores typed bindings and confirmed text/data; the exact own Save
and peer conflict paths remain distinct.

Remaining A11: arbitrary property cell insertion/removal, owner/field
contract edits, validated nested binding editing, new typed literal
binding, compound/list/reference field coverage beyond the admitted
primitive slice, full active schema/contract migration, and complete
native graph/lifecycle profile authoring. The bounded integration
does not establish those forms, a new runtime handle API, live
hot swap, or Windows runtime execution.

Focused final-source Linux verification (implementation
`6e1adffd0e4723b94ebfc2f1642d54cff24be3dd`):
- New native-property-cells: 1 PASS, 60.5 s,
  `/tmp/confectory-native-approved-b0923ade223f4d80b4fd6b32aa9ac897/status.json`.
  Existing independent instances, invalid receiver/hash, actual
  direct property input rebind, distinct receiver and setter input,
  same target rebuttal and disjoint draft merge, protected dependency,
  source-offline restart, native Run and Linux zero original/ordinary
  compiler/project DLL access.
- imported-control-flow: 1 PASS, 54.4 s,
  08877777e7924bc785b69045f5f188c4.
- flow-routes: 1 PASS, 185.5 s,
  5eb7c5ea99a84c5b9c049ed5fd78473c.
- execution-enum-lifecycle: 1 PASS, 67.6 s,
  0da2530d4a9a485d8736341ae1cfaa17.
- imported-storage: 1 PASS, 65.2 s,
  fb67390297b147a193765cf1a1e416f1.
- native-io: 1 PASS, 69.9 s,
  5793901fca5a4ec8a184b1f6c92d8b31.
- integrated: 7 PASS, 49.2 s,
  f1cb1f03a4904da0b7c801999e9262b8.
- group-negotiation-archive: 1 PASS, 24.0 s,
  ffe4abce30ce40ad82b2d3ba34ed0764. First regression attempt
  encountered the test's null card selector before async rendering;
  the test now waits for the actual card using optional chaining,
  not a sleep, without changing the collaboration implementation.
- Total 14 PASS in eight focused sections, 576.4 s, 88 owned
  processes reaped, zero remaining in every successful run. This is
  not a fresh full-suite result (last full 94 PASS: 2bdd29a8).
- Exact current remote remains pinned at 00ae4630; no push.
- NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
  win-x64 cross-builds all succeeded, zero warning/error; exact final
  build log `/tmp/confectory-winx64-native-property-T33Jiqkq.log`.
  Native Windows execution and external AI were not performed.

### Native property lifecycle and native value coverage (A11)

The admitted property graphs now support exact native read, set and
ref creation at eligible original root next-edges. Each slot reserves
one stable property cell ID, derives owner/field/hash and type from
the captured canonical RuntimeObjectContracts, uses an existing
declared ObjectModel accessor and explicit compatible runtime
feature-input bindings. No source files or new runtime ABI are
created. Existing and inserted cells may be deleted only with
one exact next-in/next-out pair and no existing graph consumer.
Undo restores the actual latest confirmed property node and edges,
including subsequent receiver binding changes; no ID reuse for a
different contract. Structural changes use a single confirmed
journal operation and conservative property graph dependency basis;
peer drafts receive only target/version metadata before submission.
Individual property input edits remain independent where safe.
Dynamic active property arguments project only after confirmed Save.

A separate actual native fixture uses a primitive int array, a
distinct native Information struct, and an array of that struct.
Read/Set use the native exact CLR and ObjectModel type checks.
Runtime results 30 -> 26 -> 30 on compound setter removal and Undo,
with both arrays preserving identity; wrong array element type and
same-shaped distinct struct are refused. Array-ref and wrong
nominal binding are rejected at admission. Actual declaration
array and named compound member edits remain separate from runtime
values. General bool/int/long/string arrays and native supported
struct/struct arrays are admitted; mutable RefCell remains the
original single bool/int/long subset.

No automatic owner/schema/pack migration is inferred; unsupported
structural dependency changes produce an explicit migration-required
diagnostic and leave confirmed state unchanged. Original native
lowering and independent explicit Build checks remain authoritative.
Remaining property authoring: nested and branch edge positions,
new output-consumer binding, broader native reference/function/
enum field kinds, arbitrary new owner/accessor selection, explicit
verified contract migration, and unrestricted graph structural forms.

Verification of exact product/test checkpoint
`27d1eff415b47f200fba235f87d5150abef7ceaa`:
- Focused native-property-lifecycle: 1 PASS, 72.7 s,
  `/tmp/confectory-native-approved-8477bfa27de34a87bce1485c7dc199c4/status.json`.
- Focused native-property-values (with separate declaration data edits):
  1 PASS, 85.2 s,
  `/tmp/confectory-native-approved-e93e6a781b3c4408a2110f4e3182cc61/status.json`.
- Focused prior native-property-cells, explicit contract migration
  refusal included: 1 PASS, 38.6 s,
  `/tmp/confectory-native-approved-c74bc99f9429453982688cdc0b1ffa36/status.json`.
- **Uninterrupted complete Linux NativeAcceptance: 98 PASS,
  3047.2 s** (50m47s), 247 owned processes reaped, zero remaining.
  `/tmp/confectory-native-approved-cb7f99975be44b1ebdcb3f2dc26a5437/status.json`.
  Includes actual multi-target negotiation and durable owner incident
  archive, original and new native property scenarios, all integration,
  platform target-selection, browser, Worker and editor cases.
  The entire suite ran on this exact source checkpoint without
  intermediate code changes.
- In its `integrated-performance.json`, 15/405-object median warm
  reopening 5.25/4.15 ms, six parallel editable 46.55/48.4 ms,
  durable acknowledgement 8.1/6.45 ms, peer visible 170.6/165.15 ms,
  and 226 B journal frames. Durable ack p95 960.9/918.3 ms; no
  performance-improvement claim from this single noisy run.
  Full Linux syscall audit verified no compiler process, project
  DLL opens, or original source opens after readiness in ordinary Save.
- NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
  win-x64 cross-builds all successful, zero warning/error,
  `/tmp/confectory-winx64-property-lifecycle-W8wD4ET5.log`.
  Not native Windows execution or live external AI.
- Independently compared remote work/current with
  00ae463030e3fe02cae2eb531e6a45b9614452f0: identical.
  No push; local commits only.

### Qualified private/branch property cells and live reference ABI (A10/A11)

The previous root-only lifecycle restriction is superseded for
eligible original native edges in a bounded private property scope.
The native BlueprintTree qualified identity and private signature
drive insertion, exact next/boolean branch/case/default port
retention and deletion/Undo. The actual nested boolean branch is
validated in native Run. No inferred new branch grammar or cross-
scope output transfer. Original and inserted property read/ref
outputs are now exact typed candidate bindings for compatible
consuming arguments in the same scope. Native lowering proves
dominance and storage mode; a value read cannot supply a live ref
argument. The actual output pin menu creates a local draft only.
Peer target-only overlap remains client-local; consumed-node removal
is refused without changing the journal. The subsequent reference
fixture extends supported native property kinds to single/multiple
live ObjectModel references and proves exact runtime identity.
A known reference schema is checked before admitting or offering
a property-to-property binding; the original runtime owner/schema
check remains authoritative for the actual object instance. No
declaration ID conversion, nominal type inference or automatic
contract migration.

Next large native editor dependency: A10 authored-cell movement
and copy across native positions. Current BlueprintInsertion
indexes original/generated serial edges and cell/source presence
receipts, projects deletion and restoration from confirmed state,
and uses the qualified node ID to resolve retained source
definitions. A safe movement transaction must version incident
edges (both source and destination) and validate native output
dominance, private signature and original source record identity.
A moved cell cannot reuse a location-only receipt or rewrite
source identity by renaming a file. A cross-scope move also changes
the owning private signature and source-definition identity and
requires explicit reapplication or refusal. General code/compound
movement and copy remain a substantial separate feature, not
achieved by the current property-cell insertion/Undo. Native enum
and function live property kinds and provable active contract
migration are also outstanding.

Focused final-source Linux validation of
`1894b3fb445298710fe5a99a9f59f2d43bbe0914`:
- native-property-scope: 1 PASS, 102.1 s,
  `/tmp/confectory-native-approved-9b567f6fba4e4d1e85ee23a4a8ba526a/status.json`.
  Native nested true/false branch, actual output menu and consuming
  value/ref, invalid consumed deletion, exact restored graph, explicit
  alternate instance Run and source-offline restart. Linux warm
  source/compiler/project DLL trace zero.
- native-property-references: 1 PASS, 37.5 s,
  d4b4e8d792224c4ea5f75b873eaf5f19.
- native-property-lifecycle: 1 PASS, 54.6 s,
  bd7b3636c2914026a81192a696d95587.
- native-property-values: 1 PASS, 49.0 s,
  29374ce153a545939f47338a1547eb7d.
- native-property-cells: 1 PASS, 41.0 s,
  15d099f8f0bc4792b46a7fb78b5d2a2f.
- flow-routes: 1 PASS, 154.9 s,
  d86b43bb3668490e940446a42674c07c.
- typed-calls: 1 PASS, 30.0 s,
  8cd081528b6547b6bf890bbb08d7e51c.
- group-negotiation-archive: 1 PASS, 24.2 s,
  17a4c6feb641416d9fc140e637bd9e20.
- Total 8 PASS, 493.1 s, 80 owned processes reaped, zero
  remaining. The preceding completed full 98 PASS is at the
  previous exact checkpoint 27d1eff4, not this new source.
- Remote work/current remains pinned at 00ae4630, independently
  compared and identical; local commits only.
- NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
  final-source win-x64 builds all succeeded, zero warning/error:
  `/tmp/confectory-winx64-property-scope-T8lGt2HB.log`.
  Native Windows and live external AI were not executed.

### Native serial relocation and grouped copy (bounded A10)

The new `BlueprintRelocation` projection uses native graph JSON, exact
qualified IDs, serial execution edges and native definition/source
records, not a second executable graph grammar. A movement retains the
IDs and current authored source records. Copy allocates deterministic
new qualified IDs and paths, regenerates definition hashes and remaps
the internal typed references in the private graph, including its entry,
exits and execution edges; external original consumers stay connected to
the original. The confirmed marker and all copied source values form
one atomic receipt; one grouped Undo removes the whole clone or
restores the previous move, preserving the surviving body revisions.
Native lowering rejects incorrect ordering and types before acceptance.
No source file rewrite, compiler invocation or project DLL access
on ordinary Save; explicit confirmed Build uses the same native Builder.

Boundaries: same-scope serial code and eligible simple compounds only;
no drag movement, cross-scope/branch transfer, general multi-select or
copy of special implementation contexts/helpers. The bounded stack
freezes earlier topology controls while active (including dependent
contract migration); a subsequent Undo to base unlocks them. Source
editing and other graphs are separate. This is not yet a general
mixed-topology transaction/Undo system. Dependencies are conservative
within the bounded graph, so independent same-graph topology proposals
are not claimed to merge. See LocalWebProbe README for exact bounds.

Relocation validation (Linux Chromium, .NET 10):
- Core checkpoint d09a263d plus reopen binding-control fix d7416398.
- Final-code `native-relocation`: 1 PASS, 34.7 s,
  `/tmp/confectory-native-approved-22e6a9dc823d416c9c10d3b441ac07fe/status.json`.
  Ordinary/compound move and copy, original IDs, latest text, new
  child IDs and typed private producer/consumer remapping, rejected
  producer-after-consumer move, stale proposal, peer draft rebuttal,
  exact grouped journal counts (move 1 / compound copy 3 / ordinary
  copy 2 / each Undo 1), source-offline Build and restart Undo.
  Original bytes unchanged; Linux warm trace compiler/project DLL/
  original-source access zero.
- Final-code `created-blueprints`: 1 PASS, 71.0 s,
  `/tmp/confectory-native-approved-3c32a622747041498735cab716d82874/status.json`.
  Created graph movement, another graph's independent save while the
  relocation stack is active, reopen and return-binding control
  disabled until grouped Undo, exact sequence restored and Build/Run.
- Existing focused regressions at d09a263d before the single
  binding-control correction: serial-lifecycle (1 PASS, 35.2 s,
  0c567d7830e9442ea65511d68100f135), nested-compound (1 PASS,
  40.5 s, 7af3b7edd5e44ee5aa78d5d6ad877e57), typed-calls (1 PASS,
  30.2 s, eb6b4c072a1c4761a305aa3510c973a9), integrated (7 PASS,
  53.0 s, d3e783a4f0aa43f3bd3cc743717ff309),
  group-negotiation-archive (1 PASS, 27.2 s,
  0c4b7679844b472ba19c98bbd42d91e6).
- 13 focused PASS lines across those seven sections, 291.8 s,
  54 owned processes reaped, zero remaining. The previous full 98
  PASS is at its own checkpoint and is not a full run of this code.
- Final-code NativeAcceptance, LocalWebProbe, LegacyDemo and
  AgentVersionFixture win-x64 cross-builds succeeded with zero
  warnings/errors. Native Windows and live external AI not executed.
- GitHub work/current compared identical to pinned 00ae4630; local
  commits only. No user project or main changes.

### Native scope transfer and pointer editing (A10/B05)

Original `BlueprintCellRegion.Query` scope-transfer and transfer
authoring planners now back the bounded switch root/case and case/case
movement path. Only independent ordinary void actions on the original
explicit exclusive lanes qualify. Native lowering verifies data/route
compatibility, stable code IDs and unchanged unrelated definition
identities; for a moved action whose native branchOwner hash changes,
the exact source record hash is re-applied in explicit private Build
without rewriting source at Save. One semantic marker per move/Undo,
latest body values retained. The vertical editor pointer handle selects
a local draft from the same exact command choices, not an implicit
server operation. The same native serial copy path now supports an
independent void wrapper copy across eligible private scopes, recursively
remapping all descendants and preserving internal native bindings with a
new qualified identity for each cloned leaf.

A private-frame move is not the same operation: its native qualified
node/source keys and owner-path-dependent definition hashes change,
and existing journal fields and source-file/record references are
qualified by that path. A general private reparent requires an
explicit identity/rebind transaction, including old/new semantic
target alias and dependent pin validation and rollback, not a guessed
field rename or a copy/delete. It remains unsupported. So do mixed
active relocation/route/contract changes, unconstrained branch topology
and cross-scope data/storage/wrapper transfer. The native private child
switch transfer, direct release onto a case tab for end placement, and
full mouse/keyboard/mobile original visual parity are also still open.
The implemented pointer hover selects the destination tab locally,
then an exact edge in the expanded lane.

### Remaining major legacy feature groups: independent next milestones

This inventory consolidates the current A–D rows and the later
verified additions above; it does not reset previously implemented
features or mark speculative designs complete. The original
`docs/V821_UI_BASELINE.md`, pack READMEs and examples remain the
reference; focused Linux evidence is not native-device parity.

| Major feature | Existing verified local slice | Largest remaining independent work and acceptance gate |
|---|---|---|
| Runtime/execution surfaces (A13–A14/B08) | Explicit native confirmed snapshot Build/Run/Stop, Stage lifecycle and scalar interactive Stage, Run logs and packaging | **Next independent feature:** reuse native `packs/frame-control`, `render-input`, `base-ui`, `run-surface` and actual `examples/base-ui` / `frame-loop`. One host-approved real compiled runtime with independent View, Pause/Step/Resume, input and acknowledged actual frame plus Stop/close cleanup; exact persisted revision and separate explicit Build. No simulated preview or arbitrary code service. Native desktop platform evidence separate. Follow with actual audio/surface/physics/rig examples only through their registered pack contracts. |
| Build, pack composition and platform integrity (A01/A09/A15) | Host-approved exact local pack DAG/target selection, incremental supported per-function compile and explicit native final Build, journal restart and file identity checks | Full native dependency/target contract closure and incremental final pack reuse, separately verified Windows/Linux actual target and failure semantics, not merely cross-build. Preserve explicit source approval and no whole-tree read/compiler on routine Save. |
| General structural transaction and identity lifetime (A02/A07/A10/A12) | Exact per-target and bounded typed/group changes, grouped field/object/cell and copied-subtree Undo, confirmed journal/recovery | Reusable mixed dependency-coupled structural plans, stable private-node identity migration and combined move/insert/rebind/Undo, compaction/checkpoint/history and verified fault rollback. Native declaration/graph validators must prove closure; no original-file mutation or weakened Save. |
| Type contracts, semantic catalog and source authoring (A03–A08/B04) | Existing local/schema/nominal/context-defined relationships, reference lifecycle, broad typed values, actual function/Module/Information contracts and explicit Build | Active ABI/schema member evolution, provider/inheritance/reference dependents, dynamic typed selectors and defaults, generalized authored-source contract rebind; exact source and transaction proof for opaque authored use. Do not infer references from equal shape/strings. |
| Functional document and workspace/editor (B01–B06/B09–B10) | Actual local entry, Finder density, relation map, floating windows, local drafts, typed function/graph document, InstantTable, Workspace3D and private arrangement | General graph command/identity transaction first; then v821 native document and input/output/branch/wrapper behaviors, original asset/visual and native IME/accessibility evidence. Pack-provided arbitrary approved renderer lifecycle remains the largest separate View boundary; read-only templates are not that ABI. |
| Assets/resources and target packaging (B07/A14/D04) | Managed File items/folders/preview/migration, native resource reference and explicit package export | Real native OS import/drop/download and general asset consumer/renderer lifecycle, source pack/version compatibility, portable run package and device target verification. RigMotion and Physics2D are actual separate original packs, not new hardcoded editor/game content. |
| Local collaboration and Helper coordination (C01–C05) | Local target-only negotiation, durable revision/incident history, creator/participant permission, chat/YogiBox and deterministic Helper/Worker workflows | Broader permission granularity and physical independent native LAN clients; general grouped negotiation/replay/reconnect, owner-private incident authority and original Helper/Worker/Task replacement states. No invented Worker HP or remote authorization. |
| External integrations/mods/distribution (D01–D04/A13) | Offline fixture Agent and approved local pack graph, no actual live provider or public deployment | Explicit consent and real environment tests only for defined services/security; unsettled mod loader and policy remain user decision gates, not implementation assumptions. |

Priority after this slice: actual FrameControl / RenderInput runtime
milestone, independent of expanding Blueprint's private relocation
identity model. Exact local storage/ownership, current approved code,
native runtime ABI and no ordinary-save compilation remain gates.

Final exact-code evidence at `37115616d55f7fc6c20f7245b314c62a03c3ef6a`
(Linux Chromium/.NET 10):
- branch-transfer, 1 PASS, 86.1 s,
  `/tmp/confectory-native-approved-20070b49dce446b0a76b8a48b0032aef/status.json`.
  Actual root/case pointer drag and cross-case hover-tab/edge pointer
  drag, no proposal or durable change before explicit Save. Stable
  original source IDs, native hash rebind, forged selector/stale and
  mixed-topology refusal, peer draft rebuttal, latest body, grouped
  Undo, explicit lower and actual source-offline native Build/Run.
- cross-private-copy, 1 PASS, 36.2 s,
  `/tmp/confectory-native-approved-e328007f956a4e7ab73dacbc5b49483a/status.json`.
  Actual drag from root into private scope, copy from private into
  root, compound copy into another private group, all descendants'
  distinct identities, typed boundary refusal, mixed topology
  diagnostic, latest body and actual runtime output, grouped restart
  Undo. Both new sections assert no compiler process, original-source
  opens or project DLL access during ordinary editing.
- native-relocation 1 PASS 37.9 s (50298bc2ab124beca970b740ef24e305),
  created-blueprints 1 PASS 31.8 s (4c16ded9b4824290b6de1646b8759df7),
  flow-routes 1 PASS 155.8 s (40788e7caa1b4a59bcc3621b69ba109d),
  execution-enum-lifecycle 1 PASS 71.3 s (12c4ea7d354f422e8b6836900a3702ed),
  floating-blueprint 1 PASS 26.1 s (85709ffb57d749d0994c9c9d6b0da8f4),
  native-property-scope 1 PASS 60.3 s (e8384934354c454496b3ec4a13740eb6).
- Total 8 focused PASS, 505.6 seconds, 78 owned processes reaped,
  zero remaining. Not a new uninterrupted full acceptance run.
- NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
  win-x64 cross-build all passed, zero warnings/errors
  (`/tmp/confectory-winx64-scope-transfer.log`). Native Windows
  execution and any external service unverified.
- Remote work/current independently compared identical to pinned
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`. Local commits only.

### Actual native desktop runtime / FrameControl (A13–A14/B08)

The host-owned confirmed Run pipeline now optionally launches the exact
registered native host target with the original FrameControl v1
current-user named-pipe capability. The capability is generated after
the separate host approval, never supplied by a browser or propagated
to the compiler. The host observes authentic completed-frame
acknowledgements and exposes Pause/Step/Resume and lease detach/reconnect;
it does not implement runtime simulation or a GUI renderer. Existing
native FrameControl Begin/Complete and per-View RenderInput/Window
providers own callbacks, draw and close/input behavior. Nonparticipating
runtimes and unapproved/stale/foreign commands cannot become active
frame controls. Build/startup retains existing timeout; actual runtime
lifetime remains owned until natural exit, Stop or host shutdown.

NativeAcceptance uses the existing ButtonGame example's ordinary
BaseUI, Window, RenderInput, FrameControl and RuntimeBase pack contracts
and existing target implementation selection. A real native Linux
private authenticated X11 display observes actual rendered button
pixels, pointer press/release and two independent View/model values.
The fixture tests actual acknowledged single-draw Step, paused input
separation, stale/authority refusal, reconnect pause, ordinary Save
while the runtime remains at its approved old revision, graceful
closing of one View followed by a single remaining-View Step and final
native shutdown, and new revision Run with separate owned Stop.
Original fixture source bytes remain unchanged.

This restores the external native desktop Run screen and input, not
embedded RunSurface/RunAudio streaming or arbitrary renderer authoring.
Windows native execution, cross-device/native device targets and
general interactive renderer lifecycle remain separate acceptance
gates. Next meaningful runtime feature: use the existing RunSurface
output contract and its exact bounded native output receipt, with
owner-only view/read and input command scopes (do not claim an actual
surface without literal rendered output). Audio and arbitrary target
launch remain separate.

Final-code verification of `97a0b82fc0c5ce19a5d72fc68ff0250c5d3a4148`:
- **frame-runtime, 1 PASS, 246.8 s**:
  `/tmp/confectory-native-approved-e63f7e74abf14eaf99813610669e5f80/status.json`.
  Actual editor explicit native-target Build alone created the expected
  pack artifact without starting a window/FrameControl owner. Then
  separate approved Run displayed two actual native windows. Known
  BaseUI fill/pressed pixels, real XTest pointer and independent score
  observations, Pause/no frame advance, exact acknowledged one-frame
  Step and actual draw telemetry, resumed input, disconnect lease and
  reconnect pause, stale/unauthorized refusal, direct confirmed Save
  while paused with pinned old runtime revision, native graceful close
  and remaining-View Step, new revision owned Stop. Exact original
  source bytes unchanged. Runtime warm trace had no compiler, project
  DLL or original-source opens during Save. Private IPC directories
  and owned process tree eliminated after both graceful exit and Stop.
- project-home, 1 PASS 92.1 s
  (c9f3301f65144ea4873b4beb0fca8532).
- stage-interactive, 1 PASS 142.0 s
  (806fe60f885b4d0bb01ca4a95683a699).
- home-runtime-export, 1 PASS 37.2 s
  (6cbd84a16f274598b362692f04f8eac9).
- local-launch, 1 PASS 17.3 s
  (b8708d959e00424892f709f9efcb0e13).
- performance, 2 PASS/2 PERF, 80.4 s
  (a681f1632b85479c90394cee0de9e01e).
  Linux 15/405 synthetic local objects median warm reopen
  6.8/9.9 ms, six parallel first-editable 58.9/67.8 ms,
  durable Save ack 10.0/13.1 ms, peer visible 145.0/141.4 ms,
  226-byte journal frames both sizes. p95 durable ack 1052/1331 ms;
  no general latency improvement claim. Warm syscall audit zero
  compiler/project DLL/original source accesses.
- Final focused total **7 PASS, 615.7 s**, 43 owned processes reaped,
  zero remaining. Not a new uninterrupted full acceptance run.
- Additional exact-source reconstruction CLI Build on Linux with
  registered `windows` target of the disposable original ButtonGame
  pack closure succeeded: 11 included packs including FrameControl,
  BaseUI, RenderInput and Window; revision 0, executed false.
  `/tmp/confectory-frame-windows-target-evidence.json`.
  The preceding CLI attempt correctly refused the literal "null"
  as a fake source digest; the correct absence of an authored delta
  digest succeeded. This is a Windows-target compilation, not Run.
- NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
  `win-x64` cross-builds all succeeded, zero warnings/errors:
  `/tmp/confectory-winx64-frame-runtime.log`. Native Windows
  display/input/runtime and any external service not executed.
- Remote work/current independently verified identical to
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`; local commits only.

### Embedded runtime output (local milestone)

The existing FrameControl execution boundary now also supports native
RunSurface and RunAudio producer observations. Exact authorized current
job/frame epoch, private same-user pipe, ported native publisher/cursor,
canonical encoding, SHA-256, bounds/retention and discontinuity validation
are required. No surface or audio bytes are stored in the project journal,
logs or ordinary Save. The browser renders actual bounded RGBA via
ImageData, and schedules actual PCM16LE (mono,16 kHz) via an explicitly
enabled AudioContext. Read-only observations are not frame commands,
heartbeat or ACK. Per-project projection state and all audio are cleared
on concealment/navigation/close and owned runtime end; re-observation
never starts sound automatically. Existing platform View input still
belongs to the native runtime, not a fabricated canvas-input bridge.

This is the default software output profile only (640/262144 pixels).
Larger native multipart profiles, UI resize/receipt controls and fuller
render-rate/bounds presentation remain to restore; unprovided output is
unavailable rather than simulated. No physical speaker, external device,
Windows native display/audio or mobile execution claim.

Code checkpoint `1f043eed5d91737a2a84b8d4d29384384328d12a`:
- NativeAcceptance `run-output`: **1 PASS, 96.3s**,
  `/tmp/confectory-native-approved-f6674573063141b8ba7179f8bd8605b6/status.json`.
  The exact existing AudioOutput sample (FrameControl + RunSurface +
  RunAudio) really executed and provided 64x36 RGBA and PCM to Chromium.
  The observed G/B/A pixel and scheduled 16kHz AudioBuffer sample ranges
  were checked. Browser sound required trusted click; Pause ceased fresh
  samples/revisions, Step advanced exactly one real frame, Resume and
  UI concealment/navigation/Stop and a separate new confirmed revision
  Run were observed. Unauthorized project writer, foreign frame epoch,
  pre-approval request and ended owner were refused. Ordinary Save
  during paused runtime appended one semantic delta while old artifact
  remained pinned; Linux warm trace showed no source/compiler/project
  DLL opens; original bytes unchanged. Seven owned descendants reaped,
  zero remaining; no physical audio device accessed.
- NativeAcceptance `frame-runtime`: **1 PASS, 202.9s**,
  `/tmp/confectory-native-approved-fcc4c73c3412419d8c7b8c84532ad0a1/status.json`.
  Existing original BaseUI/RenderInput native two-view drawable windows,
  actual Linux X11 pixels and independent native input, exact frame
  control and lease, graceful native close/Stop and non-producer media
  absence remained valid. Five owned descendants reaped, zero remaining.
- NativeAcceptance `project-home`: **1 PASS, 124.9s**,
  `/tmp/confectory-native-approved-e5ec6ac17132490fa186ea9e04b666be/status.json`.
  Existing independent projects, approvals, Build/Run/Stop, Logs,
  source-offline restart and native home browser flow remain intact.
- NativeAcceptance `local-launch`: **1 PASS, 13.1s**,
  `/tmp/confectory-native-approved-3fa3b23f920f418b86320788944c3d07/status.json`.
  Direct one-use browser project launch, authority and restart preserved.
- Four final focused sections, **4 PASS in 437.2s**, 24 owned descendants
  reaped, zero remaining. This is not a new uninterrupted complete suite.
- NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture
  managed `win-x64` cross-builds succeeded, zero warnings/errors,
  `/tmp/cf-run-output-winx64.log`. Native Windows rendering/playback not
  run here.
- Remote `work/current` independently verified identical to
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`. Local checkpoint only.

### Next asset/animation restoration selection (source audit)

The prior "no Sprite/timeline authoring contract" observation refers only
to literal sprite-sheet/timeline functionality. No Sprite pack or
sprite-sheet/frame-atlas authoring implementation was found in the
tracked pack catalog or original editor-home UI. Image/GIF/WebP
resource preview documents describe bounded decoding/presentation,
not authoring AnimationDeltas. Do not infer a sprite-editor ABI.

There **is** substantial native animation/asset authoring to restore:
`packs/rig-motion` and `packs/render-authoring`, with the complete
`examples/rig-lab` Preview/Workbench/Scene contracts and explicitly
owned `asset-project` (Rig and Render documents), original
`docs/CHECKPOINT_12.md`, and `tests/Confectory.Tests/RigMotionTests.cs`.
RigMotion defines bounded acyclic 3D joint hierarchy, complete
KeyPoses (translation/unit quaternion/positive scale), meaningful
Actions and consecutive duration/Bezier AnimationDeltas. Evaluate and
Project provide one coherent pose and front/side/top orthographic
projections; RenderAuthoring supplies category inheritance, Action
meaning, layer grouping/order/visibility and explicit cross-document
composition checks. The existing Workbench actually had independently
owned front/side Views, playback/scrub, hierarchy/pose/duration/layer
edits and shared draft ownership; original Linux native test evidence
was recorded in CP12. This is a larger proven feature than adding
another resource file codec.

**Selected next restoration unit:** restore a real editable Rig/Render
document workflow and reusable pack-driven geometric preview/independent
View lifecycle through the reconstructed integrated editor. Start with
the actual native Rig/Render schemas and declared policy functions,
not a hardcoded sprite model or game. Admit the owned sample, preserve
original bytes, use the current client-local canonical draft and
confirmed journal (not the old Workbench source-writing/Confirm
workflow), explicitly validate compatible native policy and
cross-document references, and make actual explicit Build/Run consume
the confirmed revision and native preview functions. Add hierarchy,
KeyPose/AnimationDelta and layer authoring in proven native operations;
do not silently serialize an unsupported ambiguous compound or
invent stable subfield/array identity inside the native JSON string.
Demonstrate independent Views/time/projection, edits/restart, actual
geometry and locally scoped input, invalid/cyclic/meaning/reference
refusal, and ordinary Save without compiler/DLL/source access.
Keep native current-owner lifetime boundary and no unapproved code.
This is not yet implemented in the reconstructed editor. No skinning,
IK, mesh/sprite generation, remote asset fetch or new asset format
is implied. Resource browser's actual subsequent gaps remain bounded
large-file transfer, broader verified image codecs and resource
descriptions/editing per original V6/V7 contracts; keep them separate
from animation semantics.

The concrete admission caveat for that next slice is that
`asset-project/Rig.celem` and `Render.celem` extend the pack's native
RigDocument/RenderDefinitionDocument objects and contain the legacy
`value document = "..."` JSON string; the owning pack schemas use
`value dataFormat`, not an invented typed sprite schema. First prove
that existing-format inherited string editing can be admitted with
its proper declaration and ownership semantics. Within a string the
native policy has domain-local joint/Action/KeyPose/layer IDs, but
the journal's current scalar target is the entire Document unless an
exact semantic subtransaction adapter is proved. The old asset
project's Main only prints a compilation receipt; actual preview
requires the original `SceneCreate/SceneFrame/SceneInput/SceneClose`
consumer and composition contracts, not that log line.

### Native RunSurface profile and size completion

Local code checkpoint `04fe5f0ddf4ac5e2ced7a19d903ff58bbfd5af50`
removes the default-only observation cap by recognizing the original
native explicit profile receipts (not by raising an arbitrary global
limit). The native publisher, sequence/CAS and one-pending size
semantics remain. Browser sizes and ACKs come only from complete actual
Present pixels; no implied Step/Resume/heartbeat. Each native part is
bounded and matched with its immutable metadata; one decoded image
and full SHA are validated before bounded per-owner HTTP slices, with
whole-image browser SHA before canvas replacement. The 300ms native
I/O limits remain, plus one scratch allocation per transfer and a
bounded expiring transfer per owner. No output history or project
state is written.

Final-code native Linux + actual Chromium evidence:
- `surface-profiles`: **4 PASS, 187.1s**,
  `/tmp/confectory-native-approved-821366c02e73480380ab276b3f807bc0/status.json`.
  Original resizable, HD, FHD, QHD examples actually produced 640×400
  (1 part), 1280×720 (5), 1920×1080 (11), 2560×1440 (19).
- `surface-profiles-large`: **2 PASS, 93.0s**,
  `/tmp/confectory-native-approved-e3b2ca21e8cd4cbd9f6bd5e151f4fb10/status.json`.
  Original explicit DCI4K and Custom produced 4096×2160 and 8192×1080
  (45 parts each, 35,389,440 RGBA bytes each). This is not 8192-square,
  continuous FPS or physical 4K monitor acceptance. Prior traced
  candidate timed out at the 4K canvas after four earlier passes
  (`00abe55c9162473abc7fbaf010e69676`); the exact reason was not
  established. Final large-profile case runs actual native owner and
  browser without the syscall tracer, keeps the original cumulative
  size/I/O limits, and includes refusal/actual resize and re-observation.
- All six examples showed an accepted/pending resize while paused,
  exact one Step and real size ACK, far-corner pixel, unchanged paused
  image, new complete image on returning from Hide, authority/cap/stale
  refusal, foreign transfer refusal where multipart, zero project
  journal changes and unchanged original bytes. Actual Stop completed.
- `run-output`: **1 PASS, 73.3s**,
  `/tmp/confectory-native-approved-308c0a33849543f2b70c50f27da52e06/status.json`.
  Real PCM WebAudio, explicit gesture, no replay, actual canvas and
  new owner isolation remain valid; traced ordinary Save no
  compiler/project DLL/original source access.
- `frame-runtime`: **1 PASS, 187.3s**,
  `/tmp/confectory-native-approved-45088f766ac34481b1d12aa95448b609/status.json`.
  Native two-window draw/input and Pause/Step/Resume, lease, close/Stop,
  media non-producer behavior and ordinary Save isolation passed.
- Final four focused sections **8 PASS, 540.7s**, 33 owned descendants
  reaped, zero remaining; one dead private socket from failed disposable
  candidate removed after same-user/type/empty-live-socket checks.
  No new uninterrupted full suite claim.
- All four managed win-x64 builds (NativeAcceptance, LocalWebProbe,
  LegacyDemo, AgentVersionFixture) passed, warnings/errors zero,
  `/tmp/cf-surface-final-winx64.log`. Native Windows and external
  physical devices not tested.
- RunSurface itself is a read-only software output attachment: it
  neither exposes native Window tokens nor defines browser input.
  Original RenderInput::Pump/Draw are actual native View-local
  contracts using opaque platform tokens; existing native input
  accepted separately. No guessed browser pointer injection or
  GPU/window capture was added. Preset/auto-size UX and bounds overlay
  remain distinct from the now-working manual native size CAS.
- Remote `work/current` independently identical to
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`. Local-only.

### Native Rig/Render asset workbench — restored bounded slice

Code checkpoint `53593d879fb1dc2b8b2aec4c50f8b502278fab67`.
The original inherited `RigDocument` and
`RenderDefinitionDocument` declarations are now editable when one
unambiguous local leaf pair is admitted and both optional pack
manifests/bodies/declarations exactly match the captured native policy
(no different provider selection). Their native `value document`
strings are deliberately one atomic journal target per document,
within the 65,536-character editor bound, not a fictitious collection
of stable array-index deltas. Other projects and already complete
image resources do not need either pack.

The actual integrated object editor offers existing stable joint
parent, Action/KeyPose and transform fields, AnimationDelta duration
and Bezier controls, plus category/object declared layer visibility
and order. Raw JSON and structured controls share one client-local
draft. The original RigMotion and RenderAuthoring Command bodies and
rig-lab Compose source are compiled into the host at host build time
with the exact native delegates, not executed from the project DLL
on Save. The current pair's domain and cross-reference constraints
are validated at the existing atomic confirmed commit/replay
boundary. A changed body is materialized only as the native local
metadata literal in explicit approved private Build reconstruction;
original source and registered pack bytes remain untouched.

Two independent browser orthographic views use stateless requests
for the **confirmed** project pair, original native Evaluate/Project
and resolved layer outputs. Each has own Action/time/loop/playback
and canvas; no private draft payload, server panel state or implicit
project Run is involved. Canvas paints native projected geometry
only, not a new rig solver. Close/collapse/hide/disconnect retire
local playback and stale sampling. This does not restore an exact
native floating Workbench window, sustained 60Hz rendering, multiple
ambiguous pairs or per-member stable journal edits inside the JSON
string. Existing separately completed image resources remain
independent, as required. A true picture-per-frame/KeyPose asset
association remains a distinct requirement: the native Render
reference field is metadata, not an implemented image-frame
mapping. No speculative Sprite schema, mandatory Rig, skinning,
IK, image generation or remote asset fetch has been introduced.

Final exact-code Linux actual Chromium evidence:
- `rig-workbench`: **1 PASS, 33.8s**,
  `/tmp/confectory-native-approved-9eda2b62393e43a6b9d819957dc1cea9/status.json`.
  Exact original source asset documents and native pack declarations,
  actual UI parent/KeyPose translation/duration/Bezier/layer controls
  (asserted actual native values), independently sampled front/side
  time/plane, actual canvas pixels and playback. Local edits sent
  no messages; explicitly requested confirmed preview sent only
  ID/Action/time/plane/loop. Existing target-only proposal and peer
  overlap rebuttal kept both drafts; cycle and unknown joint
  rejected; limited role refused. Confirmed journal exactly two
  changes, exact revision restart, source bytes unchanged; traced
  Save zero original source/compiler/project DLL opens. Actual Home
  explicit console-approved Run consumed revision 2 using the
  existing rig-lab provider binding declarations in a disposable
  consumer and original native packs. Duration 3, resolved tool
  layer invisible/order3, and all native output joint IDs/parents
  and projected coordinates matched browser's exact 1.5s side
  preview to 1e-9 numeric tolerance.
- Earlier fixture refused the unsupported Android target, then
  the actual native compile correctly refused missing native
  provider bindings. Disposable fixture was corrected using
  original provider-bindings.txt; no target or validation guard
  relaxed. Later comparison exposed an asynchronously sampled
  preview basis; final acceptance waits exact Action/time and
  compares actual semantic coordinates, rather than treating a
  stale observation as a product success.
- `resource-preview`: **1 PASS, 43.0s**,
  `/tmp/confectory-native-approved-9ae22078f4f64cb680a513e0d8e3e527`.
  Existing direct finished PNG copy/actual raster preview without
  Rig, safe MIME refusal and local lifetime remained functional.
- `local-workspace`: **1 PASS, 17.9s**,
  `/tmp/confectory-native-approved-b569b776e18c494c8e677cc1f0021338`.
  Existing local open/close, target-only conflicts and reconnect.
- `project-home`: **1 PASS, 86.7s**,
  `/tmp/confectory-native-approved-cb108a1365d64771b8e974a04702900b`.
  Existing actual multi-project and approved Build/Run/Stop lifecycle.
- `performance`: **2 PASS/2 PERF, 58.0s**,
  `/tmp/confectory-native-approved-1345f3f5d5f246579ceef79ca2edb02c`.
  15/405 local objects: warm reopen 3.4/4.6ms, six parallel
  first-editable 40.65/45.6ms, durable acknowledgement medians
  6.2/7.75ms, p95 997.7/898.5ms, peer-visible median 167.9/168.7ms,
  226B journal frames both sizes; no compiler/project DLL/original
  source reads in warm trace. Not a general improvement claim.
- Final five focused sections **6 PASS, 239.4s**, all zero remaining
  owned processes. NativeAcceptance/LocalWebProbe/LegacyDemo/
  AgentVersionFixture win-x64 cross-builds: all succeeded with
  zero warnings/errors (`/tmp/cf-rig-final-winx64.log`).
  No new uninterrupted full suite or native Windows device claim.
- Remote `work/current` verified identical to
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`. Local-only.

#### Follow-through — real picture/KeyPose association

RenderAuthoring now explicitly owns optional managed finished-picture
references and ordered Action tracks, and the existing rig-lab Compose
checks ordered native KeyPose IDs. The actual integration admits a
Render-only leaf without requiring Rig, or the existing Rig/Render
pair. Local owner chooses previously imported static PNG resources;
no new artwork generation, network URL or raw filesystem access.
The native picture metadata is a local document draft until ordinary
target-only Save verifies the referenced active resource identities,
hashes and bounded static PNG format. Independent timed images and
pose-bound images share the original Action identity. At an authored
pose boundary the actual held image changes; native interpolated
skeleton remains separately visible. A finished image alone has no
skeleton dependency. Referenced-resource removal refuses; startup,
editor package export and restore verify active referenced bytes.
Original source files and old captured pack capability remain intact.

Focused actual Linux Chromium `rig-picture-timeline`: **1 PASS,
46.9s**, evidence
`/tmp/confectory-native-approved-60d2423484d74c8db646f4219608590d/status.json`.
Two separate real-format disposable projects, actual imported 2x2
red/blue PNGs and pixel assertions, creation of stable independent
frames and fixed KeyPose bindings via browser controls, exact
boundary/endpoint/loop, simultaneous actual skeleton and picture,
no draft POST, target-only Save and zero warm source/compiler/project
DLL access in trace; wrong hash, unknown KeyPose, unauthorized read
and removal refusal; restart, explicitly approved native Build/Run
of both documents and image-only editor package export/restore.
All owned processes reaped. Actual native Run selects the resource
ID/hash and frame identity; the editor presents actual image bytes.
Plain game executable does not automatically ship or render picture
pixels. Limitations: one local pair or Render-only leaf, bounded
static PNG, one document-level journal target, local owner only,
no generated tween art/texture atlas/skinning/alignment or multiple
ambiguous native pairs. Windows native validation remains distinct.

Exact implementation checkpoint `f8e8f2d953ea8aab3c232976c317a7baffaf5e55`:
- **Uninterrupted cumulative Linux NativeAcceptance: 113 PASS,
  3651.9s (60m52s)**; 281 owned processes reaped, zero remaining.
  `/tmp/confectory-native-approved-7d46f7257bbe4f0d913e9cda90c343cd/status.json`.
  Includes all accumulated collaboration, graph, native renderer and
  resource work, all six RunSurface profiles, original Rig workbench,
  both real picture modes, package restore, and explicit Build/Run.
- NativeAcceptance, LocalWebProbe, LegacyDemo and AgentVersionFixture:
  all win-x64 cross-builds succeeded with zero warnings/errors
  (`/tmp/cf-picture-winx64.log`). Native Windows execution not performed.
- Same run's small/large (15/405 objects) medians: first editable
  22/23.25ms, six parallel 35.95/43.95ms, warm reopen 3.7/3.75ms,
  durable ack 7.8/8.8ms (p95 845.1/916.7ms), peer visible
  171.95/173ms, 226B journal frames, warm read response zero bytes.
  Linux syscall audit reports zero original source open, compiler
  exec and project DLL open for both sizes. No performance improvement
  or native Windows timing claim. Exact evidence:
  `/tmp/confectory-native-approved-7d46f7257bbe4f0d913e9cda90c343cd/integrated-performance.json`.
- Remote `work/current` remains pinned at
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`. Local checkpoint only.

#### Native runtime picture consumer and detached resource attachment

The current exact native RenderAuthoring Command adds pure bounded
PNG raster conversion. Existing historical exact command captures
(no-picture or prior picture-capable) preserve their behavior. Host
explicit Build/Run captures the confirmed project's referenced
active assets and ledger revision under the same gate; exact console
approval binds the resource digest. The detached native child
verifies the journal's exact picture reference set and copies
the approved bytes to the private output via the existing runtime
resource descriptor, not a new engine asset format. No unrelated
resources, source paths, new HTTP/remote interface or implicit
compiler work on Save. Runtime export continues its separate explicit
capture contract. Context/interactive Stage attachment is not
implemented by this slice.

The actual independent native example
`examples/rig-lab/picture-runtime` uses WebUI Resource for exact
declared bytes, RenderAuthoring for picture selection and RGBA
conversion, RigMotion for native sampled projection, and
FrameControl/RunSurface for output. Only the authored consumer owns
its illustrative geometry and layout. Ordinary Save and asset
retirement affect the current journal, not an already approved
running child. Native Windows and standalone physical display
adapters are separate tests. The example is a bounded native software
surface rather than a general skinning/texture/production renderer.

#### Next independent restoration candidates (after picture runtime)

1. **B04/B10 native reusable View lifecycle:** the actual original
   `packs/element-view` contracts borrow EditWorkspace (`Create`,
   `Bind`, `Poll`, `Layout`, `Labels`, `Input`, `Close`).
   The reconstructed template/view projection is not this compiled
   lifecycle. First verify a native provider can use an explicit
   scoped confirmed snapshot and typed local intent adapter without
   the old source-writing workspace, then two independent View
   handles over one shared canonical draft, focus/resize/input,
   disposal, permission and explicit Save. Compile only at explicit
   approved build or reusable provider initialization. If the
   legacy ABI is insufficient, document the exact missing binding
   rather than invent an unrestricted arbitrary renderer bridge.
2. **A09/A01 native final pack artifact reuse**: use actual target
   compiler inputs and declared dependency closure for explicit
   per-pack rebuild/reuse across confirmed revisions, including data
   only versus source/contract changes, exact target identity,
   invalid specialized body and old verified artifact. Current final
   Build reconstructs a private tree; previous per-function tests
   do not establish cross-revision final pack reuse. Keep ordinary
   Save at zero compiler/DLL and no original source access.
3. **A02/C03 durable snapshot/checkpoint/compaction**: the confirmed
   revision journal still accumulates history. Implement a bounded
   explicit checkpoint with atomic publication, retained undo/replay
   semantics and process-crash testing before any compaction; never
   silently drop unresolved evidence or mutate original project.
   This is separate from individual Save latency.

Existing generic physics native runtime scope, real device rendering
and native Windows verification, and broader imported declaration
graphs remain open. Internet/provider authorization and mod-loader
policy are explicit decision gates, not inferred by the above work.

Focused actual Linux .NET/Chromium evidence (current exact code):
`rig-picture-runtime` **1 PASS, 173.2s**,
`/tmp/confectory-native-approved-95a1d46f8fb545709e3e2009fecb3d59/status.json`.
The real independent native child produced red/blue KeyPose frames
and a separate actual native skeleton viewport; the image-only test
had neither the Rig declaration nor the RigMotion pack/registry and
produced changing image pixels through the same native consumer
with an unused optional pose binding. Actual imported RGB, indexed
palette and Sub/Up-filtered RGBA images including half-alpha blend
were observed in the real native output. Explicit Build copied only
the two referenced PNGs (third unrelated PNG not exposed); digest
and byte checks passed, tampered standalone copy failed. Live
revision-1 Run kept original picture bytes even after direct revision-2
Save and retirement of the no-longer-referenced asset in the live
resource journal; after server restart the new explicit Run displayed
the newly confirmed green frame. Source bytes and journal counts
matched, ordinary Save trace showed zero original source/compiler/
project DLL access. All owned test processes reaped.

Exact implementation checkpoint `1db8467e084313b68a7d5c2d0065bdd873998f04`:
- Final seven focused native Linux sections: **8 PASS / 516.8s**,
  62 owned processes reaped, zero remaining. New runtime and all
  the immediately affected actual acceptance paths:
  - `rig-picture-runtime`: 1 PASS, 173.2s, evidence above.
  - `rig-picture-timeline`: 1 PASS, 50.0s,
    `/tmp/confectory-native-approved-d93d84eaa7924e65b72a5e9b5b54311d`.
  - `rig-workbench`: 1 PASS, 36.5s,
    `/tmp/confectory-native-approved-8cc27e6b93db45bd90439db2c9464339`.
  - `runtime-package`: 2 PASS, 67.9s,
    `/tmp/confectory-native-approved-ddb68d7ae0f44825aeb38a0a7617f0c9`.
  - `home-runtime-export`: 1 PASS, 27.8s,
    `/tmp/confectory-native-approved-539dad8f868e4a52959f2e50976e6672`.
  - `run-output`: 1 PASS, 75.9s,
    `/tmp/confectory-native-approved-a87438fbb0964e71814ba7f90e982493`.
  - `project-home`: 1 PASS, 85.6s,
    `/tmp/confectory-native-approved-fc0db81030db4cde9a9f94ea83c4ffce`.
- All four NativeAcceptance/LocalWebProbe/LegacyDemo/
  AgentVersionFixture win-x64 cross-builds succeeded, zero
  warnings/errors (`/tmp/cf-picture-runtime-winx64.log`).
- The preceding uninterrupted 113 PASS is on the earlier
  `f8e8f2d9` checkpoint; no new complete suite is claimed.
  Windows native execution and physical devices not tested.
- Remote work/current confirmed identical to
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`; local only.

#### Actual precompiled native ElementView lifecycle (B04/B10)

Reused **unchanged original** ElementView Create/Bind/Poll/Layout/
Labels/Input/Info/Close and the public EditWorkspace Read/List/
Subscribe/Poll/Unsubscribe contracts. The previously file-backed
workspace provider is not reached by the native plan. The fixed
client alternative provider only borrows the browser's already
authorized local snapshot. All eight original implementation
bindings and five local alternative provider bindings are verified
before an explicit existing BrowserWasm target Build. The real
browser managed WASM runtime has a separate local workspace and
independent native handles; it has no HTTP/project mutation/source
or compiler operation. The original native Layout/Labels first
four readonly slots are displayed in the existing primary and
independent card/table windows. Canonical interactive typed fields
remain the existing same draft and direct Save path. Old prototype
self-Confirm/command slots are intentionally excluded, not restored.
This proves the compiled View lifecycle and view-data boundary,
not a full arbitrary compiled custom-control renderer ABI.

Explicit preparation compiles the fixed repository-owned canonical
UTF-8/LF sources via the native Builder and existing BrowserWasm
target. Its manifest binds all served artifact bytes and the fixed
input fingerprint. The host receives the exact digest as explicit
configuration and serves that digest's approved static module on
loopback only; altered/mismatched artifacts fail closed. No remote
project code or arbitrary paths. The regular editor and test host
do not require the wasm-tools workload. When missing, the optional
compiled gate explicitly SKIPs in the cumulative runner and normal
Universal/template controls remain available. A later in-page
withdrawal clears only the native provider projection and closes
its handles; regrant can initialize the retained local module anew.
No server open/close/resize/draft messages; a cache miss uses the
existing ordinary authorized object read. Nothing is recompiled on
opening individual windows or on property/data Save.

Actual prepared artifact (local Work, not Git, no publication):
`/workspace/confectory-elementview-bundle-4b3a72c4`.
Receipt SHA-256:
`162b947ecb957add5dc640971240b141af1ddc59d81a8cba407f8c0fef2e8c5b`.
Fixed canonical input fingerprint:
`4b3a72c4f4a426823b4545662fb9022fad23457ce02d4cf2550bb1f319424e37`.
190 served files, 29,059,796 bytes; verified after durable local
copy. The official .NET 10 wasm-tools was installed in an isolated
temporary SDK for preparation only; initial overlay inode failure
was resolved by moving that developer SDK to the temp filesystem.
No tool installation on the ordinary editor runtime. Current
Windows CRLF fixed-input build normalization is implemented; native
Windows host/browser execution not tested.

Actual Linux Chromium focused `compiled-element-view`: **1 PASS,
58.9s**, 8 owned processes reaped, zero remaining.
`/tmp/confectory-native-approved-0deeeebedb1a40558af1a05370cc751e/status.json`.
Proves exact digest/tampered artifact/no-overwrite/stale route
refusal; actual native WASM boot/resource and original eight
function use; separate card/table native IDs and independent
resize/close/reopen, shared canonical property edits through
independent and primary View/Universal, peer committed changes,
readonly/limited isolation, local Bind, same-page withdrawal/
regrant and cold layout restore, explicit separate native Build/Run.
Warm syscall trace confirms no compiler/project DLL/original source;
local editing sends no proposal until Save and target-only preflight.
Single actual browser cold first View (authorized read and module
boot) **1,053.8ms**; warm cached second View **30.5ms**, warm renderer
resource reload zero. Initial static transfer 27,022,644 bytes;
this is the full .NET WASM runtime, not an editor object read or
a Windows performance claim. Evidence:
`/tmp/confectory-native-approved-0deeeebedb1a40558af1a05370cc751e/elementview-performance.json`.
Remaining View gate: general compiled typed control/intent binding
beyond the readonly legacy Layout/Labels projection, arbitrary
approved project renderer ABI if defined by existing contracts,
cross-platform artifact distribution/native device verification.

Exact implementation checkpoint `562e4ea1eab2e9eed80fb319159b6a6b4ea5bb3b`:
- Final seven focused Linux sections: **8 PASS / 364.2s**,
  68 owned processes reaped, zero remaining.
  - `compiled-element-view` (approved actual WASM): 1 PASS,
    58.9s, evidence above.
  - `project-views` with compiled module configured: 1 PASS, 51.1s,
    `/tmp/confectory-native-approved-b4ff4654e2064342ad9f39c52f299da1`.
  - `view-lifecycle` with compiled module configured: 1 PASS, 28.8s,
    `/tmp/confectory-native-approved-ed9314dd6abf415a90f8cddc9652c775`.
  - Unconfigured fallback regressions: `local-workspace` 1 PASS,
    54.7s (`/tmp/confectory-native-approved-49ca4fb950704764bda14a2bf3a06f5a`);
    `private-draft-recovery` 1 PASS, 28.9s
    (`/tmp/confectory-native-approved-fb19e7a3afbe445cbb654a6753eac333`);
    `project-home` 1 PASS, 81.4s
    (`/tmp/confectory-native-approved-63ada800869f48dcb3dad477dfb9f6f8`).
  - `performance` unconfigured fallback: 2 PASS, 60.4s,
    `/tmp/confectory-native-approved-d10ced60a0b34055b4e33b3e528c86da`.
    15/405 objects warm reopen 5.05/5.5ms, six parallel editable
    51.3/43.4ms, durable ack 8.45/7.4ms, journal 226B; syscall
    audit zero compiler/project DLL/original source accesses. No
    broad performance-improvement or Windows timing claim.
- Four NativeAcceptance/LocalWebProbe/LegacyDemo/AgentVersionFixture
  win-x64 cross-builds passed with zero warnings/errors
  (`/tmp/cf-elementview-v2-winx64.log`). The previous full 113 PASS
  is the earlier checkpoint, not a new uninterrupted cumulative
  run of this change. Native Windows execution not performed.
- No owned preparation/test descendants remain. Exact durable
  bundle copy verified by the ordinary SDK without wasm-tools.
- Remote `work/current` confirmed identical to
  `00ae463030e3fe02cae2eb531e6a45b9614452f0`; local-only commits.

#### Approved ElementView preparation and native pack cache (B04/B10, A09)

The browser schedules the optional precompiled ElementView module after
the authorized catalog is available and the workspace is usable. It
does not await the WASM setup in Connect or ordinary window opening.
A compatible authorized View is required before starting and before
initializing the downloaded module, and availability/identity is checked
again on completion. An unavailable module leaves canonical property
editing available. No synthetic native View is created in advance;
windows use the already-prepared module and their own real native handles.
This is asynchronous preparation in the same browser context, not a
claim that every main-thread WASM startup phase is free of CPU stalls.
The measured 29 MB static runtime bundle is unchanged.

The approved ordinary Home Build / finite Run of a confirmed revision
now uses the existing native Builder contract and imported implementation
cache seam. At an explicit approved job only, independently reconstructed
and validated disjoint registered pack trees are copied from captured
bytes to private stable content-addressed source capsules. A separate
compile-only manifest changes only their registry locators; original
reconstructed native manifest and source files remain intact. This
preserves the actual generated C# `#line` path (and thus CallerFilePath),
rather than normalizing semantically meaningful compiler inputs.
The original Planner, target fingerprint, contract grouping, generated
C# bytes, selected Blueprint input proof and native artifact integrity
checks still control selection and cache keys. Root-authored C# remains
in its distinct job directory and conservatively recompiles; this is
not complete root-pack or full-link reuse.

One current cache receipt per project slot is held in host memory;
its exact prior file identity/metadata/bytes and tree are independently
observed at the next approved Build. The private cooperating writer
lease and root permissions are enforced using Linux/Windows native
helpers. The current accepted pack source bytes are verified before
and after compilation; prior cache entries may not be silently
replaced; the produced evidence is checked again before receipt
publication (including after finite Run). A failed/changed/ambiguous
cache never becomes the current receipt; a subsequent separately
approved job uses the existing cold path. At most eight fresh cache
roots per host/project session, each observed with a bounded file/tree
budget. Old evidence is retained; no auto-removal of uncertain
directories and no claim against a noncooperating program running
under the same account. No reuse across a host process restart.
Context/Stage/frame/picture/runtime export jobs retain their original
isolated paths. Imported pack source/target changes produce new
native identities; same-directory multiple pack registrations and build-tool groups
are not relocated. Nested registered dependency trees retain their
original relative layout in a single capsule; a changed subtree
conservatively invalidates that layout as a unit. General imported Blueprint and
information/module-flow pack reuse still needs targeted evidence.
No original project access, cache observation, DLL access or
compiler work is added to ordinary Save. Cache receipts and paths
remain host-only, not browser path parameters or trust grants.

Measured at local implementation `a74593cd90135676b567351f9d177eb35724097c`
(Linux Chromium; not a Windows runtime benchmark):

- The approved actual WASM module transfer was throttled at 4 MB/s,
  then the throttle removed. While the module was still pending, the
  ordinary Count field opened, accepted an actual dirty input, and
  remained enabled; CDP-driven open/edit took 177.5 ms under the
  throttle. Preparation completed in 1696.6 ms with native View count
  zero. With the object cached, prepared first View took **73.6 ms**,
  second View **36.0 ms**; no warm renderer resource reload. Same
  authorized bundle, limited role did not start module, canonical
  drafts and real native lifecycle remained functional. The old cold
  first View was 1053.8 ms in a previous separate test; these are not
  controlled end-to-end speedup ratios.
  Evidence: `/tmp/confectory-native-approved-aabf5d148b124101ab09bf3ad2aeec80/elementview-performance.json`.
- Actual selected two-pack native Build/Run cold: **2 implementation
  pack compiler calls, 2 contract pack compiler calls**. After a
  confirmed data edit: **1 and 0**. After a confirmed root C# body
  edit and again on explicit Build-only: **1 and 0**. The unchanged
  imported pack and both contract packs were actually reused; the
  executed output changed to the new root body result. Cold vs warm
  native implementation compiler buckets 3529.1 vs 2098.5/2121.9 ms;
  contract compiler bucket 2720.8 vs 0 ms. Final link still invoked.
  Different native target: 2 and 2, no incompatible hit. Actual
  CallerFilePath returned the real unchanged captured source path.
  Deliberately altered cache source refused without overwriting it,
  separately approved cold retry produced the proper output, invalid
  authored source refused, independently linked prior artifact still
  executed, corrected source ran. Ordinary Save syscall trace
  excluded compiler process, project DLL, original and cache paths;
  original native source bytes identical. Evidence:
  `/tmp/confectory-native-approved-fb20e1e163b84ee59252c4df22fdc2db/incremental-pack-build.json`.
- Actual approved three-pack transitive graph: first version compiled
  all three, exact new version compiled all three, identical current
  graph repeated **0 pack compiler invocations** with all three named
  in reusedPacks. Both version outputs, offline restart from captured
  inputs, independent source/version checks and original bytes passed.
  Initially the warm assertion exposed nested registered dependency
  roots excluded by the disjoint-only proof; retaining the exact
  nested physical subtree as one capsule fixed it. Evidence:
  `/tmp/confectory-native-approved-c405814187e34b289d6e1aeaab53dbe3/status.json`.
- Final six focused native sections at the implementation checkpoint:
  **7 PASS / 464.3s**, 44 owned processes reaped, zero remaining.
  `local-pack-graph` 92.4s, `incremental-pack-build` 156.9s,
  `compiled-element-view` 31.6s (above);
  `project-home` 86.8s
  (`/tmp/confectory-native-approved-a46c5f6214344fc9b3ba91f7513364bc`),
  `view-lifecycle` 31.7s
  (`/tmp/confectory-native-approved-5ab4c5012e38491b8e8b17179df5f671`),
  `performance` 2 PASS, 64.8s
  (`/tmp/confectory-native-approved-97b5d486efa445f69f8b84e60fe17a51`).
  The 15/405 object warm reopen median was 3.7/5.1ms, six parallel
  editable 41.7/43.3ms, durable ack 8.25/7ms, journal 226B.
  The ack p95 was 1032.6/897.4ms in these samples; no tail-latency
  improvement claim. Actual Linux syscall counts were 0/0/0 for
  original source/compiler/project DLL accesses after readiness.
- Four native project win-x64 cross-builds (NativeAcceptance,
  LocalWebProbe, LegacyDemo, AgentVersionFixture): 0 warnings/errors.
  Native Windows execution has not been done. The previous complete
  113-PASS Linux suite remains the earlier checkpoint; no new
  hour-long cumulative suite claimed here.
- Next A09 boundary: reuse unchanged root-owned authored compilation
  without changing meaningful source locations or mixing distinct
  accepted revisions; preserve independent executable artifacts and
  prove compiler inputs before implementation. Runtime-bound,
  resource/export/context and broader imported graph/nominal-contract
  cache cases must be separately verified.

#### Explicit development function DLL layout (A09)

The original native final pack ABI is intentionally unchanged. Host
catalog entries may explicitly enable `developmentFunctionBuild: true`;
the user's ordinary project window then offers a separate **development
function DLL** Build/Run selection (default is still final pack DLL).
The selected layout is bound into the exact confirmed revision/source/
target approval and verified in the actual child receipt. Unenabled
projects cannot request it by HTTP. Context, frame/Stage, resource-bound
and runtime-export jobs keep their established separate paths; a
resource-bound development request is refused, not silently converted.
Development output is not advertised as a distributable pack artifact.

The existing native Planner still selects and validates the complete
reachable typed provider graph; native contract assembly selection,
generated C# type names, Blueprint lowering and node evidence, target
tool fingerprint and final linker are reused. In the opt-in profile the
native Builder compiles each selected **root-owned implementation** as
one separate actual `Implementation_<stable semantic id symbol>.dll`.
Registered external packs retain their existing pack assembly grouping.
The logical pack artifact record aggregates the actual implementation
artifacts and their keys; the separate development layout identity also
participates in final link identity. No small-DLL artifact is passed off
as the final pack DLL. The regular Builder constructor/Check/default
Build remain the original layout.

For exact captured C# source, the approved host constructs an immutable
private body capsule keyed by owning identity, admitted relative source
path and exact bytes. The actual capsule path is passed to the generated
`#line` directive, and the Builder compares the original selected
snapshot bytes and decoded body with the prepared physical source.
No path normalization to force a cache hit. The unit key binds selected
implementation/function ID, body origin, selected variant, declared path,
exact body bytes, generated source, original compiler/target identity,
and physical contract artifact keys; Blueprint unit additionally binds
the exact native node compiler payload, with fresh graph observation on
every requested Build. Distinct source paths/targets/contracts cannot
silently reuse an earlier implementation. A private body edit or graph
node edit need not invalidate unrelated implementation binaries.
Public contract pack grouping is retained: changing a physical public
contract DLL correctly invalidates all consumers of that artifact, not
merely the changed function. Final linking still occurs per approved
Build. No automatic compilation/activation on Save, and no live swap.

The assembly grouping and physical development source capsule path are
observable to authored C# (e.g. CallerFilePath, reflection, assembly-local
cross-implementation references, or adjacent-file assumptions).
Development is explicitly separate, not a claim that every arbitrary
authored C# assembly-relative assumption is interchangeable with a
final pack. Rejected development compile is a diagnostic; the separately
approved original final pack layout is available, never an automatic
fallback. A failed/tampered cache receipt is discarded; a subsequent
explicitly approved development job may compile cold in the *same*
development layout. Old independently linked executable artifacts and
uncertain cache evidence are retained. No cache reuse across a host
restart claimed. Native Windows execution is a separate validation gate.

#### A02 next boundary: confirmed journal checkpoint (investigation only)

The actual `headless-core/Core/RevisionJournal.cs` has a
`CFCT-DELTA-1` + schema-identity header, length/complement framed JSON
commits with SHA-256, strictly sequential revisions, write+flush+readback
and owned file verification. Startup independently replays all accepted
frames and only truncates an isolated incomplete tail under its existing
recovery policy; corrupt full frames remain blockers. Explicit Home
snapshot currently locks the confirmed revision, verifies physical
baseline and journal identity, and `CopyConfirmedTo` copies/compares
every accepted frame with live accepted bytes, limited to 32 MiB.
Individual frames are limited to 1 MiB. Ordinary Save does not copy the
full journal. This is an explicit build snapshot, **not** a replay
checkpoint or log compaction.

A safe next checkpoint cannot contain just current values. The journal
retains commit IDs/author/changes for idempotent retries and Worker
provenance, latest Worker indexes, per-target version/identity and the
256-entry retained history (some exact inverse/Undo proofs depend on
this). TargetCollaborationProbe's `onApplied` callback reconstructs
dynamic schema/creation/function/contract/Blueprint/semantic/typed
data/inheritance/project settings and projection state as replay
proceeds. A checkpoint needs an exact approved baseline identity,
validated prefix/byte boundary and revision, equivalent durable semantic
state/indexes, commit identity/Worker/Undo evidence and a tail replay
contract. Existing resource journal is also a separate validated writer,
not a replacement for project checkpoint state. First implement an
explicit host-only immutable checkpoint alongside the unchanged journal,
compare complete independent replay and restore against it, verify
physical source/authority/prefix and fault recovery across publication
and restart on both platforms. Only consider compaction after proving
every old/new authority and retention boundary. No truncation, new
persistence schema, or startup shortcut is enabled by this investigation.

Measured native acceptance at product checkpoint
`e31928794a3196228246e3fc29550f9614caa171`:

| Actual approved Home job (4 root implementations + 1 imported pack) | Implementation compiler requests | Contract compiler requests |
| --- | ---: | ---: |
| First development Run | 5 | 2 |
| Data-only confirmed edit then Run | 0 | 0 |
| Root C# body edit then Run | 1 (exact changed implementation) | 0 |
| Root Blueprint authored-node edit then Run | 1 (exact changed implementation) | 0 |
| Same-revision development Build-only | 0 | 0 |
| Different target | 5 | 2 |
| Explicit original final pack Build | 1 root pack, imported pack reused | 0 |
| Select development again at unchanged revision | 0 | 0 |
| Separately approved cold retry after tamper refusal | 5 | 2 |

Cold native compiler buckets: 8412.7 ms implementation, 2881.2 ms
contract; C# edit 1812.2 ms and Blueprint edit 1685.0 ms implementation,
both 0 contract; data/no-change implementation and contract buckets
both zero. Final link still requested (e.g. 1695.5 ms in the data job).
These are actual native tool suboperation counts/times, not a whole
UI latency benchmark or a Windows timing claim. The first development
Build has more small-DLL compiler requests than the original grouped
pack mode; warm development reuse is its explicit purpose.

Actual final execution produced changed C# Bonus and Blueprint First
results without touching other function keys. Four local implementations
had four distinct `Implementation_*.dll` assemblies, external retained
`Pack_*.dll`; switching explicitly to final mode restored the single
grouped root pack DLL. Actual CallerFilePath returned the exact private
body bytes; data or unrelated graph changes retained that location,
changed C# bytes acquired a new one and preserved the old source.
Tampered cache source was refused, corrected separately approved cold
development ran, invalid authored compile failed and previous linked
artifact independently executed, corrected text ran. No automatic
fallback to final pack mode, no source rewrite, no ordinary Save
compiler/project DLL/cache/original access. Evidence:
`/tmp/confectory-native-approved-15175c6be7424659b78caececfaa03fc/development-function-build.json`.

The separate native Builder oracle (fresh disposable legacy-format
project) moved the identical C# bytes to a different declared/physical
source path. Exactly the moved implementation compiled; the three
other implementations retained keys, actual CallerFilePath changed,
old linked output still ran. A selected function's public signature
change rebuilt the owning physical contract pack and all three root
implementation clients, including an unchanged other body because
its physical contract dependency changed; external library reused.
A repeated revised Build had zero contract/implementation compiler
requests. This is explicit dependency invalidation, not unsafe
function-only reuse across a changed public contract.
Evidence:
`/tmp/confectory-native-approved-8ef2cf92d9614962b9f832f67301ce2c/development-oracle.json`.

Final focused native acceptance (Linux, exact code checkpoint above):
**5 PASS / 534.2 s**, 35 owned descendants reaped, 0 remaining.
- `development-function-build` 224.7 s and
  `development-function-invalidation` 26.9 s (evidence above).
- `incremental-pack-build` 129.8 s:
  `/tmp/confectory-native-approved-52b83a3ae260482b906985d5567415da`.
- `project-home` 84.6 s including disabled-profile request rejection:
  `/tmp/confectory-native-approved-c687ade43bd04298b74fbbeeb73e2453`.
- `local-pack-graph` 68.3 s:
  `/tmp/confectory-native-approved-078fc86b393a4f29a7d30b38e5a654c9`.
- Independent original LegacyDemo `final-smoke` passed, including
  actual original default ABI/physical two pack DLLs, old independent
  function compile path, data-only warm final pack and unchanged
  final-link reuse, body/public contract invalidation, Linux target
  and failed-build previous output. Reports:
  `/tmp/confectory-final-smoke-1796501377`. No alternate production
  pack ABI was activated.
- NativeAcceptance/LocalWebProbe/LegacyDemo/AgentVersionFixture
  win-x64 cross-builds: all 0 warnings/errors. Native Windows runtime
  not executed. The earlier full 113-PASS suite is not a new
  cumulative run of this milestone. Both new sections are included
  in the existing C# NativeAcceptance cumulative runner. Remote
  work/current remains pinned at 00ae4630; local checkpoints only.

#### A02 confirmed prefix checkpoint (first acceleration, not compaction)

An explicit local owner console command `checkpoint <project-id>
<expected-confirmed-revision>` publishes a new immutable checkpoint
generation alongside the original private project journal. Exact current
revision, opened authorized Home project, baseline bytes, existing
cooperative writer lease and physical accepted journal bytes are checked.
The current values are still derived from the authoritative baseline
and ordered accepted commits. A new checkpoint does not modify any
accepted frame or original project source. No automatic checkpoint,
compaction, history deletion or GC. Duplicate revision generation is
refused; bounded generation/size limits fail closed, leaving evidence.

The checkpoint is an authenticated validated-prefix receipt, not an
independent authority for project edits. The private per-store random
key is created only by the explicit trusted host operation, with the
existing native private-directory/file ACL/ownership and no-overwrite
publication helpers. It is not a browser credential and is never
returned or logged. The envelope binds exact original prefix bytes,
baseline/schema/store identity, revision, actual loaded validation
module MVIDs, runtime/host identity, ordered accepted commits and a
digest of restored target values/versions, target indexes, historical
commit IDs, Worker indexes and retained Undo/history. The host follows
its existing private cooperative-owner trust model: a malicious
noncooperating program running as the same account with access to both
the key and store is not excluded by file ACLs. This is not a new
cross-user authorization mechanism or cryptographic attestation of
untrusted host code.

Startup independently authenticates the envelope and streams the
exact authoritative journal prefix hash under the owned file checks.
It never relies on file timestamps or generation names as prefix
proof. Missing authority, incomplete chunks, altered envelope,
incompatible code/runtime/schema/store, or prefix mismatch causes
full original replay. It rebuilds the original semantic indexes by
applying commits **in their original sequence**, and retains original
structural/Worker validation, including the existing stateful Blueprint
preparation steps (creation, relocation and contract migration). Only
a single already-accepted direct writable primitive scalar on a
captured native object can use the accelerated receipt; ordinary
per-target shape/type/version checks and native Blueprint preparation
still run. For this strictly captured direct native scalar (simple
identifier; no typed path/reference/public source observer tracking),
the native Blueprint preparation/observer runs; the remaining
audited declaration, schema, contract, graph, view and projection
observers are no-ops and omitted only in this authenticated prefix
path. All core state/version/history/idempotence updates remain.
Authored source,
reference/nominal/grouped/structural/dynamic/Worker changes and all
post-checkpoint tail frames use full original validation. The restored
state/index/provenance/history digest is compared before tail replay.
If an authenticated receipt fails after partially applying indexes,
the entire opening context is discarded and a freshly admitted
context replays the original journal. Corrupt complete original
frames remain fatal; the only truncation is the prior existing
incomplete-tail recovery policy, not deletion of accepted history.

This is a bounded first acceleration of startup replay (bulk prefix
hash/decoding and exact validated scalar receipts), **still O(prefix)**
for commit identity/history and dynamic index rebuilding. It is not
a zero-replay full semantic snapshot. Ordinary Save uses the unchanged
full proposal/validation/append/flush/readback/observer path and never
consults checkpoint evidence. Explicit Build still copies and verifies
the actual current authoritative journal; checkpoint data never
replaces Build inputs. The independent collaboration, resources and
projection ledgers keep their established replay paths. Native Windows
NTFS code paths reuse existing ownership helpers, cross-build and
native execution evidence remain distinct.

NativeAcceptance `confirmed-checkpoint` exercises a real Home project
with thousands of accepted scalar changes through the ordinary
authorized proposal/submit API, dynamic Blueprint/object creation,
group Undo, duplicate replay, tail, peer conflict, Build/Run, and
invalid/incomplete/authenticated-inconsistent receipt recovery.
Worker scalar/group and source/projection/coupled graph restart
scenarios exercise checkpoints at their actual provenance boundary.

Measured on Linux (actual C# NativeAcceptance local Chromium project,
code `06c1abde`; three paired alternating fresh opens, identical accepted
journal, normal full replay versus checkpoint restore including host
key/chunk/prefix verification). The direct-scalar changes are durable
ordinary Save requests, not synthesized journal frames:

| Accepted prefix | Full open segment (ms, 3 trials) | Checkpoint open segment (ms, 3 trials) | Median change |
| --- | --- | --- | --- |
| 3,005 commits (3,000 scalar Saves) | 168.40 / 187.59 / 173.64 | 140.53 / 155.66 / 133.82 | 173.64 → 140.53 ms (−19.1%) |
| 10,005 commits (10,000 scalar Saves) | 345.97 / 374.63 / 366.33 | 271.67 / 269.47 / 271.69 | 366.33 → 271.67 ms (−25.8%) |

Core-only medians were 169.14 → 132.53 ms and 362.00 → 247.95 ms.
These measure the journal opening/replay segment, not entire project or
browser startup. An earlier receipt path retaining all no-op observers
had mixed timing results; no performance claim is made for that path.
Small or predominantly structural journals may not benefit. The final
fast observer subset remains deliberately narrow; changing observers
requires reassessing its no-op proof, and changed loaded module identity
invalidates existing receipts. The original journal and historical
records remain the authority and occupy the same disk space. Prefix
capture is capped at 32 MiB through the existing explicit snapshot
observation bound, envelope at 64 MiB, and generations at 128. No power
loss guarantee, automatic compaction, or general noncooperative
same-account writer guarantee is claimed.

Both 3,000- and 10,000-Save acceptance sections passed (102.3 s and
99.6 s; zero remaining managed descendants). Their corruption checks
include altered MAC, missing part/authority, internally inconsistent
authenticated state, and complete original prefix/tail corruption;
only the existing incomplete original tail policy permits truncation.
The standalone revision-journal grouped atomic append/idempotence/limit
smoke and focused ProjectHome and InstantTable scenarios also passed.
The final optimized revision also passed Worker scalar/group replay
(106.6 s) and Worker source/algorithm-projection/graph replay (112.5 s).
In total six focused C# browser runs (two checkpoint sizes, ProjectHome,
InstantTable, and both Worker sections) completed with zero remaining
managed descendants, plus the standalone grouped journal smoke.
win-x64 Release cross-builds of LocalWebProbe, NativeAcceptance,
LegacyDemo, ConsoleDemo and AgentVersionFixture passed without warnings
or errors. No native Windows execution or new full cumulative regression
is claimed for this checkpoint milestone.

### Integrated local authoring journey and remaining parity gate (2026-12-05)

Re-audited the preceding A–D inventory against the original
[editor specification mapping](../docs/EDITOR_SPEC_IMPLEMENTATION_MAP.md),
[v821 document/cell interaction contract](../docs/V821_UI_BASELINE.md),
[v821 removal boundary](../docs/V821_CELL_REMOVAL_CONTRACT.md) and
the actual current native acceptance scenarios. This is an integration
gate, not a second editor or a replacement grammar. The exact v821
archive is not in this checkout; no pixel comparison is claimed.

**Defect corrected:** the existing View creation command chose only
an object from the original admitted declarations as its immutable
anchor. Actual new-project authoring succeeded through category,
concept, schema, object, native function and Blueprint creation, but
the Finder could not offer View creation even after confirming the
first object. Retain the existing anchor where one was admitted; for
the empty original object set, reuse the already-proven stable local
entry implementation from native function admission. The existing
View command checks active eligible object, namespace reservation,
exact typed metadata and confirmation; the anchor never follows
later object creation/retirement. Its marker remains replayable by
the same journal and private build reconstruction. No new authority,
source writes or compiler path on Save.

Actual focused Linux Chromium/.NET test
`local-authoring-journey`, evidence
`/tmp/confectory-native-approved-25701b9c8d4440fc9aa3ab0daf63610b`,
66.6s, 1 PASS, no remaining managed children. One empty native
project from the real launcher, AI unconfigured:
- create a category and concept and confirm native containment;
- explicitly import a small managed text asset, create a new schema
  and an object with Count and the actual stable managed asset ID;
- create a typed C# function and typed Blueprint function and edit
  the two implementations separately;
- create and rename a native View and confirm an object change through
  its shared draft, then compose the functions in the existing Main;
- ordinary edits originate in the actual local Home browser; the
  Linux trace checks zero source-tree IO, compiler execution, or
  project DLL access in that segment;
- a local Count draft of 99 is not included in independently approved
  Build/Run; confirmed Count 10 produces `journey=32`, and the draft
  remains intact. The explicitly approved runtime export contains
  the selected exact asset bytes and its independently executed
  Confectory.App prints the confirmed output and asset text;
- reopen the old managed journal and recover the data/functions/View;
  export a separate native source package at exact confirmed data
  and resource revisions (host CLI, without compilation); restore it
  to a fresh separate local project, verify declaration identities,
  asset preview, function source, View binding/title and actual
  approved Run, then make an independent further edit. Original
  source, package bytes and existing journal history are unchanged.
  Restored project starts a new history, as specified for the source
  package. This is not a migration of the old private history.

Asset linkage in this fixture uses a stable ID string in native data
and explicit trusted runtime code reading the matching exported asset;
it is **not** a generalized native typed asset reference contract.
The separate RigPictureRuntime and RuntimePackage scenarios exercise
the actual RenderAuthoring/WebUI pack contracts. The browser runtime
export and host-only source-package export/restore remain distinct;
restored catalogs do not automatically offer a new browser runtime
export destination. Explicit operator-selected CLI export remains
available. These are current limits, not silently simulated controls.

#### Revised remaining major groups

| Priority / legacy requirement | Current integrated evidence | Remaining completion gate |
| --- | --- | --- |
| 1. Core semantic structural transaction and lifetime (A02, A04–A08, A10–A12; v821 deletion, retained child C#) | Proven scoped grouped scalar, field/object/cell and compound move/copy/Undo; current journal prefix checkpoint and dependency-aware guards | Unify currently bounded structural edits into one general affected-target plan with arbitrary mixed operation Undo and exact reference/ABI dependency validation. Unknown authored references must stay blocked; inherited/default compound leaf patches and array stable identity remain distinct. No whole-field overwrite of disjoint edits. |
| 2. Native function/Blueprint authoring and View contract completeness (A08–A11, B04–B05/B10) | Real separate typed C# and graph authoring and entry calls; imported conditional/async/native I/O/property scopes; fixed native reusable compiled ElementView bundle and same draft | Full legacy graph/slot/copy/private receiver cases and mixed-scope execution proof; broader explicit native contract migration and source dependencies. Generic approved pack-renderer lifecycle for arbitrary host-approved projects beyond the fixed ElementView bundle, without per-window compilation. |
| 3. Usable local editor and packages (B01–B10, A13–A15) | New blank-to-build/export/reopen journey plus native Finder/Concept map, independent local windows, InstantTable, resource layouts and previews, project menu, Runtime/Stage and actual frame/audio/rig/picture scenarios | Restore complete production shell and v821 visual fidelity from exact approved reference, native IME/accessibility/input across Windows/Linux; native project chooser and operator-controlled source package UI and restored export destination, general resource reference/runtime lifecycle, remaining actual legacy platform/device and physics/asset examples. |
| 4. Build/cache and persistence (A01/A02/A09/A15/C03) | Native approved target/dependency DAG, pack and development-function cache, exact confirmed source reconstruction and bounded checkpoint | General contract-aware closure and artifact layout for unsupported pack structures, checkpoint memory/large-history/full compaction design with historical receipts retained, verified Windows fault boundaries. No history deleting policy inferred. |
| 5. Local collaboration and roles (C01–C05) | Target-only proposals, local dirty broad/narrow phase, durable commit/delta, private drafts and local participant, Worker review, YogiBox and incident flows | Multi-object/project permission granularity and physical independent local LAN client tests, multi-party negotiation/reconnect replay under stress, broader native Helper lifecycle; no server draft comparison or panel registration. |
| 6. Internet, external AI, mod and distribution (D01–D04) | Deterministic local providers and exact approved local pack operations only | Real service/device/account/host approvals and explicit security contracts, user-settled mod semantics. Do not activate public service, live AI, distribution/deployment or arbitrary code loading as a parity shortcut. |

The older major-feature inventory's next FrameControl/RenderInput
step was implemented in subsequent sections; the above ordering
supersedes that historical next-step statement. The named focused
native Windows groups in [NativeAcceptance/COVERAGE.md](NativeAcceptance/COVERAGE.md)
partition all 100 current sections exactly and retain the same C#
runner and disposable evidence boundaries. Run the workflow group
first, then targeted groups rather than requiring an hour-long
uninterrupted user session. Full cumulative mode remains available.

**Uninterrupted cumulative regression on product/test code
`524e5938` (docs/wrapper-only checkpoint `0e40e6b4`):**
100 sections, 120 PASS messages, 0 failures, 0 optional skips,
4,388.4s (73m08s), 297 managed descendants reaped, 0 remaining.
Existing locally prepared exact-approved ElementView bundle included
(actual fingerprint and all 190 resource files independently verified).
Evidence:
`/tmp/confectory-native-approved-812dddeccb414d919dc50fa56a11a79b/status.json`,
`acceptance.log`, `integrated-performance.json`, and
`checkpoint-performance.json` in the same directory.
The full test includes the new blank project journey and checkpoint,
native function/pack reuse, real graphics/frame/audio and resource
runtime, all tested collaboration and Worker scenarios.

| Linux median from same run | 15 local objects | 405 local objects |
| --- | ---: | ---: |
| Admission | 956.75 ms | 1,610.60 ms |
| First editable after connection | 17.8 ms | 23.9 ms |
| Six parallel panels editable | 39.6 ms | 41.1 ms |
| Warm reopen | 3.7 ms | 4.65 ms |
| Durable Save ack | 6.8 ms | 9.5 ms |
| Save ack p95 | 905.7 ms | 963.1 ms |
| Peer visibility | 176.5 ms | 172.2 ms |
| Confirmed journal frame | 226 B | 226 B |
| Warm reopen response | 0 B | 0 B |

Separate Linux syscall audit: 0 original-source opens,
0 compiler execs, and 0 project DLL opens at both sizes.
The notably higher p95 is recorded, not represented by the median
alone. The cumulative 3,005-commit checkpoint median was
163.94 → 135.52 ms; this is the journal segment, not whole editor
startup. The full runner was uninterrupted; no assertion skipped
or test silently substituted. This is Linux evidence only.

During the long regression, four previous exited synthetic test
runs' generated `work/buildtmp` directories were archived with
gzip, archive-list verification, byte comparison and SHA256 in
`/workspace/confectory-headless-integration-evidence/native-acceptance-buildtmp-*.tar.gz`
and corresponding digest files. Only those old disposable generated
build trees were removed after comparison to maintain free /tmp space;
their original acceptance logs, trace and fixture evidence remain in
place. Stale diagnostic Unix sockets were not included in the archives.
No original project, repository or current test files were removed.
The actual new focused entry point `--group=workflow` ran independently
on Linux: 5 sections, 10 PASS, 219.2s (3m39s), 18 managed descendants
reaped, zero remaining, no optional skip.
`/tmp/confectory-native-approved-f314e2f17dfe4b449c7977dcf5da6727/status.json`.

Win-x64 managed cross-builds: LocalWebProbe, NativeAcceptance,
LegacyDemo, ConsoleDemo and TestFixtures/AgentVersionFixture succeeded
with 0 warnings and errors using `-r win-x64 -p:UseAppHost=false
-p:PlatformTarget=AnyCPU --self-contained false`. Evidence
`/tmp/confectory-journey-winx64-portable.log`. The unmodified Linux
SDK lacks the Windows apphost pack 10.0.12 (NU1100), and directly
targeting x64 against the Linux SDK's platform-specific ReadyToRun
Roslyn assemblies produced CS8012, so these are **managed**
cross-builds, not packaged Windows executable validation. PowerShell
and a native Windows runtime were unavailable here. The checked-in
wrapper and direct `.NET --group=workflow` command are prepared;
neither native Windows execution nor real user projects are claimed.
Remote work/current remains pinned at `00ae4630`, local commits only.

### A07/C02 mixed native structural group: closed declaration subtree

The first new heterogeneous structural group reuses the existing
native category/concept declaration identity and native contain/use
relation targets, confirmed journal, grouped consent and inverse
receipt model. This adds no separate graph, group journal or raw file
replacement. In the existing literal-return-only, closed local data
admission, the owner can preview and explicitly retire a category and
its whole proven contained subtree, including all internal relation
edges, as one atomic journal frame. The exact inverse is one frame
restoring the same semantic identities, latest confirmed descriptions
and native relationships. Retired group membership is indexed during
normal replay and checkpoint replay; it cannot be independently
restored or altered. The inverse is bound to the original accepted
revision and author and does not rely on a client-supplied old value.
Repeated delete/restore creates fresh exact version sets.

The affected subset is proven from the existing per-node containment
and lifetime data plus a per-node incident-edge index, not a full
project walk. All members must pass the original closed retirement
proof. Only local eligible metadata-only Category and Concept
declared members and their internal known contain/use relations are
accepted. Any outgoing or incoming edge outside the selected subtree,
classification/Variation dependency, inherited/opaque/authored
reference or noneligible declaration is refused. The original
classification and inheritance concepts are not conflated with
native containment. Members capped at 32; targets and versioned
consent basis together capped at 64. No arbitrary structural
transaction or cross-author Undo is implied.

The same existing grouped proposal/submit API is used. Before
approval it carries only target IDs, versions, basis and inverse
revision. The browser's local dirty-object broad phase also indexes
unconfirmed semantic relation/folder/parent destinations; even a
closed-panel draft of an incoming edge from outside the subtree
can rebut. The owner cannot implicitly consume its own overlapping
draft. Confirmed publication occurs only after durable validation;
all values are emitted as the same confirmed revision.

Actual Home now explicitly supports this **already-existing closed
data-only proof** via a host-selected `closedDataOnly` catalog flag.
Default authored-integrated Home admission remains unchanged,
and no previously admitted store can switch trust mode. Incompatible
source/pack/runtime mutation settings are refused in this profile.
A dedicated exact closed-data snapshot inspection (not a fallback
from authored inspection) enables the existing separately approved
native Build/Run. Ordinary Save remains independent of original
file access or compilation. The authoring project with arbitrary
authored body references still cannot use this retirement proof.

NativeAcceptance `semantic-group` now lives in the existing **data**
focused group (101 total sections, no repeated test runner).
It tests actual browser preview/group delete/Undo, original source
and mixed existing/new declaration identities, two independent writers
and read-only observer, local/closed incoming draft conflicts,
external dependencies, malformed/stale preflight and partial approved
submit refusal, idempotent exact duplicate, unchanged unrelated data,
one exact six-target journal frame, source-offline native Build,
restart and repeated inverse, explicit Home profile admission and
checkpoint/restart/approved Run. General heterogeneous plans involving
object/schema/function/View/Blueprint declarations and active
contract changes, source-aware migration and referenced subtree
retirement remain open; do not simulate those by calling independent
saves consecutively.

Verification for implementation checkpoint `369f4758`: the final
native C# focused regression loop completed **10 PASS, 0 failures**
in 481.1s, 77 owned descendants reaped, zero remaining. Actual
`semantic-group` passed in 83.7s including the normal Home route,
exact explicit profile and checkpoint and Build/Run (evidence
`/tmp/confectory-native-approved-e7ac7be49c9b4f029a1fc550f19084c6/status.json`).
The original semantic-lifecycle, semantic-relationships,
reference-lifetime, InstantTable, local-workspace,
group-negotiation-archive, confirmed-checkpoint, local-authoring-journey
and ProjectHome focused sections all passed independently.
Exact evidence index: `/tmp/confectory-semantic-group-regression.log`.
The checkpoint test returned 3,005-frame journal-open median
158.95 → 151.19ms in this run; no new universal speed claim.
All five win-x64 managed Release builds succeeded with zero warnings
and errors (same AnyCPU/UseAppHost=false flags as preceding native
handoff; `/tmp/confectory-semantic-group-winx64.log`). Native Windows
execution is not asserted. The prior uninterrupted 120-PASS full
suite was before this addition; no new cumulative pass claimed.
Remote `work/current` remains pinned at `00ae4630`; local checkpoint
only. No actual user files were touched.

### A07/A08 native schema-consumer and function-provider group lifetime

Extend the preceding closed declaration group, not a new persistence
or graph model. Within the existing explicit literal-only local
`--integrated-data-only` proof, admit two additional native ownership
shapes:

- Captured project-owned primitive schema + every proven direct
  imported consuming object. The existing imported schema admission
  establishes complete primitive fields and direct consumers;
  a closed group cannot include the command anchor, manifest roots,
  inherited/dependent consumers, incoming schema/type/data references,
  live View bindings or a separately retired member.
- Captured local function contract + its exact direct implementation
  provider, matching typed signature, direct literal C# bodies and
  no outside references/imports, manifest roots or unknown authored
  source. Native use/provide/for and contract edges are read from
  the actual grammar, not inferred from naming conventions. Unused
  literal function registration and source restoration are verified;
  invocation of that unused function is not asserted.

Closed source inventory and exact incoming blockers are computed
at admission. For known candidates the group preview diagnoses
native declared dependency IDs (including typed and datum references,
function imports, manifest roots), a confirmed View or an independently
retired consumer. Other opaque/unknown source cases still fail the
original data-only admission or exact capability proof. The diagnosis
does not infer C# references by text search or permit external
contract migration. Consent is permission scoped and preview is
read-only; a blocked candidate cannot confirm.

Use the same per-declaration stable presence targets, group proposal
and durable revision/inverse index from the preceding semantic
subtree slice. Native schema/consumer and function/provider membership
is a bounded captured set rather than a new editable edge model.
Data and schema field evolution stay dormant on their existing journal
targets while the whole declaration bundle is retired; they are
not rewritten or copied into a second value archive. All ordinary
field/schema and single-object lifecycle operations affecting a retired
group are blocked; the existing consumer index remains intact for
exact restoration. A group's membership versions advance; unchanged
dormant data versions remain unchanged. Methods, body bytes and
schema/object relationships are restored by the exact native original
declarations plus existing confirmed value/field changes. The private
explicit reconstruction omits retired declaration registrations and
their declaration files, keeping detached body bytes unregistered.
Original source unchanged. Repeated groups and accepted inverse are
author/revision-bound and restored by original journal replay or
checkpoint, not by a new persisted authority.

Dynamic View bindings are checked against the existing bounded View
registry, and native group retire/restore changes object eligibility
in that registry. Group preflight and subsequent native mutation
validators independently recheck active bindings and references.
Local dirty-object broad phase indexes both anchor-owned schema form
drafts and incoming View target drafts, even in closed panels, so
no proposed values/draft sets travel before approval. A read-only
scoped peer receives only a refresh of an already known relevant
member. During absence, old schema selection is not offered and
direct scalar/field/group-subset requests are refused. An approved
peer's draft remains local, never auto-saved; unrelated committed
data and its versions survive group deletion and restoration.

Actual C# NativeAcceptance `native-declaration-groups` extends the
existing focused **data** group (102 sections across all groups).
It covers captured schema/objects and function/provider, exact
declared blockers, dynamic View and independent-object lifecycle
interoperability, closed member/anchor/View drafts, stale or partial
group refusal, single durable revision, source-offline native Build,
restart and exact repeated inverse. It also checks the normal Home
closed-data profile and explicit checkpoint/cold restore of both
groups with independent later Save preserved.

Remaining boundary: arbitrary mixed declaration operations, newly
created schema groups, active referenced nonprimitive/nominal
contracts, authored-source dependency migration, multiple provider
selection and general object/function/Blueprint groups still need
positive proof. This is not arbitrary removal of a referenced
contract or source file, and no native Windows execution claim.

Verification checkpoint `9dea7062`: native C# focused regression
finished **11 PASS / 0 failures**, 522.3s, 84 owned descendants
reaped, zero remaining. The new native-declaration-groups section
passed in 78.0s, evidence
`/tmp/confectory-native-approved-96c5398c496a43a6bac8a55da6f752d7/status.json`.
Semantic-group, reference-lifetime, imported-lifecycle,
closed-lifecycle, view-lifecycle, InstantTable, local-workspace,
confirmed-checkpoint, local-authoring-journey and general ProjectHome
also passed. Actual ordinary group Save trace asserts zero original
source, compiler and project DLL access. Evidence index:
`/tmp/confectory-native-bundle-regression.log`.
All five managed win-x64 Release cross-builds succeeded with zero
warnings/errors using the previously documented AnyCPU and
UseAppHost=false flags; log `/tmp/confectory-native-bundle-winx64.log`.
Native Windows and a new complete cumulative suite remain untested.
Remote `work/current` is still pinned to `00ae4630`; no push, no user
project or main change.

### Closed native contract migration — positive source inventory extension

The already linked, unbound-origin C# contract permutation is now
admissible in a broader existing-format project: exact captured registered
local implementation targets with a uniquely captured body path may have
pure by-value int parameter arithmetic or an identity return of an
exact-type primitive parameter. A confirmed edit to such a captured
body remains eligible only under the same positive proof. It is not
general source analysis: the registered native signature and admitted
bytes supply the parameter identities; new non-int identity returns
require exact bool/string/int parameter and result type. Other authored
source still closes the capability for the whole store and replay.
No new source read, parser-wide semantic validation or compilation is
added to ordinary Save; the captured inventory is inspected at session
construction.

This extends the actual used-function migration to mixed bool/int
identity-return functions and projects already containing safe authored
parameter bodies. The transaction still uses the existing contract and
every tracked active/archived native call marker, exact parameter name,
mode, type and result equality, and native graph lowering validation;
no call body translation, guessed references, numeric conversion or
value rewrite. Only target IDs/versions are sent during negotiation.
The editor now explains when a connected migration is unavailable
(opaque captured/confirmed source, captured references outside the
tracked call sites, no eligible call sites, too few parameters), and
rejects incompatible submitted contracts with the preserved-identity
rule. Active schema inheritance validation gives distinct reasons for
non-admitted or dependent declarations, invalid/cyclic/incompatible
parent, populated inherited values, unproven consumer field set or
changed field identity/type rather than a generic error. This does not
relax schema migration rules.

The general migration boundary is still **partial**. Existing imported
function declarations and their original native call sites, multiple
providers and module/interface/reference users require a complete
semantic declaration/ABI dependency inventory and atomic reconstruction
of each compatible contract edge before enabling signature mutation.
Parameter rename, arity/type changes, field rename/type conversion and
arbitrary C# updates remain refused rather than inferring compatibility.
Active schema changes continue to use exact native field identities and
the existing bounded optional-field proof. The largest remaining
independent local restoration gates are the general pack-provided View
renderer lifecycle beyond the fixed precompiled bundle, complete
native Blueprint scopes/ports and native project package/asset editor
shell fidelity. Actual Windows fault/runtime tests and physical LAN
participation remain independent acceptance gates; external AI and
public deployment/mod security remain deferred by authorization and
design.

Focused Linux evidence:
- `connected-contract-migration`: 2 PASS, 103.2s, 9 descendants reaped,
  zero remaining; `/tmp/confectory-native-approved-18b92ef0e4de427f9e12008b5d62cf24/status.json`.
- `active-schema-inheritance`: 1 PASS, 68.1s, 7 descendants reaped,
  zero remaining; `/tmp/confectory-native-approved-3a13df617ab442d188ed38ff59e8e3a4/status.json`.
Existing ordinary Save syscall checks remain enabled in both scenarios.
All five managed Release win-x64 cross-builds (LocalWebProbe,
NativeAcceptance, LegacyDemo, ConsoleDemo, AgentVersionFixture) passed
with zero warnings/errors; `/tmp/confectory-migration-winx64.log`.
Native Windows and fresh full-suite verification are still outstanding.
Remote `work/current` was independently verified identical to
`00ae463030e3fe02cae2eb531e6a45b9614452f0`; local-only changes.

Follow-up: reject opaque source at the existing cheap captured-byte
classification before invoking any added signature-admission work.
The permission blocker now accurately describes an unproved dependency
closure when a captured qualified ID occurs outside tracked call sites;
the conservative ID occurrence guard is not a C# reference analysis.
On the final code, connected migration reran successfully (2 PASS,
75.7s, `/tmp/confectory-native-approved-14c1ff6431f547a0b1aed7491dc1b8d3/status.json`).
The other focused regressions passed:
- `schema-inheritance`: 1 PASS, 59.5s, 5 reaped, zero remaining,
  `/tmp/confectory-native-approved-186da31f36a8481bbc5d91fda1c57ac2/status.json`.
- `view-lifecycle`: 1 PASS, 69.8s, 6 reaped, zero remaining,
  `/tmp/confectory-native-approved-695339561fbb486db539a08dd2bfadfb/status.json`.
The final changed LocalWebProbe win-x64 cross-build again succeeded
with zero warnings/errors (`/tmp/confectory-migration-final-winx64.log`).

### Two approved compiled renderer packs: ElementView and BaseUI forms

Extends (does not replace) the compiled ElementView lifecycle from
`a093bdb5` and its non-blocking preload. The same explicitly approved
client bundle now includes the repository's original native
`Confectory.BaseUI::Grid` and `Stack` functions. Both are pure bounded
logical geometry contracts. The native Builder plan proves those precise
providers and refuses unexpected BaseUI/RuntimeBase implementation reach.
No project source or renderer code from the browser is admitted.
The new v2 approval fingerprint includes the original pack bytes,
client adapter and dependencies; old v1 approval is not valid for it.

The existing inert View declaration metadata can now select the bounded
host adapters `base-ui-grid` and `base-ui-stack`, including an inherited
direct dependency View template. These are explicit adapter identifiers,
not a generic new pack ABI or permission to execute a function by name.
The layout call receives width and visible canonical field count only.
Native logical rectangles determine actual column widths and lane
positions; the browser's ordinary controls supply text measurement and
adaptive heights. Grid chooses one or two columns as width permits;
Stack uses vertical order. The controls are the genuine canonical
property fields (or their existing same-draft aliases), with exactly the
existing typed validation, dirty tracking, proposal/rebuttal and Save.
Each window has independent local layout state/observer. A layout
change or close restores prior styles and preserves shared inputs.
Binding, resize and window layout do not create a server subject;
unavailable/unapproved/over-bound layouts retain Universal controls.

Actual explicit BrowserWasm preparation produced a v2 matching bundle:
192 resources, 29,092,491 bytes, digest
`1e80d5bb94084f43792f4d3ebaddc1fa151b3d173f013d987ecf91d13f7139a2`.
The first two-pack C# NativeAcceptance run (same optional
`compiled-element-view` section) passed both scenarios in 84.6s
with ten owned descendants reaped and zero remaining. It includes
actual native ElementView handles and BaseUI rectangle-to-DOM
placement, readonly and peer rights, inherited View template, View
metadata switching, close/reopen sharing int/string/bool drafts with
card/stack forms, same-layout geometry reuse on ordinary edit, exact
journal frames, restart and explicit Build/Run. The Linux warm trace
still asserts zero original source, compiler and project DLL access;
source bytes are independently compared. Existing card preparation
test observed 1.710s throttled preparation, 87.5ms ready first View and
42.7ms warm second View (one run, not a timing guarantee).
Evidence: `/tmp/confectory-native-approved-ef499ad1892242e883fd0670e11cfb1e/status.json`
and `elementview-performance.json` in that directory.

Not a general arbitrary compiled custom View: native composed
module-owned control trees, declarative field selection/typed control
slots, host permission and lifecycle interface for previously unknown
pack renderers, IME/accessibility/actual native text metrics and
pack-specific event adapters require explicit existing or extended
contracts. No arbitrary source execution or invented renderer ABI is
enabled. Next candidate is a known existing native View contract
from a distinct pack (e.g. native InstantTable borrowed schema
projection after exact adapter proof), not automatic execution of
any `editorWindow` string. Native Windows runtime remains unverified.

Final extended two-pack browser run also explicitly verifies primary
canonical control identity across native/Universal switching and
host approval withdrawal after restart, with all existing fields
retained in restored forms. Result: 2 PASS / 88.8s, 11 descendants
reaped, zero remaining; evidence
`/tmp/confectory-native-approved-eac556678e614ff1b7c3d174b833e730/status.json`.
The original ElementView timings from that run were 1.879s
throttled preparation, 79.2ms first already-prepared View, 33.1ms
warm second View; 27,050,368 transferred bytes. These timings are
specific to the existing ElementView test, not a BaseUI benchmark
or Windows claim.

Additional focused Linux regressions without the optional renderer
bundle: `project-views` 1 PASS / 47.5s, 7 reaped, zero remaining
(`/tmp/confectory-native-approved-ed1dc69137d0469c82571a270ebfa043/status.json`);
`view-lifecycle` 1 PASS / 63.3s, 4 reaped, zero remaining
(`/tmp/confectory-native-approved-badb5867678447c8a04e585a9d522e1e/status.json`).
All five managed Release win-x64 builds (LocalWebProbe,
NativeAcceptance, LegacyDemo, ConsoleDemo, AgentVersionFixture)
succeeded with zero warnings/errors, without the wasm-tools workload
on the ordinary host toolchain; `/tmp/confectory-pack-form-winx64.log`.
The prepared v2 bundle remains in the isolated workspace at
`/workspace/confectory-form-view-bundle-1796513547` with the digest
above; it has not been deployed or published. Remote `work/current`
was independently compared and is identical to `00ae4630`.

### InstantTable — actual native versioned schema projection

The existing browser InstantTable from `ac0a729a` / `2370810b`
keeps its canonical documents, explicit multi-selection, field keys,
personal widths/order, search/sort/fill, dependency-coupled group Save
and history-derived Undo. The explicitly prepared v3 native bundle now
also links the original `Confectory.InstantTable` Create, Definition,
Poll, SnapshotVersioned and Close provider bodies. The exact plan
refuses the old source-writing EditCellsVersioned/SetCell/Fill/Confirm
and all unrelated providers. The local read-only adapter binds the
native Inspect/DescribeSchema roles to exact already authorized
canonical browser projection envelopes, not declaration source.

Actual named paths come from the confirmed typed catalog (including
root/compound member paths), exact value text from the existing
canonical transport; native SnapshotVersioned builds the cell receipt
and verifies its borrowed local row observations. Values never pass
through JS Number for Int64 or structured raw text. The native
`textHash` / `viewHash` refer only to the browser projection and
its local observation revision, never to physical source or journal
authority. Unknown origins are not made up, schema origin metadata
is visibility filtered. Same native path with distinct canonical
contracts falls back rather than aliasing; unavailable fields are
not fabricated. Pending grouped projection and permission changes
invalidate the native cell display basis. The previous value display
and canonical validation remain usable if the renderer is unavailable.

The actual confirmed cell label and explicit confirmed-value search
reuse native snapshot `cellInfo.valueJson`, while the existing ID
search and exact sorting retain their consumer policy. Native
Definition's request field is opaque (no invented native query
interpreter). The native adapter does not receive unsaved values:
only confirmed selected values and a local dirty flag. Changed
selected row payloads are upserted locally, native Poll checks
the subscriptions, and new SnapshotVersioned runs only on changed
observations/definition. Filtering uses the cached textual projection.
No per-cell compilation, network, source parse/write, other objects
or new shared draft owner. Close, restore, authorization withdrawal
and grouped journal Save/Undo are independent of the native table.
The word "local" here means the browser runtime; no draft is sent to
the server. Actual per-row/native snapshot scaling beyond bounded
64-row/16-column contract is not a new performance claim.

Explicit v3 BrowserWasm preparation: 195 resources, 29,159,466 bytes;
digest `981179b44db329984d1d1d44f80f4dbcaf83731a883714914b0fb677ae16e58b`.
The first actual approved InstantTable workflow passed 2 PASS /
82.5s with seven descendants reaped and zero remaining. It includes
exact wide numeric tokens (including Int64.MaxValue), reference and
compound path values (root and member), cached value filtering,
source-offline restart and native approval withdrawal, read-only
role, complete existing atomic root/member-group Save/Undo regression,
native Build/Run and ordinary source/compiler/project DLL trace
absence. Evidence:
`/tmp/confectory-native-approved-de7af214eaec4ffab7bb9a97b58ca548/status.json`.

Remaining boundary: old source-workspace edit functions are not
equivalent to canonical semantic transactions; they must stay
unlinked unless a future exact semantic editing-port contract is
established. No native arbitrary filters/computed columns, positional
array member identity, arbitrary renderer execution or native Windows
runtime claim.

Final v3 focused verification: actual table scenario also covers
heterogeneous row missing fields, exact atomic string arrays and
Unicode confirmed-value filtering. 2 PASS / 43.3s, 9 reaped, zero
remaining, `/tmp/confectory-native-approved-a8f75558a83e4ec4bf70d6a976b5d4cf/status.json`.
The existing actual ElementView/BaseUI scenario with the v3 bundle
passed 2 PASS / 55.3s, 12 reaped, zero remaining
(`/tmp/confectory-native-approved-276aef35d5a34eb98abd70721e49b5c5/status.json`).
Without the bundle ordinary InstantTable passed 1 PASS / 36.4s,
8 reaped, zero remaining
(`/tmp/confectory-native-approved-1eafad0dd79e43d09f3ef38edc97381d/status.json`).
The earlier extended scenario failed only to click an already disabled
empty Finder-selection reset on reconnect; it now invokes that reset
only when required. No product write was changed to fix the fixture.

### Release verification boundary

The owner has now reported the targeted native Windows
`semantic-relationships` rerun on the pinned public **00ae4630**
milestone: 1 PASS / 57.2s using actual Edge, including native semantic
use/contain add/remove/restore, legal use cycles, refused
containment/inheritance cycles, target-only peer drafts, independent
commit, restart and Build. This releases the publish hold. It is not
Windows verification of the subsequently restored features.

The earlier uninterrupted 120-PASS full Linux result applies to
product/test revision `524e5938` only. Native declaration bundles,
closed contract permutation extension, BaseUI form layout integration
and InstantTable v3 are subsequent focused-tested increments, with
their individual evidence above. No new cumulative run is implied by
adding their PASS counts. The prior full run required 73m08s; focused
integration and platform cross-build are separately reported below.

**Final release-focused verification on code/test 2323f2a2:**

| Focused native scenario | PASS | Linux seconds | Evidence status directory |
| --- | ---: | ---: | --- |
| workspace (11 sections including all three approved renderer packs) | 13 | 365.8 | `/tmp/confectory-native-approved-57352e5cf3be4077b86aa0c2125d6dda` |
| workflow (5 sections, no optional renderer dependency) | 10 | 197.8 | `/tmp/confectory-native-approved-94c01c830b0345acaadfcbacce1dce52` |
| native-declaration-groups | 1 | 49.0 | `/tmp/confectory-native-approved-cb58be4ea2944f08919bb05366c67471` |
| connected-contract-migration | 2 | 77.5 | `/tmp/confectory-native-approved-2af4ecd152b84606aa5a24e9b8005382` |
| active-schema-inheritance | 1 | 37.8 | `/tmp/confectory-native-approved-0a17bf30fb934d52a2f68714f490e588` |
| semantic-group | 1 | 52.8 | `/tmp/confectory-native-approved-01d5ec2657cc4da2a3aefcc85fe41a0f` |

These are final separate focused runs of 20 sections with 28 PASS
messages, no failures or optional skips. All completed with zero
remaining owned descendants. They are not a second full cumulative
suite: the previous 100-section / 120-PASS run at 524e5938 required
73m08s, and the release reruns concentrated on the subsequent new
features and end-to-end user entry. Ordinary Save continues to have
zero original source/compile/project DLL opens in the traced scoped
table and workspace tests. All five managed Release win-x64 builds
(LocalWebProbe, NativeAcceptance, LegacyDemo, ConsoleDemo, AgentVersionFixture)
passed with 0 warnings/errors; log `/tmp/confectory-native-table-winx64.log`.
Native Windows execution on the new release is still outstanding.

For the next native Windows handoff, from the repository:
`dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --group=workflow`.
The PowerShell wrapper `.\headless-core\NativeAcceptance\Run-Windows.ps1 -Group workflow`
is equivalent. No additional installation required. The latest Linux
group required 3m18s; allow approximately 5–10 minutes on Windows
(estimate, not a measured Windows result). The five sections are
new-project, local-authoring-journey, project-home, editor-example and
local-launch. Subsequent workspace/data/functions groups can be run
independently, not another one-hour run. The v3 executable bundle
is not required for workflow and has not been published; native
compiled View tests need the separately prepared exact approval.
