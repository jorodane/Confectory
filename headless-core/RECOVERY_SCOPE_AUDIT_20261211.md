# Recovery scope audit — 2026-12-11, 65dbe32 product

This audit compares the existing native implementation/reference and confirmed
user decisions with the reconstructed editor. The old broad A–D table is an
inventory, not a current per-feature PASS claim. The product revision audited
is `65dbe32d6e0334129567529779abe424eec1eaff`; the current
NativeAcceptance dispatcher had 191 functional sections plus the separate performance section at that checkpoint. The name count is not
a feature count, and the historical lost 155-section list is still unavailable.
The full regression is tracked independently with its exact section receipts.

## Authority and classification

- Confirmed 2026-10-05: namespace-qualified element identities, explicit
  dependency binding at Build, and derivation rather than rewriting parents.
- Confirmed 2026-10-07 semantic exploration/Context Menu design: Function
  declarations and typed inputs are the authority, a Worker explores the
  semantic tree, and an Entry Point is a recommendation, not an access
  boundary. Context Menu is a View of eligible Functions, not a new Action
  execution system. Runtime/Development scope is distinct.
- Confirmed 2026-10-15 Blueprint design: graph owns flow, independently
  implemented function nodes share contracts, and a user can dive into a
  node to edit or subdivide it without inferring a graph from arbitrary C#.
- Confirmed override policy:
  [V536_OVERRIDE_CONTRACT_POLICY](../docs/V536_OVERRIDE_CONTRACT_POLICY.md).
  The public override keeps the original input/output ABI; source owner,
  registered parent, selected target and copy identity are distinct.
- The user's 2026-11-29, 12-01 and 12-03 Save/collaboration corrections
  supersede the old direct author Review/Confirm and whole-file publication
  workflow. Human Save uses confirmed semantic deltas, not self-Review.
  Local net dirty object lookup is followed by exact target overlap.
  Preflight contains identity/version metadata only; successful durable
  commit publishes values. Window open/close stays local.
- Later explicit recovery direction: source C# can be authored; raw
  proprietary declaration files cannot be directly edited. A historical
  raw-source Save must be restored as an equivalent typed semantic
  operation, not as a writable .celem/manifest editor.

Classification below:
**G** = actual existing operation documented and implemented in the earlier
native editor, missing/limited in the reconstructed entry point;
**P** = confirmed product direction not established as an already restored
legacy workflow; **V** = platform, fidelity or consent/verification gate;
**X** = deliberate refusal or unsupported/unapproved expansion, not a missing
feature. A guard is not itself proof of a missing feature; G rows have
historical source/acceptance and a concrete current capability limitation.

## G: actual existing authoring operations still limited

