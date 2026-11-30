# Local loaded-project web proof

This is a disposable loopback-only validation adapter, not the existing editor
or a production web service. It creates its own synthetic 400-object project;
it refuses a nonempty fixture directory. No arbitrary project path, build,
Run, source-body editing or deployment API is provided.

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
  No durable replay across server restart. Claims are principal-scoped and
  remain until release or restart (not production leases).
- External changes are not watched; the loaded view represents its accepted
  revision. Save retains core freshness checks; uncertainty blocks further
  writes/reads requiring a new startup. No production authentication, dynamic
  ACLs, cross-process coordination beyond existing core guarantees, TLS,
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
| Connect/bootstrap | 39.7 ms | 43.9 ms |
| Connect → first actual key input | 420.9 ms | 130.5 ms |
| Open click → first actual key input | 328.2 ms | 34.9 ms |
| Open click → all six ready | 558.3 ms | 22.3 ms |
| Save click → other context updated | 334.9 ms | 254.3 ms |
| Initial application payload | 3145 B | 1787 B |
| Repeat Save payload (both contexts) | 1544 B | 649 B |
| Initial server project opens / schema responses | 7 / 6 | 1 / 1 |

The server still performs three registry loads per accepted Save in this
fixture. These are not additional window-open requests. The test verifies
a deliberately delayed initial subscription, independent permission scopes,
claim contention, invalid/stale saves preserving input, unrelated bytes,
fresh browser reconnect, and independent disk reopen. The separate traced
correctness run observed zero compiler launches and project DLL opens.
The isolated supervisor reported zero remaining descendants.
