# Confectory GUI-independent core prototype

The independent .NET 10 Core and ConsoleDemo are an experimental core and
console consumer with no project references outside this directory. The optional
LegacyFormat adapter reuses the repository's GUI-independent declaration parser
and metadata resolver. Neither route references the existing editor. The original standalone prototype remains preserved separately.
See [requirement coverage](REQUIREMENTS.md) before treating this as a
replacement for the existing build core.

## Architecture

| Project | Responsibility | References |
| --- | --- | --- |
| Contracts | Typed invocation and read-only instance data contract | .NET |
| Core | Project data, declarations, explicit composition, compilation and execution | Contracts |
| ExamplePack | Independent precompiled sample behavior | Contracts |
| ConsoleDemo | External consumer, command-line adapter and smoke tests | Core, ExamplePack |

The fixed initial function contract is `long Invoke(IReadOnlyData data, long argument)`.
The composed route distinguishes the stable namespace-qualified function ID,
provider ID, selected target, immutable compiled artifact ID and instance ID.
A single implementation can receive separate data snapshots from multiple
instances. Generated nominal information structs, kind enums and module
interfaces have identities derived from their declaration IDs.
Core exposes an ordinary public C# API suitable for a future host adapter.

## Build and verify

From this directory, with an existing .NET 10 SDK:

```text
dotnet build ConsoleDemo/ConsoleDemo.csproj -c Release
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll smoke
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll composition-smoke
```

The smoke commands each create a new disposable local project. To choose a
directory, pass a new or empty directory as the next argument. They refuse
to replace existing populated directories. No NuGet packages are required.

## Compose and execute from the CLI

The commands below use the supplied pack and project selection JSON and C# file.
These are the prototype's own JSON declarations. For existing project formats, use the separate [LegacyFormat adapter](LEGACY_FORMAT.md).

```text
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll pack ./demo Samples/pack.json
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll declare-function ./demo Cli.Demo::Increment
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll declare-provider ./demo Cli.Demo::Body Cli.Demo::Increment
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll body ./demo Cli.Demo::Body common Samples/Calculate.cs
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll selection ./demo Samples/selection.json
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll field ./demo Count Int64 0
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll instance ./demo A
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll value ./demo A Count 7
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll compile-link ./demo Cli.Demo::Increment portable
```

From the compile result, copy `Artifact.Id` into ARTIFACT_ID below. Execution
returns 8. The catalog describes the exact compiled linkage.

```text
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll run-entry ./demo portable ARTIFACT_ID A 1
dotnet ConsoleDemo/bin/Release/net10.0/ConsoleDemo.dll catalog ./demo ARTIFACT_ID
```

A subsequent value edit changes only persisted data; the same artifact
can execute against that new value. Saving a changed C# body similarly
writes source only. Compile explicitly when the new body should become an
available artifact, then pass the desired artifact ID to Run. Failed
compilation leaves the previously successful receipt available. The
`latest-link` command queries a function and target's most recent successful
compile without loading an artifact. Explicit historical artifact execution
is also supported.

Additional local data commands are `owned-field PROJECT INSTANCE NAME TYPE JSON`
and `value PROJECT INSTANCE NAME JSON`. For instance-private fields, two
instances may use the same field name with different types. Field creation and
initial value are one saved mutation. The original flat smoke route also
supports `source`, `compile`, `latest` and `execute` commands without a composed
pack selection.

## Persistence and limits

- Save uses a single project-local JSON snapshot, a single-writer file lease,
  expected revisions, same-directory temporary file, disk flush and replacement.
  Data, declarations and authored source are saved independently of compilation.
- CompileLink selects an explicit provider and target body; it falls back to
  common when the target body is absent. It validates explicit direct pack
  dependencies and selected versions. The supported selected nominal closure
  is generated and compiled into separate contract DLLs per owning pack.
  A function-specific interface extends the fixed invocation contract.
- Exact compiler fingerprint, generated ABI source, selected body bytes,
  dependency contract keys and assembly hashes bind reuse. Compilation writes
  immutable implementation and contract bytes and records their receipt after
  success. Explicit Run checks hashes and loads through collectible contexts.
- The prototype's contract packing is per selected invocation closure, and its
  implementation compilation unit is one provider. Full selected implementation
  pack aggregation, shared general function signatures, full existing-format
  authoring and generated reference DLLs are still pending.
