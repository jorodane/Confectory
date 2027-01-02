# Native acceptance scenario crosswalk

The supported entry point is unchanged:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release
```

The historical comparator is `probes/reconstruction_overlay.py --approved`
(36 Linux / 34 Windows PASS messages). It remains historical evidence and is **not**
invoked by the native runner. Its old panel-registration protocol and lost-close scenarios have now intentionally been superseded by the local-workspace architecture. The crosswalk is by exercised scenario rather
than by PASS-message count. Each section launches the real probe, uses its
actual browser handlers through local CDP, and where listed invokes the
existing explicit reconstruction/Builder and packaged executable. All
projects are synthetic, disposable fixtures. No real project is admitted.
A development-only `-- --section=<name>` selects a named section; omit it
for the full acceptance.

| Historical group (Python function or top-level stage) | Native section(s) | Native asserted behavior |
| --- | --- | --- |
| Initial final pack build, revision 0 | approved-base | Drift/scoped approval refusal, build-only receipt, exact persisted receipt, pack composition/count, packaged launcher output. |
| Final pack build, revision 3 | approved-base | Count + label edits, group removal, unsaved Count isolation, offline source, exact packaged output, wrong approval and stale revision rejection. |
| Final pack build, revision 4 | approved-base | Restart, grouped Undo, output and original-byte proof. |
| Transitive target portable | target-dependencies | Sibling pack registrations, abstract provider, real portable output and pack composition. |
| Transitive target Windows | target-dependencies | Actual target choice and output through portable Windows mapping; this is not native Windows host evidence. |
| Transitive target Linux (Linux only) | target-dependencies | Actual Linux launcher and output. |
| Wrong registry boundary/ID, invalid target-specific body, undeclared target | target-dependencies | Exact bad path, mapping, missing pack and identity refusals; invalid specialized source cannot fall back. |
| authored_acceptance: source/body | legacy-authored, integrated | Restricted scope digest, net revert without traffic, reader/external gates, same-target rebuttal/consent and stale, source-only invalid body, previous artifact remains executable. |
| authored_acceptance: child/group | legacy-authored, nested-compound | Descendant draft veto/consent and parked input, independent graph, confirmed edited child retained after removal/Undo and restart; actual lowering/build. |
| schema_acceptance | schema-scopes (fixed) | Fixed slots, duplicate/stale/one-shot rejection, supported int/string/bool, shared/inherited/foreign scope refusal, conflict/restart and catalog Build. |
| dynamic_schema_acceptance | schema-scopes (dynamic) | Same-name rebuttal/consent, concurrent distinct field additions, later scalar edits, stale and restart/Build. |
| object_creation_acceptance | object-scopes | Nested ownership, path collision, duplicate/type/role refusal, idempotent exact retry, disjoint and same-ID creation, typed values, restart/Build. |
| schema_object_creation_acceptance | pair-reuse, new-project | Atomic pair and independent additions, cross-kind namespace collision, typed fields, read-only gates, restart and Build. |
| schema_reuse_acceptance | pair-reuse, closed-lifecycle | Schema reuse after field addition, stale schema view, competing reuse/evolution, multiple consumers; consumer-only conflict, parked stale draft and unrelated value retained. |
| imported_shared_schema_acceptance | imported-lifecycle, integrated | Existing shared local schema field addition and consumers, readonly inherited/external declarations; Build and independent data. |
| schema_removal_acceptance | closed-lifecycle | Shared field remove/Undo, consumer-only conflict, preserved archive, stale/blocked creation, Build while removed and after restart/restore. |
| object_removal_acceptance | closed-lifecycle | Repeated local object tombstone/Undo, original schema, archive, parked stale draft, consumer-index guard and Build. |
| imported_object_removal_acceptance | imported-lifecycle | Reference and anchor refusal, existing declaration omit/restore, newly added field and latest values, repeated Undo/restart/Build. |
| blueprint_insertion_acceptance | serial-lifecycle, created-blueprints, legacy-authored | Native edges, same-slot and adjacent overlap, independent serial source edits, structural replay, invalid source retains old artifact. |
| blueprint_lifecycle_acceptance | serial-lifecycle | Two independent native positions, adjacent overlap, individual inserted/existing delete/Undo, parked stale draft, latest body, replay and actual removed/restored execution. |
| function_creation_acceptance | function-variants, new-project | Atomic typed public functions, multi-argument int and bool/string, same-ID conflict, independent creation and body/import, actual execution. |
| target_body_acceptance | function-variants, new-project | Common fallback and specialized body, overlap/stale, disjoint variants, existing caller specialization, replay, invalid specialized source and old artifact, corrected build. |
| catalog_integration_acceptance | integrated, new-project | One session with catalog and independent schema/object/body/Blueprint changes, shared field evolution, cross-kind namespace targets, explicit Build. |
| auto_integrated_acceptance | integrated, nested-compound | Two graphs with equal internal IDs stay isolated, independent body and structure, replay and real build. |
| blueprint_creation_acceptance | created-blueprints, integrated | Four typed int/string/bool/void contracts, canonical entry/exit, input/output, independent graphs/edits and actual typed execution; invalid node source preserves last build. |
| created_blueprint_structure_acceptance | integrated, created-blueprints, serial-lifecycle | Created typed serial structure, independent insertion/edit, repeated presence and grouped Undo, native execution. |
| dynamic_blueprint_edges_acceptance | created-blueprints, serial-lifecycle | Six cells with distinct positions, concurrent insert, stale reopened edge and bypass refusal, imported edge insertion and order, replay/Build. |
| native_compound_creation_acceptance | nested-compound | Native nested two-level compound, deep child edit/insertion, independent sibling edits, deletion/rebuttal/consent, parked draft, same latest body after Undo, actual lowering/Build. |
| native_call_cell_acceptance | typed-calls | Local/dependency function catalog, typed input/constant/prior output and return binding, invalid/missing/self arguments and producer dependency refusal, disjoint arguments, replay/real execution. |
| nominal_type_acceptance | nominal | Distinct CLR Kind/information/module contracts, exact same-shape rejection, typed Kind/ref/module chains and return, independent scalar edits, replay/actual CLR Build. |
| confirmed_history_acceptance | history-workspace, integrated | Passive exact before/after, absent prior, bounded pages, role denial, held history response and independent Save, restart. |
| panel_lifecycle_acceptance | history-workspace, integrated | Independent panels, dirty-close rejection, held open and lost-close recovery, role/store scoped layout and restart. |
| initialized_project_acceptance | new-project | Host empty project, no overwrite, cross-kind conflict, typed declarations, offline replay / portable and native-mapped target Build. |
| integrated_performance_acceptance | performance | Reverse-order 15/405 local objects, actual six-panel DOM readiness, selected response/frame size, durable journal, restart, per-stage timing. |
| Save and restart syscall audit (Linux only) | all traced sections, performance | No additional process launch, compiler or project-DLL opens in editing hosts; no original-source access after readiness; separate traced timing samples. |
| Approved inputs, exact revision, unsaved isolation, source preservation and group Undo | approved-base, integrated, new-project | Source byte hashes and journal verification, exact approval/revision, real source-offline replay. |

## Exact equivalence limits

This is scenario-level functional coverage, not a line-by-line translation of
every old assertion. Some historical fixture variants, exact per-event
affected-target set assertions, exhaustive rejection permutations, and precise
UI race schedules differ; they remain available in the historical runner.
The native runner adds checksum/tamper and partial-tail recovery checks.
Linux syscall checks are not available on Windows. Actual Windows runtime
and timing for the new native runner must be independently tested; a
successful win-x64 build is not evidence of native execution. Linux traces
and timings are not Windows results. The live Linux `.writer` lease marker
is checked by presence/size (its exclusive handle is intentionally locked);
all authoritative baseline and journal bytes are hashed exactly.

## Verified full native Linux run

The unchanged command completed all sections: **31 grouped PASS messages,
two PERF summaries, 406.8 seconds**, including the Release build.
55 adopted descendants were reaped; zero remained. Both the native
runner and unchanged probe built for win-x64 with zero warnings/errors.
The Windows native run is still unverified (the Linux launcher PASS
and syscall audit PASS are omitted there; 29 grouped PASS messages
are expected, not yet observed).

| Real native fixture size | 15 local objects | 405 local objects |
| --- | ---: | ---: |
| Admission (median) | 803.691 ms | 1310.338 ms |
| Connect (median) | 53.95 ms | 131.1 ms |
| First editable after connect (median) | 10.7 ms | 10.7 ms |
| Six parallel editable panels (median) | 20.05 ms | 11.75 ms |
| Warm selected open (median) | 2.7 ms | 3.0 ms |
| Save UI confirmation (median) | 6.25 ms | 5.8 ms |
| Save durable acknowledgment (median) | 5.35 ms | 5.0 ms |
| Other browser confirmed visibility (median) | 148.2 ms | 133.95 ms |
| Selected open response | 458 bytes | 458 bytes |
| Single confirmed journal frame | 226 bytes | 226 bytes |

These are one full Linux acceptance run's synthetic timing samples,
not a throughput guarantee or a comparison to the old Windows GUI.
The full JSON contains the distributions and p95 samples.

### Windows checkout newline regression

The first native Windows run of the expanded harness stopped in
`new-project` when a multiline C# raw literal contained CRLF (Windows
checkout), but the HTML textarea submitted LF. The old assertion waited
for the raw literal's CRLF rather than the browser's actual value.

Both `new-project` and `legacy-authored` now deliberately use CRLF on
every host. The first asserts the actual DOM LF value, the single
approved submit payload, exact LF confirmed values on two clients,
the exact journal value, restart/reopen and Build/Run. The latter
admits a CRLF source file, checks the original confirmed raw source
and LF textarea separately, verifies that editing and reverting is
clean and sends nothing, confirms the exact edited LF value and
journal record, and checks the original source bytes remain intact.
No actual confirmed values, journal hashes or file bytes are
normalized during comparison. Other multiline fixture text is
used as source/build input, and all authored textarea expectations
not already covered by these two scenarios use single-line strings.
The product/core behavior is unchanged.

The subsequent full Linux verification completed **31 PASS, two PERF,
441.1 seconds**, with the forced CRLF inputs. During preceding full-run
attempts, an unrelated login timeout and typed-call negative-test timeout
were observed. The harness now waits for the document and actual connect
handler before clicking, and waits for both writers' graph revisions
before testing an invalid argument. The negative test checks the exact
targeted HTTP 400/error response, settled retained draft, and unchanged
journal/store bytes instead of relying on UI status text that another
live event can overwrite. No product change or automatic retry is
introduced. Both win-x64 builds succeeded; the Windows runtime rerun
remains the user's outstanding verification.

### Windows default owner versus current user

A subsequent Windows native run from a different account rejected the
first newly initialized project's source with
`Import requires locally owned files`. On Windows the token's default
owner can differ from the user SID (for example, an administrator group).
See Microsoft's [TOKEN_OWNER](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-token_owner)
and [.NET WindowsIdentity.Owner](https://learn.microsoft.com/en-us/dotnet/api/system.security.principal.windowsidentity.owner?view=net-10.0).
This is a plausible cause of that user's failure, not an observed
classification of their token.

Fresh initialized project files, new private baseline/journal files, and
disposable acceptance source files now use a shared Windows-only
CreateNew helper. It supplies the **current user** owner and a protected
user-only ACL at creation and verifies both on the new open handle.
It never changes an existing file's ownership, overwrites a destination,
or accepts group ownership. Existing import, link/identity, permission,
freshness and journal verification remain in force. Linux creation is
unchanged. See Microsoft's [FileSystemAclExtensions.Create](https://learn.microsoft.com/en-us/dotnet/api/system.io.filesystemaclextensions.create?view=net-10.0).

On Windows the same `new-project` section asserts every initialized
file's actual owner and private ACL, refuses creating over the existing
manifest, and checks the original bytes. It also observes an ordinary
fresh file's default owner in a separate disposable fixture; if it is
not the current user, it asserts that admission refuses that file and
does not create an overlay or alter the source. The
`WINDOWS_OWNERSHIP` lines report only owner equality and administrator
group classification, no account name, SID, token, or source content.
A matching default owner makes the non-user case not applicable, not
a successful non-user rejection test.

The exact Windows native behavior of this change is not verified on
Linux. The same PowerShell-compatible command is used for the rerun.

Verified here: full Linux native command completed 31 PASS and two
PERF summaries in 417.5 seconds, with no ordinary compiler/project DLL
opens and zero remaining owned descendants. Both NativeAcceptance and
LocalWebProbe win-x64 builds succeeded with zero warnings/errors.
The new Windows-only ownership assertions still require a native Windows
run; a successful cross-build is not a runtime proof.

### Semantic declaration navigation and native reference data

The `semantic-navigation` section extends the integrated real-format path
with existing category/concept declarations and their typed relationship
navigation (explicit editor classification vs contain/use vs inheritance).
It queries a selected category/concept/object from the live editor, filters by
kind and stable ID, and uses actual navigation buttons and the confirmed
concept-map projection (classification vs inheritance/containment,
reverse data-reference navigation, actual pointer pan/zoom/drag and Shift hover, separate classification/Variation and relevant-object lists, local layout reopen, stale/explicit refresh and restart,
scoped reader refusal). Local existing explicit
single object-reference fields are edited with the existing native
`{"$ref":"Namespace::Object"}` transport. Admission constructs a validated
candidate index from captured declarations using the existing registry and
schema reference validation, including derived schema and registered direct
dependency compatibility. Save checks that index rather than reparsing.
The test validates the real restricted observer, read-only/inherited fields,
net revert and no traffic, target-only same-field conflict/consent and stale
draft, invalid target/shape refusal, independent reference/scalar commits,
original bytes, restart/replay and actual explicit Build/Run with linked
reference value. The full `--approved` historical oracle is unchanged;
this is additional coverage, not a renaming of its old groups.

Actual Linux full suite: 32 PASS / two PERF summaries / 443.7s,
zero remaining owned descendants and zero ordinary compiler/process DLL
opens. 15/405 local object warm-open response is 544 bytes for both,
up from 458 bytes due to the selected declaration relationship link;
confirmed save response and journal frame remain 132/226 bytes.
Warm reopen median 3.05/3.05 ms and durable ack 4.9/5.15 ms.
Both win-x64 builds succeeded with zero warnings/errors, not native
Windows runtime evidence of this new slice.

### Local Category / Concept creation

The `semantic-creation` section exercises the actual browser form for creating
a native registered Category and Concept in the same integrated project. A
function draft with the same namespace ID rebuts the category proposal;
independent category/concept proposals commit without disclosing their values
before approval. The category group is read-only. An ordinary description
edit can be rebutted/approved, leaves the peer draft intact, and is visible to
the reader. Duplicate cross-kind IDs and unauthorized visibility are refused.
Exactly three journal commits survive restart with the original source
offline; explicit Build reconstructs the native registrations and current
description without writing the original source.

Actual Linux focused: 1 PASS / 22.1s / 7 adopted children reaped, none
remaining. Full native acceptance: **33 PASS / two PERF / 460.7s**. Ordinary
warm open response 544 bytes, Save response 132 bytes, durable journal frame
226 bytes on both 15 and 405 objects; median warm reopen 3.15/3.35 ms,
durable acknowledgement 5.3/5.65 ms. Linux syscall audit passed (zero
ordinary project source opens after readiness, compiler process or project
DLL opens). These timings are Linux results, not a new Windows native test.

### Existing semantic metadata, classification, relationship and isolated lifecycle

- `semantic-creation` additionally creates and reconstructs a direct relation
  between two newly created declarations with no preexisting semantic nodes,
  and refuses deletion in the authored integrated scope.
- `semantic-metadata`: existing and newly created local description/folder
  Save; same-group/namespace and cycle refusal; root/cross-category movement;
  live forward/reverse navigation while contain/use/extends remain unchanged;
  client-local same-field conflict, stale/permission refusal; source-offline
  restart and exact native literal reconstruction.
- `semantic-relationships`: actual local native use/contain controls,
  independent edge identity and peer draft conflict, ordinary use cycles
  allowed, containment and inheritance-mediated cycles refused, stale and
  role refusal; removal and restore across restart, exact retained comment
  and independent relation in the actual Build output.
- `semantic-lifecycle`: the closed literal-only proof admits isolated imported
  and created Category/Concept declarations for whole-group retirement.
  A referenced node is refused. Peer rebuttal does not write; consent
  preserves the parked local draft. A single confirmed presence change
  retires the stable ID, disables edits and omits the declaration from
  private Build; single Undo restores identity and latest description
  after an offline restart. Unrelated field edits and original source
  remain unchanged. Integrated authored retirement remains unavailable.

Focused Linux sections passed (metadata 21.2s, relationships 25.7s,
lifecycle 21.6s). Final cumulative Linux entry point: **36 PASS / two PERF /
660.8s**, 64 adopted processes reaped, zero remaining. An earlier full
candidate with the same three feature sections passed 36 / 515.0s.
The final implementation eliminates the extra structural inventory walk
when the approved initial project contains no local semantic declaration:
the only eligible future edges then connect newly created declarations
whose structural state is indexed at confirmation. The expanded creation
scenario verifies this path.

Performance is not claimed improved: the final full run observed later
admission than the prior checkpoint (15/405 objects 1368/1806ms versus
819/1335ms), and a focused repeat observed 990/2041ms. These are noisy
unpaired runs, not an attributed regression or speedup. Final median warm
reopen 5.85/4.8ms and durable ack 10.95/8ms; 544-byte selected open response,
132-byte Save response and 226-byte journal frame remained identical for
15/405 objects. Linux syscall tests confirm no compiler process, project
DLL opens or original source opens after readiness. Native Windows runtime
execution of these new slices is not established by a win-x64 build.

### Native metadata inheritance/variation, wider numeric data and implementation references

- `semantic-inheritance`: actual direct single same-kind metadata-only parent
  reparent/detach, separate classification, native structural/inheritance
  cycle and wrong-kind/unsafe-ancestry refusal, target-only peer rebut/consent,
  stale and independent description drafts. Exact atomic variant declaration
  and parent, private source trivia and root net-revert preserved; selected
  prior parent Undo after restart writes one new versioned delta.
- `semantic-lifecycle` additionally confirms a newly added native parent
  edge prevents closed isolated retirement of its parent, and detach
  restores eligibility without disturbing prior confirmed data.
- `wide-data`: a real loaded project containing existing long/float/double
  data, exact signed64 extrema without JS Number conversion, finite numeric
  range, malformed/nontext/wrong-authority/stale refusal, independent
  values and read-only inherited scope; offline replay and real native
  literal Build/Run verifying signed64 and finite typed values.
- `typed-relationships`: real native local object–Category use/contain,
  shared imported-schema and schema-use mutation refused, structural cycle
  refusal, independent typed data and relation Undo; exact native
  function-reference implementation ID, wrong contract, function ID and
  imported-context choices refused. On native Build the linked data
  catalog reads the selected implementation ID, while the unrelated default
  function provider still returns its original result. This does not assert
  that the field activates a callable/runtime provider.

Focused Linux results: inheritance 25.6s after adding real Undo control,
wider data 24.2s, typed relationships 24.8s, extended lifecycle 29.8s.
The existing standalone `LegacyDemo direct-data-smoke` and
`validation-scope-smoke` both passed, including prior direct object
reference/override, invalid dependency/authority and unrelated semantic
validation failures. The originally observed function-reference admission
failure was fixed by distinguishing object-reference reader calls from
native already-validated function-reference data.

Final cumulative Linux .NET command: **39 PASS / two PERF / 531.0s**,
70 adopted children reaped, none remaining. 15/405-object admission
752.873/1419.311ms; warm reopen 3.05/3.35ms; six parallel editable
28.2/16.9ms; median durable ack 5.3/5.05ms. Selected warm open response
544 bytes, Save response 132 bytes and journal frame 226 bytes on both.
No ordinary compiler process, project DLL opens or original source opens
after readiness. These are unpaired Linux timing samples, not a Windows
measurement or causal performance improvement claim. Native Windows
runtime verification of these new sections is outstanding.

### Native structured data, explicit value overrides and unbound schema inheritance

- `structured-data`: existing arrays, named compound members and nested object
  references through exact JSON text (including signed64 extrema); rejects
  overflow, duplicate/unknown members, null and incompatible references.
  Same-field peer conflicts and stale refusal retain drafts; independent
  fields merge. Explicit inherited same-value materialization, release,
  initially unset field, group Undo and effective read-only projection;
  restart and actual native Build/Run verify the declared and effective
  values without touching the original source.
- `schema-inheritance`: existing unbound local primitive schema extends,
  exact kind/cardinality/type compatibility, leaf/used/descendant/cycle
  refusal; live effective fields, origin and reverse relationship update,
  independent scalar commit and peer conflict; native Build verifies the
  changed schema, restart/Undo restores the native header. Bound schema
  reparenting and automatic dependency/data/CLR contract rebind are not
  implemented.

Focused Linux passes: 30.7s (structured-data), 39.9s (schema-inheritance).
Final cumulative Linux .NET command: **41 PASS / two PERF / 618.6s**.
Linux syscall audit passed: zero compiler process, project DLL opens or
original source opens after readiness in ordinary edit. No test processes
remain. 15/405-object median warm reopen 2.75/3.3ms, six parallel editable
22.55/17.6ms, durable ack 5.65/5.95ms, peer visibility 153/139.1ms; admission
882.065/1882.725ms. Selected warm open response 544 bytes, Save response
132 bytes, scalar journal frame 226 bytes at both sizes. These are unpaired
Linux timings, not a speedup claim or a Windows runtime result.

### Visual structured controls, native defaults and wider creation

- Expanded `structured-data`: actual browser controls change specific
  compound members, add/remove array entries and preserve the exact
  signed64 token in untouched siblings. A visual net revert clears the
  local draft. Different positions in one array still overlap at the
  field revision; the two browsers prove rebuttal, consent and stale draft
  retention. Disjoint fields merge and raw invalid input remains rejected.
  Existing fixed-schema native default metadata is added and changed,
  independently of consumer values, replayed across restart and explicitly
  reconstructed with its native profile. Group Undo restores both a
  previously absent default and an existing marked default; source and
  unrelated declaration bytes remain untouched.
- Expanded `pair-reuse`: a new schema/object pair with wider scalar and
  primitive array contract, exact signed64 initial and edited values,
  incompatible array overflow refusal, independent creation and reuse of
  both schema shapes, wider shared field addition, restart and real
  native Build catalog verification. Creation of compound/nominal/reference
  initial values is not asserted.

Focused Linux passes: structured-data 40.7s (visual and defaults),
pair-reuse 20.2s (wide/array creation, reuse and field evolution).
Final cumulative Linux .NET command: **41 PASS / two PERF / 625.6s**.
Linux native syscall audit passed: no ordinary compiler process, project
DLL access or original source opens after readiness. Median 15/405-object
warm reopen 3.5/3.45ms, six parallel editable 19.7/18.75ms, durable ack
5.9/6.0ms, peer-visible 145.75/134.95ms; admission 947.702/1589.547ms.
Warm selected response 544 bytes, Save response 132 bytes and journal
frame 226 bytes at both sizes. Unpaired timing, not a speedup claim.
Native Windows execution remains a separate acceptance gate.

### Stable named compound deltas, fixed schema creation and active ancestry

- `compound-paths`: two simultaneous browser drafts in separate named
  members actually create two one-change journal frames (no parent/root
  rewrite). The merged view preserves the untouched signed64 token. Named
  array values remain atomic and different indices overlap. A parent
  reassertion groups the changed descendants even if its stored baseline
  bytes are unchanged. Child/parent overlap in both directions, rebuttal
  and consent, stale parent basis rejection, removed descendants retain
  parked input, restart and one-record grouped Undo restore latest
  confirmed values, actual native removed/restored Build.
- `fixed-typed-creation`: selected admitted fixed schema form prefills
  native default snapshots (including nested compound and signed64 array);
  a peer default change affects the next form but preserves the existing
  explicit input. New objects with compound/reference/array data accept
  subsequent edits, reject incompatible reference and unknown member,
  retain original bytes, restart and actual native Build. Removal-enabled
  scope, reference-valued defaults, newly created reference target IDs,
  and fixed-schema shape mutation are not claimed.
- `active-schema-inheritance`: actual existing root schema with two
  direct local consumers and a derived object can reparent to an unbound
  compatible primitive schema only if every effective field and declaring
  origin is identical; expansion and active-parent selection refused;
  concurrent independent data Save, inherited consumer still precise,
  source-offline replay and actual native Build/Undo.

Focused Linux passes 30.6s, 32.9s and 39.9s respectively. An earlier full
run reached 37 PASS before the compound fixture attempted its next input
while its author browser still displayed the previous value. The durable
frames confirmed the correct grouped root and both child values. The
fixture now waits for the actual author and peer confirmed state (not
merely the reader); the targeted and final full reruns passed.

Final cumulative Linux .NET command: **44 PASS / two PERF / 750.3s**.
No ordinary compiler process, project DLL access or original source opens
after readiness in the Linux syscall audit. Median 15/405-object warm
reopen 3.4/3.3ms, six parallel editable 34.35/16.3ms, durable ack 7.45/6.0ms,
peer-visible 135.65/156.65ms; admission 1046.105/1491.654ms.
Warm selected response 544 bytes, Save response 132 bytes and journal
frame 226 bytes at both sizes. Initial/connect and p95 variation are not
a demonstrated performance gain or regression; these timings are unpaired.
Native Windows execution remains unverified for these changes.

### Native nominal schema authoring, dynamic references and optional ancestry

- `nominal-authoring`: actual browser creates a new local schema/object
  pair using mapped existing Kind and admitted immutable compound type.
  A subsequent pair uses that previously confirmed nominal schema for a
  compound and reference field, with a multiple Kind field and exact
  signed64 nested data. Wrong member, missing and incompatible target
  refused; reuses the created schema and edits reference to another
  newly confirmed object. A captured fixed-schema reuse becomes a dynamic
  reference target in an existing structured array field. Nominal
  schema mutation and deletion remain refused. Replay and actual native
  Build verify registrations, native field grammar and linked values.
  The existing separate nominal scenario still verifies CLR contracts;
  new nominal function-signature authoring is not claimed here.
- Expanded `active-schema-inheritance`: the exact-shape route remains;
  independently confirms optional single primitive inherited field for
  exclusively bound direct/inherited local consumers, read-only unset
  projections and preserved independent drafts; incompatible original
  field and mixed-contract expansion refusal. Restart, grouped parent
  Undo and explicit detach reconstruct native values and original bytes.
- Existing `compound-paths` remains green: true disjoint named member
  deltas, parent/child guards and atomic named arrays.

Focused Linux passes: nominal-authoring 37.8s (including existing
structured reference to confirmed new object), active-schema-inheritance
42.9s. Final cumulative Linux .NET command:
**45 PASS / two PERF / 706.6s**. Linux syscall audit passed: no ordinary
compiler process, project DLL access or original source opens after
readiness. Median 15/405-object warm reopen 3.45/3.55ms, six parallel
editable 17.95/27.5ms, durable ack 6.25/5.4ms, peer-visible 139.6/130.6ms;
admission 855.056/1642.875ms. Selected open response 573 bytes (previous
544, due to optional schema version metadata), Save response 132 bytes and
scalar journal frame 226 bytes at both sizes. Connect includes the new
authorized nominal type metadata. Unpaired Linux timing, not a performance
improvement claim. Native Windows execution remains unverified for this
slice.

### Created compound member paths, optional inherited values, native Kind

- Expanded `nominal-authoring`: create a native Kind using stable member
  IDs, cross-kind draft collision rebuttal, exact generated CLR source and
  numeric reservation preservation on display-only reorder/rename, reject
  changing IDs. Use the confirmed Kind in native schemas; simultaneous
  disjoint named member edits on a newly created compound object store one
  frame each, root structural conflict retains the peer's child draft,
  grouped Undo after restart restores the exact latest signed64 and named
  member data. Actual private native Build verifies Kind and typed object
  declarations. Source bytes unchanged. Reference-bearing retirement
  remains refused, not a verified reference-aware deletion implementation.
- Expanded `active-schema-inheritance`: two direct local leaf consumers
  independently populate inherited primitive optional values, actual Build
  checks them and the ancestor's unset value; populated values block parent
  changes; restart, release both, dirty child-only peer rebut/consent,
  old epoch draft preservation, stale write refusal, parent Undo and
  detach. Original bytes remain identical.
- Existing fixed typed creation, compound paths, closed-proof removal,
  history and all preceding behavior still pass.

Focused Linux browser runs: nominal-authoring 26.7s,
active-schema-inheritance 29.3s. Final cumulative Linux NativeAcceptance:
**45 PASS / two PERF / 715.1s**, 83 owned descendants reaped, zero
remaining. Linux syscall audit found no ordinary source opens after
readiness, compiler process or project DLL access. Median 15/405 objects:
admission 838.031/1527.256ms; warm reopen 3.2/3.1ms; six parallel editable
17.55/14.45ms; durable ACK 5.35/4.8ms (p95 142.1/126.5ms);
peer visible 137.3/131.65ms. Warm selected object response 595 bytes,
Save response 132 bytes, scalar journal frame 226 bytes for both sizes.
These are unpaired Linux measurements, not a performance claim.

### Closed data-only reference lifetime / additive Kind

- New `reference-lifetime` section selects the actual
  `--integrated-data-only` host path. Nonliteral authored-body admission
  refuses; an existing reference-target schema admits primitive leaf
  retirement only, not structural field evolution. Reader cannot propose.
  Confirmed direct reference, compound path member and duplicated array
  references each independently block deletion until removed/retargeted.
  Two actual browser contexts rebut/consent to grouped object removal;
  retained direct and compound drafts cannot reintroduce a retired target.
  The unrelated object value commits, original bytes remain identical,
  explicit Build omits the object, restart retains the tombstone and
  filters the reopened reference selector, grouped Undo restores original
  values and permits a new incoming reference. Final actual native Build
  verifies the restored declaration.
- Expanded `nominal-authoring`: add a third stable Kind member after
  two confirmed native schemas already use it. Existing IDs retain their
  original numbers (1, 2) and CLR type; the new ID receives 3 and changes
  the shape hash. Save and replay a typed object value using the new ID.
  Actual native Build verifies the new metadata and typed values; member
  replacement/removal stays refused.

Focused Linux browser runs: reference-lifetime 34.6s, nominal-authoring
37.2s. Full cumulative NativeAcceptance: **46 PASS / two PERF / 761.6s**;
85 owned descendants reaped, zero remaining. Linux per-server readiness
trace and syscall audit verify no ordinary original source opens,
compiler execution or project DLL access. Median 15/405-object (existing
integrated authored scope) warm reopen 3.2/3.25ms; six parallel editable
26.65/16.55ms; durable ACK 6/5.45ms (p95 127.4/129.5ms); peer visible
143/149.25ms; scalar journal frame 226 bytes both. Unpaired measurements;
no performance improvement claim or native Windows runtime claim.

### Session delivery and client-local workspace / broad-phase overlap

New `local-workspace` section verifies the actual browser entry point:
an authorized writer that never read the selected object votes automatically
and receives confirmed deltas; limited observer receives neither hidden
proposal nor value and cannot read it. Three cached close/reopen cycles
produce no read/open/close request. A hidden dirty object stays in the
client index, a disjoint field passes, same-target proposal requires
explicit rebuttal/consent using the closed-draft UI, and no value is
submitted before consent. Group removal meets a hidden descendant draft.
A held same-subject read response still converges through snapshot-bound
event cursors. Actual replay rejection releases the old session; a
same-tab reconnect refreshes a parked dirty document without overwriting
the old draft/base. Stale Save is refused; source-offline restart
restores the confirmed values. Existing integrated, lifecycle, schema
and graph scenarios now run on the connected-session protocol. An
author's exact confirmed structural event cursor prevents subsequent
graph commands from racing ahead of new relation metadata. Reference
selector retirement/restore updates compatible cached selectors.

Focused Linux local-workspace 28.1s, integrated 7 PASS / 55.5s. Full
NativeAcceptance **47 PASS / two PERF / 769.1s**, 87 owned descendants
reaped, zero remaining. Per-server Linux trace and ordinary syscall
audit passed (no original source opens after readiness, compiler or
project DLL access). 15/405-object median cached reopen 0.4/0.3ms with
zero read/close bytes, previous separately measured 3.2/3.25ms and
595B selected read. First selected read 611B each (adds snapshot cursor),
13.75/12.25ms first editable; six parallel 18.4/20.65ms. Durable ACK
5.55/5.95ms, p95 145/165.4ms; peer visible 182.8/178.05ms, previously
143/149.25ms (unpaired polling timing; no claimed improvement). Journal
frame remains 226B, Save response 132B at both sizes. Native Windows
execution of this protocol is unverified. Older Python panel-subscription
tests are superseded, not rerun.

### Native Information and Module authoring (contract-authoring)

Actual independent browser sessions exercise standalone Information creation,
additive edits before use, reuse as an object schema, dependency-aware
contract locking, cross-target draft rebuttal and role-scoped notifications.
Two same-shaped declarations produce separate native nominal identities.
C# signatures use confirmed value/reference/interface types; explicit Build/Run
proves the generated CLR identities. Two exact native Module requirements
have independently edited default implementations, validated by the original
Planner on attachment to a new standalone-schema object. The existing
LegacyDemo CompileModule/RunModule explicitly dispatches these defaults with
results 17 (typed Information argument) and 9 (primitive argument). Source
bytes are preserved; restart reconstructs the confirmed journal. Module
requirements, general provider overrides and attachment migration remain
unsupported, as do used Information contract changes. No execution is
activated by ordinary Save.

Full Linux NativeAcceptance: **48 PASS / 802.3s**, 86 owned descendants
reaped, zero remaining. Independent ordinary syscall audits passed (0
original source opens, compiler invocations and project DLL opens). Two
reverse-order runs at 15/405 objects: median cached reopen 0.25/0.3ms,
zero read/close bytes, first selected read 611B, first editable 11.8/12.3ms,
six parallel 17.1/20.95ms, durable ACK 5.9/7.1ms, peer visible
184.25/184ms. Save response 132B and journal frame 226B at both sizes.
These are observations, not a claimed speedup. Native Windows runtime of
this slice is unverified.

Win-x64 cross-builds of NativeAcceptance, LocalWebProbe and LegacyDemo
passed with zero warnings/errors; no native Windows runtime claim.

### Scoped active Information / Module evolution

The contract-authoring browser scenario extends the previous standalone
contract proof: two current local direct consumers receive one atomic
primitive field addition, while independent Count and new-field writes
survive; a newly confirmed reference dependency and typed function
signature each refuse further shape changes. Two identical field-shape
Information declarations retain distinct generated CLR value/reference
identities. An attached Module appends a requirement; a fresh child
extends a typed-signature-locked parent; self-parent and invalid provider
attempts are refused. Independent owner override/reset, parent default
updates projected to the child, typed interface shape retention, restart
and actual explicit native module dispatch (owner override 15, independent
slot 9, inherited default 17) pass. The exact existing preflight boundary
and original source bytes are preserved.

Linux coverage: all 48 acceptance PASS groups verified across runs, not
one uninterrupted suite. First cumulative run reached 42 PASS and stopped
because the contract scenario used an outdated peer schema projection.
After explicit peer-version waits the focused contract scenario passed
(71.5s). A second cumulative attempt stopped in legacy-authored before
its peer had observed the latest child value; the test now waits for that
confirmation before typing the old value, and its focused scenario passed
(52.6s). Remaining schema-inheritance, active-schema-inheritance,
history-workspace and performance sections all passed separately. These
two test synchronization fixes leave the implementation unchanged.
Successful focused runs report zero owned processes remaining. Win-x64
NativeAcceptance, LocalWebProbe and LegacyDemo builds passed with zero
warnings/errors; native Windows runtime was not executed.

Focused Linux reverse-order performance at 15/405 objects: cached reopen
0.4/0.45ms, zero panel traffic, durable ACK median 7.5/14.65ms with broad
p95 442.1/731.6ms under this run's load. Scalar journal size 226B and
response size 132B at both sizes; syscall audit 0 original source opens,
compiler executions and project DLL opens after readiness. No timing
improvement or unchanged latency is claimed from this unpaired sample.

### Module composition / member lifecycle and unbound function evolution

The extended contract-authoring scenario confirms two native include
edges, rejects duplicate and unrelated same-shape contracts, checks
descendant effective provider updates, attaches a captured eligible local
leaf owner and reconnects it to a compatible descendant while preserving
its override. The old direct attachment is explicitly refused by native
CompileModule; the new four-slot closure actually returns 15 for the
retained override and 45 for its new slot. Never-used own Module membership
remove/Undo preserves the exact old default, parked peer input and
absence/presence in separately reconstructed native declarations; replay
restores the archived slot. Existing used contracts refuse removal.
The separately focused function-evolution scenario makes an unbound
primitive C# function with no entry import, changes the actual signature
from one to two inputs, retains authored body text, checks cross-window
rebuttal and stale call signature refusal, then links an actual native
Blueprint call. First-call and archived-call Undo lock ABI edits; the
explicit reconstructed Build executes the two-argument body (12).

One uninterrupted Linux NativeAcceptance completed **49 PASS / 882.7s**
with 90 owned descendants reaped and zero remaining. Win-x64 builds of
NativeAcceptance, LocalWebProbe and LegacyDemo succeeded with zero
warnings/errors; no native Windows runtime execution of this slice.
At 15/405 objects (reversed runs), cached reopen 0.3/0.3ms with zero
panel traffic, first selected read 742B, first editable 12.65/14.85ms,
six parallel 20.95/28.95ms, durable ACK 5.75/7.75ms (p95
653.2/649.7ms), peer visible 175.05/184.2ms. Scalar journal frame 226B
and response 132B unchanged. Initial catalog includes new eligible
attachment affordances (11054/92956B). Linux ordinary syscall audit
reports zero original source opens, compiler executions and project DLL
opens after readiness. These are observations, not a timing improvement.

### Connected named contract permutation and native conditional flow

`connected-contract-migration` exercises a native admitted closed-source
project with a linked function, active and archived call cells in distinct
graphs, and real Build/Run returning 58 before and after changing parameter
order. The peer's argument draft can rebut or consent without transmitting
its content; the commit is exactly one four-change frame. The current
named bindings and later independent argument Save (including the
separately edited bonus) survive grouped Undo. Wrong name, stale input
and opaque confirmed source disable unsafe migration. Native source files
remain unchanged, including across restart.
`native-branch` exercises true/false exclusive native lowering, editable
condition and independent branch body, descendant conflict, grouped
removal and restart Undo with actual Build/Run; the untaken branch does
not execute. The supported branch is a bounded nested conditional with
bool condition and void code children, not arbitrary control-flow wiring.

Uninterrupted Linux NativeAcceptance completed **51 PASS / 1027.2s**,
96 owned descendants reaped, zero remaining. Linux ordinary syscall audit
passed: zero original source opens, compiler executions and project DLL
opens after readiness. Win-x64 NativeAcceptance, LocalWebProbe and
LegacyDemo cross-builds all passed with zero warnings/errors; native
Windows execution of this revision remains unverified.
15/405 local objects: median warm reopen 0.4/0.35ms (zero panel traffic),
first editable 10.55/9.9ms, six parallel 92.05/23.7ms, durable ACK
6.65/6.3ms (p95 789.9/631.3ms), peer visible 177.7/180.9ms.
Scalar frame 226B, response 132B, first selected read 742B at both
sizes; initial catalog response 11054/92956B. This is a regression
observation, not a paired speedup or latency guarantee.

### Native primitive ref/out and named Blueprint exports

`native-io` creates both a native C# function and a native Blueprint
with explicit primitive parameter modes through actual Chromium.
Two ref inputs bind the same caller slot; initial value 4 becomes 21
after the Blueprint initial cell and aliased native call. Its named
out amount (42) is selected as a subsequent ref storage slot and becomes
52; two independent out exports and single return produce the real CLR
output `io=21,52,52,True`. Constant ref input, wrong-type named output,
and removing a live producer are refused; a peer's local draft rebuts
the same arg target. Rebinding the return and removing the subsequent
cell gives `io=21,42,42,True`; restart and grouped Undo restore 52 with
the same native output binding. Invalid out assignment saves as text,
explicit Build reports CS0177, retained successful executable still
runs, and correction rebuilds. Original source bytes are unchanged.
No general caller alias/role migration or arbitrary imported graph
output editing is claimed.

The first full run detected a stale unrelated call insertion when the
initial primitive-output catalogue became too broad. Initial insertion
now preserves the earlier dependency boundary for ordinary primitive
returns; a confirmed call can still bind such a return through its
argument editor. Focused typed-calls and native-io passed after this
correction (39.6s/64.5s); then one uninterrupted Linux NativeAcceptance
completed **52 PASS / 1055.6s**, 102 owned descendants reaped and zero
remaining. Ordinary syscall audit reports zero original source opens,
compiler executions and project DLL opens after readiness.
15/405 medians: warm reopen 0.3/0.4ms, six parallel 19.45/21.05ms,
durable ACK 4.9/6.1ms (p95 574.2/564.5ms), peer visible
186.45/194.25ms. Scalar journal frame 226B, response 132B, selected
read 742B, zero cached panel traffic. These are measured regression
observations, not a paired performance improvement.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
all passed with zero warnings/errors; this revision has not run on
native Windows.

### Imported native roots, local/alias storage and control-flow bodies

`imported-storage` admits a real-format project with a direct existing
root that has no removable compound and a separate retained compound
graph. A malformed captured alias source is refused before store
creation. The immutable graph-view identity remains read-only.
Existing initializer, alias, set and named export targets are independently
editable. The real CLR results (twice per invocation process) are
`plain=8,3,8` initially, `9,10,9` after initializing the counter and
calling a ref function through the input alias, `5,9,9` after retargeting
that alias to the earlier cell result, `5,7,7` after removing the later
call, and `9,12,9` after grouped Undo and restoring the input alias.
Constant/alias chains and an actual but too-late self-dependent result
are refused; a separate local initializer Save preserves the peer's
alias draft, then same-target rebuttal preserves both inputs. Source
bytes stay identical and replay works with the original source offline.

`imported-control-flow` covers two existing native-profile root graphs
with protected topology: a switch's selected case executes once, then
the continuation once, with the other case absent; the explicit async
entry runs actual Task/await and emits before/after exactly in order.
Independent Chromium readers and writers see the exact saved source
and a peer can rebut; restart/Build consumes the accepted body while
native enum IDs/async metadata and original source bytes are retained.
This is source-only parity, not topology authoring or new flow syntax.

Uninterrupted Linux NativeAcceptance completed **54 PASS / 1150.3s**,
111 owned descendants reaped, zero remaining. Ordinary syscall audit:
zero original source opens, compiler executions and project DLL opens
after readiness. 15/405 object medians: warm reopen 0.4/0.4ms, six
parallel 23.15/19.1ms, durable ACK 4.75/5.75ms (p95 643/616.1ms),
peer visible 180.8/188.15ms. Scalar journal frame 226B, response 132B,
selected read 742B, zero cached panel traffic. These are regression
observations, not a paired improvement or latency guarantee.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
passed with zero warnings/errors. No native Windows execution of this
revision.

### Local lifetime and native enum/async route editing

`local-lifecycle` creates initialized and alias storage independently
through actual Chromium; same stable local ID prompts a client-local
rebuttal, while disjoint IDs are committed independently. The original
used local and new used local/alias cannot be removed. Separate input
and alias source edits establish native repeated invocation output
`8,12,3`. A peer's draft protects the corresponding removal; after
explicitly rebinding users, a single durable deletion receipt hides
the declaration and a new binding cannot edit the removed storage.
With source offline, restart verifies value and alias-source retention,
the native result changes to `8,3,8`, and grouped Undo restores
`8,12,3`. Source files remain byte-identical.

`flow-routes` selects an alternate native destination of an existing
stable enum case or async completion port. An invalid destination,
stale revision and same-target peer draft cannot commit. Neither
unrelated code draft nor original node/source records are changed.
An explicit empty enum case skips the case body while executing its
continuation; changing the real Task completion route executes only
the selected completion after await and before its main continuation.
Exact previous-destination Undo after source-offline replay restores
each original execution sequence. No new port/enum/async contract or
arbitrary routing grammar is asserted.

Uninterrupted Linux NativeAcceptance completed **56 PASS / 1244.5s**,
121 owned descendants reaped, zero remaining. Ordinary syscall audit:
zero original source opens, compiler executions, project DLL opens
after readiness. 15/405 object medians: warm reopen 0.35/0.35ms, six
parallel 32.15/23.2ms, durable ACK 9.8/4.8ms (p95 819.2/734.9ms),
peer visible 188.2/181.7ms. Scalar journal frame 226B, response 132B,
selected read 742B and zero cached-panel traffic. These are regression
observations, not a paired speed improvement or latency guarantee.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
passed with zero warnings/errors; no native Windows execution of
this revision.

### Native Set cells and optional connection lifecycle

`set-cells` creates a native Set of an explicit local and another Set
of an existing alias with independent exact value bindings. No C# node
record is created; the receipt has one structural change. Incompatible
literal type and missing target are refused. Real repeated CLR result
`20,20,20` demonstrates assignment to both storage locations; a peer's
value draft rebuts deletion and grouped removal changes the execution
to `8,20,8`. Even after both referencing Set cells are archived,
deleting the required local is refused by retained graph proof.
Restoration after source-offline replay returns `20,20,20`; original
files remain byte-identical.

Extended `flow-routes` disconnects an existing native enum case and
async completion edge, confirms absence rather than a synthetic
destination, then creates a previously unconnected native default or
reconnects the completion using an existing typed route. It verifies
selected default and awaited completion order in real Run, restores
prior absence via Undo, then restores the original captured edge
triples in original relative order. Earlier stale/rebuttal and prior
destination Undo tests remain. This edits connections to native
declared ports, not enum member or async contract definitions. The
fixed local type/storage kind rule remains as documented in the
original native specification.

Initial focused attempts exposed an unfinished Set draft resetting
to the code mode, stale build output from concurrent build invocations,
and an overly strict JSON property order assertion. After correcting
the UI, force rebuilding and comparing exact ordered edge triples,
focused set-cells and flow-routes succeeded (58.4s/130.3s). The final
checkpoint then completed one uninterrupted Linux NativeAcceptance
**57 PASS / 1374.8s**, 132 owned descendants reaped, zero remaining.
Ordinary syscall audit: zero original source opens, compiler
executions and project DLL opens after readiness.
15/405 object medians: warm reopen 0.3/0.3ms, six parallel 21.2/25.25ms,
durable ACK 7.95/5.7ms (p95 994.9/838.2ms), peer visible 171.6/177.25ms.
Scalar frame 226B, response 132B, selected read 742B, zero cached
panel traffic. These are regression observations, not a paired
improvement or latency guarantee.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
passed, zero warnings/errors. Native Windows runtime is unverified.

### Execution enum definition lifecycle

`execution-enum-lifecycle` drives the actual Chromium editor with two
writers and a reader against the approved captured native switch fixture.
It exercises stable member creation, grouped definition/body reapply,
case-port projection and connection, rejection of connected removal,
stale hashes and archived ID mutation, exact grouped Undo after restart,
a body-preserving grouped touch, and a subsequent body edit invalidating
the earlier Undo. The explicit native Build invokes the changed enum and
branches, preserves the previous private successful output on an
invalid later C# body, and requires exact authored approval. Parent/member
draft conflict decisions are entirely local; confirmed source/graph
bytes are reconstructed only in the private build tree.

The focused scenario exposed a grouped body event that lacked its
proposal identity: the receiving UI incorrectly cleared a consenting
peer's draft. The publication now carries the exact proposal ID; the
same browser test verifies the peer retains its independent draft.
Final focused verification passed in 90.4s, including an isolated Linux
syscall audit (zero original-source opens, compiler execution or project
DLL opens after readiness), identical-body reapplication and native
CS0117 for a removed member named by the saved body.

Uninterrupted Linux NativeAcceptance: **58 PASS / 1410.7s**, 140 owned
descendants reaped, zero remaining. Whole-suite ordinary source/compiler/
DLL syscall audit passed. 15/405 object median durable save ACK
6.75/6.2ms (p95 707.8/811.9ms), warm reopen 0.4/0.3ms, peer visible
179.1/186.1ms. Scalar frame 226B, response 132B, selected read 742B, zero
cached panel traffic. These are regression observations, not a paired
improvement or latency guarantee.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
passed, zero warnings/errors. Native Windows runtime is unverified.

### Functional workspace parity

`functional-workspace` uses the visible semantic Finder to navigate
classification (distinct from inheritance), namespace and searchable
schema contracts, opens the actual property and Blueprint panels,
verifies restricted-role visibility and a peer's live classification move
without opening that declaration, moves/collapses/widens/activates/closes
and reopens a dirty panel without a POST or input DOM recreation, saves
another object's real field without a Review dialog, and restores
panel order/collapse/width/active state after a source-offline restart.
The explicitly built and executed native project contains the confirmed
value; original bytes are preserved. No arbitrary browser execution
or parallel editor model is introduced.

Focused functional workspace passed in 20.7s; the existing semantic
navigation scenario passed in 49.7s before the final full run. Full
uninterrupted Linux NativeAcceptance **59 PASS / 1402.9s**, 140 owned
descendants reaped, zero remaining. Ordinary source/compiler/project
DLL syscall audit passed. Median durable ACK for 15/405 objects:
6.45/5.45ms; p95 690.5/792.4ms. Warm reopen 0.6/0.6ms with zero
network bytes; six parallel first-editable 18.9/19.15ms. Scalar
journal frame 226B and response 132B unchanged. The new
authorized semantic catalog metadata increased the 405-object connect
payload from 92,956B to 118,024B and selected read from 742B to 803B;
connect medians 142.7ms previously and 183.45ms in this run. These
are observations from separate acceptance runs, not paired benchmarks.
No eager object-value download or new source observation occurs, and
the browser bounds visible Finder rows to 48.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
passed, zero warnings/errors. Native Windows execution is unverified.

### Floating workspace and native vertical document

`floating-blueprint` exercises real CDP mouse pointer drag/resize,
adjacent and viewport edge snapping, focus stacking, popup hit-testing
and Escape/collapse, layout-mode switching, local close/reopen, and
retained input identity. It edits the actual C# field from a vertical
cell, switches native/document view, confirms source, receives a
peer insertion at the native edge while retaining a focused unrelated
body and caret, edits the inserted cell, deletes and restores it
through the same presence command, and reopens after source-offline
restart with floating geometry and scroll restored. Explicit native
Build/Run observes the saved authored code. The existing native branch
scenario additionally verifies nested child controls and explicit
true/false port identities. Synthetic browser screenshot evidence
is recorded in the test evidence directory only, not committed.

Final focused floating test passed in 21.1s and native branch in
38.3s; an earlier snap assertion erroneously expected the viewport
margin when the adjacent panel was closer. Both exact 8px adjacency
and viewport margin now have actual pointer assertions. The final
revision completed uninterrupted Linux NativeAcceptance
**60 PASS / 1438.7s**, 143 owned descendants reaped, zero remaining.
Ordinary source/compiler/project DLL syscall audit passed.
15/405-object median durable ACK 7.1/5.15ms (p95 729.1/681.1ms),
first editable 30.4/22.9ms, six parallel first editable 48.75/53.1ms,
warm reopen 3.9/3.15ms, peer visible 178.7/177.5ms. Scalar journal
frame 226B, response 132B, selected read 803B and zero cached reopen
network bytes. Compared with the immediately preceding separate
acceptance run, the new default floating presentation incurs
additional browser layout cost (405 six-open median 19.15 -> 53.1ms,
warm reopen 0.6 -> 3.15ms); this is not a paired benchmark or a claim
of unchanged render latency. The confirmed Save/storage contract and
network payload remain unchanged.
Win-x64 NativeAcceptance, LocalWebProbe and LegacyDemo cross-builds
passed, zero warnings/errors. Native Windows runtime is unverified.
The exact v821 archive transfer was prepared successfully via Library,
but the supported transfer returned proxy tunnel HTTP 403; no local
archive or verified SHA was obtained. The implementation uses the
documented v821 behavior and existing native graph, not an asserted
pixel match to the archive.

### Actual project home/runtime jobs

`project-home` uses the real loopback home entry, a host-selected
existing native project and a new fixed native template under paths
with spaces and Korean text. It tests home/project authentication,
unknown paths rejected, actual source creation, independent browser
editor switching and dirty close refusal, recent ID restoration,
confirmed-only source approval, an intervening newer Save while
approval is pending, exact captured revision execution, wrong/stale/
cancelled approval, private-snapshot corruption refusal, invalid
authored source diagnostic, explicit Build-only, owned job Stop and
actual Run output in Logs. Both original trees remain byte-identical
and are moved offline for store restart. Linux adds warm ordinary
Save syscall audit and known live journal tamper/block evidence.

Focused home scenario passed in 64.6s with actual host process
stdin approval and independent Chromium documents. The final
uninterrupted run on the committed code (including the exact
unicode-path audit and actual Logs screenshot) completed
**61 PASS / 1519.7s**, 145 owned Linux descendants reaped, zero
remaining. Linux home ordinary Save trace and suite-wide ordinary
original-source/compiler/project DLL audit passed; live same-length
journal corruption and private snapshot corruption remained blocked
without overwriting evidence. 15/405-object median durable ACK
6/5.7ms (p95 721.4/716.4ms), warm reopen 3.6/3.3ms, six parallel
first editable 44.9/59.7ms, peer visible 173.8/175.35ms. The scalar
frame remains 226B, response 132B, selected read 803B, zero cached
reopen network bytes. Measurements are separate regression samples,
not a paired performance claim. Win-x64 NativeAcceptance,
LocalWebProbe and LegacyDemo cross-builds passed, zero warnings/errors.
Native Windows runtime is unverified.

- `finder-context`: actual Project Home Chromium Finder creation and
  declaration navigation, native function contract/provider document,
  registered typed context action and exact host approval/result. Uses
  native C# typed compiler in a private confirmed snapshot, checks exact
  64-bit input, unchanged local draft and original files, and no invocation
  commit. Fixture is disposable and intentionally not a general executor.

- Extended `finder-context`: local multi-selection across Finder searches,
  typed nominal selected-object binding and manual compound fields with
  exact wide numbers, same-type ambiguity and wrong nominal type refusal,
  live-reference invocation refusal, confirmed-only generated C# preview
  with retained local draft and explicit final Build/Run. No conversion of
  declaration IDs into actual live runtime references is claimed.

- `project-views`: approved native View declarations/admission, direct
  dependency template inheritance, multiple bound card/table windows,
  distinct project and role boundaries, Universal and opening fallback,
  exact shared input DOM, peer rebut/confirmed Save and restart, explicit
  existing pack-level Build/Run. Unknown renderer is not executed; native
  View authoring and general renderer ABI remain deferred.

- Extended `project-views`: grouped native local View metadata editing
  with target-only peer rebuttal, name/menu/startup validation and
  reconstructed native statements; independent same-object View windows
  share one canonical draft/read, hidden Universal owner can rebut and
  Save through a mirror, settings change updates/falls back live, restart
  preserves independent presentation identities. Dependency template
  bytes and original project remain unchanged, explicit Build/Run only.


- `view-lifecycle`: actual two-browser creation and cross-kind shared
  namespace rebuttal, native rebind with previous object draft intact,
  independent compound member and atomic array controls over one local
  canonical draft, imported View rebind, grouped retirement rebuttal
  and Undo of a created View under closed-source proof. Explicit Build
  omits/then restores the native registration and exact confirmed
  settings/object relationship after restart, preserving original
  inputs and unrelated wide data. Ordinary edit trace excludes source
  reread/compiler launches. Imported retirement and arbitrary executable
  renderer lifetime are outside this verified slice.


- Extended `view-lifecycle`: active imported View with no incoming
  edges can retire and restore its latest confirmed settings/edge,
  reachable imported declaration cannot retire; new confirmed object
  becomes an eligible target in an existing open form and view,
  data is persisted, replay order publishes object before View
  relationships, explicit Build excludes both retired declarations
  and restores them after restart. Original bytes unchanged.
- Extended `project-home`: authorized read-only captured project/pack
  settings, two-project isolation, local per-project target preference
  restored after source-offline restart, no settings journal changes,
  unauthorized and unknown project refusal. Independent approved
  background Build while another project's runtime remains executing,
  exact per-project tab statuses and isolated Stop. Existing execution
  approval/failure/tamper and local draft coverage remains.


- `pack-configuration`: actual host-only console command and browser
  approved project settings, dormant local candidate disable, exact
  registered dependency install, explicit candidate entry selection,
  target subset and stale/invalid/refused browser authority, retained
  local object draft, independently confirmed ordinary Save, actual
  native manifest and base/candidate runtime output with separate
  approval, source-offline restart and restoration. No configuration
  compile or source read, original tree unchanged.
- `stage-lifecycle`: actual unchanged Stage/RuntimeBase/RealTimeUpdate/
  ProjectExecution/FileStream pack sources and original StageLab
  consumer-scope provider declarations, native Stage metadata read in
  actual browser, confirmed object data feeds explicit approved
  Build/Run. Two independent models, stale epoch rejection, Stop,
  preserved return, Close and other model isolation. No automatic
  runtime selection, execution, or file access during ordinary data
  Save. External Android/browser variants captured without admitting
  those targets. Native Windows execution is not implied by cross-build.

- `local-pack-import`: no prior project registry locator; explicit
  source-root catalog, same-revision inspect/approve, changed-source
  refusal, compatible exact-byte v1/v2 replacement, stale/version/
  contract and Linux linked-source refusal, exact rollback, atomic receipt, native old awaiting-approval
  snapshot v1 versus new v2 execution, read-only metadata and
  source-free history, independent draft Save, source-offline restart.
  No compile or original project/DLL access during capture/approval.

- `stage-interactive`: actual host-enabled browser Stage Run and
  separate exact snapshot approval, fixed native entry/provider
  proof, original Stage/RuntimeBase typed lifecycle on the owner's
  thread, two independent slots, exact signed64, stale sequence and epoch refusal,
  Stop/reentry, Close/Finish, project-token and pre-approval control
  refusal, concurrent ordinary Save without changing running
  revision, fresh runtime session and owned Stop, changed adapter
  refusal. No runtime-control journal writes. Existing source
  packs copied with the acceptance owner helper on Windows; Linux
  actual execution is separate from win-x64 cross-build.

- `local-pack-graph`: host-selected three-pack native dependency
  chain, explicit root entry and exact dependency versions; missing,
  cyclic, mismatched and changed-version reuse refusal; compatible
  graph replacement is atomic, exact old prepared and new native
  Build/Run distinguish results, transitive metadata is read-only,
  only root is a direct dependency; source-offline replay and source
  bytes unchanged. This is native function-only dependency graph
  coverage, not arbitrary pack installation.
- Extended `stage-interactive`: actual browser controls for native
  keep-prior/stop-prior transitions with stale target epoch refusal,
  bounded fixed-step catch-up and independent clocks, native
  non-owning scalar observer initialized at current revision,
  polls only changes, retained through Stop/return, released without
  altering Stage model. No new graphical surface or arbitrary
  callback registration is asserted.

- `local-participants`: creator-enrolled exact baseline, host startup
  token alone cannot open and wrong/omitted/changed creator enrollment
  cannot claim an existing store. Actual independent browser invite
  redemption, one-time token refusal, full editor/viewer and restricted
  scalar observer catalog/delta, hidden dirty-field rebut/consent,
  role downgrade and same-identity reconnect/upgrade, revoke of
  pending proposal without journal change, old credential refusal,
  parked local draft, re-admission after host restart and exact owner
  explicit native Run. Linux ordinary-edit syscall trace, original
  source bytes unchanged, native Windows execution remains separate.


- Extended `local-participants`: immutable creator-bound durable
  permission records and digest-only credentials, stable viewer
  identity after actual server restart, persisted revocation,
  private owner list, partial authority-tail refusal with unchanged
  evidence, actual explicit owner Build/Run, ordinary edit audit.
- `local-chat-transport`: actual independent Chromium clients at
  the isolated second TLS listener with exact synthetic certificate
  trust, host administrative/owner credential refusal, live only
  guest chat and attachment bytes, old archive/attachment denial,
  reconnect within lease with parked project draft and fenced prior
  session, durable identity and host-only archive after restart,
  project confirmed journal unchanged by chat and original bytes
  unchanged. The participant port refuses the project and the console
  refuses invitations until creator unlock on each start. A redeemed
  invitation and an unused pre-restart invitation both fail. A scoped
  TLS viewer sees the selected object's deltas without chat or write
  rights. Holding both clients' outgoing votes proves two disjoint
  proposals can be outstanding with no submitted values or journal
  advance. Releasing both yields one commit per field. A closed TLS
  draft can rebut the next overlapping proposal without losing either
  input. The two confirmed values survive restart.

- `local-supervision`: actual host browser owner-only participant
  roster and durable role audit, no credential digests; separately
  compiled fixed embedded native source packs, genuine native Helper
  recruitment and immutable profile, chief own Worker and exclusive
  Augment authorization, ordinary own Worker, deterministic live
  Agent run, unreachable refusal and explicit failed-supervisor
  replacement preserving live Worker/task/run identities and current
  epoch, stale control refusal and original handoff, native
  awaiting-verification/rejection/accepted diagnostic, Helper-only
  conversation with no Worker dispatch, actual ordinary project Save
  while sidecar active, closed/reopened task state and zero duplicate
  execution. No real model, project Worker edit/adoption or graphical
  Augment generation; native Windows runtime unverified.

- `worker-scalar-proposal`: two actual browser contexts with native
  deterministic Worker typed scalar result, friendly before/after,
  owner draft retention, closed-peer target-only rebuttal and approval,
  owner withdrawal of pending approval, exact journal provenance
  and native verified receipt, stale proposal refusal, ordinary direct
  human Save, chief-only native Augment open/reroll/three read-only
  narrative cards/duplicate selection/skip/stale selection refusal,
  real ready Task and restart. Original source bytes unchanged.
  No live providers, multi-target/source-changing Worker proposals,
  or automatic projection dispatch; Windows native is separate.

- Extended `worker-scalar-proposal`: native independent grouped Worker
  result, owner secondary draft retention, multi-object target-only
  preflight and closed-peer rebuttal/consent, one atomic group frame,
  immutable provenance, explicit partial adoption without full task
  verification, no omitted field write and restart.
- `public-projection`: actual function/schema document help including
  XML text, historical selected-source syntax outline with no private
  source output, authorized shared read and scoped/host-authority
  refusal, durable exact body version cache, stale output refusal,
  two confirmed edits coalesce into one callback, local unconfirmed
  input and unrelated data do not enter the callback, invalid syntax
  diagnostic, restart and explicit opt-in automatic local callback
  on confirmed body Save only. No external provider or semantic proof.

- `worker-source-graph`: actual native same-task authored literal C#
  body and exact source-free outline; two-context closed-peer rebuttal
  and consent, one confirmed body+projection receipt, no duplicate
  maintenance even opted in, typed source-free native Blueprint
  identities/entry/edges/output/return, cross-graph identity separation,
  child dependency staleness, whole compound removal with no partial
  option and grouped Undo after restart preserving the latest confirmed
  child, source bytes unchanged and explicit real native Build/Run
  observes both removed/restored state.
- Extended `local-supervision`: original native scoped ProjectContext
  in Worker request and private Helper conversation, explicit memory
  idempotency and conflict, isolation of other Helpers, actual scoped
  mock reply, persisted user/reply turn reopened without provider
  execution, direct Worker chat refusal and existing guest authority
  refusal. No real model or cross-project memory.

- `agent-connections`: owner-private independent native provider/method
  catalog opened without any project, profile revisions and local draft
  retention, exact host-approved installation ID, actual owned
  version-only executable in empty private environment, modified
  executable refusal, deterministic protocol fixture initialization,
  MCP refusal, unsupported version, bounded timeout/cancel and stale
  result, credential-reference validation, inactive method settings,
  restart configuration without receipts/bindings, creator-only local
  mock binding and actual native scoped Helper conversation, active
  profile fencing, guest denial and original project bytes unchanged.
  No actual installed external provider, account, model or network
  request is tested or authorized.

- `agent-reconnect` opens Home without a project. It exercises saved
  profile selection and the provider selector independently. After a
  missing installation, incompatible version or Cancel, returning to
  Codex must restore the method, installation, failure reason and
  ability to retry with fresh offline approval. Two cancelled checks
  precede successful owned protocol verification. The test also checks
  unsaved model retention, exact request counts and no login. The
  secondary profile uses the local deterministic fixture. Claude Code
  is a profile label only. There is no Claude adapter in this catalog.

- `agent-authorization`: owned fixture synthetic device authentication;
  missing approval, unverified installation and forged challenge refused;
  current authentication reuses prior consent; project binding separate
  from authorization; exact read and optional draft preview scope,
  repeated same-scope consent reuse, cross-object and cross-project
  refusal, independent project scope and guest denial, confirmed-only
  values and preserved owner draft, ordinary direct Save and current
  subsequent read, scope expiry/revocation, global revocation and
  disconnect, restart clearing all authority, original bytes unchanged.
  Fixed native Worker candidate preview is not a Worker receipt and
  never commits; no live provider, device credential, or external
  request.

- `agent-turns`: actual owned subprocess policy handshake and scoped
  tool read, typed draft preview, read-only and cross-target refusal,
  provider-requested different target/unsupported tool/invalid value
  refusal, current confirmed value despite local unsaved draft,
  single in-flight operation, same-target confirmed change makes
  result stale but disjoint Save survives, explicit cancel and scope
  revoke, bounded timeout and guest denial. Replaying the first browser
  cancel during a new turn with the same grant must return 409 and
  preserve that turn's output. Switching provider disables the previous
  read and draft controls. Restoring the saved profile or explicitly
  retrying after timeout reuses its current scope. No candidate is a Worker
  task/receipt or persistent commit; human Save remains direct, both
  original files and unrelated confirmed data remain intact.

- `global-helper`: zero-project owner-private global native Helper
  recruitment with checked independent local Agent and FileStream
  store; immutable profile, explicit common memory and exact
  prepared global context/history, cancel retained input, forged and
  stale physical history refusal, actual native Agent completion and
  durable history, case-distinct same-name isolation, active profile
  fence, restart with two independently enrolled project Helper
  identities and project/global memory exclusion. Actual AI-free
  new-project default, absent AI runtime dependencies/supervision,
  direct human Save with no Worker provenance and approved Build/Run;
  original and global store bytes unchanged. No actual account or
  provider use. Legacy Save-pack draft ABI not asserted.

- `private-draft-recovery`: actual persistent Chromium profile full
  browser close/reopen and same-port server restart, verified
  native Save declaration adapter, typed net-only deltas (including
  exact wide-number text) and original target versions, no typing
  POST, other-participant and independent same-origin store isolation,
  same-participant active lease denial and multiple inactive record
  explicit choice, same-value confirmation acknowledgement, stale
  rebase/closed-draft rebuttal, exact checked-write conflict preserving
  input/evidence and retry, parked creation form retained without
  automatic submission, explicit private close/reopen from real
  AI-free Home and direct confirmed Save, unrelated journal/source
  bytes preserved. Browser-local storage not encrypted; historical
  native file-backed Save ABI only mapped at declaration/lifecycle
  boundary, not executed server-side.

### Compact Helper/participant presentation and independent chat

`helper-workspace` uses the actual Home, native local supervision
sidecar, confirmed journal, two admitted disposable projects and two
isolated Chromium sessions. It checks no workspace reflow from the
collapsed diagnostic panel, actual profile-hover crossing and
dismissal, native status/assignment badges, Helper Enter/Shift+Enter/IME
and hidden-reply unread routing, compact typed Worker review selection
without a commit, per-Helper draft preservation, project-specific
participant profile, peer chat unread across navigation, and
Logs-independent chat draft/open state. The AI-free project and both
original source trees stay unchanged. `global-helper` uses Enter and
the Send button for one-action conversation within the checked profile.
It covers the common-memory confirmation, changed profile rejection
and preservation of a newer identical draft. `agent-turns` counts the
two turn requests when reusing a current read grant. `agent-connections`
counts two project Send commands without additional approval. Set
`CONFECTORY_TEST_AGENT_LEASE=1` for that section to additionally wait
for real ten-minute expiry with both conversations open, checking
dispatch refusal and retention of both inputs.
The existing supervision/Worker/chat scenarios continue exercising
native authority, persistence, review and project isolation.

The local chat transport section now proves release of the exact
temporary Home writer before standalone login. It also deliberately
drops an additional writer's actual disconnect request, observes that
the old generation is still admitted and a real owner's vote alone
cannot complete the guest proposal, then explicitly releases the
generation. The cancelled draft remains and a fresh proposal writes
exactly one frame. No sleeps for lease expiry or blind retry.
The local participants section exercises actual Home creator-only
preview/confirm, stale-version and guest/TLS rejection, scoped role
restrictions, current own-role notification and reconnect/revoke
fencing using the existing ledger. Helper workspace also checks
local-only personality display toggle, unchanged actual context and
native work-controller relationship.

For live Windows journal observation, the test helper opens read-only
with reciprocal sharing for the existing writer and checks an exact
bounded length at a quiescent receipt. Frame magic, checksum and
revision sequence remain unchanged. The same active writer must
reject a second write handle in the Windows semantic-relationships
case. No production handle or write authority is changed.

`editor-example` prepares two independent actual Counter Studio
native project/managed-store roots through the same user-facing CLI.
It tests no-overwrite initialization, AI-free Home, file selection and
size refusal before any import, exact byte/hash and literal text/Blob
download source, lost-response retry and delayed receipt replay,
stale independent imports and owner/project isolation, actual
Finder creation and ordinary scalar Save, explicit host-approved
native packaged Run, restart, corrupt resource refusal and invalid
private resource occupant refusal. No real project, external model,
OS-native download dialog or public listener is used.

`resource-layout` exercises actual two-owner Home windows, stable
logical folder creation/destination selection, immutable original
copy bytes, rename/move and grouped subtree removal/Undo, cycle and
ABA refusal, stale local preview retention, old-import replay without
resurrection, unrelated folder preservation and source-offline restart.
It also exercises exact native source package export/restore on a
confirmed scalar edit with the active asset hierarchy, stale/digest/tampered-byte/
no-overwrite refusals, independent new managed history and an explicitly
host-approved restored native Run. Neither action is a runtime asset
binding or a private history backup.

`runtime-package` exercises an owned v1 legacy copy catalog with
exact native identity/import receipts and source bytes, stale digest,
sidecar and changed-proof refusal, explicit new native source package
and browser restore, and the existing native WebUI/RuntimeBase
contracts in an actual exported .NET application. Stable resource ID
and SHA pin actual bytes after relocation, changed file is refused by
native WebUI, compile and execution are separate, and native target
launcher/portable packaging is verified on the executing host.
No legacy sidecar/v2 migration, self-contained native binary,
automatic asset execution or mod loader is claimed.

`home-runtime-export` exercises fresh host-only launch preparation
for both existing real-format and new native projects (exact approval,
no overwrite), then actual Home Chromium Export: current declaration
and resource revisions, host-only generated output path, explicit
approval, later independent asset import, retained unsaved input,
native packaged execution, stale/path/editor credential refusal,
and restart with unchanged source bytes.

`local-launch` tests the real .NET launch entry (no-browser diagnostic)
and actual Chromium bootstrap: listener ready, exact selected project,
fragment removal, one-use replay and wrong ticket/slot refusal,
confirmed data plus pending explicit Build and unsaved input, graceful
console quit/EOF and durable restart. OS shell association and native
PowerShell execution are separate Windows verification.

The existing `native-branch` acceptance now additionally checks the
actual condition-tab UI and left/right typed pins, branch-local draft
DOM identity and no confirmed revision change on tab selection. It
retains the original native graph, conflicting draft, grouped Undo,
restart and exclusive actual Build/Run checks.

The v821 follow-up extends existing real browser/Build scenarios:
`typed-calls` selects typed pins using authoritative compatible choices
and proves the draft-only transition before Save; `floating-blueprint`
checks nested selection/collapse, same input DOM and local layout
restoration; `finder-context` opens the existing implementation
from the contract document and checks confirmed preview invalidation;
`native-branch` and `imported-control-flow` exercise condition tabs,
hidden draft preservation, explicit switch continuation outside tabs,
keyboard navigation, and actual compiled branch execution. No separate
wire or persistence model is used.


`instant-table` exercises actual authorized Finder row selection and
explicit typed columns, exact long values/sort, width/order, same
canonical table/object drafts, hidden fill selection, stale/invalid
all-or-nothing local staging, peer rebuttal, explicit ordinary per-cell
Save and one-frame atomic direct-field multi-row publication, target-only
group metadata and independent peer edit, typed reference and compound
root/member editing, complete multi-root native plans, changed-member
rebuttal and invalid/stale group refusal, scoped reader boundaries,
local close/reopen/server restart, original bytes and actual native Build
typed public catalog. Arbitrary calculated columns and multi-object
mixed/overlapping structural transactions remain unsupported.

### Native Workspace3D and last confirmed table-group inverse

- `workspace-3d`: explicit actual existing pack Builder preparation,
  fixed-resource byte equality, missing/tampered refusal, original
  WebGL room/map and keyboard camera, private camera on same-tab
  reopen, peer confirmed data and dirty-draft retention, scoped
  observer denial, actual renderer fallback when WebGL is unavailable,
  original bytes and ordinary Save journal unchanged except intended
  edits. No Windows runtime, physical device or general renderer claim.
- `workspace-wardrobe`: Home with real local supervision and a private
  browser profile. Compares the approved Three.js scene and preview
  geometry for distinct Helper IDs under duplicate labels. Exercises
  slot-scoped search, duplicate labels, arrow and Tab traversal, focus
  restoration, empty and withdrawn results, Chromium CDP composition
  and synthetic cancel events (no hardware or OS IME claim),
  private voxel authoring from a template and from a fitted part,
  unchanged original geometry, same-name independent IDs, editor undo
  and redo, per-Helper multi-slot fitting history, reset, keyboard undo,
  redo branch invalidation, stale redo rejection, preview joint poses,
  classic/slim arm offsets and skin/eye vertex colors after a body-only change,
  v923 item download and file input (Chromium chooser via CDP), invalid file
  rejection, re-export, cancellation and same-name import with a fresh ID,
  private original edit with two saved wearers, changed head vertex colors,
  unchanged outfit links, stale wearer and library rejection, fitting history,
  fitted character file export/import, foreign ID isolation, missing reference,
  atomic outfit and new parts on quota failure and restart,
  separate library and outfit saves, cancellation, observation
  withdrawal, host and browser restart, re-equipping, stale storage
  and missing references. No account changes,
  network sharing or updates to the project's confirmed data.
- `local-supervision`: actual admitted native Worker task GUID and
  status projected into the original display pack; no invented activity
  or private helper memory transmitted.
- `instant-table`: original atomic group cases plus explicit
  history-derived inverse/reversal of complete native compound roots,
  unrelated committed change retained, same-author authority, restart
  with source offline, stale related member refusal, actual reconstructed
  catalog. Exact target-only preflight and one frame per inverse verified.

### Private Workspace3D arrangement and mixed native grouped plan extension

- `workspace-3d`: Home read-only seat panel, same-name furniture, live placement
  identity and transformed direction across turn, removal, room move, undo and restart.
- `workspace-3d`: Home fixed seat selection, seated pose and arrow projected
  into room space, live support feedback, preview isolation and cold reopen.
- `workspace-3d`: Home bench and chair voxel edits, fixed seat attachments observed
  across pending edits, cancellation, conflicts, Undo/Redo, save and cold restore.
- `workspace-3d`: Home plant, long planter and café table edits, rotated placement,
  radial reopening, cancellation, prototype and placement collisions, Undo/Redo and cold restore.
- `workspace-3d`: Home wall clock and fountain prototype sampling, voxel edit,
  collision refusal, cancellation, private checkpoint and cold restore.
- `workspace-3d`: actual original furniture catalog and pointer placement,
  provisional geometry excluded from checkpoint, native Undo/Redo,
  cancel and confirm, injected browser storage refusal with retry,
  same-workspace panel pause and stale callback refusal, same-profile
  same-participant competing tab read-only, independent participant
  layout isolation, actual browser and server cold restart with
  confirmed furniture identity, source and journal unchanged except
  the two intended ordinary data Saves, WebGL fallback and private draft.
- `worker-scalar-proposal`: actual native worker target observed from
  the existing assigned typed proposal; authorized semantic target
  selection finds the exact worker, native Finder selects its actor,
  and exact element opens through the ordinary editor; normal Worker
  review remains unchanged.
- `instant-table`: mixed captured scalar / complete native compound
  root on distinct owners, client-local rebuttal, invalid root no
  scalar partial commit, one three-change journal frame and one exact
  inverse, source-offline journal replay and native Build. Previous
  homogeneous/scalar/reference and complete root group tests retained.

### Same-category Finder and targeted native-package YogiBox

- `functional-workspace`: current category list/semantic preview
  grid/real editable Data table, exact selection and scroll on
  transitions, shared canonical draft across density with no
  requests during warm local switch, peer rebuttal and subsequent
  direct Save, separate InstantTable, native Build and restart.
- `yogi-box`: actual original DOM rasterization of a clean visible
  owned native object panel, private preview and actual RGB hash;
  rejects dirty/transient edit or stale seal, invalid RGB hash and
  native-invalid text; target-only preparation before handoff;
  explicit designated local recipient, exact lost-ack replay,
  bystander/scoped viewer denial, received historical image pixel
  equality and EY opens exact object, guest rejoin denial and
  owner own-record durable restart, unchanged original/project
  journal except deliberate independent object Save.
- `local-chat-transport`: existing shared chat/file transport and
  role/session/restart policy remains independent from targeted
  YogiBox; old chat record shape unchanged.

### Actual issue inbox, private Yogi collection and managed image preview

- `local-workspace`: the actual closed-panel conflict appears in the
  issue inbox with the existing bounded remaining response deadline and
  target-only metadata; its normal rebut button leaves the same
  journal bytes and drafts, a negative-vote receipt is visible to the
  two involved sessions but not an unrelated scoped reader, and no
  resolved historical receipt counts as an outstanding decision.
- `worker-scalar-proposal`: the actual native awaiting-verification
  task appears only in the owner's issue inbox; opening existing
  review from it does not approve or write the proposal. The rest of
  the Worker atomic/selection, regular Save and peer conflict/receipt
  path is unchanged.
- `yogi-box` additionally uses a real persistent Chromium profile
  across process restart; sealed but unsubmitted EY/image/text are
  restored exactly, prior seal explicitly revalidated, no automatic
  transmission or recipient selection, other participant and active
  tab isolation, exact raw CAS conflict and malformed-data retention.
  Native pointer double-click and drag to the authorized chat
  recipient, item removal, auto-unseal upon new collection, whole
  removal, and immutable prior receipt reopened in ordinary chat
  history (no separate delivered-box menu). Existing ack/replay and
  permission checks retained.
- `resource-preview`: actual decoded pixel-sized managed PNG sourced
  from owner-authorized exact hash-verified bytes, unauthenticated
  resource refusal, active/SVG file masquerading as PNG not rendered,
  previous image URL/element cleared on selection and panel closure,
  no project revision write or original change.

These are bounded local browser behaviors, not native Windows
execution, generalized incident escalation, broad guest resource
authorization, arbitrary asset renderers, or remote communication.

### Actual human conflict/clash and bounded issue handling

- `negotiation`: enrolled owner plus two independent editor
  Chromium contexts and scoped observer; veto from closed local
  draft, exact 2-person case and explicit 3-person join, independent
  no-interest pass, explicit common target handoff and normal
  current votes, changed input re-opens actual veto, original
  proposer yields to rebutter, no case-only project commit,
  exact current authorization and stale/permission fencing,
  unrelated ordinary edit and no original source modification.
  Pure shared C# Worker rules also test explicit starting/remaining
  health input, one survivor, 10 shared turns, highest HP,
  tie/all-zero requiring a choice, invalid/duplicate response.
  These latter assertions do not represent actual Worker
  provider/scoring execution.
- `project-home`: actual invalid approved C# build failure appears
  as an owner critical incident; existing Logs click, private
  acknowledge, undo and ignore filters leave failed job and
  confirmed project revision unchanged. Existing Build/Run,
  stop, approval and independent project boundaries remain tested.

The `worker-scalar-proposal` follow-up checks the actual circular
Newspaper action geometry and severity palette against real
observable sources: actual terminal critical job acknowledged,
actual normal Worker approval and high overlap unresolved together
(2/high regardless of resolved filter), then 1/normal after rebuttal
and finally 0 with the empty mailbox and no badge after real
verification. Already acknowledged critical remains historical and
never controls the color. No fixture-injected production incident.

- `group-negotiation-archive`: actual Home, independent enrolled
  owner and two editor browsers, exact ordered InstantTable group
  veto/three-party handoff; incomplete/reordered target plan rejection;
  unchanged yielding drafts pass only for that group; atomic scalar
  group and mixed native typed field/root group commits; no unrelated
  draft loss. Owner terminal job failure and disposition CAS; a second
  owner tab sees the changed disposition through existing poll; guest
  archive refusal; cold process restart resolves continuation only
  using actual confirmed project receipts and retains historical job
  disposition. Partial archive tail refusal, original and failed
  archive bytes unchanged, independent ordinary Save still succeeds.
  Linux syscall observation checks that ordinary Save does not access
  the incident archive, original sources or compiler/project DLLs.
  This is not a persistent live negotiation, general Worker scoring,
  or a Windows runtime test.

- `native-property-cells`: the original ObjectModel pack, real
  project registration and native PropertyRef profile, actual
  admitted editor cells for read/set/ref, separate instance
  receiver presentation, typed argument selectors and native
  generated source. Stale property hash and wrong CLR receiver
  rejected at admission; runtime wrong owner rejected by
  original ObjectModel. Untaken branch safely accepts a null
  unused receiver. Actual two independent runtime objects:
  read snapshot, write, mutate via existing StrongBox alias,
  verify unmodified second object. Confirmed graph binding,
  authored body and declaration data edited through the browser;
  exact targeted proposals and overlapping draft protection;
  source-offline restart and explicit native Build/Run observe
  updated runtime behavior independently of edited declaration
  data. Linux ordinary Save syscall audit; not a native Windows
  execution or generic property structural editor.

- `native-property-schema-migration`: actual captured direct primitive
  schema with exact local consumers and native ObjectModel property
  graphs, atomic schema add/rename/remove/archive restore with current
  native descriptor and referenced node hash migration. Target-only
  consent includes closed graph drafts. The current edited topology,
  route identities and exact archived receiver/selection receipts are
  revalidated without losing Undo. A live or archived property field cannot
  be removed. Exact graph/authoring records and latest values preserved;
  source-offline replay, new read insertion, nested property rename and
  actual explicit Build/Run. Unknown source/dependency/structural
  migrations refused; ordinary Save has no source reads or compiler.
- `native-property-mixed-schema`: two directly owned consumers of
  an actual native mixed schema, independent typed path/array/Kind edits,
  same-ID inherited Information struct shape retained, primitive field
  rename/add/remove/restore, exact unchanged native descriptors and
  offline replay. Kind property read introduces a graph-only generated
  type, verified in real explicit Build/Run. Ordinary Save accesses
  no project source/compiler. Unproved nominal or ancestry mutation
  remains refused.
- `native-property-lifecycle`: actual original-native property graph,
  existing write-cell delete and exact Undo, existing consumed
  read/ref deletion refusal, new read/write/ref insertion at distinct
  original native edges, actual new write output, overlapping local
  property input draft rebuttal, subsequent receiver binding change
  retained across deletion/Undo, repeated restoration of exact graph,
  confirmed source-offline restart and Build/Run. Linux ordinary
  lifecycle Save syscall audit; no compiler/project DLL/source reads.
- `native-property-values`: actual original ObjectModel and native
  Information contracts, int[] and distinct compound struct and
  struct[] reads/sets, array reference identity retained, wrong
  array element and same-shaped distinct struct rejected by native
  runtime, illegal array ref and incompatible nominal binding refused
  at admission. Declaration compound/array data edits remain separate
  from runtime values. Integrated compound Set deletion/Undo restores
  actual runtime output and source-offline Build consumes the receipt.

- `native-property-scope`: actual native private graph beneath a
  composite with nested bool branch; new property Set at the
  branch's true edge retains native port, deletion and exact
  restored graph; new read and ref cells in private edges; typed
  output-pin selection to the actual consuming value/ref arguments,
  unrelated scope not offered, value read not offered for ref;
  local peer same-target rebuttal and consumed-cell deletion
  rejection; explicit Run 3021/7071 demonstrating alternate
  instance identity and the untaken branch; grouped cell/edge
  restoration with latest input binding and source-offline replay.
- `native-property-references`: original native ObjectModel single
  and multiple live reference fields, exact instance/array identity,
  wrong schema rejected at admission and wrong runtime values
  rejected without replacing storage. A known compatible reference
  property output selected from actual browser pin changes the
  property receiver and explicit native Run from health 10 to 70.
  No static declaration ID treated as a runtime handle.
- `native-relocation`: real-format serial code/compound move/copy,
  stable move identity, generated copy IDs/records and internal typed
  binding remapping, dependency-order refusal, local peer body draft
  rebuttal, independent copied-body edits, grouped restart Undo and
  source-offline explicit native Build; checks original bytes and
  target-only preflight plus Linux warm syscall audit. Bounded same-scope
  relocation only, not arbitrary mixed or cross-scope graph editing.
- `branch-transfer`: official native root/case and case/case lane
  change, stable code ID/source, original owning definition hash
  reapplication in private explicit Build, actual pointer draft,
  exact target-only conflict/rebuttal, stale/invalid refusal, retained
  source edit, grouped Undo and source-offline restart; no ordinary
  compiler, original source or project DLL access.
- `cross-private-copy`: independent void root-to-private and private-to-root
  code copy, actual pointer draft, typed wrapper refusal, compound copy
  into another private scope with complete new descendant identities
  and latest confirmed source values, grouped Undo/restart and native
  Build output. This is copy, not qualified-identity-crossing move.
- `frame-runtime`: actual editor approved native-target Build/Run of
  original reusable FrameControl/RenderInput/BaseUI/Window/RuntimeBase
  pack functions, private X11 native window pixel and input assertions
  (Windows owned-HWND test path), actual completed-frame Pause/Step/
  Resume, two-second disconnect/reconnect pause, late/stale/unauthorized
  commands, independent native Views, confirmed editor Save independent
  of the runtime revision and no warm compiler/DLL/source accesses,
  graceful native close and owned Stop. Unattached output must be
  unavailable; no simulated/pixel-mock runtime.
- `run-output`: actual original audio-output native pack executable,
  verified RGBA canvas pixel values, actual WebAudio PCM buffers and
  scheduling with explicit On and baseline, pause/step/resume/no replay,
  host/epoch/lifetime refusal, clear on hide/navigation/stop, new exact
  revision Run, and independent journal Save/original bytes. No physical
  device audibility claim.
- `surface-profiles`: actual native default/HD/FHD/QHD examples,
  pending size CAS while paused, one Step yields exact ack and complete
  canvas with far-corner pixel, profile cap/authority/stale/foreign
  transfer refusal, hide/reobserved actual frame, no project mutations.
- `surface-profiles-large`: same actual 4K/custom-axis profile checks
  with native maximum 45 parts, no syscall tracer perturbing the
  original 300ms I/O budget; no physical 4K monitor or Windows claim.

- `rig-workbench`: exact original inherited native Rig/Render document
  pair and captured packs. Concept expression and directional harness,
  exact navigation to Motion, refusal of a mismatched bind, explicit local
  Action import and sibling preservation. Actual controls for hierarchy, KeyPose
  translation, native duration/Bezier and resolved layers, independent
  front/side geometric projection and local playback; confirmed-only
  preview, local drafts and target-only proposal/rebuttal, invalid
  cycle/cross-reference refusal, authority/restart and actual Home
  explicit native Build/Run over the confirmed metadata literal;
  trace ordinary Save no original source/compiler/project DLL access.
  No native Sprite/picture-to-pose mapping or physical native display
  claim.

- `rig-picture-timeline`: actual Home-managed PNG imports in an exact
  original native Rig/Render pair and a distinct Render-only project.
  A separate reference PNG is previewed, released on close and removable
  after Save. The finished image path works with no Concept or Rig.
  Actual local picture/KeyPose track controls, no draft POST, target-only
  proposal and confirmed persistence; real browser-decoded red/blue pixels,
  simultaneous skeleton, exact boundary, endpoint and wrap; invalid
  resource hash, missing KeyPose and referenced-resource removal refusal,
  unauthorized image read refusal, restart, native explicit Build/Run
  frame identity, editor package export/restore and original bytes
  preserved. Warm Save trace of original source/compiler/project DLL
  absence on Linux; no native Windows or physical rendering claim.

- `rig-picture-runtime`: actual checked-in native picture consumer
  using approved resource subset attachment in explicit Home Build/Run,
  existing WebUI exact resource owner, native RenderAuthoring raster,
  RigMotion projection and RunSurface RGBA output. Two real-format
  managed projects (optional Rig), actual RGB, indexed and filtered
  RGBA PNGs, native pixels changing across KeyPoses/Action times,
  old artifact tamper refusal, ordinary confirmed Save and unlinked
  resource retirement while old runtime remains on its approved
  revision/bytes, restart and new Run. Exact resource approval/digest,
  unrelated resource exclusion, original source/compiler/project DLL
  access zero during traced Save, journal and actual output isolation.
  Native Windows execution and physical screen/device not asserted.

- `compiled-element-view` (optional explicit precompiled browser
  bundle gate): actual original ElementView compiled by existing
  BrowserWasm target with alternative client-local EditWorkspace
  contract providers, exact bundle approval/tamper/no-overwrite
  and wrong-digest refusal. Real Chromium managed WASM native
  Create/Bind/Poll/Layout/Labels/Input/Close, primary and independent
  card/table views, canonical local draft shared and independently
  resized/closed/reopened, peer confirmed updates/read-only scope,
  zero warm static reload/server view state and target-only Save,
  approval withdrawal/regrant and cold layout restoration, explicit
  separate native project Build/Run. Linux syscall trace no warm
  original source/compiler/project DLL access. Without a matching
  prebuilt approved bundle the cumulative harness labels this
  section SKIP; Windows native execution not established.

## Focused native Windows handoff (102 sections)

The full entry remains unchanged and the same C# runner now also supports
a named focused group. No Python, WSL, new dependency or additional
browser download is introduced. Run from the repository using:

```powershell
.\headless-core\NativeAcceptance\Run-Windows.ps1 -Group workflow
```

If execution policy prevents a checked-in script, the same test can be
invoked directly (no policy change):

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --group=workflow
```

