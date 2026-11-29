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

The general legacy entry signature `() -> int/void`, imports, Blueprint,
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