| Priority / operation | Earlier native evidence | Reconstructed boundary and finite acceptance |
| --- | --- | --- |
| G1 / **Restored bounded body-only** — One Save of several directly owned native C# function bodies in the same Information editing workflow (A08/A12, fixed information row 8) | [V536_I5_6_RESIDUAL_RECONCILIATION](../docs/V536_I5_6_RESIDUAL_RECONCILIATION.md), [VALIDATION_V536_INFORMATION_SHARED_BODIES](../docs/VALIDATION_V536_INFORMATION_SHARED_BODIES.md); original `targets/element-authoring/InformationFunctionBodyBatch.cs` and related batch authoring. | [MixedAuthoredSave](LocalWebProbe/MixedAuthoredSave.cs) now admits 2–8 distinct captured direct single-common C# implementations with the same proven project-owned Information owner (exact native `contain function` origin and owner-generated function identity; one direct implementation and unchanged positional contract). `shared-information-bodies` verified two native long functions, different native argument names, shared caller, cross-owner/included-function refusal, target-only closed draft rebuttal, malformed final value atomic refusal, direct one-frame Save, independent body and grouped Undo after source-offline restart, actual Build/Run. No unrelated structural root or raw declaration editing. General target/provider, inherited, dynamic or managed-pack-owned variations and combined contract changes are not implied; G2/G3 remain. |
| G2 / **Dynamic return mapping + captured same-owner C# long/double/Kind chain restored** — Actual explicit return/nominal contract change with consumer correspondence (A08/A10, fixed information rows 8–9) | [V666_NATIVE_RETURNS](../docs/V666_NATIVE_RETURNS.md), [V666_NATIVE_RETURN_CHAIN](../docs/V666_NATIVE_RETURN_CHAIN.md), [V666_PRIVATE_CALLEE_RETURN](../docs/V666_PRIVATE_CALLEE_RETURN.md), [V666_CONNECTED_NATIVE_TYPES](../docs/V666_CONNECTED_NATIVE_TYPES.md). These record finite direct-owner cases with user-authored replacement bodies and explicit output remapping, not arbitrary automatic conversions. | [FunctionCreation](LocalWebProbe/FunctionCreation.cs) and the existing native tracked-call migration now admit an explicit return replacement for a closed-source ordinary locally authored unbound function, preserving every parameter and out identity/type/role/order. The user provides a positively proved typed body and explicitly selects an existing same-old-type out for every real old-return binding. `explicit-return-migration` verifies int→bool, two distinct caller graphs, exact bound targets, malformed/missing correspondence refusal, peer closed draft rebuttal, one confirmed frame, Build/Run, restart, exact inverse/redo and stale inverse refusal. This is one ordinary call per graph; captured original shared call chains, long/double and nominal contracts, private/captured wrappers and multiple functions in the same transaction remain distinct original scope. Reuse native distinct Information struct/Kind enum/Module interface identities; no automatic conversions or inferred C# rewrites. [CapturedInformationReturns](LocalWebProbe/CapturedInformationReturns.cs) additionally admits an exact captured same-Information direct common C# closure, with explicit long/double or captured Kind identity, exact named provider/import signatures and all connected consumers/out body replacements in one confirmed receipt. Closed local peer draft rebuttal, no inferred conversion, wrong nominal type and stale old-return consumer refusal, source-offline Build/Run, independent data, grouped inverse/redo and restart are tested. Captured graphs, other nominal return sources, cross-owner migration and unproved source references remain refused. |
| G3 / **Private forwarding reapplication and captured native serial After/frame restored** — Original wrapper card “원본 계약 갱신” for existing captured/private/registered calls and accompanying ordinary frame edits (A10/A11, fixed row 7) | [V536_ROW7_REMAINING_BOUNDARY](../docs/V536_ROW7_REMAINING_BOUNDARY.md), [VALIDATION_V536_COPY_WRAPPER_FRAME_SAVE](../docs/VALIDATION_V536_COPY_WRAPPER_FRAME_SAVE.md), [VALIDATION_V536_REGISTERED_TARGET_ABI](../docs/VALIDATION_V536_REGISTERED_TARGET_ABI.md); original `targets/element-authoring/InformationFunctionPostCalls.cs` / `PrivateImplementationCopy.cs`. Existing tests include explicit old/new input/output mapping and user-authored wrapper text/helpers. | `private-shared-call-contracts` and `private-ref-forward-contracts` already restore scoped newly inserted calls and the generated native default serial After, with all participating target call sites, exact storage and grouped inverse. [BlueprintInsertion](LocalWebProbe/BlueprintInsertion.cs) generates that wrapper from `BlueprintCallAfter`; [ObservedBlueprint](LegacyFormat/ObservedBlueprint.cs) excludes captured opaque `postCall` from the scoped methods topology. The `explicit-wrapper-migration` scenario now re-applies user-provided After source and a positively proved pure static int helper on each of three existing private forwarding calls during exact value/ref and typed binding migration. Missing authored wrapper correspondence, unknown target, and unproved helper are refused; the grouped inverse restores the original native default/explicit selection and actual target execution. Captured pre-existing opaque/registered wrapper admission, ordinary frame input combined in the same receipt, and wider explicit wrapper contracts remain genuine original scope. Do not make every wrapper/mode/context combination a to-do. [CapturedBlueprintWrapper](LocalWebProbe/CapturedBlueprintWrapper.cs) admits the original flat direct common native Methods After call with exact registered import and contract, and explicitly reapplies After and helper source together with the unique adjacent authored frame. Target-only closed draft rebuttal, wrong native hash refusal, one two-target receipt, actual Build/Run, grouped inverse/redo and stale inverse after a later frame change verified. Captured public switch wrappers, changed ABI and additional frame/copy composition remain separate. |
| G4 / **Captured helper region and bounded explicit typed input restored; broader node ABI remains** — Typed code-node parameter contract and protected static helper regions (A10/A11/B05) | [BLUEPRINT_STATIC_METHODS_AND_PARAMETERS](../docs/BLUEPRINT_STATIC_METHODS_AND_PARAMETERS.md), [BLUEPRINT_PROTECTED_CSHARP_EDITOR](../docs/BLUEPRINT_PROTECTED_CSHARP_EDITOR.md). Original methods profile has node-owned `source` + optional `helpers`, typed parameter mapping and protected outer C# sections. | [ObservedBlueprint](LegacyFormat/ObservedBlueprint.cs) now admits an explicit existing native helpers string on a direct synchronous next leaf in an approved switch-profile graph; [AuthoredSourceTarget](LocalWebProbe/AuthoredSourceTarget.cs) separately projects source and helper semantic regions, replacing only their exact record literals during explicit Build. `native-helper-regions` verifies independent draft/save, same-target rebuttal, reader restriction, two separate frames, source-offline replay and actual native helper execution/restoration. Raw direct-file edit retains its original four-field envelope. Graph transfer with captured helpers is not admitted. `BlueprintCodeContract` uses the same native definition reapplication receipt for existing direct synchronous switch-profile next code nodes without helpers/context: exact one added int/bool/string input, explicit literal binding, unchanged retained parameters/return/arguments, replacement C# body, grouped restamp, inverse/redo and stale source guard. `native-node-contract` verified actual target-only rebuttal and Build/Run including the restored body and later source change. Helper creation on absent regions, modifying helper-bearing contracts, nested/ref/out/nominal inputs and wider output/consumer reconciliation remain. Keep source editing distinct from declaration file editing. |
| G5 / **Direct and existing nested value/ref/out retained flow restored** — Open an existing individual C# action as an internal flow without interpreting its text (M11) | User's 2026-10-15 design; [BLUEPRINT_NODE_INTERNAL_FLOW](../docs/BLUEPRINT_NODE_INTERNAL_FLOW.md), `VALIDATION_V666_NODE_INTERNAL_STORAGE.md`, v821 documented original entry from logical code and graph. The older product preserves the original node ID, typed contract, code record and exact qualified internal source. | [BlueprintInnerFlow](LocalWebProbe/BlueprintInnerFlow.cs) now wraps a directly owned existing zero-input void next leaf in the native switch profile into a one-code-child private graph, retaining the outer stable ID, definition, signature/edges and actual record hash. It uses the native retainedCode metadata and exact qualified child source, a single three-target confirmed receipt, immutable original record and separately editable child, grouped prior inverse/redo with exact versions and refusal after a later child edit. `native-inner-flow` verifies the actual closed local peer draft rebuttal, browser nested projection, source-offline Build/Run, restart and native child execution. Original pre-Confirm local preview, nonvoid/ref/out/whole-body/selector contexts, nested existing leaf conversion and mixed additional edits remain. No C# decompilation or inferred structure. The existing native Switch profile now also preserves a nested typed ordinary leaf and its direct caller storage: the retained qualified ID, outer binding and original record are unchanged, the inner leaf forwards its exact ref/out inputs and exports the original return without inference. Actual separate and aliased ref/out CLR calls produce identical outputs before wrapping and after Undo/redo; only explicit child source changes alter the values. Root/whole-body this context, selector/branch conversion, additional nominal/array shapes and original pre-Confirm preview remain separate. |
| G6 / **Existing public return, captured public branch declaration and standalone root sync/async restored** — Public root execution branch definition/return selection and explicit sync/async transition (M12 / M4) | [BLUEPRINT_ROOT_EXECUTION](../docs/BLUEPRINT_ROOT_EXECUTION.md), [M4_ASYNC_TRANSITION](../docs/M4_ASYNC_TRANSITION.md), [M4_PUBLIC_COMPLETION](../docs/M4_PUBLIC_COMPLETION.md) and the original [V666_ACCEPTANCE](../docs/V666_ACCEPTANCE.md) tracked actual native authoring and execution. | [BlueprintPublicReturn](LocalWebProbe/BlueprintPublicReturn.cs) exposes each existing declared root execution-return branch ID and display label via the exact native return-selection proof, preserving the ordinary data binding and separate IInvoke contract; `native-public-return` verifies actual IExecutionInvoke result 13/7/0 and ordinary int 17 through Build/Run, target-only rebuttal, invalid branch refusal and Undo. [BlueprintAsyncNodeEdit](LocalWebProbe/BlueprintAsyncNodeEdit.cs) adds explicit selected ordinary zero-input void leaf Task enable and exact inverse in an already native async root via BlueprintCompletionBranch plus user-authored body, definition reapplication, grouped Undo/redo, actual await order and source-offline replay. Existing completion wiring blocks inverse, not auto-conversion. Newly defining/removing public branch IDs with provider/caller mapping and whole ordinary-function sync/async contract migration remain; existing wider ref/out/typed/registered contexts are distinct. Never infer conversion or automatic await. [CapturedRootAsync](LocalWebProbe/CapturedRootAsync.cs) and [BlueprintRootAsyncEdit](LocalWebProbe/BlueprintRootAsyncEdit.cs) now also support the exact directly owned captured standalone entry with one original int action, explicit completion ID/body, exact closed source/caller proof and one native feature/graph/body group. Actual native async execution order, inverse and redo, captured synchronous caller refusal and source-offline replay verified. Connected caller conversion, ref/out/public-result combinations, already-authored async demotion beyond exact inverse and broader root declarations remain. [BlueprintRootPublicEdit](LocalWebProbe/BlueprintRootPublicEdit.cs) now adds/removes one stable public declaration and explicit root return selection for an exact imported native root and its sole proved direct ordinary/IExecutionInvoke C# consumer, preserving all retained IDs/values and ordinary return. Closed consumer draft receives target-only rebuttal, and native results 7→21→7→21 with data 17 verify actual Build/Run and grouped inverses. Multiple/Blueprint consumers, initial ordinary→public contract conversion, connected completion and unknown source closures remain. |
| G7 / **Bounded final owner structure and eight-copy + existing owner value restored** — Same-owner copy/structure atomic Save of the previously supported native operations (A02/A04–A08/A12) | [V536_ATOMIC_REMAINING_COMBINATIONS](../docs/V536_ATOMIC_REMAINING_COMBINATIONS.md), [V536_WIDE_MIXED_SAVE_SCOPE](../docs/V536_WIDE_MIXED_SAVE_SCOPE.md), `VALIDATION_V536_WIDE_MIXED_SAVE.md`. The earlier implemented combination includes 1–8 explicit new copies with owner value, new directly owned primitive definition, parent and module, and final usable slot validation. | Two native private copies + a complete captured owner compound value now pass on 65dbe32. [PrivateSlotCopy](LocalWebProbe/PrivateSlotCopy.cs) accepts up to eight independently proved private copy markers plus an existing scalar/typed root (same 64 total basis/targets). `wide-private-owner` verifies eight already registered typed function donors with one primitive owner value in a single confirmed browser group, closed owner draft rebuttal, latest independent body/value, actual native Build/Run, restart and exact grouped inverse/redo. [PrivateOwnerStructure](LocalWebProbe/PrivateOwnerStructure.cs) and [TypedPrivateOwnerStructure](LocalWebProbe/TypedPrivateOwnerStructure.cs) additionally admit the exact native final owner candidate of one new direct owner-private primitive field, an explicit compatible same-schema local parent, one direct module and up to eight copy markers (within the existing 64 target/basis bound). The original two-copy structural fixture is reproduced by `private-owner-wide-structure`: native long value above JavaScript safe integer range, exact same-schema parent with explicit retained local overrides, two independent module slots, target-only closed peer draft rebuttal, invalid last-copy refusal with zero partial frames, one complete group receipt, authorized observer projection, independent parent/owner and copied body changes, source-offline native Build/Run, restart, grouped exact inverse/redo and later new property edit with stale inverse refusal. Both slots are validated in the final native registry across admitted targets before journal append, not via intermediate attachment commits. [OwnedTreeAuthoring](LocalWebProbe/OwnedTreeAuthoring.cs) and its existing separate owner-specific schema proof remain unchanged. The staged group uses native schema validation, generated-type description, Planner binding and the existing owner materializer before explicit parent/module materialization in detached Build. The wider earlier declared budgets of multiple new primitive definitions, multiple modules, arbitrary changed parent contracts, root transitions from already attached owners, and every eight-copy structural combination are not verified by this fixture. Do not equate bounded restoration with complete parity or invent compound schema creation/ABI conversions as established requirements. |

