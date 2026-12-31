# Android export

Current exporter resolves the actual ProjectPack entry into `Generated/PackEntry.cs` and uses one target-owned generic Activity. It does not select a host by product namespace or generate a business-model alias facade. See [generic host and final API36 evidence](../../docs/ANDROID_GENERIC_HOST.md) and [Windows export/sign instructions](../../docs/ANDROID_WINDOWS_EXPORT.md).

```sh
dotnet build Confectory.sln -c Release
dotnet targets/android-export/bin/Release/net10.0/Confectory.AndroidExport.dll examples/editor-home/project.cpack /absolute/new/export-directory
python3 tests/android/compile_api.py /absolute/new/export-directory /workspace/toolchains/dotnet-10.0.401
```

Append `--package` for unsigned packaging using the installed Android SDK/JDK. Output must be a new directory. The direct C# API probe verifies generated source against installed API36 references; it does not package or run the app. APK/AAB compilation, unsigned alignment/manifest inspection, signing and device execution remain distinct gates. Android provides one Activity surface; desktop multiwindow behavior is not implied.

Historical sample-specific Activity templates were removed after generic-host acceptance. The managed AndroidPreparation test remains an auxiliary lifecycle/body-selection/locality probe; actual product acceptance uses the unchanged EditorHome entry.

## Multiple approved ProjectPacks in one Android app

Use Home's **Android Source Export** separately for each trusted project.
Approve the exact confirmed revision on the host. Keep the artifact directory
and the corresponding `digest` from that job's `HOME_RESULT`. The digest
pins the host receipt and its file hashes. It is not a signature. Never
substitute a checksum supplied by an untrusted directory or a remote party.

```sh
dotnet build targets/android-export -c Release
dotnet targets/android-export/bin/Release/net10.0/Confectory.AndroidExport.dll \
  --bundle NEW_DIRECTORY FIRST_EXPORT FIRST_HOME_DIGEST SECOND_EXPORT SECOND_HOME_DIGEST --package
```

Omit `--package` to generate the combined host source without an Android
workload. Use a fresh output directory in a trusted build workspace. Packaging
uses the existing unsigned APK path. The current profile supports 2–16 distinct
ProjectPack namespaces, one revision each, standard Home Android settings,
and at most 256 MiB of approved files in total.
Identically named managed dependencies must be byte-identical. Conflicts
require rebuilding the exports against the same dependency. Unlisted files
and incoming MSBuild projects do not participate in the build.

Home captures a separate confirmed resource revision for each ProjectPack.
For this Android profile it exports only linked native RenderDefinitionDocument
pictures and track frames (PNG) and PartDocument layer meshes (OBJ). The
host matches IDs and hashes against the confirmed editor references and
managed bytes. A typed resource used only through a string in source,
an unrelated upload or a draft does not establish such a link. Other
resource forms need an explicit reference contract before use here.

Each Home receipt covers `ProjectData/project-resources.json` and the
selected `ProjectData/assets/<id>` bytes. The bundler checks this exact
set against the linked declarations, kinds, sizes, hashes and resource
revision before embedding the index and files inside each binding assembly.
Repeated references share one payload within that project. Identical IDs
in two projects resolve independently. The runtime uses the selected
entry assembly through Confectory.ProjectResources, without any editor
folder or device file lookup. Earlier empty revision-zero exports still
work when the linked graph requires no assets.

The launcher lists the compiled namespace, entry and revision. Selecting a row
starts its private Activity. Android Back returns to the list. Each route
has a fixed binding assembly with its own public linkage resource, an
app-private process and a receipt-specific working directory. These share
the application's Android UID and provide no security boundary for untrusted
code. Changes to membership or revisions require another host build.
Document import and Intent extras cannot register or select executables.
The generated `bundle-projects.json` is an audit record. The launcher uses
only the compiled table.

Run `dotnet run --project headless-core/NativeAcceptance -c Release -- --section=android-source-export`
for the Chromium Home workflow and managed dispatch checks. This test
requires no Android SDK and does not attest to Android UI or device behavior.