Start with **workflow**, then **collaboration** and **workspace** to
assess the ordinary user entry, persistence and editor UI. The remaining
groups are independent; they all use new disposable evidence roots.
The source of the exact membership is
[AcceptanceGroups.cs](AcceptanceGroups.cs), checked as an exhaustive
disjoint partition on each run. Groups retain the original cumulative
execution order. Pass counts can exceed section counts because a section
may emit multiple PASS records.

| Group | Sections | Main verification |
|---|---:|---|
| workflow | 5 | New project, integrated authoring-to-export/reopen journey, Home, example and local launch |
| workspace | 11 | Local panels/drafts, history, Finder/table, floating Blueprint, views and office |
| data | 15 | Native catalog, schema/object creation/retirement and semantic relationships |
| types | 10 | Nominal/wide/compound/reference types, inheritance and contract declarations |
| functions | 10 | Target/dependency builds, source edits and contracts, pack and function DLL reuse |
| blueprints | 14 | Nested/serial cells, movement/copy, native I/O/storage/control flow |
| properties | 7 | Native property cell lifecycle, scope, values, references and proven mixed schema migration |
| resources | 7 | Managed resources, source/runtime packages, rig and actual picture frames |
| runtime | 9 | Local pack selection/dependencies, Stage/Frame/RunSurface/RunAudio and logs |
| collaboration | 7 | Negotiation/archive, participants/chat/YogiBox, checkpoints and 15/405-object performance |
| helpers | 9 | Local deterministic Helper/Worker/provider lifecycle, authorization and semantic projection |