G rows overlap at native dependency composition. Count each user operation
once (e.g. an existing private wrapper plus changed target does not become
another required separate ref/out permutation). The above can be sequenced
by actual GUI/semantic command: G1 with G2 proof, G4 with G5, G3, G6, G7 as
their prerequisite ownership/contract proofs permit. Do not widen proof
gates to make an old fixture pass.

## Already-integrated families: no duplicate restart from zero

The existing local-authoring-journey, Home/new/open/source-package/reusable
pack workflows, managed pack creation/transfer/typed references and
explicit target Build, native compound/serial relocation and group Undo,
ObjectModel property graphs, named out/ref storage, nominal schema/data,
icons and input/output display names, shared Finder/InstantTable projections,
composed Views and native ElementView/Module renderer, managed PDF/Office,
workspace memo and Finder search, Rig picture timeline and actual runtime,
UIOrder/FrameControl/RenderInput/Stage, physics/Experiment/MultiPlay,
runtime checkpoint/assets/browser package and Android source export have
specific named native integration scenarios. See [NativeAcceptance
coverage](NativeAcceptance/COVERAGE.md) and [roadmap](RECONSTRUCTION_ROADMAP.md).
These are bounded existing capabilities; the new whole suite assesses
regression, not the different G operations. No whole-feature PASS from
historical counts or a mock screenshot.