- Execution accepts trusted C# sources. Assembly load contexts are not a
  security sandbox. The core library includes no runtime mod loader, GUI,
  web server, AI or network adapter; the synthetic loopback probe is separate. External concurrent editors, power-loss crash
  durability, large-scale data performance and Windows execution have not been
  verified. The persistence implementation rewrites the small JSON snapshot.

The original compile seam was selectively adapted from
`targets/dotnet/Program.cs` at e1a1fa48: SDK discovery, toolchain byte fingerprint,
ordered compiler references and sources, C#12 deterministic/nullable/warnings
flags, response-file escaping, explicit compiler process and diagnostics.
The old build/link/package process, Editor Save/Review and native hosts are
not used by the new core or compatibility adapter. The optional adapter
references the existing GUI-independent `src/Confectory.Core` assembly to use
its actual parser, registry and metadata validator.

For the complete legacy-plus-independent acceptance paths on a separate
clean checkout, with an existing .NET 10 SDK:

```text
CONFECTORY_DOTNET=/absolute/path/to/dotnet python probes/headless_acceptance.py REPO_PATH NEW_EVIDENCE_DIRECTORY
```

This builds LegacyDemo, ConsoleDemo and the original .NET target, then
runs all synthetic headless smoke paths (including staged object creation,
direct source saves and explicit final/Blueprint Build). It requires a
clean tracked checkout and leaves tracked source unchanged. The separate
[creation recovery boundary](LEGACY_FORMAT.md#why-in-place-creation-remains-deferred)
probe explains why in-place creation is not yet supported.

The separately runnable [local web proof](LocalWebProbe/README.md) uses the
loaded legacy registry in a synthetic loopback adapter. The core itself
remains GUI/network independent.

### Local UIOrder authoring and independent BrowserWasm export

For a host-approved integrated project using the optional
`Confectory.UIOrder::PanelLayout` / `ControlLayout` schemas, select the
objects in Finder and open **UIOrder 배치**. Drag their rectangles or edit
their explicit position/size/order fields and typed Action association.
The projected values are the same browser-local drafts as the normal
object windows. Save applies the selected dirty targets together through
the ordinary confirmed journal; the matching group Undo applies only
while its exact basis remains valid. This is an authoring geometry
preview, not a native renderer or a general event interpreter.

For a browser-runtime project, the host selects a source manifest
containing an exact local registration of the repository's
`Confectory.Build.BrowserWasm` pack and
`target browser Confectory.Build.BrowserWasm::Platform;` (alongside the
existing approved .NET target registration). The BrowserWasm target
declarations, embedded compiler/target tool and generic platform assets
are bound to the admission approval. In Home, with the explicit
owner-only runtime export directory configured, choose **browser** and
**BrowserWasm Export**. The host approves the exact project and resource
revision in the existing console workflow. This produces a new static
directory with `index.html`, `_framework/`, asset files and hash receipt;
no editor backend, automatic process launch, Python launcher, or site
publication is required. Serve it on a local static origin, not
`file://`. Existing .NET and WASM SDK/workload must already be installed;
the explicit export uses no NuGet source and fails if the required local
inputs are missing. Browser-specific C# bodies captured at admission are
read-only in this slice; existing common authored-body edits are still
revision-bound. Native Build/Run, Stage and Scene modes are deliberately
not overloaded with a browser command.

Focused native C# checks, using the same existing acceptance entry point:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=ui-order-layout
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=browser-runtime-export
```

The second section needs the already installed .NET 10 WASM workload; the
full/group suite skips that optional section if absent. It uses an owned
loopback static test origin, not an editor server or Internet service.

### Finder confirmed-content search, private workspace memo, and local MCP Review

In the integrated Finder, switch from name search to **확정 내용** and
submit a query. Results contain bounded snippets of readable confirmed
fields (including permitted authored bodies), not unsaved browser drafts.
Results are revision-bound and paginated; a confirmed delta invalidates
a previous result page. The query uses the already admitted semantic
catalog and journal state, not a fresh scan of original project files.

The workspace memo panel uses the existing local rich-text notes module.
Its tabs, titles, formatting and documents persist in browser-local
storage scoped by project and participant. Another tab with the same
identity is read-only while the writer holds its local Web Lock. Different
participants have separate memos. Closing a panel or searching never
publishes a memo or edits the project. Private notes are not the shared
managed project documents, are not included in project exports, and
remain subject to browser profile storage/clearing.

For the optional local MCP bridge, the host's existing Home catalog can
specify `mcpInstances` as a private absolute directory disjoint from the
project and its managed store. The same-user local adapter is the
repository's existing standard MCP stdio executable:

```powershell
dotnet build targets/mcp-host/Confectory.Mcp.csproj -c Release
dotnet targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll --instances <host-selected-private-directory>
```

The adapter discovers the local engine but does not obtain project
access merely by connecting. The enrolled project owner explicitly
grants one project scope in the Home MCP panel; read-only is the default,
and staging requires a separate writable grant. Grants expire after
15 minutes and can be revoked; they and pending proposals are not
restored on server restart. Access is restricted by the host owner
identity, exact scope/project IDs, private same-user IPC, and the
existing admitted semantic permissions. No live model/account
connection is needed, and this is not an Internet-facing endpoint.
Same-account processes are within the local host trust boundary.
Abrupt process termination may leave an obsolete discovery descriptor;
the existing adapter ignores nonresponding instances. Normal shutdown
removes its owned descriptor.

The bounded proposal path accepts typed existing scalar fields (single
or a group of 2–8 independent changes), eligible existing metadata and
relationship edits, the verified literal integer function-body recipe
with public projection, and native compound-cell removal with its
dependency group. A stage request never commits or compiles. In Home
the owner opens a readable Review with names, fields, before/after,
source projection/detail and required dependency groups. Approval uses
the existing Worker review and target-only client conflict negotiation;
the proposal cannot approve itself, nor bypass a peer rebuttal or stale
revision. Ordinary human Save remains a direct Save without Review.
The optional native structure extension uses five additional scoped
proposal tools. They take the exact confirmed project `revision` from
`workspace_list` (plus the existing `scopeId` and `projectId`):

- `workspace_stage_declaration`: `kind` (`category` or `concept`),
  `name`, `description`, `group` for a category (concept/info/feature/module),
  optional existing `parent` with the native metadata-only ancestry proof.
  New declarations belong to ProjectPack; no arbitrary owner/path input.
- `workspace_stage_declaration_group`: `root`, `description`, `child`,
  `childDescription`. Creates a fresh ProjectPack concept-category,
  concept and native containment in exactly eight journal changes. Both
  namespace claims and the relationship must be approved together.
- `workspace_stage_object`: `schema`, `name`, `values`. The
  `workspace_inspect` response exposes `objectCreation` (the eligible
  schema identity, version, exact field types and the staging capability).
  Only existing confirmed ProjectPack schemas authored with the native
  schema/object pair workflow, with one to five int/string/bool fields,
  are eligible; all initial values must be supplied and type-correct.
  The schema-state revision is guarded through approval and commit.
- `workspace_stage_relation`: `source`, `destination`, `kind` (use/contain).
  Only a new eligible native relationship; stale endpoints and containment
  cycles are refused.
- `workspace_stage_group_removal`: `root`. Only one existing, proven
  dependency-closed native removal whose exact journal plan contains at
  most eight changes. No partial selection. The actual group can be
  restored through normal owner group Undo, not an automatic MCP action.

Each stage captures the native plan against confirmed data, never an
arbitrary externally supplied journal frame. Review presents the actual
semantic names, values and dependency closure. The existing owner/peer
target-only preflight and native atomic journal validation are applied
again before commit. Explicit closed-data-only projects can enroll their
creator with the same immutable local owner hash, but only when the host
has explicitly selected `closedDataOnly` and the admission receipt proves
the existing exact closed-data scope. This is needed for the proven
removal path; the default authored enrollment and source restrictions
are unchanged. It does not authorize compilation, remote access, or
automatic deletion without owner Review/peer decisions.

Arbitrary authored code, arbitrary mixed structure transactions,
creation of arbitrary schemas, unsupported object types, function/view declarations, external
pack editing, and unproved dependency migration remain unsupported by
these MCP tools.

Focused native acceptance:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=workspace-memos
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=local-mcp-review
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=local-mcp-structure
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=local-mcp-creation
```

### Focused restored Android source export and semantic pack transfer

For a project with the existing native registration
`target android Confectory.Build.DotNet::Portable;`, Home can select
**android → Android Source Export** when the host configured an export
root. Approve the exact confirmed revision and empty managed resource
snapshot in the existing host console. A fresh output contains the
actual compiled managed assemblies, Android project/manifest and
generated native app source, with a hash receipt. It is **not** an APK,
AAB or Android execution. This profile does not install an Android
SDK, sign, upload or run on devices. Ordinary Build/Run and nonempty
managed asset packaging are refused for this target.

With an explicitly approved management pack, the normal semantic
creation form's **팩 이전 묶음** field can name a Category's one direct
Concept child. Both must be newly authored local declarations with a
complete closed reference proof. Existing internal containment/use
and inbound ProjectPack use edges are retargeted together; reverse
pack dependencies and other unknown references are refused. The
destination Category exposes the original author's exact group Undo.
This does not migrate arbitrary typed schemas, code or public ABIs.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=android-source-export
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=pack-group-transfer
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=helper-workspace
```

### Captured typed declaration pack transfer

For a project explicitly admitted with managed authoring, open a
captured eligible Schema. The group controls offer **타입 참조 폐쇄 이전 팩 선택**
only for an admitted managed dependency with a complete positively
proven local typed component. Select a pack and preview the exact
Schema/Object/Information/Kind/Module member IDs. Confirm the group
through the existing collaboration proposal path. The server records
one confirmed frame; ordinary Save does not read the original files,
compile code or publish a package.

The new namespace-qualified declaration IDs are the current editor
identity; the original handles are retained internally for exact replay
and the inverse. Proven direct primitive, Kind and internal reference
fields can be edited from the current destination (one ordinary Save,
no duplicate value). A proposal binds the current ownership revision,
and reference selection is restricted to verified, type-compatible
members of that same moved component. The original namespace is
read-only while relocated. Closed destination drafts still participate
in local collision decisions, including before grouped Undo.

The **original author** can preview and confirm group Undo from either
the archived original or destination root Schema. Explicit Build and
Run use the selected confirmed revision and reconstruct actual native
registrations, typed values, inheritance and provider contracts. Undo
retains the latest confirmed field values, not the initial captured
bytes. Other proven direct captured scalar fields remain independently
editable. Unproved structural/source changes remain blocked until Undo.

Current scope: captured closed native type components and journal-created
root-owned compound/nominal/Module components with exact native references,
as well as primitive schema/object groups (including additional consumers
and exact shared field lifecycle before or during transfer), 2–16 members within the existing 64-target consent budget.
An inheritance edge may migrate only with its same-kind parent and
entire proven reference component. Unknown metadata, destination
collision, reverse pack dependency, external consumer, arbitrary source
or public ABI references still veto relocation. There is no automatic
type conversion. A moved isolated primitive schema supports add, rename, remove and restore
through the existing schema editor with the current ownership revision.
All consumer fields and the retained archive commit together; closed drafts
can rebut and Undo preserves latest values. Structural edits of compound/
nominal or externally consumed contracts, arbitrary provider/ABI migration
and general inherited override editing remain outside this slice.
```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=typed-pack-transfer
```

#### Native Blueprint property schema migration (bounded)

For a positively proven captured direct primitive schema with exact local
consumers and native ObjectModel graphs, the existing schema field editor
can add, rename, remove or restore archived fields. Renaming a live property
field updates its exact typed native binding and descriptor hash in the
same confirmed revision; deletion of a live referenced field is refused.
Dependent graph targets participate in ordinary target-only collaboration
(including closed-panel drafts). Native reconstruction uses the confirmed
contract and original authored records, not rewritten source files.
Unknown/opaque code, unapproved dependencies, inherited or compound/
nominal/reference contracts, and later unproved structural changes remain
outside this proof. Save does not compile; explicit Build/Run is separate.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=native-property-schema-migration
```

The native property migration also preserves an already-edited graph's
stable route targets and exact archived insertion/removal receipts.
Unrelated primitive field lifecycle may proceed after confirmed property
cell edits; changing a field named by a retained archive is refused.
Admitted direct mixed schemas retain their array, compound Information
(including inherited Information shape) and Kind contracts while the
primitive field lifecycle changes. Compound/nominal ABI changes and
direct schema ancestry or inherited-owner migration remain unsupported.
The explicit Builder selects graph-only native property types and links
their generated assemblies. Ordinary Save remains separate.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=native-property-mixed-schema
```

#### Reusable native typed packs

The explicit host source export preserves the selected managed pack and
its exact custom dependency closure, including native compound schema,
Kind, Module, reference data, inherited implementation declarations and
common Blueprint source/node records. Original native ObjectModel and
RuntimeBase dependencies appear as exact version and per-file SHA-256
requirements in the receipt, **not copied engine packs or executables**.
Native BaseUI is also supported with its exact transitive RuntimeBase
requirement. Each required native pack retains its manifest dependency
edge and per-file hash. Other profiles remain unadmitted. External property
Blueprints can be captured for inspection and explicit Build; they are
read-only, including in a managed pack. The exact native ObjectModel
source is required. Ordinary Save still has no compiler.

After explicitly registering the exported pack source and separately
selected native dependencies in a new project, use the existing host
project admission path, create its fresh managed store, and stop the
server. The following read-only verifier checks both the actual selected
package bytes and the new project's confirmed revision-zero capture
against the host-approved receipt digest. It does not install anything,
write a project, compile, or run code.

```powershell
dotnet LocalWebProbe.dll --verify-reusable-native-registration <CONSUMER_STORE> <CONSUMER_APPROVAL> <PACKAGE_DIRECTORY> <RECEIPT_SHA256>
```

Explicit Build/Run is separate and needs the consumer's own approval.
Automatic registration/installation and public publishing are not part
of this local native source profile. Direct external, exact-version
common/portable/windows/linux Blueprint variants may be captured and
exported as distinct native graph and node-source records, including
the existing async acyclic completion profile. A common fallback is
required. Variant-rich implementations are read-only in this editor;
property target variants, inherited target graph variants, other native
pack profiles and resource export remain outside this supported subset.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=reusable-async-pack-export
```

#### Local target Blueprint editing and reusable picture dependencies

Integrated admission also recognizes a locally owned, direct implementation
with independently authored common/portable/windows/linux Blueprint
variants. The common editor keeps its original implementation ID; other
targets use a derived local graph-scope ID, e.g.
`Project.App::StartBody#blueprint-windows`. This is a journal/editor
identity, not a new native declaration ID. The function document opens
the actual variant. Each scope retains its native graph/node definition
context, target-only overlap, serial/compound insertion, deletion and
group Undo. Shared implementation imports cannot be changed by one
variant. External registered variant graphs remain inspection/build
only; target-specific property and inherited graphs remain unadmitted.
This restoration does not add creation/removal of entire target graphs.

A reusable pack may reference exact managed PNG resources through its
existing directly authored native RenderDefinitionDocument, either
standalone or paired with a single reachable native RigDocument. The
existing native Compose contract verifies exact Rig identity, joint
references, Action meaning and ordered KeyPose tracks. Choose the
precise project and resource revisions on
the host. Export copies only referenced ID/hash-verified PNG bytes, not
the producer's resource journal, other files, native packs, or tools.
The receipt binds the dependency closure and asset IDs/hashes/sizes.
Ambiguous Rig identities, non-reachable sibling packs and opaque
resource references are refused, not inferred.

```powershell
dotnet LocalWebProbe.dll --export-reusable-native-pack-resources <STORE> <PROJECT_REVISION> <RESOURCE_REVISION> <APPROVAL> <SOURCE_APPROVAL_OR_DASH> <MANAGED_NAMESPACE> <NEW_DIRECTORY>
dotnet LocalWebProbe.dll --import-reusable-native-registration-resources <CONSUMER_STORE> <CONSUMER_APPROVAL> <PACKAGE_DIRECTORY> <RECEIPT_SHA256> <CONSUMER_RESOURCE_REVISION>
dotnet LocalWebProbe.dll --verify-reusable-native-registration-resources <CONSUMER_STORE> <CONSUMER_APPROVAL> <PACKAGE_DIRECTORY> <RECEIPT_SHA256> <CONSUMER_RESOURCE_REVISION>
```

First explicitly register the native source pack closure and exact native
requirements in a separately approved consumer at project revision zero;
open it through normal admission once, then stop its Home/server. The
new host-only import verifies the package receipt and registered source
bytes before creating or writing a resource ledger. All missing PNG
identities are committed in one resource journal frame, never renamed or
overwritten. An already present identical ID/hash/data is reused with
no write (its local layout/name is retained); a retired/different ID or
stale revision refuses the entire group. A group above the conservative
900 KiB serialized frame budget is refused rather than partially imported.
The producer's display name is included in new receipts; old receipts
without names import with ID-based names. The declaration journal and
source bytes do not change. A new grouped resource frame requires the
updated reader.

The verifier remains read-only. It refuses missing or changed consumer
resources, stale revisions and altered package bytes. Home capture
includes the exact registered pictures alongside confirmed local render
data and refuses Run/Build approval if required bytes are missing; the
editor can open before resource import. Confirmed registered references
cannot be deleted through the resource editor. Explicit Build/Run
remains separate. This is not yet automatic source registration into a
live edited project or a browser package picker.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=target-blueprint-variants
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=reusable-pack-pictures
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=reusable-rig-pack
```

#### Register a reusable package into an already edited local project

The existing Home operator console can register an exact reusable native
package closure at the current confirmed project revision. Configure a
host-selected package entry on the project in the Home catalog:

```json
"reusablePacks": [
  {"id":"bundle","root":"C:/local/approved/reusable-export","digest":"<exact receipt SHA256>"}
]
```

Open the project normally, then issue these console commands (replace
`project`, `bundle`, and `2` with the project ID, candidate ID and
current confirmed revision):

```text
inspect-reusable-pack project bundle 2
approve-reusable-pack project bundle 2 <returned approval>
```

The host reobserves exact package bytes after inspection, validates
all original registered native requirements, verifies the native
declaration/Blueprint graph closure in memory and commits one project
revision with both the immutable source and PNG resource copies. It
does not modify the original project or require a separate resource
journal write. Existing edits/private drafts and local assets remain
separate. New native packs and types appear as read-only imported
declarations; common Blueprint structure can be inspected and eligible
primitive-signature functions called in existing Blueprint graphs via
the same native Builder. Explicit Build/Run requires its own approval.
Registered assets appear as immutable resources; their ID/hash and
captured bytes are included in the approved runtime resource subset.

This is an integrated local Home owner scope (not creator-enrolled or
closed-data-only projects), one separately registered reusable closure,
with no replacement/unregister or edit-grant API. Existing registered
native/built-in requirements must already be exact. Existing namespace
or active/retired resource identity collision, stale inspection,
tampered package, unresolved native dependency, or oversized frame
(raw source/asset bytes up to 560 KiB and serialized receipt within 900
KiB) refuses the whole registration. No browser-selected host paths,
downloads, code execution, package compilation, or file writes to
source during inspection/save. Imported target-specific source records
remain native Build inputs; specialized read-only graph UI and broader
nominal cross-pack authoring remain separate extensions.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=live-reusable-pack
```

### Multiple live reusable registrations and explicit unregister

The same local Home host catalog may authorize several disjoint reusable
receipts; inspect and approve each at the current confirmed project
revision. Registration is still source-only; each exact receipt has its
own journal target and independent immutable bytes. Up to eight distinct
historical closure identities per project are admitted (each with the
previous frame and file budgets). Overlapping namespaces, native dependency
mismatches, or reused asset identities are refused, including identities
reserved by an earlier removal. The prior single-registration journal field
remains replayable.

For an active receipt, the owner can explicitly inspect and approve an
unregister operation (does not delete the original files or any exported
artifact):

```text
inspect-remove-reusable-pack <project-id> <receipt-sha256> <confirmed-revision>
approve-remove-reusable-pack <project-id> <receipt-sha256> <confirmed-revision> <inspection-approval>
```

This bounded unregister requires the existing closed-source proof for all
remaining captured inputs, no retained confirmed reference/resource use,
no pending negotiation, and only supported independent direct-value edits
and validated native call markers.
Opaque C#, retained call/Undo records, unknown structural edits and
uncertain references block the entire removal. It is not a blanket
package manager. A tombstone changes only the chosen receipt's active
membership; the historical bytes and semantic/resource identity remain
reserved. The host may re-register that same exact original receipt at
a later current revision (from the explicitly selected root and digest).
A different receipt cannot implicitly take over an old identity. There
is no source deletion or general version migration. Confirmed catalog,
call contract choices, resources and exact private Build materialization
follow active memberships; existing local drafts and earlier independent
runtime artifacts are not rewritten.

Imported Blueprint common and each declared target variant now use
the native function document and stable implementation scope ID
(`#blueprint-<target>` for specialized variants). They show the real
captured graph and are read-only. Native Builder target selection,
common fallback and explicit source approval are unchanged.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=reusable-pack-lifecycle
```

### Source packages, fresh reusable packs and UIOrder hierarchy

The ordinary Home launcher supports new, explicitly selected existing, and
resumed projects. For a fresh workspace, an optional empty reusable pack
is a native direct dependency, selected by the host rather than required
for everyday creation:

```powershell
.\headless-core\Start-LocalEditor.ps1 -NewWorkspace "C:\Work\NewWorkspace" -Name "MyProject" -ReusablePackNamespace "MyCompany.Shared"
```

The new pack is an explicitly managed native empty `pack.cpack` (version
0.1.0). Finder creation defaults to ProjectPack; choose the other pack
explicitly for eligible new declarations. Existing source and store paths
are never rewritten. Adding a fresh blank pack to an existing project is
currently supported **as a new independent restored source workspace**, not
by changing the original live workspace's admission.

Home's **소스 패키지 내보내기** button is separate from compiled runtime
Export. It requests the exact confirmed project and managed-resource
revision, with the existing host console approval. It creates a new
source-only directory under the host's configured disjoint
`sourceExportRoot` (prepared new/existing/restored launch catalogs enable
it); neither private drafts nor compiled DLLs are included. The result
path and SHA-256 digest are printed in the host receipt. Restore into a
new directory with:

```powershell
.\headless-core\Start-LocalEditor.ps1 -PackageRoot "C:\Work\ExportedPackage" -PackageDigest "<exact 64 lowercase hex digest>" -RestoreWorkspace "C:\Work\RestoredWorkspace"
```

Optionally add `-ReusablePackNamespace "MyCompany.NewLibrary"` when
restoring a new independent copy. This validates the original export
first, and no-overwrite rules continue to apply. Existing managed pack
scope is not implicitly granted to all dependencies in a restored copy.

In the UIOrder authoring preview, a selected panel now discovers its
confirmed native children; use **Refresh hierarchy** to retrieve current
authorized links. Displaying a child does not select it for Save. When
the exact registered 0.1.0 layout schema is available, use the new panel
or per-panel control buttons to create locally owned native objects with
the normal creation form. Panel and Action choices are validated against
native schema/function identity; the pack schema remains read-only.
Created controls use the existing shared local drafts and grouped
geometry/reference Save/Undo. Native runtime uses the same confirmed
objects with UIOrder Compose/Hit; no editor-specific renderer is
compiled during ordinary editing. Other external contracts, arbitrary
event ABIs and generic layout import are not enabled by this slice.

### Register a new managed pack in an open local project

In an eligible authored, integrated local-owner Home project, open the
project settings/Packs panel, enter a new non-engine namespace such as
`MyCompany.Shared`, and generate the exact host inspection command.
For example, with slot `project` at revision 12:

```text
inspect-managed-pack project MyCompany.Shared 12
```

Run that command in the existing **host console**, review its output,
then run the returned `approve-managed-pack project MyCompany.Shared 12
<exact approval>` command. Browser viewing/typing does not authorize
ownership. Stale revision, duplicate/case-colliding namespace, reserved
engine namespace, unexpected approval or locator collision is refused.
The confirmed journal receives one registration, not an original-file
rewrite; the empty native manifest and exact direct dependency appear in
the private reconstruction for explicit Build/Export.

Existing open declaration forms receive the confirmed owner choices
without dropping their drafts or changing ProjectPack's default. An
explicit alternate owner can create supported primitive Schema/Object,
Category/Concept, Kind, Information and existing eligible Module forms.
For functions the alternate-owner profile creates a native **unbound C#
common implementation or a directly editable Blueprint** with a fixed
primitive value-parameter contract. Both are registered in the chosen
owner, without automatically importing them into the ProjectPack entry.
Each editable Blueprint resolves calls with its own native manifest:
same-owner and exact-version direct dependencies only. Root registration
does not grant a managed pack access to its sibling, and transitive
dependencies are not automatically callable. The same owner-scoped rule
applies to displayed choices, submissions, replay and lowering.
The normal root function and Blueprint creation choices remain unchanged.

This is not a general live pack installer or a grant to rewrite an
existing read-only package. Pack deletion/transfer into newly registered
owners, arbitrary provider/contract migration, inherited implementation
editing and alternate-owner target-body creation require their own
dependency proof.
A pack is a load boundary: registration does not make all its elements
runtime roots. Exported native source contains confirmed declarations;
the existing Planner chooses the actual runtime closure. Use
`--section=live-managed-pack` for the local-owner workflow and
`--section=managed-blueprint-dependencies` for direct-vs-transitive
owner-scoped typed calls.

#### Managed native provider and target authoring

A newly inspected explicit managed-authoring approval records a managed
topology capability. Existing saved approvals without that capability
continue to replay their original graph/source scope; a data-only
managed selection is not upgraded. Eligible same-owner directly
registered native common and pre-existing Windows/Linux Blueprint
graphs can use the ordinary vertical-cell editor, including compound
edits and grouped Undo. Each target graph keeps its original native
scope identity and source ownership. A captured multi-variant
implementation still refuses new shared call imports without a proof
of compatibility across all its bodies.

The existing C# target-body operation also resolves exact managed owner
paths. Eligible captured implementations and newly created managed C#
or common Blueprint functions may add a Windows/Linux C# specialization,
remove it and restore its last confirmed source. Common remains the
fallback. No default provider or function contract is silently changed.

For a managed owner the function form also supports an explicit
**Module-scoped function and common C# provider**, with fixed primitive
value-parameter contracts. This creates a native abstract function
(no function-level default) and its own implementation together. The
ordinary Module default contract can reference this provider and a
compatible object can attach the Module. It is not exposed as a direct
Blueprint call. The native planner validates the Module relation and
explicit Build/Run selects the correct target body. New arbitrary scoped
providers for existing contracts, creating/removing native target graph
declarations, shared import migration across multiple Blueprint
variants and unproven cross-owner inheritance remain separate work.

Focused evidence entry points: `--section=managed-target-ownership`,
`--section=managed-packs`.

#### Home browsing and native composition creation

The local Home includes title/description search, symbol or normalized
local raster card icon selection, explicit hide/restore of live editors
and separate confirmed listing omission/restore. Search and open/hidden
window state remain local. Hiding retains the same editor, private
drafts and background jobs; omitting a listing does not unregister a
host-approved source or delete a file. Existing PNG receipts remain valid.

The native View creation form can also create a composed View with
a name, ordered active rendered child Views (one to eight), layout and
optional native Controls or exact approved custom Module. Select children
by their names; editing or reordering them uses one declaration draft,
while their projected data continues to share the ordinary canonical
object draft. A referenced leaf cannot disable its renderer or retire
until containment is removed. Ordinary Save does not compile/render new
pack code or request a self-review. Historical imported compositions with
already confirmed unavailable renderers still replay; changing their
live relationship requires validation, and exact Build approvals are not
relaxed. Arbitrary renderer ABI is not implemented. See the bounded
nested composition lifecycle below and `--section=home-browsing`,
`--section=view-composition-create` and `--section=module-renderer`.

Home favorite cards have a collapsible local group and actual manual
drag-before ordering, with a separately versioned shared-card order
when configured. Search does not alter the full order. The explicit
local-folder action requests the OS file manager on the approved host
root, never a browser path; missing/linked paths, locked projects,
guests and unavailable local desktops are refused.

The native composition editor accepts bounded nested child
compositions and independent local instances of the same composition.
Directly owned, dependency-proven roots can retire/restore while
preserving independently owned children. The exact admitted Module
role can be cleared or rebound. Canonical drafts, target-only peer
approval and explicit Build/Run remain unchanged.

For captured directly owned declarations, native presentation controls
edit the existing declaration icon metadata; for supported captured
owned Blueprint actions, they edit the native node icon (Set uses its
own stored output). Direct Module positional pin icons preserve the
native requirement contract. Presentation is a confirmed journal
delta, not a source write. Unsupported dynamic/copy/remap shapes and
arbitrary renderer ABI are not enabled. See the roadmap and
`--section=native-presentation-icons`, `--section=native-set-output-icon`,
`--section=view-nested-lifecycle` and `--section=home-favorite-order`.

New validated declarations and supported generated Blueprint action
cells now use the same native presentation receipts. Move preserves the
qualified action identity; the existing native copy planner carries the
confirmed icon to every new remapped descendant, independent thereafter.
Undo retires copied presentation targets without dropping the original
value. See `--section=dynamic-presentation`, `--section=managed-declarations`,
`--section=cross-private-copy` and `--section=branch-transfer`.

The native function document also separates human pin display labels
from actual C# parameter names, type/mode and fixed return identity.
Each direct argument and return label is a normal local draft/Save
target. The label reset restores the native name (return: 결과).
Only confirmed exact positional ABI labels are projected to an existing
Blueprint call card; native binding targets stay unchanged. Incompatible
or ambiguous labels fall back to native names, never rewrite the graph.
See `--section=function-pin-labels`.
