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
| A12 definition source/text, local history — V2 text recovery, V536 mixed Save | Partial: actual C# body and node text edits, invalid text accepted, explicit build failure retains prior artifact; checksum/replay and passive history. | Keep proprietary declaration files read-only in the editor. Complete equivalent validated semantic owner/header/body/field atomic commit, rename/rebind, durable Undo/redo, unsaved/session recovery. Own local Save never invokes Review. |
| A13 runtime instances and mods — ObjectModel, runtime-base, MOD_EXTENSION_BOUNDARY | Partial: standalone precompiled behavior and separate data instances, real typed CLR contracts, explicit Build/Run; actual original Stage/RuntimeBase pack instance lifecycle in approved native Build/Run, bounded interactive native scalar Stage controls, exact two-epoch transition, explicit native fixed-step scheduling, non-owning model observation and read-only Stage composition metadata; final build metadata records mod intent and object-specific opt-in without a loader. | General runtime owner/instance APIs and interactive stage/View lifecycle, object reference binding, external mod enforcement and loader decisions. Threading/async/ABI and lifetime require original semantics. |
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
conversation marks it read. Global Helper Enter now sends the bounded
conversation directly. Adding common memory still requires approval.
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

## 2026-12-10 recovery ledger — separate local branch, pinned Windows release

The remote release is still `7426dc73b1af5193a6b206230623b4d71fd3ad8f`.
The previous Cloud executor restarted into an older checkout at
`b5ea38c`; the integration checkout and its test artifacts did not
reappear. A read-only object/ref/reflog/fsck inventory, the other
accessible workspace, saved file search, and exact GitHub commit lookup
did not find the unpushed `f934b359`, `3c5b1790`, or `42739585`.
This is absence of a recoverable copy, not proof of permanent destruction.
The former checkout is untouched. This new recovery branch is based
exactly on the pinned remote. No push, user project migration, or change
to main is authorized.

**Evidence rule:** the preceding release evidence is historical and
retained as written. Post-release milestones listed below are historical
Work reports only. They are not code present on this recovery branch and
their PASS counts are not new test results. Mark an item recovered only
after the actual implementation and focused test are repeated; re-use the
existing engine/pack and journal contracts rather than creating parallel
models. Backup each verified local increment to Library as an independent
Git bundle or base-relative patch, checked by Git and SHA-256. The remote
Windows handoff stays unchanged.

| Restore order | Existing remote baseline | Reported post-pin increment (source currently unlocated) | Recovery acceptance |
|---|---|---|---|
| 1a. Authoritative state/pack discovery | A01, A02, A03; source ownership metadata, journal/checkpoint, imported pack registration, Finder | Home project-card management, authorized icon/folder/new/open flow, main shell and explicit pack inventory/use controls (1443c166–47f5c0c2); Finder Source Pack sort (c27e8ac9); save JIT initial latency (d536e7db) | Verify exact admitted owner independent of classification and no network writes for sort; then host-only catalog/home and startup/save boundaries. |
| 1b. Multi-pack ownership and atomic transfer | A01/A07; root ownership and read-only dependency, approved local pack import | Semantic ID reference closure transfer/undo (864dcb86–5603f09b), category/schema/object/nominal contracts (9dc6a032–18f975de), multi-pack editing (04f9bc10–b1f480c4), new empty management pack and reusable native export (7c299c4d–2876591d) | Real managed dependency declarations, ProjectPack default, explicitly selected alternate ownership, read-only external scopes; target-only grouped revision and undo with restart and actual native Build/Run. No guessed source references. |
| 2. Native contract/graph evolution | A06/A08/A10/A11; typed contracts, property cells, bounded native groups | Active field and parameter migrations (a946db26–a17f01f2), inherited function/Blueprint target variants and shared calls (c3f2e1f6 onward), mixed declaration/reference/function groups and Undo (before f934b359) | Prove native dependency graph/type identity, preserve revisions/values/call bindings; refuse unknown C# effects. Test peer drafts, stale, replay, explicit build. |
| 3. Native View/authoring | B04/B06 and native ElementView/BaseUI/InstantTable compiled adapters | Native UIOrder graphical layout, hierarchy, typed event bindings (cc845816–484554be); composite View read-only/native compiled child handles (85f3900d; final evidence f934b359, 15 focused PASS); direct composition editing/Module Controls candidates 3c5b1790 and 42739585 | Reuse shared canonical draft, exact host-approved native provider. Composition title/layout/ordered child IDs in journal; target-only negotiation and undo/restart; no UI-triggered compiler. Candidate final suite never finished. |
| 4. Runtime/Experiment/assets | A13/A14 and existing explicit native Stage, FrameControl, RunSurface, resource and rig paths | ProjectResources lifetime/immutable execution assets, Worker hover target list (936331c9–ebe56880); Experiment independent A/B, typed placement and export (89ffc19d–4ce54dd6); optional Physics2D, Inventory/Harvest/Recipe, Stage, MultiPlay, Save Pack (d536e7db–d1df21cf) | Independent explicit runtime instances with actual outputs, no optional game packs in core; ordinary editor Save independent. UI/role state local. |
| 5. Documents, search and platform exports | B02/B editor assets, native pack/executable export | PDF/DOCX/XLSX and private notes/content search (7ebccf83–81acf52c); additional View controls; standalone browser WASM (c8d47ab6), Android packaging candidate c02d93e5 | Existing native formats only, explicit approved artifact and local execution, no macro/remote service. Android runtime only if actual SDK/emulator available. |
| 6. Local MCP/Agent authoring | C local collaboration, deterministic Worker proposals and local provider configuration | Native MCP scoped reading and typed reviewed proposals including source projections, semantic structures and grouped creation (60cc6e07–416e3680); readable review (fa9e5bf1) | Local protocol normal authoring, scoped authority, human Review only for Worker proposals, atomic dependency groups; no arbitrary file execution or external AI calls. |

Historical post-pin cumulative reports include bfb38810 **139 PASS**,
1c27aab8 **148 PASS**, 756fe6e4 **159 PASS**, fa9e5bf1 **178 PASS**
on Linux. These reports do not establish any of the above features on
this reconstructed recovery branch. Native Windows cross-builds and
native Windows execution remain separate.

The first increment restores only Finder's actual Source Pack column
and local sort. It uses the existing permission-filtered catalog
`Entry.Owner` from registered manifest ownership, never guesses from
the ID namespace or category. Unavailable provenance is shown as unknown.
The sort stays local and does not move elements or alter ownership.
The canonical draft, selection and classification position are retained.
The functional-workspace scenario exercises two packs, scoped observer,
no new posts or journal writes when sorting cached rows, and retained
draft/selection, peer negotiation, replay and actual explicit Build/Run.

**Recovery 1a Finder evidence (2026-12-10):** NativeAcceptance
`--section=functional-workspace` passed 1 PASS / 78.8 s with actual Chromium
on Linux; 8 descendants reaped, 0 remaining, no optional skips.
The same test verifies the existing peer conflict, normal Save,
replay and native Build/Run. LocalWebProbe and NativeAcceptance managed
Release win-x64 builds both succeeded (0 warnings/errors); no native
Windows execution or cumulative regression claim.

### Recovery 1a/1b: admitted pack inventory and explicit managed data

Restored the pack inventory using already captured native manifests.
Distinguish ProjectPack, registered dependencies, exact transitive declared
dependency closure, and approved but unregistered local candidates. Show
captured declaration kinds/counts, version, reverse dependency declarations
and enabled target mappings. Accepted imported-graph metadata is projected
once on import/replay rather than parsed on each settings request. No
host-wide installed-package enumeration and no claim that these declared
facts are the actual Builder plan.

For the first real multi-pack editing slice, a sorted list of up to eight
already registered direct non-engine dependency namespaces is explicitly
included in the immutable input approval (`--integrated --managed-packs=...`).
The same list is required by a Home slot; replay verifies the exact admitted
projection. Use the existing native ID, journal and direct scalar validation.
Eligible primitive int/string/bool fields must be directly declared on a
non-inherited leaf object using its own pack's directly declared schema.
No managed source/body/graph/structure editing is introduced in this slice.
Unselected packs keep their original read-only capabilities; guest scope and
default ProjectPack creation are unchanged. Explicit Build uses the exact
qualified managed object as the isolated single candidate and the existing
native parser, token equivalence verification and registry validation;
ordinary direct legacy Save cannot opt into the overlay-only proof.
No project source access, whole-project validation or compiler work on a
normal managed-field Save.

Remaining priority: explicit alternate declaration creation and safe
function/Blueprint/contract editing across approved packs, then atomic
identity/reference closure transfer and Undo. Do not infer managed ownership
from ID prefixes or automatically change selection, dependency or original files.

Linux actual focused verification (2026-12-10, same product changes):

| Native section | PASS | seconds | Evidence status directory |
| --- | ---: | ---: | --- |
| managed-packs | 1 | 35.2 | /tmp/confectory-native-approved-14908196ac0d4df1adb9a953e3eff0d2 |
| pack-configuration | 1 | 67.4 | /tmp/confectory-native-approved-94ae0495f3c84732841aac5c3c13a3fb |
| local-pack-graph | 1 | 85.3 | /tmp/confectory-native-approved-4ee8885ca3984c128e86d46abfa86436 |
| functional-workspace | 1 | 28.5 | /tmp/confectory-native-approved-ba7a3c9358124a49bd80a7f2fd02f074 |

Four separate focused runs, zero optional skips and zero remaining
owned descendants. The managed test also verifies normal Home reopening,
ProjectPack-default semantic creation, real confirmed results from two
managed dependencies and an unchanged unapproved dependency, source
offline. The initial isolated native candidate read refused the dependency
object under its existing ProjectPack-only check; the recovery keeps that
check for all existing callers and admits only the verified one-object
candidate through a captured-byte explicit Build reader. The native
declaration-name grammar remains unchanged.

LocalWebProbe and NativeAcceptance Release win-x64 cross-builds
both passed, zero warnings/errors (40.7 s / 15.9 s). Existing
`LegacyDemo smoke` passed 22 PASS lines including read-only external
pack refusal, exact token replacement, source preservation and explicit
portable/Linux compilation. Linux native only; no new native Windows
execution or full cumulative suite result.

### Recovery 1b: managed declaration and body authoring

Separate `--managed-authoring` within the explicit managed namespace
approval. Preserve the earlier primitive-only approval and saved baseline
shape; the new flag changes the exact approval digest, and Home requires
the same flag. No old data-only store is automatically upgraded.

Admit existing direct common/portable/Windows/Linux C# source variants
only when the implementation and its unique direct native function
provider belong to the same selected pack and the contract matches.
Admit common Blueprint code-node bodies via existing native observation,
exact node identity and source replacement; managed topology remains
read-only (including compound presence, insertion and route changes).
No new script execution path; authored Build uses exact confirmed source
approval as before.

The existing semantic creation receipt now accepts an explicit managed
namespace with its own distinct captured manifest directory. Default
ProjectPack remains unchanged; claims and name/path reservations are
namespace-qualified and materialization updates only the approved manifest
in the private Build tree. New category/concept description editing uses
the same journal. Managed relationship/parent/retirement commands and
arbitrary managed function/schema declaration creation are not enabled.

Actual updated managed-packs section: 1 PASS / 67.1 s
(/tmp/confectory-native-approved-b0e812e71b9144328644751b6f704623/status.json),
including earlier data-only refusal of new capabilities, simultaneous
same-name root/managed declaration creation with independent claims,
peer source rebut/consent, native nested-node edits and topology denial,
exact original protection and ordinary Save trace, source-offline Home
reopen and actual native C# / Blueprint execution result.

**Atomic pack transfer:** see Recovery 1c below. The historical target
remains broader than the recovery subset; ordinary deletion protection
must not be used as a cross-pack compatibility proof.

Associated Linux focused regressions on the same code: semantic-creation
1 PASS / 29.9 s, semantic-group 1 PASS / 54.6 s, nested-compound 1 PASS /
41.5 s; existing root declaration reservations and grouped Undo remain
verified. All four focused runs have zero optional skips and zero
remaining owned descendants. Managed Release win-x64 builds for
LocalWebProbe and NativeAcceptance both passed with 0 warnings/errors
(38.2 / 16.7 s); no native Windows run or cumulative-suite claim.


### Recovery 1c: exact atomic pack transfer and inverse

The native registered identity includes its namespace. An isolated
newly-confirmed ProjectPack Category/Concept may be explicitly moved
to a host-approved managed pack with the same local name, only in the
integrated `--managed-authoring` scope with a distinct captured manifest
directory. The semantic creation form defaults to ProjectPack as before;
select the intended managed pack, supply the existing local name in the
transfer field, and match the existing confirmed kind, description and
category group. Ineligible transfers return a dependency diagnostic; no
file or value is silently copied, cleared or overwritten.

The positive `ClosedContractProof` checks captured native source and
qualified references once on admission, and a separate conservative
transfer gate rejects unknown metadata. Only freshly authored semantic
declarations with no active classification, inheritance, use/contain or
children are eligible. Both qualified identities must have no captured
consumer. The confirmed relationship incidence indexes (not scans) reject
new active references. Other unsupported confirmed structural/source
edits permanently close this proof for the store; ordinary primitive
data and known semantic metadata remain independent. This is not a
generic analysis of C# or a permission to delete declarations.

The shared declaration reservation locks the new ID. The existing
semantic journal receipt creates the new claim/description/group and
sets old presence false in one confirmed frame. The source description
must exactly match the current confirmed value; current affected bases
are checked through the existing negotiation protocol. Target-only
announcements include both old/new semantic IDs and source presence
so peers can rebut using closed-panel local drafts. Source and destination
appear in the catalog only after the atomic commit; original source/tree
files are never modified. Explicit Build reconstructs just the live
declarations under their true native pack manifests.

The original author can request one structural-group inverse: new
presence false and old true in the same confirmed frame, leaving unrelated
intervening changes intact. No independent presence toggle may restore
or remove either transfer member. The existing exact inverse gates and
reference protections remain; if destination metadata has been edited or
the closed proof no longer holds, Undo is refused (rather than guessing
what to migrate). Retired identities remain reserved. Repeat/reverse
transfers, moving pre-existing captured declarations, connected groups
and retargeting references, schema/object/function/type ABI migration,
and post-transfer destination edits carried back into the original are
still not restored. Native Windows execution remains outstanding.

Focused actual Linux Chromium acceptance (all five successful,
zero optional skips and zero owned descendants remaining):
- `pack-transfer`: 1 PASS / 51.0 s
  (`/tmp/confectory-native-approved-374ced1149f0467ba4b2dee80a47c5b2/status.json`).
  Category and Concept native manifests/metadata, source reference and
  later opaque-source refusal including replay, closed peer draft
  rebuttal for forward and inverse, restricted reader, original-author
  inverse, edited-destination stale refusal, exact atomic receipts,
  unrelated scalar, original bytes unchanged and three explicit native
  Build/Run reconstructions. Linux Save trace has no original, compiler
  invocation or project DLL access.
- `managed-packs`: 1 PASS / 38.0 s
  (`/tmp/confectory-native-approved-c42fe4a155d54dd09ab0c7a30c7bc03d/status.json`).
- `semantic-creation`: 1 PASS / 27.2 s
  (`/tmp/confectory-native-approved-1ec7b5f4f5c04729bac9eea5f9b7e58e/status.json`).
- `semantic-group`: 1 PASS / 52.4 s
  (`/tmp/confectory-native-approved-6cb0309de2bc48f1acd3eb60b1a171d3/status.json`).
- `native-declaration-groups`: 1 PASS / 45.3 s
  (`/tmp/confectory-native-approved-004e65a2c2184e189b66f951436e4375/status.json`).

This is focused validation, not the full cumulative acceptance suite.

Release win-x64 cross-builds with AnyCPU and no apphost, using the
existing offline .NET 10 test toolchain: LocalWebProbe 41.3 s and
NativeAcceptance 17.4 s, both 0 warnings and 0 errors. Native Windows
runtime acceptance is not inferred from these cross-builds.

### Recovery 1d: connected inbound native use transfer

A newly confirmed ProjectPack Category/Concept may now retain up to 16
confirmed inbound `use` edges from ProjectPack to its new managed-pack
identity. The exact direct dependency is already admitted. Outgoing
references, containment, classification, inheritance, imported captured
declarations, reverse dependencies and unknown authored references remain
blocked. Transfer receipt appends each old false/new true edge to the
single creation/presence transaction. Undo restores both sets of edges
with exact current bases, original-author authorization and unchanged
destination proof. Both live navigation and explicit native Build use
the new identity; source and destination are not independently removed.
Linux actual browser `pack-transfer` 1 PASS / 85.5 s
(`/tmp/confectory-native-approved-b2ee498d819149c9a1234c255d2d858d/status.json`):
containment refused, exact referenced transfer, peer closed-draft rebut,
offline restart, atomic inverse, restored native referenced manifest,
independent value and original bytes preserved. Cross-build and broader
focused regressions follow in the managed declaration tranche.

### Recovery 1e: managed Schema/Object and nominal declarations

The existing managed authoring approval and native manifest directory
reservation now also apply to new schema/object pairs, standalone
Information, Kind and Module. Default creation remains ProjectPack.
Namespace-qualified local keys are unambiguous across root and multiple
managed packs (an explicit owner selection only for new declarations).
Same-pack schema reuse and shared primitive field addition reuse the
existing exact consumer and journal model. Managed new pair fields are
restricted to int/string/bool. The existing native Information/Kind/Module
contract editors operate on the exact in-memory managed manifest and
native type identities: additions preserve existing numeric Kind members,
Information growth follows the existing typed dependency proof, and
Module slots/providers use exact same-pack native contracts. Root
dependency access and native Module dispatch are checked by the real
Builder/LegacyDemo. Private explicit Build updates only the owning
manifest; the approval/baseline shape for existing data-only stores is
unchanged. No source/DLL/compiler access during ordinary Save.

Imported existing managed objects keep the previously verified direct
primitive field edits. Editing imported Schema/Information/Kind/Module
contracts (as opposed to the new declarations in existing admitted
packs), managed Function and Blueprint creation, general inheritance,
cross-pack consumer/reference migration, compound transfer groups beyond
the supported inbound use edge shape, arbitrary C# dependency migration
remain outstanding. No unsupported feature is exposed as a successful
operation.

Latest Linux native focused regression, all successful, no optional
skips and no remaining owned descendants:
- managed-declarations 1 PASS / 55.0 s
  (/tmp/confectory-native-approved-a0fff48af05642e997081fd22ed5d735/status.json):
  native same-name root/managed pairs, independent object changes,
  same-pack reuse and two-consumer field growth, Kind stable additive
  identity, standalone Information growth/reuse, native managed Module
  provider selection, actual invocation of the selected default with
  argument 5 yielding 8, original source and Save trace checks,
  source-offline restart and native Build/Run.
- pack-transfer 1 PASS / 56.0 s
  (/tmp/confectory-native-approved-ad02cb6f2f1c488098847dd72b9ec6a5/status.json).
- managed-packs 1 PASS / 40.2 s
  (/tmp/confectory-native-approved-2f401c9a3cd846a0bf8219ffede85d07/status.json).
- nominal-authoring 1 PASS / 38.9 s
  (/tmp/confectory-native-approved-8227d01e1b914bfc94aeb6ef7be66103/status.json).
- contract-authoring 1 PASS / 81.0 s
  (/tmp/confectory-native-approved-fe01bb886ed34393a3fada4ccc021e13/status.json).
- semantic-group 1 PASS / 56.2 s
  (/tmp/confectory-native-approved-86454357c78743ed8844258234a50638/status.json).
- native-declaration-groups 1 PASS / 43.1 s
  (/tmp/confectory-native-approved-0ed3c4a361b54b44a79a66792213b71b/status.json).

Seven focused groups, not a full cumulative run.

Release win-x64 cross-build: LocalWebProbe 37.7 s and NativeAcceptance
15.5 s, both zero warnings/errors using existing .NET 10 AnyCPU/offline
toolchain. Native Windows execution remains unverified.

### Recovery 1f: captured managed Kind and Module contracts

Existing imported managed packs (exact explicit managed authoring scope)
now admit the native v2 Kind member display list with the original
identity/numeric reservations and identical generated CLR source/shape.
Only display labels/order may change; no imported member add/remove or
renumbering. Existing qualifying flat Module defaults may switch to an
exact same-pack implementation of the unchanged function signature.
All captured direct object consumers must be owned by the project or a
managed namespace, without inherited/opaque dependent owners; the native
Planner validates target coverage, binding and unchanged interface shape.
New descendant structure blocks this captured-default edit. Other
captured Module contract/attachment structure changes remain disallowed.
Virtual revision-zero receipts preserve old baseline/journal initial
identity. Build reconstructs only the parser-proven metadata literal or
default provider token, preserving other native source bytes.

Actual Linux browser acceptance imported-managed-contracts passed
(1 PASS / 63.1 s,
 /tmp/confectory-native-approved-b73794b81ec945f2aea7fa544b1195dc/status.json).
Existing enum references retain numeric IDs, peer drafts can rebut,
incompatible member addition is refused, direct provider migration with
an existing managed consumer compiles and invokes the changed provider
(5 -> 8), source remains offline/unchanged and ordinary Save has no
source/compiler access. Broader regression and cross-build follow.

### Recovery 1g: captured managed Schema/Information migration

The exact closed-source/native-metadata proof now admits an existing
managed primitive schema with only known directly owned same-pack
consumers, or an unconsumed Information schema with no other native
references/manifest use. The captured qualified occurrence count must
match the declaration and those direct uses exactly, and generated CLR
nominal names in captured source/graph metadata also veto migration. Add an explicitly typed field and concrete
initial values to the entire indexed consumer set atomically. No existing
type conversion, inheritance, external consumers or deletion enabled.
The independent Build reconstructs the exact additional native statement
in each approved source and revalidates the complete registry; the
ordinary journal Save never reads or rewrites the source. A later
unproved authored/structural commit permanently closes migration
eligibility for the store, also on replay.
Linux managed-schema-migration 1 PASS / 28.6 s
(/tmp/confectory-native-approved-01db558688054fbf9827266dad7229cb/status.json):
two actual existing managed consumers, unconsumed Information, target-only
rebut, independent field save, exact source and Build/Run, offline replay
and opaque-source proof invalidation.

### Recovery 1h: reusable managed native pack source export

New host-side explicit CLI:
```powershell
dotnet $probe --export-reusable-native-pack $store $revision $approval $sourceApprovalOrDash $managedNamespace $newDirectory
```
Requires exact current confirmed revision, exact host/source approval,
selected managed-authoring namespace and disjoint fresh directory.
Materializes the native source in the existing private reconstruction,
validates native registry without compiler/execute, publishes the
selected pack and exact versioned non-engine declared dependency closure
(up to eight packs), preserving pack-relative declaration/C# and admitted
common Blueprint/node paths. The receipt lists pack namespace/version,
relative manifest paths, per-file SHA256 and bytes, and source/revision
approval. No project manifest, journal, tools/DLL, unrelated pack,
unconfirmed drafts or external publication. Referenced managed pictures,
engine dependencies, unsupported declaration/target
forms and ambiguous version requirements refuse. This is native format
for explicit host re-registration of exported files, not an automatic
generalized import workflow or Marketplace publisher. This is the exact
native declared source closure, not a proof of arbitrary authored C#
runtime filesystem/asset dependencies; those are not copied or inferred.

Actual Linux reusable-pack-export 1 PASS / 33.9 s
(/tmp/confectory-native-approved-3c15a657d27b44879f7ed1a5061a03f8/status.json):
source-offline actual export of edited C# / Blueprint node / managed scalar /
new Concept, exact dependency closure and hash verification, refusal
of unauthorized/stale/missing source approval/overwrite, new independent
native ProjectPack registration, actual browser read and Build/Run
output external=42, graph=57, data=31. Original and export bytes preserved.

Final proof hardening separately checks exact captured qualified and
generated CLR nominal occurrence inventory, including graph/source strings.
A captured Information schema with an otherwise unexplained generated
nominal symbol is not editable. Reran the actual migration and export
sections after that tightening:
- managed-schema-migration 1 PASS / 57.3 s
  (/tmp/confectory-native-approved-b1a7ee14725a4f77953d893c970c4434/status.json)
- reusable-pack-export 1 PASS / 31.1 s
  (/tmp/confectory-native-approved-5c34ee067ad9496185928a2ab3204b82/status.json)

Focused related Linux browser/native regressions:
- imported-managed-contracts 1 PASS / 80.6 s
  (/tmp/confectory-native-approved-c44e65cfacdd4cce975753a2357f7ba8/status.json)
- managed-declarations 1 PASS / 35.9 s
  (/tmp/confectory-native-approved-6060f5ffa7b445e48520ab5457c96fd9/status.json)
- managed-packs 1 PASS / 38.8 s
  (/tmp/confectory-native-approved-16088049098f42d2ab87051fafee3c2a/status.json)
- pack-transfer 1 PASS / 53.1 s
  (/tmp/confectory-native-approved-e88fd1fc10d2497c8a586fb4d84da890/status.json)
- nominal-authoring 1 PASS / 36.1 s
  (/tmp/confectory-native-approved-658426af9f4543b8a5ef91ef2aa3369b/status.json)
- contract-authoring 1 PASS / 111.1 s
  (/tmp/confectory-native-approved-a3d869a896f14df38d93e16425228ac8/status.json)
- native-declaration-groups 1 PASS / 44.0 s
  (/tmp/confectory-native-approved-f5700d5763d04bd985b70038608e901c/status.json)
- runtime-package 2 PASS / 35.9 s
  (/tmp/confectory-native-approved-75a3aebf67584a728e17ff7e83faf0bb/status.json)

Ten focused sections, eleven PASS lines; not a full cumulative acceptance
run. The final proof guard was added after the first related regression
sections; the two directly affected migration/export sections were rerun
and the win-x64 Release cross-builds include the guard (LocalWebProbe
37.7 s / NativeAcceptance 16.0 s, both zero warnings and errors).
Native Windows runtime remains unverified.

### Recovery 2a: connected function parameter rename and grouped inverse

Reuses the existing connected native-call migration planner and exact
receipt validator, rather than creating a parallel structure format.
One positional rename of an exact by-value primitive parameter in a
linked, unbound-origin function with a closed dependency proof commits
the signature, all tracked call markers (including archived calls), and
the positively recognized function body if changed. Native argument names
are remapped in the original graph format while binding journal IDs,
confirmed values, graph/cell IDs, execution edges and exact contracts
remain stable. The local graph editor updates pin/field captions without
replacing a peer's draft. All affected semantic targets and versions are
included in the approval basis; body text or argument values are never
sent during negotiation. The inverse uses the same receipt and native
lowering proof, retaining subsequent confirmed binding values. Scope is
deliberately limited: no guessed arbitrary C# reference rewriting,
untracked ABI changes, parameter addition/removal, mode/type conversion
or unrestricted heterogeneous structural operation. Prior standalone
native declaration-group deletion/restore remains independent.

Linux NativeAcceptance, exact final code and added pin/atomic inverse
assertions: `--group=functions`, 10 sections / 12 PASS, 597.3 s,
30 descendants reaped, zero remaining, no optional skips
(`/tmp/confectory-native-approved-8edb8ca564d6485ea487ee29a0a77630/status.json`).
The connected case checks five changes in one frame (migration marker,
contract, two call markers, body), peer rebut before submit and consent
with retained typed draft, native pin linked to the unchanged binding ID,
archived call restoration after restart and one-frame inverse, stale
and opaque-contract refusal, and actual output 58 before/68 after a
later independent binding change and inverse. Original bytes are
unchanged; the original source directory is unavailable during replay
and explicit Build. Linux warm server trace checks no original source
access, compiler/process invocation or project DLL access.

Additional actual browser/native regression on the same code:
- `native-declaration-groups` 1 PASS / 43.5 s
  (`/tmp/confectory-native-approved-3a5b6025c08d47f8818a8276c486182a/status.json`).
- `semantic-group` 1 PASS / 52.0 s
  (`/tmp/confectory-native-approved-b46c6994af2d4014bd6b403352cacfd3/status.json`).

Final focused coverage: 12 distinct sections / 14 PASS lines, not
a full cumulative acceptance run.
win-x64 Release cross-builds: LocalWebProbe 38.5 s, NativeAcceptance
15.6 s; both 0 warnings and 0 errors. Native Windows browser/runtime
execution was not available here and remains unverified.

### Recovery 2b: connected arity and explicit typed binding migration

Extends Recovery 2a through the same semantic journal and native
Blueprint model. Supports one by-value int/bool/string parameter
addition, unused removal or unused same-name type replacement, with
exact unchanged return/other parameter identities. Positive body
proof required; no inferred code rewrite or conversion. Explicit
caller-scoped binding for each native call marker, including archived
calls; exact native graph validation under proposed contract before
append. The existing immediate group inverse selects the exact
retired binding identity and its latest journal value (not the
initial marker value). Ordinary binding edits also carry their call
marker version as a dependency. Retired binding revisions contribute
to graph revision, avoiding an outdated projection when removing
a frequently edited input. Confirmed projection events update active
pins and keep overlapping retired local drafts inactive, not lost.
Verified scope and evidence are recorded below. Arbitrary C# references,
unproved ABI/return/ref/out edits, multi-change combinations and
inverse with missing exact archived input remain unsupported.

Final Linux connected-contract-migration: 4 PASS / 113.0 s
(`/tmp/confectory-native-approved-7577f305f5394c64bf3a9e7a283f3fc3/status.json`).
Two tracked consumers, one archived; initial exact caller input /
integer constant; missing binding and wrong-type binding refusal;
used parameter removal refusal; later per-call values edited twice;
explicit bool replacement and retired-target write rejection; restart
and inverse restoring the original int IDs and latest values; peer
rebut/consent with inactive local draft retention; removal, inverse
and removal again. All six arity/type forward/inverse frames contain
exactly marker, contract and both native call markers. Actual source
offline Build/Run remains 68; original bytes unchanged; Linux warm
server source/compiler/project-DLL access trace passes.

Same-code focused regression:
- typed-calls 1 PASS / 31.3 s
  (`/tmp/confectory-native-approved-e0040bd2e62546b8bfbdaa918ba9c517/status.json`).
- function-evolution 1 PASS / 28.8 s
  (`/tmp/confectory-native-approved-9c8b7c51ddf14ea2886408b87227c86a/status.json`).
- native-declaration-groups 1 PASS / 41.8 s
  (`/tmp/confectory-native-approved-b5eeab2419c74a77985054edf335ca09/status.json`).
- serial-lifecycle 1 PASS / 36.2 s
  (`/tmp/confectory-native-approved-64a8cbddda094d7ab4d61ca3109afdb2/status.json`).
- nested-compound 1 PASS / 40.5 s
  (`/tmp/confectory-native-approved-4ca2d94e91db406b8d94eb5904667e71/status.json`).

Final result: 6 distinct sections / 9 PASS, no full cumulative run.
LocalWebProbe and NativeAcceptance Release win-x64 cross-builds:
36.9 s and 16.6 s, zero warnings/errors. Native Windows browser/runtime
execution remains unverified. The earlier reconnect-interrupted run
was not counted.

### Recovery 2c: field lifecycle, exact inherited type and composite native groups

Reuses the ObjectCreationSpec schema/consumer evolution receipt,
target-only proposal and native private Build. Repeated primitive
field removal/restore, two-name grouped rename/inverse and retained
latest values. Captured same-pack source token proof enables original
field removal and rename in closed explicitly managed schemas and
literal-only local imported schemas (not mutable reference lifetime
scope). Captured parser fields and exact direct data locations admitted
once; ordinary Save only writes exact journal deltas. New field IDs are
the native names; retired old IDs cannot be independently written or
reused, except the exact last reverse rename. Source-offline reconstruction
removes only proven original statements and materializes final active
fields/values, without reading an intermediate half-migrated registry.

Active compatible ancestry with populated optional inherited values:
exact effective field identities including declaring origin, type,
kind, cardinality and count are mandatory. Preserve epoch and
confirmed values for the compatible change and inverse. No automatic
contract conversion or removal of populated fields.

Composite native declaration retirement/Undo: explicit union of two
independently proven disjoint native bundles, exact ordered target
set and pre-state basis, one durable frame. Existing native group
archive owns the entire union and restores it from the initiating
root. Partial, blocked, stale or unauthorized groups refuse.
No arbitrary mixed declaration/type conversion or inferred closure
across mutually dependent groups. Existing native schema/object and
function/provider contracts are unchanged.

Final-code native declaration group acceptance: 1 PASS / 50.1 s
(`/tmp/confectory-native-approved-e115a7169a9743a9a8c1bc6750096f29/status.json`).
Actual combined five-member native schema/consumer + function/provider
selection, exact partial refusal, closed consumer peer draft rebut with
no append, one-frame combined removal and inverse, no independent
second-root undo, independent scalar edit, checkpoint and repeat inverse,
source-offline combined removed/restored Build/Run. The group selector
refreshes when a retired root is restored in the existing window.

Final same-code focused browser/native regression:
- closed-lifecycle 1 PASS / 53.5 s
  (`/tmp/confectory-native-approved-9658b2e18db043b0841caf070a4f4a26/status.json`),
  including created-schema rename and latest-value inverse.
- managed-schema-migration 1 PASS / 51.0 s
  (`/tmp/confectory-native-approved-2e288596ecf841e1a92eb28b3887283c/status.json`),
  including original description/values intact, exact original field
  absence in explicit Build, repeated remove/restore, two-consumer
  peer rebut/consent, stale old target refusal and source-offline replay.
- imported-lifecycle 1 PASS / 38.7 s
  (`/tmp/confectory-native-approved-9801e29beac141dfb4b9704c6258db1b/status.json`),
  including existing local shared schema rename/inverse across restart,
  independently retired object lifecycle and outside reference refusal.
- active-schema-inheritance 1 PASS / 40.6 s
  (`/tmp/confectory-native-approved-61f9f132430d4acc997a1fd6cac042c7/status.json`):
  equivalent same-origin parent alias with populated direct/inherited
  values, unchanged target IDs, actual Build using alias, offline
  inverse and incompatible parent refusal.
- semantic-group 1 PASS / 53.1 s
  (`/tmp/confectory-native-approved-209ec5bc33de416a9b0a0754ea686c0d/status.json`).
- schema-inheritance 1 PASS / 36.2 s
  (`/tmp/confectory-native-approved-fd7d36f4eab6459491ec52be694b441a/status.json`).
- reusable-pack-export 1 PASS / 31.4 s
  (`/tmp/confectory-native-approved-e99f89507f744fbfa2a459e103db198b/status.json`).
- fixed-typed-creation 1 PASS / 27.2 s
  (`/tmp/confectory-native-approved-5695a65276764e68bd971f56c2588bcc/status.json`).

Final: 9 distinct focused sections / 9 PASS; no full cumulative run.
LocalWebProbe and NativeAcceptance win-x64 Release cross-builds:
36.9 s and 18.1 s, 0 warnings/errors. Native Windows execution remains
unverified. Failed intermediate UI-selector test exposed the missing
restored-root choice refresh; the corrected actual browser path passed.

### Recovery: inherited native Function/Blueprint implementation ownership

Restored the integrated authored slice for exact-signature local function
ancestry and multi-level same-function implementation providers. Catalog
effective variants carry the physical declaring source owner rather than
copying a parent's text or cell graph into descendants. Native nested
Blueprint compilation now retains the declaring body's private source
identity even when a selected implementation inherits it; prior exact
context-bound checks remain in place. The existing shared journal stores
only source and versioned Windows/Linux presence deltas with exact body
affected-target guards. Captured C# variants and newly confirmed ones can
be retired and restored with the last confirmed source; no original
source files are modified, and explicit Build reconstructs the active
declarations in its private candidate.

Scope remains deliberately proof-limited: initial empty local native
implementation imports/tool context, exact named signature, one public
self-provider and a proven common fallback; no mixed common graph
ancestry, ambiguous/shared context, property/async/public execution
graph inheritance, foreign provider migration, or generalized
target-specific Blueprint graph creation/removal. Core native existing
implementation import/contract validation remains authoritative.

Focused verification (Linux actual Chromium, native .NET acceptance):
- inherited-implementations — final 1 PASS, 114.6 s
  (`/tmp/confectory-native-approved-de322047d8284b2dbc1e4084ad78f05d/status.json`).
  Exact function ancestry and three-level implementation selection, actual
  owner-button navigation, parent/nested-cell edits, subtree rebuttal and
  group Undo, latest captured body edit then removal/restore, new child
  and graph-owner C# target specialization, read-only/scoped/stale refusal,
  retained archived source, unsupported differing child context rejection,
  source-offline restarts and actual portable/Windows-target native Build/Run.
  Target-only notices and original-file/compiler/project-DLL trace checks
  pass, Linux owned descendants remaining 0.
- Same implementation code passed the first four sections of the functions
  group: approved-base, legacy-authored, target-dependencies,
  function-variants (216.2 s including the interrupted fifth section,
  `/tmp/confectory-native-approved-730a9fa493234941ba3d8bb5370a78b3/status.json`).
  The fifth section stopped at an incorrect expected refusal message;
  independent CLI observation confirmed the intended admission refusal,
  the test assertion was corrected, and the final focused run above passed.
  This is 5 distinct completed focused sections, **not** a complete group
  nor a cumulative suite pass.
- Release win-x64 cross-build from a separate exact tracked snapshot,
  avoiding modification of the Linux runner's binary files: LocalWebProbe
  58.88 s; corrected NativeAcceptance test 26.85 s; both 0 warnings/errors.
  Actual Windows runtime is not exercised here; the fixture's Windows target
  selects its registered portable .NET build tool on the Linux host.

### Recovery: mixed closed native declaration groups and composed Views

A closed literal-only data project may admit known inert leaf View
presentation metadata without accepting opaque metadata. A captured
primitive schema's direct native consumers and their exact local View
bindings now belong to the same retirement proof. The native incoming
reference/manifest checks remain mandatory. The View cannot silently
follow a changed binding outside that proof; the whole group is refused.
A semantic group commit retires its View, target and consumers together;
the native View observer updates project menu and navigation, retains
the latest confirmed presentation metadata, and replays with the same
semantic group archive. Private explicit Build removes and restores the
actual native registrations. The additional-group selector now supports
a bounded union of up to four disjoint, already proved schema/function
bundles, with one exact ordered target basis and one inverse frame.
The tested mixed group is two schemas, four direct objects, one bound
View and a function/provider pair (nine native members).

The native composed View projection admits a local view with ordered
flat `contain view` children, exact bounded title and supported
BaseUI stack/grid layouts. A separate semantic target for its complete
composition retains its exact last confirmed inverse and participates
in the existing target-only preflight. Child mirrors borrow canonical
object drafts and existing property controls; closing the parent never
retargets or disposes the underlying draft. Existing compiled
ElementView/BaseUI adapters can be used for child presentations and
root layout when the authorized bundle is loaded. The browser executes
no project-provided renderer source. A native Module association is
admitted only for the exact repository-owned captured
`Confectory.BaseUI::Controls` declaration; this is a bounded role
contract, not a new renderer ABI. The test project registers the real
BaseUI and RuntimeBase packs and calls the scoped native CreateView
and Layout contracts from the explicit Build/Run, observing
`module-layout=320x240`. The role and ordered native containment
are verified in the reconstructed artifact.

Still missing: arbitrary simultaneous schema/nominal contract and
connected function migration subreceipts in a general transaction
(e.g. changing a schema type and its dependent callable ABI as one
user-authored operation). The earlier independently proven schema
and connected parameter migrations remain separate; this recovery
extends exact closed lifetime groups, not an unproved cross-contract
conversion. Unknown authored references, non-closed dependencies and
incompatible provider contexts still block. Nested/general composite
creation, arbitrary custom Module renderer dispatch and real Windows
browser/WASM lifecycle remain separate acceptance gates.

Final-code targeted Linux regression (actual Chromium and native Build):
- mixed-view-groups: 1 PASS, 82.1 s
  (`/tmp/confectory-native-approved-33109ff3813d4bee83a69c2a54a30365/status.json`).
- native-declaration-groups: 1 PASS, 45.7 s
  (`/tmp/confectory-native-approved-c976017ba3cb43ffad4cee3ae473a420/status.json`).
- view-lifecycle: 1 PASS, 30.6 s
  (`/tmp/confectory-native-approved-6c2359279d32444196d2f488b8f5271f/status.json`).
- project-views: 1 PASS, 52.6 s
  (`/tmp/confectory-native-approved-22a25d5539ff44b687d3b87d4df8e9b6/status.json`).
- connected-contract-migration: 4 PASS, 114.1 s
  (`/tmp/confectory-native-approved-9e326b7b81674e1db6c0ee02a97aba33/status.json`).
  Existing named parameter renaming, addition/removal/type migration,
  active/archived call site binding and inverse replay passed unchanged.
- composite-views: earlier expanded direct Undo/restart, unknown module
  and duplicate child refusal, scoped native Module invocation run
  1 PASS, 72.0 s
  (`/tmp/confectory-native-approved-01b63ab89717426596c7082b36d6010b/status.json`).

Win-x64 Release cross-build: LocalWebProbe 60.13 s, NativeAcceptance
18.77 s (latest expanded test), both 0 warnings/errors in a separate
tracked source snapshot. Native Windows execution is not asserted.
This local SDK reports no installed WASM workloads, and no approved
renderer bundle is present; actual Chromium uses canonical fallback
in this environment. The optional compiled-composition branch of its
harness checks child handles, root/child native layout and close
lifetime when a valid bundle is supplied; it is not exercised here.

Final expanded composite-views acceptance: 1 PASS, 39.9 s
(`/tmp/confectory-native-approved-5569949081f64924baa7296ff56c6ba1/status.json`).
It additionally verifies cached parent close/open makes no server calls,
removing/Undoing a presentation child preserves the independent local
object draft, and explicit inverse survives source-offline restart.
The final native module call, duplicate child and unrecognized-role
refusal checks also pass. Overall six distinct targeted acceptance
sections / nine PASS lines on the final implementation; no latest full
cumulative run. Native Windows execution and the optional compiled
browser renderer were not executed.

### Recovery: host-approved layout Module, actual BrowserWasm and shared field origin

Installed the official .NET 10 WASM workload in the isolated recovery
toolchain; the previous fixed approved native bundle now actually runs
in Chromium. The custom layout path accepts a host-selected standalone
native pack with exactly one Module, two exact native BaseUI Grid/Stack
contracts and common C# implementations. The private BrowserWasm project
uses the existing Planner and explicit View scope/provider bindings (the
canonical BaseUI functions have their own default providers, so merely
declaring a Module would not prove selection). The compiled adapter
checks the selected native implementations; the resulting 197-file
bundle receipt and the six original pack source hashes are approved
independently. No ordinary Save, window open or layout change compiles
source. The editor checks the exact captured immutable pack and BaseUI
contract, uses an opaque browser frame receiving only layout geometry
parameters, validates the actual returned rectangles, and retains the
canonical editable child mirrors. Approval withdrawal leaves the native
composition and its confirmed values intact. Custom managed/editable
renderer dependencies, unsupported layout contracts, arbitrary DOM
renderers, nested compositions, dynamic provider rebuild/rebinding and
general third-party execution are not claimed.

The InstantTable path now distinguishes actual canonical field origin,
native path and exact type from superficially identical field names.
A shared parent declaration is one column across distinct derived
schemas; an unrelated schema's identical `int Score` receives a different
column. Native table calls deduplicate the physical path but validate
the origin, kind, type, cardinality and confirmed value for each row's
semantic column. A uniquely provable legacy local column is upgraded;
ambiguous old columns and prepared fills are not silently retargeted.

Focused Linux browser execution with actual approved WASM:
- Fixed native bundle: 195 files, 29,159,505 bytes, receipt
  `8478a527b765abdb5486d85843e943efe57b5470f15cf7f49cc376b7105ec374`;
  composite-views 1 PASS, 79.6 s
  (`/tmp/confectory-native-approved-947f6607b1014fe194586373052d930d/status.json`).
- Custom bundle: 197 resources, receipt
  `a87882a55f9e9359e32ce81430350bfc09342e06b4ff4dde0bc509fe5c49ecc7`.
  Fresh approved native build produced the artifact; a concurrent
  acceptance rebuild changed the host tool approval digest at project
  admission, so the first attempt correctly refused. With stable
  tool bytes the exact same approved artifact executed the reversed
  layout in Chromium, close/reopen, two-client confirmed Save and
  source-offline approval withdrawal: module-renderer 1 PASS, 35.0 s
  (`/tmp/confectory-native-approved-a26344f03e3a4038a8e97442a585b316/status.json`).
- table-origin 1 PASS, 28.0 s
  (`/tmp/confectory-native-approved-621d4b055caf4099be6394ed531fc49d/status.json`).
- instant-table 2 PASS, 184.1 s
  (`/tmp/confectory-native-approved-e25b9d817fc942e081af819cffeff69e/status.json`):
  actual native Create/Definition/Poll/SnapshotVersioned/Close, wide
  values, compound leaves, nominal references, arrays, Unicode filter,
  group Save/Undo/restart, read-only and approval withdrawal.
- Both LocalWebProbe and NativeAcceptance win-x64 Release cross-builds
  succeeded with zero warnings and errors (132 s and 39 s, respectively).
  No actual Windows browser/WASM runtime or full cumulative acceptance
  is claimed. No changes to the pinned Windows test branch.

The optional test `--section=module-renderer` builds the new fixture
bundle when the existing approved fixed bundle environment is present;
it can reuse an explicitly approved exact prebuilt fixture bundle
when both custom environment variables are set. Without the WASM
environment it verifies the unapproved declaration/fallback path, not
the compiled Module branch. `--section=table-origin` verifies the
shared origin in the canonical table and additionally verifies the actual
native WASM projection when the approved fixed bundle is supplied.

Final-code custom Module test additionally checks detached renderer frame
after close and explicit native Build of the actual source-offline composed
View (the declaration retains its Module and confirmed title): 1 PASS,
44.9 seconds (`/tmp/confectory-native-approved-555e6476b8214f558e9bace6d5f8b0b4/status.json`).

Final-code fixed WASM composition regression: 1 PASS, 46.4 s
(`/tmp/confectory-native-approved-a645e87dbb8e45d3bb9711f78846c010/status.json`).
The final custom test assembly also cross-built for win-x64 with zero
warnings/errors (26.8 s). These are focused runs, not native Windows
execution or a full cumulative sweep.

Origin-unknown rows are deliberately isolated by object identity rather
than guessing from a common primary schema. Final-code table-origin
rerun passed with actual native WASM (1 PASS, 75.3 s,
`/tmp/confectory-native-approved-578c7df096f44c7b91d3eb130ef659d6/status.json`);
the final asset-inclusive LocalWebProbe win-x64 cross-build also passed
(12.3 s, zero warnings/errors). Cross-type compound ancestry beyond the
verified shared inherited field and existing typed table cases remains a
separate acceptance scope.

### Recovery: InstantTable confirmed related-object projection

The explicit **confirmed reference object properties** toggle follows
one hop of the authorized confirmed singular reference field, loads
only up to 64 referenced objects, and offers the referenced owner's
canonical property columns. A column key contains both the native
reference declaration identity and the native property identity. A
cell directly borrows the canonical owner field, including the existing
private draft, its base version and actual permission; the cell shows
the owner identity and offers to open that object. No cloned value or
server-side window/dirty state is introduced. A confirmed retarget
changes only that row's projection, never moves an existing draft.
Unconfirmed reference drafts do not retarget the table. Missing,
retired, unauthorized and unresolved references have no editable
cell. Recursive references and reference arrays remain unsupported.

Native WASM projections use actual canonical owner IDs and paths;
two logical rows which expose one field share one native confirmed
cell receipt. Physical owner/column budgets retain the canonical
browser fallback. Multi-row staging and group Save deduplicate the
actual field; if only one owner field remains, its ordinary direct
Save is used, not a fabricated group commit. Prepared fill captures
the actual owner and confirmed reference version; old or stale plans
are refused. The existing native group Undo maps current aliases back
to the original exact canonical targets.

Actual Linux Chromium, fixed approved BrowserWasm:
- table-references: 1 PASS, 66.3s
  (`/tmp/confectory-native-approved-cb6ba38b47e847cbb4bdfff0f4a5610b/status.json`).
  Two native monster objects refer to one item. Editing one price
  cell updates the other and item editor, no draft POST, one target
  proposal and one durable frame; two-row fill and Save also writes
  once. Confirmed retarget to another item retains the original
  draft, independent values and source-offline restart.
- instant-table: 2 PASS, 47.9s
  (`/tmp/confectory-native-approved-8bea6b48deb24975b9c98258f7442b01/status.json`).
- table-origin: 1 PASS, 19.4s
  (`/tmp/confectory-native-approved-b7c01c526094445597061c8119c7c623/status.json`).

### Recovery: Home card presentation and managed resource content

Home differentiates new-template cards and approved existing cards,
provides personal display names and actual bounded PNG icons (local
raster decode), and local name/recent/configuration sorting. The host
catalog IDs, names, approved source and store paths are unchanged;
personal overrides never grant open permission or create a project.
Each browser's card presentation is separated and survives reconnect.

The existing resource journal now accepts one explicit bounded text
content revision (UTF-8 `.txt/.md/.csv/.json/.xml`, up to 64 KiB raw
bytes) under the exact resource UUID, current resource revision, hash
and unique command. Original and superseded bytes remain in the
confirmed resource journal; the resource ID, folder, display name and
layout state are preserved. Duplicate requests cannot append again,
stale text remains in the local editor, and the latest exact inverse
restores the previous bytes/hash independently of a later rename.
The text editor does not execute imported data and ordinary project
Save continues to use its independent declaration journal. The previous
resource reader rejects journals containing the new record type rather
than treating them as empty. No implicit byte eviction or user-source
write occurs; binary/Office/PDF editing is not claimed here.

Linux NativeAcceptance:
- home-resource-edit: 1 PASS, 19.9s
  (`/tmp/confectory-native-approved-6c47f062a1f84b76b705b56ddc2d3e87/status.json`).
  Actual card PNG, name, sorting and two independent browser contexts;
  stable resource ID/hash, stale and idempotent requests, source-offline
  restart and package export of exact restored bytes.
- resource-layout: 2 PASS, 34.4s
  (`/tmp/confectory-native-approved-d50f5fca530440bcb930b47d34bb17d8/status.json`).
- resource-preview: 1 PASS, 15.9s
  (`/tmp/confectory-native-approved-6c3674d7a02b4cd6a8e117663136e95c/status.json`).
- project-home: 1 PASS, 87.7s
  (`/tmp/confectory-native-approved-1d3cb422d4cf4ec3a6afab5311e8f2d5/status.json`).

### Recovery: durable host Home cards and original-format text

The legacy Home preferences are host display state, distinct from a
project's semantic source. In addition to the no-store personal mode,
an operator can explicitly set `homeCards` to an independent private
directory in the existing Home catalog. On first saved card change,
the existing private directory/writer lease and confirmed revision
journal create a separate exact-catalog store. Reads do not create
storage. The card is native host-owned metadata (name, description,
bounded valid PNG, favorite flag), not a project open/rename grant.
A card command has an exact version and repeatable ID; stale or
different repeated input is refused without overwriting. Locked
creator slots have no shared card metadata or edit grant. Refresh
and restart expose the same shared values to independently authorized
Home sessions. Personal sorting is still browser display state.
The configuration itself and source/store paths remain untouched.
Manual favorite ordering, dynamic catalog enrollment/migration and
host native folder chooser/reveal remain separate work.

The managed text editor additionally restores the legacy text
codec semantics: UTF-8 including BOM and BOM-tagged UTF-16 LE/BE,
preserving the original encoding and established newline convention.
New records carry the normalized editor text and re-derive exact
stored bytes; the earlier content record shape still replays without
inventing input. Undo restores the exact original bytes even for a
mixed-line-ending document. The resource store and native project
journal remain independent. Old data and archive bytes consume the
existing bounded resource budget; no implicit eviction.

Latest focused tests against the final implementation:
- table-references: 1 PASS, 90.7s
  (`/tmp/confectory-native-approved-42af76c814b74490bb8bd762076c5458/status.json`).
  In addition to the two identical owner aliases, two distinct
  referenced owners commit/Undo in one atomic group each, and
  a reader's related controls remain disabled.
- home-resource-edit: 1 PASS, 20.4s
  (`/tmp/confectory-native-approved-3827aa5ef9ae4fc0b4fb9128be621f5b/status.json`).
  Actual UTF-8 mixed-line ending and UTF-16 BE BOM editing/restore,
  stale/duplicate refusal and exact package bytes; both Home server
  traces contain only their startup execve, no compiler invocation.
- home-cards: 1 PASS, 13.6s
  (`/tmp/confectory-native-approved-8603108a2a9d4cb2885a12fd22d73176/status.json`).
  Actual host-shared PNG/name/description/favorite, two browsers,
  missing/locked/unauthorized and invalid PNG refusal, exact replay,
  restart and reset without creating a project.
- resource-preview: 1 PASS, 13.5s
  (`/tmp/confectory-native-approved-485a7afa8c9143dda519466caa31531c/status.json`).
- Final code win-x64 Release cross-build: LocalWebProbe 76.9s,
  NativeAcceptance 23.0s, both zero warnings/errors. Actual Windows
  runtime is not asserted.

Prioritized next resource recovery: the existing legacy PDF preview
and bounded DOCX/XLSX content editing paths in
`examples/editor-home/ui/resource-*` and native resource layout
contract; adapt their proven validation to the confirmed managed
resource store rather than activating arbitrary archives or scripts.
Home catalog enrollment/folder chooser and host favorite order are
separate high-value local flow gaps. No new public network or external
provider integration is needed for either.

Final resource-layout/package regression: 2 PASS, 34.3s
(`/tmp/confectory-native-approved-b03eba5701014428bf6bd43aa7b0f8e0/status.json`).
Together with earlier unchanged-table instant-table (2 PASS) and
table-origin (1 PASS), the focused related-object and resource
results are retained; no latest full-cumulative pass is asserted.

Final project-home regression: 1 PASS, 92.7s
(`/tmp/confectory-native-approved-b5171a6fcaff423eb619ed46550457d6/status.json`).
Actual new/open/recent, native settings, independent window drafts,
host-approved Build/Run, Run/Stop/Logs and source-offline restart remain
working. The latest focused runs total 10 PASS lines across eight
distinct sections (including the unchanged InstantTable regressions).
No full latest cumulative suite or Windows native execution is claimed.

### Recovery: pinned PDF preview and native Office value editing

The existing authored `resource-pdf.js`, its own fixed worker and
PDF.js 4.10.38 assets, plus the original Office ZIP/DOM modules are
embedded and served by exact resource names. No browser path or
remote fetch is accepted. The PDF preview receives a copy of the
hash-verified managed bytes, renders real local canvas pages, and
disposes at a selection/window change.

The existing Word/spreadsheet DOM editors now borrow the managed
resource draft. DOCX uses text runs/paragraphs (protected fields
remain read-only). XLSX edits existing ordinary scalar cells, retains
formulas, invalidates formula caches and applies the native workbook
recalculation flags; merged/protected/array formula sheets and
structural cell creation are not admitted by the server verifier.
Only the bounded current ordinary .docx/.xlsx package may be saved;
the server independently checks the same archive part identities,
decoded budgets, CRCs, unchanged noneditable part bytes, DTD-free
XML and the allowable Word or worksheet/workbook value structure.
Macro, signed, embedded active, and external relationship packages
are refused. No archive extraction or document execution is added.
The exact resource ID/hash/version/command and previous bytes are
retained in the same managed resource journal; undo restores the
earlier exact archive. Current managed raw/total byte limits remain.

Linux NativeAcceptance managed-documents: 1 PASS, 20.1s
(`/tmp/confectory-native-approved-a7d4a2b6454a4e91a762a36cb2d9591b/status.json`).
Actual PDF.js two-page raster pixels (red/green) and closure,
Word styled paragraph with protected field, spreadsheet numerical
cell with immutable formula, stale peer refusal, exact byte inverse
and source-offline restart; original files and declaration journal
unchanged. Not full Office fidelity or native Office application
verification.

### Recovery: host folder registration and explicit resource-bound Build/Run

The bounded host-side `--inspect-home-registration` and
`--register-home-project` path uses native approved admission for an existing
selected folder; exact digest binds the old catalog bytes, new source
approval, ID, label and output locations. A new private catalog directory is
published without replacement, opening, compiling or writing the prior
project or overlay. Actual Home can then open either registered project after
host restart. The Windows PowerShell wrapper uses the same host-side arguments
and optional native FolderBrowserDialog; the Linux equivalent is the portable
CLI, not a browser-supplied path. Prior configured project stores are retained.
Existing card records remain intact in their original scope; migration of
card preferences into a modified catalog and provider/LAN catalogs are
separate operations, not implemented here.

Ordinary local-owner final-pack Build/Run may explicitly select the complete
confirmed managed resource revision, detached during the same snapshot
capture and bound to the host approval. The existing native runtime package
attachment format is reused (inert bytes by stable resource ID, exact manifest).
The default referenced-picture-only path and explicit runtime export remain
independent. The actual native sample reads the resource manifest and bytes
and returns the before/after result; a later edit before approval cannot
change the captured earlier snapshot. Build-only and restart are also
exercised. Ordinary resource edit does not compile or modify the separate
declaration journal. This does not claim runtime load/release for every native
resource type/provider, arbitrary resource graph migration or creator-enrolled
export.

Linux focused `home-registration-resources`: 1 PASS, 92.9s
(`/tmp/confectory-native-approved-6ab01df938d84ae9a935c50964ad281f/status.json`),
actual Chromium Home and native .NET Build/Run. Earlier confirmed resource
revision 1 printed `Resource:before`; revision 2 printed `Resource:after`;
Build-only attached revision 2; later editing did not change existing output.
The code was cross-built for win-x64 Release: LocalWebProbe 65.0s,
NativeAcceptance 20.6s, zero warnings/errors. Actual NTFS runtime and the
Windows dialog are not verified.

Final uninterrupted Linux focused resource group:
`dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --group=resources`
completed **12 PASS lines / 434.5s** across all ten named sections, no
skips and no remaining owned Linux child processes (29 reaped).
Evidence: `/tmp/confectory-native-approved-0bae93b5c98d44588acd65cf38ccae95/status.json`.
Includes final unauthorized and obsolete resource revision refusals, actual
resource-layout and package restore, PNG and PDF/Office preview/editing,
Home registration/Build/Run, v1 resource import, WebUI resource lookup,
runtime Export/reopen, Rig workbench, picture timeline, and native
RenderAuthoring + RunSurface pixels in independently built processes.
The latter proves retained automatic referenced-picture-only attachment,
resource retirement after a new confirmed document edit without altering
the running snapshot, and new revision restart output. No full-cumulative
suite or Windows native success is inferred from this focused group.
The final NativeAcceptance win-x64 cross-build after the added stale/permission
assertions also passed (18.9s, zero warnings/errors). Next resource boundary:
native typed runtime resource reference ownership/load-release when supported
by the existing provider contracts; live Home membership/card-scope migration
and wider Office authoring are separately bounded unfinished features.

### Recovery: native ProjectResources runtime reference lifetime

The existing project resource pack now provides an optional process-local
`Runtime` owner/load/read/release/close/snapshot contract. Explicit final
Build/Run and export add a bounded `project-resources.json` with stable IDs,
exact hash, byte size, captured revision and original native kind
(document/image/mesh/file). Display-name rename preserves original import
type. The previous WebUI descriptor and inert MIME are unchanged.
Each independent handle owns verified immutable bytes; cross-owner, wrong
type/hash, retired and tampered-resource access are rejected; close releases
all handles. This uses the built artifact only, never the editing store.
No new resource type-specific decoder, generic schema reference migration,
or GPU/audio native handle is claimed; existing exact Rig picture guards
remain independent. Normal editing and Save do not invoke this provider.

Linux Chromium and native .NET `typed-runtime-resources` 1 PASS, 88.6s
(`/tmp/confectory-native-approved-37441a0e2e56462d9dec6eb558122982/status.json`):
four actual managed resource kinds (including mesh display rename), owner
isolation, independent handles, release/close, wrong type/hash, exact native
Build/Run, relocated export, harmless changed-byte refusal, original
resource files and declaration journal unchanged. Prior first version also
passed; this final focused test includes the stable type on rename.

### Recovery: native Physics2D scene and synchronized A/B runtime

The optional authored `examples/physics-lab/experiment` uses the original
Physics2D world/body/collider/commit/Step/Snapshot/DisposeWorld contracts,
RuntimeBase ownership and the existing FrameControl/RunSurface providers.
It declares two ordinary Scene objects with typed gravity, Cartesian
initial placement, circle radius and restitution. This is an authored
sample, not a new core physics engine or mandatory game pack. It draws
actual native committed positions and contacts, independently owns each
world and advances both on the same fixed logical frame. Home can edit
the scene values through its normal confirmed field editor, explicitly
Build/Run, Pause/Step/Resume, and stop. Changing the confirmed data during
a paused runtime does not alter the earlier running revision; an explicit
new Run uses the new confirmed scene. A finite diagnostic captures native
contact events and disposes both owners. The original Physics2D scope
restrictions remain; general game scene composition/keyboard input is not
claimed by this bounded fixture.

Linux `physics-experiment` Chromium and native .NET: 1 PASS, 131.2s
(`/tmp/confectory-native-approved-eb35cf08c8b04f91bb9b3f83e6839ad5/status.json`).
Actual two world IDs, native distinct gravity movement and contact,
red/blue RunSurface pixels, shared exact Step and pause, independent case
configuration from confirmed object data and new Run, finite owner cleanup.
Trace confirmed zero compiler/project DLL/original source access during
ordinary field Save; original bytes and exactly three declaration commits.

### Recovery: approved Finder typed function Experiment A/B

The existing direct typed context contract now offers two local input
forms for the exact same selected object basis, function, provider and
signature. Both normalized values are included in one explicit host
approval tied to the confirmed snapshot/revision. Native CompileTyped
runs once, and the two cases execute the same exact typed artifact in
two separately launched local OS processes against the private
reconstruction. Each child rechecks its bounded parent-owned case
receipt, source identity and complete compilation receipt before
RunTyped; no compiler is launched per case. Results and stdout remain
separate. The project journal and unrelated local draft do not change.
The original two-argument typed RunTyped ABI is preserved.

First Linux `experiment-comparison`: 1 PASS, 77.7s
(`/tmp/confectory-native-approved-51081a0415404d8388ec5b0ce84c6a01/status.json`).
Real browser A/B inputs, exact approval and forged-case refusal,
different process IDs and actual AppDomain-state independence, one
compiled artifact, A=8/B=9, no declaration commit and draft retained.
This is one approved comparison batch, not yet a persistent compiled
session reused across subsequent request batches or the original
full game scene Experiment/keyboard/placement/export workflow.

Final code focused verification (post checkpoint code):
- Native `physics-experiment` 1 PASS, 174.0s
  (`/tmp/confectory-native-approved-b08f373fa2764577ba4de76c898dcbd1/status.json`).
  Also exercises the explicit all-resources cooperative frame child route
  with the exact empty resource revision; both native surfaces and ordinary
  Build-only remain valid. Fixed that route to apply the existing owned
  FrameControl launch environment just like the referenced-picture route.
- Native `experiment-comparison` 1 PASS, 71.3s
  (`/tmp/confectory-native-approved-7de307b106e0491fba8700ddd87de584/status.json`).
  Original RunTyped API compatibility and exact detached artifact checks
  retained. Separate OS processes isolate process-global state, **not**
  shared filesystem or other external effects of trusted authored code;
  this is not a sandbox.
- Final code win-x64 Release cross-build: LocalWebProbe 54.7s;
  NativeAcceptance 28.3s; zero warnings/errors. Actual Windows runtime
  remains unverified.
- Existing `finder-context` regression 1 PASS, 58.5s
  (`/tmp/confectory-native-approved-c615e05c7a4b4da3b00b2470c6de7312/status.json`):
  actual Finder creation, nominal compound selection/binding, normal single
  context invocation, direct Save and draft retention.
- Final `typed-runtime-resources` 1 PASS, 48.1s
  (`/tmp/confectory-native-approved-e6b21a887310486eafe8e6c87023e526/status.json`).
  The typed manifest uses a bounded 256 KiB budget (including all escaped
  display/import names); the resource byte and owner limits are unchanged.
- Existing `runtime-package` 2 PASS, 39.0s
  (`/tmp/confectory-native-approved-fd983f8dae864226ad41a3f189af00f4/status.json`).
  Native v1 resource import, restoration, existing WebUI file-backed
  lookup, independent relocatable output and exact byte refusal remain
  working with the additional typed descriptor. Final five focused
  sections total 6 PASS lines, no optional skips or retained owned
  Linux child processes. This is not the latest full-cumulative suite.
- Additional existing `home-registration-resources` regression 1 PASS,
  75.6s (`/tmp/confectory-native-approved-6f3264e2396d4d72951124eb65fc9320/status.json`):
  exact host catalog registration, actual Home open/restart, old/new
  approved independent resource revisions and stale/unauthenticated
  requests. Final total **7 PASS lines in six focused sections**,
  466.5s summed reported runtime, all successful, no optional skips
  and no remaining owned Linux children. The earlier complete resource
  group remains historical evidence at 26eed54, not a latest full run.

### Recovery: consecutive exact typed Experiment input runs

Home retains one private typed comparison cache per project/host session.
Each subsequent A/B request still captures and verifies the current
confirmed revision/source/target and exact native function/selection
basis and requires a new explicit host approval including the reuse
receipt digest. If those match, the previous exact typed artifact is
used with newly resolved approved inputs in fresh independent OS
processes. No compiler call occurs on this path. The old snapshot
baseline/journal, reconstructed source and complete artifact receipt
are rechecked; no fallback to another artifact on uncertainty. A
different basis, revision or target compiles separately. No HTTP
client can supply artifact paths or a cache receipt.
Linux actual `experiment-comparison` 1 PASS, 66.6s
(`/tmp/confectory-native-approved-2f69c023846d491bb5a435c8a4bc57da/status.json`):
first compilation 1; repeated changed and identical A/B input on same
basis uses the same artifact with compiler invocations 0, A/B result
22 independently, exact approval and unchanged source/journal/draft.

### Recovery: detached native scene Experiment

The local owner can opt in by selecting exact admitted object IDs, primitive
field names, X/Y fields, finite placement bounds and an allowed logical-key
list in the Home host catalog. The Home scene panel selects two independent
copies, including the same object twice, edits detached typed values and
coordinates locally, and sets one ordered bounded input sequence. Plan
download/reopen uses the exact admitted revision and basis. Explicit native
Run or export requires host approval of the entire normalized plan and
snapshot; no scene placement changes project source, local editor drafts
or the confirmed journal. Only an authored consumer interprets the data;
the core does not supply a game, physics, or arbitrary scene compiler.
The native Physics2D example uses two distinct pack-owned worlds,
FrameControl and RunSurface, with a common logical input sequence and
finite independently executable exported package. The exported plan is
inventoried with its exact byte hash. This is a bounded declared project
dependency closure, not arbitrary drag-and-drop game assembly or automatic
minimal pack inference. Linux actual browser `scene-experiment` 1 PASS,
93.1s, `/tmp/confectory-native-approved-29e4507de407469c9918a04e70bae66d/status.json`.
Native Windows not exercised.

### Recovery: optional Inventory / Harvest / Recipe native runtime

The independent `examples/inventory-lab` consumes the original native
contracts and uses confirmed project-defined amounts for an ordinary
fictional fruit inventory and recipe. It has no special engine behavior
and never writes editor data. In actual Home Build/Run, insufficient
inventory/atomic composite rejection preserves quantities and revision;
cooldown and elapsed-time update use Harvest, and Craft uses Inventory.
Independent inventories and successive fresh native processes have distinct
identities. Browser editing of the one confirmed plant amount changes the
next explicitly approved process, persists across host restart, and leaves
the original source unchanged. Projects without these optional dependencies
remain unchanged. Linux `runtime-inventory` 1 PASS, 104.4s
(`/tmp/confectory-native-approved-7361f999e0c0473386fccbbcccdc4c3e/status.json`).

### Recovery: native scene artifact reuse

A successful explicit finite scene Run captures the existing builder's exact
native runtime file inventory into a private snapshot-owned directory.
The next approved scene Run with the identical confirmed snapshot, target
and resource digest can use that receipt, with a freshly published runtime
copy and newly approved scene plan. It does not invoke Builder/compiler.
The host and child each check the exact scope, names, byte lengths, hashes
and private snapshot relationship. Changed cached bytes refuse execution;
an unsuccessful Run clears reuse eligibility without silently compiling or
running a different artifact. Export remains an explicit independent
Build/export and does not consume the Run reuse receipt. The cached
artifact is session-local, not a shared persistent installation.
Linux actual `scene-experiment` 1 PASS, 157.5s
(`/tmp/confectory-native-approved-81a1debe169a4188b99a086c5f58dbe5/status.json`):
changed placement reached the same native artifact, no csc/MSBuild
access observed in the Linux trace; same-size cached-byte change refused,
export/reopen and the original exact scene tests passed. Both LocalWebProbe
and NativeAcceptance win-x64 cross-build 0 errors/warnings (50.62s, 21.34s);
Windows native runtime remains unverified.

### Recovery: optional local native MultiPlay runtime

The new independent `examples/multiplay-lab` uses the original native
MultiPlay loopback TCP provider through an explicitly selected authored
room callback. Two independent TCP clients in one actual native process
send different logical inputs and observe the same authoritative runtime
room. Disconnect/rejoin preserves the position according to the sample's
explicit room policy; closing releases both clients/listener. The next
confirmed editor StepSize changes a new native room run, not the old
runtime or editor collaboration. Original source unchanged and exactly
one intentional editor journal commit. Linux actual `runtime-multiplay`
1 PASS, 48.1s
(`/tmp/confectory-native-approved-464cfc77b704463bb84f635e6212c12b/status.json`).
No Internet, separate device, or independent-client-process claim.
The next runtime priority is separate local runtime save/restore using
the existing native storage contracts; the authoring Save pack and
confirmed journal must remain independent. General live keyboard scene
capture and automatically inferred minimal experiment dependencies remain
outside this bounded recovery. The cumulative full suite and Windows
native execution have not been rerun for this revision.

### Recovery: live shared input and selected experiment dependency roots

The existing FrameControl owner now has an optional independent
single-pending-key receipt. The owner explicitly enables its bounded
logical key list; the Home scene panel and focused keyboard (no global
capture) submit only host-approved keys to that exact active scene
epoch, with independent sequence/ack checks. TakeInput at an actual
permitted frame consumes the key once; Complete acknowledges it after
actual model/presentation work. Paused input waits for Step/Resume;
disconnect/lease loss interrupts unapplied input and does not replay.
The native Physics2D authored sample dispatches each key to both
independent worlds inside the same logical frame. Ordinary Save and
project state remain untouched.

The host may additionally mark scene-selectable local object Always
roots as optional via `collectDependencies:true`. The server derives
which of those roots is omitted from A/B selection; the original
Planner remains authoritative for entry, imports, type/schema and
native relationship edges and all other Always roots. A still-reached
object or its pack is not dropped. Root choices are bound into approval
and exact artifact cache identity. This is declared dependency closure,
not inference of arbitrary reflection/C# data dependencies or project
pack migration. Host must explicitly designate truly optional roots.

Focused actual Linux Chromium `scene-experiment` PASS, 194.0s
(`/tmp/confectory-native-approved-e2cf4213256a4d9284b133bdcfbea327/status.json`):
two focused keyboard/button logical keys in paused same-frame A/B,
stale/unapproved refusal, exact native receipt, zero compile on same
selection reuse, independent optional schema pack excluded for A/A and
included for A/B, distinct selection invalidates cache. Prior scene
export/reopen and cache-tamper checks also pass. Live key pulses are not
continuous held-key streaming and are not automatically added to the
exported predeclared plan. Prior b077a11 ordinary Physics regression
PASS 188.9s (`/tmp/confectory-native-approved-69b21e85122d465cb521c08d72a31838/status.json`).

### Recovery: explicit optional RuntimeCheckpoint and Stage lifetime

Restored a bounded native application-data storage contract using the
existing FileStream.BoundedSnapshot/Commit providers. A host-selected
separate `runtimeCheckpointRoot` is disjoint from source, editor store,
and export roots. The host binds a stable project identity to the
explicit approved ordinary native Run capability; it is removed from
the isolated compiler environment and passed only into that executable.
Each logical slot is a versioned data envelope, exact hash CAS and
incremented generation. Foreign/incompatible data and stale writes are
refused. The runtime chooses the application payload; neither the
confirmed source journal nor the editor Save pack nor live Stage
handles/epochs/resources are persisted. The exact lost ABI was not
recoverable; this is a native-grammar bounded data contract, relying on
the prior FileStream local cooperative single-file replacement boundary
and not promising arbitrary concurrent writer/power-loss protection.

The optional actual Stage example creates two independent native owners,
advances native cadence, performs stop-prior transition and preserved
return, fences stale epochs, explicitly checkpoints one application
scalar, closes the owners, then restores the scalar into new owners on
later native Run. Linux actual `runtime-checkpoint` 1 PASS 352.2s,
`/tmp/confectory-native-approved-f83bb8cddf484b1b8807e67e412433a7/status.json`:
first Build no runtime initialization, three distinct runs including a
confirmed direct Save and host restarts, durable generations 1–3,
contract and stale CAS refusal, foreign checkpoint bytes retained,
original project and ordinary Save independent. Both win-x64 host and
harness builds for this source 0 warnings/errors (72.01s and 19.77s);
no native Windows claim.

Existing Stage regression on the frozen a889e61 functional source,
built and executed from a separate disposable checkout: Linux actual
Chromium `stage-interactive` PASS 190.7s
(`/tmp/confectory-native-approved-c312a145878f4ea39d7a01f14b6d6906/status.json`)
and `stage-lifecycle` PASS 128.7s
(`/tmp/confectory-native-approved-68b1f073784b42089c250d1ba6034f5d/status.json`).
The interactive test verifies exact approval, typed two-slot lifecycle,
stale epochs, observer ownership, actual fixed cadence, Finish/Stop,
changed adapter refusal and Save independence. The separate Stage
lifecycle test verifies native declaration admission and actual old pack
providers. These are focused runs, not a new full cumulative suite.

Hardened runtime checkpoint evidence: the directory's observed native
identity is bound into the approved job and checked at child startup
(Linux owner/device/inode, Windows file ID); replacement of the
configured directory after approval preparation is refused without
writing either directory. The sample now also explicitly verifies
actual fixed cadence, stopped checkpoint boundary and Close receipts,
and persists an independently owned second slot exactly once. Actual
Linux Chromium `runtime-checkpoint` PASS 407.5s
(`/tmp/confectory-native-approved-c2c853d679d944399e6156890b35d4f1/status.json`):
generations 1–3 and stable independent slot, source-overlap refusal,
directory replacement refusal, stale CAS/contract and foreign-data
refusals, ordinary Save and source independence. Native Windows
directory/file execution remains untested; same-account replacement
after child-start checks is not an adversarial sandbox guarantee.

Additional frame regression status: the actual pre-existing desktop
`frame-runtime` test in the hardened source snapshot did not complete.
It reached Pause/Step and a confirmed editor Save, then timed out
waiting for Resume ack 3/running; `/tmp/confectory-native-approved-442007f4930242a490c566fb442528a5/status.json`
(269.9s, 0 PASS). Six owned processes were reaped. The concurrent test
load was high, but no confirmed root cause or policy relaxation is
claimed. Rerun with observable exact frame receipt and isolated native
test workload before declaring that separate desktop path regression
complete.

Final enhanced scene acceptance on the latest functional source:
actual Linux Chromium `scene-experiment` PASS 224.2s
(`/tmp/confectory-native-approved-5ccc6657cb4746a8a55b4a2d8ed381bf/status.json`).
Actual shared live input receipts sequences 1,2,4,5 completed at
logical frames 18,19,50,78 respectively, including both paused Step
and ordinary running key pulses. Pending sequence 3 was explicitly
interrupted after disconnect and did not reach either native world;
stale/foreign/unauthenticated/unapproved input requests refused.
Dependency closure, exact cache reuse, no compiler access on the reuse,
export and reopen, and corrupted-cache refusal retained. The latest
functional source (including the hardened runtime checkpoint and live
input tests) also cross-builds LocalWebProbe and NativeAcceptance for
win-x64 with 0 warnings/errors (98.73s and 28.36s); verified source
comparison against the frozen cross-build checkout. Native Windows and
the full cumulative regression are not claimed; the separate desktop
Resume timeout above remains unresolved.

### UIOrder authoring, BrowserWasm export and frame command investigation

The isolated original frame-path rerun completed 1 PASS (232.3s,
`/tmp/confectory-native-approved-e85f67af57c241979a438e7a39113869/status.json`).
The earlier concurrent Resume timeout was therefore not reproduced; its
exact cause remains unproved. The new frame command boundary will
re-observe a temporarily uncertain heartbeat only **before** submitting
the explicitly clicked command, and only if the original epoch, sequence,
ack and mode still match. Rejected/uncertain commands and interrupted
outcomes remain visible in the frame panel, not lost in status polling.
There is no automatic command replay, timeout/lease relaxation or
silent state switch. Added real Resume-button stale-basis regression and
bounded receipt diagnostics.

The existing UIOrder runtime state/Compose/Hit/WindowPlacement
contracts are preserved. Added opt-in native PanelLayout and
ControlLayout schemas and a typed Activate event association. Finder's
selected UIOrder authoring projection borrows the existing canonical
object documents for direct drag/resize, numeric order and typed schema
reference controls. It captures gesture bases, retains rejected drafts,
and commits/undoes the selected dirty fields through the existing
atomic table-group journal. The actual native C# `ui-order-layout`
section passed 43.3s
(`/tmp/confectory-native-approved-bc6f0f8b81e040bd9636b24d583f527b/status.json`):
real pointer movement, shared object drafts, read-only access, peer
rebuttal with no partial commit, grouped Save and Undo, subsequent peer
deltas, source bytes and warm compiler/source-access trace. The preview
is geometry only; native shape/modal/clip/focus policy is not copied
into it. Arbitrary function dispatch, additional event signatures and
general automatic authoring of unknown layout schemas remain open.

BrowserWasm admission supports the exact registered Platform buildtarget
and exact embedded target declarations/tool/compiler/assets in the
approval digest. Home's explicit runtime export captures the confirmed
project and resource revisions, uses the existing Builder and local
installed WASM workload with no NuGet sources, and publishes a new
static bundle with byte-hash receipt; BrowserWasm ordinary Build/Run,
Stage and Scene commands are refused. Existing native export contracts
remain distinct. The exported managed resource ledger snapshot is
exact, not an inferred per-object asset-reference subset. Browser
specialized bodies are captured but not authorable in this slice.
No hosted service, public listener or arbitrary browser-provided tool
is introduced.

Cross-build from a separate frozen snapshot matching the changed code:
LocalWebProbe win-x64 94.76s and NativeAcceptance win-x64 38.06s,
0 warnings/errors; BrowserWasm target tool build 26.55s, 0 warnings/errors.
This is not native Windows execution. The browser fixture's first export
produced 589 static files (49,940,442 bytes) at project r3, but the first
standalone execution failed with a sample MainBody NullReferenceException.
The test fixture subsequently locates its embedded public linkage
catalogue via the already loaded linked assembly and adds an actual
managed-resource export check. Final focused browser/runtime and amended
frame acceptance results are recorded below.

Final BrowserWasm focused acceptance: **2 PASS, 269.9s**, actual Linux
Chromium (`/tmp/confectory-native-approved-d3570ad7d4f94f4680c88e2984db077b/status.json`).
The corrected sample used the actual native linked catalogue; Home
exported exact project r3 and resource r1, then the host/editor was
closed. A separate loopback static-only origin opened the resulting
WASM application. The rendered control at the confirmed new position
changed its real Canvas pixel from the initial colour to the red
negative-result colour on a real pointer click through UIOrder Hit and
the selected typed Module provider. Old position stayed background,
the exported managed resource was fetched byte-for-byte, native browser
owner Close succeeded, original source and editor journal remained
unchanged. This verifies a bounded actual cross-target application;
not a general dynamic event renderer, public deployment, or native
Windows WASM execution.

Amended actual desktop frame acceptance: **1 PASS, 299.7s**
(`/tmp/confectory-native-approved-646ae28f103f4956ad36a88aba5bb477/status.json`).
A deliberately stale Resume at the real button returned 409 and
remained visibly rejected over subsequent status polling, with ack 2,
paused mode and no replay. The next explicit fresh click returned
sequence 3 (pending), then reached ack 3 and running; the rest of the
native input, disconnect/reconnect, steps through closed windows,
revision-isolated Save, native close, new-revision Run and Stop passed.
The original intermittent timeout is not attributed to a proven
specific exception; the new observation/rejection handling is verified
without changing the lease or ownership policy.

After extending the focused layout acceptance with direct resize and
order Save/Undo, NativeAcceptance's separate final win-x64 build passed
in 27.96s, 0 warnings/errors. All changed non-documentation source files
were byte-compared to the matching frozen cross-build checkout. The
published Windows milestone remains pinned at 7426dc73; no remote
branch change or native Windows execution is claimed.

Final extended UIOrder test: COMPLETE: 1 PASS lines; 87.9 seconds; evidence /tmp/confectory-native-approved-8459ed8db9364d22b0f081e1b267f82f. The additional real resize gesture and order edit saved once and group Undo restored width/height/order; all peer and permission checks repeated.

### Recovery increment — workspace memo, Finder contents and local MCP Review

Restored the actual integrated Finder's explicit confirmed-content search,
using only readable existing catalog/journal targets, bounded snippets and
revision-bound pagination. Search results are invalidated on confirmed
change; local edits never enter results before Save. This is a bounded
in-memory query over admitted state, not a second on-disk project index.
Personal workspace notes use the original rich-text notes module, per
project/participant browser-local storage, tabs and cooperative Web Lock.
Another same-participant tab is read-only; note content is never sent to
the server. Shared project documents remain distinct managed resources.

The existing stdio MCP adapter now discovers an opt-in same-user local IPC
bridge in the host-owned integrated Home. Connecting alone grants no
project scope. Enrolled owner grant is explicit, read-only by default,
bounded to one project and 15 minutes; revoke and normal host shutdown
withdraw pending reviews. Staging existing typed scalar changes, a single
eligible description/existing relationship, the verified literal-return
source recipe, or native compound removal creates a proposal only.
Approval/rejection is through the actual existing Review and target-only
negotiation path; readable subject/field labels and before/after, projection
with exact source detail, and non-splittable dependency explanations
supplement raw IDs. Human Save does not acquire Review provenance.
No compiler, DLL load or source read is introduced by the actual Save or
stage/Review path. Independent grouped scalar proposals retain the
existing partial-selection contract; dependent compound changes cannot
be partially selected. No live provider, arbitrary C#/file access,
new declaration proposal or general structural dependency migration is
implemented here. Scope expiry and Windows native IPC still warrant
runtime testing; same-account host processes remain trusted.

Focused native C# actual Chromium evidence on Linux:
- `workspace-memos`: 1 PASS, 26.5 s
  (`/tmp/confectory-native-approved-785825d6640d496080b8cdad2fd380ac/status.json`).
  Confirmed values/bodies searchable, unsaved value not searchable, scoped
  source refused, updated results and restart, formatted note tabs and
  full browser-profile reopen, same identity competing tab read-only,
  separate participant storage, no memo network mutation or journal entry,
  original source bytes unchanged.
- `local-mcp-review`: 1 PASS, 122.6 s
  (`/tmp/confectory-native-approved-09695f823cce41f2a4efe5984af1c8e5/status.json`).
  Actual existing .NET stdio adapter; no access until owner grant;
  read-only and revoked writes refused; typed scalar group and target-only
  closed-draft rebuttal preserve both drafts and zero journal commits;
  subsequent approval commits exactly once. Human direct Save has no
  WorkerOrigin, source proposal includes public projection and exact
  before/after detail, native compound Review lists dependency grouping,
  existing containment removal has readable labels and confirms once.
  Reject adds no commit, revoke prevents reads, graceful shutdown removes
  owned discovery descriptor; restart restores confirmed values, not
  permission or pending proposal. Original source bytes unchanged; warm
  trace reports no compiler/process creation or original source access.
  Earlier forced-kill observer incorrectly expected normal shutdown
  descriptor cleanup; verified normal quit instead. Abrupt termination
  is not claimed to remove an obsolete discovery descriptor.

Final-tree repeat of `workspace-memos`: 1 PASS, 68.2 s
(`/tmp/confectory-native-approved-ba6093ff6afc48d38645ce26853c1fd4/status.json`).
The matching frozen source LocalWebProbe win-x64 cross-build passed
(141.83 s; zero warnings/errors). This is not a native Windows run.

Remaining frozen win-x64 cross-builds: NativeAcceptance 70.43 s and
existing Confectory.Mcp stdio adapter 11.58 s, both zero warnings/errors.
Every non-documentation changed file was byte-compared with the frozen
cross-build source. Linux and Windows cross-build success do not prove
native Windows IPC, ACL, browser or device behavior.

An additional existing `worker-source-graph` regression started
alongside the cross-build and other tests failed before source/graph
Review while waiting for the native supervision startup ('ready' or
'failed', 120 s). The retained evidence
`/tmp/confectory-native-approved-427cbab92f18494d9fbe259788cf669b/status.json`
and active compilation observed during the wait show that this was a
startup timeout, not evidence of a Review commit result. The exact
cause is not established. A focused repeat and separate existing
scalar/Finder regression were started; do not count these as passes
until their final receipts are recorded.

The additional `finder-context` regression timed out before the browser
workflow: the Home HTTP readiness observer's per-request HttpClient
timeout (2 seconds) raises TaskCanceledException, which its existing
retry loop only catches as HttpRequestException. Evidence:
`/tmp/confectory-native-approved-548fbcf868e84fb8bc23cbff412480b5/status.json`
(170.1 s including build). This is distinct from the new confirmed-content
Finder/memo scenario, which passed twice. A bounded readiness-observer
retry for transport timeout and an isolated Finder-context rerun are
still needed; no behavioral pass is inferred from this failure.

### Recovery increment — reviewed native MCP declaration and dependency closure

The previous additional Worker regressions completed successfully after
reducing concurrent builds: source/graph 1 PASS (235.2 s,
`/tmp/confectory-native-approved-b8e642b4d666486cb3ce837483c70d33/status.json`)
and scalar 1 PASS (248.6 s,
`/tmp/confectory-native-approved-6c756bd9c5b646d6a36c12aa6a3f94a0/status.json`).
The Home readiness observer now retries the actual per-request HTTP
timeout inside a 30-second total bound, stopping on owned process exit.
Worker cold-start waits for the native observable ready/failed state,
with a bounded 240-second budget instead of treating background build
work as readiness. No production startup/approval path was weakened.
The actual previously failed Finder-context section passed (112.8 s;
`/tmp/confectory-native-approved-6fc46a1d72da43128fda059209fda057/status.json`).

Three exact native MCP proposal tools reuse the existing declared plan,
namespace claims, relationship validator or existing closed group plan.
New root-owned Category/Concept plus optional eligible existing parent
is one native frame; an eligible missing use/contain relation can be
proposed; one dependency-closed removal is limited to eight actual
changes. Review shows friendly names, before/after and the complete
non-splittable dependency set. Local drafts are never populated by the
external proposal, and target-only negotiation/receipt validation use
normal engine paths. Group Undo remains a direct human group operation.

The existing immutable owner-enrollment gate excluded even explicitly
approved literal-only closed-data projects, so the initial acceptance
could not unlock that fixture. The gate now also accepts **only**
explicit `closedDataOnly` plus exact non-authored DataScope admission
and the existing owner proof. It does not infer a closed proof from
an authored project or grant arbitrary code, path, or execution access.
The original authored enrollment path is unchanged.

Actual Linux native `local-mcp-structure`: **1 PASS, 71.8s**
(`/tmp/confectory-native-approved-b7e1ae617aed4582b353874e67b00c1f/status.json`).
The standard .NET stdio adapter, wrong owner refusal without store
creation, read-only refusal, own and closed peer creation draft,
reviewed Category/Concept and direct parent in one native frame,
new containment, cycle/duplicate/stale refusal, dependency-coupled
group Review and closed peer rebut/consent, subset refusal and exact
idempotent receipt, original source bytes and warm compiler/source trace,
restart and ordinary grouped Undo, explicit actual native Build/Run
with removed/restored manifest and source all passed.
General multi-declaration creation in a single proposal, arbitrary
schema/object/contract creation, cross-pack ownership changes and
unproven authored references are not enabled by these tools.

Following the primary reviewed-structure commit, the existing direct
`semantic-group` regression passed (66.5 s,
`/tmp/confectory-native-approved-ac30232098bc490b9e580937270b2bb9/status.json`),
and `finder-context` passed again (63.3 s,
`/tmp/confectory-native-approved-31727406d3d9487fb02cffd4fd7c542f/status.json`).
The original MCP scalar/source/compound/relation test reached all five
expected confirmed frames, then timed out clicking the last Review
while status refresh was still checking the previous Review. The
helper now waits for `mcpSending=false`, the exact selection and enabled
Review button instead of treating list presence as readiness. This is
an observer synchronization fix, not removal of any assertion.

The stricter final receipt replay additionally rejects MCP provenance
on transfers, grouped restores, managed-pack declaration creation or
a combined multi-root removal: the only new native receipts are root
creation and the exact single closure previously admitted. Expanded
acceptance covers an outstanding group scope revoke and a restricted
observer. The existing Worker source/graph regression with this
implementation passed (201.2 s,
`/tmp/confectory-native-approved-a9ce7bdca20846209604853a14c2894b/status.json`),
including actual Build/Run and restart.

Matching frozen win-x64 cross-build source: LocalWebProbe 65.89 s
and NativeAcceptance 27.23 s after the stricter receipt/test changes;
Confectory.Mcp adapter 4.05 s (unchanged by that final step).
All three zero warnings/errors, all changed non-documentation files
byte-compared with the frozen build tree. No Windows native runtime
or actual Windows IPC/ACL acceptance is claimed.

Final actual focused browser repeats after synchronization and tighter
receipt checks:
- `local-mcp-review`: 1 PASS, 38.0 s
  (`/tmp/confectory-native-approved-86159d53ed4e40bda12a07a54f0a4100/status.json`).
- `local-mcp-structure`: 1 PASS, 44.9 s
  (`/tmp/confectory-native-approved-173d9a9f9e904ab9b44d1963c3f24059/status.json`).
  The expanded run observed scope revocation during real outstanding
  peer consent (all locks retired, closed-peer draft preserved, no
  frame), a new scope identity and old-scope read rejection. The
  restricted observer retained only its single allowed object and
  received no hidden proposal. One-frame removal, exact subset refusal
  and retry, restart and grouped direct Undo still passed. Warm Linux
  trace also refused compiler, original-source and project DLL access.

Additional final regression:
- Existing `worker-scalar-proposal`: 1 PASS, 153.4 s
  (`/tmp/confectory-native-approved-2ab89633c2314c4b8a2828f69512d563/status.json`),
  verifying unchanged deterministic worker provenance, direct human Save,
  independent partial selection, rebuttal, chief Augment and incident UI.
- `workspace-memos`: 1 PASS, 82.9 s
  (`/tmp/confectory-native-approved-763c39e0c43543d5946c0442930286da/status.json`),
  confirming existing Finder content and private memo isolation/reopen.
- `local-participants`: 1 PASS, 60.3 s
  (`/tmp/confectory-native-approved-cbfb657f297f4a14994fad5839db1554/status.json`),
  preserving original authored creator enrollment, scoped invitations,
  participant permission changes/reconnect/revoke and durable restart.

Eight focused sections are now confirmed for this increment:
`local-mcp-review`, `local-mcp-structure`, `semantic-group`,
`finder-context`, `worker-source-graph`, `worker-scalar-proposal`,
`workspace-memos`, `local-participants`. These are focused runs,
not a new full uninterrupted all-section regression.
The Windows trial remote remains 7426dc73; no remote publication.

### Recovery: reviewed native object reuse, atomic declaration creation, save preparation

The native MCP bridge now derives a complete exact journal plan for two
additional operations: one object using a confirmed locally authored
ProjectPack primitive schema, and one fresh concept-category + concept +
native containment (exactly eight changes). This is not general mixed
declaration creation. The object path uses the ordinary native schema
reuse command and the current schema-state version; its marker's journal
base version is separately zero. Imported/fixed/nominal/retirement-only
schemas, archived members, external packs and unproved typed contracts are
explicitly outside this MCP subset. No new schema, arbitrary source or
runtime execution capability is granted.

The fresh group requires both namespace claims and the complete
relationship; no selection of independent subparts is allowed. Only the
reviewed local-MCP native proposal can submit that command, and its
journal receipt validates the exact native plan. Both operations use the
existing owner Review, peer target-only negotiation, closed-panel local
draft collision checks, and confirmed journal publication. Direct human
Save is unchanged. The initial Linux native browser/stdio scenario
`local-mcp-creation` passed (76.1s;
`/tmp/confectory-native-approved-17dce71496634f69af9cce15d504f688/status.json`),
including wrong/missing/extra value types, stale schema state, rejected
partial approval, peer claim rebuttal, preserved independent edit,
explicit native Build/Run, restart, and human group retirement/Undo.

The existing managed proposal/submit validation and journal dispatch
methods are prepared at host readiness, without invoking a Save,
creating an entry, accessing project source/DLLs, or starting a compiler
process. This moves the expensive first-call CLR JIT work out of the
interactive Save path. Native C# performance acceptance before/after on
Linux, two untraced runs per size in reverse order (15 and 405 objects):

| Metric (ms median) | 15 before | 15 after | 405 before | 405 after |
| --- | ---: | ---: | ---: | ---: |
| First durable Save acknowledgment | 1498.8 | 70.75 | 1425.3 | 118.95 |
| Admission including host readiness | 1429.236 | 2692.697 | 2335.106 | 3530.677 |
| Explicit dispatch preparation | not measured | 1355.956 | not measured | 1382.748 |

After first-save p95 was 71.7/171 ms; warm durable medians were
10.35/8.4 ms (p95 13/23.3). Peer visible medians 158.8/140.15 ms.
Journal frame remained 226 bytes at both sizes. The entire after
performance section passed 2 PASS in 96.1s, including separate Linux
source/exec/project-DLL trace checks. Before evidence:
`/tmp/confectory-native-approved-02c3f3c6444740a9bfb8514e95894abe/integrated-performance.json`;
after evidence:
`/tmp/confectory-native-approved-40d44601ee984358b3ae9cf32f63cc54/integrated-performance.json`.
The startup cost increases by roughly 1.2–1.3 seconds; this is an
explicit latency trade-off, not free acceleration or native Windows
timing. The readiness observer permits individual HTTP transport timeout
within a bounded 30-second readiness window, not an unlimited retry.

Android audit: the actual existing Android exporter from the frozen
recovery source at 42946553 built the original EditorHome example
(`examples/editor-home/project.cpack`) into a new disposable directory.
It selected 383 implementations/contracts, 23 Android-specific
implementations, emitted 82 managed DLLs and Android application source
(min SDK 24, target SDK 36). Receipt `managedCompiled:true,
androidAppCompiled:false,apkProduced:false`. The actual generated
`Confectory.Android.csproj` build refused NETSDK1147 because the Android
workload is not installed. No emulator, Android SDK/device, APK signing or
store access was performed. The current Home confirmed-revision target
selection does not expose Android export; the previous unpublished
c02d93e5 implementation is not recovered by this audit. This is existing
native exporter evidence, not restored Home-to-Android execution.

Full regression preparation: 131 named sections in 11 validated focused
groups, including the new MCP section; see NativeAcceptance/COVERAGE.md.
The complete existing native runner is the acceptance entrypoint; optional
compiled View and BrowserWasm require the exact local verified bundle and
installed WASM workload. The newly restored increment is focused evidence,
not a claim that the old full-suite PASS count applies to this revision.

Confirmed editor checkpoint performance rechecked without changing its
authority/replay implementation: actual Linux NativeAcceptance
`confirmed-checkpoint`, **1 PASS / 146.6s**, 3,000 real scalar Saves
and 3,005 accepted prefix commits. Journal open median 239.501ms full
versus 207.819ms accelerated (13.2% lower); replay core median
234.495ms versus 198.390ms (15.4% lower). Three samples, respectively
full [214.357, 239.501, 267.433], accelerated [207.819, 199.997, 228.379]
milliseconds. These measure the journal-open segment, not entire host
startup or an unbounded history throughput guarantee. The actual
structural/index replay checks, original/authoritative bytes,
idempotent receipt, grouped Undo, independent tail, closed peer conflict,
explicit exact-current Build/Run, invalid/incomplete checkpoint full
fallback and corruption refusal all passed. No automatic history removal
or new checkpoint work in ordinary Save. Evidence:
`/tmp/confectory-native-approved-7210bfef48e54ebe947ae5e44cdb89db/checkpoint-performance.json`
and `status.json`.

Final MCP creation focused repeat after the exact retry check:
**1 PASS / 35.0s**, evidence
`/tmp/confectory-native-approved-7b3a4474c0814a27bb01833e548370c5/status.json`.
The test captures the actual second object's browser submission and
replays that exact request after confirmation (nonzero schema-state
basis); original and retry return the same marker version and confirmed
revision with no additional journal frame.

Frozen, source-matching win-x64 cross-builds (framework-dependent,
non-apphost) passed with zero warnings/errors: LocalWebProbe
166.69s, NativeAcceptance 28.49s and Confectory.Mcp 11.73s.
All changed non-documentation files were byte-compared between the
recovery tree at 90097eb and the isolated build snapshot. Native Windows
runtime/JIT latency, owner ACL, named pipe, and journal execution remain
separate acceptance, not inferred from the cross-build.

The first optional ElementView bundle preparation reached the existing
BrowserWasm target (the .NET WASM workload is installed) but its
120-second target-tool publish bound expired while other builds were
running. It produced no approved bundle. Do not count this as a compiled
View pass; retry on an otherwise idle toolchain.

Latest confirmed Linux focused regressions after the MCP creation and
Save preparation change (actual browser/adapter and native Build where
specified by each existing scenario):
- local-mcp-review: 1 PASS / 63.9s
  (`/tmp/confectory-native-approved-bfa87effeba243abbb95ba6537d40faa/status.json`).
- local-mcp-structure: 1 PASS / 128.0s
  (`/tmp/confectory-native-approved-433e3026a5b04fdb8515348204f998a1/status.json`).
- semantic-creation: 1 PASS / 38.9s
  (`/tmp/confectory-native-approved-302ec3506e5e42d8b811ed269b42a013/status.json`).
- pair-reuse: 1 PASS / 33.6s
  (`/tmp/confectory-native-approved-b3dcb67add35437f8a10450e0280ff53/status.json`).
- object-scopes: 1 PASS / 31.9s
  (`/tmp/confectory-native-approved-37e218a39711492fba1f05c8c991ebdc/status.json`).

- pack-transfer: 1 PASS / 66.7s
  (`/tmp/confectory-native-approved-34a438713f2c4c5bb48f2264d90b00e3/status.json`).
  Actual managed-pack transfer, namespace/edge proof, local draft
  rebuttal, restricted reader, one grouped Undo, offline restart and
  native Build/Run; existing transfer marker remains distinct from the
  new two-declaration creation marker.

These complement the new MCP creation repeat, performance and checkpoint
sections, not the entire recovered acceptance suite.

The raw before/after integrated timing distributions, warm syscall
counts, and checkpoint samples have also been independently retained as
Library file `Confectory-recovery-90097eb-performance-evidence.json`
(SHA256 `41fc3b463eea6972fd50790ec573e05fc704852f96ab809ad68ced28ca9a8d5e`).

The serial ElementView bundle retry completed actual BrowserWasm
compilation and exact independent verification. Local generated bundle:
`/workspace/confectory-recovery-elementview-retry-1796922745`, digest
`f42212bd11197b6b389d7e86f11cb64d52a8702f98fcd7cd18b6e2c6bc2e6c90`,
195 resources, 29,160,529 bytes; verified source fingerprint
`ccdb008a2478f5504544ff6b2b7dc9c1f6a986c7e78e2d862192345437a3dde6`.
The original concurrent timeout has not been treated as a pass; the
separate retry is the valid preparation receipt. This is a local
disposable generated artifact, not a project source change or part of
the cumulative source patch. The preparation command in COVERAGE.md
recreates it when an installed WASM toolchain is available.

With the verified bundle configured, actual Linux Chromium
`compiled-element-view` completed **2 PASS / 78.7s**:
ElementView native lifecycle and canonical local shared drafts, peer
and read-only behavior, target-only Save, restore and exact Build/Run;
plus real compiled BaseUI Grid/Stack and typed controls, local
close/restore and ordinary Save isolation. Evidence:
`/tmp/confectory-native-approved-ee231017638d486a9a847615a7e90e35/status.json`.
The warm renderer lifecycle trace again showed no server compiler,
project DLL or original source access. This is actual Linux WASM
execution, not Windows-native evidence.

Actual custom Module renderer optional coverage also passed:
`module-renderer`, **1 PASS / 137.0s**,
`/tmp/confectory-native-approved-8ce473dee8434403b9fd37983e710658/status.json`.
The local fixture actually compiled its exact approved custom provider,
rendered isolated BrowserWasm layout, used canonical composition Save,
withdrew approval and reopened with fallback after restart, then
performed the ordinary explicit native Build/Run. The same prepared
ElementView bundle remains available for the 131-section full-run
preparation. Full cumulative execution is still outstanding.

### Full recovered acceptance — initial run and diagnostic correction

Started the actual no-argument NativeAcceptance from d84f944 with the
verified ElementView bundle configured (195 resources, 29,160,529 bytes;
existing WASM SDK installed). The first uninterrupted run passed its
first 15 sections (28 PASS messages), then stopped in
`target-dependencies` after 585.6 seconds:
`/tmp/confectory-native-approved-7217b521d3744db0bdf3dee76a99ef78/status.json`.
Exact completed prefix: new-project, local-authoring-journey, integrated,
local-workspace, negotiation, group-negotiation-archive, nominal,
approved-base, legacy-authored, schema-scopes, object-scopes,
closed-lifecycle, imported-lifecycle, reference-lifetime, pair-reuse.

The malformed Windows mapping really was refused by
`ReconstructionInputs.ValidateTargets`: the existing engine diagnostic
is "Standalone project with exact supported native target mappings
required" (after BrowserWasm support), whereas the old native test
expected "existing .NET target mappings". Reproduced the actual
nonzero CLI result in the preserved disposable fixture. Corrected only
the native assertion's exact expected diagnostic, with actual exit and
stderr now included in a failed assertion. The compiler/target admission
rules were not changed. The actual diagnostic continuation starting at
target-dependencies passed that section in its original order, including
all subsequent good target Build/Run and incorrect-specific-body checks.
No original project was modified.

Added exact section START/COMPLETE and status completion list, and a
clearly labelled optional diagnostic suffix argument; the normal full
entrypoint and assertion coverage are unchanged. This allows reliable
evidence preservation during long regression investigations. A suffix
is not represented as an uninterrupted full run, and the prefix/suffix
must be attributed to the actual tested revision and any intervening
source changes.

The diagnostic suffix from target-dependencies completed that section
and function-variants, then stopped at inherited-implementations (2
PASS, 143.0s, evidence
`/tmp/confectory-native-approved-a584c117150a489ebd3db55e19a4540a/status.json`).
The preserved journal contained exactly three commits, including the
peer's newly confirmed nested body, but no compound removal. The test
had waited only for the reader to see the peer's Save before immediately
attempting another author's overlapping subtree operation. A reader
receipt does not guarantee both participating writers have consumed the
new confirmed descendant basis and cleared the prior local proposal.
The test now waits for the actual confirmed descendant on all three
pages, the submitting peer to have no dirty/pending state, and the
subsequent author's group to have no pending/incoming proposal. On
timeout it reports only relevant field version/status flags.

The next actual diagnostic run completed inherited-implementations,
including the 14 durable commits (compound removal/Undo, inherited
source and target ownership, specialization removal/restoration) and
explicit real Build/Run after source-offline restart. It also completed
nested-compound. Evidence
`/tmp/confectory-native-approved-5337301fb76b4c66a4261ae56da0b8e1/acceptance.log`.
The observed synchronization correction is entirely in the browser
acceptance harness, with unchanged production source; no assertion,
collision check or timing limit has been relaxed. The failed run's
exact pre-failure cause is not inferred beyond the missing receipt
synchronization demonstrated by this repeat.

The inherited diagnostic suffix reached native-property-lifecycle
after 31 completed sections (34 PASS messages, 1,378.1s;
`/tmp/confectory-native-approved-5337301fb76b4c66a4261ae56da0b8e1/status.json`).
It stopped at the immediate "Property removal not applied" UI assertion.
The preserved actual journal already had the successful revision-1
`$property-presence:write = "$unconnected"` commit. The native graph
projection arrives asynchronously after the individual field receipt.
The test now waits for the actual graph node to disappear on both
participants before proceeding. No engine or graph semantics changed.
The next actual suffix run completed native-property-lifecycle,
including exact graph recreation, actual Build/Run effects, rollback,
reference guards and offline restart (log
`/tmp/confectory-native-approved-4a506f6980ef47d78e3244d1cc1a7320/acceptance.log`).

The native-property-lifecycle diagnostic suffix completed 34 sections
(37 PASS messages, 1,846.2s; evidence
`/tmp/confectory-native-approved-4a506f6980ef47d78e3244d1cc1a7320/status.json`).
Among them, actual approved InstantTable native renderer, same-origin
field and shared-reference projections, Workspace3D WebGL, native
resource/document editing and 3,000-save checkpoint all passed.
Checkpoint segment in that actual run: median journal open
286.46ms full vs 178.29ms accelerated, replay core 280.27/169.01ms.

The next failure was the local-chat-transport test's polling of a
transient shared status banner for "접속 복구". The fixture now observes
the actual successful reconnect HTTP receipt (`recovered:true`),
the recovery banner's actual mutation and the prior retained generation
before reconnect, with safe status flags on timeout, rather than
depending on the banner's later text when asynchronous renderer/UI
updates can change it. The existing lease, prior-generation fencing,
draft and archive checks remain. The next actual TLS/browser suffix
completed local-chat-transport and YogiBox, including the orphan
writer-release/cancel scenario, exact attachment privacy, cold restart,
and independent project journal (evidence
`/tmp/confectory-native-approved-43937dbaad514a13ba0004edd294e451/acceptance.log`).
No change to production authentication or collaboration code.

The local-chat-transport suffix completed seven sections (7 PASS,
645.2s; `/tmp/confectory-native-approved-43937dbaad514a13ba0004edd294e451/status.json`)
before stopping in global-helper at the AI-free project's explicit
Run approval wait. Its iframe Save and exact native journal revision
had already passed. Home's independent status projection can still
show the previous revision when the iframe durable acknowledgement
arrives. The test now waits for the selected Home editor's confirmed
revision 1 and enabled Run button, with exact UI/job-state diagnostics
if approval does not arrive. The actual next suffix completed
global-helper's independent global/project conversations and AI-free
Save plus explicit Build/Run
(`/tmp/confectory-native-approved-30f00b5baa914f4cb97601852a072f50/acceptance.log`).
The existing strict stale-revision Build refusal remains unchanged;
no automatic Run retry or engine changes were added.

The global-helper diagnostic suffix reached surface-profiles after
28 complete sections (32 PASS messages including the three successful
partial surface profiles, 2,596.1s; evidence
`/tmp/confectory-native-approved-30f00b5baa914f4cb97601852a072f50/status.json`).
Actual native FrameControl Pause/Step/Resume, standalone BrowserWasm
export run in static-only Chromium, Physics2D and experiment A/B,
native inventory/Harvest/Recipe, MultiPlay, RuntimeCheckpoint and real
RunSurface/RunAudio all passed before that interruption.

QHD's frame was paused and Step acknowledged, but the observed output
returned `surface-io-unavailable` under the syscall-traced Home fixture.
The existing native output implementation has a bounded 300ms
pipe/validation deadline and fails closed on cancellation; the earlier
4K/Custom tests already run without the timing-distorting tracer.
The normal-size profile test makes no syscall assertion, so use the
same untraced real-browser/native-owner path for all six size profiles.
The original deadline, complete SHA/part/size validations, exact Step
and authority assertions remain unchanged. Dedicated ordinary Save,
frame-runtime and run-output trace tests remain intact.
The actual next suffix completed all 4 normal profiles (including
QHD 2560×1440, 19 parts) and both large profiles (4096×2160 and
8192×1080, 45 parts each), far-corner pixels, paused-size ACK, stale/
foreign/authority refusal, hide/reobserve, Stop and unchanged source/
journal. It also passed rig-workbench
(`/tmp/confectory-native-approved-082db2fdb3ff49c883142506145b9412/acceptance.log`).
This confirms the real output without the instrumentation overhead;
a hard deadline can still reject a slow observation, as designed.
No production source was changed in these regression corrections.

### Recovered 131-section Linux regression: complete segmented coverage

The surface-profiles diagnostic suffix completed 13 sections (18 PASS,
966.8s, `/tmp/confectory-native-approved-082db2fdb3ff49c883142506145b9412/status.json`)
before its final performance audit failed. The source of the failure
was confirmed in the actual trace: the audit enumerated **all** trace
files in the cumulative evidence directory, including the preceding
approved Module renderer's legitimate readonly BrowserWasm resource
opens (`module-renderer-bundle/_framework/Confectory.Browser.App.*.dll`,
184 matching lines in that earlier trace). Those are not DLL reads
from either of the performance editing/restart hosts.

The native acceptance now collects the exact four distinct trace files
returned by the two performance edit and restart cases, and retains
all zero compiler/project DLL/source assertions against those actual
processes. The next run intentionally starts at module-renderer so the
approved module resource traces are present in the **same evidence**
before the performance audit. Both sections passed: 3 PASS, 232.3s,
no optional skips, no owned children remaining
(`/tmp/confectory-native-approved-dc9f7e515ac246d5a4ecf66956bc7dec/status.json`).
The actual audit logs "four exact edit/restart traces; earlier sections
excluded", with zero source/compiler/project-DLL accesses on the
performance editing traces and unchanged journal/source proof.

Combined evidence: **131 of 131 distinct sections completed, 157 PASS
messages attributable to completed sections**, no omitted optional
sections, across the first full attempt and seven ordered diagnostic
suffix runs (one deliberately repeated module-renderer). Partial PASS
messages from an unsuccessful surface-profiles section and the repeated
module-renderer are not counted twice. Actual runner cumulative elapsed
time 8,393.1 seconds, excluding separate build failures and investigation.
All changes since d84f944 are within NativeAcceptance and documentation
only; production engine/tested source unchanged. This is complete
segmented coverage after seven acceptance-harness fixes, **not** one
uninterrupted fresh 131-section success. No Windows-native or Android
execution is claimed.

Actual BrowserWasm evidence includes the independently verified native
ElementView bundle, actual InstantTable native renderer and borrowed
reference aliases, actual ElementView and BaseUI layout/lifecycle,
standalone static-only BrowserWasm runtime export without an editor
server, and the custom isolated compiled Module renderer. The existing
FrameControl Pause/Step/Resume, all six native profile sizes, output
audio buffer, runtime checkpoint, A/B and pack Build/Run cases were
also exercised.

Latest Linux performance with the actual approved bundle configured
(two untraced samples of each fixture size; separate exact traced cases):
first durable ack 66.65/60.65ms medians for 15/405 local objects,
warm durable ack 8.65/6.85ms, admission 2,439.618/3,301.747ms,
JIT dispatch preparation 1,286.295/1,294.336ms, peer visible
159.25/159.5ms; 226-byte confirmed frames at both sizes. Raw
`integrated-performance.json` in the last evidence directory above.
The same segmented regression's 3,005-frame checkpoint proof was
286.46ms full vs 178.29ms accelerated journal-open median, all
structural/fallback assertions passed. Timing reflects this actual
synthetic Linux environment rather than a Windows runtime guarantee.

Final source-matching NativeAcceptance win-x64 framework-dependent
cross-build (7a4fa39) passed in 23.56s, zero warnings/errors; every
changed C# file byte-compared against its frozen build snapshot.
LocalWebProbe and MCP adapter remain byte-identical to the previously
win-x64-cross-built d84f944 production source. Native Windows execution
is not claimed. Full segmented evidence, exact complete section list,
original failure/retry logs and latest performance/checkpoint/ElementView
raw measurements are retained in independent Library file
`Confectory-recovery-7a4fa39-regression-131-evidence.json`, SHA256
`ff528d864f67f9123ee3688368d59c6facb07a45c5196e52b35cb20bbec015a3`.

### Recovery crosswalk: outstanding historical behavior

The current recovered runner contains 131 named sections (157 distinct
PASS messages). The historical 155-section enumeration itself has not
been recovered; neither section counts nor PASS counts establish exact
parity. Compare documented historical milestones by behavior, not by
subtracting these two totals.

- Worker hover (historical ebe56880): restored actual task-bound status
  dots underneath the Helper profile card. Each dot exposes its own
  issued Worker identity, task summary, supervisor/status and admitted
  semantic target locations; opening an unrelated window is not work.
  Actual Linux Chromium `helper-workspace`: 1 PASS / 130.6s, two
  simultaneous distinct targets (including an unopened target).
- Android target (historical c02d93e5): native exporter exists; Home
  connection and exact approved target receipt must be verified. No
  Android SDK/workload or native device result can be inferred.
- Multi-pack composite reference transfer (historical 9dc6a032 through
  18f975de): current single-declaration transfer proof is narrower than
  historical claims. Extend only verified dependency closures, keeping
  opaque authored code and unknown ABI edges out of automatic migration.

Android Home restoration: native exporter is captured by exact approved
tool hashes only for a project declaring the existing Android target
contract. Home offers explicit Android Source Export (not Run/Build),
host approval of the exact confirmed data/resource revision, actual
existing Android exporter managed compilation and fresh published
source package with per-file SHA-256. Current profile refuses a nonempty
managed resource snapshot; no APK/AAB, no SDK installation, signing or
device run. Linux actual Chromium `android-source-export`: 1 PASS,
94.7s; Android-specific body selected, confirmed managed DLL string
marker present and unsaved marker absent, source bytes and local draft
preserved, wrong approval and unsupported Run/Build refused, restart
confirmed. Native Android app and native Windows execution remain
unverified. Existing Android target tool source unchanged.

Composite pack transfer restoration (bounded semantic closure): an
explicit newly authored Category + its one direct Concept member can
move together from ProjectPack into an already authorized managed
dependency pack. Both namespace-qualified identities, their current
descriptions and the exact internal containment/use edges are mapped
in one existing confirmed frame, including incoming root-pack use
edges. A reverse dependency, other child, external containment,
captured/opaque dependency, stale/claimed destination or unknown
scope still refuses the entire request. The original author can Undo
the exact group in one frame only while all destination metadata and
edges are unchanged. No per-declaration partial save, no ordinary
source/compile access, and no deletion permission enlargement.
Native reconstructed manifest/relations use the actual destination
pack, not a new graph representation. Actual Linux Chromium
`pack-group-transfer`: 1 PASS / 79.6s; two peers, unopened/closed
child draft rebut, pre-approval target-only notices, independent
object value, offline restart, exact group inverse and native
Build/Run of both revisions; source bytes equal. This is not yet the
historically reported arbitrary Schema/Object/Information/Kind/Module
transfer: typed values, public ABI, inherited dependencies, arbitrary
multi-pack chains and larger native closures remain explicit gaps.

#### Remaining recovered-versus-historical scope

The current dispatch is 133 named sections, not a reconstructed list of
all 155 older names. The older 155 enumeration was not located in the
available Git/data or Library comparison; historical work reports
remain supporting scope, not present implementation. In priority order:

1. **Multi-pack typed reference closure:** continue from the exact
   Category/Concept group to existing captured and dynamic Schema,
   Object, Information, Kind and Module reference migration only when
   all nominal type identities, instance values, provider contracts,
   incoming/outgoing dependencies and the entire inverse are proven.
   The present two-member transfer is one-shot; larger/multi-owner
   closures and repeated transfer cycles are not enabled.
2. **Native dependency-coupled authoring:** reconcile the existing
   bounded mixed structural/contract plans with arbitrary safe
   inherited declaration and call-site changes. Retain refusal of
   unknown C# references, stable compound paths and non-positional
   array identities; never infer a type conversion.
3. **Platform/editor/runtime breadth:** actual Android package and
   managed asset loading remain beyond current Home source export;
   v821 exact pixel fidelity and native Windows runtime/fault
   acceptance remain unverified at recovery HEAD. Do not activate
   device, account, signing or public distribution routes as a shortcut.
   The current installed .NET workload list contains wasm-tools only;
   adb, emulator, sdkmanager and ANDROID_HOME SDK directory are absent.
4. **Broader collaboration/integration:** retain owner-scoped local
   work and explicit Worker review; actual independent LAN/native
   multi-party host lifecycle, provider/account and external service
   integration remain separate authorization and verification gates.

Do not regress the existing documented 131-section segmented results,
the prior actual optional WASM run, or the new narrower proofs when
expanding these gates.

#### Focused final follow-up evidence

Production source after 2de01e4 did not change during these additional
acceptance assertions. Actual Linux Chromium/native Builder tests,
including the existing WASM workload (no optional skips):

| Section | PASS lines | Elapsed (s) |
| --- | ---: | ---: |
| pack-group-transfer | 1 | 79.6 |
| pack-transfer | 1 | 152.3 |
| semantic-group | 1 | 62.6 |
| local-mcp-creation | 1 | 34.4 |
| home-runtime-export | 1 | 39.6 |
| helper-workspace | 1 | 70.9 |
| target-dependencies | 1 | 47.3 |
| browser-runtime-export | 2 | 208.3 |
| android-source-export (final expanded asset guard) | 1 | 55.0 |

9 named focused sections, 10 PASS messages, all successful, no
remaining owned Linux processes. In the final Android test a confirmed
nonempty managed asset revision was explicitly approved but export
failed without publishing another directory, preserving the prior
package and exact journal. The BrowserWasm section actually ran the
independent static-only Chromium application, including its typed
Module event provider and surface input, not merely a cross-build.
The 131-section complete segmented baseline is prior evidence; the
current 133-section whole suite has not been rerun.

Source-matching win-x64 Release framework-dependent cross-build:
LocalWebProbe 91.01s; final NativeAcceptance 25.63s; zero warnings and
errors, all 15 changed .cs/.csproj/.html files byte-compared with
the frozen build source. Native Windows runtime was not available.
Original checkout unchanged; remote Windows test milestone remains
7426dc73b1af5193a6b206230623b4d71fd3ad8f, no push.

### Recovery: captured typed reference-closure pack transfer

The explicit typed reference-closure command now uses the existing
confirmed group proposal / journal / author-only inverse path for an
admission-proven connected native component of Schema, Object,
Information (native compound schema), Kind (native enum), and Module.
The exact closure is captured once using native parser references,
including compound field type IDs, reference fields and instance
values, Module inclusion/provider dependencies, and incoming/outgoing
reference proof. Old source/structure edits invalidate the proof;
unrecognized metadata, opaque bodies, generated nominal references,
inheritance, destination collisions, missing/reverse pack dependencies,
external consumers and unproved CLR signatures are refused. The
ordinary Save path neither scans project files nor invokes the
compiler. The journal stores exact group ownership decisions, not
arbitrary source, paths or copied whole files.

Explicit reconstruction first verifies the ordinary confirmed values
and source on their stable original handles, then relocates only the
proven declarations in the private Build workspace. Actual parser
verification checks all field kinds/cardinalities/types, nested values,
native references, metadata and Module require/default contracts,
including remapped project always-roots. Existing registry validation
and Builder follow that relocation. Actual native namespace IDs and
owner packs are visible as read-only destination projections. Undo
from the original or destination root uses the one archived author
and exact group frame, with no separate writable duplicate. Original
files stay immutable. This deliberately does not enable general
dynamic type migration, inherited or public ABI changes, arbitrary
multi-owner closure, or writable destination aliases. During an active
relocation only independent captured primitive scalar changes (outside
the component) are admitted; unproved structural/source changes remain
blocked until the exact inverse. This is a conservative local
restoration boundary, not the full historical arbitrary typed scope.

The preceding 133-section recovery becomes 134 named acceptance
sections with `typed-pack-transfer`; historical 155-section names are
still unavailable. The full merged suite has not been rerun.

Actual final typed-pack-transfer section (product b588bfd): Linux
Chromium, 1 PASS / 135.1s, six captured declarations including two
mutually referencing objects. It covers a confirmed pre-transfer
primitive change, exact stale basis, destination collision/inherited
type refusal, closed peer draft preserved through rebuttal, one-frame
relocation, per-file/source isolation, source-offline restart, actual
compiled public linkage with remapped compound/Kind/reference fields
and unchanged Kind numbers 12/23, native module compile and invocation
returning 8 in both relocated and restored revisions, exact author-only
Undo directly from the destination schema, and later confirmed source
change disabling stale closure proof on replay. The preceding
intermediate writer group test found an old single-target test
assertion and a removed-alias event filter; both were corrected and
the actual end-to-end final section passed.

Final win-x64 framework-dependent Release cross-builds: LocalWebProbe
71.58s and NativeAcceptance 26.68s, warning/error counts 0/0. All ten
changed .cs/.html files byte-compared against the frozen build inputs.
Native Windows execution is not claimed.

Final same-product focused regression after the destination Undo and
portable filename proof (6 sections, 6 PASS, no optional skips,
all owned Linux processes reaped):

| Section | Elapsed (s) |
| --- | ---: |
| typed-pack-transfer | 135.1 |
| pack-group-transfer | 44.2 |
| pack-transfer | 65.3 |
| managed-declarations | 106.5 |
| managed-schema-migration | 61.0 |
| native-declaration-groups | 52.8 |

Existing same-pack authoring, Category/Concept transfer/inverse,
schema consumer evolution, mixed native grouped deletion/restore
and exact checkpoint inverse remain green. No latest uninterrupted
134-section full run or native Windows execution is claimed.
Verified source, tests, and documentation stay solely in
`recovery/local`; remote `work/current` remains the user's pinned
7426dc73 test version and the original checkout is untouched.

### Recovery: continued type-closure authoring and current owner editing

The captured typed transfer receipt is now replayed as the authoritative
Build plan; reconstruction does not attempt to re-admit dynamic
declarations from an old source inventory. The original journal targets
remain stable and the editor presents the current destination namespace.
A direct scalar/Kind/internal object reference edit is a single normal
confirmed delta. The current ownership revision is required for moved
proposals; stale epochs, missing epoch, unauthorized readers, archived
source writes and references outside the verified component are refused.
Only native type-compatible reference choices within the moved component
are projected. Clients resolve canonical target-only events to local
destination drafts; a closed destination draft can rebut grouped Undo.
Undo retains the latest confirmed value and restores the original owner
and native identity. No duplicate scalar record or user self-review.

Full captured same-kind inheritance closure (Schema and Object with
parent, inherited value and typed consumer reference) is supported when
all exact parent/consumer/reference edges move together. The actual
Builder validates remapped IDs and prototype values; unproved public
CLR ABI or external parent/consumer still prevents migration.

Exact human primitive schema/object creation and subsequent new consumers
are incrementally admitted from the existing validated creation receipts.
The resulting root-owned schema and its consumers move as one component,
and a stale preflight from before a new consumer is refused. Repeated
move/Undo is supported in this narrow receipt model. No general dynamic
nominal/compound/Module graph transfer, schema field structural
mutation on relocated declarations or arbitrary inherited override
editing is enabled. Next structural work should extend the positive
receipt index for exact schema evolution and dynamic nominal
declarations, then dependency-coupled mixed edits; no source guessing.

Final focused Linux Chromium `typed-pack-transfer`: 1 PASS, 167.4s,
source-offline restart and actual native Build/Run before and after
moves, restored reference and Kind values, inherited component, fresh
schema with two consumers, repeat move/Undo, stale old ownership epoch,
closed draft rebut, external reference refused, one frame per Save/group,
and traced ordinary Save without original reads or compilation. Final
win-x64 framework-dependent Release cross-builds (frozen byte-matching
source): LocalWebProbe 61.15s, NativeAcceptance 26.20s, zero warnings
and errors. Native Windows execution and full 134-section rerun are not
claimed. Existing remote Windows test milestone remains 7426dc73.

Focused final regression of 66a5846 (same product, nine named sections,
nine PASS, no optional skips; all owned Linux processes reaped):

| Section | Elapsed (s) |
| --- | ---: |
| typed-pack-transfer | 167.4 |
| pack-group-transfer | 101.4 |
| pack-transfer | 62.7 |
| managed-declarations | 43.7 |
| managed-schema-migration | 58.3 |
| native-declaration-groups | 51.4 |
| active-schema-inheritance | 47.6 |
| pair-reuse | 30.9 |
| private-draft-recovery | 36.3 |

The next verified increment keeps the closed dynamic component eligible
after an exact shared primitive field addition. The existing validated
schema-evolution receipt already enumerates every affected consumer and
its explicit initial value. The typed transfer observer checks the
exact marker, schema-state and consumer field target set, updates only
the indexed dynamic component, and reuses the ordinary native
schema/object source formatter for its inspection projection. The
current values still come from the journal. No full inventory scan,
compile or source read during ordinary Save. Browser test adds a bool
to a schema with two confirmed consumers, edits one before relocation,
edits the other after relocation, verifies both in the actual compiled
catalog and both after the exact group Undo, and repeats the move/Undo.
A stale tester form before peer schema publication was diagnosed and
the test now waits for the current confirmed consumer count. Final
Linux Chromium `typed-pack-transfer`: 1 PASS / 118.9s with source-offline
restart, Build/Run, and no optional skips.

Still not supported by the positive proof: structural schema changes
while a move is active, arbitrary dynamic nominal/compound/Module
reference graphs, field rename/remove migration, multi-owner closure
and unproved public ABI/source refactors. These are not implicitly
converted. Next: extend receipt proof to exact nominal definitions and
safe structural field lifecycle, then general mixed dependency edits.

Final growth product 21806ad, seven focused named sections, seven PASS,
no optional skips, zero owned Linux processes remaining:

| Section | Elapsed (s) |
| --- | ---: |
| typed-pack-transfer | 118.9 |
| managed-declarations | 111.8 |
| pair-reuse | 35.3 |
| managed-schema-migration | 63.9 |
| native-declaration-groups | 50.5 |
| pack-group-transfer | 41.4 |
| private-draft-recovery | 42.0 |

Final byte-matching win-x64 framework-dependent Release cross-build:
LocalWebProbe 65.42s; NativeAcceptance 32.43s, both 0 warnings/errors.
This is not a native Windows runtime test or a new full 134-section
run. Native Windows test pin 7426dc73 remains unchanged; all recovered
source and evidence are in the local branch with independently saved
cumulative Git patches.

### Recovery: dynamic nominal typed reference closure

The positive receipt index now admits freshly authored Kind and
Information/Module declarations from the existing validated authoring
engines, and parses the same native format used by explicit reconstruction.
New schema/object pairs and exact standalone-schema reuse may contain
native compound, enum and reference fields. A verified first Module
attachment adds its actual native edge. The index stores only the newly
confirmed component's dependencies and updates its bounded graph; there
is no project inventory/source scan or compilation during Save. Outbound
provider contracts must have primitive signatures and remain available
from the selected destination's exact admitted dependency version.
Unknown/captured-root consumers, public ABI references, opaque source,
external unapproved dependencies and arbitrary structural changes still
invalidate the proof.

Linux Chromium typed-pack-transfer passed in 145.9s including a new
seven-declaration component (dynamic Kind, compound Information,
Module, owning Information/object, reference schema/object), moved
scalar Save, source-offline replay, exact grouped Undo, actual compiled
public catalog and module runtime dispatch returning 8 on both sides.
Nominal transport fields are reconstructed from their canonical journal
values; the moved editor currently exposes proven direct primitive
fields, not arbitrary nominal body/path mutation.

Final 09e62fa focused nominal transfer regression: six named sections,
six PASS, no optional skips; typed-pack-transfer 145.9s,
nominal-authoring 122.3s, contract-authoring 81.6s,
managed-declarations 40.1s, pair-reuse 29.3s, pack-group-transfer 38.5s.
Frozen win-x64 LocalWebProbe 88.01s and NativeAcceptance 28.19s, 0
warnings/errors; not native Windows execution.

### Recovery: field lifecycle during typed ownership transfer

An isolated, journal-created primitive schema and its exact direct
consumers can now continue native field editing while moved. No second
schema or data model is introduced. The existing object/schema form
projects the actual destination ID and ownership revision while retaining
the canonical journal marker. The server requires that exact ownership
epoch, full write scope and complete native field plan; ordinary source
IDs are not independent writable copies. The journal validator
independently checks the same bounded positive lifecycle receipt; only
add, rename, remove and archive restore of int/bool/string fields on
all known direct consumers qualify. The retained target budget is
checked so a moved component's ownership Undo does not become too large.
The proof is unavailable for externally used, nominal/compound or
module-connected schema structure and unknown authored dependencies.

The client routes target-only proposal overlap to the actual moved
alias draft (including a closed panel), updates confirmed field
projections after one atomic frame, and preserves ordinary human Save
without self-review. Shared schema removal/restore uses the existing
archive, not a second history. Current source ownership and original
journal identity are distinct; Build uses the latest field contract and
values then moves native registrations. Undo restores the original owner
with those latest values, not initial bytes.

Final focused Linux Chromium typed-pack-transfer 209.6s PASS: actual
moved field addition, stale ownership/no permission refusal, open and
closed peer draft rebut before rename with no submit, subsequent exact
rename, edit/latest value, remove/actual compiled absence, source-offline
restart while still moved, archive restore, reverse rename, Build/Run
and ownership Undo, followed by the seven-declaration dynamic nominal
and Module component and repeated move. Traced Save had no source read
or compiler execution. Frozen exact win-x64 framework-dependent
LocalWebProbe 70.93s and NativeAcceptance 32.43s, 0 warnings/errors.

Next major restoration boundary: general native dependency-coupled
structural authoring beyond closed primitive schemas (e.g. connected
nominal compound contracts and mixed function/Blueprint consumer
migration). Do not infer arbitrary C# references or convert nominal ABI.

Final 7a5b5a8 product focused regression: ten named Linux Chromium
sections, ten PASS, no optional skips, all owned processes reaped:

| Section | Elapsed (s) |
| --- | ---: |
| typed-pack-transfer | 209.6 |
| nominal-authoring | 93.6 |
| contract-authoring | 87.3 |
| managed-declarations | 38.0 |
| managed-schema-migration | 56.8 |
| native-declaration-groups | 52.2 |
| closed-lifecycle | 66.6 |
| imported-lifecycle | 39.1 |
| private-draft-recovery | 39.1 |
| pack-group-transfer | 38.9 |

The current product still has 134 named harness sections; no new
uninterrupted whole-suite run or Windows native execution is claimed.
The next focused dependency-coupled candidate is the existing native
Blueprint property contract guard: it currently refuses edits to
captured RuntimeObjectContracts dependencies (including the schema),
and actual graph owner/field hashes must be migrated together with
the native declaration, not bypassed. Exact property-reference
dependency indexing and atomic graph+contract migration are required
before enabling those edits; arbitrary authored-code dependencies
remain blocked. Remote Windows test pin 7426dc73 is unchanged.

### Recovery: native Blueprint property schema evolution

The existing property dependency guard now admits a positive proof for
captured root-owned direct primitive schemas (2–16 exact local consumers,
up to eight affected native graphs and the existing 64-target consent
budget). The captured native ObjectModel dependency must match the
embedded native pack, and local authored implementations must pass the
existing closed expression proof. The regular schema lifecycle receipt
(add, rename, remove, archive restore) is the single confirmed journal
operation. Its affected-target proposal also covers the dependent native
graphs and routes; the graph descriptors and live property-node field
hashes are deterministically reconstructed from that receipt. No graph
file/source is rewritten. A live referenced field can be renamed with
the same type, but cannot be deleted. Exact lowering and route admission
are checked before durable append; graph projections and their revisions
advance only after confirmation. A closed graph's local draft may rebut.
Unrelated confirmed scalar data and the latest archived field values remain
intact. Ordinary Save does not access source files or compile.

The focused Linux Chromium section native-property-schema-migration
passed in 106.1s: add/rename/remove/restore, exact native contract
comparison, closed graph draft rebuttal, unchanged authored records,
source-offline replay, new property read insertion, nested property
rename and actual explicit native Build/Run. Subsequent unproved
structural or authored changes invalidate this bounded migration proof.
Unknown authored C# or dependency packs, inherited/nominal/compound/
reference fields and generic graph contract migrations remain blocked.
Wider proven dependency closure and re-admission after graph lifecycle
edits are the next candidate; no guess-based ABI conversion.

Final b02ee03 product focused regression: 11 named Linux Chromium
sections, 14 PASS records, no optional skips, all owned processes reaped
(954.2s sum of section runs). No uninterrupted whole-suite claim.

| Section | Elapsed (s) | PASS |
| --- | ---: | ---: |
| native-property-schema-migration | 106.1 | 1 |
| native-property-cells | 52.8 | 1 |
| native-property-lifecycle | 165.1 | 1 |
| native-property-scope | 74.9 | 1 |
| native-property-values | 64.1 | 1 |
| native-property-references | 47.1 | 1 |
| managed-schema-migration | 56.5 | 1 |
| closed-lifecycle | 58.5 | 1 |
| imported-lifecycle | 42.5 | 1 |
| typed-pack-transfer | 164.0 | 1 |
| connected-contract-migration | 122.5 | 4 |

Frozen exact b02ee03 win-x64 framework-dependent builds: LocalWebProbe
96.85s, NativeAcceptance 26.71s, LegacyDemo 9.43s, each zero warnings
and errors. Native Windows runtime remains unverified. The acceptance
catalog now contains 135 named sections. Remote Windows pin 7426dc73
remains unchanged.

### Recovery: retained native property graph lifecycle and mixed contracts

The native property schema receipt now preserves the current verified
graph, route identities, selected insertion receipts, prior values,
removal archives and the route revision history. Re-admission derives
new choices from the confirmed topology, without manufacturing new edge
identities or losing existing Undo. The existing exact lowerer checks
the candidate; target-only consent includes retained route identities.
A changed field still referenced by a stored selection/removal archive
is refused, even if its cell is currently deleted. Unrelated schema
edits can proceed after native property insertion, binding, deletion
and exact restore. The client refresh installs all related fields
before rebasing *clean* controls; dirty drafts keep their original
basis (fixes a real stale-basis regression uncovered by this test).

For admitted locally owned direct mixed schemas, the same exact
primitive int/bool/string field add/rename/remove/archive restore now
preserves the existing array, compound Information and nominal Kind
field contracts and data. The original type/consumer closure must be
complete, primitive editable targets published, dependencies and
authored bodies proven as before. Typed data changes to the exact
published fields do not invalidate this contract proof. Existing
nominal/compound identities and nested inherited Information shapes
remain immutable; a nonprimitive field removal/rename, direct schema
parent mutation, inherited owner/override mutation or ambiguous
reference/Module ABI is still refused. No automatic conversion.

Native Kind property read/set admission uses the existing generated
Information enum profile and exact canonical CLR identity. The explicit
Builder now includes selected property cell signature types in its
information contract and assembly selection, even if absent from the
public function signature. Selection observes the same graph bytes as
the native lowering; actual assembly references and their cache keys
are bound to the implementation and final link. This addresses an actual
missing graph-only Kind assembly observed in the new fixture, not a
synthetic type alias. No ordinary Save enters the Builder.

Linux Chromium new native-property-mixed-schema passed 131.8s, with
an inherited Information struct, arrays, distinct Kind, two actual
consumers, independent typed edits, primitive rename/add/remove/restore,
exact native descriptor comparisons, offline replay, actual Build/Run
(result=10, detail=7, kind=23) and no source read/compiler on Save.
The earlier extended native-property-schema-migration run passed
108.7s, covering current topology and archived receipt preservation.

#### Main user workflow recovery crosswalk (next priorities)

Compare behavior rather than historical PASS totals: the lost historical
155-section list is unavailable. The current runner has 136 named
sections; the previous 131-section segmented sweep and newer focused
evidence are not a new whole-suite claim.

- **Build a project without AI:** local-authoring-journey verifies new
  project, category/concept/schema/object, C#/Blueprint, native View,
  asset, Build/Run and package restore. Not a remaining missing workflow.
- **Edit and reuse shared data:** table-references and table-origin
  verify one-hop shared reference cell and canonical field origin;
  typed-pack-transfer verifies multi-pack ownership and typed closure.
  Recursive/reference-array projections remain narrower than a general
  relational editor.
- **Reusable Pack publication:** reusable-pack-export verifies existing
  C#/common Blueprint/primitive changes and re-registration. The
  current exporter still explicitly vetoes all Confectory.* dependencies
  and non-common Blueprint variants. Prior reported broader native
  inherited/async/property graph export (2876591d) is not represented
  by that test. Next highest-value independent user workflow is exact
  managed typed/graph pack export and independent re-registration,
  including approved native pack dependency requirements, while
  preserving no tool/binary export or arbitrary dependency installation.
- **Views and runtime:** composite-views/module-renderer and
  home-runtime-export/browser-runtime-export, scene-experiment and
  runtime-checkpoint cover the bounded recovered local workflows.
  Native arbitrary Module renderer ABI, unproved dynamic scene
  compositions and Android APK/device execution remain unverified;
  do not mark these complete from source export or cross-build.
- **Local MCP proposals:** local-mcp-creation verifies typed existing
  schema object and dependency-coupled Category/Concept group; arbitrary
  mixed typed declarations are not equivalent to that bounded review.

Final cb1fb0c product / f0ae394 harness focused regression:
13 named Linux Chromium sections, 13 PASS, no optional skips, all
owned processes reaped. The legacy native-property-lifecycle snapshot
initially sampled before graph projection after the binding ack;
the confirmed frame contained the correct alternate receiver. The
harness now explicitly waits for that receiver before snapshot/Undo,
and the complete focused section passed on retry. No engine change
was needed for this separate synchronization issue. Section runs
sum to 1272.7s; no uninterrupted whole-suite claim.

| Section | Elapsed (s) |
| --- | ---: |
| native-property-mixed-schema | 131.8 |
| native-property-schema-migration | 216.7 |
| native-property-cells | 48.7 |
| native-property-lifecycle | 67.3 |
| native-property-scope | 73.0 |
| native-property-values | 60.4 |
| native-property-references | 101.7 |
| nominal | 42.7 |
| active-schema-inheritance | 46.7 |
| managed-schema-migration | 61.2 |
| incremental-pack-build | 152.2 |
| development-function-build | 234.1 |
| development-function-invalidation | 36.1 |

Exact frozen cb1fb0c win-x64 framework-dependent LocalWebProbe 87.80s,
NativeAcceptance 28.26s and LegacyDemo 10.98s, zero warnings/errors.
Final f0ae394 harness-only update byte-compared and cross-built in
the same frozen snapshot (22.81s, zero warnings/errors). Native Windows
execution remains unverified, remote work/current stays 7426dc73.

### Recovery: native typed reusable pack and independent registration

The explicit source-only reusable export now supports the verified
native ObjectModel and RuntimeBase dependency profiles as exact
requirements (namespace/version and hashes of the original embedded
source files). The existing managed custom pack closure is still
independent of the native requirements. No engine/tool binaries,
automatic dependency installation, runtime data, project manifest or
journal is included. Other native dependency profiles are refused.
Custom pack declarations retain native IDs, reference data and bodies;
no namespace guessing or unsupported target conversion.

A registered external property Blueprint is now admitted only in the
integrated scope with an exact declared pack version, native owner
contract, canonical imports and original ObjectModel bytes. It is
read-only even in an otherwise managed pack; its contract dependencies
remain guarded by the existing property index. Same-pack positively
proven external implementation ancestry may be captured without
granting editable inherited source. Local property schema mutation
proof does not become a general external graph migration API.

The new host-only read-only verification command verifies the actual
package bytes and the independently admitted fresh consumer capture
against the explicit receipt SHA-256. Expected paths are derived from
the consumer's registered native declarations, not arbitrary receipt
paths. The original host-owned Linux/Windows source observers recheck
the selected package bytes; no import, publication, Build or Run occurs.
Legacy v1 receipts lacking native requirements remain compatible.

Actual Linux Chromium reusable-typed-pack-export passed 101.3s: two
managed custom packs, array/compound Information with inherited field,
Kind, reference and Module default, inherited implementation fallback,
external native property Blueprint, confirmed independently edited
common Blueprint and scalar data, exclusion of local unsaved draft,
ObjectModel and RuntimeBase exact requirements. A separately registered
new project verified the receipt then explicitly ran, producing
typed=10, detail=7, kind=23, graph=57, inherited=73, native=123,
module=8, and the native object reference identity. Package tampering,
same-version registered source or RuntimeBase substitution, altered
ObjectModel and wrong receipt digest were refused. Producer source and
journal stayed unchanged on export. No source export compile/run.
The historical general native dependency/async/target-specific graph
export scope is not inferred from this test; non-common Blueprint
variants, arbitrary engine profiles, resource closure and automatic
installation remain unsupported. Native Windows runtime unverified.

Final exact bc43462 focused Linux Chromium regression: 10 named sections,
10 PASS, no optional skips, all owned processes reaped. Section runs
sum to 941.0s. The source-matching frozen win-x64 framework-dependent
LocalWebProbe (96.54s) and NativeAcceptance (31.00s) both built with
zero warnings/errors. No Windows native execution or full uninterrupted
137-section suite is claimed.

| Section | Elapsed (s) |
| --- | ---: |
| reusable-typed-pack-export | 101.2 |
| reusable-pack-export | 141.8 |
| managed-declarations | 48.1 |
| imported-managed-contracts | 39.6 |
| typed-pack-transfer | 177.9 |
| inherited-implementations | 77.2 |
| native-property-schema-migration | 125.5 |
| native-property-mixed-schema | 84.7 |
| local-pack-import | 57.8 |
| local-pack-graph | 87.3 |

The registration verifier reads only the declared matching source files
and receipt; unrelated extra paths are not read, copied or executed.
Remote work/current remains pinned to 7426dc73. Next broader independent
export boundary: exact native dependency chains (e.g. native UI/runtime
pack combinations), async and target-specific Blueprint source ownership,
with independent registration tests. Do not treat read-only external
property admission as proof of unrestricted managed graph mutation.

### Recovery: native transitive dependencies and async target graph export

The exact source-only reusable pack closure now includes the original
BaseUI profile and its declared RuntimeBase dependency. Native requirements
record sorted dependency IDs, exact versions, manifest/source hashes; the
old no-dependency receipt representation remains compatible. Native source
is never copied or installed by this command. Unlisted native profiles
remain refused.

Direct external registered, exact-version implementations with distinct
common/portable/windows/linux Blueprint bodies can now be captured with
their actual target context and each graph's owned node-source records,
including the existing async acyclic completion grammar. All variants
(including inactive ones) require correct native definitions. No editable
scope is derived for a variant-rich implementation. Root-project target
graph editing, inherited target graph variants, property target variants,
unproved native dependencies and reusable asset closure remain outside
this slice. Ordinary Save and source export do not compile or run.

Actual Linux Chromium reusable-async-pack-export passed 78.2s: two
independent browsers and confirmed vs private value; exact native BaseUI
to RuntimeBase requirement and three independently owned async graph
variants; fresh independent consumers register the actual export and
verify the receipt. Explicit native Builder/Run observes common fallback,
Windows logical target and Linux target completion/continuation; actual
BaseUI AnchorPanel reports layout and fallback in the consumer. Same-version
substitution of each native requirement and stale inactive graph node
definition are refused. Original source, journal and export stay
unchanged. The Windows logical target here uses the portable compiler
on Linux; Windows native execution remains unverified.

Final exact 4562c33 focused native Linux Chromium regression:
12 named sections, 15 PASS, no optional skips and zero owned Linux
processes remaining. Total section time 1194.9s. Actual optional
custom Module BrowserWasm renderer was compiled from the deterministic
fixture with the previously approved ElementView bundle; this was not
a fallback-only acceptance. Frozen source-identical win-x64
framework-dependent LocalWebProbe (88.77s) and NativeAcceptance
(30.97s): zero warnings/errors. Native Windows execution and the
uninterrupted full current 138-section suite are not claimed.

| Section | PASS | Elapsed (s) |
| --- | ---: | ---: |
| reusable-async-pack-export | 1 | 78.2 |
| reusable-typed-pack-export | 1 | 181.5 |
| reusable-pack-export | 1 | 39.1 |
| imported-control-flow | 1 | 76.6 |
| inherited-implementations | 1 | 72.2 |
| native-property-schema-migration | 1 | 111.2 |
| ui-order-layout | 1 | 25.2 |
| frame-runtime | 1 | 218.8 |
| surface-profiles | 4 | 79.5 |
| stage-interactive | 1 | 135.1 |
| composite-views | 1 | 47.4 |
| module-renderer | 1 | 130.1 |

#### Current remaining UI/runtime and publication priorities

Do not duplicate the already recovered native UIOrder visual geometry
and Function association, shared composed View, constrained custom
Module layout, real FrameControl/RenderInput + BaseUI button input and
Pause/Step/Resume, four native RunSurface resolutions, and interactive
Stage ownership/transition/Finish separation: all passed above.

1. Target-variant Blueprint authoring is the concrete nearest editor
   gap: the new scope preserves exact target-owned sources for
   publication/build but intentionally has no writable variant graph
   identity. Introduce variant-specific semantic ownership, target-only
   conflicts and explicit Undo before enabling any graph mutations.
   Inherited and property target variants need independent proof.
2. Broader reusable pack closure: native profiles outside the exact
   ObjectModel/RuntimeBase/BaseUI set, and exact reusable asset/resource
   closure (distinct from existing project/runtime package export).
   Do not silently include or install undeclared dependencies.
3. General View/control ABI beyond the verified grid/stack layout
   contract and independent dynamic scene authoring beyond the proven
   Experiment/Stage subset. Extend only actual native contracts;
   Android APK/emulator execution remains blocked by missing workload,
   and current Windows-native cumulative verification remains pending.

The remote Windows acceptance branch is unchanged at 7426dc73; this
recovery work is local and separately backed up.

### Recovery: editable local target graphs and reusable native picture closure

Direct locally owned multi-variant Blueprint implementations now have
separate editor/journal scopes derived from the original native
implementation ID and target. Common retains the pre-existing ID.
Specialized native definitions, insertion source file locators,
descendant targets, route bindings, public projection and native
reconstruction all resolve the correct target. The function document
opens that target from the existing catalog. Native implementation IDs
and body declarations remain unmodified. Calls that would change the
shared implementation import contract are refused, not silently merged.
External variant capture from the previous milestone remains read-only;
inherited/property target variants, target-wide creation/removal, and
unproved shared contract migration remain outside this slice.

Actual Linux Chromium target-blueprint-variants passed 89.5s. Three
target scopes share the same native local node ID; Windows and Linux
independent local drafts commit, reader cannot write, actual source-free
public projection distinguishes target-specific compound. Windows
compound insertion and latest child-body edit, peer rebuttal of group
deletion, removal, source-offline restart and one group Undo preserve
latest child source and all unrelated variants. Explicit native
Build/Run observed portable common fallback, Windows logical target,
Linux target and restored compound. No Windows native result.

Reusable export now admits the exact original RenderAuthoring pack
manifest/source as another native requirement. A selected custom
native object's directly authored standalone RenderDefinitionDocument
derives the actual PNG identity/hash references. The exact resource
revision is independently approved in the existing managed resource
ledger under its host lock; the selected closure contains only
referenced PNG bytes and a receipt with identity/hash/size, no unrelated
asset, folder or producer ledger. No compiler or runtime execution.
Unknown deep render ancestry, rig-coupled pictures and conflicting
hashes are refused. The new host-only reusable resource registration
verifier requires the independently admitted consumer's exact resource
revision and compares its existing ID/hash bytes, the pack receipt
and actual package files. It never copies into or modifies the consumer.
A one-click stable-ID import UI, wider native asset kinds and rig
closure are not yet implemented; the existing import contract supports
explicit ID, whereas the ordinary chooser generates a new ID.

Actual Linux Chromium reusable-pack-pictures passed 42.1s: existing
Home resource import, exact producer revision and selection of a single
PNG despite a second unrelated asset, missing/stale receipt rejection,
independent consumer registration at a different resource revision,
same-ID bytes reimport through the existing exact native import
contract, changed package byte refusal and actual native Resolve
Build/Run of the registered declaration via public-linkage metadata.
Producer/consumer sources, stores and package unchanged by verification
and export. Native Windows and actual runtime rendering of this
exported picture are distinct further tests.

Final exact f7fc389 Linux Chromium focused regression: 11 named
sections, 11 PASS, no optional skips, zero remaining owned Linux
processes. Section times sum to 1044.1s. Exact frozen win-x64
framework-dependent LocalWebProbe (93.71s) and NativeAcceptance
(31.00s) built with zero warnings/errors. No latest whole 140-section
uninterrupted suite or Windows-native execution is claimed.

| Section | Elapsed (s) |
| --- | ---: |
| target-blueprint-variants | 89.5 |
| reusable-pack-pictures | 42.1 |
| reusable-typed-pack-export | 179.5 |
| reusable-async-pack-export | 83.2 |
| reusable-pack-export | 39.3 |
| nested-compound | 47.4 |
| native-relocation | 50.2 |
| flow-routes | 211.7 |
| public-projection | 29.3 |
| rig-picture-runtime | 217.3 |
| typed-runtime-resources | 54.6 |

The existing native Rig picture raster/RunSurface rendered frame pixels,
exact resource subset, tamper refusal and separate runtime revision
passed; this is a different proof from the new reusable PNG source
package, which verified bytes and actual Resolve metadata, not rendered
pixels. Existing native ProjectResources typed document/image/mesh/file
load/read/handle/release and isolated relocated runtime also passed.
Next: explicit stable-ID reusable import ergonomics and dependency proof
for Rig-linked render documents/other resource kinds; then inherited
or property target graph scopes as independently proven. Preserve
shared-contract boundary and avoid silently copying project-wide
resources. Remote work/current remains pinned to 7426dc73.

### Recovery: stable reusable resource imports and native Rig dependency closure

The former manual same-ID resource fixture is now a real host CLI:
`--import-reusable-native-registration-resources STORE APPROVAL PACKAGE
RECEIPT_SHA256 RESOURCE_REVISION`. This opens the same exclusive owner
store boundary as the editor and requires a fresh revision-zero
consumer with explicitly admitted exact reusable source declarations.
It derives package file paths from the native registered graph rather
than trusting receipt paths, reobserves the package, validates every
PNG hash/size and the exact current consumer resource revision before
mutation. Missing files are appended as one existing RevisionJournal
group. Same identity and identical bytes reuse existing resource names
and layout; retired/different identity, stale revision, collision or
aggregate frame/storage budget refuses the whole operation. New
multi-resource frames need the reconstructed reader. Producer names
are carried by new receipts; old v1 receipts remain importable with
ID-based names. No declaration journal or original project source writes,
compiler, runtime execution, or project-wide asset copying.

Native RigMotion source requirements now use the exact embedded
original manifest/files like RenderAuthoring. The selected custom
pack closure contains directly authored native RigDocument and
RenderDefinitionDocument values; the original resolved Rig identity
must be unique among packs reachable from the render's owning pack.
The existing Compose validator proves exact joint references, Action
meaning and ordered KeyPose picture coverage; a sibling not reachable
through that pack's actual dependencies does not qualify. Export
includes only exact referenced PNG copies and unchanged declarations.
Ambiguous/deep/opaque references and other asset types are not inferred.

Registered picture dependencies are projected once from the admitted
custom pack declarations, not reread on ordinary Save. Home opens
before import but refuses Build/Run snapshot approval until required
copies match. Confirmed external picture references protect removal
and content replacement; the exact detached resource subset is
combined with local confirmed Render references for explicit native
runtime. This conservative captured-reference protection is not
automatic migration/activation when a different pack is installed.

#### User workflow crosswalk after resource import

- Local AI-free new project/editor/build/runtime/package restore:
  already verified by local-authoring-journey and existing Home/runtime
  groups. Do not reimplement the basic editor or add game-specific state.
- Reusable source publication and asset recovery: verified typed
  declarations/Blueprint/native dependency exports, independent
  source registration and now native stable-ID resource group import.
  The most important remaining pack usability gap is host-approved
  source registration of a complete reusable typed/graph pack closure
  into an already edited project. Existing local-pack-graph imports
  only bounded native C# dependency DAGs. A browser pack picker or
  live registration must reuse the native semantic/journal ownership
  and dependency model, not silently overwrite or auto-install.
- Target Blueprint variants: direct root-owned stable scopes and
  group Undo already verified; actual whole-target graph creation/
  removal and inherited/property variants remain missing. Prioritize
  native ownership/contract proof before authoring those forms.
- Finder/InstantTable and View: existing source-pack display, shared
  one-hop reference cells, composed View and bounded native Module
  layout have actual evidence. More general multi-hop/reference-array
  projections and native renderer ABI are distinct remaining functional
  areas, not reasons to repeat one-hop price-field behavior.
- Resource coverage: Rig-linked native PNG references now have an
  exact closure. ProjectResources already has typed independent
  document/image/mesh/file run/load/read/release. Arbitrary C# resource
  references and other declared resource identity contracts require
  actual native evidence; no guessing or whole project asset export.
- Android packaging/device, actual Windows acceptance of the recovered
  cumulative branch, real LAN/external provider/collaboration remain
  separate verification or authorization gates.

Actual Linux Chromium focused proof:
`reusable-pack-pictures` 79.7s, real host same-ID import, revision-zero
consumer source capture, stale/tamper refusal without writing and
identical reimport no-op. `reusable-rig-pack` 89.6s, cross-pack Rig
and Render declarations and exact two PNG asset references, one
confirmed resource revision, collision and stale/tamper refusal, no-op
reopen, actual missing-resource Run refusal, protected deletion and
actual approved native raster + skeleton RunSurface pixels alternating
red/blue. A registered but unreachable sibling Rig was refused with
the native dependency diagnostic. Native Windows remains separately
unverified. All source and producer bytes were unchanged.

Final exact 3d43974 focused native Linux Chromium regression:
11 named sections, 12 PASS, no optional skips, zero remaining owned
Linux processes, 983.1s total section time. Exact frozen
win-x64 framework-dependent LocalWebProbe (97.14s) and
NativeAcceptance (30.68s) built with zero warnings/errors.
No whole current 141-section uninterrupted suite or Windows-native
execution is claimed.

| Section | PASS | Elapsed (s) |
| --- | ---: | ---: |
| reusable-pack-pictures | 1 | 79.7 |
| reusable-rig-pack | 1 | 89.6 |
| reusable-typed-pack-export | 1 | 195.6 |
| reusable-async-pack-export | 1 | 83.5 |
| reusable-pack-export | 1 | 39.2 |
| resource-layout | 2 | 42.7 |
| managed-documents | 1 | 25.3 |
| home-registration-resources | 1 | 81.1 |
| typed-runtime-resources | 1 | 51.9 |
| rig-picture-runtime | 1 | 209.7 |
| local-authoring-journey | 1 | 84.7 |

The actual AI-free end-to-end local project authoring/asset/Build/Run/
package restore/continued editing workflow remains verified. Next
prioritize the substantive typed/Blueprint reusable source registration
workflow in an existing edited project, including proven dependency
and stable ID closure, rather than another duplicate export scenario.
Remote work/current is unchanged at 7426dc73.

### Recovery: existing-project reusable source and resource registration

The existing operator-selected Home pack workflow now supports a
bounded exact reusable package receipt (`reusablePacks` host catalog
entry; inspect/approve-reusable-pack at the confirmed project revision).
The source closure and immutable PNG resources are one confirmed
project journal frame, not two independently committed stores.
The operator approves a local package root and exact digest; all
source paths remain bounded beneath the declared pack namespace;
canonical receipt, hashes, actual native dependency and graph
admission are checked before commit. Reobservation at approval
rejects stale bytes or a stale project revision. Existing captured
native dependencies are reused only at their original exact bytes.
Existing source/pack namespace/retired or active resource identity
collisions fail closed. One new reusable closure, <=560 KiB raw
source/asset bytes and <=900 KiB serialized registration. The separate
legacy bounded local entry pack import keeps its previous semantics.

The existing project journal stores the receipt and immutable native
source/asset bytes. Replay restores the real native registered pack
catalog and stable semantic IDs, with read-only schema/Kind/Module/
object/Function and common Blueprint visualization. Eligible external
functions reach the already-open root Blueprint call editor through
the same target-only refreshed catalog. This is not a new execution or
parallel authoring format: explicit Build materializes a private native
manifest registration then invokes the existing Builder, preserving
the original root entry, other confirmed changes, native target
selection and dependency linkage. Source approval binds the exact
confirmed registration. Original and package can be offline after
commit. A captured import asset is not a mutable resource-ledger
record, so resource journal revisions/bytes and existing unrelated
local assets stay separate. Home resource view and the exact detached
runtime snapshot include the registered identity/hash; imported
assets cannot be deleted or overwritten through local resource edits.

Actual Linux Chromium live-reusable-pack: two ordinary confirmed
edits, one host-approved reusable registration, existing closed/private
draft preservation, exact custom transitive pack and native dependency
identities, schema/Kind/Information/Module, compound/enum data, native
common Blueprint and C# functions, one PNG. Existing managed resource
journal unchanged, imported asset protected, unrelated asset excluded
from explicit Run snapshot. Stale review and changed package refuse
without commits; same registration cannot be repeated. Existing root
Blueprint invokes the newly available functions; actual native code
reports the imported declared Count, exact nominal field identity and
compound value plus support pack's function. Runtime output contains
the exact imported PNG. Reopened Home after the producer package and
consumer source are moved offline restores the graph and runs again.
The fixture preserves the native RuntimeBase.ReadDeclaredLong restriction
to own linked ProjectPack objects (not changed to read imported data);
the imported function consumes native public-linkage metadata instead.

Scope: initial local Home owner, not creator-enrolled collaboration,
not arbitrary live installer/overwrite/unregister or granting editable
external declarations. Imported whole-target graph creation/removal,
specialized read-only graph UI and wider nominal type authoring in root,
larger atomic package storage and public/package-market transport
remain unverified. Prior export/capture, source-only fresh registration
and stable-ID resource import continue independently.

Focused native acceptance on product commit `c6013b87` (Linux Chromium,
separate clean scenarios, 714.8s sum; zero unreaped processes or optional
skips):

| Section | PASS lines | seconds |
| --- | ---: | ---: |
| live-reusable-pack | 1 | 196.1 |
| local-pack-graph | 1 | 84.7 |
| pack-configuration | 1 | 80.3 |
| reusable-typed-pack-export | 1 | 81.8 |
| reusable-rig-pack | 1 | 92.9 |
| local-authoring-journey | 1 | 91.6 |
| target-blueprint-variants | 1 | 47.4 |
| resource-layout | 2 | 40.0 |

Both `LocalWebProbe` and `NativeAcceptance` Release win-x64 builds
passed from a frozen product tree (0 warnings/errors, framework-dependent
AnyCPU, UseAppHost=false). Native Windows and the complete latest
acceptance suite have not been executed for this slice. Next prioritize
the existing-project registration lifecycle beyond one closure and
native per-target read/catalog integration, with explicit dependency
checks for any removal rather than treating registration as freely
reversible. Remote work/current remains pinned at 7426dc73.

### Recovery: multiple reusable registrations and native target catalogs

Separate exact receipt targets keep each admitted closure's bytes in
its own confirmed frame. At most eight historical closure identities
are reserved; remove is an explicit owner-only current-revision
inspection/approval and a tombstone, not deletion of external content.
Legacy single-marker journals remain readable. Reactivation requires
the same exact receipt reobserved by the host; different namespace or
resource reuse remains reserved. Existing disjoint registrations are
independent. Disjoint selected custom closures must be individually
complete against captured native dependencies; cross-receipt sharing
or partial overlaps are not implicitly deduplicated/installed.

Unregister is intentionally proof-limited. The existing positive
closed-source proof is required for the original and every remaining
admitted closure; confirmed or retained references, opaque authored
source, unknown structural dependencies, pending negotiation, or
local managed Rig use block the operation. Only explicitly understood
direct value changes and independent validated native call markers can
accompany a safe unused removal. Journal
replay enforces the same confirmed dependency proof; runtime snapshots
are separate and source evidence is not deleted. The tombstone
reserves old namespace/resource identity and can be reactivated only
through a new exact host approval. No arbitrary opaque dependency
analysis or automatic migration is claimed.

Common and target-specific imported native Blueprint projections
are available via the existing function document with distinct scope
IDs. No source graph edits are granted by a read-only registration.
Active receipt catalog, call contract and immutable resource projection
are replayed from the same verified journal; Build materializes only
active closures using original native manifest and Builder contracts.
Ordinary save does not rescan the project or invoke a compiler.

#### Recovery coverage compared with post-pin historical reports

The historical 155-section enumeration and latest unpushed source
still have not been recovered. Counts cannot demonstrate parity.
Update the earlier six-family inventory against implemented and
focused-tested behavior, not prior PASS reports:

| Family | Recovered evidence (named acceptance sections) | Open boundaries |
|---|---|---|
| Home/authoritative state/pack discovery | home-cards, project-home, pack-configuration, helper-workspace, finder-context, confirmed-checkpoint, performance | Native Windows actual current snapshot; comprehensive multiple host registration lifecycle and broader pack UI/authority outside admitted scope |
| Multi-pack semantic ownership and reusable source | managed-packs, managed-declarations, imported-managed-contracts, managed-schema-migration, pack-group-transfer, typed-pack-transfer, reusable-typed-pack-export, reusable-async-pack-export, reusable-pack-pictures, reusable-rig-pack, live-reusable-pack, reusable-pack-lifecycle | Shared/overlapping closure/version migration, arbitrary ABI-dependent moves/removal, broad editable imported nominal/target declarations |
| Contracts and native graph | connected-contract-migration, native-property-mixed-schema, native-property-schema-migration, target-blueprint-variants, native-declaration-groups, active-schema-inheritance, function-evolution | Arbitrary opaque C# dependency changes, general mixed simultaneous schema/nominal/function/graph migrations and broad editable inherited target graphs beyond tested profiles |
| View and authoring | composite-views, mixed-view-groups, module-renderer, compiled-element-view, table-origin, table-references, ui-order-layout | Arbitrary native Module renderer ABI, recursive/array reference-table projections, complete v821 visual comparison and broad UI hierarchy/events beyond native supported contracts |
| Runtime/Experiment/assets and platform | local-authoring-journey, typed-runtime-resources, rig-picture-runtime, physics-experiment, scene-experiment, experiment-comparison, runtime-inventory, stage-interactive, runtime-multiplay, runtime-checkpoint, browser-runtime-export, android-source-export, managed-documents, workspace-memos | Android APK/device/emulator, general dynamic scene/pack composition, native PDF/Office beyond tested view/value profile, actual Windows runtime |
| Scoped local MCP/Helper | local-mcp-review, local-mcp-structure, local-mcp-creation, worker-source-graph, helper-workspace, public-projection | Arbitrary grouped mixed typed declarations, live providers and public Internet access remain outside current local approval |

This table is a range inventory, not a new aggregate PASS result. Historical
work that was never verified (e.g. arbitrary Module provider candidate)
does not become recovered by being mentioned. Begin the latest whole-suite
run only after the focused lifecycle entry point succeeds, retaining the
same exact source checkpoint and optional approved local WASM bundle
where available.

Focused native lifecycle passed on Linux Chromium: 1 PASS, 143.6s,
10 owned descendants reaped/zero remaining, no optional skips
(`/tmp/confectory-native-approved-46c33f41aff04aabbd1aafcf3c4f8f41/status.json`).
Actual Home transition tests cover two independent receipt targets, the
original first marker format, removal and exact re-registration, stale
inspection, previously authored scalar state, two active browser clients,
local draft of removed callback remaining selected but blocked, retained
call reference refusal and safe independent closure removal even with a
different confirmed native call. Fixes include routing removal notice
through an already authorized baseline subject before revoking access,
and parking fixed imported-contract drafts even when a mutable signature
field is absent. Actual native builds after removal omit only the removed
registry pack; portable/windows/linux explicit executable results are
11/22/33 from separate imported graph variants after the original source
and both package roots are offline. The local original, producer/store
and exported receipt files remained byte-identical.

Latest dispatcher contains 143 named acceptance sections. This focused
pass is not a new complete-suite result. The approved native Windows
remote remains pinned at 7426dc73.

#### Latest reconstructed acceptance: complete ordered coverage, two runs

Product commit `3f7f1a8179ea3a5a6eb98498e41ec44386482662` (unchanged
through both runs). The actual Linux Chromium native runner completed
**all 143 registered sections, 169 PASS lines, no optional skips**.
This is complete ordered, non-overlapping coverage, **not an
uninterrupted full run**.

- Prefix: 123 completed sections / 143 PASS, 6114.3s. Original continuous
  run survived an environment reconnection. It stopped at the first
  fixture write of physics-experiment with ENOSPC; `/tmp` was 8.8 GiB,
  100% used, with free inodes and 16 GiB available in the separate
  workspace. Exact status and acceptance log preserved; only the
  runner's disposable synthetic work subtree was removed after the
  process exited. Prefix cleanup reported 340 reaped descendants;
  final remaining-count is null because the run failed.
- Suffix: `--from-section=physics-experiment` in a new workspace-local
  TMPDIR, same product tree and approved bundle. 20 completed sections /
  26 PASS, 1645.1s; success, 67 owned descendants reaped, zero remaining.
  Actual physics/experiment, runtime, rig, View, custom Module WASM and
  performance tests completed. Exact status names concatenate to the
  dispatcher order with no duplicates/omissions.
- Both optional WASM acceptance paths actually ran: BrowserWasm
  standalone native runtime export in the prefix, compiled ElementView
  in the suffix, using the previously verified approved bundle
  `f42212bd11197b6b389d7e86f11cb64d52a8702f98fcd7cd18b6e2c6bc2e6c90`.
  Android source export ran; native APK/device remains unverified.
- Linux ordinary Save syscall audit passed (no compiler process,
  project DLL opens or original source opens after readiness). In
  the 15/405-object performance fixture, warm durable Save median
  8.25/10.3ms, first durable Save median 63.35/68.9ms, peer-visible
  median 159.95/163.9ms; journal frame 226 B in both. These are actual
  Linux sample measurements, not Windows timings.
- Frozen product win-x64 framework-dependent Release builds of
  LocalWebProbe and NativeAcceptance passed, both zero warnings/errors.
  Native Windows is not newly verified.

Total elapsed across the two regression segments: 7759.4s (includes
the prefix's failed fixture creation). The test evidence and performance
report are retained independently. For a future long Linux whole-run,
choose a fresh workspace-backed TMPDIR with enough capacity before
starting rather than reusing an accumulated /tmp. Remote work/current
remains `7426dc73b1af5193a6b206230623b4d71fd3ad8f`.

#### Home / empty reusable pack / UIOrder hierarchy recovery crosswalk

Recompare the lost Home and UIOrder user journeys against the recovered
`25595fb` tree. The original Home cards, host-selected new/existing
registration and resume, offline source-package command and restore,
ordinary authoring journey and runtime export were already present.
Do not create a second Home or source history implementation.

* **Home source package**: add the missing owner-only Home action and
  exact confirmed project/resource approval, reusing the detached
  snapshot and native package writer. The package is not a compiled
  runtime. Prepared new/existing/restored catalogs use a disjoint
  source-package directory; other catalogs opt in explicitly. The
  launcher accepts an exact package digest and fresh restore location.
  Restore is a new independent working copy, not a merge into the old
  project. The browser never chooses an arbitrary host path.
* **Reusable empty pack**: host selects a non-engine namespace at fresh
  project preparation or when forking a verified source package. An
  exact empty direct registered native pack is separately granted
  managed authoring. Normal creation still defaults to ProjectPack;
  eligible explicit alternate-owner declaration creation and reusable
  pack export reuse existing journal/Builder semantics. Live creation
  of a new writable pack in an already admitted history is not covered
  by this fresh/forked scope; read-only package registration is not a
  grant to edit every dependency.
* **UIOrder**: preserve native geometry/action editing already verified.
  Add selected-panel child hierarchy, typed new panel/control authoring
  and exact admitted provider/panel choices using the real registered
  UIOrder 0.1.0 contract. The tree is a bounded explicit current
  projection, not persistent server window state. New objects belong
  to ProjectPack, not to the immutable UIOrder pack. Grouped Save/Undo
  uses original confirmed targets and client-local drafts, not a
  separate layout file. The scope is the native panel-control hierarchy,
  not an invented recursive container or arbitrary Module event ABI.
  Existing native imported controls retain their previously admitted
  reference choices; updating those choices to newly authored targets
  beyond the fixed-native new object profile remains separate.

Implementation checkpoint `60dced09ee339f4fc5664646508c63af7574f6c4`.
Linux native C# acceptance: **14 distinct focused sections / 20 PASS
lines**, all completed, no optional scenario skipped in these runs.

| Acceptance | PASS lines | Seconds |
| --- | ---: | ---: |
| workflow (7 sections: new-project, local-authoring-journey, home-source-package, project-home, home-cards, editor-example, local-launch) | 12 | 308.2 |
| ui-order-hierarchy | 1 | 85.9 |
| ui-order-layout | 1 | 25.0 |
| home-registration-resources | 1 | 124.0 |
| managed-declarations | 1 | 82.8 |
| fixed-typed-creation | 1 | 37.9 |
| live-reusable-pack | 1 | 118.9 |
| browser-runtime-export (actual standalone BrowserWasm and Chromium input) | 2 | 225.9 |

The hierarchy acceptance includes actual peer rebuttal, both local
drafts intact, exactly four confirmed frames (two native object
creations plus grouped Save/Undo), reader replay, target-only group
metadata, and actual native runtime action result. Linux syscall
checks found no original-source, compiler or project-DLL access in
ordinary hierarchy edits. The source package run verifies duplicate
namespace/engine namespace refusal, exact digest/no overwrite,
unconfirmed draft exclusion, package and original source bytes
unchanged, an independently restored project and actual Build/Run.

Frozen source byte equality checked; Release win-x64 builds of
LocalWebProbe and NativeAcceptance completed with zero warnings/errors.
Windows execution, PowerShell runtime, and a new uninterrupted
full 145-section run are **not** claimed. Previous recovered full
coverage remains the prior 143-section prefix/suffix 169 PASS
record, rather than a new proof for this revision. Remote test
branch remained `7426dc73b1af5193a6b206230623b4d71fd3ad8f`.

#### Live writable pack registration / explicit owner crosswalk

The earlier fresh/forked empty-pack pathway and existing live read-only
reusable receipt registration are not substitutes for a new managed
authoring owner inside an already opened project. Recovered the bounded
missing flow on the same confirmed journal and native typed registry.
The local authenticated host chooses a new non-engine namespace via
Home Packs, gets an exact current-revision console inspection, and
explicitly approves. No arbitrary path or uploaded declaration enters
this owner grant. One new direct dependency and manifest are generated
in the private explicit reconstruction, with case/identity/locator
collision guards. A durable grant is replayed before its declarations
and checkpoint validation uses that same application path.

Open forms gain confirmed owner choices without resetting the normal
ProjectPack default or unrelated drafts. Existing semantic
declarations and supported native data contracts use the ordinary
managed authoring model. An alternate-owner function can be authored
as a fixed primitive unbound C# common contract; root Blueprints can
bind to the exact qualified function, including same-name functions in
different owners. Function source Save remains independent of explicit
Build. Native pack export uses the confirmed owner set instead of only
initial admission owners. Existing read-only dependency scope remains
read-only. Runtime closure is Planner-selected; registering a pack
does not force all its declarations into a runtime root set.

Next material user workflow gap: direct managed Blueprint creation and
scope-aware call/binding validation within a managed pack, followed by
native Module/provider relationships and target implementation editing
for such newly authored functions. Do not enable arbitrary cross-pack
code references, live removal/transfer of the new writable owner, or
public contract/target migration without an independent dependency and
atomic Undo proof. Creator-enrolled/LAN owner grants are also separate.

Recovery of the interrupted work succeeded from the existing checkout;
no re-creation or overwrite was needed. The interrupted 86.7 s
integration result was independently present in the saved log. The
latest safeguarded implementation and strengthened peer test were
then recompiled and verified at `361870209fc0a0bf348d69e4d74f3f99cce5b995`.

Linux native C# acceptance: **13 distinct focused sections, 21 PASS
lines**, all complete, no optional skips and no owned descendants
remaining.

| Acceptance | PASS lines | Seconds |
| --- | ---: | ---: |
| live-managed-pack | 1 | 147.7 |
| new-project | 6 | 41.3 |
| home-source-package | 1 | 83.9 |
| managed-declarations | 1 | 55.8 |
| typed-calls | 1 | 37.2 |
| function-evolution | 1 | 33.4 |
| connected-contract-migration | 4 | 127.0 |
| target-dependencies | 1 | 40.1 |
| reusable-pack-lifecycle | 1 | 108.6 |
| live-reusable-pack | 1 | 100.2 |
| local-pack-graph | 1 | 79.3 |
| pack-group-transfer | 1 | 40.7 |
| ui-order-hierarchy | 1 | 41.0 |

The new actual two-browser acceptance verified an existing dirty
object/creation form survives live owner registration; peer rebuttal
preserves both overlapping inputs and adds zero journal frames; a
subsequent unopposed save commits once; preflight and peer notices
contain target metadata only. Both qualified same-name managed
functions actually executed through the root Blueprint after
checkpoint/source-offline restart; native data declarations were
reconstructed and the approved native owner was exported. The
ordinary registration and saves caused no original-source opens,
compiler launches or project DLL access in the Linux trace. No new
forced-I/O-failure or power-loss claim is made for the owner grant.
The uncertain-outcome handler uses the existing blocked-journal
boundary and requires restart/inspection.

Frozen code byte equality verified; both Release win-x64 builds
(LocalWebProbe, NativeAcceptance) succeeded with zero warnings/errors.
Actual native Windows/PowerShell execution and the cumulative full
146-section run were not performed in this slice. Remote
`work/current` independently verified unchanged at
`7426dc73b1af5193a6b206230623b4d71fd3ad8f`.

### Recovery: direct managed Blueprint and per-owner typed call scopes

The explicit alternate owner on the existing function form can now create
a native common Blueprint as well as an unbound C# implementation. The
new Blueprint has a fixed primitive value-parameter/return contract,
native implementation and graph/node sources within its selected owner;
the registration, contract, graph and node are one confirmed group.
It does not create an implicit ProjectPack entry import. Subsequent
node and topology changes use the existing scope/index and journal.

Call candidates are captured from the already approved native manifest
inventory, then filtered by the source implementation's own namespace
and exact direct dependency edges, including nominal signature owners.
A new live owner has no implied sibling or ProjectPack dependency.
A root direct registration does not transitively authorize a dependency's
own dependencies. Active reusable receipts update the same namespace
index. The server rechecks the exact candidate on submission and replay;
canonical imports in explicit Build use the same filtered graph and verify
the exact created native owner's implementation and graph locators.
Confirmed contract notices only reach eligible readable graph scopes;
the client never publishes an unsaved call value or dirty list.

#### Next recovery priorities after this slice

This supersedes the immediate next-step text at the end of the previous
live owner milestone; it does not replace the six-family crosswalk above.
Keep the already working direct local authoring, typed transfer, shared
View/data draft, source package, experiment and runtime functions rather
than rebuilding them.

| Priority | Remaining original user workflow | Concrete next acceptance boundary |
| --- | --- | --- |
| P1 — native local authoring | Existing approved managed Blueprint topology (captured bodies remain editable under their existing authority), newly created managed Function/Blueprint Module provider relationships, common/Windows/Linux target addition/removal and inherited execution context | Two explicitly managed owners; correct owner and typed provider; exact target selection and atomic Undo; independently edited graph stays unchanged; actual native Build and no ordinary Save compilation. |
| P1 — contract and structural composition | Broader dependency-closed mixed Schema/Object/Information/Kind/Module/Function/Blueprint/View migration and shared native call-site updates | Exact typed identities and dependency proof for a group across declarations; no opaque authored C# guessing; independent edits preserved after grouped Undo and restart. |
| P1 — reusable local pack lifecycle | Safe transfer into newly granted editable owners; shared/overlapping receipt closure/version replacement and writable-owner removal | Exact native registry and reference closure, explicit owner authorization and reversible atomic migration; re-register and Build another real-format project without source mutation. |
| P2 — functional editor parity | Remaining renderer/typed table/reference and workspace operations beyond verified composed View/grid/stack ABI, one-hop table projection and native UIOrder hierarchy | Use original pack contracts only, shared canonical local draft and confirmed delta; include meaningful v821 comparison if approved reference available, not a claim of pixel equivalence. |
| P2 — runtime and platform | Broader dynamic scene/Experiment composition, native resource/document profile extensions and actual Android APK/emulator | Existing independent run and confirmed revision contracts; Android tooling absence is a blocker for actual APK execution, not simulated success. |
| P3 — verification/integration | Latest native Windows acceptance, separately authorized LAN collaboration, live providers/public integration | Preserve frozen remote Windows milestone until released; actual platform evidence separate from cross-build; no public exposure, credential access or live model calls in this local recovery. |

The next immediate implementation target is the first P1 row: extend native
managed target/implementation ownership, then captured managed topology with
the same proof. No unsupported provider, arbitrary body-scope migration,
writable target variants or live
network behavior is activated by this direct-creation change.

Actual focused results for implementation `0c70fd165b6c530f18f0405b38032d1e5636c3c8`:
Linux native C# / Chromium `managed-blueprint-dependencies` PASS (80.0 s),
`live-managed-pack` PASS (109.3 s). The managed Blueprint called a direct
function whose native implementation invoked its own dependency;
actual reconstructed execution reported `leaf=6`, `managed-result=12`.
Root and managed graph catalogs excluded non-direct/root-only calls;
the ordinary submit validation refused the substituted out-of-scope
call and retained the draft and exact store bytes. Reopening with the
original source offline retained the correct scopes. The live Home
acceptance also checked a same-owner function becoming an eligible
call in the already open graph, rejection of an overlapping node draft,
preservation of both local inputs, independent sibling choices,
checkpoint replay and managed native export. Ordinary Save traces
included no original-source opens, compiler launches or project DLL
access. Both Release win-x64 cross-builds of the exact implementation
passed with zero warnings/errors. Native Windows execution is not
claimed.

The focused regression on the same product code completed all remaining
selected sections: **11 distinct sections / 14 PASS lines** including the
two new/expanded workflows above. No optional skip and no owned Linux
descendants remained in any completed run.

| NativeAcceptance section | PASS lines | Seconds |
| --- | ---: | ---: |
| managed-blueprint-dependencies | 1 | 80.0 |
| live-managed-pack | 1 | 109.3 |
| typed-calls | 1 | 33.7 |
| function-evolution | 1 | 31.5 |
| connected-contract-migration | 4 | 124.8 |
| native-io | 1 | 78.6 |
| nominal | 1 | 39.5 |
| target-dependencies | 1 | 39.5 |
| live-reusable-pack | 1 | 107.4 |
| reusable-pack-lifecycle | 1 | 111.9 |
| target-blueprint-variants | 1 | 50.0 |

The scope-change regressions include native ref/out storage and return
bindings, distinct nominal type identity, stable connected contract edits
with grouped Undo, reusable closure activation/removal/re-registration,
and the existing separately owned target graph editing. These are
focused runs, not a new full-suite result. Windows native validation
remains the previously frozen remote milestone, not these new changes.

A final repeat of `managed-blueprint-dependencies` after correcting the
scenario's PASS wording (no product or assertion changes) completed in
34.7 s. This is a repeat, not an additional distinct section. The final
acceptance source also passed the win-x64 cross-build. Cross-build
source bytes match the final working source.

### Recovery: managed Module providers and native target implementation ownership

The next owner-specific function/editor boundary now uses the same
native declaration, target-body and confirmed graph indexes:

- New expressly managed-authoring inspections include a durable
  `ManagedTopology` capability. Its optional default is absent from old
  approval serialization; replay uses the stored capability, not the
  current host input. Data-only and earlier managed approvals do not
  silently acquire graph topology authority.
- Eligible captured managed common and existing Windows/Linux Blueprint
  bodies retain their original implementation and per-target node/edge
  identities. The ordinary cell editor performs grouped compound edits
  and Undo. Canonical new calls in eligible common graphs reconstruct
  their imports only in an exact admitted owned native implementation,
  never an arbitrary registered package. Shared imports across captured
  multi-variant graphs remain refused.
- Exact owner-relative C# specialization paths replace root-only
  discovery. Approved captured C# implementations and newly authored
  managed common C# or Blueprint functions may add, edit, remove and
  restore Windows/Linux C# bodies while keeping the common fallback and
  native contract. Original files, private drafts and Build artifacts
  remain separate.
- Managed function creation can explicitly declare a Module-scoped
  primitive function with its common C# implementation in one native
  receipt. There is no function-level public default or implicit root
  import. The typed registry registers the confirmed provider, Module
  creation and attachment use native Planner contract validation, and
  open eligible Module forms receive updated confirmed choices. Native
  target selection can use an independently authored C# specialization
  of this provider. Same-owner rules and the direct call catalog's
  dependency boundary remain enforced.

Next close the remaining P1 gaps: new native target **graph** declaration
creation/removal with a distinct per-target scope and grouped source
receipt; additional eligible implementation providers for an existing
managed scoped Module contract (including explicit provider override);
then provable managed inherited implementation context and shared native
call-contract migration. These are not replaced by the new C# target
body operation. Opaque C# dependency migration remains refused.

Compatibility was also checked using a separately compiled **actual prior
binary from `fd22ebc`**, not simulated old flags. The prior host imported
a disposable managed package with an editable node body but read-only
topology, and saved one node source. The new host resumed that confirmed
journal with original sources offline. It exposed the saved node and the
same read-only topology, without changing confirmed store bytes or
original source bytes. A fresh inspection of the same source returned
a distinct approval identity for the expanded capability. This was a
separate local native host/API smoke, not an extra NativeAcceptance PASS.

Actual verification of product implementation
`160cbc91b5a1117710461dc6515f04d3f7cfd2e7`: **11 distinct focused
NativeAcceptance sections / 11 PASS lines**, no optional skips and
zero owned Linux descendants remaining. A first managed target workflow
also passed (134.6 s); the repeated final test includes form
synchronization and is counted once below.

| NativeAcceptance section | PASS | Seconds |
| --- | ---: | ---: |
| managed-target-ownership | 1 | 192.5 |
| managed-packs | 1 | 73.3 |
| imported-managed-contracts | 1 | 41.7 |
| managed-declarations | 1 | 41.3 |
| managed-blueprint-dependencies | 1 | 34.7 |
| function-variants | 1 | 68.0 |
| inherited-implementations | 1 | 72.2 |
| target-blueprint-variants | 1 | 50.8 |
| contract-authoring | 1 | 88.0 |
| live-managed-pack | 1 | 61.7 |
| reusable-typed-pack-export | 1 | 63.9 |

In the new actual Chromium scenario, an admitted managed Windows graph
retained its exact independently edited inner cell after grouped
removal, peer rebuttal, restart and Undo; a common graph retained its
own target. Explicit native builds exercised portable, Windows and Linux
target selection on Linux; newly authored managed C# specialization of
a common Blueprint selected 31 instead of fallback 21, and a restored
captured managed C# target selected 81. The separate native Module
dispatch selected 15 on portable and 25 on Windows target using the
same fixed scoped function contract and owner. Original files remained
unchanged and normal saves did not open original sources or launch a
compiler. The captured managed common graph also acquired an exact
same-owner canonical native call and preserved group Undo.

Both Release win-x64 builds (LocalWebProbe and NativeAcceptance)
succeeded with zero warnings/errors and identical product/test source
bytes. These are Linux browser/native execution and Windows cross-build
results, not native Windows execution or a current full-suite result.
The Windows test branch remains unchanged at `7426dc73`.

### Managed target graph and provider/contract recovery continuation

The earlier P1 gap is now implemented for a bounded native contract:
newly authored managed primitive functions can create independent
Windows/Linux Blueprint bodies. A target is reserved against C# or
other graph declarations; removal changes native declaration presence
and retains every confirmed cell/connection/source in its own graph
scope. Group restoration restores the last confirmed state. The native
implementation's common and newly created active target scopes
contribute a checked canonical typed import union to explicit Build.

New managed scoped abstract functions may obtain an additional
same-owner implementation without creating a second feature or public
default. The confirmed provider is registered in the exact Module
contract/override selection and accepts eligible independent C# target
specialization. The new explicit managed ancestry admission bit uses
the existing same-owner native chain proof and is omitted from old
narrower approvals; parent/child/leaf body ownership is retained.

The connected-contract transaction supports newly authored managed
unbound C# contracts with the existing complete closed-call/body proof.
Root, same-owner managed and retained inactive newly authored native
target graph bindings are migrated atomically, including inverse
migration. A target-specialized callee, even one with an archived
specialization, stays outside this contract evolution; captured
multi-variant shared imports, arbitrary cross-owner inheritance,
captured arbitrary provider creation/deletion, broad opaque C# or
external ABI migrations remain unproved and refused. Read-only
registered packs do not gain authoring permission. Ordinary Save
continues to carry only target metadata before consent and does not
read original project files or compile.

The current native runner contains **152 distinct named sections**:
all 143 names from the previously completed ordered coverage are
retained, with nine added (home-source-package, live-managed-pack,
managed-blueprint-dependencies, managed-target-ownership,
managed-target-graph-creation, managed-additional-provider,
managed-inherited-implementations, managed-shared-calls,
ui-order-hierarchy). The Windows pin has 102 sections and all are
retained. The lost historical 155-name enumeration is still unknown;
numerical closeness is not proof of parity.

#### Latest completed regression and comparison

Product implementation `ce42bcfe9270819a07ba797fa1d79524e2d6ee44`
was held fixed across the entire latest regression. **All 152 registered
sections / 178 PASS lines / zero optional skips** have actual Linux
Chromium/native execution evidence. This is exact ordered full
coverage across segments, **not an uninterrupted successful full run**.
The concatenated section names were checked against the current
dispatcher in order with no missing or duplicated section. Total
runner elapsed time for the four disjoint coverage segments was
8803.2 s (146 min 43 s); focused retests are not counted again.

| Run | Completed sections | PASS lines | Seconds | Outcome |
| --- | ---: | ---: | ---: | --- |
| Initial full runner | 114 | 133 | 5489.8 | Stopped at old reusable-async-pack-export permission expectation |
| Diagnostic continuation from reusable-async-pack-export | 16 | 16 | 1448.1 | Stopped at BrowserWasm layout receipt synchronization |
| BrowserWasm focused rerun | 1 | 2 | 191.8 | Success |
| Diagnostic continuation from android-source-export | 21 | 27 | 1673.5 | Success, zero owned descendants remaining |
| **Ordered distinct coverage** | **152** | **178** | **8803.2** | **All registered scenarios covered** |

The first failed assertion still expected external target source
absence while explicitly granting managed authoring. Test-only commit
`2919377d17ba34814e4b255300b6d6095859ee27` now separates two
disposable admission stores: data-only owner can save scalar data but
all three native graph source proposals and reusable export are
refused; separate explicit managed-authoring enables proven target
source fields and the reader remains refused. The unchanged native
async export and independent consumer Build/Run passed (focused 85.3 s,
then continuation). No permission implementation was weakened.

The second failed synthetic journal had exactly two durable frames,
initial layout Save and inverse, not the expected third Save. The
previous test checked the peer's old 80/Minus values without first
awaiting its inverse, allowing a false confirmation before the new
write was acknowledged and teardown. Test-only commit
`364176ba35b7e1de0c6a80d86d80ec5f8e52cd18` explicitly awaits inverse
on both pages, edit readiness, new durable values on both pages and
group completion. Actual native BrowserWasm export and independent
static Chromium execution passed. The other two scenarios sharing
this harness were also retested: ui-order-layout (106.4 s) and
ui-order-hierarchy (54.3 s), both PASS. Neither correction changed
production source. The first two stopped runners reported 323 and 39
reaped owned descendants; successful continuations report zero
remaining. Failure-status remaining counts are not asserted.

All four newly added sections passed on the initial full runner as
well as focused development verification. In the actual new target
graph workflow the portable/fallback result was 21, Linux target 42,
and restored Windows variant 35 with both latest compound child
records. Additional Module provider dispatch selected 35 on portable
and 45 on Windows target, with original provider override 15. The
same-owner inherited native chain preserved body ownership and target
fallback. Shared call migration preserved portable result 34 and
restored Windows variant result 91 after the grouped inverse and
offline replay.

The two optional WASM paths really ran, not skipped: independent
BrowserWasm runtime and actual approved precompiled ElementView
(195 files, 29,159,505 bytes, manifest SHA-256
`8478a527b765abdb5486d85843e943efe57b5470f15cf7f49cc376b7105ec374`),
as well as the approved custom Module renderer in actual BrowserWasm.
Native Android source export passed; APK/device/emulator execution
was not performed.

Latest measured Linux 15/405-object sample: warm durable Save
medians 9.25/9.9 ms, first durable Save medians 72.75/69.25 ms,
peer visible 162.95/154.8 ms, warm reopen 5.9/6.1 ms and identical
226-byte journal frames. Linux tracing confirmed no original-source
opens after readiness, no compiled project DLL opens and no compiler
process during ordinary Save. Checkpoint core full/accelerated
replay 250.50/207.66 ms. These are Linux measurements, not Windows
runtime results.

Release win-x64 framework-dependent builds of LocalWebProbe (68.36 s)
and the final NativeAcceptance (47.22 s) succeeded with zero warnings
or errors, and all changed product/test sources match the cross-build
copy byte for byte. Native Windows execution on these changes has not
been performed. The original checkout is untouched; remote
`work/current` remains at
`7426dc73b1af5193a6b206230623b4d71fd3ad8f`.

Compared with the 143-section/169-PASS prior recovered coverage,
all original named scenarios are retained and nine added. Compared
with the historical reported 178 PASS, the count now matches but
the lost historical 155-section names/source remain unavailable, and
this is **not** proof that all pre-interruption features were restored.
Next high-value P1 boundaries: broader exact dependency-proven
contract/graph migration for captured shared target variants and
inherited target owners; native grouped provider lifetime and
broader mixed contract changes; native Windows current acceptance.
Do not infer arbitrary cross-owner or authored C# effects.

### Home recovery: concrete prior search/listing/icon and hidden-project behavior

Cross-check against `docs/EDITOR_V318_HOME.md`, H01/H02/H06 in
`docs/EDITOR_V424_INTEGRATION.md`, actual
`examples/editor-home/ui/v508-runtime.js` (renderHomeProjects,
projectMenu, editHomeProjectIcon) and the native Home model:
- Prior title/description search was absent in reconstructed Home.
  Restored case-insensitive local query, clear/empty result, recent
  filtering and exact browser/catalog-scoped preference without any
  server request. Existing personal sort and shared card favorites stay.
- The original icon selector allowed a single symbol/emoji and
  decoded local raster; reconstructed Home only admitted exact PNG.
  Added native glyph/128px WebP validation to the same existing card
  schema, preserving old PNG receipts and default omission in replay.
  Actual selected JPEG normalized and decoded in both clients and
  active editor title. No image source path or external URL.
- Original hiding means leaving an opened project with work retained;
  the existing tab implementation already preserved its editor.
  Restored explicit hide and actual hidden-editor list using the same
  live frame and job state; no new server open/close state or draft
  disclosure. Actual hidden Build and two retained drafts verified.
- Original list removal is distinct from hiding active work and does
  not delete files. Restored safe confirmed listing omission/restore
  on the existing host card ledger; separately local for browser-only
  preferences. Cancel and stale peer refusal retain inputs and exact
  journal. It does not revoke host approval, physically remove files
  or unregister the immutable catalog path.

Six distinct focused Linux NativeAcceptance sections verified:
home-browsing (including stale listing), home-cards, home-resource-edit,
project-home, home-registration-resources and home-source-package.
The Home product code was unchanged between these runs. The original
favorite-group collapse/manual host order and genuine host OS folder
reveal remain independent gaps; do not conflate listing omission with
unregistration. The v821 archive pixel comparison remains unverified.

### Native composed View authoring and remaining original editor behavior

The existing imported native View declaration, ElementView bundle and
Module contract already supported exact approved rendering. The gap was
direct creation of compositions and use of newly created native leaves.
The ordinary View creation form now makes a native composition rather
than a parallel editor object: selects one to eight distinct active
rendered leaf declarations by friendly label, chooses an existing layout
and optionally the existing BaseUI Controls or exact approved Module
role, and commits the native contain edges and metadata together. The
same ordered-child editor supports reordering and removal; it does not
duplicate leaf source or object values. A referenced leaf cannot lose its
renderer or retire; an inverse cannot restore an unavailable child.
Current confirmed leaf identities are registered before deferred
composition reconstruction. The same replayed View index is reused for
exact Build materialization.

Actual browser coverage: `view-composition-create` checks new/existing
leaves, same-name creation conflict, canonical independent dirty state,
target-only peer rebuttal, read-only refusal, containment edits, refused
inverse and restoration, restart with the original offline and actual
Build/Run. Extended `module-renderer` creates a second composition with
the exact custom admitted Module, verifies actual BrowserWasm layout and
independent renderer lifetimes and then approval withdrawal/restart and
native materialization for both declarations. It is not a general
arbitrary Module ABI or a proof of two instances of the same composition.
Existing preview projections share one canonical draft and no normal
Save compiles or prompts the author to review their own work.

A separate actual prior-host comparison built the preceding Home
checkpoint and saved an imported composition with a disabled leaf
renderer; current replay retains that confirmed historical state and
can repair it explicitly, then refuses another invalid live edit.
Current Build refuses mismatched embedded tool approval bytes; the
separately built exact prior tool builds the repaired state. The stricter
rule is applied on live edits and newly authored composition replay,
not retroactively to discard historical confirmed imported values.

> Historical gap matrix at the preceding flat-composition checkpoint. The subsequent Home, presentation and nested composition entries below record the verified restoration and narrower remaining boundaries.

| Original/design evidence | Reconstructed behavior and remaining boundary |
| --- | --- |
| v318/H01/H02/H06 Home and actual v508 UI | Search, local raster/glyph icons, hidden live frame, listing omission/restore, host-selected registration and favorites available. Original favorite-group collapse/manual order and OS folder reveal remain gaps; no conflation of hide/remove with source deletion. |
| Native View and v821 pack-driven editor | Leaf editing and independent same-object leaf presentations already covered; new native flat composition creation, child picker/order and exact Module selection added. Nested compositions, multiple instances of a single composition, composed-root retirement/Undo and post-creation Module rebinding remain unverified or unsupported. |
| v666 declaration, internal action and pin icons (`docs/VALIDATION_V666_DECLARATION_ICONS.md`, `VALIDATION_V666_ACTION_ICONS.md`, `VALIDATION_V666_PIN_ICONS.md`) | Home card icons are not these icons. Prior tests explicitly cover declaration-owned icon metadata, direct owned action-card icons and signature-position pin icons. Current Finder kind glyphs are not per-declaration editable icons. Next concrete UI parity slice: restore native metadata identity/ownership/validation for declaration icons first; separately graph/card and pin contracts with exact native replay and no contract mutation. |
| Direct user Save / collaboration | Reuse canonical private drafts, target-only notices, permission and local overlap/rebuttal, one durable receipt after confirmation, no self-review, no ordinary source/compile access. New Home card metadata uses existing bounded card CAS, not a project semantic transaction. |

The old source and validation documents establish the above distinctions;
no v821 archive pixel comparison or lost exact historical scenario list
was recovered. Numerical PASS counts alone still do not prove parity.

#### Focused recovery validation on this slice

The registered native suite now has **154 sections** (152 existing
plus two new). Retain the earlier fixed-product 152-section/178-PASS
ordered regression as prior evidence; it was not rerun in full for
this slice.

Focused results on the final product, using actual Chromium and the
approved precompiled WASM bundle where relevant:

| Section | PASS | seconds |
| --- | ---: | ---: |
| view-composition-create (includes actual prior-host comparison) | 1 | 56.4 |
| module-renderer | 1 | 181.0 |
| view-lifecycle | 1 | 45.4 |
| composite-views | 1 | 44.8 |
| mixed-view-groups | 1 | 37.2 |
| project-views | 1 | 70.4 |
| compiled-element-view (actual WASM ElementView and BaseUI Grid/Stack) | 2 | 72.4 |
| local-authoring-journey | 1 | 82.1 |
| home-browsing | 1 | 44.4 |
| local-workspace | 1 | 28.4 |

All ten completed, no optional skips, no owned child processes remaining.
The five additional prior Home-checkpoint focused sections (home-cards,
home-resource-edit, project-home, home-registration-resources,
home-source-package) completed one PASS each. Thus this slice has
15 distinct focused sections / 16 PASS without double-counting the
Home browsing rerun. Native Linux actual browser/Build/Run is confirmed,
including end-to-end fresh AI-free authoring and source-package restore.
Final Release win-x64 framework-dependent cross-builds of LocalWebProbe
and NativeAcceptance succeeded (63.20 s and 29.29 s respectively,
zero warnings/errors); changed product and test sources match the
cross-build copy byte-for-byte. Native Windows for this latest slice
and the new full 154-section run remain unverified. The current remote
Windows milestone is unchanged.

### Home favorite group and host folder reveal

Restored the actual v508 Home favorite-group collapse and manual
drag-before action, including search preserving the complete order.
The collapse is browser/catalog-local; the shared card ledger stores
one versioned order receipt over the fixed approved IDs. Moves compare
the complete authorized favorite basis and order version; they cannot
include locked IDs, change others' hidden order, touch project source
or create a project. Previous card receipts replay with default order.
A browser-only Home uses the existing local preference boundary.
New-project tiles remain available with favorites collapsed.

The local folder action accepts only an existing approved catalog ID
and uses the host-selected root, never a browser path or command.
Host bearer/owner unlock, directory existence, non-link components
and local desktop availability are required. Linux invokes the fixed
local xdg-open and Windows the system Explorer, with an argument list,
not shell text. This reports a launch request, not verification that a
file manager displayed the directory. Headless Linux refuses a desktop
request; successful GUI reveal and native Windows remain unverified.

Actual Chromium `home-favorite-order` passed (80.5s), including drag,
peer stale and locked refusal, search, local collapse/restore, restart,
invalid/no-auth folder requests and headless refusal. `home-browsing`
and `home-cards` also passed without product changes (60.1s/21.9s).
Native win-x64 product and harness cross-builds passed (57.66/30.00s,
zero warnings/errors).

### Native declaration and Blueprint presentation recovery

Rechecked the actual v666 validation documents for declaration icons,
directly owned action cards, Module positional input/out/return pins
and self-storage Set output. This is presentation metadata, not a
function/call ID, signature change, or new source execution capability.

- Captured directly owned project Category, Concept, Schema, Object,
  Function, Kind and Module declarations expose the existing native
  `editorIcon` value as an independent virtual revision target.
  The header and Finder use the same confirmed value; the local header
  can show its draft. Glyph selection and decoded local PNG/JPEG/WebP
  use the existing bounded 128x128 WebP native `RasterIcon` contract,
  with no remote URLs or source paths. Read-only external declarations
  expose only admitted safe display values. Existing unrelated native
  text, relation, signature, source bytes and identity are preserved.
- A direct Module requirement's positional input/out/return display
  uses the original `editorModulePinIcon_f<UTF8 hex>_<position>` native
  metadata with the exact type/mode/return contract in the value.
  The existing Module/provider/function contract is not rewritten.
  Inherited requirements and non-owned external definitions are not
  writable. A missing or changed contract does not receive a new icon.
- Direct owned code/graph action cards in captured serial Blueprint
  scopes have qualified native node-path presentation targets.
  Existing native graph metadata is reconstructed in the isolated
  Build tree, not the original project. Calls/wrappers are not
  treated as locally owned action definitions. A direct Set whose
  `local == outputLocal` uses the existing native stored-output pin;
  other Set/unknown output contracts remain outside this path.
- The receipt is one exact presentation target on the existing
  confirmed journal; no alternate store or self-review. Preserve
  version-zero compatibility with prior baselines/checkpoints.
  Local dirty values do not go to peers before approval. Native
  ownership and object lifetime checks apply before the exact
  presentation validator takes precedence over the ordinary *data*
  schema validator. The latter must not treat a new metadata field
  as an unknown member of a schema-backed object. A real raster
  Save initially reproduced a no-commit 500 from that mismatch;
  the exact metadata branch fixes it without broadening data
  field permissions or changing the raster validator.
- Per-owner native read-unit budget and exact node availability are
  verified. Structure removal announces affected native icon paths,
  and values remain in the confirmed history for restoration.
  Move/copy with an edited icon is explicitly refused until its
  complete native identity remapping is established; no silent drop
  or attribution to a different node. New dynamic declarations,
  newly inserted/copied action icons, arbitrary private/route
  graph pin presentations and selected schema-field icons are
  separate remaining scope. Not a claim of complete v666 UI parity.

### Native nested composition lifecycle

The existing native `contain view` relations now permit admitted
nested composition declarations. Limit to acyclic trees/DAGs with
four levels of containment, one to eight distinct children per
composition, at most sixteen composition roots and thirty-two displayed
occurrences per tree. All ancestors are checked when replacing
containment; never infer a new widget ABI or grant an arbitrary renderer.
Current permissions and descendant access apply recursively.

The same composition can be displayed in multiple independently
positioned and closed local windows. Nested leaf projections share
the canonical object draft (including retained cache/reconnect state).
A declaration's Module can be cleared or rebound to the exact existing
approved native role, retaining the same children and canonical data.
The precompiled renderer remains subject to existing explicit approval;
ordinary Save neither recompiles that renderer nor loads project DLLs.
A dependency-proven root retirement and inverse are one confirmed
presence change each; descendants are independently owned Views and
are not implicitly deleted. An active parent blocks removal of its
child, and an inverse is refused if its retained child is unavailable.
Created root retirement requires the existing closed-source proof;
captured roots additionally require no unknown inbound/manifest roots.
Opaque authored references remain a refusal, not an assumed absence.

The prior flat composition replay behavior is retained for historical
imported roots; newly authored nested compositions and all live edits
use the stricter validation. There is no automatic migration or
revision rewriting of earlier receipts.

Focused final product Linux evidence: native-presentation-icons
89.2s, native-set-output-icon 38.0s, view-nested-lifecycle 40.8s,
view-composition-create 40.5s, each one PASS. Prior development
Module renderer with actual BrowserWasm and new role clear/rebind
passed 142.6s. The final product and NativeAcceptance win-x64
framework-dependent builds succeeded in 61.76s and 33.59s,
zero warnings/errors; changed source bytes matched the cross-build
copy. Home checkpoint also passed project-home (97.9s).
158 total registered native sections; previous 152/178 consecutive
coverage is separate, not a new complete regression. Native Windows
and successful desktop folder GUI launch remain unverified.

#### Follow-up focused validation (product unchanged)

The preceding product was kept byte-identical while the native
acceptance scenarios gained two more checks. A saved nested-child
action icon now demonstrably participates in compound removal
negotiation, rejects a new edit while its node is absent and survives
group Undo in the actual UI and materialized graph. A same-browser
reload restores only the surviving independent composition instance;
a subsequent explicit Build at the retired root revision omits the
root declaration but retains the independently owned child. A second
restart and inverse restore the same leaf data and native containment.
The first extended icon run used a wrong Korean Undo button label
(test-only failure); the corrected actual Chromium run passed.

Final enhanced native-presentation-icons (45.1s), view-nested-lifecycle
(61.1s), and module-renderer with approved real BrowserWasm (154.9s)
all passed consecutively. Final product's separate old regression
sections view-lifecycle (104.6s), composite-views (52.3s),
mixed-view-groups (44.1s), project-views (82.6s), native-relocation
(53.1s), set-cells (65.0s), and confirmed-checkpoint (116.8s)
each passed. The latter includes 3,000 actual scalar Saves, full
structural replay, grouping/Undo and invalid-checkpoint fallback.
Across the two local product milestones, sixteen distinct focused
sections passed; this is not a fresh 158-section full run. Native
Windows remains pending. The extended NativeAcceptance win-x64
cross-build passed (29.54s, zero warnings/errors); the LocalWebProbe
product cross-build remains byte-identical to the preceding verified
one. The Windows test branch remains pinned at 7426dc73.

### Dynamic native presentation and relocation identity

The previous exact captured icon receipt is now admitted for declarations
created by the existing validated Category/Concept, schema-object,
Information, Kind, Module and function creation transactions (root or
explicitly managed-authoring owner). Same local names in two packs remain
distinct. Native direct Module positional pins are registered from the
confirmed native requirements, not synthetic input/output slots.
Presentation targets remain virtual at version zero until actual Save.
Warm schema reads retain the cached contract but include the independent
current presentation fields, fixing the missing icon control on newly
created schemas without a new registry scan.

Generated Blueprint code/graph cells and supported self-storage output
pins are admitted from already installed native graph scopes including
new function graphs. Direct rooted native branch moves keep the same
qualified action ID. Serial movement uses the original relocation
transaction; before a copy the accepted planner receives the exact
confirmed icon projection and its existing deterministic native clone
remaps every descendant identity. The new copy therefore starts with the
last confirmed icon (including explicit clear), not an older source
literal or peer draft. Later changes to original and copy are independent.
Undo archives the copy and refuses edits to its inactive node, retaining
the original and its latest confirmed display value. Cross-private
copy uses the exact same native mapping. No additional icon commit,
path write, compiler invocation or journal format is introduced.
Structural events send newly initialized presentation fields and
availability changes for the bounded affected graph only after commit.
Move/copy still requires the native topology and dependency proof;
unowned/unsupported graph forms are not granted new authority.
The native read-unit budget is checked for the projected graph and
candidate clone. A copied inactive target remains distinct from a
subsequent new copy.

Explicit reconstruction resolves newly created declaration registrations
from the exact materialized native registry and verifies every confirmed
presentation literal and unchanged pin contract in the independently
reopened final registry. Native semantic declaration metadata verification
counts only the exact confirmed icon, not arbitrary new values.
Captured managed declaration icons without corresponding presentation
authority, unsupported graph profiles, and schema field icons remain
separate boundaries.

Focused real Chromium acceptance on this product (six distinct sections,
six PASS): dynamic-presentation (66.3s), managed-declarations (102.9s),
cross-private-copy (47.6s), branch-transfer (60.7s), native-presentation-icons
(35.4s), native-set-output-icon (28.1s). The first dynamic Build exposed
an overly strict semantic metadata count, and first managed schema open
exposed the cached-definition omission; both repaired and rerun. The
branch drag fixture's viewport was too short for both endpoints after
presentation controls were added; the corrected visible pointer test
also checks independent icon-draft rebuttal and native materialization.
Win-x64 product and harness cross-builds passed (61.44/27.22s, zero
warnings/errors). Native Windows not run, no new full-suite claim;
159 registered native sections, remote Windows pin 7426dc73 retained.

### Native function pin display names and caller projection

The documented v666 argument-label and observed-call-label feature was
still missing in the recovered editor (declaration icons and native
parameter migration were not equivalent). Restored the actual existing
optional string metadata: `editorArgumentNames` (native name to
display-name JSON string) and `editorReturnName` (fixed return display).
The original native FunctionArgumentNames and FunctionReturnName
validators are reused from the element-authoring source; the
legacy-only signature operation is preserved in a separate partial file.
No new native signature, pin type, runtime contract or persisted format.

- Each direct argument and the actual value return slot have independent
  stable presentation targets. They use ordinary local input/Save,
  explicit default reset, current confirmed journal, target-only peer
  overlap and validation of the complete current per-side label map.
  Two distinct labels can merge; an ambiguous same-side label is refused
  without losing input. Equal labels on opposite input/output sides are
  legal. The native value, out and ref parameter modes remain distinct.
- Existing direct root-owned observed declarations and validated new
  locally or explicitly managed-owned functions are eligible. Invalid
  preserved native label metadata remains unchanged and cannot be used
  as an inferred label. A valid signature addition/reorder retains
  aliases by their exact current native names. Removing or renaming an
  already aliased parameter without an explicit label correspondence
  requires clearing the alias first. This is a conservative boundary,
  not the full historical mixed private-body/public rename migration.
- The browser shows confirmed labels in the function document and
  supported native call cards, by matching exact positional type, mode
  and return. Client presentation uses own-key/Map lookup; mismatch or
  caller-side name collision keeps the native pin text. An unconfirmed
  label in a different tab/session is not a callee observation. Updating
  a confirmed label refreshes only local documents referring to that
  function, preserving their independent binding drafts and native
  control identities. No window subscription state is introduced.
- The isolated explicit Build reconstructs the original native argument
  map and fixed return literal, then independently checks exact function
  identity/signature and stored metadata. No compiler or file access on
  ordinary display Save. Native C# and graph binding values/ports remain
  unchanged except an independently requested binding edit.
- Current integrated authoring's admitted existing ordinary graph
  profiles are narrower than the entire historical observed-call
  catalog. The actual browser tests cover calls generated through the
  existing native call-cell authoring path, including value/out/return.
  Different native caller argument names and mismatch/collision fallback
  are checked in the pure client projection over a cloned observed node;
  the original native element-authoring query is also executed with
  different actual input/out signature names. A freshly imported
  arbitrary call graph, opaque/private ABI correspondence and native
  Windows UI are not claimed. Do not enlarge the admission/graph grammar
  solely to create extra acceptance permutations.

Current native validation is a focused integrated set, not another
full-suite sweep. The expanded actual function-pin-labels section
passed (76.8s), including value/out/return display, actual output 12,
independent unchanged caller binding draft, opposite-side equality,
and the native new-function addition / orphaned-label refusal. The
existing element-authoring tool built on Linux (17.28s, zero errors
or warnings); its actual `functionPinPresentation` query returned
available with the exact renamed caller input/out identities and
unchanged return metadata. The following sections on the same final
product also passed:

| Section | PASS | Seconds |
| --- | ---: | ---: |
| function-evolution | 1 | 48.6 |
| connected-contract-migration | 4 | 152.9 |
| typed-calls | 1 | 39.4 |
| native-io | 1 | 98.6 |
| confirmed-checkpoint (new dynamic icon/label assertions) | 1 | 118.3 |
| dynamic-presentation | 1 | 50.2 |
| native-presentation-icons | 1 | 38.3 |
| managed-declarations (synchronized retry) | 1 | 68.9 |

The first managed-declarations regression stopped awaiting field
growth. Its persisted history stopped at the successful second-object
creation (schema consumer revision 1), before any growth frame.
The old harness waited for another reader's object acknowledgement,
not the proposing client's schema consumer version. The harness now
waits for that exact version and both known consumers before proposing;
actual retry passed with no product change. Preserve the failed log,
do not call the set uninterrupted, and do not run a full sweep again
for this observer synchronization.

Win-x64 builds: LocalWebProbe 65.13s, original element-authoring
16.59s, final acceptance harness 33.77s, zero errors/warnings; all
changed code bytes matched the frozen cross-build directory.
160 registered sections. Final label-focused/contract/checkpoint
set: 9 distinct sections / 12 actual PASS lines, plus the earlier
6-section icon/relocation checkpoint. Previous full acceptance
coverage is separate. Native Windows and arbitrary imported-call
graph admission remain unverified. Windows test branch pinned
7426dc73; all verified recovery commits retained locally.

### Re-audit of feature-level gaps (not additional invented requirements)

The original A–D ledger is a starting inventory, not the current
implementation status. Compare each old capability with the actual
recovered C# editor and native acceptance scenario. In particular,
generic graph relocation, named Information and compound subpath
editing, typed Module overrides, per-target builds, ElementView,
native pack runtime, Experiment, Home and local collaboration already
have concrete integrations; they need bounded widening where the
ledger documents a restriction, not another parallel implementation.

A substantial local authoring capability absent from the reconstructed
scope is the **owned nested Information definition tree** described in
`docs/V666_OWNED_STRUCTURE.md`, `docs/V666_OWNED_CREATION.md` and
`docs/VALIDATION_V666_OWNED_CONVERSION.md`. The existing
`targets/element-authoring/OwnedInformationDefinitions.cs` records
`editorOwnedDefinition` with exact root owner, native property-key
path and deterministic child schema identity. It is not the same as an
arbitrary named Information type or the already restored `$path:`
member value delta. Restore owner/path recognition, native ownership
and admission boundaries first, followed by creation/extension of an
owned tree and explicit loss-aware type conversion in a single
validated group. A genuine group must retain values, source identity,
child registration, cross-owner dependency checks and client draft
conflict decisions. No automatic migration or new private-copy format.

A second independent missing area is **whole native implementation
copy / private slot copy** (see `ImplementationCopy.cs`,
`PrivateImplementationCopy.cs`, `VALIDATION_V536_PRIVATE_COPY_ABI.md`
and the v821 owned-slot acceptance). Existing copied serial cells,
additional native Module providers and binding an existing provider
do not prove that a selected existing implementation was independently
copied with its original native method context, ABI, donor identity
and per-target source provenance. Reuse those established native
contracts for a bounded direct selected-target copy, then grouped
owner/module attachment, retained copy editing and explicit ABI
migration. Do not substitute ordinary text copying for a whole-body
native graph with method context.

Other major gaps remain explicit rather than assumed: A12 raw native
declaration + structured edit same-owner atomic candidate, general
root/private/multi-target ABI and complete native async/public
execution migration; D actual authorized production LAN/Agent and
external service lifecycle, Android SDK/device execution, and real
Windows/v821 reference validation. The historical 155-section list
is not a proof of any of these; user design requires direct owner
Save without self-Review and isolated explicit Build, and no server
window or pre-confirmation draft state. Prioritize locally executable
native ownership/core features before external integration.

### Native schema field icons and imported call pin projection

Direct native schema fields now use the original
`editorFieldIcon_<field>` metadata at their exact declaring owner.
Projected schema and consumer labels resolve that origin, including
the verified single effective schema of an inherited object. No
assumed schema when multiple/hidden native uses are possible.
Existing and confirmed new fields use separate presentation targets,
bounded native glyph/raster validation and the same client-private
draft. Only confirmed catalog presentation is broadcast; an author's
own open object/property views can show the shared local icon draft.
Read-only registered declarations cannot be edited.

The exact existing primitive field lifecycle planner keeps the
presentation target across a proven native rename, removes the old
metadata key from the isolated reconstruction, and archives the icon
with a removed field. Explicit restoration reactivates the same
record (including a newly opened client while the field was absent).
A new unrelated field does not inherit a retired field target.
The existing property graph closure accepts only positively validated
direct field-icon metadata, not arbitrary schema values/options;
metadata-only receipts do not invalidate its source/contract proof.
Block malformed or unproved metadata migration. Ordinary Save does
not inspect original files, compile or load authored DLLs.

For imported ordinary native calls, admit direct common flat serial
profiles with the exact existing canonical import, directly accessible
registered dependency/version, actual feature/provider contract and
native node/lowering validation. Independently captured names can
differ from caller names; positional exact type/mode/return projection
matches the original native rule. Catalog labels on read-only
registered contracts are visible but not writable. Captured call
topology/binding remains uneditable unless the separate structural
authority is proved; no arbitrary graph/import/variant widening.

The already proven connected one-parameter rename planner now maps
the explicit confirmed alias from its exact old native name to the
new one. Keep the existing presentation target and inverse mapping,
including when a chosen alias temporarily equals the native name.
The old and new argument index are not guessed for unconnected
contract edits or opaque C#; the existing clear-or-refuse behavior
remains. All relevant label paths participate in target-only
negotiation, and the structural change remains one native receipt.
Reset uses the current native default, not a stale initial closure.

### First restored owned Information boundary

The exact original `editorOwnedDefinition` identity helper is
shared with `targets/element-authoring/OwnedInformationDefinitions.cs`.
An admitted native schema can now be recognized by its deterministic
owner/property-key path, canonical marker and registered child locator.
A visible verified path indicates current attachment or a retained
unattached definition; malformed/unproven markers are not asserted as
valid ownership. Existing data values remain on the regular native
compound named-leaf journal, not a second owned-schema data store.
The property tree and declaration navigation expose the actual
semantic owner/path. A private marked child (including a malformed
or detached marker) and an owner-specific object schema are excluded
from the unrelated named-type/new-consumer authoring choices and
server-side candidate validation. Public named Information containing
its own private child remains eligible as a public root. This is a
bounded admission/navigation/reuse boundary, not proof of arbitrary
authored C# dependency closure, owner-tree creation, structural
migration, explicit type reset or general private ABI authoring.

#### Focused final evidence

All five final Linux C# NativeAcceptance sections exercised the real
Chromium and native Builder entry points, on the same final product:

| Section | PASS lines | Seconds |
| --- | ---: | ---: |
| imported-call-presentation | 1 | 46.6 |
| owned-information | 1 | 52.7 |
| schema-field-icons | 1 | 66.3 |
| function-pin-labels | 1 | 40.9 |
| connected-contract-migration | 4 | 150.0 |

The final focused set is 5 sections / 8 PASS lines, 356.5 seconds
combined (not a whole-suite run). 163 sections are registered; prior
full acceptance is a separate evidence checkpoint. The final actual
connected migration also proves an alias equal to the temporarily
renamed native argument survives its exact inverse. Source-offline
reconstruction and target-only negotiation were exercised.

Retained unsuccessful development logs distinguish the first metadata
closure refusal, conflict-control observer selection, restored target
projection when reopening during absence, inherited object schema
origin, and a retained-default reset defect (scalar receipt had
discarded label metadata); these were corrected in the final product.
The final Linux product/harness compiled with zero warnings/errors.
Win-x64 framework-dependent LocalWebProbe, NativeAcceptance and
original element-authoring cross-builds passed, zero warnings/errors;
25 changed code/HTML files matched the frozen cross-build input.
Native Windows runtime, arbitrary private owned structural mutation,
general raw native graph import and old prototype journal combinations
are not claimed. No automatic original migration or project overwrite.
The remote Windows trial remains pinned to 7426dc73.

### Owned Information tree creation and loss-aware structural lifecycle

For an admitted closed-source local object with an exclusive direct
primitive schema, the reconstructed editor now offers an owner-specific
native property tree form. The original per-property schema identity
`ChildId(owner, ["$properties", key])` and nested child identifiers
`ChildId(owner, property path)` are used in the actual native declarations.
No display name, array position, or parallel persistence model is used.
The root, named leaves, and typed array values use the existing native
typed-value journal projection. The exact bounded structural candidate
is validated in the captured registry, without original file access,
compiler invocation, or DLL loading.

Creation/extension, explicit type/cardinality reset, and removal are
one confirmed transaction each. An unchanged sibling's current value
cannot be silently overwritten by a structural command; incompatible
contracts require explicit reset and fresh target identity. Removal
detaches rather than destroys the registered private definitions. Undo
restores the exact prior typed tree and values in one revision, subject
to the affected targets' current versions (never erase later confirmed
data). A closed-profile dependency guard prevents the older object/schema
lifecycle from independently destroying/reusing the owner or its sources.
Unproved unrelated structural changes conservatively close further
tree-schema mutation; existing values remain independently editable.
Previously captured multi-property markers can be navigated by their
actual registered owner/property edge. Arbitrary existing imported
owned-schema trees, their icon/default metadata, general reference and
nominal contracts, and mixed function/owned-structure transactions
still need exact structural admission. They are not promoted by a marker
alone.

The browser uses local recursive controls and an explicit JSON typed
value, with target-only preflight and exact peer leaf conflict
negotiation. A dirty form cannot be silently switched to a different
root; private draft raw controls are preserved. No self-Review is
introduced. Explicit Build reconstructs and independently reopens the
native owner and child registrations in its isolated output, including
detached definitions. The original source remains byte-identical.

Focused Linux Chromium/native Builder verification:
`owned-tree-lifecycle` (final 1 PASS, 61.4 s: creation, independent leaf
and scalar saves, peer rebuttal/consent, type reset refusal/explicit
conversion, group inverse/removal and offline replay/Build/Run);
`owned-information` (1 PASS, 31.9 s);
`compound-paths` (1 PASS, 43.4 s);
`confirmed-checkpoint` (1 PASS, 112.1 s including 3000 actual scalar
Saves). The latter three ran before the final form-only draft retention
and receipt-refresh correction; this is focused evidence, not a new
whole-suite run. Native Windows execution remains unverified.

### Native whole implementation copy and selected private Module slot

A managed locally authored scoped Module function now exposes a separate
whole-implementation copy choice for its confirmed common C# providers.
This is not a second C# body or an ordinary copied serial cell. The
existing native `ImplicitProfile` graph encloses the entire method,
with `implementationContext`, canonical `sourceIdentity`, and
`copySource` (donor implementation, body origin, target and source
kind). The exact donor revision remains in the confirmed receipt.
Only a same-function primitive by-value signature, locally managed
provider without imports and exact native common target is admitted.
The graph, node record and creation marker are a single durable group.
A stale donor is refused without discarding input; an existing peer
same-destination draft participates in the normal target-only rebuttal.
The copied node has its own stable independent source target. The
whole-method context's topology is not silently widened to an ordinary
freeform serial graph.

A separate explicit existing native Module override command attaches
this provider to the selected object's slot. The test uses the real
final Planner/Builder and generated owner/function binding, including
an actual copied C# expression using `this` (not valid as an ordinary
static node), to prove the selected independent private provider
invokes and returns the expected value. The fixture-only entry calls the
exact generated binding after `always` reaches its owner. The earlier
independent shared Module compiler correctly refused this context
profile; its Linux/project-owned/function-closure restrictions were
not weakened. Normal Save never compiles or accesses original inputs.
The original donor source bytes remain unchanged and the journal retains
independent donor and copy source versions across restart.

This is a partial restoration: atomic *combined* copy + owner/slot
attachment, deletion/restoration of a complete copied provider, general
existing native imported/derived implementations and Blueprint-to-
Blueprint copies, scoped imports, ref/out, target variants, and exact
private slot ABI/call-site editing still require further proven native
coverage. The confirmed copy and separate Module attachment are not
advertised as that full combined contract.

Focused Linux Chromium and actual native final Build/Run:
`whole-implementation-copy` 1 PASS (45.1 seconds),
`managed-additional-provider` 1 PASS (79.3 seconds). Both final
win-x64 cross-build products compiled with zero warnings or errors.
The first development attempt timed out on copied node Save (source
was edited during the prior product compilation); rebuilding the exact
final source verified independent node Save. The following attempt reached the independently
verified shared Module compiler restriction and retained that guard.
No native Windows runtime test was performed.

The final combined product additionally re-ran
`owned-tree-lifecycle` (1 PASS, 49.2 seconds). 165 acceptance sections
are registered; the earlier uninterrupted full regression is a distinct
checkpoint, not a claim that the newer 165-section suite all ran here.

### Imported native per-property owned tree structural lifecycle

Extend the prior journal-native ownership proof to an actual captured
local object with canonical registered `$properties` source and nested
`owned-nested-v1` children. Admission proves exact native schema/field
origin, deterministic registration path, exclusive incoming references
and the closed source/nominal contract inventory. Direct ordinary
primitive sources can coexist without becoming part of the owned tree.
The original `$data:` and named `$path:` targets survive compatible
structure changes; new/incompatible paths acquire independent identities.
The initial immutable path admission proof is separate from the active
path count, so removing the final captured path does not break explicit
Build replay. Retired paths cannot silently interpret stale input.

The original native `DeclarationTextMerge` statement merger is shared
by reference. At admission the exact captured clauses must be safely
replaceable, rather than discarding raw inline annotations at Build.
The structural group preserves retained field-name/icon metadata and
the inverse restores the original metadata. Existing registration and
outside source annotations remain unchanged; new nested schema sources
are registered only in the isolated explicit Build output.
Undo and removal preserve the private definition archive while changing
the actual native owner edge and data only. Once a tree is structurally
changed, independent edits of its private definition presentation are
conservatively locked until integrated metadata edits are proved.

Scope is the original exact per-property marker profile: arbitrary
unmarked aggregate/schema-owner roots, external/shared references,
defaults, unsupported nominal contracts and opaque CLR dependencies
are not inferred or migrated. They retain prior ordinary value editing.
No user source bytes are modified; Save remains captured/in-memory only.

Focused actual Linux Chromium and final native Builder evidence:
`captured-owned-tree-lifecycle` 1 PASS (93.9 s), including closed peer
draft rebuttal, old/new target identity, explicit conversion, grouped
Undo after source-offline restart and preserved original icon/comment
metadata. Regression `owned-tree-lifecycle` 1 PASS (60.5 s),
`owned-information` 1 PASS (40.4 s), `compound-paths` 1 PASS (51.2 s).
Both win-x64 cross-build products compiled with zero warnings/errors.
The first focused case reached the exact replay path-count refusal;
separating immutable admission from live paths resolved it. Native
Windows runtime and whole-suite regression remain distinct.

### Atomic whole-implementation private slot copy (local recovery)

The existing selected, whole native C# body → implementation-context Blueprint
copy is now available as a single owner-bound command: create the independent
provider, its graph and source node, and the actual owner override together.
The journal records the exact previous provider (including implicit fallback),
not a guessed default. The inverse is itself a confirmed atomic group: retire
the private provider and restore the prior binding; another inverse restores
the same provider and its latest independently confirmed body. Retired graphs
are not emitted in the explicit native build. Private providers are not global
override or ordinary call choices. Owner, module contract and source-basis
guards reject uncertain changes rather than losing references. Scope is the
admitted locally managed module and proven native whole-body shape, not arbitrary
CLR or external-provider references. Target-only peer notices include the real
slot and graph changes; local closed-panel drafts can rebut copy or inverse.
No ordinary Save reads original sources, invokes compiler or loads project DLLs.

Focused Linux Chromium/native Build/Run:
`atomic-private-slot-copy` 1 PASS (122.6 s), with peer refusal of the initial
atomic operation, exact prior provider restoration, independent edit, rebuttal
of the inverse, source-offline restart, restored latest body, immutable originals
and target-only traffic. Native actual slot invocation used the existing final
Planner/Builder. Related `whole-implementation-copy` 1 PASS (37.2 s) and
`managed-additional-provider` 1 PASS (91.0 s). Probe and acceptance win-x64
cross-builds both clean (zero errors/warnings); Windows native and new complete
suite not run. Unproven opaque references remain guarded; inherited/ref/out and
selected specialized target copies are separate restoration scopes.

### Native inherited selected whole method and ref/out copy (local recovery)

Managed admission now indexes the actual selected same-owner scoped provider,
the native effective declaring implementation and already captured editable
C# source target. An exact local module default anchors the bounded inherited
ancestry; no external scopes/imports, arbitrary context rewrites, or signature
conversions are assumed. The copied graph keeps selected donor and actual
declaring origin distinct. The stale-copy check pins the declaring journal
version, not the child declaration. Primitive ref/out use the native
external-caller-storage profile and only non-out arguments become input
bindings; the exact native method ABI is retained in the independent node.
The existing atomic private slot group and inverse apply unchanged.

Focused `inherited-ref-out-copy` 1 PASS (65.1 s): actual three-level selected
inheritance, cold source-stale refusal/retry, copied/ref/out caller storage
(9,27,36), deliberate independent body edit, native slot restoration (8,24,32)
after source-offline restart, target-only traffic and no ordinary Save
source/compiler access. Probe and harness win-x64 cross-build zero
errors/warnings. Windows runtime and full suite not run. This supports
the exact common whole C# body of a proven managed scoped contract only;
specialized-target and original Blueprint source copying remain separate
boundaries, and arbitrary imported method contexts are not assumed.

### Exact selected specialized provider copy (local recovery)

The legacy selected-target contract does not convert a Windows/Linux/portable
body to common and does not implicitly clone all targets. For an approved
project with exactly one active declared target, an eligible managed scoped
C# donor's matching specialized body is now a separately labeled native
copy choice. Its declaring source version, inherited origin, graph
`copySource.target`, and new implementation declaration all use that same
target. The private slot must be explicitly selected, and native Planner must
prove coverage. The independent Blueprint has exactly that specialized body,
not an inferred common fallback. Existing common-copy markers remain valid;
the immutable admitted body inventory determines the exact donor target and
the journal's graph receipt checks its provenance on replay. Multi-target
sources without the previously supported common-only proof, undeclared
targets, and external/public contracts remain refused rather than making an
unproved variant binding. This is not general original-Blueprint-source
copying or arbitrary internal topology/ABI migration.

Linux Chromium `selected-target-copy` 1 PASS (122.3 s): imported inherited
ref/out provider has intentionally different common and portable bodies,
the portable declaring revision is checked for staleness, its independently
copied node runs through the actual native slot (9,27,36), source-offline
atomic Undo restores the prior specialized provider (8,24,32), and target-only
preflight and ordinary Save isolation hold. The actual execution exercised
the portable target; Windows/Linux specialized copy runtime and multi-target
slot coverage have not been demonstrated. Existing `managed-inherited-implementations`
(77.1 s) and `atomic-private-slot-copy` (131.7 s) passed again on the preceding
common/ref-out recovery checkpoint. Full cumulative regression is not repeated
for this focused work.

The final selected-target source revision also passed the common
`inherited-ref-out-copy` focused regression and both LocalWebProbe and
NativeAcceptance win-x64 cross-builds (zero warnings/errors, not native
Windows execution).

### Whole native captured Blueprint provider copy (local recovery)

An explicitly approved same-owner managed scoped Module default may now be an
actual original native Blueprint, rather than only a whole C# method. The
admitted graph retains its native cell/qualified record identities, exact
typed call/import closure and execution/return/out bindings. The copied
implementation owns distinct generated record paths and the native definition
operation re-stamps every code record under the new implementation context.
A bounded confirmed source basis includes the immutable graph and every code
leaf version; changes to any leaf stale a pending copy. No source IO, compile,
DLL load or value-bearing preflight is added to ordinary Save.

The existing private marker and slot receipt now groups every copied graph
record with the override. Exact inverse retires/restores the entire copy and
the prior slot value, touching every last confirmed leaf without replacing its
body. Captured source and copied graph topology is read-only in this slice;
the actual native call/return/out connections survive copying and code leaf
edits. Other provider types, public/external unknown contracts and topology
or arbitrary imported ABI migration are not inferred.

Linux Chromium `whole-native-graph-copy` 1 PASS (94.1 s): two code leaves
surround an actual typed call with a named out binding, stale aggregate source
basis, atomic copy/slot, independent source edit, rebuttal from a closed copied
leaf, source-offline inverse (actual result 25) and restore (35) through the
native final Builder; original bytes unchanged. `atomic-private-slot-copy`
regression 1 PASS (57.2 s), confirming the preceding single-method receipt
still works. Win-x64 LocalWebProbe and NativeAcceptance cross-builds clean;
not native Windows and not full cumulative suite.

### Private copied graph input slot editing (local recovery)

The actual existing typed argument targets of an independent copied flat
serial native graph are now editable using the existing Blueprint binding
type/ordering/native lowering validator. Ordinary primitive by-value call
and consuming code inputs expose compatible exact caller inputs, constants
and earlier typed return/out slots; invalid forward references and incompatible
values are refused. Read-only source topology, immutable public ABI, arbitrary
ref storage migration and borrowed external contracts are not silently opened.
Each argument has its own stable semantic field, and a group inverse touches
all its confirmed binding values, while an uninitialized virtual pin still
participates in local overlap detection. Existing graph-only receipts retain
their original ordering and replay semantics. No graph restructuring,
source rereading or compilation occurs on ordinary Save.

`whole-native-graph-bindings` 1 PASS (95.1 s): disjoint drafts in two
independent argument targets, actual invalid later-node Submit rejected,
closed binding draft rebut of the entire private-copy inverse; after offline
restart, restore retained both bindings and edited code, native slot result
21 (prior provider 25). The first development run failed only because the
test attempted a Submit from a clean field; the final harness makes an
actual dirty submission. Probe and harness win-x64 cross-builds clean.
Windows runtime and new full suite not run.

### Whole native multi-target provider body set (local recovery)

The existing private slot command now offers an explicit complete body-set
choice from a proven admitted managed provider. Common and each actually
declared supported specialization retain their native target and declaring
source identity; the selected provider and inherited body owner are never
conflated. Each body becomes an independent native graph scope
(common base ID, specialized `#blueprint-<target>`) with independently owned
record paths and exact native copy provenance. Native coverage is proven
for the admitted project targets, not synthesized by turning another
platform's implementation into common. Prior single-target C# receipts
retain the old one-body semantics.

A complete snapshot version depends monotonically on every confirmed source
leaf and exact graph identity. Native declarations and typed canonical imports
are reconstructed from the admitted source set; all graphs, leaves and slot
override enter one journal receipt. Group inverse covers all target scopes,
including closed-panel drafts and any confirmed independent copied input
bindings. Original files remain unchanged; ordinary Save has no source reads
or compiler invocation. Unknown mixed/import/context combinations remain
refused.

Linux Chromium:
- `whole-provider-variants` 1 PASS (115.2 s), original same-owner common,
  Windows and Linux native graphs with a real called function and named out
  dependency. Specialized source staleness, independent target draft commits,
  closed Linux copy draft rebut of the whole inverse, actual source-offline
  restore and native portable=122, Windows logical target=249, Linux=376.
  Physical reconstructed declaration has all three native body targets.
- `whole-method-variants` 1 PASS (81.4 s), exact native three-level inherited
  common/Windows/Linux C# method origins with ref/out caller storage. Source
  staleness and independent edits; actual portable=9,27,36, Windows logical
  target=17,51,68, Linux=25,75,100 and prior implicit fallback=7,21,28.
- LocalWebProbe and NativeAcceptance win-x64 builds succeeded with zero
  warnings/errors. Windows runtime not run; Windows logical target was
  compiled and executed through the fixture's approved Portable launcher on
  Linux, not Windows-native execution. No whole-suite claim.

### Current feature-level re-audit, following ownership and copy recovery

The earlier re-audit's major owned nested Information gap and independent
whole native implementation copy now have concrete bounded local integrations.
Do not repeat those or the existing ordinary graph relocation/async/typed
property, renderer, runtime, source-package and collaboration tests as if
they had not been restored.

The next large existing local feature gaps, distinguished from invented
requirements:
1. **Validated mixed structured owner and authored body Save/Undo (A12/A02).**
   Historical `VALIDATION_V536_RAW_COPY_SAVE.md` and
   `V536_ATOMIC_REMAINING_COMBINATIONS.md` record earlier raw-text combinations.
   The latest explicit user rule supersedes direct proprietary declaration
   file editing: native `$definition` stays read-only, C# source text remains
   editable, and declaration changes must be typed semantic commands validated
   against the native model. Restore the missing atomic composition of those
   commands and body/copy edits, not a raw `.celem` editor. Client-only drafts,
   target-only overlap, direct Save without self-Review, original bytes intact,
   and explicit Build remain required.
2. **Private native graph relocation and explicit ABI lifecycle.** The legacy
   `V536_ROW7_REMAINING_BOUNDARY.md`, `V536_I5_6_COPY_INHERITANCE_SCOPE.md`
   and v821 describe owned private nested edits, explicit callee ABI rebind,
   insertion/route/enum and retained child source. Supported copied native
   serial graphs now support qualified insertion, exact owned original and
   inserted cell/compound removal and restoration, and typed value pins.
   Private relocation, unproved whole-method/branch/async topology and
   explicit dependency-closed ABI rebind (including ref/out) remain; never
   infer an arbitrary contract or authored C# rewrite.
3. **Verified production boundaries, not new local UI.** Native Windows for
   the accumulated recovery, physical secure local LAN/reconnect and live
   Agent consent, Android SDK/device execution, exact v821 reference visual
   comparison and undecided marketplace/mod policy are independent
   environment/authorization or semantic gates. Do not invent or enable them
   as part of local restoration.

These are feature gaps, not a demand to implement every possible type or
platform combination. Current work remains local-only on the pinned Windows
regression version.

### Exact same-Module native whole-method import context (local recovery)

A direct captured scoped common C# implementation may now retain its actual
authored alias for another required slot of the *same* proven managed
Module. Admission proves the unique direct module/default relationship,
exact native signature of every imported required slot, and declared
same-owner direct default provider; no external scope, guessed C# reference,
alias rewriting or inherited opaque import closure is accepted. The command
requires the selected owner to be attached to that proven module. The
generated whole-method Blueprint retains the native implementationContext
and exact import declaration, so actual calls continue to use the same
consumer object's other slot. Private declaration and slot still commit
and Undo as one journal group; direct source Save stays separate.

`private-method-context` actual Linux Chromium and native Build/Run 1 PASS
(101.8 s): exact original alias `Partner` resolves the other native module
slot, stale source refusal, changed copied method evaluates to 20, offline
group inverse evaluates prior provider to 13, independent owner value intact
and original bytes unchanged. Ordinary Save trace shows no original-source
or compiler/process access. This is direct common same-module method
context, not arbitrary external scope/import migration or private ABI
rewriting.
LocalWebProbe and NativeAcceptance win-x64 cross-builds both clean
(zero errors/warnings); Windows runtime and full cumulative suite not run.

### Native whole compound graph qualification acceptance

The same native provider graph-copy implementation also exercised the
existing qualified compound tree, not a flattened graph substitute. The
`whole-native-nested-copy` NativeAcceptance section verifies the imported
before/compound(inner,tail)/after graph's four independently re-homed code
records, qualified child IDs, stale source leaf rejection, independent
owner changes, closed child draft rebuttal of the grouped inverse, and
offline restart with native Build/Run of the copied and restored states.
Linux Chromium: 1 PASS, 120.0 seconds (the first development fixture
omitted the existing required node intent; the corrected specimen
passed). LocalWebProbe and NativeAcceptance win-x64 builds: zero warnings
and errors. This is a focused acceptance of the existing locked graph
copy, not a new claim that arbitrary copied topology or ABI changes are
available; native Windows and the full cumulative suite were not run.

### Private copied native serial structure (local recovery)

A captured whole native Blueprint copy now admits independently proven
serial insertion edges in its existing root and qualified compound scopes.
The original native copy receipt, imported contract and public slot remain
unchanged. Reuse the ordinary insertion/child source and visibility planner;
newly inserted code/compound descendants may be edited, removed/restored,
and are included in the exact private-slot Undo affected basis and durable
touch receipt. Archived scopes/inserted records are not emitted in Build
while the slot is retired, and restoring an inactive copy after restart
publishes the correct dynamic fields. No raw native file edit, source
reparse, compile or caller ABI migration on Save. The original copied
compound anchors and unproven original cell deletion, whole-method context
graphs, relocation, arbitrary new callee imports, and general private ABI
changes remain restricted.

Focused Linux Chromium and actual native Build/Run:
- private-blueprint-structure: 1 PASS 134.4 s; nested insertion, same-edge
  rebuttal, closed descendant draft on group deletion and whole-slot inverse,
  latest child body, independent owner/root edit, cold detached execution
  with child absent, slot retired, and full restoration.
- whole-native-graph-bindings: 1 PASS 48.1 s; existing typed copied pins and
  source-offline native execution retained.
- LocalWebProbe and NativeAcceptance win-x64 cross-builds (AnyCPU,
  no apphost): 0 warnings/errors. Windows native execution not claimed.

Historical raw `.celem` Save examples are not an outstanding request to
restore raw declaration editing: current explicit rule disallows it.
Continue semantic-only structured/body transaction composition.

### Mixed semantic compound and authored C# Save/Undo (local recovery)

The workspace's "구조 · 본문 묶음 저장" action selects locally dirty
fields (including closed documents) from the canonical dirty-object index.
It accepts one existing proven compound presence (native imported or
inserted/copy-owned compound) **or** one complete writable native typed
compound root, plus one or more distinct admitted existing common C#
source targets, at most eight primary targets and 64 incl. exact affected
basis. Only selected IDs, confirmed versions and affected identities are
sent for preflight/consent; no draft values or dirty list. Existing
scope/declaration/typed validators independently prove the same combined
receipt live and during detached reconstruction. One invalid member,
stale basis or peer rebuttal preserves every local draft; only durable
confirmation publishes per-target deltas. The retained journal derives
the exact inverse via the same group route, retaining a proven virtual
true presence on first deletion and original source bytes (including
CRLF, despite textarea normalization). No Review for human Save, no
mutations of original native files, no ordinary compilation, no raw
`.celem` editor or writable `$definition` target.

Actual Linux Chromium and explicit native Build/Run PASS:
- mixed-private-body (117.3 s): composed copied native compound deletion
  plus existing common C# edit; source-offline inverse restored latest
  child data, virtual prior true, source's CRLF and private slot identity.
- mixed-graph-body (41.6 s): original native compound/body, closed peer
  conflict, invalid last value refused as a whole, unrelated property
  commit, stale refusal, exact cold CRLF inverse and peer rebuttal.
- mixed-data-body (37.4 s): native named compound root and exact derived
  path changes, peer draft collision and retained wide integer on inverse.
- LocalWebProbe and NativeAcceptance win-x64 cross-builds with AnyCPU and
  no apphost: 0 warnings/errors. Native Windows and full suite unverified.

New compound creation combined with body edits, multi-structural receipts
and arbitrary schema/contract/ABI-changing combinations are not inferred
from these exact existing-structure groups. Those need their own native
dependency closure and Undo proof; raw proprietary file changes are not
a remaining feature request.

### Original copied native cell and compound lifetime (local recovery)

Extend the earlier inserted-private-cell proof to the original captured
copied serial tree itself. Eligible original non-entry, unreferenced void
code/compound nodes have exact incoming/outgoing edges, no inputs or
public outputs, native lowering proof, and stable qualified IDs. A
compound presence affects all original and confirmed inserted descendants,
nested presence and edge reservations; child source persists at its last
confirmed values. Parent presence participates in ordinary body and
insertion guards, including a mandatory entry leaf in a nested frame.
Do not delete through already changed incident edges or unproved output/
ABI dependencies. The stored initial copy provenance remains immutable;
the accepted topology is a projection of the same journal, not rewritten
source. Missing durable source/marker records cannot be interpreted as
virtual presence or binding defaults during whole-copy inverse.

Focused Linux Chromium and explicit native Build/Run:
- private-original-structure: 1 PASS, 129.5 s. Original qualified ordinary
  cell and composite removal/restore, two independent closed-draft rebut
  paths (original and newly inserted descendant), retained incident edge
  refusal, inactive whole-copy state and restoration after source-offline
  restart, actual native execution.
- private-blueprint-structure: 1 PASS, 63.8 s (regression).
- mixed-private-body: 1 PASS, 42.4 s (regression).
- mixed-original-private-body: 1 PASS, 46.0 s. Original copied compound
  presence + existing independent C# body, exact virtual prior and CRLF
  inverse, duplicate confirmation receipt idempotence, actual runtime.
- Previous mixed-save revision also passed the existing instant-table
  group and native typed inverse regression (41.8 s).
- LocalWebProbe and final NativeAcceptance win-x64 cross-build, AnyCPU
  without apphost: 0 warnings / errors. Actual native Windows not run.

Next actual legacy parity gap: the supported v536 mixed new-copy receipt
plus owner description/typed value/structural requirement edits, including
new compound insertion with separate body. Compose existing exact
semantic plans, not raw .celem edit. Private cross-frame relocation,
unproved whole-method graph topology, and explicit callee ABI mapping
remain separately scoped. No new arbitrary conversion or external
contract edit is claimed.

### New private slot copy with an existing owner value (local recovery)

The mixed workspace Save can now select a private provider copy and an
existing data field of that **same actual slot owner**. Its marker, complete
native copied graph/source receipt, slot binding, and owner value are one
atomic journal frame, validated both in the live server and detached
reconstruction. Initial name reservations are virtual, and a cold retired
archive is authorized only by the exact same slot/feature/owner/module
receipt. No raw declaration edit. The inverse derives the previous value
and exact slot/archive relationship from retained confirmed history; a
changed owner value/slot refuses the inverse rather than overwriting it.
The typed-root planner is composed as an exact separate owner receipt;
the first acceptance below exercises an existing captured scalar. No
arbitrary owned-tree lifecycle or dependency-changing declaration is
inferred from this combination.

- mixed-private-owner: Linux Chromium 1 PASS (137.9 s, including Release
  build); closed owner draft rebuttal and invalid final value refusal with
  zero partial frames, original bytes and Save trace, one eight-change
  native frame, latest copied child across two offline restarts, combined
  inverse and redo, explicit actual Build/Run before/after.
- LocalWebProbe and NativeAcceptance win-x64 cross-builds, zero warnings
  and errors, no native Windows claim. No full-suite claim.

### Mixed native compound creation and copied private relocation (local recovery)

- Same-owner compound root: the complete admitted typed owner root and its
  exact derived path receipts can accompany a new private slot copy.
  The first combined Build exposed an intermediate native registry with
  the owner already bound to a provider not yet registered. The explicit
  detached reconstruction now materializes the confirmed function and
  provider declarations before attachments/typed candidate validation.
  No change to ordinary Save source/compile boundaries.
- Existing copied serial private scope: insert an eligible native compound
  (two ordinary code children with qualified identities) and edit its
  actual owner scalar in one confirmed group. On initial group inverse,
  the inserted compound is retained and hidden by its native presence,
  with the latest child source retained; only the exact prior owner value
  is restored. The next inverse restores the complete group. An unrelated
  object, arbitrary file edit, stale owner or unproved edge is refused.
  The same validated composition permits existing compound presence plus
  owner data; exact primary replay of new compound confirmation is
  idempotent even when the original edge is no longer available.
- Copied serial graph relocation uses the pre-existing native bounded
  relocation stack. Same-scope moves preserve the qualified IDs; a
  supported cross-scope void/no-input copy derives independent native
  IDs and definition hashes. It does not masquerade as an identity-
  preserving cross-scope move. Affected source and edge identities are
  notified before value submission. Inactive entire slot copies do not
  materialize relocation records; the exact archived records are
  republished on restoration after cold restart.

Actual Linux focused Chromium + native Build/Run:
- mixed-private-typed-owner: 1 PASS, 96.6 s: named-leaf rebuttal, complete
  root and copy receipt, exact 9007199254740993 inverse, detached Build
  and actual slot provider on both revisions.
- mixed-private-graph-owner: 1 PASS, 148.6 s (final rerun): initial compound
  insertion and owner edit one frame, exact confirmation replay, closed
  owner and descendant draft rebuttal, source-offline inverse/redo and
  latest descendant body with real Build/Run.
- private-copied-relocation: 1 PASS, 144.1 s: stable same-scope compound
  move, cross-scope independent code copy, closed-draft rebuttal,
  actual runtime, complete slot retirement and archive restoration across
  restarts, native relocation Undo retaining latest original source.
- LocalWebProbe and NativeAcceptance win-x64 cross-builds, zero warnings
  and errors. No overall parity or Windows-native claim. Unproved cross-frame moves,
  arbitrary method-context/branch/async graphs, declaration/owned-tree
  lifecycle mixed with copied graphs, and general function ABI migration
  remain separately gated. Raw proprietary definition remains read-only.

### Large remaining feature groups after the mixed private recovery

1. A10/A11 native graph dependency closure, not speculative new editor
   gestures: the original V536 wrapper call ABI with explicit complete
   input/output correspondence, forwarded private frame contracts,
   several uses/targets and opaque authored bodies, and original native
   branch/enum/async copied scopes. Keep public override ABI fixed.
2. A02/A04–A08 A12: dependency-closed mixed structural transactions
   (owned Information tree creation/type/lifecycle, schema/declaration
   relations and actual body changes). Preserve native private ownership,
   exact grouped Undo, conflicts and independent edits; no raw declaration
   file editor. Existing native scalar/compound, schema/contract evolution,
   pack transfers and closed semantic groups are verified slices, not
   reasons to reimplement them.
3. B editor functional parity: apply these remaining semantic operations
   through the existing workspaces/Views and native renderer contracts;
   exact v821 visual comparison is a separate evidence gate, not new
   invented controls. Keep already-restored Home, Finder/InstantTable,
   runtime pack, Experiment and package workflows.
4. C/D physical LAN secure transport/reconnect and full native Windows
   cumulative verification, live explicitly authorized Agent/device
   consent, Android SDK/device execution, marketplace/mod/distribution
   remain real product/authorization gates. Do not replace these by
   cross-builds, public exposure, fabricated policy or local mock claims.

Priority remains the first three actual native local gaps before external
integration. The Windows test branch is intentionally pinned.

### Closed newly authored call ABI in a native copied private scope

The completed focused slice admits an explicitly selected newly authored
ordinary callee through the copied implementation's own exact native pack
scope. Captured import contracts remain immutable. A single-target native
serial private Blueprint can add that call and participate in the existing
closed-source tracked-call contract migration: exact parameter identity,
explicit typed value for an added parameter, unchanged public override
contract and retained other bindings. The detached Build accepts the
canonical generated import only after proving both exact copied native
locators, active owner slot, original declaration bytes and registered
implementation identity. No raw proprietary file edits or compiled code
on Save. A retired private slot blocks contract migration until restored;
the exact saved call, binding and graph archive survive its inverse.

Actual Linux Chromium + native Build/Run: `private-call-contract`,
1 PASS, 78.8 s. Closed peer draft rebuttal, invalid binding refusal,
single atomic migration, native unnamed import ABI plus named graph
binding, cold archive retirement/restoration, grouped contract Undo and
reapplication, final actual slot execution returning the expected result.
The last explicit instrumenting C# body change correctly makes future
unproved migrations unavailable. LocalWebProbe and NativeAcceptance
win-x64 exact cross-builds: 0 warnings/errors. Native Windows and full
suite are not claimed. Prior development failures (UI decision was on
the primary contract editor; missing exact detached owner proof; incorrect
expectation of named native import parameters) were corrected and not
counted as PASS. Multiple copied variants, shared call sites and captured
wrapper ABI changes are the remaining dependency-closure work.

### Multiple private native callers with a shared target declaration

One exact locally assigned **all-native** copied Blueprint set can now
admit a newly authored closed-contract callee in its individual serial
common/windows/linux (or approved portable) graph scopes. The copied
public slot contract and original captured imports are unchanged. The
tracked-call migration requires explicit per-site typed bindings for
every caller, including several uses within one graph. The existing
native graph validators build the complete candidate in memory before
one durable journal frame. An inactive owning slot blocks its linked
functions' migration controls; a bounded reverse index publishes the
change to those exact functions without scanning the project.

The detached Build unions canonical imports once at the **one registered
implementation declaration**. All copied target locators, original
declaration bytes, owner-slot receipt, body target map and captured
imports must match, and conflicting aliases or signatures refuse the
entire Build. A mixed converted-C# / native copied body set, arbitrary
external/captured ABI replacement, missing target, unknown source or
unproved context does not acquire this capability.

Actual Linux Chromium and explicit native Build/Run: new
`private-shared-call-contracts` 1 PASS (156.4 s). Four native sites
(two common, one Windows, one Linux), exact retained captured Scale
import, omitted and incorrectly typed added argument refused as a
whole, closed specialized argument draft rebuttal, independent owner
draft retained, one six-change contract/consumer frame, cold slot
retirement/restoration, native contract Undo and reapplication,
actual selected common/Windows/Linux target execution (Linux host),
source bytes unchanged and no original/compiler access on ordinary Save.
`private-call-contract` 1 PASS (67.9 s) regression. Native Windows
runtime and full cumulative suite not run. LocalWebProbe and
NativeAcceptance exact win-x64 builds: zero warnings/errors.

### Typed owned Information structure, declaration relation and C# body in one Save

The native owned-Information command can now be composed with one or more
already admitted, separate captured common C# body targets and optionally
one existing Category/Concept containment/use relation. Its exact native
tree receipt is the prefix of a single confirmed frame. The remaining
targets must be known, disjoint declaration/body identities with existing
versions; each relation uses the existing native relation validator and
each old/new C# body has a positive closed literal-return proof. No new
definition, opaque source inference, raw declaration edit, or unproved ABI
is accepted through this group. The prior single/group validators remain
authoritative. New tree leaves use the exact native plan only. Ordinary
Save still performs no source reads or compilation.

The workspace's existing mixed-save panel selects the actual local
drafts (friendly relation/owned property labels) and negotiates only the
target/basis IDs before submitting any proposed values. Group Undo
reconstructs the exact archived tree and previous relation/body values,
including independent later owner values; changed members or stale
bodies/relations block the entire inverse. The known native tree command
is not replaced by arbitrary declaration text. Detached Build consumes
the complete confirmed group at its explicit revision.

Linux Chromium and native Build/Run: mixed-owned-structure (106.4 s,
1 PASS final UI rerun), closed relation and owned-child peer rebuttal,
opaque-tail atomic refusal, exact prior receipt replay, native
create/extend and relation/body updates, cold grouped Undo/redo, later
leaf refusing stale group Undo, independent edits and source comments
preserved, zero source/compiler activity during ordinary Save.
Standalone owned-tree-lifecycle (61.3 s) and captured-owned-tree-lifecycle
(50.1 s) also passed. The mixed **captured** tree reset variant is still
being checked separately, not counted as complete.

An earlier private-copy guard (77347f1) also blocked initialization of
the existing ordinary managed target Blueprint. The narrow correction
uses the existing exact registered target graph receipt planner, including
path reservation and every change/version/value, at the function
validator. No generic unregistered graph/node write is enabled. Actual
managed-shared-calls recovered: 1 PASS (185.4 s), including archived
Windows graph and native shared call migration rewind/re-execution.
The initial 500 and focused diagnostic failures were not counted.
LocalWebProbe and NativeAcceptance win-x64 exact cross-builds: 0
warnings/errors each. Native Windows and cumulative full suite not claimed.

### Captured owned tree conversion and the exact common/Windows/Linux body set

The same native mixed group now also accepts captured, already admitted
Windows/Linux C# body targets (not new target creation or presence
replacement). The common and specialized body fields remain separate
semantic targets even on the same implementation. Each specialized
body's ordinary target-lifetime receipt is validated against the same
pre-state, including its native presence guard in the exact target-only
basis. At most five selected primaries: one owned tree, existing closed
literal-return body source(s), and optionally one known native
Category/Concept relation. No arbitrary external/captured ABI migration,
arbitrary source/declaration rewriting, new provider, or new target
creation via this group. The previous ordinary validator is otherwise
unchanged.

Linux focused native acceptance on the combined code:
- mixed-captured-structure, 1 PASS (215.0 s; final uninstrumented):
  real captured native per-property tree, explicit string-to-int member
  reset, no silent implicit conversion, closed prior-path draft rebuttal,
  exact current value and schema identity/comment/icon, relation and
  literal body in one accepted group, original typed path/value and
  body restored on offline restart/Undo, redo and actual Build/Run.
  Two preliminary executions stopped at the exact group-scope preflight
  before any structural commit (one confirmed prior leaf edit only);
  diagnostic and final uninstrumented executions then passed. The
  transient refusal was not counted as PASS or claimed eliminated.
- mixed-owned-target-bodies, 1 PASS (192.3 s): real configured native
  common/windows/linux C# target body changes with one tree and existing
  relationship (seven exact journal changes), both specialized
  presence guards in no-value proposal, closed Windows-body draft
  rebuttal, independent owner field, source-offline native grouped Undo,
  actual target builds before and after restoration returning 12/13/14
  and 2/3/4 respectively. The initial intentionally refused invalid
  Linux target fixture mapping was corrected to the exact native
  Confectory.Build.DotNet::Linux mapping; no admission relaxation.
- Six preceding mixed/owned/declaration focused regression sections
  passed: mixed-owned-structure, owned-tree-lifecycle,
  captured-owned-tree-lifecycle, mixed-graph-body, mixed-private-owner,
  semantic-relationships.
- LocalWebProbe and NativeAcceptance win-x64 builds both 0 warnings and
  0 errors. All actual runtime/Chromium results above are Linux host;
  the Windows target uses the approved Portable mapping. Native Windows
  runtime/full cumulative suite remain separate evidence gates.

Further existing native work: explicit ref/out and forwarded wrapper ABI
with complete private multi-copy/target closure, arbitrary native
branch/async copied scopes only when proven, and independently proven
multi-declaration/schema/copy groups instead of raw proprietary text.
The newly admitted mixed group does not claim these other combinations.

### Captured mixed group preflight and response ordering

Investigation of the two previous generic mixed_save_scope refusals:
seven fresh instrumented Linux Chromium runs reached the exact captured
tree group (owner marker v0, untouched declaration/body v1, latest
captured leaf v2), submitted the no-reset command, refused the structural
change and passed the complete original peer rebuttal, restart, Undo and
native Build/Run. The earlier generic preflight failure itself was not
reproduced; its exact cause cannot be assigned retrospectively.

The strengthened acceptance exposed a real adjacent race. A failed
submit broadcasts cancellation before its HTTP rejection may arrive.
Previously the author processed that event as the terminal group
result, released the field locks and obscured the precise failure
message. The next edit could start while the original submit was still
in flight. The author now retains the group and field locks once submit
has begun until the exact HTTP receipt or transport failure; an ordinary
peer rebuttal before submit still releases the group. No proposal or
commit rule changes and no client draft values in preflight.

The captured test now checks the actual initial confirmed leaf/body/
declaration, explicit stale selected-target rejection, and exact 409
native no-reset submission rather than accepting any refusal. It holds
that response until the cancellation event has actually been handled,
checks the author remains locked, releases the response, then runs the
unchanged overlap, structural commit and offline Undo/redo assertions.
All three uninstrumented-production / ordered-response tests passed
(69.1, 84.9, 70.2 s). The diagnostic distinguishes unsupported group,
unavailable target and stale selected version with only request index,
no values or private identifiers. This eliminates the reproduced
receipt/event race, not a claim to have recreated the prior unavailable
preflight. The prior confirmed journal and remote Windows pin remain
unchanged.

### Native copied call ref storage and serial After forwarding

Restored the exact native value/ref contract migration for an admitted,
detached authored function. One parameter may change between value and
ref without changing its name, type or position; all other parameters,
return and existing out parameters stay identical. The callee's
confirmed body must be a closed read-only parameter expression or
literal, with explicit bounded literal assignments to every out.
No arbitrary C# rewriting, inferred storage, ref writes, out deletion,
or mode-bearing signature reorder is enabled. Each actual affected
native call must supply an explicit compatible storage binding.
The prior binding is archived by its exact semantic identity for Undo.

In the captured scoped serial Methods profile, users may select the
native default After forwarding wrapper when inserting a supported
call. Its source, hash and helper list come from BlueprintCallAfter,
not the client. The same wrapper is regenerated against the changed
contract only when it is exactly the native forwarding form. Existing
opaque/non-default wrappers remain outside this migration. The native
graph and lowerer validate all bindings before a single durable
receipt; ordinary Save still does not compile or reread source files.

NativeAcceptance `private-ref-forward-contracts` passed in Linux
Chromium (187.9 seconds). It copied three common/Windows/Linux graph
variants, inserted actual forwarding calls with two retained out
parameters, verified a closed peer draft rebuttal, refused missing and
non-storage per-call bindings, confirmed all three sites in one frame,
verified binding identity transitions and wrapper hashes, restarted
and undid the group, then reapplied it. Explicit detached CLR
Build/Run of the common and Windows Portable mapping and native Linux
target reported actual outputs 72, 73, and 42 (the latter from the out
port), preserving source bytes and the no-compiler/no-source Save
trace. These are Linux host results, not a native Windows run. This
is not arbitrary captured ref/out contract authoring or arbitrary
user-authored After wrapper migration.

LocalWebProbe and NativeAcceptance win-x64 cross builds passed (both
0 warnings, 0 errors). Native Windows execution and a fresh complete
cumulative run remain separate gates.

### Multiple private copy receipts and complete captured owner value

The existing native private slot-copy transaction can now compose
distinct copy receipts on the same admitted owner with one existing
scalar or complete typed value root. Every copy and the owner edit are
planned against the identical confirmed pre-state. The validators
require the exact whole ordered receipts, separate function slots,
implementation names, graph scope identities and native source paths.
Name/path claims and archive restoration permissions are checked per
copy; common module dependencies are deduplicated. A copy group may
create all its implementations, or toggle an exact group of archived
implementations together; creation and opposite lifecycle directions
cannot be mixed. The existing journal remains the sole authority.

The allowed format is bounded to at most three copy markers and one
owner root, still subject to the existing 64-target receipt/basis limit.
The verified scenario uses two private copies (one captured nested
native Blueprint, one captured C# converted implementation), plus
a complete captured owner compound root including nested/array data.
The earlier standalone and single-copy paths are not removed.
The existing opaque external-source guard is unchanged: a later
unproved source dependency can block a group inverse rather than
risk a reference to a retired implementation. Literal body changes
can safely remain in their respective archives.

This is not yet a transaction that changes the private Information
schema declaration topology and creates new Module provider slots
simultaneously. Native owned-tree admission currently proves a
module-free owner-specific schema closure. Combining that proof with
Module attachment and arbitrary authored source references would need
a separate positive dependency proof, not a relaxation. No raw
proprietary declaration edit has been exposed.

NativeAcceptance `mixed-multiple-private-owner` passed first in the
separate multi-copy development checkout (211.6 s), then on the
combined response/ref-forward/multi-copy candidate (176.6 s). The
combined test requires the actual second-copy HTTP 409 rejection,
unchanged journal/all three drafts and no new IDs; a closed peer
compound leaf draft can also rebut. Successful creation changes
both provider bindings and the compound value in a single frame.
After independent literal edits to both copied bodies and owner
Name, cold grouped Undo and redo produce actual native CLR outputs
9,35 -> 7,22 -> 9,35, restore the exact wide value
9007199254740993, and retain both latest bodies and Name. A later
opaque cross-copy source change explicitly blocks the next inverse
without changing either slot or the journal. The source-offline
Build/Run and Linux Save trace verify original bytes preserved and
no original source access/compiler during ordinary Save. Combined
LocalWebProbe and NativeAcceptance win-x64 cross builds succeeded
with 0 warnings and 0 errors. Only Linux runtime evidence is claimed;
the published Windows acceptance revision remains pinned.

### 65dbe32 feature-level scope reconciliation

See [RECOVERY_SCOPE_AUDIT_20261211](RECOVERY_SCOPE_AUDIT_20261211.md)
for the explicit earlier-implemented workflow versus confirmed planned
product direction comparison. It identifies actual local gaps (same-owner
multi-body/return consumer transaction, existing captured wrapper refresh,
node helpers/typed code contracts, individual-action internal flow,
public root execution/explicit async transition, and native primitive
owner/copy composition). It distinguishes each from arbitrary ref/out/
wrapper permutations and deliberate protection/authorization boundaries.
Current standalone and bounded verified workflows must not be reimplemented
as if absent. The new 191-section regression is independently tracked;
this document is not a claim of a completed full run.

### 191-section regression: first diagnostic continuation

The no-argument full C# runner was started at frozen product 65dbe32,
with the verified ElementView 195-resource bundle and installed
BrowserWasm SDK. It completed the first 18 named sections (23 PASS
lines, 958.7 s elapsed including the failed section), then correctly
stopped at `private-blueprint-structure`. The older test still asserted
that *no* private relocation field was projected. Commit bc42f1f had
intentionally restored bounded native private relocation in a later
slice; the new product behavior is not a write-authorization defect.

The test now waits for the eligible copied owner relocation command,
requires reader write refusal and an actual supported move choice,
checks that moving the original entry cell is not advertised, and
submits the invalid entry move through the real proposal/submit
sequence. The exact HTTP 409 diagnostic, unchanged managed bytes,
retained draft, cancellation and original compound insertion/
deletion/closed-peer/restart/Build assertions are all retained.
The new complete `private-blueprint-structure` passed as the first
section of the diagnostic suffix. No production source was changed.
The first 18 completed section receipts are preserved separately,
not discarded or counted as an uninterrupted success. The same
product continues at the next actual section; the aggregate must
use exact ordered distinct completed section names and identify
any remaining/failed/skipped sections. This is not a full PASS claim.

### 191-section regression: second diagnostic continuation

The first continuation completed seven further named sections, including
the corrected private topology scenario and the complete ref/forward
contract test, then stopped at `managed-shared-calls` after 511.4 s.
The exact failure was the author's return-binding DOM control changing
availability between the harness readiness observation and selection.
The retained synthetic journal contains 11 complete checked frames:
the tail call insertion is durable, no subsequent root return binding
was submitted. The reader's acknowledgement alone did not establish
the author's graph and structural projection cursor had finished.

The scenario now waits for the author's own exact insertion receipt,
graph revision with the actual new producer, satisfied projection
cursor, idle writable binding, and the exact typed node option for
each of its three subsequent return bindings. It retains existing
conflict/rebuttal, contract remap, archived consumer, journal and
actual Build/Run assertions. The corrected `managed-shared-calls`
passed at the beginning of the second continuation. This is a test
synchronization correction only, not a disabled permission check or
relaxed storage condition. Product code remains byte-identical to
65dbe32. Aggregate completed/remaining names and original failures
are preserved in separate run records; no uninterrupted full-suite
claim. Registry count remains 191.

### Complete partitioned regression and G1 restoration (2026-12-11)

The audit [RECOVERY_SCOPE_AUDIT_20261211](RECOVERY_SCOPE_AUDIT_20261211.md)
records the exact 191 functional sections + separate performance section
(216 + 2 PASS lines), six staged run outcomes, three harness corrections,
actual virtual icon dependency Worker fix (5013d52), and focused adjacent
rechecks. The first 132 functional cases preceded that product correction,
59 followed it; no skip, final suffix exit 0, both actual WASM paths,
latest win-x64 builds clean. This is not an uninterrupted single-version
run. Evidence and exact cumulative recovery patch are independently retained.

G1 bounded body-only workflow is now real: the original native
Information ownership rule (direct contain-function plus the generated
owner-qualified name) indexes distinct captured, directly authored,
single-common C# implementations at admission. A personal draft group
may select 2–8 of those with the same owner and save them as one direct
confirmed journal frame, no unrelated structural root. Server permissions,
active native ownership, original source text target identities and ordinary
source validator are still authoritative; other owners and merely included
functions are refused. Actual Build consumes exact authored text and
preserved public/native alias contracts. Group Undo uses the existing
authoritative history and independent edits remain intact.

NativeAcceptance `shared-information-bodies`: real Chromium, 1 PASS,
129.4 s, actual two-body shared caller and source-offline Build/Run.
Also `mixed-graph-body` 73.4 s, `mixed-captured-structure` 66.9 s,
`mixed-owned-target-bodies` 83.7 s: each 1 PASS, exit 0.
LocalWebProbe and NativeAcceptance win-x64 build each 0 warnings/errors.
New registry is 192 functional sections plus performance. These are
focused G1 regressions, not a fresh 192-section full run. G2 explicit
return/nominal contract with named consumer correspondence, G3 existing
wrapper rebind, G4 helpers/node contracts, G5 internal flow, G6 root
branches/async switch and G7 exact wide mixed native scope remain.
Native Windows runtime and user projects remain untested; remote
work/current remains 7426dc73, no push.

### G2 first native return correspondence slice (2026-12-11)

Explicit return contract replacement is now connected to the existing
closed-source ordinary dynamic function/Blueprint migration. All input
and out parameters retain their exact type, identity, role and order.
For each actual old-return consumer, the user supplies one existing
compatible named out and a directly authored replacement C# body.
The server plans exact marker, contract, two site, body and two binding
deltas together, validates the native lowerer without compiling, and
publishes confirmed values only after one durable frame. No inferred
conversion. The corresponding virtual inverse exception is limited to
an exact past binding from the journal's native inverse index; live
single-field editing still rejects incompatible types. Subsequent
changes to a migrated binding/body or additional call sites block the
old inverse instead of reverting independent edits.

Real Linux Chromium `explicit-return-migration` 1 PASS, 88.2s:
int→bool with an existing out int, two caller graphs; old result 7,
new result 42 from explicit out, independent caller edit, Undo result 9,
redo and later consumer edit (17) preserved on stale inverse refusal.
Existing connected-contract-migration 4 PASS 169.6s,
private-ref-forward-contracts 1 PASS 93.6s,
shared-information-bodies 1 PASS 40.2s. Both win-x64 builds clean.
Scope remains ordinary direct tracked single call per graph, supported
int/bool/string signatures and positively proved direct body. The
historical captured same-Information long/double shared chain and
nominal/private/registered return contracts are not yet represented by
this slice. G3–G7 remain open. Registry 193 functional + performance;
no new full-suite or Windows-native claim, remote 7426dc73 stays fixed.

### G3 first explicit After reapplication slice (2026-12-11)

Existing confirmed forwarding call markers now accept an exact
`wrappers` correspondence only inside the admitted native contract
migration. The user selects actual graph/marker identity and supplies
After source and helper text. Existing authored wrappers must be
explicitly reapplied rather than silently regenerated. Native
BlueprintCallAfter derives the hash/structure from the new exact
contract; bounded pure int result computation and a single explicit
pure static helper are recognized, not arbitrary C# source inference.
Ordinary insertion and default forwarding remain separate. The exact
group inverse preserves prior default versus authored source selection.

Real Linux Chromium `explicit-wrapper-migration` 1 PASS, 159.1s:
three private copied common/Windows/Linux native graphs, complete typed
value/ref mapping, omitted/invalid wrapper refusal, closed-peer rebuttal,
source-offline replay and inverse, actual CLR results 77/79/42.
Related `private-ref-forward-contracts` 1 PASS 121.0s,
`private-shared-call-contracts` 1 PASS 90.8s,
`explicit-return-migration` 1 PASS 88.1s. Both win-x64 builds clean.
Captured opaque/registered wrapper admission, a separate ordinary
frame draft combined with this contract operation, arbitrary helper
proof and other unproven ABI variants remain outside this slice.
Registry 194 functional + performance, focused evidence only; native
Windows and user-project execution untested, remote 7426dc73 fixed.

### G4 first protected helper-region slice (2026-12-11)

The existing native root switch profile may admit an explicit helper
region on a direct synchronous next leaf with no separate implementation
context. Source and helper region are two stable semantic targets. Strict
UTF-8 record literal replacement preserves every other byte in the private
explicit Build tree; the old Linux direct-file API remains four-field only.
No whole-file or declaration editor, no inferred code transformation.
Captured helper graphs do not expose scope transfer; nonempty helpers make
the closed C# dependency proof unavailable. Other old record descriptors
remain identical.

`native-helper-regions`: real Linux Chromium 1 PASS, 47.8s, two independent
confirmed region frames, same-helper rebuttal, reader disabled, original
source bytes unchanged, source-offline Build/Run and exact text restoration
after restart. Both actual server traces contain zero source/execve/compiler/
project-DLL observations after opening the confirmed journal (183/174
observed file/process syscall lines). The two preliminary harness failures
were uninitialized store before Build and an intentionally preserved rejected
peer draft not canceled before the independent helper Save; neither weakened
assertions nor changed production behavior.

Registry 195 functional + performance. Explicit new helper creation,
context/other graph profiles and typed code-node contract edits are not
implied. Native Windows not executed. Remote work/current remains pinned.

### G4 native typed node input continuation (2026-12-11)

The native code definition editor uses the existing grouped enum/body
reapplication engine and the same confirmed revision/target-only proof,
with a separate node-input semantic marker. One explicitly authored
int/bool/string literal input may be added to an eligible direct ordinary
synchronous switch-profile C# leaf; all prior parameter identities, bindings
and return type remain exact. No source rewrite or compiler on Save.
A definition/body pair is restamped only by the native lowerer in the
private confirmed Build tree. The same exact body-version guard protects
Undo, and post-edit scope transfer is refused until the composed proof exists.
Helper-bearing contract edits remain declined, and an authored helper is
accounted for in the opaque private-copy/reusable-removal source guards.
Copy of an admitted helper record refuses rather than dropping its region.

`native-node-contract`: real Linux Chromium 1 PASS, 86.5s;
explicit int amount=7 binding, wrong bool rejection, peer draft rebuttal,
one two-target frame, reader disabled, source-offline native Run
(typed-input=7), restart/Undo (switch-yes), redo and independent later
body (later=7) disables stale inverse. Linux traced ordinary Save asserted
no source/compiler/project DLL. Product and C# NativeAcceptance win-x64
builds both 0 warnings/errors; native Windows not run. Registry 196
functional + performance; no new full latest-suite claim. G4 still lacks
wider existing typed output/consumer reconciliation, nested/nominal/ref/out
forms and helper-bearing contracts. G5–G7 remain open.

### G7 bounded wider private-copy group (2026-12-11)

Restores the original 1–8 explicit private-copy count for the existing
proven same-owner scalar/complete typed root combination. Both the
browser selection, native group proof and mixed-basis endpoint agree
on at most eight distinct private copy markers plus one owner value.
Other mixed group sizes are unchanged; the global 64 target/basis
cap, exact derived record/slot validation and exclusive owner/module
guards remain unchanged.

`wide-private-owner`: actual Linux Chromium 1 PASS 105.4s.
Eight independent registered native function donors (actual distinct
native slots), closed owner dirty-field rebuttal, exact single group
receipt with eight markers, independent latest private body (99) and
other owner value retained, source-offline native Build/Run
1,2,3,4,5,6,7,99; grouped inverse 1,2,3,4,5,6,7,8; redo restores 99.
Actual server trace has zero source/compiler/execve/project-DLL events
after opening the journal (220 observed file/process syscall lines).
The initial wide request uncovered an inconsistent old eight-primary
endpoint cap: exact mixed_save_scope refused before proposals. Only the
specific private-copy group may now have nine primary targets, and the
actual combined 64 cap remains.

New primitive field declaration/parent/module composition with copy
and final slot validation is still separate. No arbitrary owned-tree
or ABI migration was added. Registry 197 functional + performance;
native Windows not run and no full latest-suite claim.
Adjacent `mixed-multiple-private-owner` 1 PASS 84.9s preserves the
original compound-value and invalid final-copy refusal. Product and
NativeAcceptance win-x64 builds: 0 warnings, 0 errors.

### G5 retained direct C# action inner flow (2026-12-11)

The original native retainedCode contract, not C# interpretation, now
wraps a directly owned existing ordinary synchronous root switch-profile
zero-input void leaf. The outer ID/definition/edges/contract remain,
existing exact code record is retained with native source identity and
SHA-256, a separately reserved qualified inner body record becomes the
single native child. The normal semantic journal atomically confirms
the lifecycle marker, exact original source touch and new/retained child
source. The old body is read-only when wrapped; the child is independently
editable. Source replay and explicit Build create only the active child
in a private captured tree. No raw declaration editor or original writes.
Exact prior-version inverse/redo restores the outer code node, and a
later child edit makes that inverse stale rather than discarding it.
Own local overlapping drafts require save/cancel; a peer's closed dirty
original is negotiated through the normal target-only path.

`native-inner-flow`: actual Linux Chromium 1 PASS 52.1s, closed original
draft rebuttal, three-target one frame, authorized reader cannot edit,
original offline Build/Run with native retained flow, restart grouped
Undo/redo, changed qualified child runs (inside-edit), stale inverse
refused, original bytes preserved. Linux trace asserts no ordinary Save
source/compiler/project DLL. Preliminary timeout was a harness anchor
mismatch: closed row's decision is routed to its actual dirty original
field, not the closed marker; fixed the harness without changing conflict
policy. Scope transfer with retained flow history remains refused until
combined proof. Original pre-Confirm preview, nested/protected contexts,
typed return/ref/out and selector conversion not implied. Registry 198
functional + performance. Native Windows not run.

Regression caught a real vertical drag visibility regression from the
new advanced node fields. They now sit in a local, collapsed disclosure
inside their respective native cell (automatically opened for a pending
conflict); the user explicitly opens it for editing. The unchanged real
pointer-drag acceptance passed without expanding its viewport:
`branch-transfer` 1 PASS 62.2s. Final post-fix `native-inner-flow`
1 PASS 55.2s, `native-node-contract` 1 PASS 53.1s and
`native-helper-regions` 1 PASS 43.9s, with actual disclosure interaction.
Product and NativeAcceptance win-x64 both 0 warnings/errors. No latest
full-suite or native Windows claim.

### G6 existing public execution return and selected native Task (2026-12-11)

Existing admitted native public execution branches have stable ID/name/value
and separate IExecutionInvoke metadata. The browser root return chooser
uses the existing native ValidateReturnSelections and exact lowering of
the selected graph, keeping the ordinary return binding byte-equivalent.
No public function declaration/ABI or caller rewrite, no new branch
introduced by a return selection. A separate selected ordinary zero-input
void next leaf in an already native async root can explicitly become a
Task through BlueprintCompletionBranch.Set and a user-authored replacement
body. Native definition hash and exact source hash are re-applied as one
two-target journal receipt; inverse requires the exact prior source/version
and no added completion wire. No inferred await, no compiler on Save.

`native-public-return`: actual Linux Chromium 1 PASS 94.7s. Native
IExecutionInvoke failure=13, restored success=7, none=0, with the same
ordinary IInvoke result 17 and identical data binding; target-only peer
rebuttal, invalid undeclared branch refusal, source-offline Build/Run,
restart and Undo. `native-async-node-edit`: 1 PASS 43.8s; selected leaf
explicitly awaited with ordered before/after actual output, peer draft
rebuttal, wrong source hash refusal, reader restriction, grouped exact
inverse/redo and source-offline actual executions. Both trace ordinary
Save isolation. Initial fixture omission of the required native node
intent was fixed without changing the established verifier.

Registry now 200 functional + performance. The previous full 191-section
partitioned result is historical, not a claim for this commit. The
bounded increment covers each G2–G7 audit row but none implies the entire
original row; see the precise remainder in RECOVERY_SCOPE_AUDIT_20261211.
In particular G6 new public branch definitions/provider-caller contract
migration and whole-function sync/async conversion remain. Native
Windows has not been run; remote work/current remains pinned.
Both product and NativeAcceptance win-x64 builds pass with 0 warnings,
0 errors (61.64s and 34.62s).

### G2 captured same-Information return chain (2026-12-11)

- Native captured, direct common provider/consumer declarations (including
  independent native parameter names and exact imports) now admit a
  positively proved closed C# subset for a bounded same-owner connected
  return group. Explicit long/double/Kind choices and complete affected
  bodies with exact versions update one semantic receipt. No inferred
  type conversion, source rewriting, raw declaration edit or compiler
  during Save. Unproved consumers and new opaque dependency receipts
  disable subsequent migration. Native graph source wrappers/adapters
  are explicitly excluded from closed-source admission.
- Actual Linux Chromium scenario verifies exact Kind identity mismatch,
  outdated C# consumer refusal, target-only closed draft rebuttal, one
  four-target frame, source-offline Build/Run (long 42/40/35/34;
  double 1.75/1.25/38/34; native enum results and preserved long out
  values), grouped Undo/redo, and independent confirmed data.
- 201 registered functional sections + performance. This is focused
  restoration, not a new latest full suite or native Windows execution.
  Captured Blueprint-consumer migration, other nominal return types and
  broader arbitrary authored dependencies are not included.
  Final focused tests: captured-information-returns 74.6s,
  explicit-return-migration 82.3s, shared-information-bodies 39.8s,
  each 1 PASS / exit 0; win-x64 product and harness builds exit 0.

### G3 captured native After and frame group (2026-12-11)

Captured direct common flat native Methods graph with exact previously
registered ordinary call/import and original After/helper source now
has a semantic editing group for that After and its one unique adjacent
authored C# frame. The native After snapshot and strict existing callee
signature are revalidated; the frame definition hash is preserved.
One journal receipt, no source/compiler during Save; actual explicit
native Build uses the approved source and reconstructed private graph.
No call ABI inference or new arbitrary file editing. Closed peer
draft rebuttal, invalid contract hash, independent object value,
source-offline replay, grouped inverse/redo and stale inverse pass.
Observed outputs: edited:18/7, restored 9/7, redo edited:18/7, later
independent frame source 18/7. Captured switch/registered target ABI
migration and wider copy/frame groups remain. 202 functional sections
+ performance; focused test only (no Windows runtime or full latest claim).
Final focus: captured-blueprint-wrapper 123.8s, imported-call-presentation
46.3s, explicit-wrapper-migration 93.6s, each exit 0 / 1 PASS.
Both win-x64 product and harness builds exit 0, 0 warnings/errors.

### G5 existing nested retained value/ref/out action (2026-12-11)

The existing native Switch private-frame graph now admits the qualified
direct ordinary C# leaf and retains/reforwards its exact input and
ref/out contract, original outer storage mode, data return via the
original native export, stable outer node ID and original record.
The new child is its own authorized versioned source. No heuristic
C# decompilation, input conversion or direct source mutation. Real
Linux Chromium and native Build/Run: separate ref/out outputs
10/30/20, same variable alias 20/40, unchanged after wrap and Undo;
explicit child edit gives 12/36/24 and 24/48. One three-target receipt,
closed local draft rebuttal, source-offline replay and exact stale
inverse after a later child edit. Original root void and code-node
contract tests preserved. The initial focused attempt reached the
late stale assertion but the harness had not set the rejected draft;
fixed the test setup, not the product assertion. Final focused
native-nested-ref-flow 67.0s, exit 0. 203 functional + performance.
Whole-body receiver/context, selector cases, wider exact nominal
and array values and original pre-Confirm preview remain. Native
Windows runtime and latest full regression not claimed.
Adjacent Linux sections native-inner-flow 57.0s, native-node-contract
53.0s, imported-control-flow 77.4s, each exit 0 / 1 PASS. Both win-x64
product and C# harness builds exit 0, 0 warnings/errors.

### G6 exact standalone root sync/async transition (2026-12-11)

A positively proved directly owned native standalone entry with one
original next int action and no captured caller can now explicitly
choose an async completion ID and Task body. The native function
metadata, graph profile/contract hash and selected record are
reconstructed from one confirmed semantic group only during
explicit Build. Original declarations remain immutable. The exact
existing synchronous caller inventory refuses the transition.
No ordinary compilation, inferred await or source rewriting.
Closed peer draft rebuttal, invalid completion, catalog completion
projection, one two-target receipt, actual await ordering
entry-before/entry-after, source-offline restart and grouped exact
sync inverse and redo. Final focused `native-root-async` 108.3s exit
0; 204 functional + performance. Native Windows and wider connected
caller/branch/retained-context conversions not claimed.
Adjacent native-async-node-edit 72.3s, native-public-return 65.0s,
both 1 PASS/exit 0; both win-x64 product and C# harness compile with
0 warnings/errors.

### G6 captured public branch declaration and explicit return (2026-12-11)

Exact captured directly owned native public root with one ordinary
action and a sole positively proved native direct C# consumer of the
ordinary and IExecutionInvoke interfaces. Add or remove one branch
declaration while keeping retained IDs/names/values and explicit return
selection; native metadata and graph hash are reconstructed only at
explicit Build. The exact consumer is a versioned target-only basis,
not a source rewrite, and a later changed opaque consumer disables
further contract migration. Real Chromium closed consumer draft
rebuttal, invalid retained branch mutation refusal, one two-target
receipt and actual native results branch 7→21→7→21, ordinary return 17.
Source-offline restart and grouped Undo/redo. 205 functional +
performance. No general or inferred C# conversion, raw .celem
editing, multiple/Blueprint consumers or Windows-native claim.

G7 wide owner structural copy remains an original verified legacy
requirement, not an arbitrary new feature. Current code prepares
the private provider against the existing attachment and only an
existing scalar/typed owner root. A new owner-specific primitive
definition plus parent/modules requires one validated final native
owner/slot/contract candidate and exact inverse across the affected
indices and materializer. The existing OwnedTree owner proof and
materializer intentionally exclude module/parent owners. Do not
relax them or save the parts sequentially. Existing 8-copy+value and
owned-tree/data-body groups remain available separately.
Final focused native-root-public 139.9s; adjacent native-public-return
72.2s, native-root-async 71.1s, wide-private-owner 70.5s, all 1 PASS /
exit 0. Both final win-x64 product and harness builds exit 0, 0
warnings/errors. This confirms the previous eight-copy+existing-value
G7 path remains intact, not the new structural composition.

### G7 final-owner native candidate (2026-12-12)

The original two-copy structural fixture now has an admitted direct
project owner path rather than separate attach/parent/schema commits.
One bounded operation selects an explicit compatible same-schema
local parent, one direct module, one new owner-private primitive
definition and value, and distinct required private provider copies
(up to eight within the existing 64 target/basis limit). The native
schema is separate from the shared schema. Existing owner data is
explicitly retained across parent selection; the validator stages the
actual final owner/schema/providers in the captured registry, proves
schema/type contracts and all required slot resolutions for admitted
targets, and checks the exact plan again on journal append/replay.
The same final receipt controls grouped inverse/redo; a detached
archive retains the exact module, slot and graph dependency versions
needed for redo consent. Later edits to the new field make the original
inverse stale. The ordinary Save never reads original files or invokes
the compiler; native materialization is detached and explicit Build only.

Final focused Linux Chromium `private-owner-wide-structure`: 1 PASS,
156.3s, exit 0. Two actual native private copies, new exact long
9223372036854775806, compatible parent and direct Module, closed local
peer draft rebuttal, invalid last copy refusal with zero partial frames,
single confirmed group, reader projection, independently changed
parent value/owner name/private body, exact grouped Undo and redo
after restarting with the original source offline, four actual
Build/Run checks including a subsequent exact long edit and stale
group inverse refusal. Original source bytes unchanged. Preliminary
redo failed because retired slot/graph dependencies had been omitted
from consent; corrected to include archived exact dependencies.
Both win-x64 LocalWebProbe and NativeAcceptance Release builds passed,
0 errors/warnings; no native Windows execution of this revision.
Registry 206 functional + performance; this is focused evidence,
not a new full-suite run. Multiple new definitions/modules, arbitrary
incompatible parent transformations and eight copies simultaneously
with structure are not established by this fixture. The earlier
eight-copy + existing value path remains distinct. No raw declaration
editing or inferred ABI conversion.

### 2026-12-12 · Confirmed Function discovery and recommended Worker entry points (P, A08/B06/C04)

The October 7 design and [shared entry-point explorer](../docs/ROADMAP_HANDOFF.md#later-shared-semantic-entry-point-explorer)
identify semantic discovery, Function invocation and task authority as
different operations. At `5c79e66` the Finder invocation already used an
approved native Function, but every object received the same list, inherited
owners were disabled, and WorkerTasks carried goals and actual targets
without optional starting locations. The 206 functional sections plus
performance at that checkpoint covered one production source version in
four segments with test-only corrections.

* The owner Home menu now uses the existing `editorContextMenu` registration,
  `Registry.Effective` for descendants, current public Function document and
  the native Planner at approved execution. A registered family shows its
  own effective providers. Explicit false on a child yields an empty menu.
  Unrelated selections keep existing reusable direct menu registrations.
  Resolution uses captured declarations. The browser requests the scoped
  list by selected ID only. The host checks the selected set, signature,
  provider and nominal input types before approval, then rechecks on the
  exact detached execution snapshot. Normal Save has no new hook.
* Top-level unambiguous selection still auto-binds. Manual compound fields
  can also explicitly select a compatible confirmed object. Double-use of
  a matching shape from another schema fails. Each binding retains its
  nominal member path and selected object ID through approval. Live
  references still require real ObjectModel instances.
* In an enrolled local supervision project, check Finder entries, open
  Helper → 감독 및 작업 관리 → Finder 선택을 추천, then assign a task.
  No recommendation is required. The assignment carries only the explicit
  IDs and basis revision from the UI for discovery. The host obtains public
  names, navigation edges in both directions and typed Function contracts
  from the same confirmed catalog. These enter the existing WorkerTasks
  specification as `recommendedEntryPoints`. Neither work locations nor
  permission grants derive from recommendations or open windows. The
  local bounds are 8 entries, 16 nearby links and 8 functions per entry,
  with truncation flags and an 8 KiB total projection budget. The task
  retains a revision-labelled snapshot, not live instructions after edits.
* Execution remains limited to the existing direct C# self-provider and
  supported by-value shapes. No new renderer, AI transport, automatic
  authoring or runtime inclusion rule. Inherited object eligibility does
  not approve arbitrary inherited implementations or provider overrides.
  Remaining priorities are wider approved pack-defined composition, optional
  asset authoring and scoped Helper integration. Autonomous exploration
  outside the supplied neighborhood and live provider calls remain untested.

Focused validation on Linux with Chromium 151 and .NET 10.0.401 passed
in five separate NativeAcceptance runs on the same source. The sections
were `semantic-entry-points`, `finder-context`, `experiment-comparison`,
`local-supervision` and `worker-scalar-proposal`. The independent CLR
result was `confirmed=6-3` with a private draft still present. The
supervision test traced ordinary Save without compiler execution or
project source access. Peer rebuttal, partial review, group commit and
restart passed. Both win-x64 Release cross-builds completed without
warnings or errors. No native Windows run or new full-suite run.

### Project Home and composed opening Views (B04/B10, 2026-12-12)

The opening-screen rules in [Multiple owned editor views](../docs/EDITOR_MULTIPLE_VIEWS.md)
separate the project default from menu presentation. Leaf Views already
supported that distinction. Compositions lacked it, and Home exposed only
the fixed bundle even when the standalone editor had a matching approved
Module. Both hosts now register the same loopback bundle routes.

* A local composition can declare an opening Grid and a menu Stack, or
  the reverse. A saved personal layout takes precedence. A second opening
  assignment is refused across leaf and composed Views, including restore.
  A legacy ambiguous default still falls back to the standard workspace.
  Opening and closing use the existing presentation instances and shared
  object drafts. The composition inverse includes the opening choice.
* An explicit native Function import in the View's scope obeys the original
  Planner binding order. The tested Grid returned row offsets 0 and 0
  with Function self-provision, even with a Module default. A complete,
  explicit pair of Grid and Stack providers matching the captured immutable
  Module is now retained through editing and reconstruction. Its role is
  locked. Partial pairs are excluded from this editor. Selecting a Module
  for display alone never inserts a runtime override.
* The real Home fixture used the same custom pack for two isolated
  BrowserWasm layouts and a separately approved CLR Run. The scoped Grid
  returned offsets 20 and 0. The job captured revision 5 (51), even though
  revision 6 (52) and local input 53 existed before approval. After source
  removal from the test path and withdrawal of the custom browser bundle,
  the workspace used fallback geometry and explicit Build/Run printed 52.
  Linux tracing of opening the second instance and saving found no project
  source access, project DLL access or compiler process.
* Only the existing geometry contracts and immutable approved bundles are
  supported. General executable UI, editable provider hot swapping and
  new runtime entry points remain outside this path. Pack-defined editing
  remains bounded by the existing typed object controls.

Five focused NativeAcceptance sections passed separately on the same Linux
sources with .NET 10.0.401 and Chromium 151. They covered `module-renderer`,
`composite-views`, `view-nested-lifecycle`, `project-views` and
`view-composition-create`. The run used the approved ElementView and
custom Module bundles. Both win-x64 Release cross-builds passed with zero
warnings and errors. No Windows native execution or new full-suite result.

### Optional Mesh Authoring from a supplied part (2026-12-12)

The October 5 common-production design permits existing art, a rigid
part attached to a selected bone and a 2D bake from the same 3D Motion.
The prior resource kind filter stored mesh bytes. The native Workbench
already sampled hierarchical transforms and showed finished pictures.
This increment connects those paths through the opt-in
[MeshAuthoring pack](../packs/mesh-authoring/README.md).

* Home offers Attach to the local owner when the admitted project has
  the immutable pack, a Rig and the supported Render document. A verified
  managed triangle OBJ and an explicit joint feed the confirmed pose.
  Preview reads check resource identity and hash and the Rig version.
  No transform is inferred from an object name or layer. The client keeps
  the attachment choice and camera local to the presentation. They are
  temporary choices and are not stored as project relationships.
* Front and side consume the same world positions at equal times.
  Mesh, wireframe, bone and overlay presentations are available. PNG
  baking excludes labels and bones. The other output is a posed static
  world-space OBJ. Preparing either uses the existing pending resource
  selection. Confirmation is separate from assigning that copy to a
  picture track. Direct Save uses the original Render document delta.
* The real Home fixture imported a tetrahedral part, staged and confirmed
  both outputs, and linked the PNG to the Open KeyPose track. With the
  fixture source moved offline, the restarted editor restored the image.
  A host-approved independent CLR program loaded the exact managed assets
  through ProjectResources, used the native Evaluate and Attach Functions,
  and matched Chromium geometry at 0, 0.5 and 1 second. RenderAuthoring
  selected the Opened frame. Both the PNG digest and decoded RGBA digest
  matched. Ordinary Save tracing showed no source, compiler or project DLL
  access and there was one project commit.
* The current projection is flat shaded and orthographic. The subset
  excludes material or texture loading, arbitrary OBJ directives, weighted
  skinning, persistent multi-part stacks, automatic generation from
  Concept or references, and animation-clip export. A separate 3D game
  viewport has not been implemented. The next design-backed step is
  reusable part bindings with distinct Part and Render layer identities.

Focused Linux validation passed in five separate runs of
`rig-mesh-attachment`, `rig-workbench`, `rig-picture-timeline`,
`rig-picture-runtime` and `typed-runtime-resources`. The runtime regression
started before final test additions and a presentation conditional cleanup.
This is separate from the earlier cumulative suite. Both win-x64 Release
cross-builds passed with zero warnings or errors. Native Windows was not run.

### Persistent semantic Part hierarchy and multiple outputs

The October 5 design separates the meaning of a Part, its interchangeable
Part Layers and the joint hierarchy driving its motion. This extends the
earlier single-attachment work. The permanent bindings belong to an
optional [MeshAuthoring document](../packs/mesh-authoring/README.md).
The previous per-camera Rig tool and direct finished-image path remain
available. There is no Mesh requirement for picture-only projects.

* The Home owner can add, rename, reparent and remove leaf Parts. Each
  layer has a stable identity and an explicit joint and managed OBJ.
  A user can add or remove layers and replace an appearance or joint.
  Different Parts may share geometry or a joint. Semantic parentage does
  not add an extra transform. The Rig still supplies world motion.
* The browser stages changes against one native document version using
  the existing ordinary Save. The initial declaration has an empty tree.
  No file picker path, source modification, compilation or automatic
  asset confirmation is needed for a Part edit. The server verifies
  exact references and the native attachment subset. Active dependencies
  protect the managed files. A restart verifies the confirmed bindings.
* A single evaluated pose drives three orthographic views and combined
  indexed geometry. The editor stages one transparent PNG or static
  OBJ at a time through the existing resource workflow. The same
  approved Functions work in an independent host-approved CLR program
  with explicitly included resources.
* Scope remains one local Home owner, one admitted Part document and a
  supported Rig/Render pair. The document is one conflict unit. There
  is no per-layer concurrent merge, automatic equipment inference,
  texture or material loading, automatic art generation, skinning or
  animated 3D file export. Existing finished pictures still enter at
  the Render stage. The implementation caps are documented in the pack.

Focused Linux Chromium runs passed for `rig-part-hierarchy`,
`rig-mesh-attachment`, `rig-picture-timeline` and `rig-workbench`.
The new case replaced one of three layers in a two-Part assembly.
It verified the other layers, invalid draft preservation, reference
protection, offline restart and direct Save isolation. The separate
approved runtime reproduced the editor geometry at 0, 0.5 and 1 second
on Open. The initial development test had exercised the stationary Idle
action. Selecting Open explicitly made the motion check meaningful.
Both win-x64 Release cross-builds passed with zero warnings and errors.
Native Windows and a new full-suite run remain unverified.

### Computed KeyPose and common Motion outputs

The October 5 production design retains Motion as the source for both
directions. The editor now reuses the approved RigMotion sample's local
joint transforms to insert a KeyPose in that same Motion. It opens the
new key in the normal transform editor. An interior split uses elapsed
time for both durations and de Casteljau subdivision for the two cubic
timing curves. The native sample's `fraction` is eased progress. It
checks the split ordinate and does not determine elapsed time.

Promotion and Undo both stage the existing Rig document locally.
Save still negotiates that target and commits one revision. An inverse
requires current write authority and the exact previous value of the
latest single-target Rig change in retained history. No historic partial
group or truncated text preview becomes a draft. The feature refuses
an existing exact pose-picture mapping, a stale displayed Rig, duplicate
IDs, endpoints and nonrepresentable splits. Authoring a new matching
picture in the same transaction remains outside this scope.

For an approved Part hierarchy, one ordered list of two to six times
samples the same selected Action. The editor rejects mixed revisions.
Front, side and top use fixed framing over the sequence. The 3D player
uses the very same world-space vertices, depth-tested with an adjustable
camera, at those time offsets. Staging a transparent PNG strip or a
static frame OBJ requires separate confirmation in the existing managed
resource ledger. A PNG carries pixels. Runtime consumers explicitly use
the selected times and confirmed Motion for playback. No new animation
file format, skinning, generation service or game-specific renderer was
introduced. Finished pictures still work independently.

Focused Linux Chromium verification completed across four sections
with five PASS lines. The hierarchy fixture checked no draft upload,
an isolated promotion Save, exact undo and reapplication, restart with
the source offline, and the inverse of a subsequent joint edit. At
project revision 8 and asset revision 3 the approved CLR consumer matched
all four frame pixel hashes and complete assembled meshes at 0, 0.35,
0.5 and 1 seconds. The other sections exercised the existing workbench,
picture-only and single-attachment paths. The picture test ran before
the last added Undo assertions in the separate hierarchy fixture. Both
win-x64 Release cross-builds succeeded with no warnings or errors.
Native Windows and a fresh cumulative suite were not run.

### C01 / C04 / C05 — active supervision in the local project

The original October 4 and 8 rules put Workers under Helpers. The native
WorkerTasks pack already retains the original team, controller lease, epoch,
worker, task and verification state. Its current projections now distinguish
these facts.

* The single Helper card for an assignment follows the connected controller.
  A disconnected lease is marked offline under the owning team. Ready,
  dispatching, running and verification states are visible. A terminal task
  remains in native history and leaves the live dot and assignment lists.
  Workspace3D retains the canonical owner ID. Opening an editor and supplying
  a Finder recommendation are independent of work location.
* The owner's card links each actual scalar or group target to the existing
  editor. A compound's dependency proof is shown separately, including virtual
  child targets. The owner can inspect an awaiting proposal through the
  existing review request with approval disabled. A diagnostic with no proposal
  does not open a change review. The Worker has no new command or chat channel.
  Confirming a proposal still requires the usual explicit decision and peer
  protocol. All access checks and the journal are unchanged.
* Project chat labels the archive boundary and clears the session display on
  disconnect. Creator proof, single-use invitation, membership, scope and
  archive decisions stay on the existing host. CSS and editor-local state
  provide no authority. A full guest sees only current-session traffic.
  Scoped observers cannot participate in project-wide chat.

Explicit supervisor recovery and existing task completion checks are still
required. There is no automatic replacement, permission widening, external
model invocation, new LAN exposure or cross-device trust claim here.

Verification on Linux x64, .NET 10.0.401 and Chromium 151 passed seven
focused NativeAcceptance sections separately. These were `helper-workspace`,
`local-supervision`, `worker-scalar-proposal`, `worker-source-graph`,
`semantic-entry-points`, `local-participants` and `local-chat-transport`.
Coverage includes actual Build/Run, restart, closed drafts and ordinary
Save trace checks. Both LocalWebProbe and NativeAcceptance built for
win-x64 with zero warnings and errors. Native Windows, physical LAN,
external providers and a new full regression were outside this run.

### C04/C05 · Local Augment planning from an object editor

The earlier three-card generation, directed reroll, skip, stale field
refusal, idempotent selection and ready Task are already covered by
`worker-scalar-proposal`. The gap against Checkpoint 8 and the existing
ProjectAI LocalProposal / CancelPlanned workflow was access from the
ordinary Helper panel, custom narrative cards, their archive and the
connection from a planned task back to the selected property.

* The creator can choose a field from an open local object in the Main
  Helper panel. No editor draft or open-window list is sent. The host
  uses the existing single-field admission and a confirmed projection.
* Reuse Augment's custom, discard-custom and cancel-ready commands.
  Generated and custom cards are separate. Archiving does not cancel
  a selection. Cancelling a ready plan checks the chief, native selection
  and expected Task, retaining its history. A narrative selection gives
  a navigation target, no Worker result, execution or write permission.
* Follow the task to the original field through the existing assignment
  and editor controls. Direct Save remains human authored. Automatic
  narrative implementation, application to source and domain verification
  remain outside this path. No generated patches, scoring policy, provider
  credentials or automatic agent dispatch are introduced.

The native browser regression combines this lifecycle with typed Worker
Review, peer rebuttal, explicit confirmation, checkpoint and restart.
The two-device LAN and native Windows gates remain independent.

Remaining established local workflows, in priority order:

1. ProjectAI's existing Blueprint NodeTask inspect/assign/cancel lifecycle
   binds a displayed assignment hash to a specific node definition and
   source. The current local Helper surface can assign a typed direct body
   or a compound removal, but does not expose this node-only contract.
   Establish the compatible native graph scope and stale checks before
   allowing an assignment. A recommendation does not confer that authority.
2. Checkpoint 8's ExactlyYogi capability is not connected to the read-only
   Augment projection. Existing participant YogiBox delivery and the
   task-to-editor link do not constitute an Augment capture. Do not enable
   the legacy source mutation adapter or infer a recipient from an open tab.

Focused verification on Linux x64, Chromium 151 and .NET 10.0.401 passed
`worker-scalar-proposal` (131.7 s) and `helper-workspace` (71.3 s).
The new checks compared confirmed 45 with parked input 897, refused
non-chief custom actions and a mismatched selection, followed the
ready task back to the draft, and reopened the cancelled selection
after checkpoint and restart. LocalWebProbe and NativeAcceptance
win-x64 cross-builds passed with zero warnings and errors. These
checks do not constitute a new cumulative run or Windows execution.

### C04/C05 · Confirmed Blueprint assignments and exact Augment capture

The two planning gaps above now have bounded local paths in the existing
Main Helper panel. Choose one item in the shared scope picker. Choices are
local labels and IDs. Only an explicit inspection of the chosen scope reaches
the owner endpoint. Opening or closing an editor does not assign work.

* For a registered, owned synchronous code cell (common implementation,
  standard or nested profile), inspect the intent, signature, source version
  and assignment hash. Reconstruct the confirmed node record in memory
  and recheck its native definition before assignment. The ProjectAI
  assignment tuple includes the full implementation, body and nested node
  identity, definition hash and source hash. Require the displayed hash,
  the same inspected plan including version and an explicit rationale.
  WorkerTasks owns the ready Task and ready-only cancellation. Use its
  location to reopen the existing editor, reveal the selected cell and
  recover any private draft. The generic mock Start route is closed to
  these planning Tasks. No supporting source grants or provider dispatch.
* For one eligible ordinary object field, open its confirmed scope and
  choose 정확히 여기. Augment's native exactly command and YogiBox's
  Create, Exactly, Snapshot and Discard operate on the same read-only
  projection as the three cards. The one-item receipt is for the local
  owner to inspect. It does not send chat, choose a recipient, alter an
  unsent personal box or create a saved box library. A changed field must
  be reopened before capture. The existing card and custom Task lifecycle
  remains independent of node planning.
* Other profiles, unregistered or dynamically inserted nodes and unproven
  definition changes are outside this assignment path. The picker lists
  candidate source fields locally. The host checks eligibility on inspect.
  Actual Agent implementation and compiler-backed adoption of a node are
  separate authorities and were not enabled.

Focused Linux x64 acceptance with Chromium 151 and .NET 10.0.401 passed
worker-source-graph (194.1 s) and worker-scalar-proposal (162.9 s). The
first checks a nested source hash, wrong graph, stale and unauthorized
requests, distinct parked drafts, return and cancellation, peer rebuttal,
checkpoint restart and real Build/Run before and after grouped Undo. Its
trace checks the editor interval for original reads and compiler execution.
The second compares the actual native EY receipt for confirmed Count 45
with local draft 897, tests chief authority and the existing Task flow.
Both win-x64 managed builds passed with no warnings or errors. No new
full-suite run, native Windows, physical LAN or external AI evidence.

### C04/C05 · Scoped Augment decisions and verification evidence

Checkpoint 8 and the native Augment pack already enforce the distinction
between selecting a proposal, confirming source, and completing its linked
Task against that unchanged source. Keep that gate in the pack. Neither
the editor nor a decision command assigns implemented tags.

The missing Home workflow now records why a direction was chosen or
changed. The native command journal adds structured links to its existing
events for a generated direction, an explicit hold, rejection, replacement,
selection, skip or withdrawal. The panel resolves those links to captions
for the same object and field, six at a time, including after restart.
A replacement is a recorded alternative. The user must independently
choose to assign it. Disposition changes cannot sidestep active Tasks,
the chief lease, or existing stale-target rules. A withdrawal here means
ready-only cancellation. Removing already implemented work still requires
the ordinary dependency and change-review path. No provider can set the
decision via generated card data. Prior freeform events are preserved
without guessing reasons, and no extra message, Yogi capture, automatic
source collection or second journal is involved.

The bounded Home provider still generates narrative cards. Positive
implementation evidence comes from the separate original local Augment
consumer with its actual Worker/domain verifier, not from a simulated
Home approval. Native pack tests on Linux (.NET 10.0.401) passed 2/2,
zero skips, in 74.808 s. Selection and compiler confirmation each retained
zero tags. Completed verification yielded two and reopening preserved
both. Modifying the confirmed source or removing it suppressed both.

The focused NativeAcceptance worker-scalar-proposal section passed on
Linux Chromium 151 in 212.8 s. It covers the owner and peer workflow,
reason persistence after restart, pagination and object isolation,
rejection of stale, unauthorized and conflicting decisions, no unverified
tags, and no extra Agent request or project journal frame. A test-local
variable scope error was fixed before this completed run. LocalWebProbe
and NativeAcceptance win-x64 managed builds each passed with zero warnings
and errors. This is focused evidence. No new cumulative run, native
Windows runtime, physical LAN or external AI verification.

### 2026-12-12 · Reported Home and workspace behavior

The reproduction baseline is local `7de2f4e`. The Windows trial stays on
`7426dc73`. This checks behavior of the recovered Home, without changing
the archived desktop application or treating it as a current UI.

| Report | Recovered path and observation |
| --- | --- |
| Object placement | The earlier [placeBrowserElements](../examples/editor-home/ui/v508-runtime.js) accepted a Finder drop. [browserEntry](LocalWebProbe/wwwroot/target-collaboration.html) only opened by click. A real Chromium drag from a visible object to the visible floating surface ended without a window on the baseline. The old ownership/slot error string did not recur. The missing gesture was reproduced. |
| Helper stays open | [HelperWorkspace](NativeAcceptance/HelperWorkspace.cs) exercises the actual main Helper tile, its interactive card, exit to the heading, Escape, re-entry and exit into the project iframe. The card remains available during the pointer transition and dismisses on exit. The test moves off the tile after Escape before generating another mouseenter. No dismissal change. |
| Add Agent behind other UI | [Home](LocalWebProbe/wwwroot/project-home.html) uses an inline owner profile form. [AgentConnections](NativeAcceptance/AgentConnections.cs) checks the real topmost pointer targets with active Helper supervision and a mounted project. It only types into an unsaved local fixture profile. No new modal or stacking rule. |
| Project chat and Logs | Project messages and compose input live in the project frame. Home owns the separate job output. HelperWorkspace checks peer message, compose height and unsent chat across Logs toggling with no hidden-panel diagnosis occupying space. [ProjectHome](NativeAcceptance/ProjectHome.cs) checks selection in actual Run output across an unchanged status render. No chat or log layout change. |

Finder placement reuses the current authorized object read, the same
document and existing floating geometry. Only a primary desktop pointer
drag onto the local floating surface places that object. The pointer
position is bounded by available space. Native icon dragging is suppressed
on this control. Click, touch scrolling and grid mode remain available.
No new slot limit, ownership grant, drag payload, project write or panel
subscription. The test checks repositioning one existing window, dropping
outside the surface, restoring the same dirty input with zero recorded
POSTs, and opening again by one click. The original multi-browser cell
edit, popup, restart and explicit Build/Run checks remain in place.
This is single-object coverage, without a claim of multi-object placement
or touch drag equivalence.

#### Remaining work versus evidence still needed

These boundaries update the [scope audit](RECOVERY_SCOPE_AUDIT_20261211.md)
and the later ledger entries. They are not grounds for changing account
permissions or starting external processes.

* Implementation gaps in the recovered local path include the link from
  Home's narrative Augment planning to verified implementation evidence.
  [NativeAugmentProjection](LocalWebProbe/NativeAugmentProjection.cs)
  supplies read-only decisions. The separate native verifier has a
  positive tag test. Adoption or Task assignment remains insufficient.
  [NativeContextAction](LocalWebProbe/NativeContextAction.cs) supports
  proved by-value bindings. A declaration selected in Finder cannot supply
  a live caller-owned instance. Worker entry recommendations also do not
  authorize execution. Existing supplied Mesh, hierarchy, pose, frame and
  clip outputs do not generate geometry from a Concept.
* An account or device alone cannot complete D01–D04.
  [AgentConnectionRegistry](LocalWebProbe/AgentConnectionRegistry.cs)
  accepts fixture authentication and a checked local mock for supervision.
  Actual authorized production provider wiring in this path and Internet
  collaboration are pending implementation. The Android Home
  [exporter](LocalWebProbe/LocalAndroidRuntimePackage.cs) requires a
  source-only receipt and refuses managed asset packaging. APK build,
  signing and device validation are separate gates.
* Existing code awaiting environment-specific verification includes
  native Windows/Edge input and window ordering on this revision, and
  [LocalLanTransport](LocalWebProbe/LocalLanTransport.cs) with two physical
  machines and trusted TLS. Prior loopback evidence covers invitations,
  reconnect, roles, scoped chat and simultaneous saves. It cannot establish
  real LAN behavior. Original v821 reference pixel comparison, physical
  audio and GPU fidelity also remain unverified. No account login,
  public listener, device operation or firewall change was attempted.

Focused Linux Chromium verification passed four separately executed
NativeAcceptance sections, one PASS each. Run with
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=<name>`.

| Section | Seconds | Observation |
| --- | ---: | --- |
| floating-blueprint | 58.9 | 1600 × 1000 real pointer, peer changes, restart and execution |
| helper-workspace | 86.9 | 1280 × 900 Helper exit and Logs/peer chat |
| agent-connections | 107.5 | 1280 × 900 profile creation controls and 900 × 720 label/save hit tests |
| project-home | 150.4 | Actual approved jobs and selectable Run output |

Helper and Home tests started before the final Finder-only pointer
cancellation guards. The final placement path and Agent form were tested
afterwards. Both LocalWebProbe and NativeAcceptance win-x64 Release managed
cross-builds passed with zero warnings and errors. No cumulative rerun.

### 2026-12-12 · C04/C05 Home verification of one selected Augment change

This closes the scalar integration gap described under the Home reports
above. It does not evaluate arbitrary ideas. An explicitly selected
confirmed int, bool or string field supplies the existing deterministic
Worker candidate for the variation card. The other two cards and custom
prose remain plans. The local provider shows the actual change, cannot
synthesize permission, and cannot invoke the project writer.

* The original Augment selection binds the same WorkerTasks Task to the
  exact change and captured field. Assignment and local execution leave
  the project untouched. The owner uses ordinary Worker Review. Its local
  dirty-state checks, target-only peer negotiation, typed commit and
  Worker origin remain authoritative. Human Save has no new hook.
* For explicit Main Helper verification, the host looks up the durable
  Worker commit by identity, checks the full receipt, current target,
  type, value and next version. The private process checks its active
  scope, completes that Worker with its existing verifier, then invokes
  the native Augment command to check the completed Task, specification,
  evidence and projection and record one implementation decision.
  The project receipt, Task completion and Augment history are separate
  durable steps. An interruption after completion can be retried with
  the same receipt while current. It needs no second dispatch or save.
* The original native Snapshot computes the build tags. Positive results
  are rechecked against the project journal at Home status reads, even
  when a peer edited the target since the last projection. The editor
  suppresses stale tags and preserves the historical revision. No other
  project's workspace, source, draft or account is queried.

See the [Home steps](LocalWebProbe/README.md#verify-a-local-augment-implementation)
and [native contract](../packs/augment/README.md#receipt-backed-local-worker-selection).

Focused Linux verification passed both original AugmentTests with
`--require-runtime` (82.166 s, zero skips) and Chromium NativeAcceptance
`worker-scalar-proposal` (208.7 s). Selection and proposal kept the
journal at r5. The reviewed Count 45 → 46 committed at r6 with zero
active tags. Premature and non-chief verification were refused. Explicit
verification produced local and review, with one decision after repeat.
Restart recovered the decision and tags only for the matching scope.
An unsent edit left both intact. Human saves to 47 and back to 46
invalidated the old tags without deleting the r6 evidence. The same
section checked ordinary peer rebuttal, closed drafts, partial Worker
receipt refusal, checkpoint replay and original bytes. LocalWebProbe
and NativeAcceptance win-x64 cross-builds passed with zero warnings
and errors. No full-suite rerun, live provider, Windows execution or
physical LAN. The positive Home example used an integer. No arbitrary
game outcome, authored function or free-text goal was certified.

### Selected object reference input in the local Function menu

The earlier selection flow passes a confirmed Information **value**. The
native reference bridge in `docs/V666_TYPED_REFERENCES.md` and
`docs/V666_REFERENCE_BRIDGE.md` requires a real ObjectModel handle.
A declaration ID alone cannot supply an instance. The owner can now select
objects in Finder, open the object's registered context Function, and
explicitly choose an object and its provider Function for each top-level
nominal reference input. The same confirmed public Function and compatible
parameter names appear as advisory Worker entry points. No Worker execution
grant or separate Action declaration is introduced.

* A selected local object explicitly registered for the editor menu must
  provide a direct, zero-argument C# Function returning that exact nominal
  reference. The supported supplier profile imports only the original
  ObjectModel Create function. The approved project supplies the instance,
  with no automatic construction, lookup by display name or value cloning by
  the editor. An object without such a provider cannot fill the input.
* The existing host approval covers the selection, suppliers, consumer,
  target, source and confirmed revision. The detached run checks native pack
  bytes, Planner bindings, current object metadata, nominal contract and
  actual owner. Repeated bindings to the same owner use one provider and
  reuse the same handle for that invocation. Only typed values can return to
  the browser. Ordinary Save, project Main, existing running game instances
  and the public JSON execution APIs are untouched.
* No general object resolver, reference arrays, nested references, C#
  ref/out, arbitrary imports, cross-process A/B handles or implicit
  writeback. Android physical-device execution is still pending separately.

Focused Linux acceptance on .NET 10.0.401 and Chromium 151 used four
separate NativeAcceptance sections. `selected-references` (151.0 s)
observed the same handle twice, a distinct second owner, a confirmed
value of 999 alongside an unsaved 90517, a precise wrong-owner refusal
and a matching source-free Worker recommendation. `finder-context`
(66.0 s), `semantic-entry-points` (79.1 s) and `experiment-comparison`
(45.3 s) passed. The first Finder check exposed a needless asynchronous
fetch for a general menu with no selected supplier. The menu now keeps
its synchronous path outside registered object families and possible
supplier selections. The original assertion is unchanged. No full-suite
or live-account run was made for this change.

Both Release win-x64 managed builds passed with zero warnings and errors
and no apphost. LocalWebProbe used the documented AnyCPU setting after the
implicit CPU target produced CS8012 on the SDK Roslyn references.
This does not establish native Windows execution.

### C04/C05 · Local implementation of the assigned Blueprint cell

The earlier planning-only scope now has an explicit follow-up on the same
WorkerTasks record. The Main Helper can authorize the deterministic local
integer literal recipe for the confirmed body of that exact cell. Task,
implementation, common body, full node key, assignment hash, definition,
source hash and source version must match. The generic Start route remains
closed. No other source, local draft or Helper conversation is supplied.
Only the assigned source participates in owner Review and the existing
peer negotiation. Direct Save retains its original behavior.

A confirmed Worker origin binds adoption to one Task, Worker and delta.
To accept the goal, request a Home job for that Task and approve the exact
snapshot. It reconstructs the approved portable project privately and
uses Builder.CheckBlueprintNode, the independent compiler path used by
ProjectAI. The owner checks the compiler's source map against the confirmed
record, verifies the definition, body target, implementation and exact
node, and retains compiler, artifact, assembly and reference evidence.
Only an explicit goal acceptance with that completed job at the current
revision finishes WorkerTasks. An unfinished check must be repeated after
host restart or revision change. A completed Task retains its historical
proof. Neither adopting the change nor checking the node runs the project.

The headless path reuses the NodeTask assignment contract and compiler
without calling legacy source-file adoption. It does not grant provider
access, supporting edits, arbitrary code generation, a new Worker console,
or automatic execution. The local recipe covers only existing registered
sync common code cells returning one incrementable integer literal with
no arguments. It does not establish behavioral correctness for other cells.

Focused acceptance on Linux x64 with .NET 10.0.401 and Chromium 151 passed
three separate sections on the same code. `worker-node-implementation`
(174.6 s) confirmed 31 by human Save, rejected wrong target and stamp,
observed peer veto from a parked draft, adopted 32 with the original task
and worker, refused early completion, compiled with host approval and
recovered the proof after restart. A separate explicit project Build/Run
observed 32. Linux tracing found no compiler launch or original project
access in the monitored Save interval. `worker-source-graph` (191.3 s)
and `worker-scalar-proposal` (249.7 s) retained the existing source,
compound and scalar proposal paths. Release win-x64 cross-builds for
LocalWebProbe and NativeAcceptance completed with zero errors and warnings.
No native Windows, physical LAN, external account or full suite run here.

### C04/C05/D02 · Local Send under existing Agent consent

The [original chat check](../docs/validation/helper-chat-v508.md) makes
Send the explicit action for a normal conversation. Home had retained
a second approval for every global message. The local mock adapter now
prepares and consumes the exact request in that one action, under the
checked profile ID and version. It reuses the native Helper context,
completed history check, Agent dispatch and conditional history write.
Adding common memory still requires a preview and separate approval.
Only the matching saved response may clear the submitted draft.

The project binding was checked when opening a supervised session, but
an already running process could outlive its receipt. With the Agent
registry configured, dispatch also checks current readiness for project
chat and Worker starts. Status and close remain available after expiry.
A stored profile survives restart. Readiness, bindings and project
tool grants are session-specific. The existing project read/draft
authorization, exact target checks and Worker review remain separate
from chat. A checked global session grants no project access.

The native local mock and the owned offline protocol fixture exercise
different paths. The latter supports scoped tools. This change does
not wire real provider authentication, account identity, usage consent,
live model dispatch or tool cleanup to Home. Persistent per-Helper
provider assignment is also outside this implementation.

Linux Chromium / .NET 10, five separate focused runs, six PASS lines.
`agent-connections` with `CONFECTORY_TEST_AGENT_LEASE=1` observed the
actual 600-second expiry after successful sends. Both conversations
kept their drafts without advancing the command sequence. The project
sent two messages through exactly two talk requests. `agent-turns`
sent two reads under one grant. `agent-authorization` exercised
scope reuse, privilege separation, expiry and revocation.
`helper-workspace` covered keyboard and project chat behavior.
The first `global-helper` run reached the project sidecar compiler
while concurrent builds were active and timed out waiting for readiness.
The unchanged group passed in 194.0 seconds after the cross-build,
including restart, extra memory approval and AI-free Save/Build/Run.
Both LocalWebProbe and NativeAcceptance built for win-x64 with zero
warnings or errors. No native Windows or external account test.

### C04/D02 · Offline Agent retry after switching providers

The historical selector in `workbench/v318/app.js` includes Claude
Code. The [G02 inventory](../docs/EDITOR_V424_INTEGRATION.md) records
its provider contract as outstanding. The current Home registry has
native Codex and Responses declarations and a deterministic local
fixture. The test's second profile is explicitly a local mock.
It exercises the shared browser controls without a Claude transport.

On 27de2412, switching saved profiles worked. Switching providers
within a profile recreated a blank form, left the unchanged profile
dirty, replaced the diagnostic with “저장되지 않은 설정” and prevented
retry. Home now keeps each provider's form with the profile's local
draft. On return it restores the actual dirty state and exposes
installation, version, timeout and cancellation guidance. Switching
clears one-time approvals. No check, save or login runs on selection.
Cancellation, process cleanup and current-version checks still use the
existing host. No change to the server connection or execution surface.

Focused Linux Chromium runs passed independently. `agent-reconnect`
(29.7 s) covered two cancellation cycles, fresh permission, saved
failure and retry guidance, provider-specific drafts and successful
owned protocol recovery. `agent-connections` (133.1 s) covered timeout,
stale work, installation, project isolation and guest denial. Release
win-x64 cross-builds of LocalWebProbe and NativeAcceptance were clean.
Native Windows, a Claude-specific tab and real accounts were not tested.

### A13 / META01 · Mod build intent and object-local inheritance

The [mod requirements](../docs/MOD_EXTENSION_BOUNDARY.md) already had
a working qualified ID, ABI, generated interface, provider, scoped binding
and target selection catalog. The missing build input is now a Boolean
`modsEnabled` on Builder and the explicit saved-source final Build.
Existing calls default to false. Both report and public catalog carry
the setting. Each linked object records its own Boolean opt-in regardless
of mode or visibility. An omitted flag denies even when its parent opted
in. The registry rejects non-Boolean values and non-object declarations.
Ordinary inheritance, dependency checks and reachability still apply.
This compiler step added no editor or CLI switch, external mod loader, activation, patch ordering
or trust policy was added. The compile-time portions of MOD01 and MOD03
do not complete the loader-stage acceptance gates.

Linux .NET 10 focused integration run passed 6/6 with no skips. It
executes the .NET package against its actual public catalog sidecar,
checks the portable common and Linux-specific results, byte preservation,
mode-specific final link identity, warm reuse and policy edits. The
first test incorrectly assumed an embedded resource. The corrected
test follows the existing .NET target and compares the sidecar to the
link input. LegacyDemo final-smoke passed 45 checks including current
revision, ordinary Save isolation and retained prior output. A mode-only
change required zero contract or pack compilations and one link.
Confectory.Cli and LegacyDemo cross-built for win-x64. No native
Windows or runtime mod execution was attempted.

### A13 / META01 · Object and Home controls

The integrated editor now uses a virtual version-zero Boolean target
on each object. The default is the declaration's own explicit opt-in
or false. Approval, per-target voting, draft recovery and first-write
journal materialization reuse the existing native metadata path. The
checkbox is outside the schema field list. A Save has no build step.
The Home mode defaults to disabled per open project and is bound to
the host approval and checked against the final Build/Run receipt.
Snapshot inspection stays mode-independent.

Focused Linux NativeAcceptance with Chromium passed `mod-policy` and
`native-presentation-icons`. The first used two writers and a reader,
a separate Home store, four approved portable .NET jobs, actual
public-linkage catalogs and two runs including a source-offline restart.
The same r2 linked objects retained opposite local flags in both modes.
The peer refusal preceded submission. The Linux trace covered two direct
Saves between builds. The existing native icon, pin and Undo test
passed on the shared metadata path. See the [test matrix](NativeAcceptance/COVERAGE.md#object-policy-and-explicit-final-buildrun).

The option covers desktop final Build/Run. Package exports, development
function profiles and special-purpose jobs keep their existing defaults.
External mod loading, enforcement, patch ordering and trust remain open.
LocalWebProbe and NativeAcceptance cross-built for win-x64 with zero warnings or errors. Native Windows execution remains unverified.

### C04/D02 · Local Codex protocol and execution ownership

The [existing Codex adapter](../packs/agent-codex/Provider.csbody)
already owns its stdio process, checks the exact thread and turn,
interrupts only the owned run and suppresses duplicate starts via
the Agent request ledger. The local protocol test executes this pack
with its existing synthetic stdio peer. The installed CLI can generate
schemas without credentials. Version and schema compatibility alone
grant no permission to run the real provider.

Home has two separate offline paths. A checked deterministic Helper
handles ordinary chat Send. The scoped Codex fixture exercises the
confirmed read and typed preview buttons through an owned child process.
Those fixture tools do not implement live Codex chat. A project grant
may span many turns. Home now requires the exact current execution ID
as well as project and scope on cancel. Replaying the previous cancel
must leave the next turn running. A pending provider or settings change
cannot dispatch through the saved selection. Returning to the exact
saved profile restores its still-current scope without another grant.
Cancellation, timeout and stale confirmed data are distinguished.
There is no automatic resend.

Still gated by the [existing connection contract](../docs/CODEX_EXISTING_CLI_CONNECTION.md)
are a real verified account, model availability, proof of the actual
tool and environment limits, explicit usage permission and a live
provider round trip. Home still does not bind real model dispatch to
Helper chat. A successful offline check must never promote a profile
to live-ready. No account inspection, login or paid model turn was
used for this gate.

On Linux the installed native CLI reported `0.159.0-alpha.3`, matching
the recorded version. Only version, help and schema generation ran
against that executable, with a new isolated home. Using the CLI's
experimental schemas, `test_codex_owned_stdio` passed (168.2 s). The
production adapter's captured initialize, account/read, config/read,
thread/start, turn/start and turn/interrupt parameters matched. All
account and turn responses came from the owned test peer.

Focused Linux Chromium sections passed separately. Authorization
(52.5 s) and reconnect (23.4 s) covered expiry, revocation and switching
profiles. During integration the Agent label lost a real pointer hit
at 900 × 720 with Helper open. The form now stacks above fixed project
panels and the layout observer also watches the form and status.
On this final layout, `agent-connections` (151.6 s) exercised the
controls across three viewport changes and consecutive mock chat sends.
`agent-turns` (87.8 s) checked two user stops plus one intentional
replay, timeout recovery, exact scope and disjoint Save. No full-suite
or native Windows result is implied.
LocalWebProbe and NativeAcceptance built for win-x64 with zero warnings and errors. The published Home file in that build matched the source byte-for-byte.

### NodeTask adoption with explicitly selected supporting declarations

This extends the cell-only milestone above using the existing
[ProjectAI NodeTask adoption contract](../packs/project-ai/README.md).
The initial support list is derived from the registered common graph,
its exact provider and function identity, owned source, signature, output
and available native targets. The assignment carries identities and
versions. Pre-existing assignments with no such list retain cell-only
authority. The local Worker still proposes just the assigned source.

For a directly owned synchronous, zero-input integer function with an
eligible registered root code cell, edit the function's return caption
in its own editor. When the editable serial return is currently a
constant, first draft a return link to that cell in the Blueprint.
Select those drafts explicitly in the existing Worker Review. An
already-connected output can take its caption alone alongside the cell.
Review shows the human before/after separately. Selecting a caption
without a required link is refused. A new producer cannot silently
displace another cell, input or local. Binding an arbitrary node, changing
a signature, adapting an inherited or target-specific provider, or
selecting arbitrary source files is outside this restoration.

Only the selected target IDs and versions reach preflight. The shared
session still decides overlap locally, including parked drafts. Approval
rechecks authority, the assignment, exact Worker delta, approved member
set, dependency versions and native link and caption validity. The
selected source and human edits have one journal receipt. Human support
is identified separately and does not give the Worker credit for the
function declaration. History uses the existing group proposal path for
the exact inverse, including native version-zero defaults. Undo is fenced
by current member versions, active dependency proof and retained history.
The independent cell compiler and explicit goal acceptance are separate
from Review, Save and project Build/Run. A completed Task retains its
historical proof even if the user later undoes the project change.

Linux x64, Chromium 151 and .NET 10.0.401 focused runs on the same
candidate passed `worker-node-support` (317.6 s), `worker-node-implementation`
(179.7 s) and `history-workspace` (42.2 s). These are separate section
runs. The first diagnostic tried to click Undo while history was hidden.
The final test opens the history panel and checks the human attribution
before clicking the grouped inverse. It saw Run 32 at revision 2,
a later sibling edit at 3 and Run 7 with sibling 41 after Undo at 4.
The ordinary Save trace showed no original project access or compiler
launch. The win-x64 Release builds of the host and runner reported zero
warnings and errors. No new full suite, native Windows, LAN or external
provider run is claimed.

### Fixed desktop deployment and modular comparison

The earlier mod-policy checks covered the Build/Run intent and object
permissions on the same modular layout. The .NET target copied the
referenced pack and contract DLLs for either intent. Home now offers a
separate physical layout choice on explicit desktop Export. See the
[deployment boundary](../docs/MOD_EXTENSION_BOUNDARY.md#desktop-deployment-layouts).
The host binds that choice to its existing job approval. Both exports
keep runtime mods disabled.

The first integrated-code comparison at r2 produced one application DLL
but still required a public catalog sidecar to read objects. Reading only
an embedded resource also failed on the original modular app. The updated
.NET target explicitly advertises the fixed layout, embeds the exact
public catalog there and preserves the modular sidecar path. Reconstruction
still rejects a tool hash change. An old approved store needs the matching
toolchain, with no silent adoption of a new compiler.

Linux Chromium `fixed-runtime-export` exercised one approved r3, resource
revision 0, after ordinary object and function Saves. With the editor
stopped and original source offline, the relocated modular package used
five DLLs. The fixed package used just `Confectory.App.dll` and returned
the same object value 17, both Blueprint results 11, function result 47
and Linux provider result 63 even after moving its catalog sidecar away.
The pending code draft 88 stayed local. The portable fixed CLI refused a
wrong authored digest and selected the common implementation 30 under
the correct approval. PE and linkage checks covered actual type presence,
logical IDs, contracts, provider selection and distinct object permissions.
This is a framework-dependent application. It still requires .NET 10,
runtime configuration and any selected asset files.

The declared dependency executed here belonged to the approved build
closure. Loading another pack after distribution, runtime mod policy
enforcement and MOD01–MOD06 loader gates remain open. No patch ordering,
trust model or automatic loading was introduced.

Final focused Linux runs passed four sections with five PASS lines
and no skips. They covered `fixed-runtime-export`, `mod-policy`,
`home-runtime-export` and `runtime-package`. The last two also exercise
ordinary modular export, resource identity and stale approval guards.
The host and NativeAcceptance runner cross-built for win-x64 with
zero warnings and errors. No native Windows run or full suite here.

### Android · confirmed resources in the multi-project launcher

Home Android Source Export pins a source revision and resource revision for
each approved project. Intersect the target's linked native declarations
with confirmed picture and Part references. Preserve the resource ID, kind,
metadata and exact hash. A missing or conflicting link fails export. Unused
ledger entries, paths from source text, local drafts and files outside the
receipt do not become build inputs. The existing offline bundler validates
the filtered manifest again before embedding it and its payloads in each
project's own binding assembly. ProjectResources uses that selected module
for its owner registry and resource reads. Ordinary Save remains independent.

Focused Linux checks with Chromium and .NET, run separately:

- `android-source-export` covers two explicit Home approvals and restart.
  Integrated.App r2/resources 2 and Second.App r3/resources 3 use the same
  ID and art.png with different bytes. The relocated managed dispatcher
  reads the correct PNG in A/B/A with results 77/93/77 after moving inputs,
  editor stores and exports offline. Cross-hash loads, swapped files, stale
  pins, duplicate projects and unknown slots fail. Draft frame, upload and
  code changes, unrelated confirmed PNG and text stay out.
- `typed-runtime-resources` covers desktop load, owner and handle lifecycle,
  relocation and byte tamper rejection.
- `rig-part-hierarchy` selects the host runtime explicitly before switching
  to Android. Replayed r8/resources 3 retains the desktop frame and geometry
  checks. The Android source export contains just two distinct linked OBJ
  files plus the index. The unlinked sprite strip stays out.

The same approved A/B exports produced a real unsigned API 36 ARM64 APK,
21,133,931 bytes, SHA-256
`8be972725a031d5eeb22edc2768c2bcf9e4b3eb1665419f6912247e5f5c7d126`.
Both assemblies extracted from the APK assembly store matched the built
binaries byte for byte, each with its own manifest and PNG and without
the other PNG. ZIP alignment, ELF LOAD and static RELRO layout passed.
Strict raw RELRO-end alignment remains false and the strict inspector
returns 1. Win-x64 compilation covered LocalWebProbe and NativeAcceptance.
No native Windows, Android device/emulator, signing, store or live 16 KiB
runtime claim. The two trusted projects share the app UID. No general
file discovery, raw-code dependency inference or untrusted code sandbox.

### Optional Render Concept to finished assets

The RenderAuthoring v1 object Concept has an expression, text references
and directional/structural harness metadata. Home now edits the expression
and all seven harness notes through the existing Render document draft.
Existing text references survive. No new Finder classification, creation
step, service or file format is needed. Authorized native Rig and Part
document IDs provide direct navigation from Render into existing windows.

The optional reference selector previews an authorized managed PNG locally.
Closing the window releases its preview. Selection does not write an image
ID into the document, protect it from deletion or place it on a timeline.
Actual picture use remains a separate choice and Save. Explicitly importing
a managed file still commits it to the library, with existing whole-library
export semantics. Finished pictures work without a Rig or Concept. Part
editing uses the existing admitted Rig, OBJ and joint binding contracts.

A local RigMotion v1 JSON document can supply one complete matching Action.
Only a user-selected, explicitly applied Action enters the target draft.
Rig identity, ordered joint structure/bind, Action identity and meaning
must match. No retargeting or automatic generation. Existing checks on
Save validate the final document and paired dependencies. No source file
path, preview image selection or unselected Motion data is added to Save.

Focused Linux Chromium NativeAcceptance (separate runs, four PASS lines):
- rig-workbench, 73.5 s. Bind mismatch, sibling preservation, local draft,
  actual peer rebuttal, restart, confirmed Resolve and three-second motion
  in explicit Build/Run, monitored Save without compiler, DLL or source reads.
- rig-picture-timeline, 95.9 s. Private reference preview, close/reopen,
  retirement vs protected frame, no-Rig and KeyPose playback, explicit
  Build/Run, source package restore.
- rig-part-hierarchy, 132.0 s. Render to actual Part panel, managed OBJ
  layers, offline replay, native execution and Android source export.

NativeAcceptance and LocalWebProbe win-x64 cross-builds passed without
warnings. Native Windows and physical device execution were not tested.

### C04/D02 · Project Home Helper chat through the owned Codex stdio peer

The earlier protocol gate exercised the native Codex pack outside Home.
Home project Helper Send still ran the deterministic Agent. The scoped
Codex preview path grants read or draft access to one confirmed field and
cannot serve as a chat permission. The existing version-only check for an
installed CLI stays version-only.

For a reproducible offline check run
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=agent-chat`.
The runner supplies a disposable creator-unlocked project with local
supervision, its own private connection store and a host-pinned probe
installation with `fixtureMode=helper-chat`. The public settings use the
native local-cli method, model `owned-protocol-fixture` and the reference
name `codex:managed`. Only the test process can respond. The test goes
through Save profile, approved offline check, project binding, synthetic
device consent, local supervision and Helper selection. The ordinary
deterministic Helper, global Helper and scoped field tools stay separate.

The host build imports the existing selection, validation, identity,
verification, permission, authorization and Provider bodies. The sole
process-launch substitution fixes the peer to this probe using .NET.
The owned peer checks the text-only shape and has no tools, project
files, live session or model. Its account and approval responses are
synthetic, scoped to the fixture with a fresh empty home. These cannot
authorize an installed CLI. The message carries just the Home project
ID, chosen Helper ID and explicitly submitted text. Native Helper memory
receives a successful reply through the original sequence check. Drafts,
other Helper history, capabilities and profile settings stay out of the
turn. Cancel targets the current project, run key and execution ID. A
revoked or interrupted turn cannot publish a late reply or automatically
retry. The Worker execution gate stays closed for this connection.

Live Home Send still requires a separately selected installation and
managed home, approved preflight against that real environment, verified
account/model and tool constraints, and explicit consent covering content,
usage, process, credential, configuration and storage under the existing
[verified execution contract](../docs/CODEX_VERIFIED_EXECUTION.md).
A live Helper context beyond the tested text needs a confirmed disclosure
scope. No live authentication, credential retrieval or inference was
performed. Windows execution and provider-side cancellation remain
unverified.

Focused Linux Chromium runs on the same source, three separate PASS lines.

- `agent-chat` passed in 145.8 s. Six checks and six turns launched twelve
  owned stdio peers. The process trace showed clean exits for all twelve.
  Both held turns required the matching thread and turn interrupt. The UI
  test covered two Helpers, repeated Send, stale stop, retry, revocation,
  unknown recipient, retained input and zero project journal frames.
- `agent-turns` passed in 101.7 s including stale scope, timeout and
  cancellation checks, guest refusal and independent human Save.
- `agent-connections` passed in 124.8 s including settings, the version-only
  executable fixture, restart, project binding and deterministic chat.

LocalWebProbe and NativeAcceptance win-x64 cross-builds had zero warnings
and errors. The cross-built Home HTML matched its source. The previously
recorded CLI schema gate was reused without starting a real provider.

## v923 첫 연결 구간 · 자료 선택과 공유 초안

복구 기준은 `c8209f89`다. 목업은 `52512d88`의 `reference/site-ui/Confectory-v923.zip`에 고정했다.
`app.js`의 importResourceFiles, importAtResourceRoot, setupBrowserObjectDrop과
`source-picker.js`의 open, `sound-editor.js`의 isAudioResource를 대조했다.

- Home에서 연 프로젝트의 Finder 영역에 외부 파일을 놓으면 자료 최상위에 보관할 목록을 만든다.
  자료 패널의 선택과 드롭은 현재 논리 폴더를 따른다. 파일별로 **사본 보관**을 명시한 뒤
  기존 자료 저널의 요청 ID, 기준 리비전과 한도를 적용한다. 여러 파일은 순차 확정된다.
  사전 제외한 파일과 보관 개수, 마지막 성공한 선택을 표시한다. 실패한 요청과 남은 목록은
  브라우저에 남으며 취소는 미보관 항목에만 적용된다.
- RenderAuthoring의 로컬 RenderDefinitionDocument 객체에서 **기본 그림 선택**을 연다.
  파일명, 폴더, ID로 찾고 검증된 PNG를 확인한 뒤 **초안에 연결**을 누른다.
  Universal과 독립 카드·표 View가 같은 document 필드의 초안과 저장 요청을 공유한다.
  그림 이름과 폴더는 표시 정보다. 실제 참조는 기존 object.picture의 id와 hash다.
  기존 선택형 Concept 참고 그림, Action 프레임과 기본 그림은 각각 별개다.
- 선택기는 소유자의 확정 그림 목록과 지정한 사본만 요청한다. 창·검색·포커스는 클라이언트에 남는다.
  저장 예고에는 대상과 버전만 넣는다. 실제 제출에서 권한·무결성·현재 참조를 다시 검사한다.
  개인 직접 저장은 기존 경로로 한 번 확정하고, 실패하면 다른 View에도 같은 초안을 유지한다.
  자료 보관과 객체 저장은 서로 다른 저널에 기록된다. 확정 이력에서 객체 리비전을 조회할 수 있다.
- 자료 목록의 그림·소리 필터와 선택한 표준 PCM16 WAV의 로컬 미리보기를 연결했다.
  오디오 미리보기는 기본 44바이트 헤더, 1~2채널, 8~192 kHz에 한정한다. 자동 재생은 없다.
  RunAudio의 PCM 출력과 v923 sound v2의 원본 참조·트림·피치·자막 계약은 별개다.

### 검증과 다음 경계

`NativeAcceptance`의 `--section=resource-view-reference`는 일회 초대된 읽기 전용 참여자와
소유자의 두 브라우저에서 같은 이름의 다른 PNG, 용량 거절, 선택 취소·포커스, 닫기와 재열기,
다른 View에서 저장, 참조가 사라진 뒤 실패와 초기화, 이력, 호스트 재시작과 승인한 실제 Run을 검사한다.
`resource-preview`는 WAV 메타데이터와 PNG 디코딩, 잘못된 형식 거절과 URL 정리를 확인한다.
`rig-picture-timeline`은 기존 KeyPose·프레임 및 실제 팩 동작의 별도 회귀다.

다음 순서는 자료 패널과 참조 선택기의 사용처 확장, 논리 카드와 호출 입력·분기 연결이다.
기존 history는 확정 변경 조회에 사용한다. v923의 탭별 방문 기록과 리소스 사용처 역조회는 별도다.
기존 string·명목 타입은 유지한다. 글자와 단어·문장의 정의 및 언어별 해석, 일곱 영역 탐색,
범용 이미지·소리 속성의 영속 선언, Sprite·UIElement·Mesh·BoneVariant의 전체 저작,
런타임 UI·입력·소리 바인딩은 이 구간의 완료 범위에서 제외한다.

### v923 논리 카드 2차 · 분기 안의 함수 호출

기준은 v923 `function-document.js`의 `activateBranch`, `openFunctionPicker`, `insertReference`와
`blueprint.js`의 입출력 연결이다. 기존 셀 보기, 네이티브 필드 보기와 탭을 유지한다.
`BlueprintInsertion.InsertedEdges`는 편집기로 삽입한 bool 분기의 두 자식 본문 다음에
각각 네이티브 `next` 삽입 위치를 승인하고 재생한다. 조건의 true/false 포트는 그대로 둔다.
`SerialPrefix`는 소비자에서 실행 간선을 거슬러 올라가 같은 갈래의 앞선 값만 노출한다.
분기 경계와 합류 지점에서 멈추며 배열 순서나 핀 이름 일치로 다른 경로를 연결하지 않는다.

작업 흐름은 분기 셀 저장 → 참 또는 거짓 탭 → 해당 연결의 **＋ 기능 검색** → 이름·팩·입출력으로
검색 → 입력 지정 → 직접 저장이다. `target-collaboration.html`의 `openBlueprintCallPicker`는
해당 소유자에게 승인된 `callCatalog`를 사용한다. 선택 시 연결·권한·버전·계약을 다시 확인한다.
검색은 로컬에서 수행하고 선택한 값은 기존 삽입 초안에 둔다. 기존 호출 카드의 반환 핀을
누르면 호환되는 후속 입력의 초안을 수정할 수 있다. 저장과 명시적 실행은 별개다.

`NativeAcceptance --section=branch-call-cards`는 두 작성자와 읽기 전용 브라우저로 취소,
창 닫기와 반대 갈래의 독립 확정, 잘못된 타입 및 형제 갈래 차단, 하위 초안의 그룹 삭제 반박을
확인한다. 원본 폴더를 분리한 뒤 확정 리비전의 첫 실행은 4 → 6 순서, 재시작과 분기 삭제 및
그룹 Undo 후 조건을 바꾼 실행은 90만 관찰한다. Linux에서는 호스트 준비 후 소스·컴파일러 및
프로젝트 DLL 접근도 추적한다. win-x64 빌드와 Windows Edge 실행 증거는 구분한다.

범위는 기존 편집 허가가 있는 삽입 위치와 직접 호출 계약이다. 임의의 가져온 분기, 합류점,
switch·비동기 포트에 삽입 권한을 새로 부여하지 않는다. 기존 호출의 다른 함수로의 교체와
소비자 일괄 재연결, 임의 메서드 수신자, 새 반복·대기 제어는 이번 경로에 포함하지 않는다.
다음에는 기존 호출 교체 시 명시적으로 보존할 수 있는 바인딩과 하위 소비자 증명을 먼저 대조한다.

### v923 P2 · 고정 앵커 위젯과 프로젝트 해상도

- 기준은 v923 `dist/io-editor.js`의 readLayout, widgetNameKey, slotStyles, orderNeighbor, setWidgetProperties와 `project-metadata.js`의 screenResolution이다. UIOrder에 선택형 ScreenLayout, CanvasLayout, ButtonLayout과 공통 Arrange를 추가했다. 기존 PanelLayout/ControlLayout에는 새 필드를 강제하지 않는다.
- 프로젝트별로 명시한 이름·크기와 개인 미리보기 선택을 분리한다. 폭·높이는 1~8192 정수, 같은 크기의 중복 등록은 거부한다. 위젯 이름은 trim 후 1~60자이며 구성 전체에서 NFKC와 소문자를 적용해 중복을 검사한다. 이름·부모·순서가 바뀌어도 원본 선언 ID는 유지된다. 형제 순서는 Order와 ID로 결정한다. 부모 크기와 정수 앵커·피벗을 적용하며 버튼에는 관리 PNG의 ID와 해시만 저장한다.
- Finder의 배치와 일반 객체 창은 같은 로컬 필드를 쓴다. 화면 기준 선택은 저장하지 않는다. 승인한 Home 소유자만 그림을 연결한다. 확정 시점에 필드 그룹의 최종 후보를 검사하고 참조 중인 자산 삭제를 막는다. 저널 재생과 명시적 Build에서도 같은 제약을 적용한다. 확정 그림만 독립 실행물로 복사한다.
- 집중 시험은 NativeAcceptance의 `widget-screens`, 기존 `ui-order-layout`, `ui-order-hierarchy`다. 새 예제는 두 패널·두 버튼의 이름 중복과 해시 거부, 닫기와 다시 열기, 8개 필드 Save·그룹 Undo·재저장, 재시작, 미저장 편집과 분리된 Build/Run, 320×180 및 480×270의 실제 RunSurface 픽셀과 분리된 실행물의 Hit를 확인한다.
- 경계는 직접 선언된 단일 구성, 화면을 포함해 64개, 루트 패널 32개, 패널 아래 버튼 한 단계, 고정 앵커와 비율 유지 PNG다. 예제의 초기 화면은 Compact다. v923의 전체 프로젝트 설정 UI, 이전 해상도 자동 변환, 새 프로필 노드 추가·삭제, 자유 중첩·그리드·스크롤·늘어나는 앵커, 전체 이미지 모드, 실제 게임 장치 이벤트·소리와 다른 UI 참조는 후속 범위다. 프로필 선택 및 소프트웨어 화면 크기 변경은 실제 포인터 이벤트 전달을 증명하지 않는다.

### v923 행동·음원과 실행 연결 · widget-screens

- 기준은 v923 `dist/input-action-editor.js`의 키 캡처와 확인·취소, `dist/sound-editor.js`의 자료 ID 및 음량이다. 선택형 UIOrder의 PressedBinding에 기존 ButtonLayout과 확정 키, 선택적 관리 자산 ID·해시, 음량을 저장한다. 선언 ID는 유지되며 참조 변경과 Undo는 기존 공동 저장 경로를 쓴다. 소유자가 음원을 지정하고 프로젝트별 확정 키 목록은 승인할 때 고정한다.
- Home 실행 화면에 초점이 있는 동안 단일 키 누름을 FrameControl로 전달한다. 예제는 두 버튼의 실제 공통 Activate를 호출하고 반환값과 활성 상태를 RunSurface에 그린다. RunAudio.DecodeWave는 패키지에서 확인한 PCM16 WAV를 재생용 샘플로 바꾼다. 브라우저의 명시적 소리 켜기 이후에만 Web Audio에 예약한다. 편집기 미리보기는 게임 입력을 만들지 않는다.
- Linux Chromium `widget-screens`에서 미확정 키 거절, 자산 삭제 방지, 그룹 Undo, 일반 저장 중 원본·컴파일·프로젝트 DLL 접근 부재, 재시작 후 확정 6 및 자료 4로 Build/Run, 두 음원의 2,048/3,520개 예약 샘플과 실제 화면 변화, 원본이 없는 복사본 별도 실행까지 확인했다. 실행법은 `examples/widget-screens/README.md`에 있다.
- 이번 범위는 선언된 행동의 단일 키 누름, 단일 재생, 16kHz 모노 PCM16 기본 WAV 헤더, 0~100% 음량이다. 포인터 좌표 전달, 보조키·연타·키 해제, 터치·패드, 별도 소리 정의 편집기, 다중 믹스·루프·피치·공간음·자막과 물리 출력 장치 검증은 포함하지 않았다.

### v923 실행 화면 포인터와 버튼 계약

- v923 `dist/io-editor.js`의 부모·형제 순서와 편집기 포인터 캡처, `dist/input-action-editor.js`의 입력 후보 수집은 편집 동작이다. 실제 게임 입력은 명시적으로 실행한 프레임 소유자와 표시 중인 RunSurface에 한정한다. 기존 RenderInput.Pump의 플랫폼별 장치 처리는 유지한다.
- FrameControl.EnableTap은 선택 사항이다. 마우스 기본 버튼이나 단일 터치의 누름·뗌 위치를 같은 입력 순번으로 전달한다. 브라우저는 표시 배율과 중앙 맞춤 여백만 해석한다. 승인된 게임은 실제 표시용 UIOrder 구성에서 Hit를 두 번 호출한 뒤 같은 활성 버튼의 유일한 PressedBinding을 키보드와 동일한 경로로 실행한다. 새 선언 형식이나 추가 저장 단계는 없다.
- 집중 확인 항목은 `widget-screens`의 배치·입력 저장 및 Undo, 다시 열기, 명시적 Build/Run, 그림과 겹친 버튼, 노출된 형제, 빈 부모, 여백, 포커스·캡처 취소, 오래된 화면 거부, 오디오와 별도 실행물 비교다. 영향을 공유하는 기존 항목은 `run-output`과 `scene-experiment`다.
- 그림은 ButtonLayout의 Image 장식이다. 독립 자식 위젯 트리, 다중 터치·펜, 드래그 동작이나 임의의 동적 UI 장면은 이 구간의 지원 범위 밖이다. 브라우저의 터치 에뮬레이션과 실물 터치 장치의 결과를 구분한다.

### v923 중첩 캔버스와 신축 앵커

- 근거는 원본 `io-editor.js`의 `anchorRange`, `slotStyles`, `upgradeSlot`, `widgetMove`다. 캔버스에서 한 축만 또는 양쪽 축 모두 범위를 채우는 100% 신축과 축별 고정 배치를 지원한다. 신축 시 양쪽 여백을 적용하고 고정 크기·위치·피벗 초깃값은 보존한다. 비율 가감, 소수 단위 편집, 자동 콘텐츠 크기, 행·열·격자·스크롤 컨테이너는 별도다.
- 기존 UIOrder 패널의 숫자 Id를 고정하고 ParentId로 승인 범위의 부모를 지정한다. 0은 루트다. 버튼은 기존 Panel 객체 참조를 유지한다. 편집기와 팩은 같은 부모 기준에서 픽셀을 계산하고, 형제는 순서와 선언 ID로 정렬한다. 깊이는 기존 32개 패널 한도 안에서 결정된다. 불투명 직사각형과 버튼 내부 그림이 대상이다. 새 컨테이너의 동적 생성, 임의 마스크 및 원본 파일 자동 변환은 포함하지 않는다.
- 편집은 기존 필드 초안과 묶음 저장·Undo를 사용한다. 순환, 누락 부모, 잘못된 앵커 범위는 승인 전 편집기와 확정 후보 검사에서 거부한다. 서버는 기존 위젯 인덱스만 검사한다. 이전 고정형 팩과 해당 프로젝트는 기존 스키마 그대로 허용한다.
- `widget-screens`는 실제 Home에서 Left → Right → Inset과 형제 버튼의 배치, 25개 필드 저장과 그룹 Undo, 재시작, 미저장 변경 격리, 명시적 Build/Run을 확인한다. 320×180과 480×270에서 Back의 폭은 50과 130이다. 별도 실행물의 `--check-nested`는 원본 없이 두 크기의 픽셀·Hit 결과를 남긴다. 기존 독립 항목은 `ui-order-layout`과 `ui-order-hierarchy`다.

### v923 중첩 박스와 그리드

- 원본 `dist/io-editor.js`의 `slotStyles`(201), `orderNeighbor`(1292), 형제 교환(1609), 그리드 트랙 계산(2035)을 UIOrder의 기존 패널·버튼 계약에 연결했다. 부모 패널마다 자유 배치, 가로 박스, 세로 박스, 그리드를 고른다. 네 방향 안쪽 여백, 간격, 열 수와 자식의 고정·신축 설정을 같은 객체 필드로 편집한다. 초기 자유 배치와 이전 팩 계약을 유지한다.
- 박스 주축은 고정 크기와 간격 및 신축 여백을 제외한 나머지를 신축 형제끼리 균등 분배한다. 그리드는 행 우선이며 마지막 행의 빈칸도 열 폭을 유지한다. 두 경로 모두 누적 경계를 픽셀로 반올림한다. 패널과 버튼의 순서를 먼저 통합 계산한 다음 기존 하위 트리 클리핑·Compose·Hit를 사용한다.
- 배치 트리의 방향 버튼은 선택한 편집 가능 형제의 고유한 Order 값만 교환한다. 그리드 상하 이동 시 중간 항목은 그대로다. 한쪽 체크를 풀면 미완성 교환을 배치 저장에서 차단한다. ID, 자식 연결, 행동 바인딩은 유지한다. 기존 필드별 개인 초안, 대상별 사전 협의, 묶음 저장과 Undo 경로를 사용한다.
- 집중 시험 `widget-flow`는 Home에서 박스 안의 그리드까지 편집하고 미리보기를 닫고 다시 연다. 저장 → Undo → 재저장 후 호스트를 재시작하고 두 필드에 미저장 변경을 남긴다. 확정 리비전 3의 Build/Run에서 320×180과 480×270의 버튼 표시, 마우스·터치 입력과 이동 전 위치의 빈 판정을 검사한다. 편집기 종료와 원본 격리 후 별도 실행물에서도 픽셀과 Hit를 대조한다. `widget-screens`는 자유 배치·신축·겹침·음원 회귀 범위다.
- 이 범위는 명시적으로 연결된 기존 패널과 버튼에 한정한다. 스크롤, 내용 기반 자동 크기, 비균등 신축 가중치, 런타임의 동적 위젯 생성은 남아 있다. 실제 Windows와 물리 터치·스피커는 별도 검증 대상이다.

### v923 음원 구간과 반복

- 기준은 `dist/sound-editor.js`의 `definition`(47), `playbackBounds`(61), 원본 시각 규칙(132), `applyMediaSettings`(315), `finishRange`(490)다. 기존 PressedBinding에서 원본 기준 초를 입력하고 시작·종료 샘플과 반복 여부를 일반 필드로 저장한다. 볼륨은 기존 정수 백분율을 사용한다. 기존 스키마와 전체 재생도 지원한다.
- 호스트 소유자만 정확한 관리 음원 ID와 해시로 미리듣기용 WAV를 읽는다. 미리듣기 계산과 정지는 브라우저에서 처리한다. 미저장 값은 명시적 Save 전까지 전송하지 않는다. 게임은 승인된 빌드의 RunAudio.DecodeRegion과 PlayClip, PumpClip으로 독립 재생한다. 게임 오디오를 켜면 편집기 구간 미리듣기를 중단한다.
- `widget-sound`는 원본 두 개의 샘플과 길이, 반복 경계, 연속 오디오 예약, 전환·정지, 일괄 저장·Undo, 재시작, 승인 리비전 3과 자료 리비전 2를 확인한다. 원본과 Home 없이 실행한 결과도 샘플 해시로 대조한다. `widget-screens`와 `run-output`은 버튼 경로와 기존 원시 PCM 출력의 회귀 시험이다.
- 범위는 16 kHz 모노 정규 PCM16 WAV, 한 음성, 1배속이다. 원본 v923은 속도 변경 시 음높이를 보존한다. 속도·피치 독립 처리, 표준 자막과 청각 보조 자막 및 화자·언어 참조, 파형·프레임 탐색은 후속 범위다. 실제 장치 출력은 별도 검증 대상이다.

### v923 · 게임 음원과 직접 자막

- 기준은 원본 `dist/sound-editor.js`의 trackDefinition, captionsAt, paintCaption과 인계서 70·104행이다. 일반·폐쇄 트랙별 끄기, 단일, 구간별, 직접 입력과 고정 화자를 복원했다. 원본 WAV 초 단위의 시작 포함·끝 제외 조건을 적용한다. 폐쇄 자막이 먼저이고 같은 트랙의 겹침은 원본 시작 시각, 동률은 작성 순서다. 기존 괄호는 유지한다.
- UIOrder의 기존 소유자 전용 소리 설정에 두 필드를 연결한다. 각 트랙은 하나의 충돌 대상이다. 구간 ID는 편집 중 유지되고, 끄기는 설정만 바꾼다. 같은 트랙의 동시 변경은 전체 트랙이 충돌한다. 트랙당 구간 최대 4개, ID·설정 포함 UTF-16 1024단위다. 변경은 공유 초안에 남고 기존 묶음 저장·Undo를 거친다. 이전 팩에는 필드를 강제하지 않는다.
- RunAudio가 확정 구간과 교차하는 자막을 샘플 범위로 만들고 PCM과 함께 전송한다. Home 게임 출력은 실제 WebAudio 예약 시각과 반복 길이를 사용한다. 게임의 모두·일반·폐쇄·끄기는 로컬 표시 설정이다. 정지·교체·큐 폐기 시 이전 표시를 비운다. 게임의 독립 프로세스는 표시 자료를 생산하고 Home은 화면 위에 그린다. 독립 프로세스 자체의 OS 자막 창이나 픽셀 합성은 없다.
- `widget-sound`에서 실 WAV 편집·미리듣기, 저장·Undo·재확정, 중복 ID 거부, 재시작 후 미저장 문구 격리, 명시 Build/Run, 반복·곡 교체·정지, 소스 없는 독립 출력 검사를 연결했다. `widget-screens`와 `run-output`은 기존 키·탭·출력 회귀 대상이다.
- 문장 참조와 명사·객체 변수 화자는 언어 데이터 및 런타임 객체 해석 계약을 연결한 뒤 다룬다. 속도·피치 독립 처리, 파형 탐색, 물리 장치 출력은 여전히 별도다. 디스플레이 한 프레임보다 짧은 표시는 건너뛸 수 있다.

### v923 · 문장 정의와 단어 화자 첫 연결

- 근거는 v923 `definition-catalog.js` 96–97행, `language-editor.js` 272–306행, `language-content.js`의 projectLanguageConfiguration, candidates, resolveNoun, resolveSentence 및 `sound-editor.js`의 speakerText, resolveCaption이다. 인계서 44·70·104행과 같이 편집기 표시 언어와 게임 콘텐츠 언어를 구분한다.
- 기존 Registry의 네임스페이스 ID, schema와 object, 명시적 always 루트, Planner가 연결한 typedData와 typedDataContracts를 사용한다. 언어 전용 전역 파일 형식은 추가하지 않았다. 선택형 Confectory.Language 팩이 기본 언어 설정, 문장, 단어 스키마와 공통 Resolve 함수를 제공한다. 직접 참조 대상은 프로젝트가 이미 등록한 로컬의 상속 없는 완전한 정의다. 표시 이름으로 찾지 않는다.
- UIOrder에서 자막 문장과 화자 단어를 따로 선택하고 직접 입력으로 전환할 수 있다. 참조를 선택해도 정의는 저장 대상에 자동 추가되지 않는다. 기존 객체 창과 같은 필드 초안, 체크한 정의만 함께 저장하는 경로, 묶음 Undo를 쓴다. 잘못된 종류나 다른 팩 ID는 거부한다. 정의의 번역은 언어별 단일 필드이며 귀속된 객체 권한을 유지한다. 자막은 기존 소유자 전용 편집 범위를 유지한다.
- 게임의 기본 요청은 프로젝트의 DefaultContentLanguage다. 실행 시 언어를 지정할 수 있으며 해당 번역이 비면 요청 언어의 기본 코드, 정의의 DefaultLocale, ko, en, 나머지 선언 순서를 따른다. 자막은 기존 RunAudio 경로에서 해결한 문구와 원본 샘플 시간을 함께 출력한다. 준비된 `widget-sound` 시험은 15개 대상 동시 저장·Undo·재확정, 재시작, 초안 격리, 실제 영어·한국어 대체 표시, 소스 없는 독립 게임 ja·en-GB 선택 및 원본 PCM을 확인한다.
- 지원 범위는 v923 기본 언어 10종, 언어별 128 UTF-16 단위의 일반 문장 및 단어 기본형, 기존 등록 정의의 편집이다. 임의 로캘 및 언어 목록 관리, 동적 신규 정의의 참조 등록, 문장 속 단어·수치 슬롯, 조사·성수 활용, 객체 변수 화자, 스타일과 외부 번역은 포함하지 않았다. 이전 팩과 일반 직접 자막은 언어 팩을 요구하지 않는다.

### v923 · 정의 브라우저에서 문장과 명사 만들기

- 원본 `app.js`의 uniqueObjectName·beginBrowserCreate, `definition-catalog.js`의 문장·단어, `language-content.js`의 기본 언어 대체, `sound-editor.js`의 문구·화자 선택을 대조했다. 표시 이름과 불변 ID를 분리했다. 프로젝트 권한과 명시적 Save는 복구 코어를 따른다.
- 선택형 Confectory.Language 0.2.0과 UIOrder 자막을 등록한 프로젝트의 소유자는 Finder에서 관리 객체 생성 양식을 열어 문장 또는 명사를 만든다. 기존 RevisionJournal의 생성 묶음과 필드 단위 버전을 사용한다. 자막은 확정된 ID만 참조한다. 표시 이름으로 검색하고 이름만 변경·묶음 Undo할 수 있다.
- 집중 시험 `language-authoring`은 두 선언의 생성, 참조 선택, 저장·Undo·재확정, 연결 이후 이름 변경, 삭제 보호, 재시작과 명시적 Build/Run, 원본 경로 없이 별도 실행한 언어 대체 및 PCM을 검사한다. `language-scope`는 소유자·편집자·제한된 열람자 사이의 권한과 닫힌 창 초안 반박, 다른 언어 변경 및 중복 이름 거부를 검사한다.
- 0.1.0 계약은 기존 정의를 ID로 사용한다. 0.2.0에서도 코드 참조 부재를 보장할 수 없어 고정 스키마 객체 제거·생성 취소 Undo는 차단한다. 삭제 제한 검사는 꺼진 트랙과 보존된 구간도 읽는다. 단어 활용, 문장 슬롯, 변수 화자, 외부 번역, 범용 팩 설치 및 임의 언어 추가는 이 구간 밖이다.

### v923 · 스크롤 컨테이너와 게임 오디오 연속성

- 원본 `dist/io-editor.js` 11–13, 250–309, 661–670, 1152–1187행의 축·내용 크기·휠·터치 규칙을 대조했다. CanvasLayout의 가로·세로·자유 스크롤은 기존 박스 또는 캔버스의 자식 정렬과 앵커를 재사용한다. 명시적 최소 크기와 직계 자식 기준 범위를 함께 사용하며 UIOrder의 한 축 상한은 8192px이다.
- 위치는 확정 객체의 필드가 아니다. 미리보기는 화면·패널 ID별로, 실행물은 해당 인스턴스에서 패널 ID별로 보유한다. 스크롤을 적용한 UIOrder 합성 결과의 영역을 그리기와 Hit가 공유한다. FrameControl에서 휠 입력을 별도로 활성화한 경우만 현재 이미지와 승인된 입력 순서에 맞는 휠 이벤트를 받는다. 게임 드래그는 놓을 때 적용한다. 미리보기처럼 실시간으로 따라가는 게임 드래그, 관성, 중첩 스크롤 잔여 이동 전파, 콘텐츠에 맞춘 패널 자체의 자동 크기 변경은 포함하지 않는다.
- `widget-scroll`은 세 가지 배치의 편집기 값과 위치, 그룹 저장·Undo, 재시작 후 확정치만 사용한 Build/Run, 세로 영역의 클리핑·스와이프·클릭·탭·휠과 서로 다른 출력 크기를 확인한다. `widget-flow`는 기존 가로·세로 박스 및 그리드 회귀다.
- `widget-sound`에서 첫 교체 블록을 재생한 뒤 다음 읽기를 한 번 265ms 지연시켜 실제 WebAudio 예약 공백을 재현했다. 이전 사건의 정확한 CPU 원인은 특정하지 않았다. RunAudio는 재생 시작 때 기존 PCM 블록을 묶어 공개하고 Home은 활성 재생 중 읽기 간격을 줄인다. 캡션 시계, 교체, 무음 처리와 적체 상한은 그대로다. 10블록 12,000샘플과 75ms 예약 간격을 함께 검사한다. 버퍼를 초과하는 장기 지연이나 실제 장치의 무중단 출력은 보장하지 않는다.