## P: confirmed product work not proven to be lost implemented behavior

- **Context Function and Worker semantic entry recommendation.** The
  2026-10-07 owner design explicitly calls for inherited/eligible Functions,
  generated typed inputs (including structured/ref selections), auto-binding,
  Runtime versus Development scope, and one Function mechanism for normal
  code and AI. [NativeContextAction](LocalWebProbe/NativeContextAction.cs)
  originally admitted only direct by-value C# self-provider contracts on
  parentless owners. The 2026-12-12 follow-up uses the native effective
  registered owner (including inherited providers and explicit opt-out),
  checks the current Function document, binds selected nominal values
  inside compound inputs and carries optional Finder recommendations to
  WorkerTasks. See [the read projection](LocalWebProbe/SemanticFunctionDiscovery.cs).
  Live caller-owned references, autonomous Worker traversal, AI-backed
  Function invocation and full distribution-time scope filtering remain
  separate. No new Action subsystem or game-specific actions.
- **Optional visual asset-generation workflow.** The owner confirmed the
  2026-10-05 Mesh generation/2D–3D common creation design (directional/
  structural harness, phenotype, Rig/Action/Motion, reusable Mesh-to-2D/3D
  outputs). Recovered RigMotion/RenderAuthoring/picture timeline and runtime
  prove existing managed art/pose usage, not that mesh generation or actual
  AI visual asset creation is integrated. No corresponding reconstructed
  Mesh generation pack/entry point was located. This is separate confirmed
  planned work, not evidence of a lost verified editor feature. Respect
  ready-made art without Rig, optional packs, explicit provider/asset
  authorization; no game-specific core renderer.
  **2026-12-12 follow-up.** The optional [MeshAuthoring](../packs/mesh-authoring/README.md)
  tool now covers a supplied triangle OBJ attached to one explicitly
  selected joint, dual projection, rigid posed OBJ and transparent PNG
  staging for the existing picture timeline. Generating geometry from a
  Concept, weighted skinning, multi-part material authoring and clip
  export are still open.