For a single failed section, use `-Section local-authoring-journey`
(or the exact printed failure section). Do not add other arguments to the
same run. Retain the evidence directory printed by the test. A group
result's `status.json` explicitly identifies its scope and optional skips.
The approved compiled ElementView browser bundle is optional in cumulative
and workspace-group runs; the separate direct `compiled-element-view`
section requires the existing exact bundle and digest variables. A skipped
optional section is not a pass. Native Windows and Linux evidence must
remain separate; the Windows runner does not perform the Linux syscall
audit.

The new `local-authoring-journey` section starts from the actual host
new-project launcher and uses the ordinary Project Home browser.
It creates native category/concept containment, new schema/object with
two fields, two typed functions (C# and native Blueprint), updates each
body, creates/renames a View and saves through its shared object control.
It imports the real managed asset and stores the selected stable ID in
the object; the authored fixture reads the exported asset file by that
ID. Normal Build and Run consume only confirmed source/data and leave an
unsaved local draft intact. An explicit runtime export executes independently
and reads the correct asset bytes. The original managed project reopens
with its existing history; the separate explicit native source package
restores the current declarations and managed assets to a new editable
project, with a new history (not a history migration). No external calls,
no real user data, no AI, no implicit compile/Run on ordinary Save.

`semantic-group` (in the `data` focused group) exercises the actual
closed-data browser command for an imported category and nested
category with a newly created concept, three internal contain/use
edges, exact single-frame retirement and inverse. It covers external
dependency/classification rejection, own and closed-peer drafts
(including an incoming relation drafted outside the subtree), target-only
preflight, rebuttal/consent, stale/subset refusal, partial approved
submission and idempotent exact receipt retry, read-only refusal,
latest descriptions and independent value Save, source-offline
private Build and repeated Undo. It also exercises explicit closed-only
Project Home admission, refusal of the default authored profile with a
closed receipt, actual nested editor route, Home checkpoint/restart
and exact operator-approved native Run after restore.

`native-declaration-groups` (data group) exercises the same confirmed
group protocol with an actual captured schema and two direct primitive
objects, and a distinct function/implementation pair. Native function
imports and typed/data reference sources report blockers; an active
created View blocks group retirement and an independently retired
object must first be restored. The test adds an actual imported
schema field, edits individual values, verifies closed consumer,
anchor-schema and external View drafts rebut the proposal before
values are transmitted, consent preserves a local draft, stale/subset
refusal, independent Save and exact atomic group frames. Private
explicit Build omits and restores the exact registered declarations,
source and latest values; the unused literal function is not claimed
invoked. Reopen/repeated inverse and actual closed Home checkpoint
restore both groups with a later independent data change preserved.

#### Captured source proof extension and migration diagnostics

- `--section=connected-contract-migration`: the original named int
  parameter permutation scenario now includes actual captured registered
  int arithmetic and string identity-return implementations, plus a
  confirmed arithmetic body edit that must retain the closed proof.
  The second scenario creates a used mixed bool/int typed function
  returning its bool parameter, links a native Blueprint result, rejects
  same-name type substitution, commits the exact permutation, reopens and
  performs grouped Undo. Explicit portable Build/Run returns `True`
  after both permutation and inverse. The first scenario retains its
  original `58`, peer review/target-only checks, archived calls, refusal,
  independently changed bindings and original-byte assertions. This is not
  migration of a captured function declaration or arbitrary type coercion.
  Linux: 2 PASS / 103.2s, 9 descendants reaped, zero remaining.
- `--section=active-schema-inheritance`: verifies the actual explanatory
  incompatible-field and unproven mixed-consumer errors, plus existing
  direct/inherited exact and optional field behavior, target-only local
  drafts, restart and explicit Build/Undo. Linux: 1 PASS / 68.1s,
  7 descendants reaped, zero remaining.

These are focused Linux browser/real native Build tests, not a new
full-suite or Windows native result.

#### Approved BaseUI typed form renderer

The existing optional `compiled-element-view` section now also
runs `CompiledPackForms` against the same explicitly prepared v2
artifact containing actual native ElementView and BaseUI Grid/Stack
providers. The browser tests inspect the original native rectangle
output and actual DOM field coordinates, use a dependency-provided
View template and direct View selector, preserve primary canonical
input identity on Universal fallback, synchronize int/string/bool
edits across separate windows, preserve independent object and peer
values, refuse hidden/readonly targets, switch renderer by real
confirmed View settings, close/reopen/restore and withdraw approval
without losing canonical fields. No local input is submitted before
Save negotiation; Linux warm trace checks zero original-source,
compiler and project DLL access. Exact native Build/Run is separate.
Unknown arbitrary executable renderer values are not accepted.

Final focused Linux run with the v2 bundle: **2 PASS / 88.8s**,
11 owned descendants reaped, zero remaining. Evidence:
`/tmp/confectory-native-approved-eac556678e614ff1b7c3d174b833e730/status.json`.
Windows native runtime, general arbitrary custom pack widgets and
complete cumulative regression are not verified by this run.

#### Actual InstantTable v3 native projection

`instant-table` retains its entire prior canonical multi-row, compound
and grouped Save/Undo scenario. With both exact renderer approval
variables set, the same scenario explicitly verifies native
Create/Definition/Poll/SnapshotVersioned/Close output, exact Int64
text, typed reference, root/member and atomic array paths, missing
heterogeneous schema fields, Unicode confirmed-value filter using the
cached receipt, no local draft value transmission, reader refusal,
source-offline restart and approval withdrawal. All mutations still
use the original canonical semantic journal. Without a bundle the
ordinary table scenario runs without counting optional native
execution as verified.

Final Linux focused results:
- actual InstantTable with v3 bundle: 2 PASS / 43.3s, 9 reaped, zero
  remaining, `/tmp/confectory-native-approved-a8f75558a83e4ec4bf70d6a976b5d4cf/status.json`;
- actual prior ElementView/BaseUI regression with the same v3 bundle:
  2 PASS / 55.3s, 12 reaped, zero remaining,
  `/tmp/confectory-native-approved-276aef35d5a34eb98abd70721e49b5c5/status.json`;
- ordinary InstantTable without bundle: 1 PASS / 36.4s, 8 reaped,
  zero remaining,
  `/tmp/confectory-native-approved-1eafad0dd79e43d09f3ef38edc97381d/status.json`.
One earlier extended fixture timed out on an already-disabled clear
selection after reconnect (empty Finder selection); the test now
clears only when required, and the full focused rerun passed.

### Recovery: admitted pack ownership and managed data

- `managed-packs`: a real-format integrated project with two explicitly
  approved direct dependency packs and an unapproved third pack. The sorted
  exact pack list is part of the admission digest; invalid/project/engine/
  duplicate/unordered names are refused. Two Chromium writers and reader/
  scoped observer exercise primitive fields on separate native owners,
  target-only proposal, rebut and consent, no lost draft, disjoint root
  and pack saves, exact string/bool updates, ProjectPack default creation,
  source/compile/project-DLL trace absence on Save, read-only outsider,
  source-offline restart, Home settings and explicit native Build/Run. No
  general pack authoring or reference-contract migration is implied.
- `pack-configuration` and `local-pack-graph`: additionally verify
  declared pack inventory, captured declaration kinds, exact active target
  mapping, registered-versus-required state, transitive closure and reverse
  dependency metadata of the accepted local graph. They retain the existing
  actual native compilation, old/new runtime and source-offline checks.
  Inventory is admitted metadata, not a computed DLL compilation plan.

- Extended `managed-packs`: explicit separate managed-authoring
  digest/flag; prior managed data-only server retains read-only external
  body and default-only creation. Actual two independent browsers edit
  managed common C# and native nested Blueprint code nodes, reject
  read-only topology/reader, negotiate source overlap and preserve draft.
  Simultaneous same local concept name in two different native pack
  namespaces commits independent reservations. Managed description Save,
  unauthorized destination refusal, exact replay/Home settings,
  native execution results and private manifest reconstruction.
  General function/Blueprint creation, structure/contract migration and
  atomic pack transfer/Undo remain unimplemented in this slice.

- `module-renderer` (workspace): exact native layout Module input digest,
  wrong approval refusal, independently approved BrowserWasm geometry
  provider, opaque frame and child lifetime, canonical composition Save,
  peer receipt and source-offline approval withdrawal. Actual WASM is
  conditional on the explicit approved fixed bundle environment and
  installed official workload (or exact prebuilt custom fixture bundle).
- `table-origin` (workspace): distinct derived schema types share only
  the same canonical inherited field origin, same-name unrelated
  declaration is separated, old local column migration is unambiguous
  only, ordinary Save and restart. The approved fixed WASM bundle
  additionally verifies origin-aware native projection cells.

- `table-references` (workspace): explicit confirmed one-hop reference
  columns, shared canonical item field in two different rows and object
  editor, no draft POST, single actual Save and duplicate selected
  alias fill/Save, confirmed retarget without transferring draft,
  source-offline restart; with the approved fixed bundle the actual
  native projection holds one owner cell receipt for both aliases.

- `home-resource-edit` (resources): actual Home personal names/PNG/sort
  and browser isolation; managed UTF-8 resource content save, exact
  current hash and revision, idempotent replay, independent stale
  drafts, rename-independent exact byte inverse, zero declaration
  commits and source-offline restart/package export.

- `home-cards` (workflow): explicit optional independent host-owned
  card ledger, actual PNG/name/description/favorite and two browser
  contexts, exact version and command replay, stale and locked/unknown/
  unauthenticated refusals, no project creation, restart/reset.
- `home-resource-edit` additionally covers original UTF-8 newline
  convention and BOM-tagged UTF-16 BE, same-ID edit and exact inverse,
  source-offline replay and package checks for both resources.

- `managed-documents` (resources): original pinned PDF.js worker
  actual page pixels/canvas disposal, reused DOCX/XLSX native DOM and
  ZIP editor, protected Word fields and formula cells, exact current
  resource revision and stale peer, byte-exact inverse/restart.

- `home-registration-resources` (resources): portable host-selected folder
  inspection and exact immutable catalog registration, duplicate/stale refusal,
  no implicit opening, retained previous project and actual Home browser
  open/restart; explicit resource-inclusive Build/Run on confirmed revision,
  before/after native resource manifest consumption, earlier output immutable.
  Original source and separate declaration journal unchanged. The Windows
  graphical folder dialog is not automated by this test.
  Final fixture also verifies unauthenticated and stale resource revision
  Build refusal, successful Build without execution, and restart.
  Final uninterrupted Linux resources group: 12 PASS lines, 434.5s,
  all ten sections, no child process remaining or optional skips.

- `typed-runtime-resources` (resources): real native ProjectResources
  detached-runtime manifest/owner/handle lifetime via Home and exported
  .NET project; four native kinds, stable kind across display rename,
  exact ID/hash/bytes, cross-owner and retired handle refusal, independent
  releases and close, relocation and changed-byte rejection.

- `physics-experiment` (runtime): existing native Physics2D pack with
  actual two independently owned scene objects, typed gravity/placement
  edits, native circle/floor contact, real RunSurface pixel output, shared
  fixed Pause/Step/Resume and revision-isolated subsequent execution,
  finite native owner cleanup and ordinary Save isolation.

- `experiment-comparison` (workspace): actual Finder context A/B form
  and host approval, same exact function/selection/typed contract,
  different inputs, wrong approval/forged B refusal, one real compiled
  artifact and two fresh OS processes with process-global fixture state
  isolation, separate visible results, no declaration Save and local
  draft retained.

- `scene-experiment` (runtime): actual Home pointer placement, same
  confirmed object instantiated twice with different overrides, common
  ordered logical input sequence, native Physics2D state and RunSurface
  pixels, Pause/Step/Resume, invalid key refusal, exact plan export and
  reopen, standalone exported execution, source and journal unchanged.

- `runtime-inventory` (runtime): admitted real optional Inventory, Harvest
  and Recipe packs, independently owned native instances, actual
  insufficient-stock and batch atomicity, cooldown/regrowth/craft, exact
  confirmed authoring input on next native run and host restart, no
  runtime mutations in the authoring journal; source unchanged.

- `scene-experiment` additionally checks exact session-local native artifact
  reuse after changed detached placement and zero Linux compiler access;
  rejects a same-size change to the private cached assembly. A separately
  approved export includes the exact scene plan. The Windows build is not
  Windows native execution evidence.

- `runtime-multiplay` (runtime): actual native MultiPlay routine with two
  independent loopback TCP sessions, explicit authored handler, different
  input and same room state, reconnect/cleanup and new room after confirmed
  editor setting change; distinct from editor collaboration or A/B input.
  Both clients are in one native OS process.

- `scene-experiment` also verifies real focused browser key and button
  input, one actual shared Step acknowledgement for each key, unauthorized
  logical key and stale input refusal, two independently owned native
  Physics2D worlds, explicit selected local object Always roots and
  actual optional schema pack exclusion/inclusion through Planner,
  selection-dependent cache identity and existing export/reopen.

- `runtime-checkpoint` (runtime): actual native optional checkpoint
  pack with host-disjoint storage, exact hash CAS/contract identity,
  three generations across fresh OS runtimes and Home restarts,
  explicit native Stage transition/epoch fencing, independent owners,
  foreign checkpoint refusal, no source or ordinary editor Save mutation.

- Extended `runtime-checkpoint`: actual native stopped-boundary
  checkpoint, independent second slot retained byte-exact across host
  restarts, source-overlap and local root replacement after review
  refusal, exact stale CAS and foreign data preservation.

- Final `scene-experiment`: real focused running key pulses in addition
  to paused Step, interrupted queued key after disconnect with no
  replay, wrong-epoch and unauthenticated request refusal, native
  minimal closure, reuse/export/reopen. Separate original desktop
  `frame-runtime` had an unresolved concurrent Resume timeout at that
  earlier checkpoint. A later isolated frame-path run passed (232.3s),
  with a bounded pre-submit heartbeat re-observation and stale-basis
  regression added; the original timeout cause remains unproved. See roadmap.

## Current recovery full-run preparation

The current executable dispatch table and `AcceptanceGroups.Validate`
partition **134 named sections** into the following groups. These are
section counts, not PASS-message counts.

| Group | Sections |
| --- | ---: |
| workflow | 6 |
| workspace | 17 |
| data | 16 |
| types | 10 |
| functions | 11 |
| blueprints | 14 |
| properties | 5 |
| resources | 11 |
| runtime | 25 |
| collaboration | 7 |
| helpers | 12 |

Full Linux/Windows command (from repository root; previously installed native
.NET SDK and Chromium/Edge required; no actual project):
```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers
```
Native Windows may also use `& .\headless-core\NativeAcceptance\Run-Windows.ps1`
(without a Group/Section argument). The runner retains a fresh temp evidence
directory and stops at the first failure. Use `-Group helpers` or
`-Section local-mcp-creation` for shorter focused runs. For full optional
coverage, prepare and approve the known local ElementView bundle with the
existing `--prepare-element-view` and `--verify-element-view` commands,
then set `CONFECTORY_ELEMENTVIEW_BUNDLE` and
`CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST`; BrowserWasm export requires the
installed WASM SDK. Without those prerequisites the cumulative runner
records the affected sections as skipped, not passed. For an already
installed WASM SDK, use the following explicit preparation with a fresh
private disposable location (PowerShell):
```powershell
dotnet build headless-core/LocalWebProbe -c Release --disable-build-servers
$probe = "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
$bundle = Join-Path ([System.IO.Path]::GetTempPath()) ("confectory-elementview-" + [Guid]::NewGuid().ToString("N"))
$receipt = dotnet $probe --prepare-element-view $bundle | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not $receipt.prepared) { throw "ElementView preparation failed" }
dotnet $probe --verify-element-view $bundle $receipt.digest
if ($LASTEXITCODE -ne 0) { throw "ElementView verification failed" }
$env:CONFECTORY_ELEMENTVIEW_BUNDLE = $bundle
$env:CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST = $receipt.digest
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers
```
This is an explicit developer preparation of the repository-owned bundle,
not an automatic editor Save or external package download.

- `local-mcp-creation` (helpers): actual stdio MCP and Chromium, typed
  reuse of an existing eligible confirmed ProjectPack schema including
  nonzero schema-state revision, unknown/missing/wrong types and stale
  refusal, exact new object namespace, peer closed-draft rebuttal,
  reviewed exact native Category + Concept + containment eight-change
  group (no partial approval), independent edit, explicit actual Build/Run,
  restart/group Undo and no warm Save source/compiler/DLL access.
  Linux focused run: 1 PASS, 76.1s.

### Diagnostic continuation (not a substitute for uninterrupted acceptance)

The full entry point remains the no-argument command above. Each actual
section now writes its START and COMPLETE record and the final status
contains the exact `completed_sections` array. If a long run stops at
a failure, after fixing the cause a diagnostic suffix can be run from
the exact named section (including that section):

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --from-section=target-dependencies
```

This uses the same actual section delegates in original order and
retains all assertions and optional prerequisite checks. Its status is
explicitly labelled a diagnostic suffix, never a full run. Do not
combine evidence across changed production source as if it were one
uninterrupted success. For test-harness-only corrections, document
the previous exact prefix, the failed section and the restarted suffix,
and still distinguish a segmented result from a fresh full run.


### Recovery follow-up: Android, Worker locations, and compound transfer

The prior 155-section dispatch table is not recovered, so historical
reports and the present 133 section names cannot be subtracted to
determine an exact missing list. The three explicit restored workflows
are covered by actual Chromium sections:

| Section | Actual behavior asserted | Deliberate boundary |
| --- | --- | --- |
| android-source-export (runtime) | Home explicit target source export, wrong host approval and ordinary Run refusal, exact confirmed body and target specialization in managed compiled artifacts, file receipts, unsaved draft and source retained, restart and filtered project resources. Two Home-approved exports with different PNGs under one ID run A/B/A through the generated managed dispatcher offline. Cross-hash and payload swaps fail. Draft uploads, draft frames and unreferenced files stay out. Reject duplicate projects, stale pins, altered binding bytes and unknown slots | The section runs without an Android SDK. ARM64 APK checks are separate. No device or signing test |
| pack-group-transfer (runtime) | Two-member Category/Concept closure, internal containment/use and incoming use remapped, reverse dependency refused, closed child draft rebut, one confirmed frame and one author-only inverse, native Build/Run both revisions, offline restart | No arbitrary typed Schema/Object/Information/Kind/Module migration or opaque ABI closure |
| helper-workspace (helpers, extended) | Two actually active separate Workers, per-task status dot hover, exact task summary/semantic target and field (including unopened subject), current supervisor | No external provider, Worker direct chat, or panel-open tracking |

Historical preexisting 131-section segmented regression remains separately
recorded; this update adds two named sections and strengthens an existing
section. It does not assert that the new 133-section suite has been run
end-to-end or that all historical named cases have been recovered.


### Captured native typed pack transfer

`typed-pack-transfer` (runtime) exercises a six-declaration connected
native type component: Schema, compound Information (native schema),
Kind enum with stable numeric reservations, Module with an exact
approved dependency provider, and two Object instances with mutual
reference fields. The browser selects an admitted managed pack and
negotiates the complete target set. The explicit Builder reconstructs
the new native namespace IDs, exact typed data and manifest roots;
the original author's group Undo restores the same graph and values
after source-offline replay. The actual native module compiler and
runtime dispatch are exercised in each revision. Closed-peer draft
rebut, stale basis, direct partial marker refusal, destination name
collision, exact inherited reference closure, unknown pack, independent
primitive Save, and source-change proof invalidation are tested.

The same section now extends admission proof for complete captured
inheritance/reference closure, and incrementally derives isolated
primitive schema/object groups from exact confirmed creation receipts.
Additional known consumers and shared primitive field additions are
added to the same component; newly added values remain editable after
relocation and Undo. Destination
IDs edit stable original journal handles with ownership-revision checks,
local overlap, and verified direct scalar/Kind/internal reference values.
Closed destination drafts can rebut Undo. No opaque authored reference
rewrite, uncertain contract conversion, arbitrary nominal contract refactoring
or general public ABI conversion is enabled. Ordinary Save remains
independent of original files and compilation.

The extended `typed-pack-transfer` scenario also creates Information, Kind,
Module, compound and reference objects from actual native authoring receipts,
moves and restores the complete component, and verifies native module
dispatch. A moved isolated primitive schema uses the existing shared field
editor to add, rename, remove, restore after restart and reverse-rename
without losing the latest consumer values. Stale ownership revision,
restricted role, open and closed local draft rebut, removal in actual built
catalog, and traced ordinary Save isolation are covered.
- `reusable-typed-pack-export`: exact confirmed managed pack source
  closure includes native inherited Information, compound arrays,
  Kind, references, Module default and inherited implementation,
  external read-only property Blueprint and independently edited common
  Blueprint. Exact source requirements for ObjectModel and RuntimeBase,
  neither copied nor auto-installed. Fresh independent native project
  registration verified against receipt and actual package/captured
  bytes; actual Build/Run, stale source/receipt and native tamper refusal.
- `reusable-async-pack-export`: native BaseUI -> RuntimeBase dependency
  closure, exact version and SHA-256 source requirements, no copied
  engine pack. Exact external async common/windows/linux graph and node
  records, read-only editor boundary, confirmed scalar vs private draft,
  stale inactive graph hash and native source substitution refusal.
  Independent consumer registers and verifies the exported pack, runs
  the existing async completion/continuation and target fallback, and
  invokes the real BaseUI anchor layout/fallback contract. On Linux the
  Windows logical target uses the portable compiler; native Windows
  execution is a separate acceptance requirement.
- `target-blueprint-variants`: direct local common/windows/linux serial
  graph scopes with coincident native node IDs, actual function document
  target opening, independent target-only proposals and source-free
  public projection, compound insertion, peer child-draft rebuttal,
  deletion and group Undo restoring the latest body across restart.
  Explicit portable/Windows-logical/Linux target Build/Run observes
  different confirmed outputs. Source unchanged. External, inherited,
  property and shared-import variants remain outside editing scope.
- `reusable-pack-pictures`: exact selected native RenderAuthoring
  declaration and standalone managed PNG ID/hash closure, explicit
  project/resource revision, unrelated resource excluded, source and
  journal unchanged. Actual Home resource commits preserving an
  explicitly supplied fixture ID through the existing import contract,
  independently registered consumer ledger verified; native Resolve
  reads the exported declaration from actual public linkage in Run.
  Missing/stale and tampered resource rejection. No automatic import,
  producer layout transfer, rig-coupled asset or runtime pixel claim.

- Extended `reusable-pack-pictures`: host import preserves the exact
  reusable PNG identity after the consumer's independent source
  admission. Wrong receipt, changed package bytes and stale resource
  revision refused, no resource ledger written by a refusal. Identical
  reimport is a no-op; independent registration verification and
  native Resolve/Build remain separate.
- `reusable-rig-pack`: exact reachable native RigMotion and
  RenderAuthoring requirements, a Rig declared in a separate dependency
  pack, ordered KeyPose picture reference closure, two PNG assets in
  one atomic resource frame, omitted unrelated asset, tamper and
  identity collision refusal, no-op replay, reopened resource identity,
  registered dependency deletion guard and missing-resource runtime
  approval refusal. Actual native sample Build/Run observes red/blue
  raster frames and projected skeleton in the RunSurface browser.
  Source registration is explicitly host-selected, not a live package
  installer.

- `live-reusable-pack`: actual open, previously edited Home project;
  exact host package inspection/approval, custom dependency and exact
  native requirements, existing source and editable resource journal
  unchanged, one atomic project registration for typed/nominal
  declarations, Module, common Blueprint, native C# functions and PNG.
  Stale revision and changed package refusal, local draft retention,
  read-only catalog and actual graph, same-ID immutable asset and
  removal refusal, live call catalog on an existing root graph,
  native Build/Run sees imported typed public-linkage data, actual
  dependency function and PNG snapshot, original and package offline
  restart. Existing native own-project-only ReadDeclaredLong scope
  remains unchanged; the fixture reads its actual linked typed data
  instead. No native tool installation or live external execution.

- `reusable-pack-lifecycle`: two native reusable source receipts, the
  original first registration field and separate subsequent receipt
  targets, ordinary prior scalar edit, exact host inspection/approval,
  stale approval refusal, unregister and exact re-registration using
  tombstones, selected pack removal from actual native Build. Two
  Chromium clients see the correct catalog, distinct common/Windows/Linux
  native graph IDs and function-document entry points; removal retains
  a private unrelated draft and parks the exact local call draft to a
  removed contract. A retained native call blocks removal of its
  dependency while an independent receipt can still be removed and
  restored. Opaque source blocks later unregister; actual authored
  graph returns the newly registered target-specific value on explicit
  Build/Run with both source and exported packages offline. No source
  mutation, implicit build or public host path selection. Native
  Windows runtime evaluation is separate from win-x64 compilation.

#### Recovered Home source package and UIOrder authoring hierarchy

`home-source-package` (workflow group) uses the real Home browser entry
on a fresh project with an explicit empty managed native pack. It
checks ProjectPack default ownership, alternate selected owner,
namespace/collision refusal, confirmed data and resource source-only
export (not a compiled runtime), exclusion of local unsaved draft,
exact restore/no overwrite, a new managed pack in the independent
restored source copy, reusable native export, and actual restored
Build/Run. The owning browser and host review use the same Home
protocol as explicit jobs.

`ui-order-hierarchy` (runtime group) uses actual native UIOrder
PanelLayout/ControlLayout, discovers children from one selected panel,
creates native panel/control objects and exact typed event references,
then changes the parent plus geometry in a group. It tests peer
rebuttal and draft retention, successful atomic Save/Undo, target-only
notices, Linux source/compiler isolation, read-only replay after
restart and the actual native UIOrder Compose/Hit and bound Function
execution. Existing `ui-order-layout` and optional
`browser-runtime-export` remain independent regression scenarios.

`live-managed-pack` (workflow group): start a real Home with an initially
unmanaged native project and two independent browser sessions. Create
two empty managed owners via the authenticated host console inspection
and approval. Check stale, forged, duplicate/case and protected namespace
refusals, local draft and ProjectPack default continuity, explicit owner
creation of same-name schema/objects, Concept/Kind/Information and
separate same-name unbound C# functions. Verify peer conflict and draft
retention, target-only proposals, no original-source/compiler/DLL
access in ordinary authoring, one journal frame per owner grant,
checkpoint and source-offline reopening. Explicit Build/Run calls both
functions through an actual root Blueprint and reconstructs each
managed pack's data declaration. Export the exact confirmed reusable
native owner without affecting source or history.

The expanded `live-managed-pack` uses same-name directly authored native
Blueprints inside both new managed owners, each calling its own eligible
function; the already open sibling graph's catalog does not inherit the
root's dependencies. Both execute through a root Blueprint after restart.

`managed-blueprint-dependencies` (functions group) captures a real-format
project with an approved managed owner, its direct dependency and a
further transitive dependency. The editor creates a registered native
Blueprint inside that managed owner, binds a typed call and return, and
checks the same-owner/direct dependency rule in the actual writer and
reader projections and normal submit validation. A root graph can call
the managed function but not its transitive dependency. The native
Builder executes the complete approved, indirect invocation chain after
the original files have been moved offline. No automatic root import,
project source mutation or compile on Save.

`managed-target-ownership` (functions group): an actual registered
managed pack with distinct native common/Windows/Linux Blueprint
graphs and a captured C# implementation. Two writable clients and a
reader exercise target-specific node edits, compound insertion, peer
draft rebuttal, grouped removal/restoration, captured C# specialization
and presence Undo, and a new managed common Blueprint with a C# target
variant. Create a managed scoped function plus C# implementation, verify
it enters the exact native Module provider catalog but not direct
Blueprint calls, create a managed Module and attach an eligible object.
Actual explicit portable/Windows/Linux target builds select the native
bodies; native module compile and dispatch verify common/Windows
provider values. Original bytes remain unchanged, restart can run with
sources offline, ordinary saves contain target-only proposals.

The expanded `managed-packs` verifies the explicit new managed topology
scope on an existing imported managed common graph: group removal /
restoration and native same-owner call insertion, while data-only and
reader permissions do not gain authorship.


#### Managed native target graph creation, extra providers and shared contracts

`managed-target-graph-creation` (functions group) constructs actual
native Windows/Linux graphs on a newly authored managed common
Blueprint. It checks target slot exclusivity, distinct scopes, direct
native calls with different canonical common/target imports, a peer
child-draft rebuttal, retained read-only archived target and grouped
restoration of last confirmed child bodies. Native portable, Windows
and Linux-target Build/Run selects the archived fallback or restored
variant. Ordinary Save has a Linux source/compiler trace assertion;
confirmed source bytes also survive restart with original files offline.

`managed-additional-provider` creates a second exact implementation
of a newly authored managed abstract scoped function, with distinct
same-owner name reservation, peer rebuttal, and actual C# target
specialization. It tests native Module default selection and object
override dispatch, reader catalog update, original bytes, and restart.
It does not grant a new public default or execute on Save.

`managed-inherited-implementations` admits actual same-owner managed
C# and Blueprint ancestry, including parent/child/leaf, checks the
native parent body/target ownership and fallback on independent scopes,
rebuttal, target presence Undo, offline replay, and actual target
Build/Run; no arbitrary cross-owner inference.

`managed-shared-calls` uses a newly authored unbound managed C#
function and closed-source proof, with root and same-owner native
Blueprint consumers and an archived Windows native graph consumer.
It exercises exact named binding reorder, peer local argument-draft
rebuttal, grouped inverse migration across restart and restoration of
the archived graph, and actual native target Build/Run. Captured
unproved callers and target-specialized callee contract changes remain
outside the acceptance scope.

The reusable async export scenario separately uses two explicit
admission stores for the same disposable original input: a data-only
managed owner which may edit scalar data but is refused all three
native graph source proposals and reusable export, and an explicitly
managed-authoring owner which may edit the proven common/Windows/Linux
graph sources. Its reader is refused the same source proposals. The
authoring store exports the unchanged confirmed node records along
with its confirmed scalar edit; unconfirmed data is excluded. This
replaces the older assumption that even explicit managed authoring
never grants captured native target-source authority.

`home-browsing` (workflow group) verifies effective title/description
search without a network request, personal query isolation and restart,
original glyph picker and real local JPEG-to-128x128-WebP conversion,
actual browser image decode and project header, server malformed icon
and locked/uncreated listing refusal, explicit listing cancel/commit/
stale peer refusal/restore, two live hidden editors preserving the
same private input and a separately approved background Build, no
confirmed project changes, no original/catalog writes and restart.
The previous exact PNG, private sort and card CAS scenarios are retained.

`view-composition-create` (workspace group) creates a native flat
composition over an existing and a newly created active rendered leaf.
It checks named child selection/order and declaration name reservation,
target-only creation/peer rebuttal, independent canonical leaf drafts,
read-only refusal, referenced-renderer disable refusal, explicit
containment removal, incompatible Undo refusal, restoration and canonical
Save from a projected child, offline original/restart and actual Build/Run.
The optional developer-only `CONFECTORY_TEST_PREVIOUS_VIEW_REPO` comparison
uses a separately built prior host, demonstrates historical unavailable
renderer replay and explicit repair, and verifies that current Build
refuses different approved tool bytes rather than bypassing approval.
Normal acceptance does not require a prior checkout. The extended
`module-renderer` scenario selects the exact already admitted custom
Module for a new native composition, verifies independent renderer
lifetimes for two declarations with actual WASM when enabled, and
withdraws approval for both before offline restart/native reconstruction.
The preceding flat-only scenarios do not cover nested compositions,
composed-root retirement or multiple independent instances of the same
composition; those have a dedicated scenario below. Arbitrary renderer
ABI remains unsupported.

`home-favorite-order` adds actual pointer drag for three approved
favorite cards, local-only collapse; exact shared order CAS,
locked/unauthorized/path payload refusal, search and restart, one
Home receipt and no project source/store change. It verifies
headless Linux folder refusal, not successful desktop GUI launch.

`native-presentation-icons` exercises a captured direct declaration
glyph/raster icon, the native individual Module input/out/return
metadata contracts, an independently owned Blueprint action-cell
icon, real peer rebuttal and independent edits, malformed image and
read-only external refusal, local file decoding, exact materialization,
offline restart and actual Build/Run. `native-set-output-icon`
uses a real admitted Set with matching local/outputLocal and confirms
its stored-output pin, not an action header, survives native
reconstruction. No call/wrapper icon or inferred positional identity.
`view-nested-lifecycle` uses two independently opened instances of
the same nested composition, canonical child draft sharing, cycle
and dependency refusal, peer draft rebuttal, single root retirement
and inverse, independent close, offline restart and actual Build/Run.
`module-renderer` also explicitly clears and rebinds an admitted
custom Module role using the existing native metadata and approved
BrowserWasm projection.

The extended native-presentation-icons also saves a nested child
icon, observes real peer rebuttal when its parent would be removed,
refuses editing the absent node, and verifies the last confirmed
icon in the restored native graph after one group Undo. The extended
view-nested-lifecycle reloads the local browser layout (only the
independently surviving instance restores), builds at the retired
root revision to confirm the independently owned child remains, and
then verifies the restored revision after another restart. Both
extended sections and actual optional Module BrowserWasm passed on
Linux on the unchanged final product. These are focused additions,
not a claim of native Windows or a new full-suite pass.

`dynamic-presentation` verifies actual newly created Category/Concept and
function icon receipts and the native generated Blueprint's initial,
inserted and copied action nodes. Real peer icon-only overlap rebuts a
move/Undo, native copy takes the latest confirmed icon/clear for each
remapped child, copied and original labels edit independently, the
retired copy cannot be edited, and Build/Run plus offline restart retain
the correct native graph and execution order. `managed-declarations`
now also verifies same-local-name root/managed icon ownership, cached
schema opening, new Information/Kind/Module icons and direct Module pin
materialization. Existing `cross-private-copy` and `branch-transfer`
verify copied or moved icon identity without changing the native scope
transfer/body/Undo path.

`function-pin-labels` verifies existing and newly authored function
label identities, actual native value/out and fixed return display,
confirmed positional projection to a real native generated call, exact
native input/output target IDs and binding edit, local dirty caller
binding preservation, independent label saves and same-target peer
rebuttal, same-side collision refusal and opposite-side equality,
explicit reset, safe signature addition and refusal of a lost named
alias, restart and actual native CLR output. A pure projection check
uses an independently cloned observed node to check differing positional
names, collision and ABI mismatch; it does not claim arbitrary imported
native call graph admission. The existing native authoring helper is
built and queried separately. The extended confirmed-checkpoint scenario
includes dynamic function labels, code-node and object icons in its
full-versus-accelerated replay projection.

### Native field and imported pin presentation / owned Information

- `schema-field-icons` uses an admitted normal-format native property
  graph, actual shared schema and two consumers. It checks the original
  field glyph, one local shared draft vs the independent reader, overlap
  rebuttal, independent scalar data, newly added field glyph, exact
  property rename, stable icon target, removal/restore with a client
  reconnecting while removed, private native Build of both revisions and
  source byte preservation. It uses Linux ordinary-Save trace assertions;
  no GUI-only claim. This is metadata, not a runtime field conversion.
- `imported-call-presentation` admits an actual captured ordinary native
  call with differently named caller inputs and out result, exact already
  declared canonical typed import, and actual native consume node; it
  checks an incompatible declaration refusal, confirmed display labels
  on two browsers, retained independent label draft, read-only imported
  call binding, native inherited schema icon display, external read-only
  metadata and actual isolated execution. It does not grant general
  imported graph/ABI structural authoring.
- The existing `connected-contract-migration` now includes a saved
  display-name target in the exact connected parameter rename,
  client-local overlap, inverse and replay. No arbitrary C# correspondence
  and no separate presentation receipt for a structural rename.
- `owned-information` exercises the original exact
  `editorOwnedDefinition` root/path marker and registered child IDs in
  an actual captured project; valid active and detached paths, malformed
  marker not asserted as a valid owner, public named versus private
  type/consumer eligibility, schema navigation, independent native
  compound member value deltas, target-only notices, restart and native
  Build/Run. Child structural authoring, owner-tree creation and explicit
  reset conversions remain separate work.

### Same-Information direct function body group
- `shared-information-bodies` (data group): admits an actual two-function
  Information owner and native C# implementation argument aliases, plus a
  distinct owner and merely included function. Verifies owner metadata and
  cross-owner/permission refusal; no draft POST while editing, exact
  target-only closed peer rebuttal, invalid final value HTTP 409 with no
  partial commit, one direct two-body frame, stale basis and independent
  third-body Save; source-offline restart, grouped inverse and real shared
  caller output. Source/compiler isolation asserted on Linux. No
  contract/ABI rewrite or proprietary declaration file write.

- `explicit-return-migration` (functions): two actual ordinary native
  Blueprint callers use the old int return of an unbound function with
  existing out int/bool. Explicit replacement body and exact per-consumer
  out mapping; no inferred conversion, invalid/missing/wrong binding and
  body rejection, closed-peer target-only rebuttal, direct 7-target one
  frame, source-offline Build/Run, replay, exact inverse/redo and stale
  inverse refusal after a later binding edit. Native Windows not executed.

- `explicit-wrapper-migration` (functions): actual already confirmed
  forwarding calls in three private copied target graphs. Explicit
  selected native After body and bounded static helper reapplication
  with the exact existing value/ref mapping; missing/invalid wrapper
  refusal, target-only closed peer rebuttal, default/explicit native
  inverse, replay and actual target-specific execution. Does not grant
  arbitrary captured wrapper or ordinary frame contract combinations.

- `native-helper-regions` (functions): existing owned synchronous switch
  leaf with explicit native source/helper regions, independent target-only
  saves and same-helper rebuttal, reader restriction, source-offline restart,
  real native Build/Run using both regions and exact text restoration.
  No source files or generated declaration sections writable; no new region
  automatically added to old node records.

- `native-node-contract` (functions): existing direct synchronous switch
  leaf; one explicit typed input with literal binding, preserved prior
  contract/outputs, user-supplied C# text grouped with native definition
  reapplication. Wrong value type, target-only draft rebuttal, one two-target
  receipt, actual Build/Run, source-offline replay/Undo/redo and stale inverse
  disabled after a later body edit. No helper-bearing contract migration,
  graph-context/ref/out/nominal additions or inferred conversions.

- `wide-private-owner` (functions): eight distinct explicit native
  registered donor copies and an existing primitive owner value in one
  confirmed workspace group, target-only closed owner draft rebuttal,
  exact eight markers, preserved independent latest private body and
  unrelated owner value, actual Build/Run and source-offline replay,
  grouped inverse and redo. The global 64 target/basis cap is unchanged.
  Newly authored owner fields/parent/module in the same group remain open.

- `native-inner-flow` (functions): actual existing zero-input void
  synchronous root leaf converted to a native retained-code inner graph
  with original outer ID/edges, qualified separately editable child and
  exact preserved original record. Target-only closed draft rebuttal,
  one three-target frame, read-only original while wrapped, source-offline
  Build/Run, restart, grouped inverse/redo and stale refusal after child
  body change. Broader retained-code contexts and pre-Confirm preview open.

- `native-public-return` (functions): real declared native public
  execution branches and explicit existing root return selection
  (failure/success/none), stable display labels and ordinary return data,
  same-target rebuttal, invalid branch refusal, source-offline restart
  and Undo. Actual native IExecutionInvoke output 13/7/0 and ordinary
  IInvoke result 17. No new public declaration migration.
- `native-async-node-edit` (functions): direct ordinary zero-input void
  leaf in an already native async root, explicit selected Task transition
  with user C# body and definition reapplication. Target-only rebuttal,
  wrong source hash refusal, one two-target frame, native await order,
  source-offline restart and exact grouped Undo/redo. No whole-function
  conversion, arbitrary await inference or connected completion demotion.

- `captured-information-returns` (data): exact captured same-Information
  connected common C# long/double and native Kind return changes, including
  all exact consuming authored bodies, named import/provider contracts, and
  preserved out bindings. Wrong nominal identity and old return consumer
  refused; closed peer draft target-only rebuttal, one grouped receipt,
  independent data, source-offline restart and native Build/Run. The
  actual Kind CLR identities differ even with the same member shape.
  Unproved arbitrary C# and graph consumers are not migrated.
- `captured-blueprint-wrapper` (workspace): actual captured ordinary
  native Methods After with exact registered callee and one adjacent
  authored frame. Explicit After/helper/frame source, contract and
  frame hash checks, reader restriction, closed peer draft rebuttal,
  one two-target receipt, independent data, source-offline Build/Run,
  grouped Undo/redo and later independent frame edit refusing stale
  inverse. No opaque call ABI migration or automatic body conversion.
- `native-nested-ref-flow` (functions): captured native Switch-profile
  existing private frame, retained ordinary int-returning ref/out leaf
  wrapped again with exact caller storage and native return export.
  Separate variables and same-variable aliases tested through real CLR
  Build/Run before/after/Undo/redo, nested child source edits,
  target-only closed peer rebuttal, one three-target receipt, source
  offline replay and stale inverse refusal. No receiver-context or
  selector conversion, raw source-file writes or inferred binding.
- `native-root-async` (functions): exact directly owned captured
  standalone root int contract, explicit completion ID and selected
  Task body in one feature/graph/body receipt. Captured actual
  synchronous caller blocks transition; target-only closed peer
  rebuttal, invalid completion refusal, approved actual awaited CLR
  Build/Run, source-offline replay, grouped exact inverse/redo.
  No implicit caller conversion, arbitrary source inference or
  connected completion adaptation.
- `native-root-public` (functions): captured native public exit graph
  and sole exact existing direct ordinary/IExecutionInvoke C# consumer.
  Explicit new stable branch and return selection, retained branch
  identity/value and ordinary data, target-only closed consumer
  rebuttal, wrong old member value refusal, one two-target receipt,
  source-offline replay and grouped inverse/redo. Actual CLR branch
  7/21/7/21 and ordinary data 17. Unknown/multiple consumers and
  ordinary-to-public initial declaration conversion are not migrated.

- `private-owner-wide-structure` (data): two native private copy
  markers plus a new owner-private primitive long field, compatible
  same-schema local parent and one direct Module in a single confirmed
  journal receipt. Closed peer draft target-only rebuttal, reader
  write refusal, invalid final copy version rejects entire candidate,
  exact field/slot/parent projection, independent parent/owner/body
  edits, source-offline restart and explicit native Build/Run,
  grouped exact Undo and redo, later long edit and stale inverse
  refusal. Values above JS safe integer precision remain exact.
  Original bytes unchanged; Linux ordinary Save trace excludes source
  access/compiler. Multiple new definitions/modules and arbitrary
  parent/ABI migrations are outside the verified scope.

### Semantic entry recommendations and contextual Functions

`--section=semantic-entry-points` in the workspace group opens an approved
real-format fixture in project Home and joins another Chromium participant.
The owner selects a child and an unrelated object, calls an inherited
Function, accepts the unique top-level Information binding and explicitly
binds a different schema inside a compound argument. The native independent
invocation must read confirmed 6 and 3 even with an unsaved local 90371.
Checks include child opt-out, wrong provider owner, wrong nominal type,
unselected ID, and denial of participant access to the owner menu.

The same fixture checks the exact Function signature on an explicit
WorkerTasks dispatch, the native parent edge and a second independent
entry, a real non-recommended proposal target, a task without recommendations,
stale selection and implementation-ID refusal. Recommendations cannot
become Worker presence or a project commit. No external model is contacted.
The scenario uses the existing deterministic Helper sidecar. Existing
`worker-scalar-proposal` covers human Review, peer veto, group commit and
direct Save independently. This addition brings the list to 207 functional
sections plus performance. The older 206-result receipt is kept separately.

### Composed opening View and native runtime provider

The extended `composite-views` section includes the opening layout in a
real peer rebuttal and a confirmed title, ordering and layout edit. Undo,
offline replay and materialization preserve the independent child values.
An existing personal layout wins on reload. Another fresh workspace
receives the new opening instance.

The extended `module-renderer` section uses a registered custom pack and
an imported composition explicitly providing both layout Functions. A
second composition, created through the editor, selects a Module and an
opening grid without creating runtime overrides. A half-pair is excluded
from composition authoring and the explicit provider role is locked.
The Home test checks two same-View instances, one startup and one menu,
and edits through both. With the approved ElementView bundle configured,
the test prepares or verifies the exact custom BrowserWasm bundle and
requires its reversed geometry in real opaque frames. The same pack's
scoped Grid import must return row positions 20 and 0 in the separately
approved native executable.

Home captures revision 5 at 51. The private input 52 is then saved as
revision 6 and edited again to 53 before approval. The first Run must
print 51 while the editor keeps 52 and 53. After stopping the host,
withdrawing the custom browser bundle and moving the fixture source
offline, the native Build/Run must print 52. The browser uses its
fallback layout. Ordinary opening and Save are audited on Linux for
project source, compiler and project DLL access. The existing standalone
Module checks still cover wrong digest refusal, local close, rebind,
target-only proposals and independent renderer lifetimes.

### Optional mesh attachment and picture output

`rig-mesh-attachment` joins the existing `resources` group. The cumulative
list now has 208 functional sections and the separate performance section.
This addition has its own focused evidence.

The local Home fixture reuses the original rig-lab project, adds the
MeshAuthoring, ProjectResources and FileStream dependencies and imports
an asymmetric tetrahedron. The tool refuses anonymous enumeration,
a material-library directive, a wrong asset hash, a missing joint and
a stale Rig version. It compares the attachment origin with the sampled
joint, checks changing world vertices at three times and compares two
independently sampled planes. The fixed camera clips the last pose, so
PNG staging must remain disabled until the user reframes the sample.
The test compares four canvas modes, examines the world OBJ draft,
checks transparent and solid PNG pixels, and explicitly confirms both
copies. The ordinary Render Save references the PNG on the Open track.
The test checks the project's single commit and Linux source/compiler
trace, then moves the disposable source tree offline.

On restart the test reads the confirmed KeyPose picture, approves a
separate Build/Run with resource revision 4 and project revision 1,
and compares three native frame geometries and decoded pixel hashes.
The regular `rig-picture-timeline` case verifies the tool stays unavailable
without the pack, including the project using pictures without a Rig.

### Part hierarchy and shared motion

The `resources` group also includes `rig-part-hierarchy`. The list contains
209 functional sections plus performance. This case exercises the Home
owner UI with two managed OBJ copies, two named Parts, a parent change
and three independent rigid layers. The test changes only one layer's
appearance and checks both the binding IDs and unaffected vertices.
It explicitly selects the moving Open Action, checks three distinct
orthographic raster outputs at one pose, stages a top PNG, and checks
the combined OBJ face indices after restart with the source offline.

The test checks invalid drafts, reference protection and trace isolation
during ordinary Save. The separate approved CLR program loads the two
exact managed assets, assembles the confirmed document at zero, half
and one second and compares each complete result to Chromium. Neither
staging operation is a resource commit. The existing picture-only and
single-attachment tests remain separate.

### Promotion, inverse history and synchronized Motion output

The existing `rig-part-hierarchy` case now also selects a computed Open
pose at 0.35 seconds and verifies an exact per-joint local copy. It
checks the new consecutive delta endpoints and compares world matrices
at 0.15, 0.35 and 0.75 seconds to an absolute tolerance of 0.00002 for
the native single-precision rotations. It verifies no draft transmission,
the ordinary proposal payload, Linux Save isolation, insertion Undo,
stale-frame refusal, reapplication and direct editing of the inserted
key. A restart with the source offline exercises edit Undo and reapply.

Four confirmed samples supply both the rotatable 3D player and a
1280 × 220 PNG strip. Chromium verifies frame differences and staging.
A separately approved CLR process uses ProjectResources and
RenderAuthoring to load and decode the confirmed strip, then compares
the four ordered pixel hashes and all native assembled meshes with the
browser. The disposable consumer explicitly supplies the same times.
The PNG file does not embed a Motion or a timing manifest.

`rig-picture-timeline` exercises refusal to split a motion with an
exactly mapped picture track. It also checks the separate picture-only
workflow without RigMotion or MeshAuthoring. The two sections remain
part of the existing resources group.

### Desktop game window after export

`--section=mesh-play` also approves an export of the last confirmed
motion and checks the player, input route and game-only inventory.
On Linux retain stdout from this focused run and keep the trusted
evidence directory until the following optional check has completed.
Use a dedicated, otherwise unused X11 server without window decorations.
Provide .NET 10 on PATH, SDL2, Pillow, xwininfo, xprop, libX11 and libXtst.

```sh
python3 tools/verify_exported_game.py mesh-play.log --isolated-display "$TEST_DISPLAY"
```

The check launches the exported folder from a different working directory
after Home exits. It verifies the window owner, exercises Enter and a
pointer click, compares start and end RGBA hashes to Play, requires
intermediate frames and sends a normal window close. This check uses
dummy audio and does not verify a physical display or Windows execution.

### Focused Helper and local participant checks

Use the existing `--section=<name>` NativeAcceptance entry point.

| Section | Assertions |
|---|---|
| helper-workspace | Navigate from an actual Worker dot to its field, close and revisit a dirty field, retain input after cancellation, open the waiting result for Review, switch projects and check unread chat. |
| local-supervision | During replacement only the temporary supervisor shows the live Worker. The original team and exact Worker remain identifiable. Completion removes the dot and retains the task. Verify prior epoch refusal, handoff, restart and independent direct Save. |
| worker-scalar-proposal | Two independent assigned fields on one card open one owner Review. Closed peer drafts can rebut or consent. Check atomic receipt, selectable subset, no guest Helper projection and no self-review on direct Save. |
| worker-source-graph | Distinguish one compound target from its captured dependencies including virtual icons. Check Review, stale dependency refusal, closed peer rebuttal and confirmed function projection. |
| semantic-entry-points | Finder recommendations remain independent of the actual assignment and carry no extra grant. |
| local-participants | Creator proof, one-use invitations, scoped observer isolation, full guest live chat, role transition and revocation clear chat while local edits remain. |
| local-chat-transport | Loopback TLS only. Host archive and attachment bytes survive restart. Previous guest sessions grant no history or attachment access. |

## Short Windows collaboration check

From the repository root in PowerShell, with .NET 10 and an installed
Edge or Chrome, run only these two sections. Each prints its own
evidence directory and should end with `COMPLETE: 1 PASS`.

```powershell
foreach ($section in 'local-participants','local-chat-transport') {
    dotnet run --project headless-core/NativeAcceptance -c Release -- "--section=$section"
    if ($LASTEXITCODE -ne 0) { throw "Failed $section" }
}
```

Both use disposable projects and loopback endpoints. The TLS test
pins the generated fixture certificate in the isolated client. It
does not change system trust, firewall settings or interface bindings
outside loopback. Reconnect here interrupts a browser poll and checks
the subsequent server receipt. It does not simulate physical link loss.

For the two-device gate see **Explicit private-LAN TLS participant
listener** in [LocalWebProbe](../LocalWebProbe/README.md). Use an
already authorized private subnet and an existing trusted host
certificate. Verify the actual NIC and IP SAN, client trust without
the fixture pin, subnet reachability, separate-device overlapping
and disjoint edits, link loss, lease expiry, reconnect, revocation
and host restart. Stop on certificate or network setup failure.
The test flags for optional loopback-only tools do not establish
their availability on a non-loopback client.

#### Explicit Main Helper planning scopes

Run from the repository root with the existing .NET 10 browser harness.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=worker-source-graph
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=worker-scalar-proposal
```

The first section additionally checks an inspected common Blueprint cell,
stale source and graph identity refusals, chief assignment, return to the
parked nested draft and durable ready cancellation. The second verifies a
single confirmed scalar in an unbound native ExactlyYogi receipt while a
different local draft stays in the editor. Neither requires a live Agent.

### Explicit selected Information references

Run `dotnet run --project headless-core/NativeAcceptance -c Release -- --section=selected-references` from the repository root. The workspace group includes it.

The Chromium test uses the actual Home, Finder, context controls, console
approval, native ObjectModel pack and local supervision. One Function accepts
three references to one nominal Information definition and an ordinary value
of the same definition. The first two inputs select the same owner and
supplier. The third selects a different object. Actual CLR identity comparison
must be true and false respectively, and the value argument must be 999 while
the private edit remains 90517. The fixture's approved suppliers provide
their own runtime state. The editor does not initialize it from the selection.
Missing selection, value substitution, changed provider and changed type are
refused. A registered supplier returning a different owner of the right type
must fail at the owner check before consumer invocation. The selected
object's Worker recommendation must match the selected Function document
and expose no source, private edit or grant. The journal remains empty.
Adjacent sections cover unregistered references, role boundaries,
inherited by-value binding and separate value-only experiments.

#### One assigned cell through Worker implementation and acceptance

`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=worker-node-implementation`

This section in the helpers group uses two Chromium clients. It checks
direct Save without Worker origin, wrong-cell and assignment hash refusal,
same-Task consent and Review, preservation of another graph's draft and
closed-peer rebuttal and retry. A receipt alone and a pending compile job
both fail verification. Host-approved portable independent compilation
and explicit owner acceptance retain the compiler hashes through restart.
A separate approved project Build/Run checks the actual returned value.
On Linux the Home trace covers the interval from direct Save through
confirmed Worker adoption before the explicit compiler job.

### Object policy and explicit final Build/Run

`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=mod-policy`

Uses a generated native project and disposable stores. The first store
exercises a reader, an unmanaged dependency and two writers with a
target-only proposal, rebuttal, retained draft, retry and confirmed
notification. The second goes through Home and the real host console
approval seam. It inspects the linked catalog on disk for each job.

| Revision | Operation | Mods | Expected local flags |
| --- | --- | --- | --- |
| 0 | Build with an unsaved checkbox | enabled | Base only |
| 2 | Run after two ordinary saves | disabled | Anchorone only |
| 2 | Build the same revision | enabled | Anchorone only |
| 2 | Restart with the source directory offline and Run | enabled | Anchorone only |

Child keeps its parent edge and no implicit grant. Both equally linked
anchor objects remain visible in all four artifacts. On traced Linux
runs the two direct Saves also exclude child process launch, source,
project DLL and pack-cache access. No external mods are loaded.

### Assigned Blueprint cell and selected human declarations

`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=worker-node-support`

The helpers section uses a disposable admitted project and two Chromium
clients. The host saves 31 directly. The function initially returns the
constant 7. The human selects a draft binding to the assigned producer and
a draft function return caption alongside the local Worker's 32. Another
graph's parked text must stay out of the Task and journal. Wrong, partial
and stale support selections must fail. A closed peer's return-caption
draft rebuts the whole proposal, then approves a retry. The notice carries
target identities and versions only. The test inspects the exact three
changes, human provenance and the existing separate independent compiler
approval. Restart and explicit Build/Run must produce 32. After a later
human save in a sibling graph, the history button must restore all three
targets in one inverse, reject a stale repeat and leave the sibling's 41
intact. Build/Run must then produce 7 and 41. Source bytes stay unchanged.
The Linux Home trace checks the ordinary Save interval separately from
the approved compiler job. This section uses the deterministic local
sidecar and never starts a live provider.

### Physical desktop export comparison

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=fixed-runtime-export
```

The Home browser exports one confirmed revision twice. It checks the
approval, leaves an unsaved code edit pending, closes Home and moves the
original source offline. It inspects PE type definitions, references and
embedded resources, compares the logical linkage and runs both relocated
packages. It moves the fixed copy's public catalog aside before execution.
A separate portable export checks the common provider and rejects a wrong
source approval. Use `--section=mod-policy` for the distinct editor flags.
Neither scenario loads an additional runtime mod.
