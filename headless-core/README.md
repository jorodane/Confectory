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