- **Broader user-defined View and runtime composition** must follow existing
  pack APIs and approved compiled renderer/explicit runtime contracts.
  Current independent views, shared draft, constrained compiled renderer and
  UI hierarchy/event/runtime tests already work. A completely arbitrary
  renderer ABI or automatically chosen scene/dependency graph is not
  established as an approved feature just by a sample.
- Preserve the original local collaboration/Helper hierarchy, source-free
  public projection and confirmed human function-save callback, reviewed
  Worker changes, task-driven status, YogiBox and grievance semantics.
  Current deterministic local provider tests are not actual trusted external
  provider execution. Real authorized integration remains a separate step.

## V: gates, not an extra local feature list

- Native Windows execution of the reconstructed latest revision; the
  published Windows trial remains `7426dc73b1af5193a6b206230623b4d71fd3ad8f`.
  win-x64 framework-dependent cross-build and Linux-hosted Windows target
  selection are not native Windows execution.
- Actual secure separate-machine LAN participant lifecycle and authorized
  live provider/account. Existing loopback/local roles, reconnect/review and
  deterministic fixtures are real bounded tests, not production transport
  or a warrant to connect external AI or internet.
- Android source-generation verification is distinct from SDK package,
  signing, emulator or device execution. No device install/publication.
- Actual v821 approved reference comparison and Windows/native input,
  visual/assets fidelity, GPU/audio/physical platform evidence. Use
  [V821_UI_BASELINE](../docs/V821_UI_BASELINE.md)'s confirmed behaviors;
  absence of the byte-verified reference is not a new design mandate and a
  Linux browser workflow is not pixel parity. No unsolicited v822 redesign.
