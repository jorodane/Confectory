# Local loaded-project web proof

LocalWebProbe is a loopback validation adapter with explicit sample and import modes. The default
creates a synthetic 400-object project and requires an empty directory.
The C# and Blueprint sample modes open an operator-selected disposable
copy and enable a fixed, explicit compile-and-run action for a separate
host credential.

From the repository root, using the existing .NET 10 SDK:

```sh
dotnet build headless-core/LocalWebProbe/LocalWebProbe.csproj -c Release
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll /tmp/new-confectory-fixture 8765
```

Open http://127.0.0.1:8765/ in two independent browser contexts. The server
prints distinct random test bearer credentials for writerA, writerB, reader
and limited. Paste a credential into the login field and connect. Open six
windows, claim an object with a writer, change Count and save. The other
authorized context receives the committed value without reloading the page.
Release the claim when done. Do not share these credentials or expose the port.

Save requires the Linux server implementation, including WSL with a Linux
.NET SDK and a disposable Linux filesystem fixture. Native Windows can
render the default sample but cannot persist these edits. The server
reports this as an unsupported Save instead of an internal error.
If the filesystem refuses Save, the probe retains the input and marks the
view uncertain until restart. For an unexpected HTTP 500, the host console
prints the fixed route template and exception type, without paths, request
values or credentials. Record that line and the OS/RID from the same
terminal's `dotnet --info` when reporting an issue.

## Native Windows Save acceptance candidate (unverified)

The ordinary Windows entry still returns the unsupported Save response.
Only the explicitly selected `--windows-save-test` mode enables the
experimental host-specific writer, restricted to a newly created flat
400-object synthetic fixture on a local fixed NTFS volume. Use a
non-existing directory with the required name prefix. Do not select an
existing project. From a native Windows PowerShell with the native .NET
10 SDK, from this candidate checkout:

```powershell
dotnet --info
dotnet build headless-core/LocalWebProbe/LocalWebProbe.csproj -c Release
$probe = 'headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll'
$fixture = Join-Path $env:TEMP ('confectory-win-test-' + [guid]::NewGuid().ToString('N'))
dotnet $probe --windows-save-test $fixture 8765
```

Use `http://127.0.0.1:8765/` in two browser profiles with the writer and
reader credentials. Connect, open six windows, claim Item0, change Count
from 0 to 7, Save, and check the reader and a new reader session. The
server prints the credentials locally; never paste them into a report.

For automated native acceptance with Python and Playwright already
installed, including an installed Chromium browser:

```powershell
python headless-core/probes/windows_web_save.py
python headless-core/probes/windows_web_save.py --failure external-change
python headless-core/probes/windows_web_save.py --failure read-only
```

The candidate shares the declaration parser, exact single-field candidate
verification, local ownership checks, final projection verification and
the existing HTTP/lease/delta path. Windows-specific observations use
handle identities, attributes, single-link checks, ACLs and exact bytes.
Ancestor directory handles exclude renames during the process lifetime;
source handles deny competing write access during Save. A same-volume
replacement uses File.Replace without ignoring metadata errors, retains a
backup and verifies the resulting file identity, ACL, bytes and reopened
declaration before acknowledging. Evidence is retained for inspection
(up to 32 successful writes). A cooperating exclusive server and
operator-controlled fresh fixture are required. An unrelated process
running as the same account may still change a pathname during the
replacement window, and this candidate does not claim a conditional
atomic compare-and-swap against such writers. Uncertain replacement
blocks further saves and preserves evidence. The original Linux direct
Save, managed import, compound recovery and fixed execution modes retain
their existing boundaries.

Native Windows execution, NTFS replacement/ACL behavior, power loss and
runtime compiler/DLL tracing on Windows have not been verified. This is
an acceptance candidate, not a default Windows storage implementation.

### Time one native Windows Save

The Windows user trial confirmed browser open, claim propagation, Save,
reader delta and a new reader session on the 400-object fixture. Save
confirmation took about six seconds. A later timed Save was 4586.866 ms,
with 4298.728 ms in the three registry constructions. File capture and
hashing were small in that sample. In the Windows test candidate, the
existing bounded exact-document memo now shares unchanged parsed
elements between the baseline and candidate within one Save. Candidate
bytes still come from the independently observed file facts, and full
semantic validation and an unmemoized final reopen remain mandatory.
The native timing improvement has not yet been measured.
The following opt-in diagnostic records just one numeric report per
`POST /api/save`. It does not change the checks or persistence.

```powershell
git switch work/current
git pull --ff-only origin work/current
dotnet build headless-core/LocalWebProbe -c Release
$env:CONFECTORY_SAVE_TIMING = '1'
$fixture = Join-Path $env:TEMP ('confectory-win-test-' + [guid]::NewGuid().ToString('N'))
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll --windows-save-test $fixture 8765
```

Open six windows as writerA, claim Item0, change Count from 0 to 7 and
click Save once. Return only the console line beginning `SAVE_TIMING`
(the separate READY line contains credentials). If desired, the browser
developer console expression `Math.round(probe.saveEnd-probe.saveStart)`
returns click-to-completion milliseconds without any project data.

The report contains HTTP status, parsed-document count, and fixed phase
names with milliseconds and invocation counts, including exact memo reuse count. `HttpTotal` covers
server middleware through response writing, `StateCall` includes the
state lock, `GateWait` isolates lock acquisition, and `Storage` includes
the full verified write. The three registry phases include parsing,
path resolution and snapshot construction. `RegistryConstruction` and
`ElementLoad` isolate registration and per-element loading; the nested
`LegacyPathResolve`, `DocumentPathResolve`, `DocumentParse`,
`DocumentMemo` and `SourceVerification` further distinguish explicit
resolution, decoding/parsing, memo access and the independent source
proof. Some path work inside the common registry is included in the
registration or element-load totals. `HashAndDigest` counts the
explicit snapshot and receipt hash/digest operations within those phases;
it does not cover all internal library hashing. Initial, pre-replacement
and post-replacement observations contain the file operations, with
`FileOpen`, `FileIdentity`, `FileRead`, `FileAcl`, `FileCapture` and
`FactCompare` reported separately. Staging/flush, replacement, replacement
evidence, semantic checks and view/delta publication are also timed.
These measurements overlap: do not sum parent and child phases. The
browser elapsed time includes client-side and network work beyond the
server interval. Linux default synthetic mode supports the same opt-in
HTTP/Storage report for comparison; Windows-specific fields are absent.

Official Windows API references:
[handle identity](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfileinformationbyhandle),
[sharing and reparse controls](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-createfilew),
[replacement and backup](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-replacefilew).

## Target-only collaboration proof (separate opt-in mode)

This Linux and native Windows loopback mode uses a synthetic schema and
a confirmed-delta journal. It starts with six objects. An optional
object count from 6 to 10000 exercises a larger inventory.

```sh
dotnet build headless-core/LocalWebProbe -c Release
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll --target-collaboration-test /tmp/new-target-collaboration-fixture 8765
```

Use a fresh, nonexistent directory. From native Windows PowerShell with
.NET 10 and a local fixed NTFS volume:

```powershell
dotnet build headless-core/LocalWebProbe -c Release
$fixture = Join-Path $env:TEMP ('confectory-target-' + [guid]::NewGuid().ToString('N'))
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll --target-collaboration-test $fixture 8765
```

Connect as writerA and writerB in separate browser profiles and open
the same object. Browsers retain a draft and its field revision
locally. Editing or restoring the original value sends no request.
Restoring the original value removes that field's pending edit.

Save first sends the target ID, field ID and base revision. All authorized
connected participants receive those identifiers, the proposal identifier
and the proposing participant, regardless of which panels they have opened.
Each writer uses a local dirty-object index, then exact affected target
matching. A nonoverlapping local draft set approves automatically. A dirty field presents
approval and rebuttal. Rebuttal preserves both drafts. A second
proposal for the same field returns an explicit conflict and keeps the
first proposal open for a decision. Approval of someone else's edit
preserves the local draft with its old revision. A later attempt to
submit it must resolve the stale revision. Independent fields can
advance separately.

The granted proposer submits the value with its proposal identifier.
The server checks the authorized session, target, current version
and field type. A commit appends the confirmed delta and global
revision, flushes the file and verifies the appended record before
publishing the value. An exact retry of a committed proposal returns
the recorded outcome without appending or broadcasting again.
The demo uses fixed test roles. Read-only viewers receive notices
and confirmed values. A joining or departing writer changes actual
negotiation membership and cancels affected pending proposals; local panel
opening/hiding never changes it. Idle sessions expire after 40 seconds and
proposals after 25 seconds. Drafts stay in browser memory if the connection fails.

Core `RevisionJournal` stores length-framed, checksummed transactions.
Each frame can group several changes under one revision. The core
validates the full group before appending and applies the full group
on replay. The web proof submits one field per proposal. The existing
composite-cell store still groups its graph and history independently.

Stop the server and use `--resume-target-collaboration-test DIRECTORY PORT
[OBJECTS]` with the same directory and initial object count. Restart
replays the confirmed records and discards an incomplete trailing frame.
A complete invalid frame blocks startup and preserves evidence. A
failed or uncertain append blocks subsequent saves until restart.
Proposals and credentials are process-local and are issued again after
restart.

The common journal appends and reads back only the frame being committed.
Startup replays history once. Normal Save uses no per-object file,
backup copy, full scan, compiler or project DLL. Linux uses a private
directory, writer lease and directory flush on creation. Windows uses
a protected NTFS directory ACL and a writer handle that excludes other
writers. Both assume an operator-controlled private store. Power-loss,
same-account tampering, automatic migration and snapshot compaction are
outside this proof. Earlier field-file fixtures remain separate.
Native Windows runtime verification remains pending.

The historical `probes/target_collaboration.py` harness exercised the
previous panel-subscription protocol. It is retained as historical evidence,
not the current supported test command. The .NET NativeAcceptance runner
covers the current protocol and explicit cache/reconnect checks:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release
```

## Declaration-only project overlay

The Linux and native Windows source adapters can freeze a selected local
Confectory project into a new private journal store. Use a fresh store outside the
source root. The source remains read-only during admission.

```sh
dotnet build headless-core/LocalWebProbe -c Release
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll \
  --project-overlay-test /path/to/source /path/to/source/project.cproj /tmp/new-project-overlay 8765
```

Connect as writerA or writerB and open an object. The browser identifies
the overlay and displays fields from the verified schema. Existing
single int, string and bool values on locally owned objects without
inheriting objects are editable if the datum itself is local. Registered
pack values, inherited values and ancestor object values are read-only.
References, arrays, executable declarations and unsupported scalar kinds
are outside this slice. Edits to string values are limited to 1,024
characters. The fixed reader and limited credentials cannot write.

The store holds the projected baseline and confirmed delta journal. The
journal header binds the exact baseline bytes, and Save verifies the
baseline file identity and metadata without reading its contents again.
Drafts and negotiation follow the target-only protocol above. Conflicts
are resolved before submitted values are appended. Source files are
observed during admission only. Later changes to the original do not
enter the frozen baseline.

```sh
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll \
  --resume-project-overlay-test /tmp/new-project-overlay 8765
```

Restart reads the stored baseline and replays the journal, even when the
source is offline. This view applies only in the overlay browser. Ordinary
project reads and builds use original files. Existing projects and
stores stay outside automatic conversion. Export, build consumption and
composite-cell transactions require additional adapters. Linux and Windows use the same declaration and field admission rules.
Linux checks source identity and bytes at admission. Windows requires
local fixed NTFS and locally owned ordinary files and holds read handles
that deny writes and deletion during admission. Both reject linked
source declarations and directories and check the admitted files again
before releasing the snapshot. The Windows store retains a private,
write-denying baseline handle during the session.

Run Linux Chromium acceptance with an actual-format fixture:

```sh
CONFECTORY_DOTNET=/path/to/dotnet python tests/run_isolated_browser_test.py -- \
  python headless-core/probes/project_overlay.py /tmp/new-overlay-evidence
```

On native Windows with .NET 10, use the same options in PowerShell:

```powershell
dotnet build headless-core/LocalWebProbe -c Release
$source = 'C:\path\to\declarations'
$fixture = Join-Path $env:TEMP ('confectory-overlay-' + [guid]::NewGuid().ToString('N'))
$probe = 'headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll'
dotnet $probe --project-overlay-test $source (Join-Path $source 'project.cproj') $fixture 8765
# After stopping that server
dotnet $probe --resume-project-overlay-test $fixture 8765
```

The browser suite is also runnable on native Windows with Python,
Playwright and Chromium installed:

```powershell
$env:CONFECTORY_DOTNET = (Get-Command dotnet).Source
$evidence = Join-Path $env:TEMP ('overlay-evidence-' + [guid]::NewGuid().ToString('N'))
python headless-core/probes/project_overlay.py $evidence
```

It covers a real-format synthetic fixture including junction and hard-link
refusals, competing write handles, collaboration and restart with the source
offline. Native Windows runtime verification has not been completed.


## Boundary

- The server opens one loaded registry. Initial bootstrap contains only
  authorized schema definitions/versions and object identifiers. Window reads
  share the schema and obtain permitted values, object version and occupancy.
  Schema visibility, object read and write are distinct server-side grants.
- Save sends object, field, value and base object version; it requires an
  appropriate claim. The existing authoritative SaveData implementation still
  performs its physical and semantic checks. A delta is queued only after
  accepted persistence and view publication. Failed/stale saves retain input.
  The proof supports the synthetic public schema's Count and Name; the screen
  exercises Count. No implicit schema or registration changes.
- Each principal has its own filtered 128-event bounded cursor stream. The
  bootstrap cursor predates object reads, so a commit between read and first
  subscription is replayed. Overflow resets to current state; dirty fields
  retain their input. A new browser session bootstraps current state.
  No durable replay across server restart. Claims belong to the connected
  page and expire after 15 seconds without an admitted subscription request
  from their owner.
- External changes are not watched; the loaded view represents its accepted
  revision. Save retains core freshness checks; uncertainty blocks further
  writes/reads requiring a new startup. No production authentication, cross-process coordination beyond existing core guarantees, TLS,
  arbitrary project support, or native Windows verification.

## Reproducible measurement

Linux, Chromium, Playwright and strace are required. Build first, then run:

```sh
CONFECTORY_DOTNET=/absolute/path/to/dotnet python tests/run_isolated_browser_test.py -- python headless-core/probes/local_web_probe.py "$PWD" /tmp/new-web-evidence
```

The comparison uses the same server, browser, fixture and UI, but explicitly
opens a fresh registry per window and sends schema with each object response;
on notification it fetches the full object/schema rather than merging the
delta. This is a constructed comparison, not a benchmark of the original
Windows editor. The application payload counters exclude HTTP headers and
transport overhead. Connection-to-first-key starts at the browser Connect
click (server is already running) and thus includes schema bootstrap; it
does not include server startup or initial project file loading.

Three reversed-order pairs (400 objects, six windows, two independent browser
contexts, two saves per trial), Linux Chromium median:

| Metric | Per-window fresh registry | Shared registry |
|---|---:|---:|
| Connect/bootstrap | 45.1 ms | 52.1 ms |
| Connect → first actual key input | 287.3 ms | 138.8 ms |
| Open click → first actual key input | 222.0 ms | 52.4 ms |
| Open click → all six ready | 382.2 ms | 32.3 ms |
| Save click → other context updated | 339.3 ms | 305.2 ms |
| Initial application payload | 3378 B | 2020 B |
| Repeat Save payload (both contexts) | 1544 B | 649 B |
| Initial server project opens / schema responses | 7 / 6 | 1 / 1 |

The lease adds 109 bytes to the initial payload and one 96-character
credential header to authenticated page requests. Repeat Save payload and
steady-state project open and schema response counts are unchanged.

The server still performs three registry loads per accepted Save in this
fixture. These are not additional window-open requests. The test verifies
a deliberately delayed initial subscription, independent permission scopes,
claim contention, invalid/stale saves preserving input, unrelated bytes,
fresh browser reconnect, and independent disk reopen. The separate traced
correctness run observed zero compiler launches and project DLL opens.
The isolated supervisor reported zero remaining descendants.

## Change schema and grants while connected

Enter commands on the server's standard input. Each successful command
prints `OK`.

| Command | Effect |
|---|---|
| `schema add` | Add the primitive Boolean `Enabled` field to the synthetic public schema. |
| `schema off` / `schema on` | Revoke or restore writerB's public schema visibility. |
| `read off` / `read on` | Revoke or restore writerB's Item0 read grant. |
| `write off` / `write on` | Revoke or restore writerB's Item0 write grant. |

The probe requires all three grants to edit Item0. Revocation releases a
claim held by writerB when editing is no longer allowed. A dirty draft on
a readable object stays visible and retains its original base version.
To start over with the current value, reconnect in a new page. Object
read revocation removes that object's window and draft. Schema read
revocation clears the application's definition cache and rendered
definitions. Bytes already delivered to a browser remain outside the
server's control.

The console uses the core's validated single-field Save. A fresh loaded
registry must match the commit revision and produce both the changed
definition and consistent object projections before publication. Claim,
read, write and replay selection share the same server lock. A permission
change invalidates that principal's queued history. The browser requests
current permissions, definition and object versions, and reloads affected
object values. After the refresh, replay resumes from the cursor captured
with it. Requests accepted before revocation can already be in flight.

The browser test covers the case where bootstrap completes before a read
grant is revoked and window requests start afterward. A second race holds
the refresh across revocation and restoration and verifies that the old
draft is purged. The test then saves under the restored grant and verifies
the commit in the other browser.
This fixture tests one schema addition and one principal's grant changes.


## Lease and reconnect behavior

The server issues a page credential on Connect. The browser keeps it in
memory and reuses it when its existing subscription reconnects. A new page,
reload, or second tab using the same login token receives a different
credential. It can observe occupancy and cannot renew, release or use
another page's claim. Reloading starts a fresh editing session.

A claim starts a 15-second lease. The server renews it on admission of that
page's existing long poll, which normally runs for up to 10 seconds. A
disconnect is measured from the last admitted poll, so the remaining grace
depends on where in the polling cycle the connection stopped. A server
timer checks for expiry every 250 ms and wakes subscribers with an occupancy
event. There are no separate browser heartbeat requests or Save deltas from
expiry. These values are experiment defaults.

Expiry, new claims, permission changes and Save admission share the same
server lock. At admission the server removes expired claims, then checks
write permission, the current page's claim and the original data version.
Once admitted, Save completes under the same lock. Losing and reacquiring
a claim leaves the draft's original version intact, so a commit made in
the meantime causes that draft's Save to fail. The live page retains its
draft through network interruption. Page reload and process restart end
this in-memory session.


## Open, edit and run the trusted legacy sample

After building the adapter, make a fresh copy of the bundled project:

```sh
sample_copy=$(mktemp -d)
cp -R headless-core/LocalWebProbe/TrustedSample/. "$sample_copy/"
touch "$sample_copy/.confectory-web-disposable"
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll --trusted-sample "$sample_copy" 8765
```

Connect at http://127.0.0.1:8765/ in two independent browser contexts. Use
the `writerA` token in one and the `host` token in the other. Open the
object in both. The host opens the saved function body, then can compile and run the
saved value, which starts at 7 and produces 14. Reopen the saved body
after a project Save to select its new revision. The writer can claim Count, enter 9 and save it.
The host's next explicit Run produces 18. An unsaved edit leaves the run's
input unchanged. A negative saved Count exercises the sample's execution
failure and shows the failed revision and reason.

The adapter opens a real `.cproj`, registered `.cpack` and `.celem`
declarations with the legacy loaded-project API. It edits only the Count
literal in the selected copy. Each Run checks the requested saved version
and verifies the fixed sample declarations against the embedded fixture. It captures
the matching confirmed Count and revision under the Save lock, then uses
the core's shared compile and run API with a private temporary snapshot.
The compiler receives the approved source for the fixed portable C# function
`Probe.App::Evaluate`. The invocation receives the confirmed integer.
Later saves can proceed while the captured version runs. A failed Run
returns an error for that revision and does not reuse a prior artifact.

The host token grants this test action independently of the writer and
reader tokens. The server selects the directory and entry point. The
browser submits only the expected saved version. Use a copy owned by the
local operator and keep other local processes from modifying it while the
probe runs. Compiled code executes with the server's process permissions.
The core assembly loader is not a sandbox. This mode supports the bundled
C# fixture and was designed for Linux loopback validation.

The browser probe runs both modes. In trusted mode it verifies saved
outputs before and after editing, draft isolation, propagation, disk
reopen, execution permission, stale-version rejection, runtime failure and
source drift. The Linux trace checks that the Save/reopen interval starts
no subprocess and opens no DLL, and that explicit Run invokes Roslyn.

## Save a C# body and approve a new execution revision

Open the saved body in the writer and host pages. Only the writerA credential
can use **본문만 저장**. Host, reader and writerB can read the sample's source.
The source-only save uses the core's direct body transaction and rejects
stale revisions. Invalid C# text can be saved and reopened. Saving changes
neither the object data nor the execution artifacts.

The body panel displays three values in order: the project revision,
body revision and byte hash. To approve a changed execution snapshot, the
local operator enters this command in the server console:

```text
approve PROJECT_REVISION BODY_REVISION BODY_HASH
```

The server verifies those values against the current saved files. The
bundled original is preapproved. The two separately approvable fixture
texts are `return count * 3;` and `return ;`, each with one trailing LF.
The first demonstrates output 27 for saved Count 9. The second
demonstrates a compiler diagnostic. Other text can be saved. The
operator command rejects it for execution. Approval belongs to the exact
saved project and body pair, lives in memory, and is cleared by a body
change. The host opens the saved body again to select its revision
before pressing Run. Run executes only the captured approved snapshot,
with project and body revisions shown in the result. Compilation failure
ends the request without running a previous build.


## Open and run the fixed Blueprint sample

Build the web probe in Release from the checkout. The project builds the
checked-in .NET target and embeds its executable assembly, host configuration,
and two Roslyn dependencies alongside the committed target declarations.

```sh
sample_copy=$(mktemp -d)
probe=headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll
dotnet "$probe" --prepare-blueprint "$sample_copy"
dotnet "$probe" --trusted-blueprint "$sample_copy" 8765
```

Connect using the host and writer tokens in independent browser contexts.
Open the graph to see the guard, its true and false edges, and the
ordered Step call and C# cell in the nested composite. Graph data is requested when the user opens
the graph. The explicit Run button becomes available to the host after the
graph and cell body are open. The writer can change and save Count using the object editor.

The graph adapts the branch and composite from the core's
`SharedCompositeSmoke`. Saved Count 7 selects true and the two cells
produce 9. A negative saved Count selects false and returns -1. The Step
function would throw on negative input, so a successful false-branch run
also verifies it skipped the composite. The checked arithmetic fails on
maximum Int32 and shows the failed revision. The browser has read access
to the graph structure.

Each Run verifies the selected saved object version and graph revision.
The adapter compares the source copy with the embedded graph, declarations,
registered pack, function bodies and the node record envelope before
invoking the shared Blueprint compiler. The executable and its dependencies are materialized
from embedded bytes in a private Run directory. The source copy supplies
no executable files. The .NET SDK and host come from the trusted operator
environment. The runs are verified on Linux loopback with the bundled
fixture. This is a fixed synchronous branch, and compiled DLLs have the
server process's permissions.

### Save the authored cell body

Open **second 셀 본문 열기** in the nested composite. The writerA
credential can save the body of `box/second`. Host and reader credentials
can reopen the saved source. The graph structure stays read-only.

**본문만 저장** passes the current node revision to the core's
`DirectNodeSave`. The core replaces the existing JSON source token and
checks ownership, duplicate keys, graph definitions and stale revisions.
The save response displays the project revision, node revision and node
record hash. The browser keeps unsaved text if opening or saving is refused.

The original `return checked(value + 1);` is preapproved. To run a changed
body, the operator uses the console command
`approve PROJECT_REVISION NODE_REVISION RECORD_HASH` and the host reopens
the saved cell. The fixed allowlist contains `return checked(value * 3);`
and `return + ;`, with no trailing newline. The first demonstrates output
24 on the true branch and -1 on the false branch. The second demonstrates
a compiler diagnostic on a saved source revision. Approval is in memory
and scoped to the exact saved project and node. Save itself leaves the
compiler and DLLs untouched. Run rejects stale or unapproved revisions
and validates the pinned dependencies before creating a fresh private
execution snapshot. Failed compilation reports the current node revision.

## Compound removal and local Undo

In Blueprint mode, open **복합 구조 예제 열기** in the Blueprint panel.
This separate serial exercise follows the v821 removal fixture. The run
sample has a value-producing branch, which the core correctly excludes
from this removal command. The exercise uses an embedded graph with a
void compound between two unrelated cells.

WriterA can confirm removal of `other` and both children into a local
draft. The server uses `BlueprintCellRemoval.Remove` and `SourceKeys`
against its fixed fixture and checks the current project and node
revision. It returns a proposal without writing files. Cancel leaves the
graph intact. One Undo in the same tab restores the exact previous graph,
including the source references, child order and execution routes.
Another tab sees the original structure throughout. Reload discards the
local proposal.

- [x] Probe coverage for one compound, cancel, one Undo, stale revision
  and permission rejection, and independent observer isolation.
- [x] Separate fixed graph Run and direct object and cell-source Save.
- [ ] Product integration for durable compound changes and committed
  history. The existing v821 authoring target coordinates graph and
  source history in a separate transaction. This probe exposes no
  structure Save route. Reusing that transaction for web persistence
  requires project ownership and revision checks for every affected
  source, and rollback testing before offering committed Undo.

### Compound persistence boundary checked on Linux

The web preview keeps its local Undo. Structural commit and committed Undo
require a recoverable publication boundary before enabling them in the web
adapter. The fixed structural exercise and the runnable Blueprint sample
are separate. The structural graph is an embedded proposal fixture.

The v821 removal history treats retained node records as read dependencies.
Its transition check recomputes the core removal, checks qualified
membership and digest, and limits restoration to the original graph. The
authoring pack then coordinates FileStream `CommitPlan`, acceptance and
acknowledgement. FileStream checks hashes under a cooperative source lease
and attempts rollback when a write throws. The headless direct text
transaction protects one existing file. The experimental durable exchange
also supports one existing declaration file. None of these adapters
provides a recoverable graph and history batch to the local web probe.

Run the isolated IO boundary reproduction from the repository root:

```sh
CONFECTORY_DOTNET=/path/to/dotnet python headless-core/probes/compound_commit_boundary.py
```

The reproduction compiles the checked-in `CommitPlan`, `LeasePath` and
`WriteAtomic` bodies in a disposable worker. It models graph and receipt
publication with two writes and retains the child records as read checks.
A second-write exception restored the original bytes. Killing the worker
after the first replacement left the new graph with the old receipt, and a
fresh worker rejected retry against the original baseline. A normal
commit detached the references while leaving both child records intact.
Explicit restoration rejected a changed child record and restored the
original graph, routes and references when its exact bytes matched. This is
an isolated IO model of the boundary. Full v821 editor recovery is a
separate test.

Before exposing durable web Save, persist an intent binding the request,
original and candidate graph, retained-source identities and hashes, and
history state. Recovery needs to classify interruptions without modifying
an unknown occupant. Reopen and validate the graph, retained sources and
history before broadcasting one committed revision. Test termination at
each publication edge and concurrent writers under the shared source
lease. Committed Undo would be a new checked transaction with the
same retained-source guards.

### Isolated graph and history recovery

The Linux recovery probe places a synthetic graph and its grouped Undo
record in one bounded snapshot. It reuses the core's experimental
`DurableLocalDataExchange` and receipt journal. The probe's private
`.celem` container holds fixture JSON and does not register a project
declaration or replace existing graph files. Child records remain separate
read dependencies and are never written during either commit or recovery.

```sh
dotnet build tests/probes/direct-data-exchange/direct-data-exchange.csproj -c Release
dotnet tests/probes/direct-data-exchange/bin/Release/net10.0/direct-data-exchange.dll --compound
```

The worker stops before and after named intent, prepared-record and
completion publication points, around candidate staging and exchange,
and during repeated recovery. A controller kills the stopped worker
and checks the next process. The bundle on disk is always the complete
old or new pair at these cooperative process-kill cuts. Incomplete
intent evidence blocks publication and retry. A witnessed new pair is
published only after recovery seals it and reopens the exact current
inode pair. A historical receipt alone does not establish current state.
Unreadable or changed evidence also blocks publication. The probe checks
retained child bytes, source permissions, corrupt records, and replacement
of a bundle with identical bytes on a different inode.

The last comparison and the kernel exchange are separate operations.
A writer ignoring the shared lease can replace the name in that gap.
The experiment preserves the displaced external bytes in the staging
name and blocks publication and recovery writes. It cannot promise
that the external writer's public name stays untouched in that race.
That experiment remains disconnected from the web store below. The tests
cover process termination on the Linux test filesystem and do not
establish power-loss durability or recovery for noncooperating writers.

### Opt-in single-writer compound store

Linux loopback has a separate disposable compound-store exercise. It keeps
the v821-derived serial fixture, its source records and its history
apart from the approved executable Blueprint sample.

```sh
probe=headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll
executable_sample=$(mktemp -d)
compound_store=$(mktemp -d)
dotnet "$probe" --prepare-blueprint "$executable_sample"
dotnet "$probe" --prepare-compound-store "$compound_store"
dotnet "$probe" --compound-web "$compound_store" "$executable_sample" 8765
```

Open the object window and **서버 저장 구조 열기** in two browser contexts.
WriterA takes the structure work lease and explicitly confirms **복합 셀
삭제 저장**. After deletion and a server restart, reconnect with the new
test tokens. WriterA can take the lease and select **복합 셀 복원 저장** once.
The observer follows verified commits in an open panel. The separate
**복합 구조 예제 열기** panel remains a local proposal and local Undo.

The server accepts only the fixed delete/Undo commands, a required stored
generation and the tab's dedicated work lease. The fixture has three
possible generations. Each publication contains the graph and grouped
history in a single immutable snapshot. A flushed stage is published
under a new name with a no-replace link. A receipt and independent reopen
must verify the canonical bytes, generation chain, staged inode and
retained source records before the server emits a confirmed event.
Restart recognizes an unpublished complete stage as old and a verified
published snapshot as new. It can finish an interrupted receipt without
replacing a source file. Unexpected entries, broken links and altered
bytes block the store.

This exercise assumes an operator-controlled private directory and a
cooperative server-only writer. The server holds an exclusive writer
file for its lifetime. A private authority record binds the original
source and baseline inode identities across restart. Unix permissions limit other users and do not
isolate programs running as that same account. Detected external changes
block further publication and writes. The format does not authenticate a
malicious same-account rewrite of the entire valid generation history.
Retain suspicious files for inspection. Linux process-kill tests cover
the named publication boundaries and an interrupted restart. Power loss,
native Windows and general project integration are outside this proof.

```sh
CONFECTORY_DOTNET=/path/to/dotnet python tests/run_isolated_browser_test.py -- \
  python headless-core/probes/compound_web_recovery.py /tmp/new-compound-web-evidence
```

## Operator-selected read-only import

Linux operators can select one local root and one existing ProjectPack from
that root before starting the web host:

```sh
probe=headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll
dotnet "$probe" --import-readonly /absolute/disposable-project-root \
  /absolute/disposable-project-root/selected.cproj 8765
```

Open the loopback address and paste the read token from the host console.
The project description or namespace, schema fields and selected object's
stored values are presented by the existing headless loader. Browser
requests contain object IDs and the token. Each process serves one import.
The import host registers read endpoints only.

The bounded slice accepts one selected `.cproj`, explicitly registered
in-root `.cpack` files, and their registered schema and object `.celem`
files. Paths must be relative to the declaring manifest and contain no
traversal or links. Registered files must be regular owner-held single-link
files. The loader checks namespace and dependency declarations. Entry
points, target or always declarations, executable element kinds and
external registrations are rejected. The limit is 512 files and 16 MiB
total observed source bytes, with 4 MiB per file. Unregistered files,
artifacts and sibling project manifests are outside the copied inventory.

The importer captures exact file identities and bytes, creates a private
temporary directory outside the selected root, then opens only that copy
for projection. Original and copy identities are checked again before
publishing data. Requests stop after an observed change. Restart the import
with an operator-selected snapshot to resume. The check is on requests
with no file watcher or automatic refresh. The temporary copy is removed
on ordinary shutdown. The scope assumes operator control of the directories
and is not a sandbox for programs running as the same account.

```sh
CONFECTORY_DOTNET=/path/to/dotnet python tests/run_isolated_browser_test.py -- \
  python headless-core/probes/readonly_web_import.py /tmp/new-import-evidence
```

## Operator-selected managed editing copy

The ordinary `--import-readonly` mode remains read-only. On Linux,
`--import-edit` explicitly opts into the separate managed probe:

```sh
dotnet "$probe" --import-edit /absolute/sample-root /absolute/sample-root/selected.cproj \
  /absolute/new-private-store Sample.Warehouse::Shelf Quantity,Label,Active 8765
```

Choose one project-owned object and a comma-separated allowlist of its
existing explicit local `int`, `string` and `bool` fields. The browser uses
the verified schema type to choose the control. Save submits only the selected
edited field, together with the draft's object revision. Drafts for other fields
remain local and retain their original revision. The same declaration-only
admission checks apply. Use the writerA token to take
the object's work lease and Save. The reader token follows confirmed
values. Reopen with the same source, store, object and field set after stopping
the server and use the new tokens. Changing the field set requires a fresh
store. The store is separate from the source.
The browser can select listed objects, and only operator-selected
fields can be submitted for Save. The adapter binds the store to the
selected source paths, file identities and bytes. It does not export or
merge into the original.

The server owns the private store and holds a lifetime writer lease.
SaveData edits a bounded staged copy. Before publishing its generation
directory without replacement, the server records an intent binding the
verified previous chain to the exact candidate receipt. The intent becomes
the publication marker. The server independently reopens the generation
before emitting the committed value delta. Startup also accepts the earlier
digest-only marker format for already completed generations.

After a Linux process termination, restart verifies the source, previous
chain, intent and exactly one candidate. If the candidate is still staged,
restart opens the previous generation and preserves the staged candidate and
intent in a sibling directory for inspection. If the candidate is already
published, restart verifies and seals it before exposing the new generation.
Ambiguous evidence, a missing or altered candidate, and a missing committed
generation block startup and preserve the evidence. Browser revisions and
leases reset on restart. A new Save needs a current revision and work lease.

The probe retains up to 32 committed generations, including the initial
copy, and keeps aborted staging evidence for operator inspection. Requests
recheck source and managed file evidence while reusing the loaded projection.
Recovery was tested for Linux process termination. Power-loss durability and
Windows recovery remain unverified.

Operator-controlled directories and a cooperative single writer are
required. A program running under the same account can defeat filesystem
permissions or rewrite an entire consistent history. The test exercises
detected changes and two competing server starts. The management commands
are local probe configuration, not an authentication or retention policy
for production.

```sh
CONFECTORY_DOTNET=/path/to/dotnet python tests/run_isolated_browser_test.py -- \
  python headless-core/probes/managed_web_import.py /tmp/new-managed-import-evidence
```

### Inspect a managed copy before restarting

Stop the managed server and use the same source, store, object and field set:

```sh
dotnet "$probe" --inspect-managed /absolute/sample-root /absolute/sample-root/selected.cproj \
  /absolute/private-store Sample.Warehouse::Shelf Quantity,Label,Active
```

The command returns one JSON object with `state` and `reason`. Exit 0
means the chain is healthy or the existing restart verifier found a
recoverable staged or published candidate. Exit 2 means verification
was blocked. Reasons distinguish missing publication evidence, an intent
that disagrees with the previous generation, changed source content,
and an unavailable writer. An exact authority mismatch with indistinguishable
content may also mean a different source identity or field selection.
The command uses the existing writer marker to exclude cooperating
writers, opens it read-only, and never creates a store, temporary copy
or publication marker. It does not start a server or apply recovery.
The output omits file paths, tokens and project contents.

## Verified local paths and remaining product boundaries

| Local path | Verified behavior | Scope still open |
|---|---|---|
| Default synthetic probe | Six-window data editing, revision conflicts, isolated drafts, lease reconnect and confirmed updates | General project collaboration and deployment |
| Trusted C# and Blueprint samples | Pinned Linux Run, explicit code approval, source-only body and cell Save, compiler diagnostics | End-user execution for imported projects and unrestricted graph authoring |
| Compound fixtures | Local group Undo and separate opt-in private graph/history delete and restore | General v821 transaction integration and recovery under outside writers or power loss |
| Read-only import | Operator-selected bounded declaration copy and isolated browser projection | General assets, executable inputs and broader project compatibility |
| Managed import | One allowlisted integer, string or Boolean change per Save, confirmed sharing, restart persistence and verified pre/post-publication recovery in separate copies | Multi-field operations, automated evidence retention and resolution, migration and original-file integration |

The probes use synthetic fixtures and Linux loopback. Windows, real
projects, production identity and external serving remain unverified.

### Trying managed import from Windows

Use WSL2 with a Linux .NET 10 SDK. In the WSL checkout, build the probe with
`dotnet build headless-core/LocalWebProbe -c Release`. Keep a disposable
project copy and its separate store inside the WSL Linux filesystem (for
example under `~/confectory-probe`). Use the `--import-edit` command above
with those Linux paths and the Release probe DLL. Open
`http://localhost:8765` in two Windows browser profiles and connect with the
printed writer and reader tokens. Claim the object, edit one field, save,
and check the reader before stopping and restarting with the same store.
This exercises the Linux server from a Windows browser. Native Windows
server storage and WSL loopback from Windows were not verified here.

### Explicit confirmed-revision build proof

After stopping the overlay server, an operator can explicitly compile the
built-in integer consumer against the exact current confirmed revision:

```powershell
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll --build-overlay-scalar-test $fixture 4 'Sample.Warehouse::Shelf' Quantity
```

Use the actual global commit revision (zero before the first commit). Only
the current revision is accepted. A missing field, a noninteger field,
an old revision, a busy store or an incomplete/corrupt journal refuses
the operation. Build does not repair the journal. It uses the same
exclusive store admission and replay as the server, detaches the selected
value, and releases the lease before invoking the existing explicit
compiler and execution API. The result may then represent a historical
revision if the server subsequently commits more edits.

The JSON receipt identifies the baseline digest, confirmed revision,
selected field/value, execution result, artifact ID and new artifact
directory in the host temporary directory. The fixed function doubles
the integer. Repeating the command explicitly compiles and runs again.
Ordinary Save remains independent. This proof accepts no source text
or original project path; the declaration-only overlay cannot yet build
arbitrary authored project functions or reconstruct a full pack. A future
adapter must capture the full approved graph and build inputs at import,
then bind those inputs and grouped graph transactions to the confirmed
revision. The existing composite-cell Undo experiment is independent.

### Compound graph in the confirmed overlay journal

To opt in to the fixed compound graph alongside the actual-format
declaration overlay, use the same import arguments with
`--project-overlay-compound-test`. Select
`Probe.Overlay::CompoundBlueprint` and open its window. The existing
owned serial-flow graph has two children in the compound `other`,
with incoming/outgoing and nested edges. The baseline includes the
exact original graph and retained node source records. The original
project declarations are read-only as before.

The compound is one indivisible collaboration target. Its durable
delta specifies whether that compound subtree is present. The existing
`BlueprintCellRemoval` computes the valid removed graph and splices
the surviving execution edge; Undo restores the exact retained graph.
Both operations increment the same confirmed journal revision as scalar
edits. The proposal contains only target identity and version; local
drafts, objections, stale checks and authorization use the existing
collaboration protocol. Committed graph projections are sent only
after the verified append. Node source records are retained byte for
byte and are never sent as proposal or graph-view data. Restart uses
`--resume-project-overlay-test` without the original project.

The opt-in is a fixed graph fixture, using the existing graph grammar
and removal code. Arbitrary project-authored graph admission, other
structural operations, and general executable pack build consumption
are outside this proof. The scalar build proof reads the same revision
history but executes its fixed scalar consumer only.

Run the existing browser acceptance with the additional flag (same
native Windows command and installed dependencies as above):

```powershell
$env:CONFECTORY_DOTNET = (Get-Command dotnet).Source
$evidence = Join-Path $env:TEMP ('overlay-compound-' + [guid]::NewGuid().ToString('N'))
python headless-core/probes/project_overlay.py $evidence --compound
```

Linux acceptance checks rejection without a journal write, stale
revision refusal, exact edge splicing and group restoration, source
retention, two restarts and scalar/structure entries in the same
journal. Native Windows runtime of this extension remains unverified.

### Project-declared Blueprint admission

The host can select a registered local implementation and a root compound
cell at import instead of attaching the fixed graph:

```powershell
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll --project-overlay-blueprint-test $source (Join-Path $source 'warehouse.cproj') $fixture 'Sample.Warehouse::PairBody' group 8765
```

The initial supported declaration slice is exactly one project-local
function and its direct implementation with one common Blueprint body,
no imports, no entry or target declaration, and an owned serial nested
graph accepted by the existing removal validator. All other elements
must remain within the declaration-only schema/object scope. Every
graph and authored node record must be an in-root relative file with
a unique observed identity. The shared inventory permits these files
only in this explicit mode. Both the original graph and the graph after
removal must pass the existing typed node definition validation;
duplicate JSON properties, stale node hashes, paths outside the root,
shared/missing records and unsupported graphs are refused at admission.

The baseline retains the original graph and every authored node record
as exact bytes. The existing target protocol stores a single presence
delta addressed by the actual implementation ID and selected cell ID.
The browser's approved delete and group Undo project the appropriate
graph, including connections, from those bytes. The original files are
read-only. Reopening uses the same resume command and confirmed journal.

After stopping the server, explicitly request the current confirmed
revision's existing Blueprint lowering:

```powershell
dotnet headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll --lower-overlay-blueprint-test $fixture 5 'Sample.Warehouse::PairBody'
```

The receipt contains an identity, revision, generated-body hash and
included qualified node IDs. This consumes the confirmed graph and its
retained authored records through the existing lowering operation.
It does not invoke Roslyn, load a project DLL, execute code, or publish
generated source. General project Build/Run still requires complete
approved target, dependency and executable-input admission. The scalar
fixture build remains available separately.

Native acceptance uses the previously installed browser harness with
`--declared-blueprint`:

```powershell
$env:CONFECTORY_DOTNET = (Get-Command dotnet).Source
$evidence = Join-Path $env:TEMP ('overlay-declared-' + [guid]::NewGuid().ToString('N'))
python headless-core/probes/project_overlay.py $evidence --declared-blueprint
```

This emits a normal-format temporary fixture with current definition
hashes, imports it, rejects stale and linked inputs, executes deletion
and Undo through independent browser sessions, checks exact source
bytes, and compares confirmed lowering before and after Undo. The
original project is never edited. Native Windows runtime of this
extension has not been verified here.

### Confirmed revision reconstruction and final pack Build

`--project-overlay-reconstruction-test` is a separate explicit import
mode for the exact approved executable fixture. It captures the
project manifest, schema/object declarations, two packs' function and
implementation declarations, C# bodies, nested Blueprint and node
records, and the registered .NET target declarations. The target
executable and its bundled dependencies are supplied only from this
probe's embedded target resources; their exact hashes are recorded at
import and rechecked before build. No DLL is loaded from the selected
source. Unapproved edits, links and missing input files refuse import.

Emit the fixture with `--emit-overlay-reconstruction-fixture` (JSON
mapping of relative file names to base64 bytes). For a manual test
with native PowerShell and .NET 10:

```powershell
$probe = 'headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll'
$root = Join-Path $env:TEMP ('confectory-reconstruct-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $root 'source'
$fixture = Join-Path $root 'store'
$files = dotnet $probe --emit-overlay-reconstruction-fixture | ConvertFrom-Json -AsHashtable
foreach ($file in $files.Keys) {
    $path = Join-Path $source $file
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
    [IO.File]::WriteAllBytes($path, [Convert]::FromBase64String($files[$file]))
}
dotnet $probe --project-overlay-reconstruction-test $source (Join-Path $source 'project.cproj') $fixture 8765
```

Connect to the probe with the printed writer token, open Settings and
the PairBody compound graph, and explicitly save Count=19 and remove
the group. Stop the server, then run:

```powershell
dotnet $probe --build-overlay-reconstruction-test $fixture 2
```

The command accepts only the current confirmed global revision.
It exclusively opens and verifies the store, detaches the exact inputs
and confirmed values, and creates a new private temporary workspace.
It uses the existing scalar token editor and compound removal rule to
reconstruct object and graph source. It then invokes the original
registry validator and Builder for the portable target, including actual
contract assembly, implementation pack assembly and executable linking.
An explicit packaged Run reads the actual linked object's data from
the public linkage catalog and calls the other pack's function.
The receipt includes the selected revision, baseline identity,
reconstructed declaration revision, actual build report and runtime
output, with build artifacts kept in the new workspace. Failed builds
publish no receipt. No original source path is needed for Build or
resume; the source and confirmed store remain unchanged by Build.
The compiler/toolchain fingerprint is included in the actual Builder
report; this proof pins the embedded target bytes, not the host SDK at
import.

The fixture starts at 7 and includes the child marker, producing
`compound child` then `count=14; pair=11`. At revision 2 the result
is `count=38; pair=11` with no child marker. Restart with
`--resume-project-overlay-test` and save the group Undo at revision 3
to restore the marker.

This supports only the emitted, exact-byte approved fixture, its two
linked packs, one portable target, one integer data field and one
owned nested compound. General project Build/Run, arbitrary authored
code approval, other targets and full project import are not enabled.
The workspace uses the existing private single-owner directory guards.
Same-account noncooperating processes and power-loss guarantees remain
outside this prototype.

Run the end-to-end acceptance using the previously installed browser
test dependencies (native PowerShell or Linux):

```powershell
$env:CONFECTORY_DOTNET = (Get-Command dotnet).Source
python headless-core/probes/reconstruction_overlay.py (Join-Path $env:TEMP ('reconstruction-evidence-' + [guid]::NewGuid().ToString('N')))
```

Linux runs use the isolated browser runner. Native Windows runtime
of this reconstruction extension has not been verified here.

### Host-approved project reconstruction

The host-selected mode removes the fixture content comparison for a
bounded class of projects. It still uses the original parser,
registry, scalar token editor, compound removal, and final Builder.
The operator must trust the authored source. This is a local host
command, not a code-execution sandbox or a browser execution API.

1. Inspect the selected inputs without building, running, or creating
   a store. The output lists the observed relative paths and an
   approval digest that includes their exact byte hashes, the selected
   project/graph, and the embedded target resource hashes.

   ```powershell
   dotnet $probe --inspect-overlay-reconstruction $source $project $fixture 'App.Pack::Body' group
   ```

2. Review the trusted inputs and supply the digest explicitly to
   start the loopback overlay. The server re-observes the original
   inputs and rejects a changed digest before creating the store.

   ```powershell
   dotnet $probe --project-overlay-approved-test $source $project $fixture $digest 8765 'App.Pack::Body' group
   ```

   For a C#-only project omit both trailing Blueprint selection
   arguments. Save and resume use the existing confirmed journal;
   the original project stays read-only.

3. Stop the server and select the current confirmed global revision.
   Build-only does not run the application. The separate explicit
   Run command reconstructs and builds the same revision and runs its
   trusted packaged entry. Both require the exact approval digest.

   ```powershell
   dotnet $probe --build-overlay-approved-test $fixture $revision $digest portable
   dotnet $probe --run-overlay-approved-test $fixture $revision $digest windows
   ```

Supported inputs are one standalone `.cproj`, in-root registered
local packs, schema/object/function/implementation and admitted enum/module declarations,
direct C# common/portable/windows/linux bodies, the original embedded
.NET target declarations and, optionally, one explicitly selected
project-owned serial compound Blueprint. All registered bodies in
this slice must be present. Other graph profiles, executable targets,
registry paths outside the selected source root, duplicate/shared
paths, inheritance of implementation bodies, unsupported declaration
kinds, links and missing inputs refuse admission. The existing scalar policy exposes
only eligible local leaf fields. Target binaries are supplied from
the probe, with exact hashes checked at build. The host SDK identity
is reported by the actual Builder; it is not pinned at import.

The stored baseline retains the approved input bytes. Build replays
the exact current revision, reconstructs only in a new private
workspace and applies changed scalar tokens and the selected graph
projection before invoking the original final Builder. Browser Save
continues to append target deltas only. Neither the source nor the
confirmed store is rewritten by Build, and no code from the browser
is executed. Same-account noncooperating processes and arbitrary
authored-code sandboxing are outside this trust boundary.

#### Native .NET Windows acceptance (no Python)

From the repository root, using the native .NET 10 SDK in PowerShell:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release
```

This is a C# console application, not a launcher for Python. It builds
the existing `LocalWebProbe` in Release, creates isolated synthetic native
projects, launches an installed Chromium-family browser with a private
temporary profile, and drives the actual HTML editor via the browser's
local DevTools protocol using .NET's HTTP/WebSocket APIs. The browser
contexts are independent; inputs and clicks invoke the existing DOM
handlers, rather than an alternative editor implementation. No external
NuGet browser package, Python, Playwright runtime, WSL or extra manual
build step is required. The runner detects installed Edge/Chrome on
Windows and existing Chromium on Linux; `CONFECTORY_BROWSER` can select
an already installed browser executable. Windows uses normal native
.NET processes and the local fixed-NTFS requirements of the probe.

The command prints the exact temporary evidence directory, PASS/PERF
results, elapsed time and the performance JSON path. The directory
contains `build.log`, `acceptance.log`, `status.json` and
`integrated-performance.json` (directly under the evidence directory).
Linux additionally captures the existing syscall categories through
`strace` and uses .NET-owned process cleanup/subreaping. The normal
Windows run does not require `strace`, and does not claim equivalent
syscall evidence. A failed run returns a nonzero exit and retains the
synthetic evidence; successful runs remove only the private disposable
work directory. Do not supply an actual project to this acceptance.

**Coverage:** the native runner now exercises all 36 historical Linux /
34 Windows scenario groups at the scenario level, with shared fixtures
and grouped PASS messages. The complete [scenario crosswalk and exact
assertion limits](../NativeAcceptance/COVERAGE.md) identifies the native
sections and distinguishes equivalent functional behavior from individual
old fixture/race assertions that remain in the historical runner. The core
and historical regression are unchanged. Native Windows runtime and
timings for this runner have not been executed here; win-x64 builds and
native Linux execution are separate evidence.

#### Initialize a new local project

The host can now create a native local standalone ProjectPack without an
existing template project or fixture. The name is an identifier (up to 64
ASCII letters/digits/underscores, not starting with a digit), following the
existing ProjectManager's `Project.<Name>` namespace convention. Select a
**new, not-yet-existing** project directory under an existing unlinked local
parent; even an existing empty directory is refused, just as by the existing
ProjectManager. The host command is not exposed to the browser.

For a **separate interactive browser session**, from the repository root
on native Windows PowerShell, use a fresh project and fresh private
revision store on the local NTFS volume (not the automated test data):

```powershell
$ErrorActionPreference = 'Stop'
dotnet build headless-core/LocalWebProbe -c Release
if ($LASTEXITCODE -ne 0) { throw 'Release build failed' }
$probe = 'headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll'
$source = Join-Path $env:LOCALAPPDATA ('Confectory-Project-' + [guid]::NewGuid().ToString('N'))
$store = Join-Path $env:LOCALAPPDATA ('Confectory-Revision-' + [guid]::NewGuid().ToString('N'))
dotnet $probe --initialize-local-project $source MyProject
if ($LASTEXITCODE -ne 0) { throw 'Project initialization failed' }
$project = Join-Path $source 'project.cproj'
$inspection = dotnet $probe --inspect-overlay-reconstruction $source $project $store --integrated | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not $inspection.approval) { throw 'Project admission inspection failed' }
Write-Host "Starter project: $project"
Write-Host "Confirmed revision store: $store"
Write-Host 'Browser: http://127.0.0.1:8765/'
dotnet $probe --project-overlay-approved-test $source $project $store $inspection.approval 8765 --integrated
```

Keep the terminal running. When it prints `READY`, open
`http://127.0.0.1:8765/` in the local browser and paste the locally
printed `writerA` token into the connection field; click **접속**.
Use a separate browser context with the `reader` or `writerB` token
to observe confirmed changes. These tokens are session-local credentials:
do not share them. If the port is already occupied, select another free
loopback port consistently in the command and browser URL.
After saving or cancelling drafts, stop the host with Ctrl+C. For the same
confirmed store, start again with
`dotnet $probe --resume-project-overlay-test $store 8765` and use the
newly emitted token. A fresh initialization is not needed for reopening.
This is the local integrated probe, not a replacement launcher for the
legacy desktop editor or an arbitrary-project execution service.

The new directory contains only the native manifest, minimal `Main` contract
and common implementation returning zero, and exact original .NET target
pack declarations. It declares portable, Windows and Linux targets; no
compiler tool binary is written or invoked. It is published from a fresh
private sibling directory with no-replace publication, not merged into
existing files. A failed stage may remain for host inspection. Linux uses
the existing no-replace rename and directory flush; Windows uses the
existing fixed-NTFS/parent-pin/private-ACL boundary and same-parent move.
This is not a guarantee against an arbitrary noncooperating same-account
process or power loss; Windows runtime remains unverified in this increment.

Open the `Project.MyProject::MainBody` catalog entry with the server-issued
writer token. In an object-free integrated project, an admitted local
common C# entry implementation hosts both the first schema/object and
function creation forms: no dummy schema or object is introduced. The
same target-only negotiation and exact confirmed declaration claims apply
even when the two forms share a window. Other projects retain the existing
local leaf-object anchor. The confirmed history, not the starter source
directory, owns subsequent changes. New declarations are visible through
the common catalog and are reconstructed only on explicit Build. Restart
uses `--resume-project-overlay-test STORE PORT` and does not require the
starter source to be present. To build or execute authored revisions use
the existing exact-revision `--inspect-overlay-authored` and separately
approved explicit Build/Run commands, not ordinary Save.

The cumulative `--approved` acceptance includes a new initialized project,
no-overwrite refusal, simultaneous cross-kind creation drafts and resolution,
ordinary field Save, target-specific implementation, source-offline replay,
and actual explicit Build/Run with the confirmed value. The focused
`--initialization-only` option runs just this case.

#### Independent local editor documents and tab workspace

The TargetCollaborationProbe no longer records panel subscriptions. The
server holds the authorized participant session, confirmed revision journal
and bounded event replay queue. A selected missing document is fetched with
`POST /api/read` (stateless selected read with an exact session event cursor);
there is no `/api/open` or `/api/close` transition. Showing/hiding cached
panels is **local only**, with zero HTTP requests. Clean hidden documents
may be evicted when the local cache exceeds 128; dirty/negotiating documents
are never evicted. Subsequent missing data is read on demand.

The browser keeps a per-object local index of actual net dirty fields and
a separate index of virtual declaration claims. Proposal processing first
looks up the announced object/claim IDs, then compares only those local
drafts with exact stable affected targets (including graph descendants,
compound paths, schema-group consumers and dependency guards). A missing
or disjoint local change passes immediately. Draft values and dirty lists
are not sent. A hidden panel's overlapping draft remains actionable in
the local closed-draft area: approve or rebut without telling the server
whether the document is visible. A confirmed value updates cached
documents even when hidden; stale local edits keep their original base.
Authorized clients that have never read the target still receive the
target-only proposal and confirmed delta. Reader roles do not vote.
Restricted roles receive only authorized object/field events.

Snapshot responses bind their event cursor; committed deltas received
during a read are applied only if newer than that document's snapshot.
Negotiation notices are processed without waiting for missing document
reads. The structural graph author waits for its exact committed relation
event cursor before dependent structural controls become usable; unrelated
documents remain usable. Replay overflow/invalid cursor forces a new
authenticated session rather than skipping changes. Joining or departing
a writer cancels affected outstanding negotiations because peer consent
membership changed, not because a panel was shown or hidden.

The browser remembers up to 64 visible subject IDs in visual order in
tab-scoped `sessionStorage`, keyed by private store identity and authenticated
participant. Only currently authorized subjects are restored, with parallel
first reads. Draft text, tokens and revisions are not persisted in that
layout. During a transport failure the same tab retains its local drafts,
disables Save and enables reconnect. Reconnect first releases the prior
session if possible, authenticates to the same store/role, refreshes visible
and dirty cached documents from exact current data, and retains pre-failure
draft bases. Incompatible or missing fields are parked and cannot save.
An old draft after a concurrent commit remains stale until explicit
chosen reconciliation. A different role/store cannot reuse cached
documents. Explicit disconnect still requires saving/cancelling outstanding
local drafts and proposals. Page reload/browser termination does not
persist draft text; leave warning and pagehide release are best effort.

The full .NET command includes the local workspace section: repeated cached
open/close with no requests, unopened-writer automatic pass, hidden draft
rebut/consent, unrelated sibling merge, grouped closed descendant conflict,
same-subject delayed read and confirmed-delta convergence, permission
checks, replay rejection and reconnect without losing a stale hidden draft,
plus the existing restart and layout restoration scenarios. Old Python
scripts exercising panel registration/lost close are not current protocol
tests. Production identity, multi-user stress, dynamic ACL revocation and
durable draft persistence are not claimed.

#### Passive confirmed history

For full-project integrated writer/reader roles, **확정 이력** opens a
read-only panel, not an approval or Review dialog. It requests a page of ten
recent confirmed revisions, subject to current read authority, on demand; **이전 기록** pages backward
and **최근 새로고침** fetches the current page from the start. Saving in
another panel does not wait for the history request, and no history request
is added to ordinary Save.

The server retains a bounded index of the most recent 256 validated
journal transactions using the exact previous state available at append
or replay. Existing frame format, source bytes and final commit verification
are unchanged. Each entry shows the revision, recorded author role, readable
subject/field/body/cell labels, and before/after previews. All changes in a
group share one revision; a group removal and its Undo are distinct
confirmed transactions. A target without a stored previous value says
**이전 값 미기록**, rather than inferring a virtual default. Timestamps and
individual session identities were not recorded in existing frames and
are not invented or added to the journal by this feature.

No unconfirmed input, proposed value, dirty list or session token is part of
the history. Limited roles have no history access; even for full roles an
entire transaction is omitted if any of its targets falls outside current
read authority. The response is limited to 20 revisions per page (the
browser uses ten), with up to 32 changed targets per transaction and
512-character value previews. Larger groups and previews are explicitly
marked. Older records beyond the 256-transaction window remain on disk
but are not reconstructed by this panel. Restart rebuilds the index
during the existing verified journal replay, without rereading original
sources. This is a bounded history viewer, not a history-edit or rollback
command.

The cumulative acceptance verifies actual scalar Save before/after, grouped
removal and Undo, absent previous values on declaration creation, pagination,
permission refusal, unchanged drafts and concurrent panel Save during a
delayed history response, plus replay on restart. The original harness's
`--history-only` option runs the focused case.

#### Integrated project performance acceptance

The same `--approved` command now includes a bounded performance scenario.
It extends the existing integrated real-format project with 10 or 400
local objects using the same two-field schema (15 or 405 local objects
in total, plus the unchanged external pack). The actual browser connects,
opens six explicitly selected object windows, reopens one and saves one
integer field while a separate reader watches. Each size runs twice in
small/large/large/small order with fresh stores and six saves per run.
No explicit Build or Run is included in these measurements.

The evidence directory receives `integrated-performance.json`, containing
raw samples, median and nearest-rank p95 (the maximum at small sample
counts). It separates:

- Host approval inspection and fresh server admission (including process
  startup/HTTP readiness), browser connection/bootstrap, first window
  click-to-editable, and six parallel open-to-all-editable.
- Warm selected-window reopen, Save click-to-author-editable,
  Save click-to-completed submit HTTP response (the verified durable
  journal append has already returned), and click-to-peer-confirmed DOM.
  Peer timing includes the existing event polling interval; it is
  measured across two browser contexts on the same computer.
- Decoded JSON response body sizes for bootstrap, one selected open and
  the propose/submit pair; these are not TCP/wire byte counts. Each
  journal record is checked for the one intended field, revision,
  length and checksum; the baseline and original source bytes must
  remain identical. Reopening after restart must return the final value.

Timing runs do not use syscall tracing. On Linux, separate short traced
runs at both sizes assert no original-source opens after server readiness,
no additional executable launch or project DLL/csc.dll open, and no
original-source open at restart. Store identity/metadata checks and
journal writes remain enabled. Windows runs the same browser/byte/replay
checks, but does not claim equivalent syscall instrumentation. This
is not a proof of arbitrary-project or native Windows performance.
There is deliberately no machine-dependent wall-clock threshold; the
test fails on incorrect state, extra journal changes or size-dependent
record/selected-object response growth. The raw timings expose scaling
and outliers for comparison rather than masking them.

The native .NET command includes this timing scenario; no second
invocation is needed. The historical Python regression remains available
for separate comparison, including its direct `--performance-only` diagnostic:

```powershell
$env:CONFECTORY_DOTNET = (Get-Command dotnet).Source
python headless-core/probes/reconstruction_overlay.py (Join-Path $env:TEMP ('perf-evidence-' + [guid]::NewGuid().ToString('N'))) --approved --performance-only
```

The other focused options such as `--initialization-only`,
`--panels-only` and `--history-only` belong to the historical Python harness, not the native
.NET application. On Linux use the repository's isolated browser runner for
direct harness invocations.

The optional final target argument defaults to `portable` for existing
callers. It must be one of the project's approved mappings. Windows
maps to the original portable CLR target, retaining the `windows`
body selection; Linux maps to the original Linux launcher target and
requires a Linux build host. The Builder selects the explicit target
body when present and uses `common` only when it is absent. A broken
explicit body fails compilation. An abstract function uses a provider
resolved by the existing Planner, including explicit import scopes.

One selected source root may contain sibling registered packs. A
project in a nested directory can register them by leading `../`
segments that stay inside that root. Only those declared manifests,
elements, and body records are observed, never a directory scan.
All captured files and target mappings are included in the approval
digest. Namespaces, dependency references and consumer scopes use
the existing Registry and Planner. The original version expectation
warning semantics are retained; the exact selected bytes are pinned
even when those warnings are emitted.

The same `--approved` acceptance covers a three-pack transitive
dependency with an abstract contract, actual target-specific and
common fallback output, wrong target mapping and missing dependency
refusal, wrong pack ID and escaping registry refusal, and a compile
failure from an explicitly invalid Windows-specific body. On Linux
it runs all three managed/launcher targets. On Windows the test runs
portable and windows and checks the existing Linux-host restriction.

### Confirmed authored text edits

Add `--authored` to the existing inspect and approved-import
commands to opt in to authored source editing. The approval digest
includes this capability, so an approval for the declaration-only
mode cannot authorize authored editing (and vice versa).

The browser exposes targets using the real implementation ID and
`body:<variant>` for each direct local C# body, or
`node:<qualified-node-id>` for an existing authored node in the
selected Blueprint. Each text target has its own confirmed version.
Foreign packs remain read-only. Without the additional compound-child scope below, the selected
compound and all of its descendant code nodes are excluded from the
editable target set. Nodes outside that compound retain their exact source identity
through deletion and Undo.

The current editor accepts UTF-8 text up to 64 KiB without a leading
BOM or embedded NUL. Browser textarea editing normalizes line endings
to LF; an unchanged textarea does not create a delta. Reconstruction
preserves the original body BOM and uses the existing lossless node
source-token replacement, keeping its definition hash and surrounding
JSON bytes. Reconstruction retains the exact graph bytes when there is
no structural delta. Ordinary Save appends only the approved target text to the
confirmed journal. It does not compile, modify a graph, or write the
original source. Invalid C# is valid saved text.

After stopping the server, an operator can inspect exact confirmed
authored changes at the selected revision:

```powershell
dotnet $probe --inspect-overlay-authored $fixture $revision $digest
```

This local CLI returns the changed confirmed source texts and a
separate `sourceApproval` digest binding the baseline identity, exact
revision, all confirmed values/versions and source changes. Review
the trusted text before supplying that digest explicitly:

```powershell
dotnet $probe --build-overlay-approved-test $fixture $revision $digest portable $sourceDigest
dotnet $probe --run-overlay-approved-test $fixture $revision $digest portable $sourceDigest
```

The original approval alone cannot compile or run changed source.
The source approval becomes stale when the confirmed state changes.
Build-only does not run the application. Failed compilation creates
no successful receipt and leaves previously successful artifacts
intact. A text edit restored to the original approved bytes requires
no additional source approval. There is no browser code-execution
endpoint or automatic approval. The operator is responsible for
trusting the local authored code; this is not a sandbox.

The existing `reconstruction_overlay.py --approved` acceptance now
also covers authored text proposals and rejection, local dirty
tracking, conflicting/stale drafts,
independent compound removal, confirmed source inspection and
explicit approval, invalid code persistence and compile diagnostics,
last-good executable preservation, correction and restart. Native
Windows runtime of this extension remains unverified here.

### Compound child text and structural overlap

For the selected Blueprint, add `--compound-children` after
`--authored` to both the inspect and approved-import commands.
This capability is included in the approval digest. Older authored
stores retain their original non-child editing scope.

The selected compound's structural target and its descendant text
targets form a semantic overlap relation. A structural proposal
includes the group ID and affected child target IDs with their
confirmed versions; a child proposal includes its own ID and the
ancestor group's confirmed version. No proposed values, hashes of
drafts or dirty lists enter preflight. Each browser compares those
targets with its own local drafts. An overlap requires an explicit
approve/rebut decision; unrelated targets pass automatically.

The server reserves overlapping proposals and rechecks the exact
target and structural dependency versions at vote and commit.
Sibling child edits remain independent. Removal and group Undo
each append one group presence change. They do not overwrite or
increment the child text fields. Replay rejects a child write while
the group's confirmed presence is false, as does the live protocol.

Approving removal while a child has a local draft parks that draft
in the current browser. The text is visible but its input and Save
are disabled until the group is restored. Undo restores the retained
confirmed child source; the local draft remains in that same browser.
A draft based on an earlier ancestor version is stale. The editor
offers an explicit `기준 갱신` action that keeps its text and updates
its basis, or the user can cancel the draft. An own group deletion
with a local dirty child must settle that child first. Browser reload
does not currently persist parked local drafts.

After a server restart, the removed graph and the last confirmed
child text are both replayed. Group Undo restores the exact graph
with the last confirmed child bodies. Reconstruction and the
explicit source-approval digest consume those confirmed texts,
including retained records. No compile or whole-project source
observation takes place on ordinary Save.

The existing `reconstruction_overlay.py --approved` acceptance
includes two-writer child rebuttal and consent, sibling text commits,
parked draft preservation, stale ancestor version refusal, grouped
journal entries, removal/restart/Undo and actual approved execution
of the retained child bodies. Native Windows runtime remains
unverified here.

### Schema-backed field addition

Add `--schema-fields` as the final option to the inspect and
approved-import commands (after any authored/compound-child flags).
This capability is bound to the host approval digest. The initial
supported slice is a local named schema with no parent, registered
descendants, default metadata, or other known schema consumers,
and exactly one directly applying local object with no parent or
descendants and no competing schema. Foreign, shared, inherited,
nominal-signature and compound/reference-consumed schemas are
excluded from this operation.

Eligible objects have an addition target
`(object ID, schema:add:<schema ID>)`. The browser supplies a new
field name, primitive type (int/string/bool) and explicit initial
object value. The schema declaration and initial value are one
atomic journal field addition; the operation does not create a schema
default for other instances. Preflight carries only that stable
object/schema target and its version. Conflicting additions to the
same target require local approval/rebuttal; unrelated scalar
targets and additions to other eligible schemas are independent.
The server checks a precomputed reserved-name index and the existing
field grammar and primitive validator. Ordinary Save appends just
the confirmed addition record, with no original file write or
whole-project registry observation.

Without the additional dynamic-field capability below, this slot is
single-use per eligible schema/object pair. After confirmation the new
name/type/value are visible in that object's addition card. Subsequent
edits and further additions require the dynamic-field capability.
Rename, removal and Undo are not supported. The slot rejects stale or repeated
requests and cannot be used to overwrite an existing field. Existing
ordinary scalar targets remain editable.

An explicit approved Build replays the pair addition into the
private reconstructed source using the existing schema insertion
and direct data insertion validators. The normal Builder validates
the resulting registry and generates the pack outputs. The original
declarations and confirmed store stay unchanged by Build. The
`reconstruction_overlay.py --approved` acceptance includes integer,
string and boolean additions, conflicting and stale requests,
shared/inherited/foreign ownership refusal, unrelated scalar edits,
restart and actual linked catalog checks. Native Windows execution
of this new scope has not been verified here.

#### Dynamic field targets (opt-in)

Add `--dynamic-fields` **after** `--schema-fields` to both host
inspection and approved import. This is a separate digest-bound
capability; existing single-slot stores retain their previous behavior
and are not migrated.

In dynamic mode the schema card is a reusable creation form, not a
savable target. Each new field uses the actual `(object ID, field name)`
identity at version zero. The client holds the definition and initial value
until target-only negotiation succeeds. Independent names can commit
concurrently; a matching unsaved name requires approval/rebuttal on the
receiver. A grant is checked again against its exact target and revision.
The first confirmed journal record contains the field definition and its
initial value together. The server's loaded field index and open read
projection then expose that immutable type and the editable actual field
at version one. Later edits use its normal value control and retain the
definition. An overlapped draft is retained; a duplicate creation at
version zero is stale, not an implicit edit. A client that automatically
approved before starting a new same-name draft retains that draft, but
cannot commit it over the now-existing field.

Explicit Build replays all confirmed dynamic definitions and latest values
into the private reconstructed project using existing schema/data
validators. The authored-source approval also binds every dynamic field.
Save neither reloads nor rewrites the original project. This still admits
only independently owned eligible schema/object pairs; shared or inherited
schemas, rename/type migration, deletion and grouped field Undo require
separate dependency proofs and are not supported. The legacy editor,
ordinary legacy file reads and direct source Save do not consume this
overlay automatically.

The cumulative approved acceptance covers concurrent int/string creation,
same-name boolean rejection and consent, immediate and post-restart
ordinary value editing, stale creation, read-only controls, no source
reads during Save, unchanged original bytes and actual Build catalog.
Linux Chromium is tested; native Windows execution of this increment
remains pending.

### Confirmed object creation (opt-in)

Append `--object-create=Pack.Namespace::ExistingSchema` to the
approved inspection and import commands. This separately digest-bound
capability selects **one existing local schema**. It requires the
independent-schema/sole-local-leaf eligibility described above, with 1–32
single int/string/bool fields and no schema defaults. It cannot be combined
with `--schema-fields`: creating another consumer invalidates the earlier
sole-consumer proof for changing that schema. No schema is changed by object
creation.

Open the existing anchor object to find the `object:new` form. Enter an
explicit new local name (uppercase initial, lowercase ASCII letters/digits
thereafter, at most 32 characters) and an initial value for every field.
Names are checked against all registered local IDs and captured
reconstruction path collisions, including case-insensitive differences.
Only the proposed anchor/target ID `object:create:<name>`, version zero
and negotiation metadata leave the browser before agreement. Same-name
drafts require local approval/rebuttal; different names are independent.

A successful Save durably appends **one atomic commit** containing an
immutable creation marker and every initial field at its actual qualified
object/field identity, version one. No source tree read or write, compiler,
or whole-project registry reconstruction occurs. The initial field set
must exactly match the admitted schema. Subsequent edits use the ordinary
individual field target and version; a second creation of the same name
is stale. Full-project writer and reader roles receive a confirmed catalog
identity and can open the new object; the limited role receives neither
identity nor values. Unopened clients discover confirmed objects without
receiving their unrequested values. Reconnect restores the catalog and
values by replay.

Explicit approved Build reconstructs the immutable source baseline in the
private workspace, adds one declaration and manifest registration per new
object (including an explicit `always` root for this probe so the linked
catalog includes it), and verifies all reconstructed values using the
legacy parser and registry before the original Builder. It uses each
object's latest confirmed fields. Original files and the journal remain
unchanged by Build.

Scope remains a local trusted-project validation mode, not general project
creation or source export. Object deletion, rename, reference-valued or
inherited schemas, shared-schema mutation and Undo are deferred. The
cumulative `reconstruction_overlay.py --approved` test verifies concurrent
creation, same-ID rebuttal/approval, stale and unauthorized rejection,
zero source reads on Save, replay and packaged Run consuming the new
object. Native Windows execution of this increment remains pending.

### Atomic new schema plus object (opt-in)

Append `--schema-object-create=Pack.Namespace::ExistingLocalLeaf` to
the approved inspection and import commands. The selected existing local
leaf is only the collaboration anchor; its schema and data are not changed.
This is a distinct approval scope from existing-schema creation and schema
mutation. The new declarations are independently owned by the admitted
project namespace. The two names use the same narrow ASCII local identifier
boundary as object creation. Both must be different and must not collide
with captured element IDs or source paths.

The creation form supports up to three typed int/string/bool field rows
(the validated journal contract supports 1–32). Enter both new names and
one or more definitions with explicit initial values. No UI input leaves
the browser before a proposal. The preflight target is
`(anchor ID, pair:create:<schema-name>:<object-name>, version 0)`:
both names are semantic identities, not field definitions or values.
Receiving clients compare either name against their own drafts, even if
one draft uses an ID for a schema and the other for an object. Independent
pairs can proceed concurrently. A pending overlap is rejected without
changing either draft; the first proposal still requires applicable local
approval/rebuttal.

One confirmed journal transaction contains the definition/initial values,
immutable declaration claims for both qualified IDs, and the object's
individual field targets at version one. The claims prevent cross-kind
reuse and conflicting pairs after restart as well as during live sessions.
Only full-project roles receive creation proposal and confirmed catalog identities, even if a limited reader can open the anchor. An authorized open displays the schema ID, field types and current
values. Ordinary editing uses the actual object/field target. Reuse and
local field evolution are described below. General schema browsing,
rename, grouped creation Undo and arbitrary namespace creation
remain unsupported; field removal is limited to the reference-closed scope below. These limitations do not alter
the original source or existing legacy editor.

Explicit Build reconstructs both declarations, verifies the schema and
object against the exact confirmed revision, then uses the original pack
Builder. The cumulative approved acceptance checks real catalog and Run
output, independent and overlapping pairs, cross-kind and namespace
rejection, invalid definitions, replay and ordinary edits. Linux
Chromium is verified; native Windows execution is pending.

#### Reuse and evolve confirmed local schemas

The same `--schema-object-create` scope now exposes its confirmed schemas
in the anchor's creation form. Select **reuse** to create another local
object using a confirmed schema and supply the current typed fields.
Select **field addition** to add one primitive field and the explicit
initial value to every current consumer. No legacy declaration or unrelated
schema is mutated.

The schema's immutable declaration claim identifies its original owner;
a versioned schema-state target records its current field definition and
consumer count. A structural transaction checks that exact schema version,
writes its marker, affected object fields, any new immutable object claim
and the schema-state update in one journal commit. On Save the server uses
only this affected schema's state, not the full project registry. Replay
and explicit Build use the same validation rules and current definition.
The schema is reconstructed once, before any of its additional objects.

Proposal keys `reuse:create:<schema>:<object>` and
`schema:field:<schema>:<field>` carry only target identities and the
schema-state version, never draft values. Same-schema structural changes
are conservatively serialized: a stale definition is rejected and the
local draft is retained. Independent schemas and ordinary value edits
remain separate targets. A field proposal announces the schema field and
every affected object field ID/version, including to authorized writers
with only a consumer window open. No initial values are sent in proposals.
Successful confirmation updates the authorized schema catalog and publishes
one batch of newly created fields to each session, filtered to permitted
open object windows. Limited roles do not receive creation information.

**Dependency rule:** a field addition is admitted only if the exact indexed
consumer set matches the confirmed schema-state count, all consumers have
matching immutable local declaration claims or the admitted imported proof
below, and the new field is absent from each. The same explicit initial value is stored as an
individual version-one value for each consumer in that atomic journal
record; there is no implicit schema default or rewrite of existing data.
Any uncertainty is refused. A concurrent reuse changes the schema-state
version, so a stale proposal must be retried, and pending structural
operations for that schema cannot overlap. Transactions exceeding the
existing 1 MiB journal frame limit fail before any append; no partial
migration is attempted.

New overlay-created schemas and the limited imported subset below are
admitted. External/inherited or unproven schemas remain read-only for
structural operations. Rename, type migration and arbitrary references remain unsupported; field
removal/Undo is limited to the reference-closed scope below. The cumulative approved acceptance checks multiple
consumers, target-only notification to an affected-window-only writer,
preserved independent drafts, stale reuse refusal, exact atomic journal
fields, replay and actual Build/Run. Native Windows remains unverified.

#### Existing local shared schema additions

The same opt-in approved project and `--schema-object-create` scope
admits existing local shared schemas for **field addition** and, under the closed reference proof below, eligible existing object deletion/Undo. At
admission/replay, exact captured declarations seed the existing semantic
consumer index. A schema must have at least two consumers, 1–31 explicit
single general `int`, `string` or `bool` fields, no parent or schema
defaults, and only local direct leaf objects using that schema alone.
Every consumer must have an explicit, admissible value for each field and
no additional field/module/include/contain relationship. Schema descendants,
consumer descendants, nominal schema references in fields/signatures/imports
or containment, and external consumers exclude the candidate. The proof
is bound to the actual authorized writable baseline projection; no original
source is consulted or re-parsed during ordinary Save. The imported
schema capability is reconstructed from identical pinned input bytes on
restart rather than stored as a mutable client claim.

The existing anchor form lists eligible imported schema names as
`imported, field addition only` or lists the exact eligible object delete/Undo IDs. The same target-only negotiation identifies
the schema field and every consumer field; the other client's local draft
comparison and explicit rebuttal behavior is unchanged. A successful
atomic journal record adds the definition, independent initial values for
every consumer and the schema-state revision; the existing objects
immediately expose their own typed editable fields. Subsequent edits and
a second addition after replay use the same revision system. No source
file, manifest, registered external pack or build artifact is replaced by
Save. Explicit Build reconstructs the original schema once per added
field and inserts the latest confirmed values using the existing
schema/data validators in a private build tree, then executes the original
Builder. This is not a source export or a live code migration.

The cumulative `--approved` test imports a shared schema with two original
objects, rejects an inherited consumer graph and unsupported imported
remove/reuse/delete commands in the opaque authored scope, tests same-target rebuttal without writes,
consumer-only target approval, independent dirty value saves, stale
version refusal, exact journal grouping, restart with the original source
unavailable, further addition and actual Build/Run. Linux Chromium and
source-read/compiler/project-DLL trace checks apply. Native Windows
execution of this increment is pending. Imported single-consumer schemas,
inherited/mixed/external schema evolution, imported object creation/reuse, unsupported imported object deletion/Undo, field removal and general reference migration are outside
this slice; earlier direct/specialized paths are unchanged.

#### Reference-closed field removal and grouped Undo

Removal is intentionally much narrower than addition. For overlay-created
local primitive fields, the capture must prove a closed execution scope:
no authored editing, no Blueprint, no external project pack (apart from
the embedded existing .NET target), and every admitted authored C# body
must be a literal-only return statement. This conservative proof is
computed from the exact approved captured inputs at open/replay, not by
scanning source during Save. A project with a dynamic catalog read or any
other opaque executable code receives `reference_unverified` instead.
This is not a general-purpose C# dependency analysis or permission to
remove fields from an imported schema.

The anchor form has explicit **field removal** and **grouped Undo**
operations. The proposal names the schema field and exact existing
consumer-field IDs and revisions; the server derives the values to archive
from confirmed state only. The client never sends other windows' drafts
or supplies Undo values. Every consumer is verified using its immutable
schema claim and the applied dependency index. The atomic removal record
contains the schema definition update, tombstones at all existing field
targets and one immutable archive of their last confirmed typed values.
Undo restores that definition and each archived value in one transaction,
advancing the same field revisions. Explicit Build uses only the current
active schema and fields, not the archived values.

Open clients with overlapping drafts can approve or rebut; independent
drafts remain editable. An approved removal parks a dirty local value,
disables its Save and preserves it until cancellation or restoration.
Restoration does not silently rebase that draft. A stale Save is rejected,
and an explicit base refresh or draft cancellation is required. Local
drafts themselves do not persist across a discarded browser session.

The current slice admits one remove/restore cycle per field. It refuses
last-field removal, reuse of a schema with outstanding removal Undo,
re-addition of an archived name, and operations crossing unknown
references or ownership boundaries. This ensures exact restoration is
not made ambiguous by a new consumer or reused field identity. No general
schema/element deletion, type migration, or source export is introduced.

#### Reference-closed object deletion and grouped Undo

In the same closed reference-proof scope, objects created in the approved
overlay and eligible imported existing objects can now be deleted and
restored repeatedly. Imported candidates must first satisfy the shared
primitive schema admission above, and then the same closed execution
proof plus absence of semantic incoming references in the admitted
declarations: parent, uses/contains, module/provider/import edges, nominal
types and nested typed reference data. Any opaque declaration metadata
excludes imported deletion in this slice. The
project entry, target and anchor identities are excluded. The original
registration and schema use constitute the immutable imported declaration
claim; neither is rewritten by Save. Objects referenced by other
declarations, unproven schemas, opaque authored code or external packs
remain refused. The source project is never changed.

The anchor form offers explicit **object deletion** and **object deletion
grouped Undo**. Both address the stable target
`object:presence:<schema>:<object>` and the confirmed schema-state basis.
The target-only announcement includes the schema consumer edge, object
presence and all its current field identities/revisions. No draft or prior
values travel in preflight. A writer with only the object's window open
can rebut or approve; a draft of an unrelated object is independent.

The journal retains the immutable declaration claim and schema edge
identity. Deletion atomically changes presence, writes field tombstones,
archives the object's exact typed values and decrements active consumer
state. Restoration advances the same presence and field revisions and
uses the archive for that specific deletion cycle. Repeated deletion
archives the latest confirmed values, not the values from the first
deletion. Active consumer membership is reconstructed only from validated
applied records. Removed objects are excluded from the catalog, Open and
ordinary Save; already-open dirty values are parked locally. An exact old
creation retry cannot advertise a currently deleted object.

While an object is deleted, schema field changes are refused with
`pending_object_undo` to keep its exact archive restorable. Reuse of the
unchanged schema remains possible. Object deletion is also blocked while
a field Undo is outstanding. Explicit Build reconstructs the active
objects only, retaining the schema declaration even if its original
owner is deleted. For imported objects it omits the exact object
registration, source and any matching always-include entries from the
private Build tree; the manifest is reconstructed from the admitted parser
model and checked for equivalent unrelated meaning. Undo reconstructs the
original declaration and schema edge with the last confirmed typed values
(including fields added before removal). No permanent destructive purge,
source write-back, reference migration or arbitrary imported deletion is
performed.

The approved cumulative acceptance verifies repeated delete/Undo, actual
Build/Run with the original schema owner omitted and then restored,
independent edits, stale revisions, parked drafts and reference refusal.
It also verifies existing shared objects, typed reference rejection,
consumer-only rebuttal/approval, a field added before removal, repeated
Undo using the newest archive, source/manifest byte preservation and
actual Build/Run with the imported registration omitted and restored.
Native Windows execution remains pending.


#### Insert an authored code cell on an admitted serial edge

The existing approved `--authored --compound-children` scope additionally
exposes insertion positions for the selected registered, locally owned
serial Blueprint. The initial admitted graph is unchanged until Save.
At admission, an insertion is eligible only for a root `next` execution
edge with a single outgoing continuation that is exactly unchanged when
the selected compound is removed. The core reserves at most sixteen
such positions (within the native 256-cell limit) and a deterministic
fresh node ID and node-record path for each; existing IDs, paths and
path-prefix collisions are excluded. The original node-definition and
assembly machinery validates the combined insertion graph in both
compound states without compiling or executing it. Other graph profiles,
nested insertions, argument/return/branch cells and uncertain input
remain unsupported. This is not a general graph editor.

The browser shows the exact predecessor → successor insertion position.
The local text draft is not transmitted during typing. Proposal/vote
identify that edge only; a second editor of the same position can rebut
or approve, while unrelated source edits proceed independently.
Confirmation atomically records the insertion marker and the initial
code text at a separate stable `node:<id>` target. The slot is one-shot,
and the confirmed cell is immediately editable as an ordinary source
field. The confirmed graph splits the original edge into predecessor →
new parameterless `void` code node → successor, preserving existing
nodes, bindings, exits and other edges. The graph projection and new
field are published only after the durable journal append. Save does
not lower/compile the project or access source files/project DLLs.

Replay derives the same admitted slots from the immutable approved
baseline and validates the exact two-target transaction. Explicit Build
materializes the native graph edit and creates the new node JSON record
with the original lowerer's validated definition hash in the private
reconstruction tree. It requires a separately requested exact confirmed
authored-source approval for the inserted text, including later edits;
invalid C# fails the explicit Build and does not replace prior artifacts.
No original declaration or node file is changed. Existing group removal
and Undo preserve insertions on invariant edges. Inserted cells can now
be deleted and restored by the lifecycle operation below. Repeated
insertion at an already consumed position remains unsupported; Undo
restores the stable cell instead.

The cumulative approved test exercises one root insertion position,
same-target rebuttal/approval, independent source edit, confirmed
editable new cell, restart, original compound removal/Undo and actual
Build/Run before and after invalid-code correction. Native Windows
execution remains pending; the win-x64 build is checked separately.


#### Serial code cell deletion and grouped Undo

An inserted code cell has a separate stable `cell:presence:<id>`
semantic target in addition to its retained `node:<id>` source target.
Initial presence is implicitly true at version zero, preserving the
original two-target insertion record and compatibility with earlier
journals. A deletion or Undo is one confirmed revision which changes
only presence; it never clears or reverts source text. The private
reconstruction graph either splits the admitted edge through the
cell or reconnects it to the original successor. Repeated deletion
and restoration advance the same presence revision.

The same scope admits a narrowly proven subset of original ordinary
root code cells: parameterless void action, no extra node metadata,
no value references, non-entry, one plain next edge in and out, both
edges invariant under selected-compound removal. Existing candidates
are nonadjacent, and the native lowerer verifies admitted combinations
with both compound states and nonoverlapping insertions at open/replay.
No new data pins, branches or compound semantics are inferred. An
existing cell and an incident insertion slot are versioned related
targets: they cannot race, and deletion is refused after the adjacent
slot has been claimed, even if that inserted cell is temporarily absent.
Conversely that slot cannot be inserted while the existing cell is
absent. Independent positions remain available.

The lifecycle and source targets carry each other's current revisions
in target-only preflight; a client compares its own local dirty state
and may approve or rebut. While a cell is absent, the retained source
is displayed but not writable. Restore preserves an overlapping dirty
draft without silently rebasing it: the old presence basis cannot
authorize a later source Save. There is no compiler, lowering, source
access or full project scan in ordinary Save. Explicit reconstruction
keeps the authored record (and current exact-source approval requirement)
even when the node is absent from the executable graph. On Undo the
current confirmed source is attached to the same stable ID and edges.

The expanded approved fixture tests two independent insertion positions
on the same native serial chain, insertion versus existing-cell
deletion overlap, an eligible original cell and an inserted cell
removed together with independent edits surviving, restart and repeated
Undo, stale dirty draft rejection, and actual Build/Run with correct
execution order and retained authored records. The original approved
compound and insertion tests remain unchanged. The expanded fixture is
a disposable test input emitted by
`--emit-overlay-blueprint-lifecycle-fixture`, not a real-project
migration. Arbitrary nested cells, typed/data-connected nodes, branch
editing, adjacent original-cell removal, repeated insertion of a new
ID at an already claimed slot and native Windows execution are not
supported by this proof.


#### Create a local typed function and common implementation

In the existing exact-approved `--authored` mode (including the combined pair-creation scope described below), the probe exposes a **new
function + common implementation + entry import** form on the admitted
local entry implementation. The existing entry must have a direct
local self-provided function contract and a single common C# body.
The command explicitly adds an import to that caller; it does not
silently change the entry body or choose a new entry. The common body
uses the existing target/common selection rules. The original project,
registered external packs and their source files are never modified.

The new function name is a restricted simple local ID. The generated
implementation uses the disjoint `<Name>_Body` ID, with both IDs and
the caller's import alias checked against the exact admission
reservations and fixed source paths. Up to four named by-value
`int`, `bool` or `string` inputs and those return types or `void`
are supported. The original declaration parser checks the signature,
reserved identifiers and parameter uniqueness; body text has the
existing UTF-8 size/envelope limits and need not compile on Save.
The contract and import are read-only after creation.

Local typing is not transmitted. Proposal and vote identify only the
creation, contract, body and import targets with revisions. An exact
four-target journal transaction confirms the contract, editable common
body and import together. Same-name proposals collide; independently
named creations can coexist. The full project roles receive both new
catalog identities, while the limited role cannot open them. The
caller receives the confirmed read-only import separately, preserving
its own dirty body. Replay recreates the catalog and body fields
from the validated journal, without opening original files.

Explicit inspection of the confirmed revision shows the new
declarations, signatures, caller imports and authored text. The
existing exact source-approval digest covers the entire confirmed
state and new body text; no automatic execution or approval follows
Save. Explicit Build reconstructs the native `.celem` function and
implementation, `.csbody`, manifest registrations and caller import
in a private tree, then uses the original Builder and target. Editing
the entry body can invoke the new contract through its declared
`calls.<Name>.Invoke(...)` import. Failed explicit compilation
does not replace prior artifacts.

The cumulative approved harness creates two independent typed functions,
rejects reserved/duplicate/invalid declarations and unprivileged
access, edits a new body and invokes both through the original entry
using the actual Builder. Restart, invalid source, prior artifact
execution and corrected Build/Run are verified on Linux. Native Windows
execution remains pending; win-x64 build is checked separately.
Arbitrary caller choice, contract mutation or deletion, imported
function creation, standalone unlinked functions, nominal/ref/out/array
contracts and authored Blueprint function declaration are outside this
narrow slice.


#### Windows/Linux bodies on a shared function contract

In exact-approved `--authored` projects with the existing declared
Windows/Linux target mappings, eligible local direct C# implementations
now expose their missing `body:windows` and `body:linux` targets.
This includes both admitted original implementations and newly
confirmed function declarations. The original function ID, provider
and typed contract stay unchanged. Admission requires an existing
common C# body and a direct local provider, with no inherited or
Blueprint body; external packs and uncertain paths are excluded.
Original registered specialized bodies retain their existing ordinary
source editing behavior.

An absent specialization is a virtual version-zero editable field.
The first successful Save adds the exact semantic body target and
text in one journal record; later edits advance the same revision.
Windows, Linux and common texts are distinct targets. A client can
edit them independently, while same-target rebuttal and stale-version
rejection preserve the other client's draft. No C# compilation,
source-file rewrite, whole-project read or DLL access is introduced
into Save. Replay restores the actual added body fields.

Explicit confirmed-source inspection lists the newly added body
variants and current authored texts, with the exact revision-bound
source approval. Explicit Build reconstructs a native
`body windows "...";` or `body linux "...";` statement and its
source record into the private tree, checking the identical
implementation/function signature and all pre-existing body paths.
The original Builder selects the requested target's body, or
common when that variant is absent. An invalid selected
specialization fails the build; it does not fall back to common.
Prior successful artifacts remain available and other targets can
still be explicitly built with their own selected bodies.

The cumulative approved test creates a function, proves common
fallback before Linux specialization, concurrently edits Windows
and Linux, specializes an original local caller, and runs portable,
Windows-labelled and Linux targets against distinct expected output.
It verifies rejection of invalid selected Windows code, continued
portable/Linux execution and corrected Windows-target execution.
The Windows-labelled test runs the existing managed portable
packaging on Linux; it is **not** Windows native execution.
The native Linux target is skipped with an explicit refusal on a
Windows host, and the win-x64 build is checked separately.

Adding/removing arbitrary target mappings, deleting a specialized
body to restore fallback, arbitrary caller selection for creation,
and non-C# or inherited body specialization are deferred. Function
creation still explicitly attaches its import to the admitted entry
implementation; selecting a different caller needs a separate
global declaration-claim/caller-authorization and overlap contract
so two windows cannot claim the same function through different
callers.


#### Common admitted catalog and combined project editing

The project connection and Open responses now include semantic catalog
entries (`id`, declaration kind, permitted operation categories and
write availability) derived from the admitted declaration inventory
and actual editor descriptors, not demonstration IDs. Existing
project-local schema and function declarations can be opened as
read-only definition views; registered objects, authored implementations
and the selected Blueprint continue to expose their authorized
per-field editing controls through the same Open/Propose/Submit
model. The existing object ID list remains compatible. Catalog
publication is permission-filtered, including newly confirmed
objects, functions, implementations and schemas. The limited role
does not acquire new declaration access.

A single approved project can now combine
`--authored --compound-children --schema-object-create=<local anchor>`
with the selected registered Blueprint. The explicit pair mode has a
native declaration claim for every newly created schema/object;
function creation already has an immutable contract receipt. A
shared virtual declaration reservation identity connects these
without changing their persisted receipt layouts. Each preflight
checks exact claims in both namespaces of operation, and the journal
replay performs the same contextual checks. A function command is
validated by its exact four-target receipt, not by the unrelated
object field validator; mixed or malformed receipts are rejected.
Object creation and existing ordinary edit constraints are unchanged.

Cross-kind proposals notify authorized writers with either creation
anchor open, using only claimed declaration IDs and versions. Local
forms compare their own draft names, not draft contents. A name
shared by a function or schema/object draft requires local approval
or rebuttal, and concurrent proposals for the same claim are
refused. Disjoint names can be committed independently. The
read-only schema view receives committed definition updates from
the affected schema-state receipt. Authored projects do not acquire
the closed-reference deletion proof merely by combining operations.

The cumulative approved integration uses one normal-format
disposable project and one journal: opens existing schema, object,
function, implementation and Blueprint entries; checks cross-kind
name rebuttal and exact claim refusal; creates a schema/object and
function concurrently; edits their values and source independently;
adds fields to a new schema and an existing local shared schema;
inserts a native Blueprint code cell; edits the caller; restarts
with the original source unavailable; then reconstructs the exact
confirmed revision through the original Builder and runs it.
Catalog metadata and definition updates are explicitly tested,
including the limited role. No Save reads the original project or
compiles/opens a project DLL. Original bytes remain unchanged.

This is a composed, explicitly approved local editor subset, not
a full editor migration. The host still selects a proven local
pair anchor, a serial Blueprint and its compound, and the entry
caller. The older single-consumer schema-edit/creation scope is
not combined with this path; general inherited/foreign declarations,
arbitrary callers/graphs, destructive reference migration, source
export and native Windows verification remain outside this slice.

#### Automatically derived integrated admission

The opt-in `--integrated` scope removes the per-object/function/compound
ID list from host admission. Choose a **trusted disposable** project
root and its exact .cproj on the host, not in the browser. Inspect
first, then start with the printed approval digest:

```powershell
dotnet $probe --inspect-overlay-reconstruction $source $project $store --integrated
dotnet $probe --project-overlay-approved-test $source $project $store $digest 8765 --integrated
```

Do not combine this scope with the older explicit selection flags.
The digest covers the exact captured source and existing approved
tool inputs plus the derived selection. Restart derives the same
capabilities from the captured bytes and confirmed journal, not from
an external live tree. The new acceptance fixture is available from
`--emit-overlay-integrated-fixture`; it contains a separate project,
a registered pack, inherited objects, multiple local schemas and
authored functions, and two serial compound Blueprints.

* Local direct primitive values and direct local C# implementation
  bodies with a local contract use the existing verified per-target
  edit paths. A deterministic first parentless local leaf object,
  when present, supplies the existing schema/object creation command
  anchor; safe shared-schema evolution still uses the existing
  explicit consumer/dependency proof. The direct common entry caller,
  when eligible, exposes the existing function creation command.
* All admitted project and registered pack declarations have catalog
  identity/provenance. Registered pack and inherited object data are
  read-only; pack metadata and external implementation descriptors
  contain no body text. The existing limited reader does not
  automatically gain schema/pack/function access.
* Every eligible local direct common serial compound Blueprint now
  has an independent editable scope under the same journal. Each
  scope uses the namespace-qualified implementation ID plus its
  existing local node, group and edge-slot IDs; equal local IDs in
  different graphs cannot overlap. The first proven removable
  compound within each graph and its separately admitted serial
  insertion/deletion positions use the original graph model. External
  pack implementations remain read-only. Unproven graph shapes,
  inherited implementations, unsupported declaration kinds or
  inputs outside the approved root remain explicit admission failures.
  Opaque C# does not gain reference-safe destructive operations
  through automatic selection.
* Connect returns only authorized catalog IDs, capabilities,
  versioned schema descriptors and permitted schema-evolution
  metadata; not object values or function body contents. A schema
  window with the exact cached definition version reuses that
  descriptor, otherwise the server returns its current definition.
  Other opens get only the requested declaration's current fields.
  Confirmed schema changes update authorized cached descriptors even
  if the schema/creation window is closed. Local drafts and
  target-ID-only proposals remain separate; values are submitted
  only after consent and confirmed deltas are delivered after
  journal persistence.
* The same cumulative approved acceptance exercises independent
  object edits, body text edits, shared schema evolution, two
  independent Blueprint insertions with identical local edge IDs,
  readonly external/inherited declarations, schema cache reuse and
  closed-window cache updates, restart without the original source,
  and explicit real Builder/Run consuming both graphs before and
  after grouped removal/Undo of one. Save does not reread original source,
  compile or open project DLLs. Original source bytes stay intact.

This remains a loopback, host-approved bounded adapter, not general
project migration, arbitrary graph execution or production access
control. Native Windows execution of this increment requires its
own verification; win-x64 compilation is not that verification.

#### Multiple editable Blueprint scopes

The new integrated admission uses a distinct approved scope identity.
Existing single-graph integrated stores remain bound to their original
approval and journal; no implicit upgrade, new targets, or source
migration occurs on resume. A new integrated inspection lists all
editable implementations in `blueprints`; the legacy first-graph
fields remain for compatibility.

The scope index derives graph paths and editable targets from exact
captured declarations and graph/node records. The server routes
validation, proposals, source edits, independent insertion slots,
group deletion/Undo, and confirmed graph notices by implementation
ID. Every graph has a derived monotonic `graphRevision` (sum of its
confirmed group, insertion-marker and cell-presence target versions).
Normal source changes and structural changes in other graphs do not
advance it. This is a view ordering guard, not a blanket lock: the
existing exact affected-target version vector still governs overlap.

The cumulative approved test uses two real-format local Blueprint
implementations with identical local node and edge IDs. Two writers
edit both child bodies and insert at both matching positions; a
draft in the second graph does not trigger a review or modify the
first graph's grouped removal. The test restarts with the first group
removed, verifies both graphs through native lowering and explicit
Build/Run, restores the group in one confirmed operation, restarts,
and builds/runs both again. Original bytes remain untouched. This
does not introduce arbitrary graph forms or allow removing every
possible nested compound; only the existing proven serial shape,
one admitted root compound per implementation, and independently
admitted ordinary root cells/edges are writable.

#### Creating a typed Blueprint-backed function

In the automatically derived integrated project scope, the existing
entry-caller function creation form now offers a Blueprint implementation
alongside common C#. The host still admits the exact project and an
eligible local direct C# entry caller. The creation form accepts a local
function name, zero to four named by-value primitive parameters
(`int`, `bool`, `string`), and one primitive or void return type.

One confirmed journal frame registers the function contract, common
Blueprint implementation's immutable initial native graph, editable
authored result cell, and typed import in the existing entry caller.
These five targets, including the command receipt, are reserved as one
operation. The function/implementation identities are namespace-qualified;
the graph-local `result` node may repeat in other newly created functions.
A C# and Blueprint draft claiming the same declaration conflict even
though their creation command IDs differ. The pre-confirmation messages
contain only semantic target IDs and versions, never the contract payload,
graph, or authored text.

The initial graph uses the original `sync-acyclic-nested-v1` shape:
entry at the single typed code cell and a `next` edge to the native return
exit. Its parameter bindings refer to the original function inputs;
its non-void exit refers to the cell result. The native Blueprint
definition generator validates the graph and supplies the record's
definition hash without compiling C#. Empty initial source in Blueprint
mode supplies the appropriate return default (`0`, `false`, empty
string, or void). Other text, including invalid C#, is persisted as
text and only checked by explicit Build. This implementation is not a
new graph grammar or interpreter.

On confirmation the common catalog exposes a function and a Blueprint
implementation. The contract and initial topology are readable, and the
result-cell source is independently editable through the existing
collaboration and journal path. The created implementation also exposes
the bounded serial structural scope described below. The registered typed import lets the
admitted caller invoke it after the caller's own source edit. Explicit
approved reconstruction generates the actual native manifest entries,
function/implementation declarations, graph JSON and node record in the
private build tree. The original Builder/lowering and compiler consume
those files. The exact confirmed authored-source approval remains
required. No source files are changed or opened again on ordinary Save.

The cumulative approved acceptance creates and calls four functions
covering the primitive/void result types, zero/multiple inputs, initial
default values, simultaneous creations and independent cell edits,
same-name C#/Blueprint rebuttal, permissions/stale refusal, restart,
explicit native lowering/Build/Run, and failed C# compile retention.
The original project stays byte-identical. Existing C# function
creation receipts and older approved scopes are unchanged.

The creation slice keeps the typed result node and its input/return
bindings fixed. It does not yet expose arbitrary edge/branch/port
editing beyond the bounded native compound described below, signature edits, arbitrary caller
selection, nominal/ref/out/array contracts, or target-specific Blueprint
variants. Admitted existing serial compound graphs retain their prior
structural editing support. Native Windows runtime verification is
separate from the win-x64 build.

#### Serial structure for created Blueprint functions

A confirmed function creation now registers its native graph in the
same per-implementation scope index used by imported graphs. The
scope is prepared before the journal append using the exact verified
creation receipt and installed only after Apply; replay performs the
same admission in journal order. No extra journal or source writes
are introduced. Existing creation receipts retain the five targets;
no migration of stored initial graphs is required.

The initial typed result cell is mandatory. Created and admitted
imported graphs now share a dynamic index of invariant native root
serial edges. Inserting a parameterless void code cell splits one
eligible edge and publishes the two resulting insertion positions only
after the journal commit. Slot/node identity uses the namespace-qualified
implementation and stable semantic edge endpoints. Each edge can be
consumed once; the two new edges have distinct identities. The native
graph's 256-node bound (including retained cells), rather than a fixed
four-cell tail or fixed demo slot count, limits the number of insertions.
The existing native lowering and definition generator check the
changed graph and retained node hashes locally at structural admission;
source bodies are neutral for generated cells and are not compiled.
Ordinary insertion uses the same two-target receipt (slot marker and
node source), and ordinary cell deletion/Undo uses the same presence
receipt as imported graphs. When a cell is hidden, the visible serial
chain reconnects across it; result and typed input/output bindings
remain untouched. A bypass edge created only by deletion is not an
insertion target, because inserting there could make Undo order
ambiguous. Original edge identities remain available upon restore
with fresh endpoint versions.

The scope additionally offers one serial side-effect group
presence target, not a native nested compound. Group removal hides
all present side-effect cells in one confirmed change without
changing their individual presence markers or source records.
Group Undo restores the previous individually present set. Source,
presence, append and group targets use exact related-target versions
and client-local overlap checks; another graph's equal local node
IDs do not participate. The current graph projection and its
independent structural revision are shown in the read-only graph
view. A collision or unproved native shape leaves the structural
operation unavailable rather than accepting arbitrary topology.

The cumulative approved acceptance creates two typed functions,
inserts cells into both, appends a second cell to the first graph,
edits both cells, individually removes one without damaging the
other, rebuts a conflicting group removal, then removes and restores
the serial group across restarts. Both graphs are lowered and built
by the native Builder, with their original result values and
latest retained source records observed in actual execution. No
ordinary Save compiles or opens a project DLL, rereads original
source or publishes unconfirmed text. This slice does not yet admit insertion before the native entry,
across an admitted original removable compound's incident edges, inside
original nested graphs or on ambiguous bypass edges. The bounded generated
native compound described below supports its own child insertion; branch
creation, arbitrary typed ports and rerouting typed data connections remain
unsupported.

#### Dynamic native serial insertion positions

The graph scope keeps the fully expanded original native graph plus
the existing journaled cell-presence state. An indexed exact edge
is split in that graph during receipt validation; its two successors
are prepared with native definitions and retained record hashes.
Only the confirmed journal Apply installs the new graph/index entries.
Replay uses the same ordered receipts; prior fixed-slot receipts retain
their endpoint-derived IDs and source records. No parallel graph file
format or second journal is used.

Before a structural receipt is persisted, the affected graph's native
lowerer verifies the full candidate, the admitted compound removal
where applicable, and the actual visible projection. It does not
access original source files, open project DLLs or invoke the compiler.
Ordinary text Save still does not perform graph lowering. Distinct
live edges can be edited concurrently; the exact endpoint presence
versions in proposal basis reject a draft whose edge was hidden and
restored, even if its local endpoint names are identical. A consumed
edge cannot be reused. The native count bound includes hidden/retained
cells; alternative initial positions near that bound are checked
independently, with the actual committed node count enforced.

The cumulative approved integration inserts six cells into a newly
created typed graph (including before/between already inserted cells)
and three into an imported graph. Two writers negotiate both sides
of a split edge concurrently. The test rejects consumed and stale
edges and deletion-only bypass positions, exercises the existing
compound removal/Undo, restarts, and verifies both exact reconstructed
native graph order and actual compiled output. A second imported graph
is unchanged. This increment prioritizes position-independent serial
editing. The next section extends the same native edge index to
new compound graphs and their descendants.


#### Native compound creation and child editing

An admitted serial insertion position in the common graph catalog offers either a
parameterless void code cell or a native compound cell. Both choices
consume the **same** stable execution-edge target, so conflicting drafts
are compared locally without revealing the choice or its authored bodies.
The compound starts with two ordered void C# children and a native void
exit, represented by the existing native nested graph node. It preserves
the surrounding execution chain and any previously bound typed result.
Its atomic receipt contains the edge/creation marker and two qualified child
source targets. Child IDs and source paths are deterministic from the
owning implementation and the admitted edge; the original files never
become write targets.

Only after confirmation does the compound publish its editable children,
group presence and eligible child execution edges. The existing serial
edge index now also accepts these qualified child positions; inserting
another code child uses the same two-target receipt as root insertion.
A nested compound uses the identical native graph and three-target receipt.
Each generated private graph is selected by its full qualified owning path,
with the same indexed serial edges regardless of nesting depth.
Sibling source saves merge independently. All ancestor presence versions
participate in child proposal basis; group presence changes include affected
recursive descendant/edge targets in target-only preflight, retain every
confirmed child source and structure, and hide or restore the entire
compound subtree in one journal change. Inner presence decisions remain
independent and are not overwritten by outer deletion/Undo. The current graph projection and explicit
Build consume the same journal, including after process restart. A hidden
child is not editable until its group is restored. Native graph validation
runs against the admitted graph in memory for structure changes; ordinary
Save neither rereads original sources nor compiles or opens project DLLs.

The cumulative approved browser acceptance covers generated and admitted
imported root positions, same-edge code/compound rebuttal, concurrent
sibling body edits and independent inner insertions, two levels of generated
compound nesting, innermost insertion and editing, group/descendant-draft
rebuttal and consent, hidden-descendant refusal, ordered grouped restoration
across restart, an unaffected second graph, and actual native Build/Run.
The original project files remain byte-identical. Newly generated compounds may nest recursively within the existing native
private graph depth budget (8) and 256-node retained bound, subject to native
validation. Two levels are verified end-to-end, not every depth limit.
It does not support arbitrary typed child bindings, branches, editing the internal topology of
an imported original compound, or independent deletion of the two initial
anchor children. Native Windows execution remains separate from the
win-x64 build.

#### Native typed function-call cells

The same semantic insertion-edge target now supports a native call cell.
When opening an admitted editable Blueprint the server supplies the
authorized function catalog (once for that window), with input names and
types and the declared return type. It derives the choices from the exact
approved project declarations, direct registered dependency packs with the
declared version, and confirmed local function creation receipts. A
function must have a direct compatible default implementation with a
common body. The initial bounded selection was synchronous by-value
functions with zero to four primitive parameters and a primitive or void
return; the nominal binding extension below also admits exact known
nominal types. The native public execution and async forms,
inherited or ambiguous providers, and direct self-calls are not admitted.
Reopen the graph to pick up a newly confirmed function if it was already
open when that function was created.

The user selects a contract and typed constant arguments; on a root
insertion edge an exact-type input of the enclosing function is also
selectable. A nested private compound accepts constants (its current
generated contract has no inputs). The server obtains the native signature
from the canonical contract, validates the exact argument keys and binding
shapes, and checks the existing native lowering against the affected
graph. It refuses mismatched or unknown declarations, types, input names,
or an unproved native graph. It does not accept raw signatures, import
text, or arbitrary ports or wires from the browser. The single typed
return is shown as metadata. After creation, the independent binding
fields described below edit each argument or select an earlier result.

Preflight still transmits only the insertion target and structural
revision basis; neither the selected function nor its argument values are
included before consent. The receipt is one confirmed insertion marker
with the validated call identity and bindings. No authored `.node.json`
is created for a native call. Call presence/Undo and enclosing compound
operations use the same graph and recursive related-target index.
Independent edges and source edits merge. Function choices are restricted
to contracts all roles permitted to view the graph can see, so a call
cannot reveal an unauthorized contract through a committed graph/marker.

During explicit Build, the same confirmed native `kind: "call"` graph
is reconstructed, with the exact canonical typed import aliases derived
from its visible calls in the private implementation declaration.
Original inputs remain unchanged. The old Builder and native lowerer
validate and link those imports normally. A call-only journal also
requires the exact confirmed state source-approval digest, rather than
quietly using the baseline approval for changed execution flow.
There is no source file access, compile or project DLL access on ordinary
Save. For an admitted original compound, its prevalidated native removal
is replayed together with the invariant edge insertions so the already
proved removal/Undo remains available after adding native call cells.

The cumulative approved acceptance runs a real same-pack call using a
root function input, a direct dependency-pack call using string
(Unicode), bool and int constants, and a newly created function called
from a generated private compound. It observes actual invocation order
and values in the output of the existing Builder, including after replay.
It checks invalid binding and contract rejection, independent insertion,
local draft rebuttal, call removal/Undo, original compound removal/Undo,
and source bytes. Existing imported graphs containing preexisting call
nodes are not newly admitted by this slice; only the prior editable
graph admission plus these new confirmed native call insertions is
supported. Native Windows execution is separate from the win-x64 build.


#### Independent typed call arguments and return bindings

The insertion receipt remains immutable and compatible with the previous
journal. Each confirmed call now exposes a separate
`arg:<qualified-node>:<parameter>` field with the exact reserved contract
type and initial native binding from the creation receipt. A newly
created non-void Blueprint exposes `$return-binding` for its single
native return exit. These fields begin at revision zero without an extra
journal write; editing one stores only one confirmed binding delta.
The graph projection applies the latest binding values to native
`arguments` and `exits` when reading or building. Existing body and
signature identities remain intact.

The structured selector offers a typed constant, an exact-type enclosing
root input, or the single same-type return of a strictly earlier node in
the same owning native serial graph. Options are derived from the native
execution chain and canonical signature, not from arbitrary user-provided
wire expressions. Hidden nodes are excluded from current options; any
previous local draft that selected a now-unavailable node is retained
rather than silently replaced. Native lowering independently checks
the exact full and currently visible graph before accepting an edit.
No same-node, future-node, cross-private-frame, wrong-type or unresolved
binding can be confirmed. Private frames can chain their own results;
they cannot directly read a different frame's values.

Topology-only prior-output and possible-dependent indexes are scoped to
the current committed graph and invalidated at structural insertion.
Proposal metadata contains only semantic targets and revisions, including
the owning/ancestor presence and potential producer/dependent targets.
Because the proposed value is intentionally undisclosed until acceptance,
a producer's removal conservatively overlaps a compatible later binding
draft even if that draft will ultimately select another value. Distinct
arguments of one call have independent revisions and may be committed
concurrently. A stale version or structural basis requires an explicit
retry; no hidden overwrite or draft disclosure occurs.

Single-cell removal or Undo is refused with the graph dependency
diagnostic when the actual visible native graph would contain an orphan
or incompatible binding. The complete serial group can be removed in
one confirmed operation when its dependent cells are all hidden and the
root return does not depend on it; Undo restores all last-confirmed
arguments, output bindings and edges. Previously individually hidden
cells retain their presence decisions. A root return selecting a group
member prevents group removal until that return is explicitly rebound.
Both the binding edit and group lifecycle remain graph-local, with
no original source access, compiler invocation or project DLL loading.
Only the explicit approved Build consumes the reconstructed native graph.

The cumulative browser fixture proves a real chain from the initial
typed code cell to a same-pack call to a dependency-pack call and then
to the enclosing function return. Another chain runs inside a private
compound. It exercises independent arguments of one call, target-only
overlap/rebuttal, stale argument and ancestor revisions, forged future
and cross-frame bindings, orphaned producer/whole-group refusal, grouped
removal/Undo, replay and actual Builder output. The function result changes
from the original result-cell value 11 to the linked dependency result 13.
The current slice does not retrofit imported graphs with preexisting
native call nodes or arbitrary imported exit binding structures, change
the initial typed code cell's arguments, or support branching/multiple
outputs, numeric promotion, out/ref, or arbitrary wire expressions.
Native Windows execution is still separate from the win-x64 build.


#### Canonical nominal types and Kind value editing

The approved captured-declaration catalog now admits the existing native
`enum` (Kind) and `module` declarations alongside `schema` (Information).
No alternate type language or runtime representation is introduced.

- Kind uses the existing `EnumDefinition`, `EnumNumbers` and
  `InformationEnums.Generate` metadata: stable member IDs, display names,
  original int32 reservations and the generated C# enum type. Empty is
  the unselected ID. A definition without the native-v2 numeric map
  remains inspectable, but its values are read-only in this slice; no
  numbers are assigned and no migration is performed.
- Information exposes the separate value and reference CLR identities
  from `InformationStructs.Type` and `InformationReferences.Type`.
  Each definition has its own struct and distinct readonly reference
  struct identity. These are type names, not a claim that every possible
  schema layout or live reference binding is supported by this probe.
- Module exposes the interface identity and the existing generator's
  read-only method/signature and dependency shape where supported.
  The original declaration-overlay metadata generator supplies the shape;
  unsupported shapes remain explicitly marked, not substituted.

A single explicitly serialized enum field on an eligible local leaf
object using one direct (non-inherited) schema is editable when its
captured Kind has the native numeric contract. It can reference a local
or approved registered-pack Kind. Object/field/Kind ownership and
member identity are indexed from the exact captured project at admission.
The browser dropdown displays labels but saves only the selected member
ID. Retired IDs, foreign-only IDs, display names and integers are not
accepted as values. Inherited or registered-pack objects, definitions
without a mapped CLR contract and other unsupported field forms remain
read-only. A role without the Kind definition permission receives no
corresponding field or committed delta.

The ordinary Save is one existing field's confirmed journal delta,
with independent revisions, local draft decisions and target-only
preflight. No original source reads, file rewrites, compiler or project
DLL activity occur during Save. Replay derives the same membership and
writable proof from the captured declarations. At explicit approved
Build the private reconstruction uses the existing exact scalar-token
substitution proof with an enum-specific opt-in, canonical Kind validation
and full existing registry checks. The original object and Kind files
remain unchanged; the public direct scalar API's primitive scope is
unchanged.

The cumulative approved browser fixture saves two independent enum
fields with the same opaque member ID but different owning Kind
definitions and numeric mappings. It validates rejected numeric/name,
retired and foreign members, unselected value, stale requests, local
rebuttal, reader/external restrictions and restart. Actual native
Build/Run reads the packaged linked data and uses both generated enum
types in a typed C# call: the confirmed values `done` compile to 23 and
17 respectively, producing `kind=done,done:40`. A separate typed contract
verifies at runtime two distinct generated Information reference structs,
a separate value struct and the generated Module interface whose method
parameters are the exact enum CLR types. This verifies CLR identity,
not live ObjectModel handle binding or provider lifetime.

The current scope does not add enum definition editing, nominal schema
field creation, inherited or collection enum mutation, Module selection
editing, live Information reference editing or arbitrary nominal Blueprint
authoring. The exact nominal call/return subset is described below. Native Windows
execution is separate from the win-x64 build.


#### Native nominal Blueprint call and return bindings

The call catalog recognizes the canonical registered CLR identities from
the existing nominal generator, not structural resemblance. It admits
by-value synchronous signatures (up to four inputs) with the existing
primitive types, native mapped Kind enums and generator-supported
Information value/reference structs or Module interfaces. The selected
definition must be in the project or an approved direct dependency,
and the callee's nominal contract must have the appropriate dependency
visibility. A type's stable registered identity and representation
determine its exact CLR type, never its display name, member list,
numeric value or field layout. Native lowering and actual Builder
selection remain the independent checks.

Native Blueprint literals do not accept nominal enum/reference/module
constants. A separate explicit **Kind member value cell** therefore
selects a mapped Kind and stable member ID and generates one native
zero-argument code cell with that very enum return type. Its immutable
source record returns the exact existing generated enum member
(`Unselected` or the original `InformationEnums.Member` symbol).
The creation marker is a single confirmed edge operation; no arbitrary
source, inferred numeric constant, extra editable record or fabricated
nominal value is accepted. Explicit Build materializes its known source
record and includes it in the exact authored approval. The Kind must
already occur in the enclosing function signature, since the original
Builder selects generated type assemblies from function contracts;
this avoids introducing an unselected nominal type solely in a node.
Changing a member cell in place is not implemented.

When creating a call, an exact nominal argument selects a matching
enclosing root input or an earlier compatible cell return in the same
private frame. Subsequent independent argument edits use the existing
native binding model and typed selectors. No constants for references
or interfaces, generic-object substitute, numeric cast, same-shaped
definition conversion or cross-frame connection are inferred. The
single nominal return exit of an admitted original serial Blueprint
is also editable with the same exact type/ordering checks. Native
primitive call insertion remains unchanged.

Preflight includes candidate nominal producer presence revisions and
potential later insertion/argument targets, without the proposed member,
contract selection or binding value. Selection uses only authorized
metadata, and the confirmed marker or argument delta becomes public
only after persistence. A producer deletion is blocked when its native
value remains in use; group lifecycle, stale basis, replay and original
source preservation use the prior verified mechanisms. Ordinary Save
validates only the in-memory affected graph; it neither compiles nor
opens project DLLs or rewrites source files.

The cumulative fixture imports a native serial Blueprint with two
identical-shaped but different enum definitions, two Information
reference definitions with equal fields, and a Module interface.
It selects two actual Kind members, forwards caller-supplied typed
reference/interface inputs through native calls and binds their outputs
to two independently editable arguments. A further call returns a
Kind value, which becomes the Blueprint function's own exact typed
return. Wrong enum type, wrong reference identity and invented
interface constants are rejected before append. The actual packaged
Build/Run prints the selected enum's original number 23 and returns
23 through the native call chain. The reference/interface values in
this fixture are explicitly caller-provided unbound structs and null
interface; this proves typed forwarding and CLR compatibility, **not**
binding live ObjectModel handles or constructing a Module provider.
Those lifetimes, nominal signature creation in the browser, arbitrary
nominal constants and nonserial/complex port bindings remain deferred.
Native Windows execution remains separate from the win-x64 build.

### Admitted semantic navigation and reference values

Integrated approved admission now accepts native category and concept
declarations. The catalog can filter visible declarations by kind and stable
ID. A selected declaration exposes separately labelled direct inheritance,
typed use/contain, modules and implementation relations, plus explicit valid
same-namespace/same-group Browser classification from `editorFolder`.
No navigation edge is inferred as a physical folder or rewritten source.
Links open independently authorized declarations by ID; category/concept
definitions are admitted as direct semantic declarations (the later metadata and relation slices below add writable local targets).

Existing explicit single object-reference fields in local leaf objects can
be changed using an actual typed target selector. The admitted reference
choices reuse the native Registry/SchemaContracts semantics, including
inherited/derived schema and direct dependency validation; the server
validates the submitted `$ref` against that index. No draft values are sent
in proposals. Confirmed reference data is a stable declaration ID, not a live
CLR handle. Restricted observers do not receive the reference field or
candidate list; full-role readers may inspect but not edit. Inherited and
external owners remain read-only. Explicit Build reconstructs the exact
reference token with the existing direct-data verifier, and the final native
linked catalog contains the selected reference. Existing older journal
baselines without this projection stay compatible; enabling references on
them requires explicit new admission, never silent migration.

This currently applies to the integrated admitted, immutable reference
topology. Newly created objects are not added to reference choice sets;
function/compound/multiple references, missing local override, general
category rename, and mutation of reference-target topology
are separate work. See the [reconstruction roadmap](../RECONSTRUCTION_ROADMAP.md).


### Local Category and Concept creation

In the integrated approved scope, the local declaration creation anchor also
has a **새 카테고리 / 개념** form. Names follow the same restricted local
creation naming convention as function/object declarations. A category is
created in one of the native Browser groups (concept/info/feature/module);
a concept has no implicit classification. Name reservation is shared across
the function, schema/object and category/concept forms. Only semantic IDs
and versions are sent in preflight; disjoint creation can merge, while an
overlapping local draft can rebut. The confirmed journal atomically records
the native declaration identity, kind and description (plus category group).
Full-role readers see the new catalog entry; the restricted observer does
not receive it. Newly created declarations can subsequently save their
description as an independent confirmed field. The group is read-only.

Explicit Build reconstructs the registered native declaration in the private
build tree, verifies it against the parsed Registry and leaves the original
source unchanged. Registration alone does not add an `always` request.
The accepted local name and source path must not collide with an existing
declaration or another creation. No compiler or original-source scan is
introduced into Save. Existing declaration metadata, classification and a bounded relationship/lifecycle path are described in the next sections. General inheritance edits and group changes are not yet enabled. New creation is not a general raw declaration
editor. The automatic acceptance includes `--section=semantic-creation`;
run the same complete .NET acceptance command for regression coverage.


### Direct semantic metadata, classification and relationships

For admitted local Category/Concept declarations (existing and created),
the same detail panel exposes **현재 선언 설명** and **분류 위치**. A
description must be a direct local description (or a non-inherited empty
one), bounded as before. A folder value is a stable same-namespace,
same-Browser-group category ID; empty means explicit root. The indexed
current folder chain must be valid and acyclic at submission/replay.
Invalid existing/unknown classifications are not silently repaired.
A folder move never changes the declaration's use, contain or inheritance
edges. Only confirmed forward/reverse classification links update open
panels.

The **관계 편집** control selects a local Category/Concept destination
and the native `use` or `contain` relation; it opens an independent
Boolean edge field. A false value removes the direct edge, true adds or
restores it. Native direct ordinary use cycles are allowed. Containment
addition traverses only the indexed reachable structural graph, including
native parent/module/include/compound-schema paths; a structural cycle or
unknown path is rejected before commit. Same-edge drafts remain local
until proposal approval. Other eligible edge edits merge independently;
the server validates the current graph again at the durable commit.
Reader/registered-pack ownership remains read-only. Existing ambiguous
duplicate edges and general nonsemantic destinations are not enabled in
the original slice; see the bounded object relationship and inheritance
extensions below. The navigation projection updates the source and reverse
links only after confirmation.

The approved source provides the initial field/edge versions. The
original declaration registration and creation receipt are unchanged;
old journal frames replay from this deterministic initial projection.
Regenerate any previously exported **authored Build approval** for
the exact current state, since the new initial metadata targets are part
of its digest. Explicit Build applies exact native statement/literal
edits in its private tree, preserving unrelated source/trivia and using
the existing Registry and Builder verification. No source write,
compiler, or full project rescan in ordinary Save.

### Isolated semantic deletion and single group Undo (closed proof only)

In the existing closed `--schema-object-create=...` approved scope
with admitted semantic declarations, the ordinary metadata/relationship
path above also applies. The same closed proof used by previous object
retirement must hold: literal-only authored body, no external project
pack or opaque/evolving authored code, known metadata only. A local
declaration must be isolated: not a manifest root, no known baseline
incoming/outgoing declaration relationship or unresolved metadata,
no current folder or native inheritance parent/children or active semantic edge. This
deliberately conservative proof continues to exclude a declaration with
an originally recorded semantic dependency after that edge is removed.

A writable **선언 전체** presence control explicitly deletes the
whole eligible declaration as one journal transaction. Its stable ID
remains reserved; the catalog shows a distinct retired declaration,
the editor retains confirmed metadata and parked local drafts, and
ordinary field edit/relationship creation is blocked while retired.
Reopen/restart exposes the archived presence control. One explicit group
Undo restores the same declaration and latest confirmed metadata.
The private explicit build omits the retired registration/source and
reconstructs it after restore; no original file is deleted.
Neighboring declarations and independent saves are unchanged.
Integrated authored projects do not have the closed proof, so deletion
there remains unavailable. A linked category/subtree, general reference
rebind/dependency retirement, and arbitrary authored code analysis are
not implemented by this narrow isolated-declaration operation.

The cumulative C# entry point includes focused sections
`semantic-metadata`, `semantic-relationships`, and
`semantic-lifecycle`, all using actual independent Chromium sessions.


### Native parent mutation and variation (metadata-only ancestry)

The **상속 부모** field is a native single `extends` edge, never a
classification/folder move. Existing and newly confirmed local
Category/Concept declarations can change an eligible direct parent,
including explicit root detachment. The parent must be local, present,
the same native kind, and part of a metadata-only chain, with no active
ordinary/containment references, modules, provider bindings, unknown
metadata or data contract in that ancestry. The existing native direct
structural graph (including containment and inheritance) must remain
acyclic at commit and replay. Unknown/foreign or execution/data-bearing
ancestry remains read-only rather than guessed. This operation does not
flatten inherited values into local declarations: the displayed description
is direct, and the native Builder resolves effective inheritance only when
requested. The earlier folder projection remains explicitly direct.

The optional **Variation** parent in the existing semantic creation form
sets the new declaration ID, native kind, local description/group and
exact parent in one confirmed journal receipt. Old creation receipts
without a parent remain valid. Parent moves update direct reverse links
after durability, and the **상속 Undo 저장** control restores the previous
confirmed parent as one new version-checked proposal, preserving the
user's independent data/description drafts. Undo is available only for a
clean field with a prior confirmed parent value; any intervening graph
conflict is revalidated. New parent/child edges also participate in
isolated retirement prevention. Explicit private Build edits only the
native header tokens or introduces the exact extends clause; comments,
unrelated source, parent and siblings are untouched. Object/schema/
function/module inheritance editing and multi-selection grouped reparent
remain separate, not implied by the metadata-only slice.

### Other native semantic relation owners and typed data

In an integrated approved project with an admitted Category/Concept
inventory, direct local non-inherited leaf objects with exactly one
direct schema use, no module/provider and no existing unrelated structural
edge, and outside the shared imported-schema evolution ownership proof,
also participate in ordinary Category/Concept use/contain. At least one
endpoint must remain a Category or Concept. The schema use remains
unchanged; no general object-to-object, schema mutation, external owner
or closed-retirement proof is widened. These relation targets use the same
versioned journal and affected structural graph; unrelated object values
are independent. Without initial semantic inventory, newly created
semantic nodes keep their earlier semantic-only relation scope, avoiding
an unrelated graph inventory walk for a normal project.

Existing direct single `long`, `float` and `double` fields of admitted
local leaf objects now use bounded exact JSON-number **text** transport
through the browser and journal. JavaScript never parses signed64 into a
lossy Number. The server checks token grammar, signed64 range and finite
float/double values (native numeric semantics); explicit Build decodes the
token to a real native number and the existing scalar writer verifies the
exact persisted literal. Lexically distinct valid number tokens are
explicit text changes, not silently rounded in the UI. Unsupported/
inherited/external values remain read-only. New schema/object creation with these types is still separate; existing structured
fields are described below.

Existing explicit single `function`-typed data fields use the native
`{"$ref":"Namespace::Implementation"}` transport. The admission index
uses native SchemaContracts and the exact function ID/implementation
signature. The writable chooser is restricted to admitted direct,
context-free implementations (no inherited body or imports, a body for
each approved target or common fallback); a function ID or wrong contract
is not a value. Registered dependencies use the same native origin
validation. The function-reference projection has its own baseline flag;
older object-reference-only baselines retain their exact prior choice
projection on replay. Legacy read-only inventory now distinguishes
function-implementation data from object references while retaining native
schema validation. The private Build verifier may substitute a native
function-reference token only in this explicit approved path; the direct
legacy public data-save interface is not widened. The linked catalog
contains the selected implementation ID, not an automatically activated
provider or a live callable. The ordinary default provider is unchanged.

Focused native sections: `semantic-inheritance`, `wide-data` and
`typed-relationships`. Regenerate any exported authored Build approval
after upgrading (deterministically derived parent targets enter the
confirmed-state digest); previously approved stores do not acquire new
wide scalar/function reference field projections without new admission.


### Native structured data and explicit inherited/unset field override

For an admitted integrated project, the dynamic **structure value /
override** target is one existing native top-level field. Complex or
multiple values use the native JSON transport (`[...]`, named compound
members, primitive values and `{"$ref":"Namespace::Object"}`). Local
leaf objects can also explicitly override inherited values or supply
an existing schema field that was initially unset. The transport is
**exact JSON text** within a versioned `{local,text}` envelope, not a
JavaScript-parsed object or floating-point number; signed64 values in
nested arrays retain their literal precision. Text is bounded to 16,384 characters
and uses native schema parsing/field validation (nesting up to 64).
The browser never interprets the reference as a runtime object.

Use **직접 값 / 명시적 오버라이드** to enter a new complete field value.
**상속 / 미설정 유지** explicitly releases a local override where the
original admitted fallback exists, or restores the originally unset
field. A same-inherited-value local override is a real distinct
declaration change. A fallback is derived from the approved immutable
parent chain, never a client-provided alternative. Initially direct
fields with no inherited fallback are not given an implicit removal
policy. The prior scalar/reference display remains read-only for an
inherited object and reflects the confirmed effective override, not
the stale baseline. Nonleaf and foreign owners are still read-only.
Nested reference values are visible only to full roles; candidate
values pass the native schema/target/owner origin checks. Function
implementation data retains the direct context-free contract guard.

In the original whole-field route (still used for roots without named paths), one structured field is one atomic conflict and durable revision;
two different fields can merge independently, while changes within
the same array or compound overlap as a group. **값 그룹 Undo 저장**
submits the previous exact confirmed envelope for the selected field,
with the current revision and normal target-only preflight. No local
draft is sent before approval. This is a functional text editor for
the existing native field grammar; a visual nested cell editor and
independent index/subpath rebase are not claimed. Parent/ancestor
values and applied schema/nominal contracts remain immutable for this
slice. The new typed projection is explicitly tagged in a fresh baseline;
old stores preserve the earlier scalar/reference projection rather
than silently changing confirmed fields.

Explicit Build uses a private native field-range substitution/insertion/
removal verified by the existing Parser and RegistryValidation. The
native datum and effective value must match the confirmed envelope;
other direct fields, original owner/source and parent bytes are
retained. Replacement can canonicalize trivia **inside the explicitly
edited field** only. Ordinary Save writes just the confirmed journal
delta, and validates only the selected captured schema/value dependency,
not a project-wide source re-read or compiler. The public direct saved
source API is not widened. The native acceptance exercises actual
arrays, nested compound/reference data, signed64, same-value override,
unset/release, whole-field Undo, invalid shapes, two browser conflicts,
restart and explicit Build/Run.

### Contract-aware schema inheritance: unbound definitions

**스키마 상속 부모** uses the same native single-parent `extends`
syntax for an eligible existing local schema. The source is initially
unbound to data, nominal CLR signatures, semantic consumers and manifest
roots; it must have no current derived children at commit. The selected
parent ancestry must also be an admitted unbound local primitive schema
chain. Overlapping fields retain the exact native cardinality, kind
and type (no coercion or automatic value carryover); other inherited
fields compose. The selected schema's definition preview publishes
effective field origins and a new revision, and the parent/reverse
links and editability of affected ancestors update after durability.
**상속 Undo 저장** restores one previous confirmed parent.

This conservative proof prevents the structured-data projections and
already bound CLR contracts from becoming stale. Explicit Build
reconstructs the native header, validates effective fields and
origins through the existing Registry, and leaves parents and
siblings unchanged. General used-schema and object reparenting,
default propagation, ABI/provider rebinding, and creation with an
inherited schema are not yet supported. Regenerate any exported
authored Build approval after upgrading, because deterministic newly
admitted schema parent targets contribute to the confirmed-state digest.

Focused native sections: `structured-data` and `schema-inheritance`.

### Schema-derived structured controls and native default metadata

An admitted existing structured field now includes bounded recursive contract
metadata. The browser displays typed member controls and array item
add/remove operations alongside the raw JSON-text editor. Missing compound
members can be explicitly added. Numeric controls retain the original exact
numeric token (including a signed64 value beyond JavaScript's safe integer
range); editing another member does not round it. Reverting back to the
confirmed tree clears the draft (object key order and whitespace are not
changes). The raw editor remains the fallback for recursive or oversized
contracts, malformed drafts and unsupported visual forms. The server still
validates the selected native contract; a visible control is not permission to
submit a value with an incompatible type or target.

For roots without the named compound projection described below, the revision
unit is the **complete top-level field**. Two disjoint top-level
fields can merge. Concurrent edits to positions or members within the same
array/compound are an overlap requiring client decision and fresh revision.
Array indices are not stable identity, so this deliberately does not silently
rebase a member edit across a reorder or deletion. Whole-field Undo is one
confirmed transaction. Independent stable member IDs and partial-subtree
transactions remain unimplemented.

For fixed local schemas admitted through the typed projection, eligible fields
also expose **기본값** targets. The original native
`editorInformationDefaults="typed-json-v1"` and
`editorFieldDefault_<field>` metadata grammar is reconstructed only on
explicit Build. A field may define a typed default, remove it, or restore its
previous confirmed default. Editing defaults never modifies an existing
object or inherited effective value. Defaults are authoring snapshots, not
implicit execution values. Ordinary Save validates the selected captured
contract and appends the default-only delta. During explicit Build, the
native metadata statement and optional profile marker are patched in the
private reconstruction and checked using `SchemaContracts.EditorDefaults`
and the native Registry.

This first default-editing scope requires a root local leaf schema with a
complex/nominal field or an existing marked default profile, with immutable
field contracts. Default fields may be primitive, enum, primitive arrays
or pure nested compound values. Reference-bearing defaults, inherited schemas,
unmarked old defaults, dynamic newly created schemas and automatic
consumption during object creation are not enabled. Defaults do not change
the pre-existing schema reparent/deletion proof. The fresh baseline contains
an explicit default projection flag; existing stored revisions keep their
old field set and are not automatically migrated.

### Wider primitive and primitive-array creation

The existing atomic new schema/object pair and reuse form accepts native
`int`, `long`, `float`, `double`, `string`, `bool` and their primitive
arrays. The journal descriptor `long[]` maps to native
`field ... multiple general long;`; it is not an alternate pack grammar.
Array initial values and later ordinary field editing use exact JSON text
(up to 16,384 characters and 512 items); wide scalar values are exact bounded
number tokens. Wrong element types, overflow and non-finite numeric values
are rejected before confirmation. The original primitive schema/object
registration, shared scalar field addition and grouped lifetime semantics
remain intact. Reusing a newly confirmed array schema uses the same native
contract. Build reconstructs the actual datum and verifies it through the
native validator. Array-typed field *addition* to an existing schema,
compound/nominal/reference initial creation, and editing an overlay-created
array in the visual tree remain deferred.

### Named compound members: independent deltas and structural groups

For fresh integrated baselines, a directly serialized, non-releasable local leaf object's
single compound field with a finite captured contract can additionally expose
**독립 멤버** targets. The stable target is the field name followed by native
named member segments, e.g. `$path:Config/Nested/Tag`. A nested compound is a
namespace; a named array is one atomic value, never split into presumed stable
positional element IDs. At most 64 named leaf targets are admitted per root.
Unsupported, inherited/override, default and recursive roots retain the whole
field route.

A member Save writes **one actual member delta**; the root's version is not
incremented or its entire value stored again. Other named members keep their
last confirmed values, and disjoint member proposals can be in flight
concurrently. The browser receives the authoritative merged root projection
after durability. A member proposal guards its own version and the root's
structural version. A root proposal guards every indexed member version and
announces all overlapping member IDs; the actual values remain local until
approval. The server never learns an unsaved sibling list.

The **전체 구조** editor controls structural changes, including removing or
restoring a named path. That commit updates the root structural version and
the changed members in one journal frame. Removed paths stay known but
unavailable; a peer's consent does not discard its unsaved input. The root
may reassert its original stored bytes while reverting independently saved
members; only an exact verified multi-change group is allowed to touch an
unchanged root. A stale parent basis cannot overwrite a newer leaf. Root
Undo restores the previous effective compound snapshot, and leaf Undo
changes only its named value. Projected root events carry the confirmed
revision as well as the structural version. Confirmed history labels the
root record as the structural baseline and displays member changes
separately, rather than claiming the baseline is the previously merged value.

The existing explicit Build path replays the same exact group proof, composes
the confirmed root, and reconstructs/verifies that native datum. No original
source read or compilation occurs during ordinary member Save. Fresh
baselines explicitly tag this projection; previous stores are not migrated.

### Fixed native schema reuse and default snapshots

An integrated project may reuse a captured local root leaf schema with
complex/nominal fields or a marked default profile, if its contracts are
immutable under the admitted edit capabilities. This path is available only
in the existing scope where object removal is disabled; it does not introduce
unindexed reference lifetime changes. Function-typed and recursive schema
contracts are excluded. The new object form uses the native field identities
and exact JSON-text values, including compound data, arrays and references
to compatible already admitted objects. Every initial field is explicit;
the existing parser and native schema/target validator are reused. A
transport descriptor `fixed:Namespace::Schema/Field` is not a new native
type or syntax.

The form copies currently confirmed eligible default metadata into visible
initial values when a schema is chosen. They are **explicit snapshots**:
a later default change updates the next form selection, not the values
already being edited. Existing objects never receive defaults implicitly.
The submitted values, not a promise to re-read a default later, are stored
in the atomic manifest-registration/object creation journal transaction.
New fields are editable using the same native contract and exact transport.
Build privately reconstructs the new object and verifies its registered
schema, native types and values. Newly created target reference identities,
reference-valued default application, fixed-contract field evolution,
object removal remain outside this slice. Fresh integrated nominal-authoring
baselines additionally support granular member editing as described below.

### Contract-preserving active schema ancestry

Fresh integrated baselines also admit a conservative class of active local
primitive root schemas: multiple direct local object consumers, at least
one consuming object with a derived child, no ABI/ref/other semantic
dependencies, no derived schema and no eligible structural schema-evolution
path. An active schema cannot itself be selected as a parent. Its
reparent/detach must preserve the **entire effective field set, cardinality,
kind, type and declaring origin**. Its prospective parent chain is from the
existing admitted unbound local schema set with no inherited metadata or
reference consumers. This permits an exact redundant parent relation while
preserving all captured field validators, values, overrides and contracts.
Expansion, missing or changed field contracts, active-parent selection and
cycles are rejected. Explicit Build independently verifies the reconstructed
native effective schema; Undo restores the previous parent. General shape
changes/rebinding and mutable object/module/provider inheritance remain
future work.

### Native nominal schema creation and confirmed dynamic references

Fresh integrated baselines in the existing no-removal scope can choose
native compound, reference and mapped Kind enum field types in the atomic
new schema/object form. Each type has a canonical namespace-qualified owner
and explicit single/multiple cardinality. The transport ID
`native:single:compound:Namespace::Schema` is not native pack syntax;
Build emits the original `field ... single compound Namespace::Schema;`
declaration. The actual native Parser, SchemaContracts validator and
Kind member mapping are used; no guessed CLR representation or positional
item identity is introduced.

Choices include directly visible captured immutable schemas (already
referenced by a field, fixed local reuse contracts, or registered dependency
packs) and mapped existing Kind definitions. Newly authored nominal
schemas become selectable for subsequent compound/reference contracts only
after their own confirmed transaction. Their contracts are immutable in
this slice; field evolution and removal are refused. Newly authored plain
primitive schemas remain governed by the existing evolution route and
are not nominal type choices. Recursive/self/forward type declarations are not supported. New local
Kind declarations are supported in the separately described fresh-baseline scope.

The in-memory native Registry admits synthetic schema/object registration
records exclusively from validated, durable transactions. New object
records include only their declared schema edge for compatibility
validation, not a duplicate object-value store; the journal remains
authoritative. During validation an intended new schema is staged against
that same captured registry, removed on rejection, and only registered
after confirmation. Replaying the exact confirmed journal recreates the
same index. This permits a reference to a genuinely existing confirmed new
object even in another currently edited schema/object or an existing
structured field. Wrong schema, missing and unconfirmed object IDs are
rejected. The no-removal scope prevents dangling targets; do not interpret
it as a dynamic reference-aware deletion or lifetime GC implementation.

Actual compound and reference initial values and Kind member IDs use exact
JSON text (including signed64 and nested arrays). Save neither compiles nor
reconstructs source files. Explicit Build creates registered native
declarations and object files before validating existing structured values
that reference them, and independently validates the final native project.
This proves native schema/data authoring; creating new nominal CLR function
signatures is still separate. Existing admitted named compound member
deltas retain their granular merge semantics. Fresh nominal-authoring baselines additionally index created compound
values as described below; older baselines retain their field-wide path. Direct scalar reference choice UI and new-object
selectors remain separate work.

### Optional contract expansion on active schema inheritance

For the narrower active-schema proof where all transitive object consumers
are local and exclusively apply the same schema, a parent change may
add/remove additional **single primitive inherited fields**. The original
direct field set, types, cardinalities and declaring origins must remain
identical. No data is inferred. Newly inherited fields are explicitly
projected in each affected object panel as unset fields. Earlier baselines
retain read-only projection; fresh eligible baselines can edit direct leaf
consumers as described below. Mixed applied schema contracts,
attempts to alter original fields, reference/ABI-bound ancestry and
nonprimitive expansion remain refused. The projection is sent only after
the durable parent revision; unrelated object values and drafts remain
intact. A later parent change or Undo removes the optional projection.
Explicit native Build verifies the effective expanded contract and
existing data. Previous baselines retain their prior exact-shape-only
rule rather than acquiring new mutation authority implicitly.

### Fresh-baseline data coverage: created compound paths, inherited values, Kind

- Newly created/reused objects with a finite eligible single compound
  contract initialize stable named leaf targets in the same registration
  transaction. The root preserves its prior exact JSON-text transport; the
  indexed paths use native typed envelopes. Each independent named member
  Save stores one delta, not a root overwrite; structural root changes and
  Undo guard the affected group. Arrays remain atomic named values. Build
  composes the exact confirmed values into native source. The existing
  scalar/reference validator and numeric-token preservation still apply.
- An optional single primitive inherited field may be explicitly populated
  or released by a directly owned local leaf consumer in the bounded active
  schema scope (at most 32 direct consumers and 32 optional fields).
  Ancestors with derived objects remain read-only. The target includes the
  accepted parent structural version, so a stale optional-value draft
  cannot silently apply to a changed inherited contract. Any populated
  optional value blocks ancestry mutation until explicitly released;
  no migration or data deletion is inferred. When no value is populated,
  ancestry proposals announce affected target IDs to open consumer panels;
  a peer can rebut or consent while retaining its obsolete unsaved draft.
  The native schema validator and explicit private Build verify the value.
- A new locally owned Kind uses native enum declaration metadata, an atomic
  registration and namespace claim, and the existing enum generator.
  One to 64 explicit member IDs and display names are supported. Subsequent
  edits can reorder or rename display names, retaining exactly the
  same member IDs and generated CLR source/shape, including reserved
  numeric values. Newer fresh baselines also admit additive members as
  described below. The confirmed type becomes selectable in new native
  nominal schema contracts. Existing captured Kind edit, removing
  member identities, and newly authored nominal function signatures remain
  unsupported. A duplicate declaration ID across kinds is rejected by the
  common target-only namespace protocol.

These capabilities are recorded in fresh baseline flags: earlier stores
are not silently migrated or given new mutation authority. Reference-bearing
objects still cannot be deleted in this no-removal scope. The existing
closed-reference primitive removal/Undo remains separate; arbitrary authored
code and unresolved references prevent a sound deletion proof. A complete
reverse-reference index (including nested values and confirmed overrides)
and native authored dependency proof are still required for reference-aware
removal. No ordinary Save compiles, loads a project DLL, scans original
source or writes the original tree.

### Closed data-only integrated reference lifetime

There is a separate explicit host admission option, `--integrated-data-only`,
for approved local projects with a captured literal-return-only entry and
implementation bodies, no authored-source editing or Blueprint, no external
project pack, and no opaque declaration values/options. Use this instead of
`--integrated` at both `--inspect-overlay-reconstruction` and
`--project-overlay-approved-test` (the normal resume command is unchanged).
Admission fails if the exact closed proof is not satisfied. It is not a
switch that changes trust authority on a preexisting authored store.

The existing grouped primitive-object retirement/Undo protocol now tracks
incoming native data references in this scope. Only eligible captured local
direct leaf consumers with complete primitive fields are retired. Their
schema may appear in native reference contracts, but these schemas are
marked fixed-contract/retirement-only, not eligible for structural evolution.
All non-datum dependencies permanently block retirement. A reverse
reference index is seeded from the captured native declarations; mutable
direct reference fields and compound/array roots replace their previous
edge set after a confirmed commit. Independent named member edits update
only their root's projected reference set. Duplicate references inside an
array remain live until the last occurrence disappears. Uneditable and
inherited source data is retained conservatively in the index.

A target with any confirmed incoming references cannot be deleted. Once
all such references are retargeted or removed, retirement archives its
latest scalar values in the same confirmed frame as the consumer-set
change. Undo restores the original identity, schema and saved values.
An attempted reference to a retired target is rejected at actual
submission and replay even if an already-open picker or local typed draft
still contains the old ID; freshly opened selectors exclude retired
targets. No draft values are sent at preflight. Private explicit Build
retargets the native datum before omitting the retired declaration and
registration; original sources are never written. Restart reconstructs
the same edge index from captured bytes and confirmed deltas, not from the
original tree. This is not unrestricted reference-aware deletion in
authored-source projects, arbitrary type declaration deletion, deletion of
complex source objects, or dynamic picker availability for new object IDs.

### Additive native Kind contract growth

Fresh nominal-authoring baselines now record an explicit additive Kind
capability. A newly authored Kind may append new member IDs with new
positive int32 reservations, within its existing 64-member limit.
Every prior member must remain present, retain the original numeric
reservation and generated symbol, and keep the exact nominal CLR type.
A display-only rename/reorder still preserves exact generated source;
adding a member changes the generated contract shape, materialized only
during explicit Build. Existing confirmed scalar/array Kind values stay
valid, and a new ID can be selected in native schema data after the Kind
commit. No ordinary Save compiles. Existing stored baselines retain their
display-only proof; deletion of a member, editing captured Kind contracts,
and general Information/Module ABI rebinding remain unsupported.

### Independent native Information and Module contract authoring

Fresh authorized integrated nominal-authoring baselines enable an explicit
contract-authoring capability. Existing stores retain their earlier
mutation rules. The local anchor has one **독립 Information / Module 선언**
form. It accepts a declaration name and a bounded typed definition, not a
filesystem path or arbitrary declaration source.

- **Information:** a native schema registered independently of an object.
  Example transport: `[{"name":"Count","type":"int"}]`. Primitive/array and
  previously admitted native compound/reference/Kind type IDs use the same
  native field contract validator and generator as other schema creation.
  Both the value struct and the distinct readonly reference struct use
  the declaration's canonical CLR identity. A newly confirmed Information
  appears in the existing object reuse form and native type choices.
  Adding a field to an unused new Information retains all previous field
  contracts. The field definition and schema evolution version advance in
  the same frame; older object creation drafts cannot silently use the
  changed schema. The original bare definition editor locks after first object registration.
  A separate confirmed shared-schema field-add operation remains available
  for direct, fully indexed local object consumers only (see below).
  A confirmed nominal compound/reference dependency or authored typed
  function signature locks both routes. Affected clients receive the lock
  without surrendering local drafts. This does not infer arbitrary
  C# source references or claim a general ABI migration.
- **Module:** a native registered module declaration, with one to sixteen
  selected captured function requirements. Example transport:
  `[{"function":"Pack::RequiredFunction","provider":"Pack::Provider"}]`.
  The host admits direct, context-free function implementations with the
  exact native signature and a supported body for every captured target
  (specific or common fallback). The function must not already select a
  higher-precedence public provider. The actual native module interface
  generator validates nominal parameter/result types and dependency
  identities. Each confirmed default is an independent stable slot target.
  Default edits validate the exact captured function and implementation
  with the native resolver; their method interface and CLR shape remain
  unchanged. A different slot may commit concurrently.
- **Attachment:** an explicitly selected new object created from one of
  these standalone Information schemas can acquire one such confirmed
  Module. The native Planner verifies its complete required binding on
  each admitted target. The object's stable attachment target is committed
  explicitly, the module relationship projected in the catalog, and the
  reconstructed native object carries the actual `module Namespace::Id;`
  declaration. Default edits then choose the provider for that owner under
  the same native Planner rules. Exact retries retain their original
  receipt. Existing/inherited objects, multiple modules, detach and
  explicit higher-precedence provider overrides are not supported here.
- **Typed C# function creation:** the existing local function + common
  implementation + entry import authoring command accepts canonical
  value/reference/interface type identities of these confirmed new
  contracts as by-value parameters/results. No arbitrary CLR type string
  or unresolved future name is accepted. Newly authored Blueprint
  signatures retain their previous bounded primitive shape.

Every command uses the existing namespace reservation and confirmed
journal, with the local dirty-object/claim/schema-dependency index and
target-only preflight. No panel subscription, draft disclosure, review,
compiler or project DLL access occurs during Save. Candidate contract
generation uses the captured in-memory native registry; actual selected
provider compilation and invocation require explicit execution. Private
Build materializes native declarations, attached objects and authored
functions without changing original source. The cumulative C# acceptance
also executes the existing headless module Compile/Run API against the
disposable reconstructed project, exercising actual generated interface
dispatch for both selected typed providers.

Remaining: destructive module requirement removal, module inclusion
(versus the supported native extends subset), arbitrary requirement/provider
creation, existing Information/Module declaration migration, detach/rebind
of inherited or existing owners, broader function nominal/array/ref/out
and Blueprint signature authoring, and reference-aware retirement. Unsupported cases
remain refused; arbitrary authored C# is not analyzed as a dependency
oracle.


### Scoped active Information and Module evolution

- An independent Information already used by one or more journal-created
  objects can now add a single primitive field through the existing shared
  schema field-add form. All direct local consumers are matched to the
  confirmed consumer-count/index; the new field and each consumer's
  explicit initial value are committed in one frame. Native candidate
  validation preserves the exact previous field contracts, and explicit
  reconstruction uses the newly generated contract for every owner.
  Unrelated object values are not rewritten. This route deliberately
  excludes field removal, default changes, reference/array/compound field
  additions and Information inherited/embedded/referenced or used in
  typed authored signatures. The dependency index distinguishes object
  consumers from nominal contract users; a new nominal user closes the
  field-add capability without discarding any local draft.
- A newly authored Module may append new exact captured required functions
  through `$module-requirements` (the same JSON function/provider rows as
  creation). Existing slot defaults are preserved; the original Planner
  validates every attached owner and admitted target before confirmation.
  The interface shape may grow only until a confirmed typed signature uses it.
  Effective requirements remain bounded at 16. Removal and signature changes
  are refused.
- One native `extends` edge may be set on an unattached, unused new Module
  to a previously confirmed typed-signature-locked local Module with a
  disjoint requirement set. This intentionally limited parent selection
  prevents mutable ancestor shapes and cycles. Inherited requirements and
  default providers follow original Registry.Effective/Planner semantics.
  A parent default edit updates only its indexed descendant projections.
  There is no reparent, detach or child override of a parent's
  default declaration yet; the narrower include rule is described below.
- A new standalone-schema object's attached Module provides one independent
  `$module-override:<FunctionId>` choice per effective required function,
  including inherited requirements. Choose an exact admitted implementation
  or the empty default selection. Native Planner precedence is validated
  across admitted targets and reconstruction materializes the actual
  `provide Function with Implementation;` statement. Explicit Run/Compile
  uses that owner binding; Save never generates or loads an executable.

Every addition persists only confirmed target deltas. The UI uses the same
local dirty object/target indexes, authorized session notifications and
stateless window lifecycle. There is no arbitrary authored-C# dependency
analysis; explicit Build remains the compiler validation boundary.


### Native module composition, compatible owner reconnection, unused member Undo

- The `$module-includes` editor accepts an ordered JSON array of already
  confirmed local, typed-signature-locked Module IDs. It may append multiple
  disjoint requirement sets to the current module, up to 16 effective
  slots. The actual native `include` grammar, ModuleInterfaces and Planner
  resolve the resulting interface and default implementations. Cycles,
  duplicate identities, overlapping effective slots, removal/reordering and
  mutable-shape included sources are refused. Current attached owners are
  revalidated per target; source default changes update only indexed
  descendants (including both extends and include edges).
- A captured direct project-local writable leaf object with one schema use,
  no pre-existing Module/Provides/other structural edges or descendants,
  and no mutable semantic relation panel is eligible for an explicit
  Module attachment. Existing journal-created standalone Information
  objects retain this capability. Reconnection may replace the direct
  attachment only with a native descendant (extends/include) preserving
  all prior required function IDs, and revalidates every target. Existing
  owner provider overrides retain their exact function IDs and values.
  A same-shaped unrelated module, narrower module, arbitrary detach and
  captured inherited/externally owned/provider-bearing objects are not
  supported. Explicit CompileModule of the old direct attachment correctly
  refuses after reconnection; the selected new attachment is executable.
- Each own requirement of a never-used new Module has one versioned
  membership control. A remove/Undo changes that slot's native presence
  and retains its last confirmed default provider, including after restart.
  Removal leaves at least one direct requirement, never deletes a provider
  declaration/body, and reserves the retired function ID until exact
  restoration. Preflight includes the provider and structural targets;
  consenting peers keep parked provider drafts. Attachment, typed signature
  use, inherited/included source use, missing proof or a stale transition
  blocks membership mutation. There is no general used-interface removal.

### Unbound function signature evolution

The integrated multi-graph function creation form also supports `미연결 C#
함수 (계약 수정 가능)`. It registers the native function, public provider
and common C# source without adding an entry import. Its `$contract-edit`
field accepts `{"parameters":[{"name":"n","type":"int"}],"returns":"int"}`
and uses the original parser. The exact signature and native declaration
contract change together in one journal frame; the existing body text stays
unchanged and is saved separately. Both the signature and implementation
body targets participate in preflight, without sending the proposed
signature or body before consent. This is a bounded primitive, by-value
int/bool/string/void subset. No target-body specialization or arbitrary
C# import/source consumer rewrites are inferred.

The Blueprint call catalog publishes the current native contract, and an
unbound call carries the exact selected signature in the post-consent
submission. A stale call draft is kept locally and cannot silently switch
to a different parameter or return contract. The first confirmed call
permanently locks signature mutation, including if the call is later
removed and eligible for Undo. The actual source compiler remains an
explicit Build/Run boundary; no C# semantic analysis occurs during Save.
Functions with the older automatic entry import, already linked arbitrary
authored contracts, captured external functions and nominal/async/ref/out
signature migration remain refused.

### Connected contract permutation with a positive closed-source proof

The new unbound-function workflow has a separate linked
`$contract-reorder` command for **same named primitive parameter
identities, types and return**, changing only their native declaration
order. It is not the general unbound signature editor. A positive
closed-source proof is required: all approved captured C# bodies and
Blueprint node records must fit a strict literal-return subset
(or a direct declared-import literal-argument call in a C# body).
New unbound implementation bodies may also use simple integer
arithmetic over exact named native parameters. Original captured
declaration/graph identities conservatively reserve names that appeared
before creation. This does not analyze arbitrary C# or search for
absence of symbol names in it. Any unknown authored source confirmed
after admission permanently closes this capability for that store;
ordinary source saving itself remains independent of compilation.
The proof is reconstructed from captured bytes and confirmed receipts
on restart, and only changed source targets are checked during Save.

When eligible, the complete replay-built index of confirmed calls to the
unbound-origin function includes archived cells. The proposal identifies
the function, implementation body, affected call markers, presence and
typed binding targets without transmitting the new signature or values.
Each call retains its exact argument names, separately confirmed current
bindings, output type, identity, execution position and authored text.
One grouped revision changes the actual native function signature and
every indexed call-marker signature. The existing lowerer revalidates
only affected full/archived/current graphs before commit. Undo of the
previous permutation applies another exact grouped revision to the current
complete call index; it never rolls back subsequently edited argument
values. The standard signature editor remains locked once linked.
Removal, rename, type/return changes, general authored C# migration,
nominal/ref/out/async signatures and arbitrary imported caller rewrites
are not supported by this proof.

### Native conditional branch cell

An eligible serial edge now also accepts a **분기 셀 (조건 + 참/거짓 본문)**.
The native private graph has a parameterless bool code condition with
true/false control ports, two individually editable void code children,
and converges to the enclosing serial edge's continuation. The existing
native node-definition generator and lowering validate all three source
record identities and the group graph before publishing one atomic
marker/source transaction. Exactly one selected branch executes when
explicitly built and run. Condition and branch texts are normal source
edits (Save does not compile); the full subtree and source references
survive group removal/Undo and restart. No branch-internal arbitrary
edge/call insertion, non-bool condition binding, switch/loop/async
creation or ref/out storage semantics are inferred. These require the
original native profile's dataflow and definite-assignment validation
in a subsequent slice.

### Native value/ref/out function and Blueprint I/O

The existing function creation form now accepts explicit C# parameter
roles `value`, `ref`, `out` for the supported primitive int/bool/string
contract shapes (up to four declared parameters). The native function,
implementation and entry import are still a single confirmed declaration
receipt. The same role metadata is available for a newly created native
Blueprint. Its first code cell receives value/ref inputs and produces
named out snapshots, followed by native `export` cells and the existing
return exit; it does not invent multiple CLR return values.
Empty authored Blueprint text keeps the existing explicit initial source
convention and initializes each declared out in that initial source
(0/false/empty string); arbitrary authored code is not rewritten.

On supported native profiles, the serial call selector excludes out
parameters from input bindings, shows all named outputs, and offers only
exact-type root inputs, mandatory preceding result storage or admitted
named/nominal output slots for ref arguments. Existing ordinary primitive
return slots can also be selected when editing an already-confirmed call;
new ordinary primitive call insertions do not change an unrelated
insertion proposal’s dependency basis.
Constants, wrong-type or nonexistent output names, forward/self
references, and removal of a live producer are rejected. The native
lowerer is the final structural proof: ref calls pass actual selected
storage, not a temporary value; several ref arguments may alias the very
same slot. Each created root out export has its own stable
`$output-binding:<name>` target; return remains a separate target.
Native `{node, output}` bindings identify named snapshots without
positional guessing, and the producer guards include named output
dependents. Eligible serial cell deletion/Undo preserves the current
binding and body across replay. No automatic cast, caller storage
creation, freeform wiring, or new profile is introduced.

Save still journals only confirmed target deltas; it does not perform
C# compilation/definite-assignment checking and does not modify the
original project. Explicit Build uses the accepted source and existing
C# compiler; an unassigned authored out is diagnosed by that compiler.
Missing/uncertain contracts and unsupported older graph profiles remain
refused. Linked role/type migration, arbitrary local/alias authoring,
external ref/out contract rewrites, nominal/array ref/out forms, arbitrary
imported export editing, native switch/execution-enum and async editing
are not included here. The unbound primitive signature migration path
remains value-only. See NativeAcceptance `native-io` for executable evidence.

### Imported native roots, locals and existing control-flow bodies

Integrated multi-scope admission no longer requires a removable compound
in every registered Blueprint. The existing direct owned common
implementation, matching function/contract, exact captured graph and
owned code records must pass the native definition and lowering checks.
A root with no selected removable group has an immutable `$graph` view;
this does not authorize deleting the imported graph or change the
explicit older compound-only admission option.

For an eligible serial native root (single return exit and native
next-order proof), ordinary serial insertion is proved at the existing
edges. The existing return and uniquely assigned named out exports
can be independently rebound, including a named export with a
non-generated stable node ID. Existing primitive (int/bool/string) local
declarations expose stable `$local-binding:<id>` targets: change the
explicit initializer or choose a separate exact native alias source.
The declaration's storage kind and type stay fixed. Existing set-node
values have `$set-binding:<node-id>` targets. A local or alias can supply
an exact typed root call value/ref, set value, or export/return binding.
The native lowerer verifies source identity, dominance, lifetimes and
every relevant visible/retained graph view. An alias cannot be assigned
a constant or another alias/local; later or self-dependent result
sources are refused even when their type matches. Ref operations use the
actual slot, and each invocation gets its native initialized locals.
Local dependency guards and stable target-only proposals protect
other clients' unsaved drafts without transmitting their values.

For captured native nonserial switch/async roots with supported code
records, the topology remains read-only. Existing owned authored cell
text can be saved, and separately requested approved Build/Run uses the
original enum case, continuation and Task/await lowering. There is no
implicit upgrade, synchronous blocking adapter, or new control-flow
notation. Source-only editing is not editing enum members, case routing,
async completion edges, or private/whole-body contracts.

The narrow current scope does not create/delete local declarations,
change their names/types/storage kind, add alias or set declarations,
edit arbitrary imported call or private graph contracts, or author
execution-enum/async topology. Unsupported profiles, source-record
shapes, dependency/import contexts and ambiguous contracts are refused.
Ordinary saves continue to append confirmed deltas without source-file
writes, C# compilation or project DLL work. See NativeAcceptance
`imported-storage` and `imported-control-flow`.

### Native local lifetime and existing execution-route editing

The serial root local form `$local-new` accepts a stable native ID, display
name, primitive type, and explicit initializer or alias source. For
example `{"id":"count","name":"Count","type":"int","initial":{"constant":0}}`
or `{"id":"borrowed","name":"Borrowed","type":"int","source":{"input":"n"}}`.
The source may instead select an existing typed native output by its
node/optional output name. This is a local draft in the browser; the
preflight only identifies the new local's stable operation target.
The exact native grammar and existing lowering validate the declaration
and every retained/visible graph. Aliases are admitted only on native
alias-capable profiles. No implicit graph conversion or name/type
inference occurs. Confirmed local declarations become independently
editable storage selections for existing supported call/output/set
binding operations. Removing a used local is refused, including use in
retained cells. A removal is one presence receipt; restoring the same ID
restores the latest confirmed initializer or alias source, rather than
the original baseline. Removed IDs are not reusable for new declarations.

Small existing owned switch/async roots (up to 16 nodes and 32 explicit
edges) expose native route destination selections. Stable targets are
`$route:<from>:<port>` for existing next, case, default or completion
ports. Candidate destinations are native node/exit/return IDs admitted
by the original lowering; the current entire graph is revalidated when
an explicit route change is committed. Exact previous destination is
available for Undo and replay. For the first bounded path, route changes
in the same graph conservatively share structural dependencies; authored
cell text drafts remain independent. The original record hashes,
enum members, completion contract and port set never change. Empty
switch case return and changed Task completion route are tested through
real native Build/Run; no invented execution model or synchronous
adapter is used.

This does not yet author new set cells or local metadata/type/role
migration, add/remove enum members/ports or async contracts, create
arbitrary new async/switch frames, or edit larger/private/imported
opaque routes. Existing unsupported contexts retain protected topology.
NativeAcceptance `local-lifecycle` and `flow-routes` cover this slice.

### Native structural Set cells and optional native connections

A serial root insertion slot now allows a native `set` cell targeting
an existing confirmed typed local/alias storage ID. Its explicit
value binding is selected with the native constant/input/local/node
shape. The signature is exactly one `value` input of the destination's
type and void return; no authored C# record, invented callable or
synthetic copy is created. A confirmed Set's value has its own stable
argument target, cell removal/Undo retains the last confirmed binding
and position, and even archived Set references prevent removing their
required local declaration. Explicit native execution updates the real
alias/storage. The existing native specification fixes a local's type
and storage kind after creation (BLUEPRINT_LOCAL_VALUES and
BLUEPRINT_ALIAS_LOCALS); retain that rule rather than silently migrating
or casting connected values. Author a distinct typed local and explicitly
rebind compatible existing connections.

The small native route editor also exposes the absent state for an
existing declared enum case/default or async completion port, with
the original native lowerer's proof of each candidate. A journal-only
`$unconnected` selection removes the actual edge, not a synthetic
graph destination. Adding a compatible connection creates exactly that
native edge. Undo restores the prior presence/destination; restoring
an original captured edge retains its relative order. Native main
next connections remain required by this editor slice. Real switch
default routing and awaited completion routing are tested before,
after disconnect, reconnect and Undo. The underlying enum member IDs,
async signature, completion declaration and code record definitions
stay unchanged. Creating/removing enum members or new async contracts
requires an explicit native definition-hash/source reapply operation
and dynamic port-index lifecycle; that is not silently simulated by
edge creation. No ordinary save compiles or writes source files.

### Native execution enum definition and explicit body reapplication

For the already admitted small, locally owned direct synchronous native
switch root, each code node with a native execution enum has a separate
`$execution-enum:<node-id>` editor. Its confirmed JSON contains the primary
stable member ID, ordered `members` (explicit stable ID, C# name, int32
value), exact current `definitionHash` and UTF-8 `sourceHash`, and the
current authored C# `source`. Edit one member (add or remove) and explicitly
supply the body in this same editor, even if the body is unchanged.
This creates one confirmed journal transaction with the definition and the
body; it does not modify original graph/source files or run a compiler.
The native definition generator computes the new binding, and native
lowering checks the bounded graph and prospective route choices before
the journal is written. A removed member must have no connected case
edge; first disconnect it explicitly. The primary, unchanged member
identities, order and values are locked. Retired IDs remain reserved;
restoring one requires its exact archived declaration.

The projected case ports appear/disappear from the same native graph.
Undo is a new explicit grouped transaction restoring the preceding
definition and body, permitted only while the exact reapplication's body
revision is current and the applicable route dependency still holds.
A later body edit disables the old group Undo. An invalid or stale
definition/body receipt is rejected without committing either part.
Peers compare target IDs against local drafts, including the body and
affected route targets; no proposed source/hash/member values travel
in the notification. The JSON body and member values are sent only in
the approved submission. All committed target changes are delivered
after the durable journal append.

Explicit `--inspect-overlay-authored` lists the confirmed execution
enum contract and its definition hash; the existing exact revision
source-approval digest binds the entire confirmed state. Only explicit
Build reconstructs the native graph and corresponding node record hash
in its separate private build tree, verifies the source binding, and
compiles. Invalid authored C# is retained as text and diagnosed on
explicit Build; no fallback to another artifact. This does not change
the old editor, admit private wrappers or larger/opaque graphs, create
new async contracts, or authorize shared/unknown source records.

### Functional local workspace (integrated project)

The existing approved project entry now opens a semantic Finder instead
of requiring a declaration ID as the primary navigation. The reference
is the checked-in v666 prototype README (Compact/Preview/Data and
independent windows), the real editor semantic authoring and declaration
tree documents, and the already admitted native catalog. It is not the
mockup's simulated data or a second editor model.

- Use the area (Concept, Information, Function, Module), kind or ID/name
  search, then browse all declarations, **classification**, **inheritance**,
  or namespace. Classification and inheritance drill down the respective
  confirmed direct edges; containment/use remain separate relations.
  Namespace groups are presentation headings, not new registered packs.
  Search spans the selected area/kind rather than fabricating descendants.
  Compact shows the short name and namespace; Preview adds proven
  relationship/ownership/capability metadata; Data adds available
  authorized schema contract summaries. Opening a selected declaration
  retrieves actual values only when absent from the local cache. The
  explicit-ID selector remains available. Lists are paged at 48 rows.
- Object panels show the schema contract (when authorized and available)
  and existing typed value editors in a dedicated default property
  section. The schema table is read-only projection of the existing
  versioned descriptor, not a writable alternate contract. Actual
  property, relation, source and structure edits still use the same
  native validated commands and grouped history. Names are shortened for
  display; stable namespace-qualified IDs remain the controlling identity
  and are visible in titles/secondary labels.
- The workspace bar activates a panel; each panel can collapse/expand,
  move earlier/later and switch between standard and full-width layout.
  Close/reopen retains the same local DOM/draft when cached. The local
  tab-scoped layout stores only authorized panel IDs, order, collapse,
  width and active panel, with backward-compatible restoration of the
  earlier ID array. This isn't yet arbitrary free-floating coordinates,
  pointer drag/resize or native window management. No open/close or layout
  notification goes to the server.
- Panel state distinguishes confirmed, local dirty count, conflict,
  pending commit, and unavailable state. Ordinary Save is the existing
  durable semantic delta, not Review; actual peer overlap still needs a
  client-local decision. History remains passive. Build/Run is the
  existing explicit host-approved command on a confirmed revision, not a
  browser-exposed arbitrary execution API. Original project sources
  remain read-only. No runtime/AI/network feature or old editor changes.

### Floating workspace and native vertical cells

The integrated workspace now defaults to free local floating panels;
the grid arrangement remains available. The v666 reference's independent
window behavior and v821 document/vertical-cell baseline guide this
presentation without importing their simulated data or old desktop
state model.

- Drag the title area or resize at the lower-right handle. Panels keep
  independent coordinates, dimensions, focus stacking, collapse and
  content scroll. New panels spread across available columns and
  cascade; movement snaps to the workspace or nearby panel edges within
  14px, with an 8px gap. Canvas and panel sizes are bounded. Activating
  a panel from the workspace bar raises and reveals it. Grid/wide
  views reuse the same controls.
- The window menu is outside the panel stacking context and above
  overlapping panels. Outside click, scrolling, Escape, resize and
  owner close dismiss it. Pointer capture is released on completion or
  cancellation. No server command represents geometry, focus, scroll
  or panel visibility.
- The same store/role scoped tab-local layout now includes bounded
  coordinates, width/height, stacking order, panel and canvas scroll,
  and preferred Blueprint view. The earlier ID-only and panel metadata
  formats remain readable. No project values, code, drafts, auth
  tokens or collaboration state persist in this layout.
- A Blueprint panel defaults to the confirmed graph's vertical cell
  document. Traverse native entry/edges, show actual port labels,
  qualified child identities, inputs/outputs and nested compounds.
  Branch display order is not a claim that all arms execute.
  Existing source, insertion, presence/Undo, typed argument, local,
  output and route controls appear on their exact native cell/edge.
  The same field DOM is moved between presentations, not cloned or
  stored in a parallel graph. Unavailable/removed cells' commands
  remain in the fallback section for explicit Undo or safe refusal.
  The native field/graph view is still selectable. A confirmed
  structural projection reuses keyed presentation elements; a peer
  edit preserves the focused unrelated draft and its caret.
- This implements local window movement/resize and editing existing
  supported graph operations through a vertical document. It does
  not yet move a semantic cell between native scopes, copy arbitrary
  subgraphs, author private/unsupported contracts or provide a
  freeform wire editor. All semantic Save and explicit authorized
  Build/Run boundaries remain unchanged.

### Local project home and explicit runtime jobs

The new opt-in `--local-project-home CATALOG.json PORT` entry hosts the
real integrated editor for up to eight explicitly selected independent
projects. The host selects the paths and approval; the browser sees
only opaque IDs and labels. No path picker, upload, arbitrary URL,
external network access or production authentication is introduced.

Use the existing .NET build and exact admission inspection to obtain an
existing project's approval. For example (PowerShell, from the repo,
substitute **host-selected disposable paths**):

```powershell
dotnet build headless-core/LocalWebProbe -c Release
$probe = "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
dotnet $probe --inspect-overlay-reconstruction "C:\Work\Copied Project" "C:\Work\Copied Project\project.cproj" "C:\Work\Copied Overlay" --integrated
```

Create a host-only catalog JSON containing the exact printed digest
and a new native template slot if desired. All paths must be absolute,
disjoint source/store roots with existing parents; a new slot's source
and store must not exist. Replace the example digest with the actual
inspection result:

```json
{
  "projects": [
    {"id":"existing","label":"Copied project","root":"C:\\Work\\Copied Project","projectFile":"C:\\Work\\Copied Project\\project.cproj","store":"C:\\Work\\Copied Overlay","approval":"<exact inspection digest>"},
    {"id":"fresh","label":"New project","root":"C:\\Work\\Fresh Project","store":"C:\\Work\\Fresh Overlay","templateName":"Fresh"}
  ]
}
```

```powershell
dotnet $probe --local-project-home "C:\Work\catalog.json" 8765
```

The host console prints `HOME_READY` with the private home token.
Open `http://127.0.0.1:8765/` locally, enter that token, then choose
an approved existing project or create the fixed new template.
The existing native creation/admission and exact baseline/replay
checks remain authoritative. No original project is changed by Save.
The home retains the actual editor documents while switching between
projects; closing a dirty editor is refused rather than submitting it.
Recent project IDs persist only in the browser, separately from
per-project local layout. A home restart generates fresh tokens and
resumes the already approved stores without reading original source.
An interrupted creation with a source directory but no admitted store
is refused rather than implicitly adopting or overwriting it.

Build and Run request the displayed exact **confirmed** revision and
registered target. The server copies the complete bounded physical
confirmed journal (up to 32 MiB) and exact admitted baseline to a
private independent snapshot, verifies each physical journal frame
against the accepted live commit, and then releases the live project
gate. This is an explicit Build/Run cost, not ordinary Save. A known
live external mutation blocks writes; ambiguous or corrupt data is
preserved. The native inspector validates the snapshot and prints
`HOME_REVIEW` in the host console including the exact authored
changes and snapshot digest. No browser endpoint can approve it.
The host must inspect and enter the exact printed
`HOME_APPROVE_COMMAND` (the line beginning `approve`) in the same
host console. Only that one snapshot, revision, target and operation
is authorized; the child verifies the exact snapshot bytes again
under its independent writer lock, then calls the existing Builder.
An intervening Save in the live project cannot change this job.

Logs displays actual job state, final execution stdout (bounded),
and compiler diagnostic codes on failure; full inspection and
diagnostics/artifact paths remain in the host console. Build-only
does not run. Stop cancels an awaiting approval or stops the owned
Build/Run child tree. No prior artifact is silently executed on
failure. The job has a bounded timeout and recent history (24
terminal/active records, oldest completed records may leave the
list); private build output/snapshot directories are retained for
host inspection, not automatically removed. This is final output,
not a streaming runtime/graphics/frame-control debugger. Trusted
authored code executes with host privileges after explicit approval,
not in a sandbox. Never admit untrusted code. Ordinary property or
source Save remains independent of Build/Run and does not run the
compiler or read project DLLs.

The actual .NET/Chromium scenario is available as:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=project-home
```

The same full NativeAcceptance command continues to include it.

### Host-selected local pack configuration

This is a deliberately bounded native configuration path, not an
installer/downloader for arbitrary packs. In the original read-only
project root, declare the prospective local candidate's exact
`registry Namespace "relative/pack.cpack";` locator, **without**
a direct dependency. Use the existing inspect/approval command for
the complete source root (including candidate bytes). In the host
catalog entry add `"configurationPack":"Namespace"`. No browser
path, URL, upload or role assignment is accepted.

The first supported candidate is an isolated registered local pack
with an exact zero-argument int/void entry function, one matching
common C# provider, no dependencies or other declarations, no
incoming native references, no existing project entry/always/target
reference and no opaque declaration metadata. It is selected by
the host catalog, not discovered from the filesystem. Candidates
outside this proof remain inspect-only. This does not implement
installation of a previously uncaptured pack into an existing
store, package acquisition, version replacement or live cross-pack
contract mutation.

After opening the project, enter in the same private host console:

```text
configure existing 0 disabled portable
configure existing 1 installed portable,windows
configure existing 2 entry portable,windows
configure existing 3 registered portable
```

The numbers are exact expected confirmed revisions (use the
current displayed revision; ordinary Saves also increment it).
Selectors must be a nonempty subset of the originally approved
native target mappings; Windows/Linux mappings cannot be invented.
Modes:

- `disabled`: remove the selected candidate's registration in
  the next explicit native reconstruction; leave the root entry.
- `registered`: restore the original registry-only candidate
  without direct dependency or entry change.
- `installed`: restore the native registration and add an exact
  version dependency; leave the existing root entry.
- `entry`: same native registered dependency plus explicitly
  select the approved candidate entry.

With no `configurationPack`, only `registered` with target
selection is supported. This command is one confirmed journal
target, separate from ordinary object/source editing. The original
files and captured baseline never change. On accepted configuration,
settings and authorized candidate catalog status update; retained
ordinary drafts are not submitted. Source bytes are still the
original host-approved local candidate, never remotely downloaded.

Nothing compiles or executes from configuration. A subsequent
explicit Build/Run still requires the exact `HOME_REVIEW` snapshot
and separate console `approve` command. The review names the
effective entry, candidate/version, mode and target set. Disabled
targets cannot execute through an old request. Previously prepared
snapshots remain bound to their own exact revision. All actions
above use trusted source only, not a sandbox.

The existing native Stage and RuntimeBase packs can now be captured
in the approved integrated project and consumed by the actual .NET
Builder. A native `stage` declaration is inspect-only composition
metadata. Runtime handle creation/Enter/Write/Stop/Close occurs
inside explicitly approved execution, not through editor Save and
not by treating a declaration ID as a live handle. The exact
external Android/browser alternate C# files can be captured but
are not editable or supported execution targets; shared alternate
locators are only permitted for the same external implementation.

For a **new isolated pack not registered at initial project admission**,
the host catalog can specify `configurationPack` with the desired
qualified namespace and an explicit `localPacks` list (maximum eight
source roots), for example:

```json
"configurationPack": "Local.Greeting",
"localPacks": [
  {"id":"first","root":"C:\\Work\\Pack v1","packFile":"C:\\Work\\Pack v1\\pack.cpack"},
  {"id":"second","root":"C:\\Work\\Pack v2","packFile":"C:\\Work\\Pack v2\\pack.cpack"}
]
```

Each root must be disjoint from every project, store, and other
candidate root; the manifest and its three explicit source locators
are root-level files. The native pack must meet the same isolated
entry contract, with no other dependencies/metadata or external
source. The complete input is bounded to 64 KiB. Linux and NTFS
observations reuse the existing local ownership, link and identity
checks. No network acquisition or browser-provided path is involved.

In the host console, after opening the approved project:

```text
inspect-pack existing first 0
approve-pack existing first 0 <exact HOME_PACK_INSPECT approval>
configure existing 1 entry portable
inspect-pack existing second 2
approve-pack existing second 2 <exact new approval>
```

Use the displayed current confirmed revision, not hard-coded example
numbers. Inspection does not write or compile. Approval re-observes
the selected files, requires the identical inspected identity/bytes and
project revision, and appends a single durable exact-byte receipt.
The newly captured candidate is initially nonregistered, until
explicit configuration. Replacement requires the same namespace,
entry/provider IDs and native public signature. Previously seen
version strings cannot be reused for different bytes; a separately
approved exact prior version can be restored. Old prepared execution
snapshots remain independent. New executions still require separate
explicit Build/Run approval. History and browser definitions expose
only accepted pack identity/version/digest, not source bytes. Source
roots are not read on restart or ordinary Save. The current limited
entry pack path is not a general package manager or new editable
cross-pack contract surface.

### Host-selected transitive local pack graph

A candidate may instead name its root entry and explicitly enumerate
the other pack roots (all disjoint, owner-checked local directories):

```json
{"id":"math-v2","root":"C:/Work/Root-v2","packFile":"C:/Work/Root-v2/pack.cpack",
 "entry":"Local.Math::Main",
 "dependencies":[{"root":"C:/Work/Helper-v2","packFile":"C:/Work/Helper-v2/pack.cpack"}]}
```

Use the same host-only inspect-pack / approve-pack / configure commands.
The entire declared dependency DAG is validated against the native
Registry and Planner for portable, windows and linux. All selected
packs must be reachable by exact declared versions. Missing, extra,
cyclic, mismatched or ambiguous inputs are refused. Up to eight
function-only packs, 64 KiB per pack and 256 KiB total, with native
primitive/array contracts, direct locally declared default providers,
unscoped imports, and common C# bodies (optional named target variants).
The native entry must have the original zero-argument int/void shape.
The closure must retain the same pack edges, native declaration IDs,
signatures, provider/import identities and target body keys to replace
it. Each previously approved namespace/version must retain identical
input bytes; the next approval captures the entire replacement in one
confirmed revision. Only the root is a direct project dependency;
native transitive dependencies are retained. Catalog metadata is
read-only, including the dependencies. No new package downloads,
arbitrary source discovery, schema/module/object package import or
cross-pack contract editing. No runtime hot swap; an already prepared
revision remains exact and independent. Ordinary editor Save never
reobserves these roots or compiles.

### Explicit interactive Stage runtime

A host catalog slot may opt in with `"interactiveStage":true`.
This exposes **Stage Run**, separate from ordinary Run, in the
local home. The exact native entry must be the fixed
`headless-core/Shared/StageInteractiveAdapter.cs` Source body with
its native Stage typed imports and actual native provider choices;
see the `StageFixture` in NativeAcceptance for the complete
existing-format project and original StageLab consumer provider
declarations. Arbitrary or changed authored entry text is refused
for this mode even after snapshot approval. The normal explicit
Build/Run remains a separate capability.

The operator approves the exact confirmed revision, target and
interactive mode in the existing host console before any runtime
control is available. The actual native Builder compiles the
approved project in the private snapshot. The native entry owns
the original Stage/RuntimeBase handles and runs typed commands on
its creating thread. Browser controls only two named scalar slots:
Create, Enter, Write (exact signed 64-bit text), Stop, Close,
Transition (keep-prior / stop-prior with both current epochs),
Advance (0–1000 ms explicit elapsed time with actual fixed-step count),
Subscribe / Poll / Unsubscribe (non-owning scalar/revision observer),
and Finish (close both then exit); they do not receive raw handles or
submit code/path/command strings. The host-only loopback token is
required; ordinary project tokens cannot control these jobs. One
command is in flight, the prior runtime sequence must match, exact
epoch is checked by the native adapter,
and only actual returned state is displayed. Runtime state is
ephemeral, not editor data or a confirmed journal change.

An active runtime continues using the explicitly approved snapshot
if another editor Save is confirmed. Finish performs native Close;
the existing Stop cancels the owned process tree and does not claim
graceful resource cleanup after a forced kill. Job life is bounded
by the existing four-minute Build/Run timeout, with bounded control
and output records. This is a local, host-enabled scalar Stage
control proof, not a general graphical runtime/physics debugger,
custom schedule registration/hook editor or native graphical renderer,
arbitrary live function invocation, live code replacement, or mod
loader. Native Windows behavior must be tested separately.

### Creator-enrolled local collaboration (loopback)

This optional mode replaces the fixed demonstration participants for
one newly initialized managed project store. Set
`"collaborationOwnerHash":"<lowercase SHA256>"` in its host catalog
entry **before the store exists**. The selected source remains local,
read-only and owner-checked by the existing exact-input admission.
For a new project, use the existing `templateName` path. For an
existing-format source, enrollment owns the new managed overlay,
not a claim of authorship of someone else's original project.

The creator chooses a private, random 32-byte secret encoded as
64 lowercase hexadecimal characters. The digest is SHA256 of the
ASCII hex string, not the decoded bytes. For example, in PowerShell 7
with the project's .NET environment:

```powershell
$creator = [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).ToLowerInvariant()
$creatorHash = [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes($creator))).ToLowerInvariant()
```

Keep the secret separately and privately, put only the digest in
the catalog. Do not put either a participant credential or the
creator secret in URLs, application source, logs or chat. The
creator digest is part of the immutable private baseline bytes
and thus the journal scope. A restart with absent or changed
enrollment cannot claim the store through ordinary home Open.
No retroactive enrollment of an older unbound overlay is supported.
The local OS/source/store owner and private host process/console
are trusted; this is not protection against an arbitrary program
already controlling that OS account or the host process.

Start the same loopback `--local-project-home` entry. The home
startup token alone does not unlock an enrolled project. In the
private host console enter:

```text
owner shared <creator-secret>
invite shared Alice editor
invite shared Bob viewer
invite shared Observer scoped-viewer Integrated.App::Other
participant shared <participant-id> viewer
participant shared <participant-id> editor
participant shared <participant-id> revoke
```

Here `shared` is the host catalog slot ID. The host console
returns the one-time invitation and distinct participant ID. Give
the invitation privately to that participant, with the local
project page address `http://127.0.0.1:<port>/project/shared/`.
The participant enters the invitation into the password field
and clicks **초대 수락** (accept invitation). The invitation expires
after five minutes and cannot be consumed twice. It is exchanged
for a separate participant credential, kept in the tab's password
input for reconnect; no role is selected by the
browser. Separate browser contexts represent independent participants.

- Editor: current authorized project catalog, data and ordinary
  editing using the existing target-only negotiation.
- Viewer: same project read scope, no edit/vote or host execution.
- Scoped viewer: one explicit object, plain admitted scalar fields
  only, no related schema/definition/source/history/other-object
  values, no write or vote. Rich graph, reference and compound
  projection is intentionally not admitted for this role.
- The creator remains the only host operator. Participants cannot
  access the home control token, approval, pack, runtime or Build/Run
  operations. The owner still explicitly approves each execution.

Role change invalidates the affected sessions and forces reconnect
under the same participant credential. A viewer cannot submit a
parked editor draft. Revoke also cancels outstanding proposals
involving that editor, invalidates its credential and removes it
from the voter set. Already delivered information cannot be
recalled; the app hides/retires the revoked workspace and preserves
dirty input only locally. Open/close never registers server panel
state, and invitation/role operations never commit editor data.
Ordinary Save remains exact confirmed deltas with no compiler/DLL
or source reopening.

New creator-enrolled stores now have an immutable
`DurableCollaboration` baseline flag and a separate private
`collaboration.journal` bound to the exact project baseline.
Participant ID, credential **digest** (never the bearer itself),
role/scope and irrevocable revocation survive host restart.
Invitations remain short-lived process-local one-time capabilities.
The owner can inspect actual grants using `participants shared`.
Retain the participant credential privately to reconnect after
restart; the browser does not persist it automatically.
Old enrolled stores without the flag keep their previous ephemeral
behavior; no migration, file rewrite or implicit authority claim.
Incomplete/corrupt/missing authority journal in the durable mode
blocks reopening; it is never silently truncated to an older grant.

Current limits: 128 member records including revoked records,
64 sessions, 2048 total authority/chat revisions and 256 chat
messages. These are bounded experimental lifecycle limits, not
finished retention policies. No automatic role regrant. A lost
invitation redemption response may leave a durable grant with an
unreceived credential; owner lists/revokes it before re-inviting.
Within the 40-second session lease, reconnect with the matching
credential fences the old session and releases pending consent.
It obtains a fresh authorized snapshot and retains local dirty
draft inputs, with no replay or implicit resubmission of drafts.
No panel registration is introduced. After the lease expires or
the server restarts, the same grant enables a fresh session.

### Project shared chat and attachment lifecycle

Durable creator-enrolled projects have a separate shared chat.
Full editors and viewers may converse; the one-object restricted
viewer has no shared-chat capability (chat can contain unrelated
project information). Messages and optional single opaque attachment
are written to the owner-private collaboration journal before
receipt. They never change project declared data, participate in
draft preflight, trigger compilation, or travel in Build snapshots.
Text is capped at 2048 characters, attachment at 48 KiB, and the
attachment has a plain display filename (not a filesystem locator).
No inline rendering, execution, package install or source import.
The transfer is a download-only octet stream.

Guests see only current-session live deliveries and their own sent
messages; no historical page, no attachment lookup from a previous
session, no automatic private duplicate archive. Reconnect creates a
new session and clears the rendered chat. Unsaved local text stays
during a temporary interruption; it is never sent automatically.
Only the creator has the bounded paged durable archive and attachment
access across restarts. Already delivered content cannot be recalled,
and a download explicitly chosen by a user is not an automatic
archive. Chat delivery to a disconnected client is best effort;
there is deliberately no guest replay backlog. Attachment permission
is tied to the session in which the server delivered the message.
No retention/deletion/export policy is assumed yet.

### Explicit private-LAN TLS participant listener

The existing host console and home/admin browser routes remain
loopback only. For a **trusted local network**, explicitly opt in
to a second TLS listener in the host catalog:

```json
{
  "lan": {
    "address": "192.168.1.20",
    "port": 8766,
    "certificateFile": "C:/Private/ConfectoryLocal.pfx",
    "passwordEnvironment": "CONFECTORY_LOCAL_TLS_PASSWORD"
  },
  "projects": [
    {
      "id": "shared", "label": "Local shared project",
      "root": "C:/Work/Source", "store": "C:/Work/Managed",
      "templateName": "Shared", "collaborationOwnerHash": "<creator digest>",
      "lanEnabled": true
    }
  ]
}
```

Substitute a real assigned private IPv4 address and an operator-owned,
private local PFX containing a current server certificate with that
exact IP in its SAN. The optional password is provided in a private
host process environment; it is not in the catalog or URL and is
removed from the host environment after loading. Clients must already
trust the certificate using the normal OS/browser trust mechanism.
Do not bypass certificate warnings. The listener binds only the
selected local address, uses TLS 1.2/1.3, accepts same-subnet private
IPv4 clients and exact Host, and serves only individually enabled,
creator-unlocked durable projects at
`https://<selected-address>:8766/project/shared/`. The host token,
owner editor credential, Run/Build and other administration cannot
authenticate through that listener. No public bind, proxy trust,
automatic firewall modification, port-forwarding, multicast discovery
or external service. The network operator must keep it on the trusted
local network; application checks do not replace network firewall
policy. `127.0.0.1` is also supported as a separate TLS local-only
endpoint for isolated verification, not evidence of a real LAN.

NativeAcceptance tests two independent Chromium clients over the
actual isolated TLS endpoint with exact synthetic certificate SPKI
trust scoped to its separate test browser. No production trust settings
are changed. Physical two-device LAN traffic and native Windows
runtime must be verified separately. Internet exposure, remote identity,
certificate provisioning and multi-device account management remain
out of scope.

### Owner participant roster and native local supervision

For a durable creator-enrolled project, the **참여자** button in the
host home shows actual admitted participant IDs/roles/current
connectivity, revoked records and recent durable role changes
(revision, identity, role, revoked). It is a passive bounded
50-record audit; no credential hashes, guest history or window
presence. Existing owner console controls remain authoritative.

A creator-enrolled project's host catalog may additionally set
`"localSupervision":true`. Choose **프로젝트 도우미** in the participant list,
then **프로젝트 도우미 시작** to start the local session. This is
a deterministic local diagnostic provider, not real AI, Codex,
automatic project analysis, or a game runtime mode. The sidecar
compiles only fixed embedded sources from the existing native
Agent, Helper, WorkerTasks, FileStream packs and supervision
example provider/verification contracts, plus the bounded owner
adapter. It never executes or sends project-authored code, reads
project source for tasks, contacts an external service, or compiles
as a consequence of ordinary Save. The operator controls an
explicit separate process. The normal project Build/Run path and
its own approval remain independent. State lives in fixed private
`supervision/helpers` and `supervision/tasks` under the managed
project store; neither included in project reconstruction.

Native Helper list shows Main Helper and recruited immutable
personality/speciality profiles. Worker status dots are nested
under the responsible Helper; hover displays goal and task status.
The selected Helper card supplies the actor and current lease. Use
**작업 및 프로젝트 기억** for assignments and memory. Each live task
presents the operations available for its state. Verification is
separate from completion and never saves a project automatically.
Helper conversation uses native ProjectContext and the explicitly
borrowed local Agent; the former private-memory Helper.Talk shortcut
is no longer used by this project consumer. The fixed mock returns
a deterministic local reply. See scoped durable memory below; no
Worker chat/promotion or live provider.

Only confirmed failed/ended ordinary supervisor can be temporarily
replaced by the Main Helper; slow/unreachable alone is insufficient.
Native Recover inherits immutable profile, retains active Worker/task/run
and advances actual controller epoch. Stale actor/epoch is refused.
Explicit current-controller handoff returns authority to original
supervisor. If only the Main Helper disconnects, close that Helper channel
and explicitly confirm the end of supervision in Home. A fresh paired
project Helper with proposal access can request claim. The owner must
approve the exact request. The task pack advances the controller epoch.
The existing chief and current controller can read a restricted worklog.
request-work highlights a remaining task for a separate owner decision.
Neither operation applies an edit or starts a worker. Fresh execution
and review are required. Chief-only capabilities stay with the original
identity and are paused while a different controller supervises the work.
Close the replacement channel before explicitly returning control. ChiefJournal
shows actual separate directions/recovery history; the Augment
control checks native chief-only authorization. This test surface bounds
tasks to 32 and native storage to the existing supported private
file layout. Close uses original WorkerTasks/Agent/Helper cleanup;
reopening preserves durable task lineage and does not redispatch
an old run. Unexpected storage entries/links fail closed. The
private local host OS-account trust remains the boundary; not an
arbitrary-process sandbox.

Source-free semantic algorithm projection callback remains a
separate explicit gate: no callback per keystroke, non-function
edit, diagnostic task, or ordinary Save is enabled by this slice.
Multi-target and source-changing Worker proposals, automatic source-free
function projection dispatch, richer responsible-Helper artwork, broader
Helper memory/conversation UI and approved provider connections remain unfinished. No external calls, LAN public exposure or
production credential changes are part of this mode.

#### Explicit Worker scalar review and native Augment

Choose `assign-proposal` with the exact existing locally writable object
ID and one basic int/bool/string field. The host captures the actual confirmed
field value/version and native WorkerTasks receives a deterministic structured
task. After explicit Start/Release, the result is a typed semantic delta
(int +1, bool inversion, bounded string suffix). No raw file edits, source
scan or project compilation. Select the Task and open its review to see
the object name, field, previous/proposed values and revision. Owner
approval stages the exact result in the ordinary editor; an existing own
draft is retained rather than overwritten. Normal target-only preflight
and peer-local pass/rebut still apply, including closed panels. No value
is passed in preflight. Peer rejection retains the draft; owner
rejection/Cancel/Close withdraws outstanding authorizations without
reverting a confirmed revision. A stale or expired approval never
silently becomes an ordinary Save. Only a successful confirmed
delta carries immutable Worker/Task/Helper provenance, and
`verify-proposal` requires that exact journal receipt. The responsible
Helper appears on the actual edited object's catalog entry; later
human saves do not acquire Worker provenance. Ordinary human Save
still needs no self-review.

The chief can explicitly `augment-open` a selected scalar and
`augment-reroll` with direction text. This uses the original native
Augment pack's Open/Reroll/Select/Command, with a fixed read-only
projection of confirmed field metadata and a deterministic local
provider. The actual planner must bind every selected workspace and
mutation tool to the read-only adapter; all source mutators refuse.
Three cards display rarity (idea deviation, not quality),
risk, effort, and tags. Select creates an actual native ready Task,
not a source change or completed implementation; repeat selection does
not duplicate it. Skip clears current batch, reroll captures current
scope, stale selected fields refuse selection. The private
`supervision/augment` history reopens alongside task history.
In a creator-enrolled project with local supervision enabled, open
an object and start the local Helper session. On the Main Helper
card select an open object's writable scalar and choose **범위 열기**.
The selector is local. Only the explicitly chosen ID and field go
to the host, which checks eligibility and reads the confirmed value.
Draft input stays in the editor. Choose **세 카드 다시 제안** with
an optional direction, or enter an idea and choose **내 제안 추가**.
Custom ideas use the existing Augment journal. The panel shows the
latest 12 active custom cards for that field and the total count.
Skipping generated cards keeps custom ideas. Archiving a custom
idea keeps its selected task. Select **Task 배정** to create the
ready task and **편집기로 이동** to return to its field. This opens
the ordinary editor with any local draft intact. Only a matching
ready selection can be cancelled through **시작 전 배정 취소**.
The diagnostic Start and Cancel commands cannot substitute for
implementing a plan or cancelling its native selection.

On a supported int, bool or string, the variation card shows an exact
before/after candidate from the ordinary deterministic scalar Worker.
The remaining cards and custom ideas are narrative only. Direction text
is context and cannot prescribe code or authorize an edit. No external
model or user-authored execution runs in this path.

Native local acceptance sections:

```
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=local-supervision
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=worker-scalar-proposal
```

The complete NativeAcceptance command includes this test.

#### Grouped independent Worker changes

`assign-group` takes two to eight distinct existing writable primitive
targets, one `qualified object ID | field` per line. The same native
Worker produces a typed array of deltas on fixed current revisions.
Review selects any nonempty subset of those proven independent scalar
targets. Selected targets alone are announced (IDs and versions only);
the existing project participant negotiation applies to the entire
group including drafts in closed panels. The whole selected array is
validated again, persisted in one confirmed journal frame and published
after durable success. Owner drafts are not overwritten while staging,
and other clients' drafts remain local even after consent. An adopted
subset has a real receipt but **does not complete the original Worker
task**; a remaining or stale target requires a new explicit task.
Partial selection is not offered for structural, reference, compound,
schema, dependency-coupled or source-changing deltas. Ordinary human
Save remains review-free.

#### Public function projection and help

The historical selected-function Roslyn syntax analyzer from the
Checkpoint 9 implementation is linked directly; no compile, execution,
private-source snippets, private aliases or semantic proof is involved.
In an admitted function document, use **공개 알고리즘 · common** (or an
admitted direct C# variant) to read its public qualified syntax tree.
The owner of a creator-enrolled project with `"localSupervision":true`
can explicitly request the current variant's projection, or drain the
pending confirmed-function batch from Helper's **확정 함수 의미 투영 ·
변경분 갱신** control. For an explicit automatic local consumer, add
`"projectionMaintenance":true` to that host project entry. It runs the
same fixed local analyzer after a short 250 ms coalescing window;
confirmed human body edits enqueue only the affected variant, not
keystrokes, non-function data changes or speculative drafts. The
callback runs outside the ordinary Save lock; publication rechecks the
exact accepted body version, revision and the fixed declared contract
before persisting a bounded source-free artifact in the separate
private `projection.journal`. The journal is a derived cache, not a
project change. Restart replays pending accepted body deltas and the
cache; stale/incompatible artifacts are not served. No automatic
provider start or external model call occurs. Ordinary Save still
does not compile or open project DLLs.

Function/schema help uses the approved native description and
`editorHelp*` / `editorTag*` metadata. XML fragments such as
`<summary>`, `<param name="...">` and `<returns>` are rendered as
safe text labels/content, never markup or external resources. Full
authorized participants may read the source-free projection; a scoped
object viewer may not read hidden functions, and guests cannot invoke
the host callback. Public syntax trees carry explicit uncertainty and
syntax diagnostics; no claim of behavior validation is made.

Current scope: fixed admitted direct local C# implementation variants
with unchanged public contract/import declarations. The view is a
bounded root tree (192 nodes, eight levels, explicit truncation).
Direct admitted help only; metadata authoring/inherited help migration,
newly introduced/changed contract and Blueprint projection, changed
external-pack help, and author-provided AI source/algorithm projections
remain separate gates. The future AI body task must supply its own
matching projection; Worker-origin edits are deliberately not queued
for automatic human maintenance. The scalar Worker tasks above never
author functions. No project source is changed by the projection.

Focused acceptance:
```
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=worker-scalar-proposal
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=public-projection
```

#### Same-task authored body and Blueprint public structure

`assign-source` supports the explicitly admitted, unchanged direct
C# contract `() -> int` with a body consisting of a single integer
literal return. The local deterministic Worker actually emits the
next literal-return body **and its matching source-free syntax
outline** in the same native task result. The host recognizes the
fixed recipe and verifies the exact body/contract/provider hashes,
source version and outline before approval. This is not arbitrary
AI source generation. The owner sees the proposed source and public
outline, then the usual target-only participant negotiation applies.
The accepted body and Worker-supplied projection are in the same
confirmed journal frame, with the actual confirmed revision bound
on replay. No separate projection journal append, new task, compiler
or automatic maintenance is needed. A subsequent human source edit
continues using the ordinary confirmed-source callback. Explicit
Build/Run is still separate.

The public function document also supports an admitted common
Blueprint graph. It projects the exact current native graph view,
scoped stable node IDs (including nested child paths), typed inputs
and return, control ports, local types, bindings/entry/output links
and safe bounded authored intent text. It never includes authored
cell code, source file paths or literal binding values. An opaque
authored cell is explicitly behavior-unverified. Identically named
nodes in different implementations remain distinct. The selected
view is bounded (192 projected nodes, 384 edges, 240000 UTF-8 bytes
or explicit refusal). This is a read-time projection of accepted
state, not a stored shadow graph or execution proof.

`assign-compound` supports the original admitted present compound
cell whose native topology still exactly matches the admitted graph.
The Worker proposes the whole existing group removal as one
native marker. Review shows the affected cells and connection
counts, and exact child dependency versions. Partial selection is
not available. Any changed dependency or topology refuses the old
proposal; closed child drafts still rebut through the existing
target-only negotiation. The native confirmed group marker and
dependency receipt are one frame, leaving child source bytes/values
available for ordinary grouped Undo. This is not unrestricted
multi-declaration structural proposal authoring.

#### Private scoped Helper conversations

The project consumer now uses the original native
`Confectory.Helper::ProjectContext` with the durable current project
identity and `allowCommon=false`, rather than passing the private
Inspect/Talk memory record to the Agent. Worker dispatch uses the
original owning Helper's eligible scoped context even when a
temporary supervisor controls the task. The provider request
retains a bounded recent context (up to 16 entries, 32000 JSON
characters). No legacy-private, other Helper or other-project
memory is automatically included.

In the owner-only Helper panel, `remember-project` stores an explicit
memory ID (in the other/ID input) and text through the real native
RememberScoped contract. Identical repeats are idempotent and a
different payload at the same identity is refused. `context` opens
the selected Helper's recent eligible context without starting a
provider. `talk` invokes the fixed local Agent, then persists one
completed user/reply turn as a project-scoped native memory entry.
Incomplete or failed persistence is not presented as a durable
turn. Reopen via `context` retains it without replaying Agent
requests. It is not project shared chat or a guest archive; only
the creator's private Helper panel can read it. No direct Worker
chat, AI service login, connection, external call or automatic
remote dispatch. Common memory and cross-project Helper membership
remain separate policy gates.

Additional focused acceptance:
```
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=worker-source-graph
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=local-supervision
```

#### Project-independent Agent connection settings (offline gate)

The existing loopback `--local-project-home` catalog may include an
optional owner-private configuration, independently of project roots
and project revision journals:

```json
{
  "projects": [],
  "agentConnections": {
    "store": "/absolute/private/agent-profiles",
    "installations": []
  }
}
```

Use an absolute native path on Windows too, with normal JSON escaping.
The store is a new private journal directory or a previously initialized
one, disjoint from all admitted project, source, pack and working roots.
The host may supply a bounded list of installations, each with `id`,
`label`, absolute `executable` (native `codex` or `codex.exe`) and
lowercase SHA-256 `sha256`. Only the host operator supplies this catalog;
the browser sees installation IDs/labels/kinds, not paths or digests.
There is no executable discovery, download, or package installation.
The optional `fixtureMode` is restricted to the exact current
LocalWebProbe assembly and owned acceptance modes, not a general
executable configuration.

Open **AI Agent** at Home, even with no open project. The settings and
connection-method descriptors come from the original AIConnection,
Codex and Responses native declarations. Credential references are
public binding names only (never literal credentials); managed home,
external session socket and HTTP endpoint are not editable here.
Choosing one method retains inactive method settings. Save is
configuration only, requires the current profile version, and does not
check, login, connect, or run any provider. Unsaved profile drafts
stay local when switching profiles until explicitly reset.

An explicit checked acknowledgment permits a bounded offline check.
For a host-approved installed CLI this is exactly `--version` with
a cleared environment and a fresh private empty home, against the
historically recorded supported version 0.159.0-alpha.3, with exact
executable bytes checked before/after and linked paths refused.
It does **not** establish current account/model/protocol compatibility,
and is not a sandbox against noncooperating same-account programs.
Only the owned deterministic fixture tests initialize/config-read and
refusal of configured MCP/plugins. No real app-server, account read,
device login, credential access, remote model call, tool/MCP dispatch,
project content transmission, or usage authorization is performed.
Responses/desktop/Work methods remain configuration-only.

Checks are cancellable, bounded, session-local and expire after ten
minutes. Saving a different profile version invalidates old evidence;
a stopped check cannot publish late results. Disconnect withdraws
session evidence without removing the saved profile. Reopening the
server replays configuration only, not a connected account or project
binding. Owner-only binding to an opened creator-enrolled project
is separately explicit; only the currently checked fixed local
deterministic fixture can start existing native Helper supervision.
An active supervision session fences changes to its bound profile.
Configurations without the optional Agent registry retain their
existing deterministic-only supervision behavior. Participant
sessions cannot access the private profile routes. None of this
changes ordinary human Save or the project data journal.

Switching providers within one profile keeps the previous method,
installation selection and unsaved fields in this browser tab. Return
to the original provider to read its check result. After Cancel, wait
for the owned process to exit, check **승인된 설치의 계정 없는 오프라인 확인**
and use **연결 확인** again. A switch alone needs no settings save.
Only the visible provider is saved. Saving or resetting clears parked
alternatives. No permission checkbox transfers between providers.

Focused owned-fixture acceptance from the repository root

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=agent-reconnect
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=agent-connections
```

The full NativeAcceptance command includes both. The version-only
executable and protocol fixture are repository-owned synthetic
processes, not actual account/provider checks. Tests cover cancellation,
timeout, stale revisions, offline refusal, profile persistence,
project-bound local Helper execution, active fencing and guest denial.
Actual installed Codex/device authorization and native Windows
execution of this new slice require separate verification.

#### Owned fixture authentication and exact project scope

After a successful **owned protocol fixture** check (not an installed
CLI's version-only check), the global Agent panel offers a synthetic
device-authorization exercise. Explicit begin and completion approvals
are distinct. The current approved fixture runs a bounded local
process that exercises the fixed login/start, synthetic consent and
account/read sequence without refresh. It generates no real device
URL/code, account credential or live service session. Successful
authentication is held in memory and tied to the exact still-current
profile/check receipt. A profile change, a new check, disconnect,
revocation, expiry or host restart invalidates it.

Selecting this profile for an opened, creator-enrolled project does
not authorize data access. The owner can separately approve **one
existing eligible local scalar** by its stable object and field IDs,
with read permission and optional draft-preview permission. The
server checks the same native Worker scalar eligibility and current
confirmed journal value. Repeating the identical valid scope does
not require another approval. Expanding/replacing the scope requires
new consent and invalidates the prior scope ID. Scope is isolated
per project, current profile and authenticated session, and expires.
The default maximum scope lifetime is ten minutes; a shorter
host-selected `fixtureScopeSeconds` (5–600) is for owned test fixtures.

Read returns only the current confirmed scalar and its revision.
Preview uses the existing deterministic Worker candidate calculation;
it is **not** a Worker receipt, a committed change or an approval to
execute arbitrary Agent tools. Both are read-only operations on the
project store, and never send user drafts or project content to an
external service. Existing native Worker proposal/review, local
collaboration and ordinary human Save remain separate. Only the
previous local deterministic Helper provider can start a supervision
session; the authenticated CLI fixture cannot. Real device/user
authentication, stable provider-account verification, tool/usage
grants and actual provider request integration remain open.

#### Next Windows verification and manual local editor

From the repo root, use the single consolidated native entry:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers
```

Alternatively use `./headless-core/NativeAcceptance/Run-Windows.ps1`
with the existing PowerShell policy. The .NET harness builds the
probe, runs every scenario in a new temporary directory, prints each
PASS, performance distributions, and the evidence directory.
On failure it retains the evidence and exits nonzero. The focused
fixture-auth scenario is `--section=agent-authorization` after the
`--` argument delimiter. No additional test-tool installation is
needed if the existing .NET 10 and Chromium/Edge environment that
previously passed acceptance is still present.

Manual **new disposable project** editor launch, independent of the
automated harness (choose an unused loopback port if 8765 is busy):

```powershell
dotnet build headless-core/LocalWebProbe -c Release
$probe = "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
$trial = Join-Path ([IO.Path]::GetTempPath()) ("confectory-editor-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $trial | Out-Null
$catalog = @{
    projects = @(@{
        id = "fresh"; label = "Local editor trial"
        root = (Join-Path $trial "source")
        store = (Join-Path $trial "overlay")
        templateName = "Fresh"
    })
    agentConnections = @{ store = (Join-Path $trial "agents"); installations = @() }
}
[IO.File]::WriteAllText((Join-Path $trial "catalog.json"), ($catalog | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
dotnet $probe --local-project-home (Join-Path $trial "catalog.json") 8765
```

Open `http://127.0.0.1:8765/`, enter the private console HOME_READY
token (do not share it), choose the new project, edit through the
catalog, Save and reopen the panel. Build/Run still requires explicit
current-revision approval at the host console. This new-project
example intentionally has no creator enrollment, Helper sidecar or
approved executable. Agent configuration can be opened from Home,
but actual provider authentication/execution is not activated.
Keep the printed trial folder/catalog to reopen the same managed
store later. Existing project import uses the separate explicit
inspection/approval procedure above. Neither path overwrites an
original project. Windows execution of the newest implementation
must be verified separately from cross-build.

#### Owned fixture scoped protocol turn

After the owned fixture authentication and exact scope approval above,
the Agent panel has two explicitly local execution buttons. The
version-only real CLI, Responses, Work, and Desktop/IDE routes cannot
use them. The host launches **only** the current hash-approved
Confectory assembly in its fixed fixture mode with an empty private
home, no arbitrary command, external endpoint or credentials. In each
fresh process the adapter verifies the recorded protocol version
and empty MCP/plugin policy before any scalar is transmitted.

The owned fixture requests exactly the selected object/field's
current confirmed scalar through a bounded read message. With the
separately approved draft permission, it can request one typed
candidate based on that exact scalar revision. The host validates
the candidate using the existing deterministic Worker recipe and
returns an explicitly unconfirmed preview only. Unknown tools,
different targets, extra arguments, changed basis, unauthorized
drafts, malformed/out-of-contract values and unexpected output are
refused. No filesystem, command, arbitrary code, network, project
snapshot, or commit tool is implemented. This is a fixture-specific
stdio protocol exercise, **not** real Codex dynamic-tool parity
or a native Worker Task/receipt. It cannot enter the Worker approval
or confirmed project journal.

One turn per project may be active. The editor remains independent
while it runs. Explicit cancel, scope/profile withdrawal and expiry
interrupt the owned child; the request waits for bounded cleanup.
Result publication rechecks the exact current scope and the scalar
version/value/type, so unrelated confirmed edits can survive while
a changed target makes the turn stale. Revocation cannot recall
data already supplied while authorized. The eight-second process
bound and isolated empty home are not general OS sandbox or
noncooperating program guarantees. No child output is logged or
returned as an arbitrary message.

For a manual **disposable** trial, start with the new project Home
catalog example and apply the creator enrollment instructions above
(`collaborationOwnerHash`, operator `owner shared <creator-secret>`,
`localSupervision:true`). Use project slot ID `shared`. Before its
first boot, add a single host-approved fixture installation to
`agentConnections.installations`: `id:"ready"`, a human label,
`executable` equal to the absolute built LocalWebProbe.dll path,
its lowercase SHA-256 from `Get-FileHash -Algorithm SHA256`, and
`fixtureMode:"ready"`. Do not point this at an actual Codex installation
or a user project. Open the project and create a local scalar schema
and object using the editor (for example an integer Count field).
Then in **AI Agent** create a Codex/local-cli profile selecting
the owned fixture, Save, approve offline check, begin/complete
synthetic authentication with separate checkboxes, bind the current
project, enter the exact object/field IDs and approve read and
optional candidate permission. Click local fixture read or draft,
and observe the returned confirmed value and optional unconfirmed
candidate. Ordinary property Save remains separate. In the
deterministic acceptance fixture the target is
`Integrated.App::Anchorone / Count`.

For reproducible browser acceptance without manual setup:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --section=agent-turns
```

This executes both happy and negative owned fixture modes through
the actual Home browser entry. The original consolidated command
also includes this new scenario. No actual provider account or
live request is part of the test; native Windows runtime must be
tested independently.

#### Optional AI-free projects and independent global Helper

The default host project slot has `localSupervision:false` (or omits
it). Project creation, editing, direct confirmed Save, Build/Run and
reopening do not need Agent profiles, Helper, an AI pack, or
supervision. Home labels that mode and hides the project Helper
control. Setting up a global Helper does not automatically recruit a
project Helper or grant a project session. An explicit creator-enrolled
`localSupervision:true` slot and its own current Agent binding are
still required for the existing project supervision path.

The owner can separately opt in to a **global** Helper store, using
the usual loopback Home with an independent Agent profile store:

```json
{
  "projects": [],
  "agentConnections": {
    "store": "/absolute/private/agent-profiles",
    "installations": []
  },
  "globalHelpers": "/absolute/private/global-helpers"
}
```

Choose absolute disjoint local paths under existing parents; on
Windows use normal escaped native paths. No Helper store or compiled
sidecar opens until the owner explicitly starts the global session.
In **AI Agent**, create/check a `Local deterministic fixture` profile.
Open **전역 Helper**, select that checked Agent and start the session.
Explicitly recruit a global Helper with immutable identity,
personality and speciality. The global session builds only the
committed fixed native Agent, Helper and FileStream packs with the
owned deterministic provider; no project registry, WorkerTasks,
Augment or source-edit tool is admitted. The provider receives no
inherited credential environment and no actual account/network
session. This session selects one current local mock profile;
persistent per-Helper Agent reassignment is not yet implemented.

Choose the Helper, type a message and use **보내기** or Enter.
A checked local mock profile authorizes the bounded conversation.
One gesture prepares and starts the exact message with that Helper's
immutable profile, completed conversation history and empty project
identity. To add common memory for one message, select **이번 대화에
공통 기억 포함**, inspect **공통 기억 포함 내용 확인** and explicitly
approve the preview. Cancel keeps the input without dispatch.
Both paths check the exact request identity, context and physical
history version. Only completed provider events become replies.
The native FileStream conditional write records the completed turn.
Reopen never automatically replays it.

With Agent profiles enabled, Home checks the selected profile and
project binding again at dispatch. If readiness expires, the draft
remains available. Close the session, recheck the local profile and
reopen before sending. A profile saved on disk does not extend the
ten-minute check across restart. Read and draft permissions for
project tools require their own exact project and target scope.
A failed/stale preview does not silently overwrite history. A failed
history save is distinct from a received reply. Limits are explicit:
32 global Helpers, 24 completed turns per Helper, bounded context and
512-character input; native Agent's fixed per-session request limit
also applies. Close/reopen renews the provider session without
replaying requests.

The global store has a separate private owner lease and actual native
Helper common-memory storage. Completed histories use hashed
case-sensitive Helper identities (not filenames chosen by the browser)
and separate CAS files. Global and project Helper stores have no
automatic cross-membership or memory import. Even identical visible
Helper IDs in two projects and in Home are separate identities.
Project context remains current-project-only. Automatic sharing of a
global Helper's common memory into an enrolled project, persistent
membership/reassignment, a combined cross-project roster and a real
provider are not implemented here. Do not infer those permissions
from the global session or use the private native Talk shortcut.

**Save boundary.** The reconstructed editor has one common confirmed
revision path for ordinary human and accepted Worker changes. It is
independent of optional Agent/Helper configuration and has no
AI-specific Save/Review/Confirm stage for normal human Save. The
historical `Confectory.Save` pack owns private draft workspace
Write/Read/Restore and CAS receipts (see `packs/save/README.md`), not
this new confirmed revision protocol. Its legacy draft ABI has not
been restored into the new browser. Wiring it to server-side drafts
would contradict local-only unsaved input; do not automatically
import or rewrite old drafts. The global Helper uses the same native
FileStream CAS primitive for its own memory/history, not a project
journal or a project Save. Durable client-only draft recovery and a
general compatible Save-pack interface remain separate work.

Focused scenario through the actual browser Home:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --section=global-helper
```

The scenario starts with zero projects, verifies global history and
explicit context on restart, independently opens two creator-enrolled
project Helpers and a fresh AI-free project, then performs direct
Save and approved actual Build/Run. It uses only synthetic owned
data and the deterministic native provider. Native Windows and real
external provider operation are not established by this test.

#### Browser-owned Confectory.Save draft recovery

The integrated browser now consumes the actual embedded
`Confectory.Save::Location/Write/WriteChecked/Read/Restore/Acknowledge`
native declarations: the server parses and verifies their signatures
before advertising the browser adapter. This is **not** execution of
the old source-file/EditWorkspace implementation against a host
project. That ABI owns local file paths and old source-CAS units;
the new client adapter maps the same identity, changed-unit,
original-basis, checked-write, restore and matching-acknowledgment
semantics onto the existing typed semantic targets. Confirmed
project Save remains the existing shared revision journal.

While editing an admitted integrated project, the browser saves
only current net dirty fields locally (including a typed candidate
when representable, raw input, original confirmed value/version,
contract descriptor and dependent target versions). Reverting to the
original or current confirmed value removes the unit; confirmed
receipt removes only that acknowledged unit. Ordinary typing,
checkpoint writes, panel open/close and restore do not upload the
draft. No Agent or Helper configuration is required. The confirmed
Save still sends only target metadata before peer consent and the
actual changed value after the existing authorization, without
self-review.

The key is the existing opaque managed-store workspace identity
plus authenticated participant ID and an independent random
checkpoint ID, scoped to the browser origin/profile. A synchronous
browser-local storage write and same-origin Web Locks cooperating
writer lease protect each checkpoint. A checked write compares the
exact previously observed local record; conflicts/quota/unsupported
browser storage retain input and indicate failure. Different tabs
can have separate records; an active tab's record is not cloned or
overwritten, and multiple inactive records require an explicit
choice, not automatic merging. This is ordinary browser-profile
private storage, **not encryption**, a backup against browser
profile removal, power-loss guarantees or protection against an
arbitrary program/script controlling the same profile/account.
The record limit is 256 changed units / 1 Mi UTF-16 code units;
the browser's own quota may be lower.

**개인 Save · 브라우저 전용** shows the current checkpoint status
and local recovery choices. Browser full closure/reopen on the
same origin/profile and authorized participant finds an unambiguous
inactive record and restores eligible fields before proposal polling.
Only the selected recorded documents are read. If several records
exist, use **이 보관 복원**. Already matching confirmed values are
acknowledged without submitting. A changed base retains the original
value and version, blocks Save, and requires **기준 갱신** before
explicit Save or discard. Restored dirty closed windows participate
in existing local conflict detection. Other-project/participant
records aren't selected, and current authorization is required;
unavailable data stays parked locally without rendering hidden
values. An incompatible contract, unresolved dynamic creation form
or prior Worker-reviewed draft is preserved as a parked raw input
for explicit/manual recovery, not turned into a new ordinary
human Save or silently recreated. Unclaimed ambiguous records are
not active collaboration drafts until selected.

Use **초안 보관 후 닫기** in Home (or **초안 보관 후 종료**
in the editor) when all current private changes are checkpointed
and no outstanding proposal/other action is in flight. This never
confirms a project value. The ordinary close action retains its
previous refusal for dirty work. Browser close warnings remain
when local persistence is uncertain or a submission is in flight.
The existing layout is separate tab-local metadata; full browser
closure need not restore every panel position. Recovered closed
drafts have their own entry. Legacy source-file draft migration,
encryption/OS account identity, general dynamic creation-form
automatic restoration and cross-origin/device draft export remain
separate work.

Focused native acceptance (actual Chromium persistent profile fully
closed/restarted, plus real Home AI-free new-project close/reopen):

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --section=private-draft-recovery
```

The consolidated native command includes this section. Windows native
runtime must be checked separately from cross-build.

### Compact local Helper and participant workspace

Choose a project Helper in the participant list to open its conversation. Hover a profile to view its role and Worker statuses; select a
Helper to read the bounded local project conversation and compose a
message. Enter sends; Shift+Enter inserts a newline. Only an exact
successful response clears the submitted input, and a response to a
hidden conversation is indicated on its tile and project tab. The
**작업 및 프로젝트 기억** disclosure groups assignment and memory
operations. Open review from the relevant Worker task. A human
Save does not require Worker review. Assigned Helper badges
reflect actual current typed Worker targets in that project's owner
workspace; the existing confirmed provenance remains distinct.
**참여자** shows connected/revoked status from the authorized member
list. The project chat dock is separate from the semantic panel layout
and retains its draft/open state across project navigation and Logs.
Unread indicators are local to the open workspace and do not extend
guest history or enable an external provider. In the global Helper
composer Enter prepares the authorization preview only; its explicit
approval is unchanged.

Focused local native acceptance:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers -- --section=helper-workspace
```

The existing consolidated native command includes this browser
scenario. Local fixture provider only; no live AI, public networking,
v821 pixel comparison, or native Windows execution is implied.

### Creator-only participant controls and local character display

The owner can select a durable member in the Home **참여자** panel,
preview the new role, then explicitly confirm against the current
member revision. Existing full members may be changed between editor
and viewer; a scoped viewer may only be revoked. The same durable
ledger and existing session/vote fencing remain authoritative.
Reconnection shows the participant's own confirmed role; the
owner-only audit is not distributed to guests. Invitations and
creator enrollment remain the existing host console operations.
No public listener, ownership transfer, or external service is added.

**도우미 캐릭터 표현 표시** is a browser-local Helper presentation
preference. It does not exclude the actual recruitment personality
from native request context, change scoped memory or grant authority.
The known team/controller relationship is displayed as native work
authority, not as a simulated interpersonal relationship.

### Managed project resource browser and example

The **자료** Home panel opens the local owner's managed copy list.
Choose one file or drop one file on the marked area, then explicitly
click **사본 보관**. The list exposes names, sizes and MIME metadata,
not bytes or paths. Selecting a row validates exact copy bytes and
shows literal UTF-8 text when supported; the download control
obtains and verifies the original bytes separately. One file per
transaction (512 KiB), 4 MiB total, up to 64 identities. Failed
requests retain the selected file and exact command; select again
only after cancelling a stale draft. This data is in the separate
managed `resources.journal`, never the admitted source or execution
artifact. The owner can create logical folders, select the destination
of a new copy, rename/move by stable ID and explicitly remove a whole
folder subtree. One Undo restores the group if no later affected
mutation invalidates its authority; even moving away and back counts
as a later mutation. Removal does not physically erase bytes. All
tombstones count toward the original copy budget; folder limit 64,
layout history 256, physical journal limit 16 MiB. No automatic
overwrites, garbage collection, legacy resource migration, guest
access, rich previews or runtime asset consumption.

For a stopped, non-creator-enrolled managed project, the offline
operator can produce a **native source and active asset snapshot**:

```powershell
dotnet $probe --export-local-editor-package $store $revision $resourceRevision $approval $sourceApproval $newPackageDirectory
dotnet $probe --restore-local-editor-package $newPackageDirectory $receiptDigest $newRestoreDirectory
```

Use the exact current confirmed declaration revision, current resource
revision, input approval, and authored source approval (or literal
`-` when none is required). Both destinations must be new, disjoint
directories, explicitly selected away from any original project.
Export returns the exact digest of `package.json`; retain this
separately. Restore checks that digest and each listed file, then emits
a new native project, managed store and local Home catalog. Use that
catalog with the existing Home launch command; the restored project
starts a **new** revision history. Asset IDs, active folder hierarchy
and bytes are preserved. There is no compilation or execution in
either action. Run is still separately host-approved. No draft,
historical journal, deleted asset, user/participant record, credential,
or global Helper state is exported. A failed restore can leave an
incomplete private destination with no published catalog; inspect it
rather than automatically replacing it. This is a bounded source
snapshot, not a runtime distribution package or general backup,
migration or power-loss recovery feature.

The small [Counter Studio example](../examples/CounterStudio/README.md)
requires no AI and generates a real native project and local Home
catalog in a new disposable directory. It is independently validated
through `--section=editor-example`.

### Selected legacy resource migration and runtime package

The original `Confectory.ProjectResources::Request` is an editor copy
provider bound to an exact source manifest and durable identity, not a
portable runtime asset lookup. A stopped locally owned v1 source may
be imported **read-only into a new native source package**, when its
manifest bytes match the admitted project and the operator explicitly
pins the resource catalog digest:

```powershell
$legacyDigest = (Get-FileHash -Algorithm SHA256 -LiteralPath $legacyResourceCatalog).Hash.ToLowerInvariant()
dotnet $probe --export-local-editor-package-legacy-resources $store $revision $approval $sourceApproval $legacyManifest $legacyDigest $newPackageDirectory
```

Use the existing restore command with the new receipt digest. This
does not alter the original project, resource catalog or existing
managed journal. Only v1, original immutable files (512 KiB each,
4 MiB total, 64 IDs), exact item and import receipts, no resource
layout/name/content/deletion/description sidecars, and an unused
managed resource ledger are admitted. A sidecar or v2/oversized catalog
is refused rather than silently flattened. The original durable
identity is validated but not migrated. The package receipt records
the exact legacy catalog digest. This is a new active-copy history,
not a migration of the legacy receipt history or project identity.

An operator can explicitly **build and export** a relocatable
framework-dependent native runtime package, with both exact confirmed
revisions:

```powershell
dotnet $probe --export-local-runtime $store $revision $resourceRevision $approval portable $sourceApproval $newRuntimeDirectory
```

For a **fixed** desktop package choose **배포 → 고정형 · 통합 DLL**
before **Export**, or use a different fresh folder with the same arguments.

```powershell
dotnet $probe --export-local-runtime-fixed $store $revision $resourceRevision $approval portable $sourceApproval $newFixedDirectory
```

Home records `fixedApplication` in the host approval. Both exports use
the same confirmed snapshots and do not run the product. The fixed
layout compiles the selected packs into `Confectory.App.dll` and embeds
the confirmed public catalog. The JSON sidecar, runtime configuration
and approved assets still ship. A compiler pinned before the fixed-link
capability cannot issue this output. See the [deployment contract](../../docs/MOD_EXTENSION_BOUNDARY.md#desktop-deployment-layouts).

The default modular output contains the app DLL,
executable linked pack/contract DLLs, .NET 10 runtime configuration,
unchanged native public linkage, and a SHA-256 file receipt
(`runtime-package.json`). It is independent of the original source and
managed store. Use `dotnet <newRuntimeDirectory>/Confectory.App.dll`
only after explicitly authorizing the packaged code. The existing
`windows` target maps to the portable CLR package, and on a Linux host
`linux` includes the native executable `run` launcher. There is no
self-contained .exe, installer, signing, distribution or sandbox claim.
The receipt is an exact file inventory, not a runtime signature.

Active copied bytes are packaged at `assets/<stable-resource-id>`,
not user-controlled display names. `web-resources.json` contains
the existing `Confectory.WebUI::Open` file-backed resource rows
(`file`, `mime`, `size`, `sha256`), which an authored native consumer
can explicitly select into its own descriptor with
`resourceDirectory=AppContext.BaseDirectory`. The copied MIME is
`application/octet-stream` deliberately; an import does not grant
HTML/script/renderer execution. The native `Resource(owner,id)`
lookup returns the actual SHA-verified bytes only for a declared ID.
No automatic typed asset field, global resource lookup, implicit
browser publication, or automatic execution of an imported resource
is introduced. Ordinary Save is unchanged.

Mod discovery/activation, mod-enabled/disabled enforcement, external
inheritance enforcement and authoring SDK are still separate settled
requirements in `docs/MOD_EXTENSION_BOUNDARY.md`; this uses only
the existing target and native linkage catalog, whose core runtime
loader flag remains false. It does not implement or infer a mod policy.

### Direct local editor launch preparation and browser Export

Host-only onboarding no longer requires hand-writing a catalog JSON.
For a new workspace (PowerShell, from repository root):

```powershell
dotnet build headless-core/LocalWebProbe -c Release
$probe = "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
$workspace = Join-Path $env:TEMP ("confectory-local-" + [guid]::NewGuid().ToString("N"))
$prepared = dotnet $probe --prepare-local-editor-new $workspace "MyProject" | ConvertFrom-Json
dotnet $probe --local-project-home $prepared.catalog 8765
```

For a host-selected existing **copied** native project:

```powershell
dotnet $probe --inspect-overlay-reconstruction $sourceRoot $manifest $newWorkspace --integrated
# Inspect the returned approval; explicitly use its exact digest.
$prepared = dotnet $probe --prepare-local-editor-project $sourceRoot $manifest $newWorkspace $approval | ConvertFrom-Json
dotnet $probe --local-project-home $prepared.catalog 8765
```

The destination is a fresh disjoint workspace, not the managed child
directory (its parent does not exist during inspection). Preparation
checks exact approved input bytes and creates the host-only catalog
and an independent exports directory. Home repeats admission before
first opening. The source remains read-only; no source overwrite,
implicit run or browser filesystem path authority is added. Open
`http://127.0.0.1:8765/` using the console's private Home token.

These prepared catalogs enable **Export** next to Build and Run. The
browser sends only selected project ID, confirmed declaration/resource
revisions and registered target, with no asset bytes or output path.
The Home owner captures both exact revisions under the current
project gate, then the existing detached Build snapshot and the
resource-copy digest are bound to the host review. The host console
shows the exact generated output path under its configured
`runtimeExportRoot`; use only the printed exact approval command.
Later confirmed asset edits and local unsaved drafts do not alter
this previously captured job. The existing explicit Build and final
native target produce the package, never Run. The completed job
shows a concise Logs receipt; exact artifact path and digest remain
host-console-only. No existing package is overwritten. An explicitly
configured non-enrolled local owner slot is required; creator-enrolled
collaboration exports remain a separate policy gate.

The operating-system browser launch/dialog, desktop file association,
legacy GUI wiring and native Windows visual comparison against v821
are still separate tasks. This prepares and launches the reconstructed
local browser editor, not the old Confectory desktop application.

### Windows PowerShell local launcher

Use the checked-in launcher from the repository root (no repository
update or WSL step):

```powershell
.\headless-core\Start-LocalEditor.ps1 -NewWorkspace "C:\Work\MyWorkspace" -Name "MyProject"
```

Resume an already prepared workspace:

```powershell
.\headless-core\Start-LocalEditor.ps1 -Catalog "C:\Work\MyWorkspace\catalog.json" -NoBuild
```

For an existing host-selected copied project, use
`-SourceRoot <absolute source root> -Manifest <selected .cproj> -Workspace <new disjoint directory>`.
The launcher inspects exact native admission, displays the digest, and
requires the exact approval (or supplied `-Approval`). It does not
implicitly approve, overwrite, migrate or run that project. For a
catalog whose slot ID differs from `project`, specify `-ProjectId`.
The default port is 8765; use the same origin on subsequent openings
for browser-local checkpoints. `-NoBrowser` is an explicit diagnostic
option if the OS default browser is unavailable.

The equivalent .NET-only entry is
`dotnet $probe --launch-local-editor $catalog 8765 project`.
After binding loopback successfully, it invokes the OS default browser
with a random, single-use two-minute launch fragment. The page removes
the fragment before redemption; no bearer is put in the URL. A replay
or expired link does not reconnect. The approved selected project opens
directly, and its ordinary local draft persistence remains unchanged.
On shell browser-launch failure, use the host's local URL or manual
Home token. No LAN listener is allowed in the launch entry.

Checkpoint/close local drafts before stopping the process. Type
`quit` in the same host console to stop gracefully, cancel outstanding
owned jobs and release stores; closing launcher stdin also requests
shutdown. Neither action submits an unsaved edit or approves a pending
Build/Run/Export. A hard process kill, browser platform policy, and OS
default browser association remain separate from this graceful path.

### Unified local function document and native pin controls

The function contract document opens the actual already-admitted
implementation document at the selected target. If that implementation
is already open (or its draft is parked), it focuses the same cached
document, not another graph/source draft. The vertical-cell and
existing native field views move the same input controls. The
generated C# preview is read-only, contains confirmed source only,
and clears/marks the result when its confirmed field basis changes;
explicit reopen requests a new preview. It does not compile or save.

Cell selection, nested compound collapse and condition-tab selection are
browser-local presentation attached to the existing per-project/role
window layout. Collapsing or switching tabs does not remove a child
draft; hidden dirty arms show a local marker. Native bool and explicitly
disjoint execution-enum switch branches get stable condition tabs,
keyboard Left/Right/Home/End navigation, and the proven switch
continuation stays outside the tabs. Shared, ambiguous or incomplete
routes retain their complete existing native field/edge view.

Typed input pins focus the existing binding control. A return or named
out pin uses only the authoritative existing compatible binding options,
now annotated with fully qualified source cell and exact output port.
Its topmost local menu selects a compatible destination into the same
existing unsaved binding field; Save and conflict handling remain
explicit. Current locks are shown as disabled and refreshed; actions
recheck current exact options. It does not infer a cross-scope wire,
auto-confirm, invent a value type, or drop a retained input.


### Instant data table

Select only desired objects in Finder and click **선택 객체 표**. The
existing Finder limit is 32 selected objects; the borrowed table has a
64-row internal bound and at most 16 explicit columns. Add columns
from the selected objects' actual scalar/nominal field definitions and native compound/array roots and stable named member targets.
Order/width, confirmed-value sorting, query, and the separate fill
checkbox selection are local presentation. Missing or unavailable
fields show no value. Wide integers remain exact text and sort with
BigInt, never a rounded JavaScript number.

Editing a table cell updates the same local canonical field draft as
its object window. Cell Save, Cancel, rebase and peer approval/rebuttal
are the existing controls; opening or closing the table does not
create a server-side window or table model. The independent table can
be reopened and its definition restored in the same browser tab.
Structured cells reuse Universal's native typed JSON and visual controls; named member targets retain their independent identities. Array positions are not independent targets. No arbitrary computed columns are introduced.

For multi-row fill, explicitly check the rows, select a column,
click **채우기 준비**, enter the exact value, then **초안에 함께 적용**.
The original displayed target/dependency versions and selection are
retained, including hidden selections. All chosen fields must be clean,
writable and valid at application time. One stale or invalid candidate
refuses the entire local draft operation. No Save is performed by
Fill: each staged field still needs explicit ordinary Save. For an
integrated project, select the changed rows and the column and click
**선택 행 · 선택 열 초안 함께 저장**. All selected rows must have an
independent, existing, directly writable scalar/nominal field draft
at its current version, or all rows must be existing native compound
roots with independent complete root/member plans on different objects.
The total target/dependency bound is 64. The server receives only
IDs/field IDs/base versions before approval, reserves all affected
targets, and requires consent or automatic pass by each eligible
editor; any rebuttal, unavailable or invalid target cancels the whole
group. Values are submitted only on a grant. One durable journal
frame contains every accepted change, then ordinary confirmed events
are published. There is no self-review for the human author and no
automatic per-cell fallback. Other independent edits can proceed.
For compound roots, the client announces every exact member basis
before consent and locks the root plus member controls locally.
The server concatenates complete existing native root plans on the
same pre-state; replay independently verifies each plan and rejects
mixed unrelated mutations or overlapping object roots. The confirmed
projection includes root and affected member state, and dependent
controls wait for the exact projection cursor. A dirty local member,
stale basis or rejected member refuses the entire group; independent
member saves retain their ordinary path. This does not provide an
arbitrary structural transaction or global Undo. Unverified/dynamic
targets, mixed scalar/structural groups, independent leaf groups,
and compound/array fill validation across rows remain unsupported. An unresolved fill must
be applied or cancelled before the normal close flow; it is not a
server draft or new durable project data. This borrows existing data
and is not an arbitrary transaction API.

### Concept map

**개념 맵** is a confirmed, read-only projection of the admitted native
semantic catalog and known reference-valued fields, including native
compound reference members; it uses no filesystem scan or code execution.
Classification (dashed line) is separate from inheritance, containment,
uses, module/include and implementation relations. Current known
reference values have separate directional edges. Select a node to
browse incoming/outgoing connections and open the authorized native
declaration. The selected node also lists direct classification
members, direct Variations (inheritance children), and actual directly
related objects separately; none are inferred from a name or folder.
Drag empty space to pan, use the wheel or zoom slider, Fit visible
nodes, and drag a node to move it and its visible edges. Hover shows
outgoing known value references; hold Shift to reverse the reference
highlight/list. Hover is dismissed on leave, movement, loss of focus,
or close. Search, focus, filters, camera and node placements are
browser-local presentation, restored from the same tab/project/role
only after current authorized metadata is loaded. They do not post
changes or panel state. After a confirmed change, the snapshot is explicitly
labelled stale until **확정 관계 다시 읽기**. Local drafts and opaque
authored-code dependencies are excluded. The bounded explicit projection
(1500 nodes / 12000 edges) is offered to full-view readers and editors;
scoped readers cannot request it. No claim of live graph authoring,
arbitrary code-dependency discovery or pixel-level v821 parity.

### Optional native Workspace3D and confirmed table-group inverse

The local launcher accepts an explicit `-Workspace3D` option, for example:

```powershell
.\headless-core\Start-LocalEditor.ps1 -NewWorkspace "C:\Work\MyWorkspace" -Name "MyProject" -Workspace3D
```

On an existing catalog it can also accompany `-Catalog` and `-NoBuild`.
The equivalent host preparation command is
`dotnet $probe --prepare-workspace3d`. This is an explicit **native
Builder** preparation of the trusted existing
`Confectory.Workspace3D::Bundle` pack function, not a compile on
opening a workspace or on Save. The pack's own manifest verifies and
returns the original 11 renderer resources; the host independently
validates exact embedded manifest bytes and MIME types before serving
only the fixed loopback bundle. A verified content-addressed bundle
is reused; a damaged or ambiguous bundle is refused, never overwritten.
`--verify-workspace3d-bundle` verifies a selected bundle without
compiling. Use a fresh built output for recovering damaged preparation.
No arbitrary project code, path, external fetch, or new renderer ABI.

The optional 3D Workspace view uses the pack's actual WebGL room/actor
renderer rather than a core 3D implementation. It projects authorized
locally owned declaration IDs, category folders, actual Helper
membership, and actual Worker task IDs/status/targets from the enrolled
local owner session. The bridge has no write or arrangement authority.
Camera and view selection are private browser presentation; returning
to panels preserves shared local drafts. Failed preparation, missing
bundle or unavailable WebGL leaves ordinary panels usable. No simulated
worker activity, private Helper memory, guest hidden data, or server
panel open/close state. This is a **local read-only renderer slice**:
private furniture/room/subworkspace authoring, general pack renderer
hosting, runtime/device execution, and native Windows visual evidence
remain separate and unverified.

InstantTable's **last confirmed group Undo** is an explicit new
confirmed Save. It supports the existing bounded independent scalar /
reference group and complete native compound-root groups, not arbitrary
mixed structural changes. The browser retains only its most recent
acknowledged group revision in scoped session layout. The server
derives the exact inverse from retained confirmed history (up to 256
records), current target and member versions and original effective
native compound values; it requires the same authorized author and
all affected targets still unchanged. Disjoint later edits survive.
Evicted history, missing targets, stale or overlapping revisions and
unavailable permissions refuse the operation. Plans read only
authorized already-confirmed values; preflight still sends only target
IDs, versions and the original confirmed revision, and values are
submitted only after normal collaborative approval. The same durable
journal appends one atomic inverse frame; its inverse is an explicit
redo. Existing local drafts must be clean for these targets before
staging; rejection preserves inputs, never rewrites old history. This
does not supply a global structural Undo stack, history compaction, or
general mixed-transaction inverse.

#### Private Workspace3D arrangement and mixed native data plans

With the same optional native display bundle enabled, the original
renderer arrangement button, furniture catalog, placement/collision
checks, local 30-entry Undo/Redo, cancel and confirm are now connected.
The private host uses the original `checkpointLayout()` contract
(`arrangeSnapshot` / action-handle before state); only committed
geometry reaches the private checkpoint. The same-workspace panel
switch pauses the renderer and retains its pending arrangement in
memory; its checkpoint excludes provisional geometry. Retired or
hidden callbacks cannot confirm it. Scope exit disposes the renderer
and rolls back provisional geometry. Confirmed geometry is restored
from scoped browser localStorage after cold browser and server
restart; view choice/current camera are tab-local session metadata.
A cooperating Web Locks lease per exact origin/project/participant
allows one arrangement writer, while a second tab with the same
scope can display the committed layout without acquiring write
authority. Exact stored value comparison refuses uncertain writes;
a failed checkpoint preserves prior data and keeps the confirmed
geometry in memory for explicit retry. Invalid bounded records are
not automatically replaced. Browser profile deletion, non-cooperating
same-origin script mutation, or forced scope loss with an unsaved
checkpoint are not recovery guarantees. Nothing is stored on the
project server; no tasks, declarations or source permissions change.

The view's work target selector uses actual authorized native
WorkerTask IDs and semantic targets. A selected element lists only
its currently observed active workers; selecting a worker navigates
to the actual actor via the original pack Finder, and opening an
element uses the ordinary semantic editor. No task is inferred from
opening a panel, and no human work state is fabricated. A genuine
multi-target task may appear for multiple elements without selecting
a fictitious single physical target. Private furniture is not a
Category/Concept or registered element.

InstantTable now offers **selected rows / changed columns together**:
one eligible net changed field per selected owner, across different
columns, in one confirmed journal frame. Alongside homogeneous
groups, mixed groups may include fixed admitted local direct scalar/
reference fields and complete native compound-root plans on distinct
owners. Each root and all its named members have the original exact
native validation/affected version basis, and the fixed scalar proof
is captured from the same baseline on both server and Build replay.
An invalid root, stale basis, permission or peer rebuttal rejects
the entire group. The bounded history-derived inverse supports this
same mixed shape. No full source scan, compiler or DLL load on
ordinary Save. Independent current values not in scope are retained.
Arbitrary schema/graph/object lifecycle combinations, same-owner
overlapping roots, independently grouped leaf paths and positional
array identities remain unsupported; the separate native operations
retain their existing guards.

### Finder density and local EY/LaY YogiBox

The same category Finder now has a compact icon/name list, enlarged
semantic icon preview grid and actual Data table for the current
authorized page. Category folders and separate Variation arrows are
different navigation actions. Density changes retain the category,
page, selection, private mode scroll and canonical local drafts.
Only missing current page objects are requested (48 rows); Data uses
the existing direct fields and typed controls, including conflict
approval/rebuttal and ordinary Save, without opening editor windows.
The table shows up to 32 distinct typed columns and explicitly
indicates additional columns available in ordinary object editors.
No fabricated asset thumbnails or automatic arbitrary renderer calls.
InstantTable remains a separate explicit table/selection tool.

On an enrolled integrated local project, use the lower-left private
Yogi collection tray. Select local semantic elements in Finder (or the
current active panel) and add EY. Optionally select a visible clean
primary object editor already in the box and use LaY capture. The
actual existing DOM rasterization library captures the bounded
upper-left region (at most 256×256 RGB24, one image in this adapter).
View the private preview; enter optional text and seal to collapse
to a draggable chip. Drag to a named authorized recipient in the
project chat, or use the explicit select/send controls after opening
the tray. Double-click the chip to unfold/unseal; new collection
unseals a not-yet-submitted box. Item X and overall X remove private
content explicitly.
Sealing and capture only read target IDs/confirmed revision;
proposed text or image bytes are not sent before explicit handoff.
A changed revision or transient edit during capture refuses the
image; failed delivery retains the local box. An exact same-session
lost-ack retry does not append another delivery. No automatic
resend or hidden recipient selection. The receiver gets receipt
metadata only until choosing YogiBox open, then the exact historical
LaY pixels with current permission checks and EY buttons opening
the exact currently authorized declaration. Another participant
cannot read a Yogi addressed to someone else. Delivered receipts live only in chat history. The owner can reload
their own sent/received chat records after restart, with no separate
YogiBox library or history menu; guests have no prior archive on
reconnect. This uses the separate native collaboration
journal, not ordinary project Save, Build or Run.

The original pure `packs/yogi-box/ValidatePackage.csbody` is
compiled verbatim as part of host build, not during handoff.
The adapter validates native package semantics, exact selected
confirmed semantic identity and revision (semantic-state digest,
not legacy file hash), sealed bounds and exact RGB bytes/hash.
No external transport, arbitrary desktop/window/file capture,
text-only/2-image original capacity, native uncertain-recipient
delivery is claimed. Cold private package checkpoint support is
described in the following subsection. The trusted local browser can capture its displayed
panel; the server validates shape and authorization, not physical
proof of client pixels. The original grievance inbox/urgency
policy and live native Window capture remain separate.

#### Local issue inbox, private unsent boxes and managed PNG preview

The issue inbox (신문고) is separate from Save and from project chat.
It presents actual outstanding local overlap decisions and the current
owner's native Worker tasks awaiting verification. The collision
buttons use the existing Vote operation; opening Worker review
uses the existing read-only review before any approval. No conflict
winner, promotion, battle, task creation, forced review or new
authority is introduced. An authorized current session can query
/api/issues: its outstanding voting notices with target identity,
base version, author and remaining existing response deadline, and
the last 64 accepted negative-vote receipts involving that session as
author or responder. A negative vote is an observed event, not
necessarily a human reason or a new unresolved problem. No draft
values, dirty lists, proposed content or other participant's private
vote receipts. Rebuttal receipts are session-local, not durable
project history; the current client alone determines actual overlap.
The urgency label uses the extant deadline (remaining seconds at
query) or “unknown” for Worker verification; generalized urgency
ordering, escalation and a durable multi-recipient grievance system
are not defined by the historical native contract and are not claimed.

Unsent YogiBox records are browser-local, per origin, workspace
identity and participant. Cooperative Web Locks and exact local
record CAS prevent a second same-profile tab from silently
overwriting the first. Text, EY IDs, bounded captured image and its
hash, previous seal and optional exact uncertain request identity
are checkpointed before explicit send; no credentials, session token
or server draft state. A cold reopen validates current authorized
target identities and exact image bytes, restores private content
only, and requires explicit seal revalidation before a possible
delivery. An old seal is never silently rebased, and no request
auto-replays. A same-session lost acknowledgment can still be
retried exactly. An interrupted capture has no replayed ticket; the previous
completed capture is retained. A new session may refuse an uncertain prior
delivery; the owner may consult their existing archive. Explicit
unseal/discard is a new user decision, not an automatic retry. The
summary chip is draggable only after a current seal; the pointer
gesture is local geometry, never an OS drag payload or captured
bytes, text or semantic IDs.
The explicit drop target chooses one currently offered recipient;
the existing server handoff revalidates actual authorization and
revision. New collection does not silently replace an uncertain
prior transmission. The same chat row opens the immutable delivered
package; later private collections do not modify it.
Corrupt, unavailable, competing or externally modified local records
are preserved rather than overwritten. The local profile is not a
secret vault or a guarantee against same-account hostile code,
profile deletion, storage eviction, power loss or another device.

The Home resource inspector now decodes a bounded PNG preview only
from the existing owner-authorized, hash-verified immutable managed
copy. It checks signature, dimensions (maximum 2048 per axis and
1,048,576 pixels), bounded complete chunk envelope and a successful
browser decode at those dimensions. A local Blob URL is disposed
on new selection, panel/project exit or failed decode; no arbitrary
remote URL or active SVG/HTML document is opened. Other formats
retain text/metadata/download behavior. Guest and uncatalogued
resource access remains denied. Semantic Finder assets are not
inferred from filenames, and no unsupported object-to-preview
mapping or broader guest asset permission is introduced.

#### Actual collaborative conflict cases and explicit human handoff

An authorized writer's existing negative vote on an independent
existing primitive scalar cancels that original proposal and
opens a bounded current-session case in the battle/negotiation
log. The original author/rebutter are participants; an outstanding
original voter with a local overlap may join or explicitly pass.
A late ordinary pass/negative vote only completes the invitation;
two distinct participants are conflict, three or more clash.
Parties can select the same next author including that person's
explicit acceptance. This is no lock, no write privilege elevation
and no automatic commit. The selected actor may choose the case's
explicit fresh-proposal action; existing normal permission, exact
base, dependency and current peer vote checks stay in force.
A previously yielding client auto-passes only its unchanged local
net-draft signature for that one exact selected handoff; later
input changes present a normal fresh overlap decision. The local
signature is never transmitted or saved on the host. Original and
unrelated drafts are not discarded. A case is not the source of
the confirmed value: the ordinary journal result supplies it.

The initial scalar-only scope excluded structural/group/Worker review
handoff and durable case restoration. The exact group and passive history
extension below supersedes the group/history limits; live voting grants
are still not restored, nor is arbitration policy inferred. Revoked/
disconnected participants and changed bases make the agreement
unusable; the case view cannot grant power across sessions.
Worker-only 10-turn/HP result rules are separately pure verified
input logic, not connected to a live Worker scoring source.
No health is generated for a human or a demonstration provider.

The issue inbox additionally lists actual owner failed Build/Run
jobs from Home. Its critical/high/normal/low filters and explicit
acknowledge/ignore/reopen act on observed issue presentation; a
disposition on a historical failed job is not source repair or
a job retry. Existing Worker approval and overlap choices remain
actual operations that cannot be dismissed by changing a filter.
The failure's Logs action opens the existing exact host job record.

The circular Newspaper button shares the project action geometry
with Battle Log and Confirmed History. It changes from the empty
mailbox to a full mailbox on any current unresolved incident.
The badge count and its highest-severity color are independent of
the list filter; acknowledged/ignored failures and completed
negative-vote receipts do not contribute. The colors are the
archived v666 severity palette, not an independently chosen
priority policy.

#### Atomic multi-target human handoff and durable owner incident history

The preceding single-scalar handoff also accepts the native independent
InstantTable group plan, including typed values and their exact dependency
basis. It is a handoff of the entire ordered target/version set, never
a partial selection of another writer's group. Every selected writer
must have the corresponding current local drafts; otherwise fresh
submission is refused without changing the original drafts. All
participants must agree upon the next author, and all presently
eligible peers still vote through the ordinary Save protocol. The
same local-only net-draft signature covers all overlapping paths and
basis revisions before an unchanged yielding peer may auto-pass.
A changed draft requires a new decision. Approval carries no values:
only the final ordinary group submission can commit one atomic
revision. Group Undo, arbitrary structural and Worker handoff remain
outside this negotiated continuation.

For an admitted Home project, an actual owner-involved rebuttal and
actual terminal failed Build/Run (or other existing explicit Home job
failure) are recorded in a separate owner-private `incidents.journal`.
The existing native journal framing, single writer and exact observed
file safeguards apply. Bounded at 256 incidents, 1024 frames and 8 MiB;
no implicit truncation, cleanup, repair or export. The archive stores
identities, target/version metadata, timestamps, and bounded compiler
diagnostic codes, not drafts, values, paths, credentials or raw logs.
Owner failure acknowledge/ignore/reopen is an exact current version
disposition transaction separate from project history. Other owner
tabs observe an epoch notification through the existing events poll;
guests cannot receive the archive. The owner can reopen previous
incidents after process restart without restoring any old vote or
grant. A negotiated result appears confirmed only if its exact
continuation receipt in the project journal proves author, target
versions and allowed scope. Otherwise it remains a passive archived
case. Old full execution logs are not synthesized.

Corrupt, missing/uncertain or over-capacity archive evidence is not
rewritten; the inbox indicates unavailable/incomplete observations.
Ordinary project Save retains the existing validated commit path and
does not read or write the archive. The archive and confirmed project
journal are deliberately independent; loss of an incident observation
does not undo an actual veto or manufacture a saved project value.
There is no cross-file atomicity, Windows power-loss guarantee,
general receipt replay or broader guest-shared grievance archive.

#### Native runtime Blueprint property cells

Integrated admission now accepts locally owned direct common native
`sync-acyclic-property-v1`, `sync-acyclic-property-set-v1` and
`sync-acyclic-property-ref-v1` graphs using the existing Core
`RuntimeObjectContracts.ForGraph` and native Blueprint lowering.
No new graph grammar, host reflection, or runtime interpreter is used.
The importer derives the exact property owner, schema/lineage
dependencies and field origin/hash from the already approved
captured declaration bytes, and verifies declared canonical function
imports. The property type descriptor is **not an instance**. The
actual object receiver is an explicit typed input or other existing
native graph binding, obtained only when the execution node runs.
The existing ObjectModel pack performs the actual owner/field/hash
checks and Read, Set and stable typed RefCell storage operations.

The supported editable field slice is general single int/long/bool/
string for Read/Set and the original bool/int/long restriction for
mutable RefCell. Existing property graphs are displayed with semantic
read/write/ref labels, receiver binding and an explicit ref output.
For the bounded root editor (at most 16 root nodes and 32 root
edges), property argument binding targets are native stable cell ID +
argument identities; where an exact compatible function input exists,
the current binding can be switched to that input or back to the
original binding. No declaration ID is offered as an object handle.
The existing confirmed graph transaction and pure native lowering
validate candidate changes; ordinary Save does not read original
files, invoke a compiler, or open a project DLL. Each compatible
argument edit is a distinct target. Separate confirmed bindings and
authored code edits retain normal local draft/conflict behavior.
The current dependency guard conservatively refuses structural
changes to the admitted descriptor dependencies and pack
configuration; exact descriptor equality is also checked against
the independently reconstructed project before explicit Build.
Ordinary declaration values may be edited without changing a live
runtime instance. The original source stays read-only; confirmed
property input and body edits are reconstructed only on explicit
Build.

This slice does not yet insert/delete arbitrary property cells,
rebind owner/field contracts, provide free-form literal authoring,
edit nested argument bindings, or migrate dependent schemas and
objects. Existing nested property topology can be imported/lowered
but is not structural-editable. No generic live handle exposure,
instance persistence, automatic execution or new runtime ABI.

#### Native property cell lifecycle and compound/array values

The subsequent bounded property editor extends the above root scope
without changing graph grammar or the ObjectModel ABI. An original
eligible `next` edge has one stable generated property cell identity.
An explicit selection uses an already admitted owner/field/hash,
an already declared canonical accessor, and existing compatible
feature inputs for the receiver and (for Set) value. It inserts the
actual native cell and splits the original execution connection.
No new implicit import, unknown owner, declaration-to-instance
conversion or authored source file is introduced. Existing property
cells can be removed when a single exact next-in/next-out pair
can be bridged and no graph binding, local, exit or nested consumer
still refers to that cell. Inserted cells use the same exact deletion
proof. A removal retains the latest confirmed native node and
execution edges; Undo restores that exact identity, including a
subsequently edited receiver, if its bypass edge still exists.
An insertion slot cannot later reuse its stable ID for a different
contract. Repeated delete/Undo is allowed.

Each structural action is one confirmed journal operation. Its
conservative property-graph dependency basis is target-only in
preflight, including property input bindings. Client-local overlapping
drafts can rebut; an invalid or stale operation cannot partially
change the graph. Individual live property inputs still merge
independently where safe, with their own cell-lifecycle version as
applicable. Only after the durable receipt are the graph and active
binding descriptors projected. Pure native lowering validates the
candidate against captured declarations, without original access,
compilation or project DLL opens. No arbitrary branch/scope migration,
multiple insertion slots within a newly introduced edge, or new
read/ref consumer wiring is claimed; existing output consumers
are protected rather than silently disconnected.

The original ObjectModel live value contract now also admits
general int/long/bool/string arrays, supported native compound
Information structs and their arrays for property Read/Set.
Mutable RefCell retains the native single bool/int/long restriction.
The native Information CLR identity and shape are checked by the
existing ObjectModel pack; same-shaped distinct Information types or
wrong primitive array element types are not interchangeable.
Existing exact admitted declaration root/member data targets remain
editable; their stored values are not runtime instances. Contract
or topology changes that require schema/owner/pack migration are
diagnosed as `property_contract_migration_required`; no automatic
contract migration is inferred. Existing native final Build performs
independent descriptor validation on the reconstructed current graph.

#### Private property scopes, branching and native output connections

The subsequent property editor uses the existing BlueprintTree
qualified node scope, not bare local IDs or source/JSON positions.
An eligible original next/boolean branch/case/default edge reserves
one deterministic property cell identity in its owning scope.
The candidate retains the exact incoming execution port and native
branch ownership, and uses only that private graph's signature for
available input bindings. Removal and Undo restore that same scoped
node, branch port, ordered edges and latest confirmed bindings.
Pure native lowering of the affected graph still proves execution
order and types. Existing consumers block removal until explicitly
detached; no implicit rewiring or conversion. The focused runtime
fixture verifies a nested boolean branch, including the untaken
branch; native enum case/default candidates use the same validation
but do not constitute a separate new runtime test of every enum form.

New and existing native property outputs are selectable by exactly
typed property/consumer argument targets in the same graph scope.
The native lowerer verifies dominance and ref mode (a value snapshot
is not a live ref cell). The output pin menu displays only currently
admitted candidates; choosing one creates a local draft, never an
automatic Save. Scope-qualified binding and lifecycle dependencies
are target-only before negotiation. Explicit Save of a valid binding
reprojects the current graph and available controls. An incompatible
or consumed-cell removal reports a graph dependency error without
changing the confirmed graph. Bounded editor admission limits the
graph to 32 native nodes, 16 nodes/32 edges per authorable scope,
64 potential argument/lifecycle targets and a bounded candidate
verification budget. Larger/unsupported scopes retain the existing
read/source presentation without inferred editing.

Native single/multiple live reference fields are now also admitted
for Read/Set, using the original ObjectModel object-handle/array
contract (distinct from serialized declaration references and
generated Information value/reference types). A property output
with a known reference schema is not offered to a receiver that
cannot use that schema; for a reference-valued setter the known
source and destination schema and cardinality must match. Existing
imported native connections receive the same check. An explicit
generic object input still needs the original ObjectModel actual
instance/owner/field/schema check at execution; no compile-time
claim that all object handles denote a concrete owner. Actual
runtime identities and arrays are preserved, not copied/recreated
from declaration data. Mutable RefCell stays limited to the
native bool/int/long scalar storage contract.

Arbitrary cross-scope output transfer, moving/copying authored
cells between scopes, unrestricted branch topology, enum/function
live value fields, and automatic schema/owner/pack migration
remain outside this slice.

### Bounded native serial-cell relocation

For eligible authored serial graph scopes, the graph editor's **셀 이동 /
복사 / 그룹 Undo** selector creates a local structural draft. The explicit
Save submits a stable source key, exact destination `next` edge and relocation
version; preflight carries target identities/versions only. Moves retain
the original qualified node IDs and authored records. Copies of supported
code/serial compound cells allocate new stable qualified IDs and native
record paths, recompute native definition hashes, and remap internal node
bindings, entry, exits and execution edges. The original surrounding
bindings and consumers are not redirected to a clone. Copies use the
latest confirmed body, not original baseline text or another user's draft.
Unknown source metadata and non-empty helpers are refused for copying.

The server uses the admitted in-memory graph and original native lowering
to validate the exact candidate including ordering/dominance and types;
it never runs Roslyn or rewrites source on Save. A command and all copied
body fields are one confirmed journal receipt. A single Undo pops the
last structural operation, restoring the prior graph while retaining
source edits on the surviving IDs; copy records remain archived and
unwritable when no longer visible. Explicit Build reconstructs the
selected confirmed revision in its private directory. No original files
are modified.

This is deliberately limited to same-scope ordinary serial code/compound
movement, with one incoming and outgoing `next` edge for move and simple
serial private children for copy. No cross-scope/branch transfer,
drag-to-reorder, arbitrary selection, special-context/helper copying,
or automatic retargeting of dependent values is implemented. A
non-empty relocation stack temporarily freezes this graph's older
insertion/presence/binding/locals/contract-migration topology controls;
source edits and other graphs remain separate. Undo to the base unlocks
them. The selector has bounded graph/target/option/history budgets
(48 current/64 resulting graph nodes, 64 related targets, 256 options,
eight stacked operations). The exact native validation may reject a
listed structural candidate at Save. Proposal dependencies conservatively
cover the bounded graph; fine-grained disjoint relocation within one
graph, unrestricted mixed topology operations and a general graph
transaction/Undo stack are still outstanding.

### Native execution-scope transfer and local drag

The original `BlueprintCellRegion` scope-transfer and transfer planners
define the supported movement of an independent ordinary void action
between the root and either of two explicit case lanes, and between the
two case lanes of one native synchronous switch. The node ID, original
authored source target and source file identity are unchanged. Root/case
transfer changes native `branchOwner` and may change the native
definition hash. Only the exact original source record's hash may be
rebound; the original lowering validates the before/after graph and
the explicit Build uses the new hash in its private reconstruction.
The existing body remains independently editable, and Undo keeps the
latest confirmed body. Unknown extra source record metadata cannot be
silently reduced to an incompatible record.

The vertical graph exposes pointer move/copy handles on eligible cells.
Drop onto a matching native next/case edge (or an admitted root entry
gap) to select the same local command as the existing selector. The
gesture does not send a proposal/value or commit; explicit Save is still
required. An unrelated or incompatible drop makes no change. The server
validates that exact candidate at the pinned revision; graph-dependent
mixed operations are blocked while the bounded transfer stack is active,
with explicit grouped Undo returning to the original route state.

The serial relocation selector also supports cross-private-scope
**copy** of an independent void code cell or simple compound. The
source's qualified identity stays unchanged; the complete clone obtains
new local/qualified IDs, native record paths and hashes. Internal typed
bindings and child execution order still use the original graph grammar.
There is no guessed remap of a wrapper's actual inputs/outputs/locals,
and the new subtree cannot be inserted into its own original descendant.
Explicit Save confirms the copy and all source records in one receipt.

Private-frame **movement**, unlike branch-lane movement, would change a
qualified source target (including every descendant's key) and private
owner-path definition identity. The existing journal/source-record
mapping cannot prove stable target identity through that transformation;
it is deliberately not offered, rather than silently copying/deleting
or renaming source. General mixed graph mutations and cross-scope
data/return/reference remaps remain unsupported. Existing route/enum
edit controls remain separate, and do not quietly bypass an active
transfer.

### Approved native desktop FrameControl Run

A selected host-only LocalProjectHome catalog entry may opt into the
original native cooperative execution capability with
`"frameRuntime":true`. Its ordinary explicit Run uses the registered
native host target (Linux `linux`, Windows `windows`). Build remains
non-executing. The same confirmed snapshot, target, authored-source
proof and separate host-console approval are required; the approval
includes frame Runtime mode. Browser-supplied process paths, launch
environment, capabilities and shell commands are not accepted.
Existing non-participating project Run and explicit Stage mode remain
separate.

The actual built executable receives a new random current-user named
pipe, secret and execution handle, and its existing registered
`Confectory.FrameControl` pack opens the channel if the runtime
participates. The exact v1 client verifies request nonce, runtime
epoch, ordered command/acknowledgement, completed frame, pending action
and one-frame Step receipt. No automatic command replay or local
counter presents a fake completion. The build worker removes the
capability before invoking the compiler and supplies it only to the
approved executable. Linux uses an exclusively created short private
IPC directory; Windows uses the original current-user named-pipe
identity. Cleanup checks the owned Linux directory identity and socket
type; ambiguous evidence is not removed.

The project Run panel controls Pause, Step, Resume, Disconnect and
Reconnect via host-only operations bound to the exact live job and
last shown epoch/sequence/ack. Existing status polling observes the
real runtime; loss of observation permits the original two-second
lease to pause at its next cooperative boundary. Reconnect observes
the same epoch and never resumes or replays a previous command.
An independent local Play window shares the frame receipt and command
handler with the preview. The existing child endpoint accepts only
pause, resume and step for its own authenticated launch. A running
Step first waits for a confirmed Pause, then requests exactly one
completed frame. Missing or competing acknowledgements stop the
sequence. Detached player input requires a running frame owner. The
editor's separate scene preview retains its intentional queued input.
Private transfer sessions do not grant these playback commands.
Frame boundaries do not suspend arbitrary external tasks or clocks.

A runtime that never opens FrameControl does not advertise a fake
frame or successful control. Stop still cancels only the owned job
tree; the native process can also close its own windows and return
normally. The four-minute existing timeout covers build/startup;
after the owned runtime starts, the job awaits actual exit or
explicit Stop/host shutdown rather than terminating on a fixed
frame timeout. Bounded logs are escaped text, separate from the
authenticated frame protocol and final receipt.

Rendering and input run in the executable's actual platform windows.
The original `RenderInput`, `Window`, `BaseUI`, RuntimeBase and
FrameControl functions/providers remain ordinary registered pack
contracts and target-selected implementations. The host does not
render a game, route arbitrary browser input to an OS window, or
invent simulation updates. Ordinary project Save remains separate
from the runtime's pinned confirmed revision and compiler. Closing
one runtime-native window does not dispose a different runtime View
or close an editor window.

NativeAcceptance `--section=frame-runtime` admits a disposable
real-format copy of the repository's original ButtonGame example and
exact native packs, with uniquely named owned test windows and an
independent editor data fixture. Linux verification uses an
authenticated local Xorg dummy display (no TCP), actual X11 drawing
pixels and XTest pointer input. Windows test code addresses only the
exact owned HWND/process using native messages and GDI pixel reads;
it needs an interactive native desktop. A cross-build is not a
Windows execution claim. Embedded software output is described below;
native device/mobile targets and general platform renderer editing
remain separate milestones. This is a capability boundary for
explicitly trusted local code, not a sandbox for untrusted code.


### Actual embedded RunSurface / RunAudio observation

The existing opt-in native Run slot also supports the optional
`Confectory.RunSurface` and `Confectory.RunAudio` pack attachments.
The runtime must create and publish them itself. No renderer, PCM
generator, game simulation or native input forwarding was added to the
core. The browser shows the actual verified RGBA pixels in a canvas;
platform-native input remains attached to its actual native View.
The embedded surface is a read-only projection, not a new input ABI.

Read-only host-authorized `/home/surface` and `/home/audio` bind
the exact current live job and frame epoch to the same private authenticated
FrameControl channel. They use its original v1 output messages, not
frame heartbeat or acknowledgement. The adapter ports the native
ProjectExecution validators: exact envelopes, publisher and monotonic
revision/cursor/sample ranges, canonical base64url and SHA-256, bounded
shape/PCM retention, discontinuity and retired publisher rules. The
owner lock and 300ms pipe deadline are shared with native frame commands;
output observations may return busy instead of queuing another read.
The host does not expose the pipe capability, retain pixels/PCM in
project state, or change the confirmed revision. An absent producer does
not produce simulated media. The native profile is determined only
from its validated immutable size capability: default 640/262144,
HD 1280/921600, FHD 1920/2073600, QHD 2560/3686400,
4K 4096/8847360, Custom 8192/8847360. Full 8192-square is not
permitted. Native multipart output (up to 45 parts of 786432 raw
bytes) must have matching metadata, canonical encoding and whole SHA.
The original shared 300ms small-profile deadline and cumulative 300ms
large-profile native pipe-I/O budget are retained. A single transient
verified transfer per owner is served in bounded HTTP slices with a
random transfer identity; replaced, expired or ended transfers are
unavailable. The browser validates full bytes/hash again before any
canvas replacement. No intermediate partial canvas is presented.

The size controls use the native publisher/sequence/command CAS and
only appear after the runtime opts into ConfigureSize. They reject
dimensions outside its advertised cap or a second pending request.
Acceptance is not a presented pixel ACK. Acknowledgement and canvas
size update only from actual native Present, never from the request.
No auto-replay after uncertainty. Pause/Step/Resume remain independent.
The label shows actual software Present rate when ready; it is not
GPU/display FPS. Bounds are validated but the developer bounds overlay,
personal preset registry and automatic fit UI remain separate.

Sound starts Off. A visible editor must observe the producer and receive
an explicit user click before creating/resuming its own AudioContext.
The initial cursor is a baseline, never old audio. Verified PCM16LE mono
16 kHz samples are converted to Float32 AudioBuffers and scheduled
locally with at most 12000 samples (0.75s) in the queue. Reset/gap or
excess backlog stops prior queued playback without generating substitute
samples. Off, Hide output, document hiding, project switch/close attempt,
owned Stop, lost epoch or failed observation dispose the graph and clear
the output. Late fetches/digests are ignored. Opening again starts with
sound Off; no audio buffers, cursor or pixels survive the browser
projection. The actual runtime continues to own its clock and outputs.

NativeAcceptance `--section=run-output` uses a disposable exact
copy of the existing `examples/audio-output` program and original
FrameControl/RunSurface/RunAudio contracts plus an independent editor
scalar fixture. It verifies real native output through the browser,
not a separate test tone or a synthesized UI. NativeAcceptance `--section=surface-profiles` and
`--section=surface-profiles-large` exercise actual existing resizable,
HD, FHD, QHD, 4K and custom-axis examples with initial small frames,
size cap and authority refusal, a pending resize while paused, exact
one-frame Step, far-corner RGBA verification and hide/re-observation.
Large profiles are tested without syscall tracing (the 300ms native
budget is not enlarged). Physical audibility, Windows native playback,
native/GPU capture, physical display resolution and cross-device
output remain separate gates.


### Optional native Rig / Render asset document editor

The original `examples/rig-lab/asset-project` declarations use
locally-owned objects extending `Confectory.RigMotion::RigDocument`
and `Confectory.RenderAuthoring::RenderDefinitionDocument`. The
integrated catalog admits a single unambiguous local leaf pair with
the captured exact native pack bytes and no alternate provider
binding, within a 65,536-character document limit. This is the
original `value document` JSON string, not a new sprite schema.
Unsupported, ambiguous, invalid or differently implemented pairs
are not silently made writable.

The canonical object field offers the native hierarchy, Action,
KeyPose (translation/quaternion/scale), AnimationDelta duration and
Bezier controls, and layer visibility/order. Raw JSON remains the
same local draft. These controls use the exact original stable local
IDs; the whole native string is one confirmed semantic target.
Typing, selecting time or editing other values never submits a
proposed value before the normal target-only negotiation. The normal
human Save checks both documents with the original native RigMotion,
RenderAuthoring and rig-lab Compose source compiled into the host
at host build time. No project compiler, project DLL or source file
is invoked/opened by Save. Cycles, invalid transforms/timing,
incompatible Action meanings/joint references/layer orders fail
closed and keep the draft. Different edits inside the same document
are not incorrectly described as independently mergeable.

Front and side geometric views have independent Action/time/loop
and playback state, with stateless authorized requests for the
current confirmed pair. No draft content is sent for preview.
The original native Evaluate/Project and resolved layers provide the
pose; the browser only maps that projected geometry to a Canvas.
Requests use the current confirmed revision, visibly labeled; local
time/playback is not project data and ends on close/collapse/hide
or disconnect. This is a bounded preview, not a 60 Hz rendering
guarantee or an arbitrary authored renderer. The original
`value document` literal is materialized only by separately explicit
approved Build/Run, in its private reconstruction.

Ordinary finished-image resources remain independently usable;
Rig/pose is optional for motion authoring and is never a prerequisite
for the existing resource browser. The original render reference strings remain metadata; the separate
managed picture extension below supplies real picture-per-frame/pose
association. Texture atlas, skinning, mesh/production rendering,
multiple admitted pairs, native exact per-member semantic deltas and
independent floating native Workbench views are not claimed.

`NativeAcceptance --section=rig-workbench` exercises the original
native asset-project documents and actual pack policy/Build, not
an invented model.

### Managed finished pictures and native frame tracks

The optional picture extension above is now available in an explicitly
admitted local Home project using the current exact RenderAuthoring
pack. A single unambiguous local Render document without motion can
be admitted on its own, without a Rig; a paired document uses the
existing exact RigMotion/Compose validation. Exact prior Render
Command captures stay on the older no-picture capability. The
boundaries around other provider versions and ambiguous documents
remain unchanged.

Import real finished PNGs in the existing managed resource browser,
then use the Render document's picture controls to select a still
picture, an Action, and its ordered frames. Independent pictures
have duration; motion pictures bind every exact native KeyPose in
order. The controls edit the same local document draft. Ordinary
Save uses its existing target-only proposal, then validates the
native contract and the specific active managed resource references;
it invokes no project compiler, reads no project DLL or original
source, and does not copy or rewrite artwork. Active references block
resource removal; opening/replay, package restore and explicit
editor export verify the final referenced resource identities and bytes.

The confirmed timeline displays the actual managed picture beside
the native projected skeleton when present, or the picture alone
without Rig. Images use bounded static PNGs (512 KiB, axes at most
2048 and at most 1,048,576 pixels), checked by the host and browser;
the picture endpoints are loopback, local Home-owner-only. No
unapproved guest or external picture URLs are enabled. The UI holds
the picture until the next actual authored KeyPose boundary while
the skeleton uses native Bezier interpolation. Preview duration,
looping and playback are local; unconfirmed drafts are not sent for
preview. Explicit Build reconstructs the confirmed native Render
metadata; the pack returns selected frame/resource identities.
Managed package export/restore carries actual resource bytes.
The next native runtime slice below attaches the referenced bytes to
explicit local Home Build/Run; a compiled consumer still must select
and present them through the native pack contracts.
No animation pixel synthesis, skinning, texture atlas, automatic
registration/alignment, arbitrary multi-document pairing or granular
per-frame journal merge is claimed.

### Native picture runtime attachment

For local Home explicit Build and ordinary/FrameControl Run of an
admitted picture document, the owner preparation captures **only** its
current active picture resource IDs, exact bytes and ledger revision
under the same gate as the confirmed project snapshot. The existing
host-console approval binds project revision, source approval, resource
revision and digest. The detached approved child receives the resource
copy on its private bounded stdin, not an HTTP upload. The child
independently matches the exact reference set and hashes against the
captured journal. In the fresh native final output directory it writes
only the existing inert `assets/<id>` and `web-resources.json` resource
descriptor format, with no-overwrite and readback checks. It does not
attach unrelated resources, live library paths, tokens or original files.
The existing explicit full runtime export still exports its approved
resource set; ordinary human Save remains a journal change alone.

The separate checked-in `examples/rig-lab/picture-runtime` native
consumer opens the exact declared resources through existing WebUI
Open/Resource/Close, calls RenderAuthoring's bounded pure raster
conversion and native picture selection, samples native RigMotion if
needed and presents actual RGBA through FrameControl/RunSurface. It
does not serve an additional browser host, read live editor state,
or install an authored renderer in core. The sample viewport is
not a production sprite skinning engine. A matching old captured
picture Command retains its exact historical native body; no silent
pack update.

A later direct Save, unlink or resource retirement cannot change an
already approved execution snapshot. New explicit Run uses the new
confirmed project/resource revision; restart reads the two durable
journals. Context invocation and special interactive Stage resource
attachment are outside this slice. For a detached independently
distributed package use the existing explicit runtime export; the
native consumer still needs its rendering/output adapter. Direct
legacy Build commands without an owner resource snapshot are not
an editor resource attachment mechanism.

`NativeAcceptance --section=rig-picture-runtime` uses a real native
child executable, its approved actual RGBA output, and the original
Home browser observer; no browser-side synthetic image renderer.

### Optional precompiled native ElementView in the browser

The existing original ElementView pack's Create, Bind, Poll, Layout,
Labels, Input, Info and Close are compiled by the existing Confectory
BrowserWasm target once, **before** project editing. The fixed client
binds the existing EditWorkspace read/list/subscription contracts to
an in-memory projection of the browser's already-authorized canonical
documents. No old file-backed workspace provider is reached. The
module has no server mutation function, no project source bytes or
browser-supplied code, and no arbitrary external runtime. The local
client passes data to its own WebAssembly runtime; opening/closing a
workspace window does not send a server event. On a cache miss only
the existing authorized object read is allowed.

The native card/table projection is mounted in a declared native View
or independent View instance. Native layout and label output (the
original first four readonly slots), resize Input, native handle and
revision Poll are real compiled C#; existing typed field controls
remain bound to the one canonical draft. The last ten legacy
prototype command slots are deliberately not exposed: in particular
no self-Confirm or old source-writing Save is introduced. The
original native Labels contract truncates its summary, so this is
not a general compiled custom widget or arbitrary authored renderer
ABI. A declared project View's confirmed target rebind retains the
existing stale-instance/Universal behavior; the native generic
Bind function is independently callable on authorized local snapshots.

Preparation is an explicit operator/developer action (requires the
official .NET 10 `wasm-tools` workload on the **preparation machine**;
no workload or compiler is needed on an editor machine receiving
the already prepared matching bundle). Build the local host then:

```powershell
dotnet build headless-core/LocalWebProbe -c Release --disable-build-servers
$probe = "headless-core/LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll"
$bundle = Join-Path $env:TEMP ("confectory-elementview-" + [guid]::NewGuid().ToString("N"))
$receipt = (dotnet $probe --prepare-element-view $bundle | ConvertFrom-Json)
$env:CONFECTORY_ELEMENTVIEW_BUNDLE = $receipt.bundle
$env:CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST = $receipt.digest
```

Or configure those two values for an already prepared exact approved
bundle. Verify it independently with
`dotnet $probe --verify-element-view $env:CONFECTORY_ELEMENTVIEW_BUNDLE $env:CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST`.
Then use the ordinary Start-LocalEditor launcher. The preparation uses
the existing native Builder and pins the original fixed source
fingerprint (strict UTF-8/LF canonical build inputs), exact complete
artifact bytes in its receipt and explicit approved digest. Nothing
is downloaded or compiled on project connect, View open, edit,
ordinary Save or warm rendering; the browser fetches the approved
static runtime module and assemblies once on first use in that
iframe. The local listener serves only that exact digest-specific
bundle, no browser-selected filesystem path. Reconnect clears the
local projection; a removed or changed approval retires the earlier
native authority, preserving the canonical editor. If unavailable,
the normal Universal and existing template controls remain available.

Run the actual optional acceptance after configuring the verified
bundle:
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=compiled-element-view`.
The cumulative harness explicitly reports this optional section as
SKIP when there is no prepared bundle; it must not be counted as
verified native View parity. The regular Windows/Linux host build
does not require the workload.

**Approved native BaseUI form layouts (additional pack):** the same
explicitly prepared browser bundle also links the original
`Confectory.BaseUI::Grid` and `Confectory.BaseUI::Stack` pure layout
functions. The fixed Builder plan verifies the precise providers and
rejects all other BaseUI/RuntimeBase implementations. In a native View
declaration, select `base-ui-grid` or `base-ui-stack` in
**View declaration settings → Project menu / opening screen**. These
are bounded host adapter selector names in the existing `editorWindow`
and `editorMain` metadata, not function IDs, arbitrary scripts, a new pack
compiler or a general widget ABI. A confirmed direct dependency View
template can supply the same selector. The bundle's host approval is
separate from project declarations.

Grid/Stack return logical lanes and widths for the actual schema-derived
editor controls. The DOM supplies variable-height text and compound
controls, and uses the native lane order/widths rather than a separate
data model. Grid chooses two columns when measured width permits, Stack
one vertical lane. The layout call receives only a bounded width and
control count; no object values or user source. Each window retains its
own browser-local layout and observes size changes; dirty values, ordinary
Save, conflicts and confirmed revisions are still the same canonical model
and field controls. Closing or switching a renderer restores its previous
DOM placement and never closes another view/draft. If the bundle is absent,
withdrawn, unsupported or over the native bounds, all canonical controls
remain available with Universal layout. The earlier v1/v2 receipts do not approve
the current v3 pack closure: prepare/approve the matching bundle once,
never per-window.

The additional pack scenario runs within the existing
`--section=compiled-element-view` acceptance. It exercises real native
BaseUI placement and ElementView in one browser alongside normal typed
editing and another session, without external calls. Arbitrary custom
View functions, module-owned live controls, native text/IME rendering and
custom domain-specific projections need future explicit renderer/host
contracts. They are not admitted by these selectors.

**Approved native InstantTable schema projection:** the current v3
renderer bundle includes the original native
`Confectory.InstantTable::{Create,Definition,Poll,SnapshotVersioned,Close}`
implementations alongside ElementView and BaseUI. The fixed build plan
checks the exact five providers and a borrowed local read/schema
projection adapter. The original source-dependent `Inspect` and
`DescribeSchema` roles are bound only to locally prepared canonical
projection envelopes. No source parser or source-writing provider is
reached. A table-only authorized connection can prepare the bundle
without any declared View. Earlier v1/v2 receipts do not approve it.

Open the ordinary InstantTable through the existing Finder selection
and add typed columns. With the v3 bundle explicitly approved, the
native pack receives only the selected authorized rows and exact named
schema paths (an array is still one atomic value). It returns rows,
cell metadata, exact `valueJson` and unavailable states. The confirmed
cell text and optional **확정 셀 값도 검색** filter borrow this native
receipt. Search of row identity, selection, sorting and layout remain
consumer-local policy; InstantTable's native `request` is opaque,
not a claimed arbitrary query engine. Long numbers and nested JSON
use exact textual values, never the parsed JavaScript numeric
`cells` representation. Row snapshots/hashes describe the browser
projection only; they are not physical source revisions, permission
proof or commit tokens. Unknown schema/value origins are not invented.
Incompatible same-path columns fall back to the ordinary table rather
than being conflated.

Actual edit controls, private drafts, fill, proposal/peer decisions,
grouped atomic journal Save and Undo still use the existing canonical
model. The old source-workspace `EditCellsVersioned`, `FillVersioned`,
`SetCellAtVersion` and `Confirm` implementations are deliberately not
linked: their source-text staging/publication authority is different
from the confirmed semantic journal. No new save or model owner.
Changed selected row snapshots are sent only to the browser's own
native runtime; unchanged row payloads reuse the prior projection,
and native Poll precedes a new selected-table snapshot. Closing or
withdrawing approval releases native table resources, retaining the
ordinary shared table.

Use the same optional bundle preparation above, then run
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=instant-table`.
The existing full table workflow additionally checks the actual native
projection when both approval variables are supplied. Without the
bundle, it verifies the ordinary non-native fallback, not native
provider execution. No Python or extra editor-machine workload required.

**Explicit Home Build cache:** Approved ordinary Build and finite Run
reuse the legacy Builder's exact contract and eligible imported pack
implementation artifacts within a host/project session. This does not
change Save, the approval prompt, or the confirmed revision selected
for the job. Only disjoint captured registered pack sources can use
stable private source capsules; local/root authored bodies still
compile from an isolated revision directory. A changed cache is
rejected and the next separately approved Build runs cold. No reuse
across server restart, and no automatic deletion of uncertain cache
evidence. Stage, Frame, resource-bound and export/context execution
retain their existing isolated path. Native Windows runtime needs
verification; cross-build alone is not that verification.

**Development function DLL Build (opt-in):** an operator can set
`"developmentFunctionBuild": true` on an existing Home catalog project.
The normal Build mode still defaults to **최종 팩 DLL**. Select
**개발 함수별 DLL** in the build-mode selector to request the separate
approved development layout. The console approval confirms its exact
revision, target, authored input and function-build mode. Root local
implementations compile into individual real DLLs using the existing
Planner/Builder, typed physical contract pack, Blueprint lowering and
linker; unchanged units can be reused within that host's verified cache.
Imported packs remain pack grouped. This is not pack deployment or a
hot reload: assembly layout and immutable private C# body source paths
are observable, so code depending on same-assembly or same-folder
assumptions should use the separately approved final pack mode.
The selected layout does not permit resource-bound, Stage/Frame,
context or export jobs. Save remains a data/source delta only.

**Optional confirmed journal checkpoint:** while the owner has an
opened Home project, the host console accepts
`checkpoint PROJECT_ID EXPECTED_CONFIRMED_REVISION`. This explicitly
creates a private, immutable validated-prefix receipt alongside the
unchanged journal; never run it for an unknown project or speculative
revision. Ordinary Save does not create/read checkpoints. On the next
Home open a valid authenticated exact prefix can accelerate captured
scalar replay; structural and Worker commits still run their original
validators and observer order. Missing, altered, incompatible or
incomplete receipts fall back to the authoritative full replay; an
inconsistent applied context is discarded and rebuilt. No accepted
journal history or old generation is automatically removed. Repeating
a generation at the same revision is refused. This is not a complete
state snapshot/compaction or same-account tamper-proof security
boundary. Keep the private store/key under the established trusted
owner's control. Current Build/Run always observes the original
confirmed journal, not a checkpoint-only revision.

**Closed native declaration groups (Category/Concept + contain/use):**
in the existing exact `--integrated-data-only` admission, a writable local
category with a proven closed containment subtree can now explicitly
retire that category, every contained eligible category/concept, and
all incident internal native contain/use relations in one confirmed
journal frame. No editor-folder or inheritance semantics are conflated
with native containment. The ordinary single-declaration deletion
contract remains unchanged.

Use the category window's **포함된 선언 묶음 확인** to read the exact
current eligible targets, then **그룹 삭제 확정** to request the grouped
change; after retirement the same root offers **그룹 Undo 확정**.
The explicit preview is a destructive-command safeguard, not Review
on ordinary Save. The closed-data proof must already permit each
declaration's retirement. Only already admitted, explicitly known
local nodes and confirmed internal edges are considered (including
eligible newly authored metadata-only nodes). External incident edges,
classification or Variation links, unknown/opaque authored references,
and noneligible members fail closed. There is a bounded maximum of 32
declared members and 64 total consented targets plus versions. The
group's original author can restore the exact entire accepted group;
individual member restoration is refused. The index is rebuilt from
the actual original journal, including through an authenticated
checkpoint; no physical source deletion, new journal format or
separate group-persistence file.

To use this existing stricter admission in the ordinary local Project
Home, the operator can provide an existing project slot with
`"closedDataOnly": true`, absolute host-selected `root`,
`projectFile`, separate `store`, and the exact approval obtained from
`--inspect-overlay-reconstruction ROOT MANIFEST STORE --integrated-data-only`.
The default authored-integrated Home admission is unchanged. A
different existing store/profile or approval, opaque authored project,
or an incompatible pack/source/runtime configuration is refused. This
explicit profile may open a fresh proven store or reopen the matching
already admitted store, and uses a separate exact confirmed snapshot
inspection command for operator-approved Build/Run with no authored
source changes. The original authored approval CLI is not relaxed.

Group offers and peer notices use the existing target-only negotiation
and local dirty indices, including closed member drafts and drafts of
incoming semantic edges. An outside local draft is not sent in order
to make the overlap decision. Exact versions and complete group shape
are checked again before the durable append; only confirmed changes
publish values. A stale, denied, malformed or partial submission does
not save a subset. Unrelated Save remains independent. The initial
closed proof remains intentionally restricted; arbitrary mixed
object/schema/function/View/Blueprint changes or migrations in
authored projects are not accepted by this command.

**Native schema/consumer and function/provider declaration bundles:**
the same closed-data-only group command can now inspect and retire a
captured, locally declared primitive schema plus all of its proven
direct object consumers, or a locally declared function plus its
exact direct implementation provider. The existing native use/provide
and implementation-for declarations define membership; the editor
does not invent an ownership graph. Schema groups require the already
supported imported primitive consumer proof (at least two complete
direct consumers, no group member independently retired), no manifest
entry/always/target/anchor dependency or incoming declaration/contract/
data reference, and no active View binding. Function groups require
a single exact direct provider, matching signature, eligible literal
C# bodies and no outside native references/imports, entry/always,
or opaque source. For an admitted candidate with known blockers,
preview reports a reason code and the permitted referring declarations
(up to 64 IDs and total count); a blocked group has no Confirm action.
This does not analyze arbitrary C#; the closed-data admission refuses
that entire uncertain scope.

The root schema/function document exposes the same two-step preview
and explicit group command. All group members' semantic presence
targets are committed atomically. Primitive values and existing
schema evolution targets remain dormant, not copied, nulled or
rewritten: no member or schema modification is permitted until
the exact group is restored. The inverse is bound to original author
and accepted revision. Latest confirmed fields/values and original
use/provide edges reappear after restoration, including fields added
before deletion. Independently retired objects must first use their
existing single-object inverse. The private explicit Build tree
omits all retired declarations/registrations; original source and
detached unregistered implementation body bytes are retained. No
active invocation of an unused function or hot reload is inferred.

Other editors compare group targets with their closed object drafts,
anchor-owned schema drafts and unconfirmed View destinations using
local indices only. A confirmed group never carries client draft
values before peer approval. A consented local draft remains local
and is not saved; membership versions advance while unchanged dormant
data versions are preserved. Independent post-delete edits remain
intact. Retired schema names are excluded from new choices, the
server refuses old marker writes, and retired objects cannot become
new View targets. The existing read-only scoped observer receives
only its own refresh rather than the full bundle. Default authored
Home does not acquire this capability; use the existing explicit
`closedDataOnly` admission and exact approval.

This is a bounded next group shape using the existing structural
receipt, not unrestricted mixed schema/function/Blueprint migration.
New journal-created schema groups, externally used contracts, wider
nonprimitive consumer/contract shapes, provider dispatch changes,
and groups involving arbitrary authored references remain outside
this proof. No physical original deletion or separate persistence
format.

### Recovery: admitted pack inventory and bounded managed-pack data

Home project settings show counts of the captured project declarations,
registered packs, direct/transitive declared dependencies, and unregistered
approved local candidates; per pack, version, captured declaration kinds,
dependency versions, reverse declared dependencies, and enabled target
mappings. These are admitted manifest facts, **not** an actual compilation
plan. Explicit Build still decides the native plan. Imported manifest metadata
is captured on accepted import/replay; settings reads do not reparse source
manifests or load project DLLs. No host-wide filesystem enumeration occurs.

A host may explicitly approve a sorted comma-separated list (one to eight)
of already captured **direct registered non-engine dependency packs** in an
existing integrated project. To inspect from the repository, using the usual
source/project/new-store variables:

```powershell
$inspection = dotnet $probe --inspect-overlay-reconstruction $source $project $store --integrated --managed-packs=My.Lib,My.Shared | ConvertFrom-Json
dotnet $probe --project-overlay-approved-test $source $project $store $inspection.approval 8765 --integrated --managed-packs=My.Lib,My.Shared
```

The exact same list is part of the approval digest and is required in the
Home slot's optional `managedPacks` string alongside its existing manifest
and approval. The ordinary resume command uses the immutable saved scope.
This restores only existing directly declared int/string/bool properties
on eligible non-inherited objects with directly declared same-pack schemas.
Object IDs retain their owning namespaces. The root ProjectPack remains the
default for creation; other declarations/fields, unapproved registered packs,
direct legacy writers, inheritance and cross-pack schema changes remain
read-only or outside this new scope. No source write or compile during ordinary
Save. Explicit Build verifies the actual scalar token change in the isolated
copy of the exact approved declaration. No automatic permission escalation,
claim of global installed-pack management, or external pack download.

#### Optional managed authoring upgrade

The previous data-only managed scope remains unchanged. For an existing
approved integrated project, `--managed-authoring` is a separate explicit
approval bit (append it after `--managed-packs=...` to both inspection and
first open; in Home set `managedAuthoring: true` with the same exact digest).
There is no automatic upgrade of an existing data-only store.

This enables existing directly owned C# bodies on supported native target
variants and existing admitted common Blueprint code-node bodies where the
feature and direct provider belong to the same managed pack. Native graph
topology, contract changes, inheritance, and unapproved packs remain outside
this scope. Body edits use the ordinary source journal and explicit Build/
source approval; there is no compilation on Save.

Category/concept creation uses the original semantic declaration transaction.
The normal form still defaults to ProjectPack; explicitly select a managed
pack with its own distinct captured manifest directory to create there.
The stable qualified reservation and native filename are independently
checked in that pack, so an equal local name in another pack is not a
collision. The new declaration's description is editable thereafter.
General managed cross-pack relationship editing, inheritance, new function/
Blueprint declaration creation remain outside this increment. The bounded
new Schema/Object and nominal declaration authoring below reuses the native
managed manifest ownership proof.

#### Atomic isolated Category/Concept transfer (recovery subset)

Use the same explicit `--integrated --managed-packs=... --managed-authoring`
approval. A freshly confirmed ProjectPack category or concept with no classification,
inheritance or children can move to a selected managed pack in the
closed-source/metadata proof profile. Up to sixteen exact inbound
confirmed native `use` edges from ProjectPack may be retargeted to the
new ID (the root has the exact admitted direct pack dependency).
Outbound references, containment and reverse dependencies are refused.
The local name stays the same, but the native qualified ID changes.
In the existing Category/Concept form, choose the same name, kind,
confirmed description (and category group), specify the alternate
owner pack, and fill **팩 이전** with the original local name.
This is an ordinary atomic Save with peer target-only conflict consent,
not a separate copy operation or a direct-human Review. An existing
destination, stale/changed description, unsupported active reference or
unproved body/metadata refuses the operation; source and draft remain intact.

After confirmation the old identity is retired and the new ID is
registered. To reverse it, open the destination declaration and use
its structural group preview/Undo. Only the original author and an exact
unchanged, isolated destination under the maintained proof are eligible.
The preview shows the two different presence values (destination removed,
source restored) and affected native relationship targets. The exact old
use edges are restored and the new ones retired atomically. A later destination description edit or unproved
dependency blocks Undo, rather than dropping that value. Independent
object edits survive. Restart reconstructs the receipts and their
inverse eligibility from the same journal; neither source manifest is
edited by Save. Explicit Build/Run materializes the live native
declaration in its appropriate pack. Imported existing declarations,
connected declaration groups beyond inbound uses, ABI migration, reverse/repeat
transfers, and carrying later destination edits through Undo are not
enabled. Both retired identities stay reserved.

The focused native browser acceptance is:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=pack-transfer
```

Linux actual Chromium and native Build/Run were exercised; Windows
win-x64 build evidence is distinguished from native Windows execution
in the reconstruction roadmap.

#### New managed Schema/Object, Information, Kind and Module

The same explicit host `--managed-authoring` approval now also permits
new declarations in the selected existing managed packs. The normal forms
still default to ProjectPack. Choose the managed pack in the new schema/
object, Kind or Information/Module form only when intentionally authoring
there. Namespace-qualified names reserve the actual owner manifest, so
the same local name in different packs is independent. A confirmed managed
schema is listed with a pack-qualified key (for example
`Integrated.Lib/Managedschema`) for creating another same-pack consumer
or adding an eligible primitive field. Primitive pair fields are int,
string and bool in this recovery slice; native shared consumer indexes
apply a field addition as one confirmed transaction.

Standalone Information, Kind and Module definitions use the existing
native contract and member-identity validation. Information can grow
under the existing dependency proof and be used by a new same-pack
object; Kind preserves the existing stable CLR member identities;
managed Module creation selects compatible same-pack function/provider
contracts. The root may explicitly attach that Module through its already
admitted dependency. The acceptance actually compiles and invokes the
selected managed default provider, not a mock implementation. Existing
captured managed objects retain the earlier eligible scalar data editing.
Captured managed contract editing is limited to the additional,
proof-based operations below. Managed new function/Blueprint declarations,
inherited/cross-pack consumer migrations and arbitrary source reference
retargeting are not enabled. The private Build tree receives the native registrations;
ordinary Save continues to use confirmed deltas only.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=managed-declarations
```

#### Captured managed native contracts

For admitted existing managed packs, the native v2 Kind editor permits
display-name and display-order changes while preserving every member ID,
numeric reservation and generated CLR source/shape. Captured member
addition/removal or renumbering is refused. The native flat Module editor
permits changing a default implementation to another verified same-pack
provider of the unchanged function contract; all known direct consumers,
target coverage and interface shape must still validate. Imported Module
inheritance/requirements/attachment structure edits remain disabled.
Source reconstruction replaces only the exact parsed native member
literal or default provider token. No physical source is edited by Save.

With the additional closed-source/metadata proof, the existing schema
field-addition form can select an eligible captured managed schema
(`Integrated.Lib/ExternalSchema`) or unconsumed Information schema. Add an
int, string or bool field and its initial value. All existing direct
same-pack consumers receive that value in one confirmed revision.
Every captured qualified schema occurrence must correspond to its
declaration or indexed direct use, with no other generated CLR nominal
reference. No field removal, arbitrary conversion or inherited/cross-pack
consumer migration is allowed. Opaque source or other unproved structure changes
close further migration (including after restart); existing values and
confirmed earlier migrations remain intact.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=imported-managed-contracts
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=managed-schema-migration
```

#### Explicit reusable native pack source export

Use the already-approved managed editor store and exact current revision.
If authored function or graph source changed, use the existing
`--inspect-overlay-authored` receipt at that exact revision and the
explicit exact source approval; use `-` only when that receipt reports no
source approval required. Select a namespace admitted with
`--managed-authoring` and a new, disjoint local destination directory.

```powershell
dotnet $probe --export-reusable-native-pack $store $revision $approval $sourceApprovalOrDash $managedNamespace $newDirectory
```

The result is a native source tree, not a compiled runtime or editor
project archive. `reusable-pack.json` describes the selected pack,
versioned dependency closure, relative manifest locations under
`packs/<namespace>/`, exact revision and per-file SHA256/size. The CLI
returns the receipt digest. It writes only the selected pack and exact
non-engine native declared dependency closure, preserving original
pack-relative paths, supported C# bodies and admitted common Blueprint
records. It refuses ambiguous dependency versions, unsupported native
forms, referenced managed pictures, stale/unauthorized approval and
existing destinations. No compiler, execution, journal, unrelated source,
DLL, unconfirmed drafts or external publishing occurs. Native declared
source closure is not a proof of arbitrary authored C# runtime file/asset
dependencies; those are not copied or inferred.

Re-register the exported manifest paths explicitly in a separate native
project and declare the selected pack dependency using the recorded
version. The receiving project's existing host inspection and exact
approval remain required. The export itself is not a new broad automatic
import authority. The focused actual source-export/independent
re-registration and native Build/Run test is:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=reusable-pack-export
```

### Connected contract migration: positional rename and grouped inverse

In closed-source admitted stores, the existing connected-function
contract editor now accepts either an exact type-preserving reorder or
one positional parameter rename. A rename cannot also reorder, change
types/modes, add/remove parameters or alter the return contract. The
eligible unbound-origin locally owned function must have all consumers
tracked as native call cells. Its current body must be a positively
recognized literal return or the existing exact primitive identity /
integer parameter-expression grammar. The native parser validates
the new contract; token substitution is permitted only in that narrow
grammar and the resulting expression must pass the same proof. Arbitrary
C# sources are not rewritten.

The existing proposal covers the function contract and body plus every
tracked call marker, its named bindings and structural basis (including
archived cells). No proposed values are sent before approval. One
confirmed journal entry updates the contract, call signatures and
native argument names, and the body when necessary. A binding keeps its
original semantic target ID and current value; the graph pins use
the updated native argument name. Native lowering checks active and
archived variants before durable append. Source files and compiler
are not accessed during ordinary Save. The existing **값 그룹 Undo 저장**
operation proposes the inverse signature and remaps the current proven
body and all current consumers, without reverting later independent
binding values. Unknown ABI references, unproved sources or incompatible
changes remain blocked. This is not arbitrary mixed transaction support
or general C# refactoring. See the following section for the separate
explicit arity/type migration forms.

Focused native acceptance (actual browser, journal, restart and
explicit Build/Run):

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=connected-contract-migration
```

### Connected parameter addition, removal and type replacement

The same connected-function editor also accepts a single primitive
by-value parameter addition, removal or same-name type replacement.
The return type and ordering of all unchanged parameters must be
identical. Removal and replacement require that the old parameter is
unused in the closed literal/identity/integer-expression body; the
body bytes are retained without guessed source rewriting or conversion.
For addition or replacement, extend the JSON contract with **one
explicit native binding per tracked call** (including archived cells):

```json
{
  "parameters": [{"name":"n","type":"int"},{"name":"extra","type":"int"}],
  "returns":"int",
  "bindings":[
    {"objectId":"Project.Local::Caller_Body","fieldId":"insert:result:exit:return","value":{"constant":12}},
    {"objectId":"Project.Local::Other_Body","fieldId":"insert:after:exit:return","value":{"input":"value"}}
  ]
}
```

Use the actual call target IDs listed by the connected-contract editor,
not the illustrative IDs above. Values must satisfy the existing
native call insertion binding grammar and exact declared type in the
particular caller/scope. No implicit defaults, coercions or guessed
bindings: missing/duplicate/unknown sites and incompatible native
graph lowering are rejected before durable append. To remove an unused
parameter, submit the desired parameters/return without a bindings
array. The existing last-group Undo generates its own inverse receipt;
it is not a general user-supplied archived-value facility.

New/retyped inputs obtain new deterministic semantic identities;
unchanged inputs retain their IDs and confirmed values. Removed inputs
are inactive, with their journal values retained. The exact immediate
inverse can restore the removed identities and last confirmed values
instead of recreating them from the original call marker. If a required
exact archived binding is no longer available (e.g. another call was
added after removal), the inverse refuses rather than guessing.
Graph projection revisions remain monotonic even when edited inputs
are removed. The affected target basis includes call markers, active
and inverse binding dependencies and known eligible graph input guards.
A peer's conflicting local draft may rebut; if the peer consents to a
removal, its local draft is retained in an inactive field.

### Proven schema field lifecycle, equivalent ancestry and composite declaration groups

The existing object/schema creation form provides a field rename /
inverse mode. Choose the admitted schema, enter the current name in
field-name slot 0 and the distinct new name in slot 1, and confirm.
The proposal contains both semantic field target names, all indexed
consumers and the schema revision, not locally drafted values. One
durable receipt retires the old fields, initializes/restores the new
fields from their latest confirmed values and updates the native
definition. The exact reverse rename restores the old field IDs using
the latest confirmed values under the new name. Other historic
tombstones cannot be reused as a destination. A peer may rebut; a
consenting peer's removed field draft stays inactive and is not
silently migrated. Removal/restore can repeat, using the latest
archive and incrementing receipt version.

This applies only to the existing closed primitive created-schema
scope, and to captured flat primitive schemas with the complete
direct consumer proof and parser-verified exact field/data statements:
single-pack literal-only local projects and explicitly managed packs
with closed source and native reference proof. Managed proof
invalidation still prevents further changes. Captured source remains
immutable; explicit private Build applies exact statement removals,
additions and remaining scalar edits. Data-only live reference
lifetime, inherited/nominal field name changes, unknown ABI metadata,
case-only names and arbitrary code rewriting remain outside the new
lifecycle.

An active schema with confirmed optional inherited values may switch
to a reusable parent only when the complete effective field set,
declaring origin, cardinality, kind and type are exactly equivalent.
The existing target-only proposal includes optional consumer fields;
a valid equivalent switch and its inverse preserve those values and
their existing epoch/identity. Different or disappearing contracts
still require explicit unset before parent changes; no coercion.

In the native declaration group panel, an eligible schema or function
root may explicitly select one additional closed native root. Preview
shows the exact combined members; confirmation writes one atomic
revision for both disjoint groups, retaining existing separate native
contracts and reference blockers. The original author can undo the
complete union from its initiating root (also after restart/checkpoint).
A partial group or individual restoration of the other root cannot
change the retired union. This is not arbitrary dependent-group
inference or unrestricted mixed structural/scalar edits.

#### Inherited Function/Blueprint owner and Windows/Linux body lifecycle (recovery)

In the integrated authored-project profile, a locally owned function may
have an exact-signature function ancestor and a default provider with
a multi-level native implementation ancestry for the **same function ID**.
Admission proves the local ancestor declarations, exact named typed
signature, common fallback, and empty initial implementation import/tool
context; ambiguous ownership, foreign ancestry, property/async/public
execution graphs, and multiple common graph owners in an inheritance chain
are not generalized by this slice.

Function documents show each effective variant's declaring implementation.
Opening the variant opens the actual source owner, including the native
common Blueprint and its nested cell sources. A descendant does not get a
duplicate editable inherited body or a synthetic copy of a graph. The
native compiler keeps the physical graph owner's private-cell identity
even while invoking a selected descendant, without relaxing the existing
explicit native context validation.

For admitted Windows/Linux targets, the actual owner can add a separate
C# specialization, including over an inherited common body. Existing
directly declared C# specializations with proven source/statement identity
also have a versioned include/remove/Undo control. Removing a target
retains its latest confirmed source (and any local peer draft), disables
its ordinary edit, and lets native nearest-ancestor target/common
selection apply. Undo is an explicit new confirmed save of the same
presence target: it restores the retained body, not the original source
text. A presence proposal affects the exact body target and its version;
an overlapping local peer draft may rebut. No proposed text is included
in preflight. Normal Save does not read original files, invoke the builder,
or load project DLLs. After restart the authoritative journal regenerates
catalog variants and active/archive controls. Only explicit approved
Build removes/adds statements in the private candidate and validates the
actual native selection; the source project remains unchanged.

Focused native regression: `dotnet run --project headless-core/NativeAcceptance -c Release -- --section=inherited-implementations`.
The test exercises real Chromium/Edge sessions, exact source ownership,
common and specialized results, removal and inverse, and source-offline
restart. Target-specific **Blueprint graph** creation/removal, generalized
foreign-pack or object/Module provider migration, arbitrary shared context
changes, and Android/browser variant lifecycle remain separate unsupported
areas. A win-x64 cross-build is not native Windows execution.

#### Closed mixed structural retirement and native composed Views (recovery)

The data-only closed project profile permits known inert local View
presentation metadata (`editorName`, `editorWindow`, `editorMain`)
in addition to the existing literal-only source proof. A captured
primitive schema and its exact direct consumers can include their
admitted local bound leaf Views in the same native declaration group.
The reverse native declaration and manifest checks still veto incoming
references outside the group. A later rebind outside the captured
membership, independent retirement or an outside active View blocks
the exact plan; no guessed dependency is silently dropped.

The group preview can select up to three additional independently
proven native schema/function bundles (four total). The originating
root owns the exact ordered group and its inverse. All target versions
and affected-target consent remain mandatory; no partial deletion
or independent member Undo. A captured View's confirmed metadata and
target survive group removal; the final private build omits its
registration and restores its last confirmed declaration on Undo.
Only a proven closed lifetime transaction is supported here, not
arbitrary simultaneous field-type/ABI migrations.

An authored local native View with one to eight distinct admitted leaf
`contain view` edges, `editorName`, and `editorWindow` equal to
`base-ui-stack` or `base-ui-grid` can be directly edited. The confirmed
composition is one semantic journal target: title, layout and ordered
child IDs. Child presentations borrow the existing private per-object
draft and saved versions, including on close/reopen. A composition
Undo restores the exact previous confirmed title/layout/child list as
a new ordinary Save with target-only conflict negotiation. A live
contained leaf cannot be removed independently. Confirmed containment
and reverse navigation are updated without source rereads.

A composition may declare the existing native
`Confectory.BaseUI::Controls` Module only when the host-selected
captured declaration matches the fixed repository Module contract.
The explicit native Build retains that role and normal scoped provider
resolution. Browser presentation does not execute imported providers:
it uses the existing approved ElementView/BaseUI bundle when available,
with canonical Universal controls and layout fallback otherwise.
This is **not** an arbitrary Module renderer ABI, nested arbitrary
composition, or a per-window compilation path. The optional compiled
browser renderer requires the existing explicit bundle approval and
WASM workload; no new SDK installation is performed by Save or open.

Focused acceptance:
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=mixed-view-groups`
and
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=composite-views`.

#### Host-approved native Module composition (bounded BrowserWasm layout)

A local composed View can use a separately registered, immutable layout Module
whose native contracts are the existing `Confectory.BaseUI::Grid` and `Stack`.
This is not an arbitrary DOM or plugin ABI. The explicitly host-selected
`pack.cpack` must declare exactly one Module, two matching standard native
implementations with common C# bodies and the exact BaseUI dependency. The
renderer bundle is prepared separately from ordinary project Build and Save;
no browser path or source submission is accepted.

With the existing BrowserWasm build tool and .NET WASM workload installed:

```powershell
dotnet run --project headless-core/LocalWebProbe -c Release -- --inspect-module-renderer <host-selected-pack.cpack> <Namespace::Module>
dotnet run --project headless-core/LocalWebProbe -c Release -- --prepare-module-renderer <host-selected-pack.cpack> <Namespace::Module> <inputDigest-from-inspect> <new-local-bundle-directory>
$env:CONFECTORY_MODULE_RENDERER_BUNDLE = '<new-local-bundle-directory>'
$env:CONFECTORY_MODULE_RENDERER_DIGEST = '<digest-from-prepare>'
```

Inspect the trusted source before approving its digest. This is a local
host approval, not a sandbox for building arbitrary third-party project
tools. Only the known native BrowserWasm target is used. The served bundle
must match its complete receipt, the captured immutable project dependency
bytes, and the BaseUI function signatures. The custom pack and BaseUI must
not be enrolled in managed authoring. An absent or invalid/revoked approval
uses the normal canonical controls and default layout without running the
custom renderer. The opaque-origin iframe receives only mode, width and child
count; it does not receive objects, drafts, authentication or field values.
Layout results are validated before applying geometry. The bundle is local
approved executable code served on loopback, not a confidentiality boundary
for the renderer's own source or a general untrusted-code security promise.
The supported geometry is limited to the existing Grid and Stack contracts.
Custom DOM, arbitrary Module contracts, OS-native renderers and live-managed
provider rebinding remain outside this path.

#### Start the local project in a composed View

In an approved local Home project, choose **새 네이티브 View → 합성 View**
on the creation owner or open a registered local composition from Finder.
Select the child Views in order. Choose **메뉴 배치** for regular openings
and **다음 프로젝트 시작 화면** for a fresh workspace. Both use the original
BaseUI vertical stack or grid. Choose the optional approved Module through
the existing role selector. Save the declaration. A leaf or composition
already designated as the starting screen must be cleared first. An
ambiguous imported assignment leaves the default workspace in place.

A fresh workspace opens a presentation instance. Restoring an existing
personal layout, including an empty one, takes precedence. **독립 창**
in the project menu can use the other layout concurrently. Both instances
edit the same local object fields. The regular Save and Undo on the
composition cover its title, layout, opening choice and ordered child IDs.
The Module role remains a separately revisioned binding.

Home and the standalone editor serve the same approved browser bundles
over loopback. The project can separately import a native Function in
the View's scope for explicit Build/Run. An imported composition may retain explicit
`provide` bindings for both Grid and Stack when their IDs exactly match
the captured immutable Module defaults. The role stays locked on such
a declaration. A Module selection by itself leaves Function provider
precedence unchanged. Choosing a startup View never starts that executable. A job already captured for host approval continues
to use its captured revision even if another edit is saved during review.

Run `dotnet run --project headless-core/NativeAcceptance -c Release -- --section=module-renderer`
for the full Home check with the existing ElementView bundle variables
set. Leave the custom Module variables unset to prepare the test pack
from the fixture. Without the ElementView bundle variables the test
checks the fallback and native Run only.

InstantTable semantic columns match an authorized canonical schema declaration
origin, native path and exact type contract. Two derived schemas inheriting
the same field can share the column; unrelated matching names/types cannot.
Legacy local table column definitions migrate only on a unique match; an
ambiguous column remains unavailable for explicit selection. Old prepared
fill bases are never silently rewritten.

#### Related-object InstantTable and Home resources

The InstantTable toolbar's **confirmed referenced object properties**
checkbox adds one-hop singular reference columns. The reference field
identity and target property identity define the column. The displayed
owner is the actual current confirmed referenced object, not the
logical row's object. Two cells referencing the same owner share the
same canonical input, version and local draft. A cell Save or selected
duplicate aliases commits that owner field once. A confirmed reference
retarget updates the relationship, not the old owner's draft. Unresolved,
unavailable or unauthorized targets have no editable projection.
Reference arrays, recursively traversed paths and implicit ref-creation
are outside the supported scope. The approved BrowserWasm table adapter
receives one canonical owner/path value, with logical aliases validated
against it; it is not a second source of state.

For Home shared display metadata, the operator can add an optional
absolute, independent private store to the existing host catalog JSON:

```json
{
  "homeCards": "C:\\ConfectoryLocal\\HomeCards"
}
```

The path must be separate from every selected project source, working
store, registered pack, export and provider store. The first explicit
card save creates the private store, not a project. Card names,
descriptions, true PNG icons (64 KiB, max 512×512) and favorite flags are
host-owned presentation metadata, independent of semantic project
names and source files. The shared store is bound to the exact catalog
identity, and refuses a mismatched/corrupt or stale revision; an existing
catalog change needs explicit migration (not silently reset). Only
unlocked authorized host projects may edit cards. Card refresh reads
the shared metadata. If `homeCards` is absent, the same controls use
personal browser-local presentation only, clearly labelled as such.
Sorting remains personal display state and has no project revision.
Actual native folder picker/reveal, catalog registration editing and
manual favorite drag ordering remain outstanding.

The managed resource panel's **text edit** and **restore prior text**
are explicit resource operations. A supported current verified text
asset (`.txt/.md/.csv/.json/.xml`, raw size up to 64 KiB) is edited in a
private local draft, not a project declaration. UTF-8 (with/without BOM)
and BOM-tagged UTF-16 LE/BE retain the original encoding, BOM and
established newline convention. A restore uses the exact saved earlier
bytes, not a normalized re-encoding. The server validates the stable
resource UUID, resource revision, content hash and command; a failed
stale request retains the text. The separate confirmed resource journal
retains old content and the exact latest inverse; it does not overwrite
the imported source or implicitly compile. Logical rename/move is
independent. A project package exports only its selected confirmed
resource snapshot, not a redefinition of old history. Current raw
copy/storage caps still apply; no automatic byte GC. PDF, DOCX/XLSX,
rich-format editing, default device I/O and arbitrary executable
documents are not part of this recovery.

### Register another local project folder in Home (host only)

The existing catalog and admitted stores are not edited or moved. Close the
old host only after preserving its local drafts; registration creates a new
catalog directory for the expanded project list, not a new project or an
overlay. The selected existing directory must contain its native
`project.cproj` and supported, locally owned declared inputs.

Windows PowerShell (native folder picker if SourceFolder is omitted):

```powershell
.\headless-core\Register-LocalHomeProject.ps1 -Catalog $catalog -NewStore $newStore -Id 'another' -Label 'Another project' -NewCatalogDirectory $newCatalogDirectory
```

The store and catalog output must each be fresh, disjoint directories with
existing safe parents. Enter the displayed exact review digest. Registration
does not open the project; launch the new catalog using
`Start-LocalEditor.ps1 -Catalog $newCatalog -ProjectId another`.
For Linux or an explicit Windows folder, use `-SourceFolder` with the host
PowerShell wrapper when available, or directly use the same portable .NET CLI:

```text
dotnet LocalWebProbe.dll --inspect-home-registration CATALOG SOURCE_FOLDER NEW_STORE ID LABEL NEW_CATALOG_DIRECTORY [--frame-runtime]
dotnet LocalWebProbe.dll --register-home-project CATALOG SOURCE_FOLDER NEW_STORE ID LABEL NEW_CATALOG_DIRECTORY EXACT_REVIEW [--frame-runtime]
```

For a game that already implements the cooperative FrameControl protocol,
pass `-FrameRuntime` to the wrapper or append `--frame-runtime` to both CLI
commands. This choice is bound to the registration review and defaults to
off. It enables interactive Run for this project only. Build and Run still
require their own explicit host approvals. See
[the creator integration test](../NativeAcceptance/CreatorJourney.cs).

The review binds the old catalog bytes, selected folder admission digest, ID,
label and output locations; registration rechecks it before publishing
`catalog.json`. Existing project sources, confirmed overlays and prior catalog
remain intact. Host catalog membership changes require a host restart; no
browser path or registration endpoint exists. Catalogs with provider/LAN
configuration are refused by this narrow local registration flow. When the
prior catalog has a host card ledger, the expanded catalog starts a new card
scope (old ledger is preserved, not migrated). Native Windows FolderBrowserDialog
must still be exercised on a real Windows host.

### Confirmed resource data in explicit Build/Run

The local project toolbar has a normally unchecked “확정 자료 포함” option.
For owner-only ordinary final-pack Build/Run, checking it captures all
confirmed managed resources at one exact resource revision, in addition to
the declaration revision. The console review binds both the detached snapshot
and its resource digest; approve exactly as for a normal explicit Build/Run.
The resulting native output includes the existing `web-resources.json`
manifest and `assets/<id>` copies (inert byte data, not executable files).
Later resource edits cannot alter an already reviewed or built snapshot.
Edits, Save, Undo and resource preview do not compile. This is independent
of runtime package Export and the automatic referenced-Rig-picture path.
No automatic arbitrary-resource code execution, browser upload of a build
path, creator-enrolled collaboration export, context/Stage invocation or
development-function DLL mode is enabled by this option.

### Local PDF / DOCX / XLSX resource editing

In a registered project's Home toolbar, open **자료**, choose a disposable
file and select **사본 보관**. Select the managed resource (not its original).
PDFs display the actual pinned local PDF.js canvas and page controls. For
supported DOCX/XLSX packages, **Office 값 편집** opens the original native
paragraph/cell value editor. **확정 저장** creates one exact resource-content
revision; **이전 텍스트 복원** restores the prior exact resource bytes. Opening,
typing, changing pages and cancelling the local draft do not write the
resource. An intervening confirmed change requires reloading; a stale draft
is not silently committed.

The current managed limit is 512 KiB per raw file and 4 MiB cumulative.
Word protected fields/complex structural edits and Excel formulas,
protected/merged/array-formula sheets and new cell structure are not
editable. Formula caches are invalidated and recalculation metadata is
updated; the editor does not execute formulas. Other Office archive
formats, active/signed/macros, external relationships and full desktop
Office rendering fidelity are not claimed. Original file contents and
the separate declaration revision remain unchanged.

### Native runtime resource handle and local Experiment A/B

When an explicit approved Build/Run or runtime Export includes managed
resources, the native output contains the old inert `web-resources.json`
plus `project-resources.json`. The latter binds the captured resource
revision, stable IDs, original import kind (document/image/mesh/file),
size and exact SHA-256. A display-name rename does not change the kind.
An explicitly registered project may import the existing
`Confectory.ProjectResources::Runtime(string,string,string)->string`
provider. Open, load by ID/hash/kind, read, release and close operate
only on the built artifact's owned bytes. See the pack README for the
bounded payloads; the provider does not decode media or confer execution
authority. It does not prevent retirement of an unreferenced editor
asset merely because an earlier independent output owns its copy.

For a supported registered direct typed Finder context function, open
the ordinary object's context function input popup, fill case A, choose
**Experiment A/B 입력**, fill case B and select **A/B 비교 실행 요청**.
The same selected object IDs, exact function/provider/signature and both
typed values appear in one host approval. The two calls use one explicitly
compiled native artifact in separate new local OS processes; each output
has its own A/B result. No comparison input is saved to the project, and
ordinary Save has no Review. The existing direct by-value context
contract applies. Consecutive explicit A/B requests in the same Home
session reuse an exact approved compiled artifact when the confirmed
revision, selected function/provider/objects, target and source approval
are unchanged. Every new pair requires host approval and runs in fresh
processes. Independent full game sessions, arbitrary source input and
nonlocal/creator-enrolled comparison access are not added by this bounded
local feature.

The optional authored `examples/physics-lab/experiment` demonstrates a
different kind of experiment: two independent native Physics2D worlds
with confirmed schema-backed CaseA/CaseB gravity/placement/radius/
restitution and synchronized logical frame control through the existing
RunSurface pack. It is a real native sample, not an editor physics
implementation or multiplayer. Select a disposable dependency-contained
copy with host FrameRuntime enabled, edit the two scene objects,
explicitly Build/Run and use Pause/Step/Resume. A running revision is
isolated from subsequent editor Save.

For a detached placement experiment, the host may additionally opt in
with a project entry's `experiment` settings. For the disposable sample
above, the settings are:

```json
{
  "objects": ["Example.PhysicsExperiment::CaseA", "Example.PhysicsExperiment::CaseB"],
  "fields": ["Gravity", "InitialX", "InitialY", "Radius", "Restitution"],
  "xField": "InitialX", "yField": "InitialY",
  "minX": 0.6, "maxX": 5.4, "minY": 1, "maxY": 3,
  "keys": ["ArrowLeft", "ArrowRight"]
}
```

The host explicitly selects and approves the source copy and native
FrameRuntime; `runtimeExportRoot` must also be configured to export.
Open the Home scene experiment panel, select the object for A/B, drag
placement or edit local typed values, add logical input frames, set the
bounded frame count and request Run. Approval covers the complete
normalized plan and exact confirmed revision. A plan JSON can be saved
locally and reopened only against its matching admitted basis. Export
produces the actual native runtime plus exact hashed plan; it does not
modify the project's confirmed data. The sample's input sequence is
predeclared logical input, not unrestricted live keyboard capture. The
source consumer chooses which object/values/keys are meaningful; the core
does not infer a game, arbitrary dependency closure or physics behavior.
Use `dotnet run --project headless-core/NativeAcceptance -c Release -- --section=scene-experiment`
for the complete disposable browser exercise.

Successive scene Runs on the exact same approved source revision, target
and resource basis use the same validated private native artifact; the
new plan is attached to a fresh runtime copy. No compiler runs for such a
reuse. A changed or incomplete artifact is refused. Export is a separately
approved cold native Build/export. Reuse is scoped to the current Home
session, not a permanent artifact service.

The scene Run includes a separate **A+B 공유 입력** panel when the actual
native runtime enables logical input. Focus that panel and press an
allowed key (or click its button). While paused, the key waits for the
next actual Step; both independent worlds consume it in that frame.
One pending input at a time is bounded and sequence checked; no global
key capture or automatic replay. Saved scene plans contain their
predeclared input list, not an automatic recording of live key pulses.

Set host-confirmed `experiment.collectDependencies:true` only when the
configured scene objects are independent optional local manifest
`always` roots. The native Planner omits the unselected optional roots,
retaining all other explicit roots and reachable dependencies. The
selected root set is in the exact Run approval and artifact reuse key.
This does not infer arbitrary authored C# references; a host must verify
the optional-root semantics before enabling it.

#### Host-approved native source package and empty managed pack

Prepared local launch catalogs now keep `sourceExportRoot` separate from
runtime `runtimeExportRoot`, source, store and resource/checkpoint
locations. **소스 패키지 내보내기** makes an owner-only Home job:
the exact confirmed project revision and asset revision are approved in
the host console, copied into an independent source-only native package,
and confirmed by the child receipt (`compiled=false`, exact resource
digest). No ordinary Save starts this job. Catalogs without a configured
source root do not expose the button. Restoring explicitly uses a fresh
directory and exact receipt digest; see the [launcher commands](../README.md#source-packages-fresh-reusable-packs-and-uiorder-hierarchy).
The host may choose one qualified, new, non-engine empty managed pack at
new-project preparation or in a **fresh restored copy**. This is not a
live rewrite of an existing admitted source tree or history, and does
not grant permission to previously registered external packs.

#### Live native empty managed pack registration

For the explicitly admitted local owner (non-enrolled Home), the Packs
panel shows the exact `inspect-managed-pack SLOT NAMESPACE REVISION`
command. The host console produces an exact single-use approval bound to
the slot, namespace and confirmed revision. `approve-managed-pack`
commits a single canonical owner record under the host-only project
target. It carries no browser-selected path, source or executable.
Duplicate/stale or browser-forged scope cannot grant a pack. The existing
journal and checkpoint replay rebuild ownership, reservation indexes and
the native typed registry before dependent declaration edits. In the
case of a durable-write/projection failure, an uncertain result requires
restart and confirmed-history inspection rather than reporting a
rejected no-op.

The confirmed owner list is applied in-place to available declaration
forms without submitting or replacing local drafts. Explicit Build and
native source/reusable export reconstruct the manifest in the isolated
source tree, before materializing the declarations owned by it. Ordinary
registration, data/body edits, and confirmation never compile or write
original source. Function ownership covers fixed primitive unbound C# and native
Blueprint creation under the explicitly selected owner. The ordinary
form continues to default to ProjectPack. Existing immutable imported-pack
registration/revocation and source package restore retain their
independent trust boundary. See the exact current managed authoring
profile below.


#### Managed native target graphs, additional providers and shared calls

A fresh explicit `--integrated --managed-packs=... --managed-authoring`
approval admits eligible same-owner inherited native implementations
through the existing ancestry proof as well as direct native bodies.
Previously confirmed narrower approvals replay without upgrading their
authority. Original pack files remain read-only.

For a newly authored managed primitive function with a common native
C# or Blueprint body and a public default, its implementation document
offers **Windows/Linux Blueprint** when the approved target exists and
the native slot is vacant. Enter the initial return-cell source and
Save; this registers the actual native target graph, not a second function.
Open its independent target scope to edit cells and connections. The
presence toggle removes the complete target declaration from explicit
Build; the retained scope is read-only except for restoring presence.
Undo restores the last confirmed node bodies and structure, not the
initial template. A C# body and a graph cannot claim the same target.
Canonical native calls in such newly authored graph variants contribute
a checked union of imports with the active common Blueprint. Captured
multi-variant implementations with unproved shared imports remain
restricted; arbitrary cross-owner inheritance is not admitted.

An explicitly created managed Module-scoped primitive function can
receive another same-owner C# provider through its function document's
additional provider form. Enter the new provider name and common body.
This creates only the implementation, preserving the existing exact
function ID and signature without a public default. Use the normal
Module default or object override editor to choose the confirmed provider.
Eligible Windows/Linux C# specialization uses the original exact target
contract. Provider deletion and arbitrary captured provider contract
authoring are not extended by this operation.

For newly authored, unbound managed C# functions whose complete native
call sites and authored bodies satisfy the existing closed-contract
proof, the function document exposes the connected contract editor.
Confirmed native root and managed calls, including retained inactive
new target graph calls, migrate exact named bindings in one receipt.
Existing code-body analysis and explicit added-argument requirements
remain in force. A function with any confirmed target specialization
(including retained, removed bodies) is not eligible for this
migration. Do not infer arbitrary C# or external ABI references.

These are ordinary human Saves: only target IDs/version metadata in
pre-approval notices, local draft conflict decisions, no self Review,
no original source read or compiler during Save. Explicit Build
reconstructs the exact selected target from confirmed receipts.
The focused native C# runner can exercise:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=managed-target-graph-creation
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=managed-additional-provider
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=managed-inherited-implementations
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=managed-shared-calls
```

#### Restored Home search, icon and listing/background lifecycle

The authenticated catalog's effective card title and description can
be searched locally, case-insensitively, in both available and recent
cards. The query is a browser-local presentation preference; no
request, source scan, listing modification or project Save is performed
by searching. Clearing it restores the same approved catalog.

Card settings retain existing exact small PNG receipts and additionally
accept the original symbol/emoji or local PNG/JPEG/WebP icon selection.
Larger/other admitted raster selections are decoded in the browser and
normalized to the original 128x128 static WebP profile, which the host
validates with the existing native RasterIcon contract. Icons are not
remote URLs or source paths. A single Unicode grapheme uses the native
glyph constraints. The explicit card Save and stale/duplicate revision
protocol remain separate from project data. The project header shows
the effective confirmed card label and icon.

**프로젝트 숨기기** returns to Home without closing the editor, its local
drafts or ongoing jobs. The hidden-project list refers to the same live
editor instances; it is not a server-side panel-open registry. Explicit
close still uses the established draft and job checks. Independently,
the confirmed **목록에서 제외** action changes only the card listing
projection, with a separate explicit confirmation and a reversible
listing restore. For durable host cards this uses the same exact
card revision; without configured host cards it is private browser
presentation state. Neither action deletes project files, removes the
host approval or terminates an existing session. Uncreated template
slots and locked projects cannot be excluded through the host card API.
This intentionally does not unregister an approved source path.

#### Optional rigid mesh and picture authoring in Home

The supported [RigMotion](../../packs/rig-motion/README.md) and
[RenderAuthoring](../../packs/render-authoring/README.md) pair still
works on its own. Finished PNGs can enter the picture editor without
a Rig. For rigid parts, the host's approved project must also register
the immutable [MeshAuthoring pack](../../packs/mesh-authoring/README.md)
and declare a direct dependency on version `0.1.0`. The host compares
the native declarations and implementation bytes at admission. An
editable provider, a different binding or missing pack does not enable
the tool. Use an owner session in local project Home.

1. In **프로젝트 자료**, choose the joint-local triangle OBJ and press
   **사본 보관**. The authoring subset accepts UTF-8 files up to 128 KiB
   with positions, triangles and comments. Other managed formats remain
   available as ordinary resources.
2. Open the Rig document. Expand **선택형 Mesh · 관절에 부착** under a
   front or side view. Click **확정 OBJ 목록** and choose the part and
   joint. Click **확정 미리보기**, then choose an Action, scrub or play.
   Each view has its own selection, time, camera and display mode. The
   controls read confirmed versions only. Refresh the list if the Rig
   changes. The selection lives in the local presentation.
3. Stop at a frame. **현재 포즈 맞춤** reframes the view if motion went
   outside its initial bounds. Compare the solid mesh, wireframe, bones,
   and combined overlay. **2D PNG 사본 준비** uses only the solid surface
   over transparent pixels at 320 by 220. An empty or clipped projection
   cannot be baked. **3D OBJ 사본 준비** uses the same sample's world
   positions and original triangle order independently of the camera.
4. Inspect the staged filename in the resource panel, then choose
   **사본 보관** or cancel. No preview or staging writes project data.
   A pending resource operation takes priority. Use the existing Render
   document's confirmed PNG list to assign the copy to a still or a
   KeyPose track and Save. Each output is a new independent asset.
   The source OBJ is not a dependency of the finished PNG.
5. Explicit Run still needs approval. The existing picture-only snapshot
   path takes referenced pictures. A project that needs the original mesh
   can explicitly include managed resources and call ProjectResources
   and MeshAuthoring in its own runtime implementation. Including all
   resources also includes any other managed assets.

The native end-to-end case is
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=rig-mesh-attachment`.
It uses a disposable real-format project, a locally created tetrahedral
part, and the existing rig-lab hierarchy. No account or model is involved.

### Persistent Part hierarchy

The [PartDocument example](../../packs/mesh-authoring/README.md#named-parts-and-part-layers)
adds one optional object to the approved native Rig and Render project.
Its initial parts list must be empty and the Rig ID must match. Bind the
managed resources after opening the project. The earlier attachment-only
pack still supports the temporary front and side attachment tools.

1. Open the Part object as the local Home owner. Choose **확정 OBJ와
   관절 목록** after the OBJ copies are confirmed.
2. Choose **새 Part**, give it a name, set its parent or **최상위**,
   select a joint and OBJ, and press **Part 추가**. To add a child,
   choose **새 Part** again and select its parent. The tree lists
   descendants below their parents. **이름·상위 변경** edits this tree.
   A parent with children cannot be removed.
3. Select a Part and layer. Use **관절·외형 교체** to swap equipment or
   bind it to a different joint. **레이어 추가** gives the same Part
   another independently bound appearance. These buttons change the
   browser draft. Ordinary Save confirms the whole document as one
   target. It checks hierarchy, joints, managed IDs, hashes and geometry.
   A referenced OBJ cannot be retired. A Rig edit that removes a bound
   joint is rejected. No joint or equipment binding is guessed.
4. Choose an Action and time and press **확정 포즈 · 세 방향과 3D**.
   The latest confirmed document supplies three 320 × 220 projections
   and one combined world-space mesh. A pending Part edit stays local.
   Click one PNG or OBJ button and inspect the proposed resource copy.
   Confirm or cancel it before staging another. A finished PNG can go
   directly into the existing picture workflow.
5. For an independent runtime using the original OBJ data, include
   managed resources explicitly and approve the Build/Run. The executable
   uses ProjectResources to load the referenced copies and calls the
   same pack's Assemble Function with the chosen RigMotion sample.

Run the disposable Home workflow from the repository root with
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=rig-part-hierarchy`.

### Promote a computed frame and prepare a Motion sequence

Use an editable **Rig** document. Choose the front or side preview, an
Action and an interior time. Stop playback and sample again if necessary.
Select the corresponding view beside **중간 프레임을 키로**, enter a new
KeyPose ID and press the button. The selected key now carries all joint
local transforms from the displayed native sample. Edit its transforms
in the same controls as any other key.

The editor subdivides the existing AnimationDelta using elapsed seconds
and the original cubic timing curve. It checks the split against the
native eased fraction. It rejects duplicate IDs, endpoints, intervals
under one millisecond, unsupported curve splits, stale Rig versions,
and motions with an exact KeyPose picture track that would need an
additional picture. It does not infer a replacement image. A pending
Rig draft must be saved or cancelled first.

* Promotion edits the local draft. Use ordinary Save to make the new
  key and both adjacent deltas a single confirmed Rig change. Preview
  continues to use the confirmed document.
* **직전 Rig 변경 되돌리기** stages the previous whole Rig document from
  the retained confirmed history. Inspect it and Save to confirm the
  inverse, or discard the draft. This requires current read and write
  permission, a matching current version and an isolated Rig change.
  Repeating it after saving the inverse stages the other version.

For an approved Part hierarchy, open its editor, load the OBJ and joint
list, and select an Action. Enter two to six increasing times in seconds,
for example `0, 0.35, 0.5, 1`, and select **확정 프레임 묶음과 3D**.
The frame list is local. If the revision changes between samples or a
time falls outside the motion, the editor discards the entire result.

Each orthographic view fits the complete sequence once. Its transparent
PNG strip contains 320 × 220 frames in time order, left to right.
**3D 재생** displays the corresponding world meshes at their selected
time offsets. Pause, scrub or rotate the view. Camera rotation changes
the projection only. A strip or the current static OBJ can be staged
for explicit resource confirmation. The strip contains pixels only.
Timing remains in the Motion and the chosen sample list. No external
animation container, custom clip format or new runtime loader is used.
Finished pictures still work directly without a Rig.

### Local project Helper cards and project chat

Use an enrolled project with the existing creator proof and explicit
`localSupervision` setting. Start the local Helper session. In the Helper
panel, hover a Helper and hover or focus a dot on the profile. A queued
assignment, running Worker and result awaiting verification use distinct
states. On a supervisor handoff the current controller has the dot. The
detail retains the original team. A disconnected team is marked as such.
Completed, cancelled and interrupted records stay in task history.

Choose a listed location to open the owner's existing field editor. This
uses the current authorized catalog and the same local drafts, including
parked edits. A recommendation and an open panel confer no assignment.
For a compound task, dependency entries are informational. For an actual
proposal choose **이 작업의 변경 검토** to inspect the result. This only
opens Review. Existing owner approval, peer conflict checks and confirmed
Save rules still apply. Direct human Save has no Worker review step.

In project chat the scope note distinguishes the host archive from
messages received during this connection. A full guest can see new
messages and download attachments from that session. Changing roles,
reconnecting or rejoining starts a fresh chat view. A scoped observer
has no project chat. No Helper profile or task stream is sent to guests.
This workflow uses the deterministic local provider only.

#### Main Helper · Augment decisions

In an explicitly enabled local project open the confirmed property scope
and reroll. Enter a reason on a card to **보류**, **기각** or **대체**.
For replacement, choose the other current proposal first. Assign the
alternative separately if desired. A held proposal stays selectable
while current. New rerolls still supersede the previous generated batch.
Use the individual ready Task's reason field and **시작 전 배정 취소**
to withdraw its assignment. Neither archive nor replacement cancels
any existing Task. Staged or implemented work requires its ordinary
review and impact workflow.

Expand **이 속성의 방향과 결정 이력** for six decisions at a time.
Older decisions and the latest page are available after reopening the same
project and property. Only reasons deliberately submitted with that action
are recorded. The panel reports the native verified implementation tags.
Narrative ideas cannot earn implementation tags. Assignment alone also
leaves the tags empty. No YogiBox, chat or automatic collection
is needed to record a decision.

#### Verify a local Augment implementation

1. Select a confirmed scalar in **범위 열기**. Choose **세 카드 다시 제안**.
   Check the exact value change on the variation and choose **Task 배정**.
2. On that same Task choose **로컬 Worker 변경안 만들기** and **로컬 결과 받기**.
   Use **상태 갱신** if the local fixture is still running.
3. Choose **변경 검토 / 확정 내역 확인**. Review the actual Worker result.
   Approval goes through the normal local and peer draft checks. A
   refusal leaves the proposal unconfirmed. No change is made to
   unrelated documents. Direct human Save remains direct.
4. After approval and confirmation choose **변경 검토 / 확정 내역 확인**
   again to read the confirmed revision. Choose **구현 검증**.
   The Main Helper must still have this scope open. The existing receipt,
   Worker identity and field version must match. This verifies just the
   claimed scalar change, without running project code or certifying a
   narrative goal. **검증 기록 다시 연결** retries a missing history record
   for a completed Task without dispatching or saving again.
5. Open **이 속성의 방향과 결정 이력**. A verified entry records the
   confirmed revision. Later edits to that field invalidate the displayed
   build tags. Even changing the value back does not restore the old
   receipt. The earlier decision stays in the same history.

The targeted browser check is
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=worker-scalar-proposal`.

#### Acceptance fixture for one assigned Blueprint cell

NativeAcceptance runs this fixture in an isolated owner session.
Only that test host enables the literal increment command. Production
Home has no increment action and rejects the command by default.
The deterministic provider can propose a one-step increment for a registered,
owned, synchronous common code cell whose signature is `() -> int` and whose
body is one supported integer literal return. The integer must fit before
and after the increment. No account or network provider is needed.

1. Open its Blueprint, select the cell in the scope picker and choose
   **확정 셀 확인**. Check the intent and signature, enter a reason and
   choose **이 셀만 Task 배정**. This creates a ready Task with no body.
   You can still cancel before dispatch.
2. The fixture dispatches the bounded increment against the exact
   confirmed source version and definition, then collects the result.
3. Choose **변경 검토 / 확정 내역 확인**. Compare both values for the
   named cell before approving. Peer conflicts use normal collaboration.
   A rebuttal retains the proposed edit for retry. Existing local changes
   are never replaced by the review. Human edits still save directly.
4. Once confirmed, reopen the receipt on the same Task. Choose
   **확정 셀 독립 컴파일 요청**. Inspect the Home console approval including
   the task, implementation, cell, hashes and revision. Use its exact
   approval command to compile that cell on the portable target.
   This does not run the project. If the project advances or the host is
   restarted before acceptance, request a fresh check. An edited cell
   or changed contract requires a new inspection and assignment.
5. After success, check the goal and choose **컴파일 확인 및 목표 달성 승인**
   to finish that same Task. The compiler evidence remains in WorkerTasks.
   Use the separate approved Run action for a behavioral test.

The bounded fixture cannot propose arbitrary C#, edits to other cells,
graph changes, generated nodes, target-specific or asynchronous bodies.
The general Worker Start action still cannot dispatch a node Task.