- The ordinary Save isolation/performance, explicit Build and restart/
  recovery invariants remain shared acceptance criteria of every G/P slice.

## X: not required restoration, or still a design/authorization decision

- All mathematical permutations of ref/out/value, return/name/type/order,
  wrapper/opaque body/targets. Only the original explicit correspondence
  workflows above are requirements; a case rejected by the exact proof
  is not by itself a feature request. Do not derive mappings, invent
  casts/aliases/ref writes, silently omit consumers or text-rewrite C#.
- Changing public override ABI, assigning a new independent contract ID to
  an override, rewriting donated/registered/external source or automatically
  cloning every target. The documented 2026-10-25 normal prohibition and
  selected-target operation remain authoritative.
- Raw .celem/cpack/project file mutation, ordinary human self-Review,
  client dirty-value/set disclosure or server-side panel-open tracking.
  The older implementation's UI/receipt paths do not override later user
  design decisions.
- General multi-inheritance/unspecified resolution precedence or implicit
  merge; unapproved shared static state/initializer in node helpers;
  arbitrary reverse extraction of C# logic into graphs. Do not create a
  speculative mode, setter or new native ABI for unsupported cases.
- Arbitrary marketplace/mod hot-loader policy, automatic network exposure,
  real account/device/signing operations or external AI calls. Respect
  separate trust and actual requirements decisions; do not invent policy.

## Integrated regression continuation — exact Worker dependency correction

The original product froze at `65dbe32d6e0334129567529779abe424eec1eaff`.
The interrupted sequential run retained 132 of 191 functional sections (151
PASS lines) before `worker-source-graph`. There is also a separately registered
`performance` section. Three prior test-only corrections preserve native
assertions: private graph relocation eligibility, author graph projection
readiness, and Home new-card order inside the actual new/favorite/regular
groups. The pinned Windows trial remains `7426dc73`.

Worker source/graph refused native assign-compound with actual HTTP 409.
A separate diagnostic run confirmed scope, unchanged topology, presence and
write authority all true; five exact dependencies contained three absent,
admitted presentation targets. The restored icon fields are virtual at
version zero until first Save. The journal now accepts an absent Worker
dependency only with an explicit host proof of the exact version-zero
native descendant icon of that original compound removal; it does not
create a record for the icon. Existing dependencies still require actual
journal versions; unknown, nonzero absent and stale versions remain
refused. Both live journal and explicit build replay supply the same
narrow proof. All proposal dependencies, including the three virtual
icons, stay in the receipt and in target-only client conflict checks.
The browser test covers a first icon Save invalidating a prior proposal,
a closed peer's icon-only draft rebuttal, child source conflict, complete
dependency receipt, restored last confirmed child/icon, checkpoint replay
and real Build/Run. The core journal smoke covers exact virtual and
materialized-version proof, default/unknown/stale refusal and replay.

The correction changes the product after the first 132 completed sections.
Do not report an uninterrupted single-version 191-section PASS from
combined segments. Save the old and new segment identities, focused
core/browser evidence, later suffix coverage and latest cross-build
separately. Ordinary Save, graph topology and unrelated journal paths
are not intentionally broadened by this change.

### Completed partitioned acceptance, 2026-12-11 21:06 UTC

- All 191 functional sections (216 PASS lines) and the extra performance
  section (2 PASS lines) completed; no registered section skipped. The six
  staged runs completed 18, 7, 87, 20, 0, and 60 sections respectively (last
  count includes performance). The first 132 functional sections ran
  before the product fix; 59 after it. The final suffix exited 0 with
  67 PASS lines, 4542.0 s, 0 owned Linux processes remaining.
- Product correction checkpoint: `5013d52429205bb54c19d3499b49506305d78bbe`.
  Its adjacent `worker-scalar-proposal`, `public-projection` and
  `confirmed-checkpoint` focused rechecks each completed and exited 0;
  the native core journal smoke also exited 0. This is partitioned coverage
  plus concentrated changed-path verification, NOT one uninterrupted or
  one entirely latest-product full suite.
- Actual Chromium BrowserWasm static independent runtime, installed
  precompiled ElementView WASM (both native pack scenarios), and isolated
  custom Module renderer were executed, not optional skips. Android
  source export succeeded; APK or device execution not tested.
- Latest win-x64 LocalWebProbe and NativeAcceptance builds each 0 warnings,
  0 errors. No Windows-native runtime in this environment.
- Linux 15/405-object medians (ms): warm reopen 8.30/8.45, durable
  Save acknowledgment 11.85/13.85, first durable Save 98.8/100.3,
  warm durable Save 10.50/13.35; journal frame 226/226 bytes. Initial
  admission 3126/4706 ms and dispatch preparation 1684/1905 ms.
  Four owned-process traces: no compiler, project DLL, or original source
  access after readiness. Explicit Build is separate. These observations
  are from this Linux Chromium run, not Windows timings.
- Independent recovery patch and full run records are preserved in Library:
  `Confectory-recovery-7426dc73-5013d52-cumulative.patch`
  (SHA256 b4fd12de202e511fa5a8926a5dfbabde8b226b46826a9efee741ab60626417fa),
  `Confectory-regression-5013d52-complete-partitioned-20261211T210716Z.json`
  and `Confectory-5013d52-integrated-performance.json`.
