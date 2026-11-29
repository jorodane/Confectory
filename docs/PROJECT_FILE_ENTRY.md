# Pack capability and desktop project file entry

New projects created by ProjectManager use `project.cproj`. The contents remain a ProjectPack (`project Namespace version "…" { … }`); this is a filename convention, not a new project model. Existing `.cpack` ProjectPacks and user paths continue to work. Plain packs remain `.cpack`; `.cproject` is not the selected extension. No existing user projects are renamed.

Each repository-owned pack/project now declares `standalone true;` or `standalone false;`. Declaration does not guarantee execution on every target/host. Legacy omission remains readable: an existing ProjectPack with an entry defaults true, a plain pack defaults false. `standalone false` never prohibits opening/editing. A true plain pack still needs ProjectPack composition to supply entry/target/registry. Explicit Run in CLI, ProjectExecutionHost and authoring preview rejects unsupported independent execution before building.

The target-owned inspector reports declaration, effective capability, entry, declared targets, current host and conservative host eligibility separately:
```sh
dotnet targets/desktop-entry/bin/Release/net10.0/Confectory.DesktopEntry.dll inspect /absolute/project.cproj linux
```
A metadata-eligible result is `requires-explicit-build-and-runtime-verification`, not a claim of tool/native/runtime readiness. Unknown/custom targets need their own host validation. Explicit build and execution remain the final checks.

## Open a file

Build the installed checkout with `dotnet build Confectory.sln -c Release`, then:
```sh
dotnet targets/desktop-entry/bin/Release/net10.0/Confectory.DesktopEntry.dll open "/absolute/한글 공백/project.cproj" --repository /absolute/trusted/Confectory
```
For a Windows source checkout, use the root `Confectory.bat "C:\folder\project.cproj"` command from the [Windows launcher guide](WINDOWS_LAUNCHER.md). The root launcher calls `scripts/windows/launcher.ps1 -Action editor`, builds the trusted checkout with the .NET 10 SDK, checks the Release tool outputs and passes the project path to DesktopEntry as a separate argument. The embedded editor also requires .NET Desktop Runtime 10.0 and Microsoft Edge WebView2 Runtime. The internal `open-project-windows.bat` remains a compatibility route with missing-output repair. The trusted installed Entry/Home ProjectPack is the cold-start composition. The incoming file is read as bounded metadata only; its registry/build tools/scripts/bodies are not loaded or executed. File open does not request Play/Run.

An existing engine using ProjectEntry under the same installation scope consumes the request. Entry/Home acknowledges same-file requests without replacing its native text buffer/focus. Another active project, pending job/picker or creation form causes refusal; explicitly Leave first. Existing Leave stores its local draft and stops only its owned execution. The two-window engine similarly protects view0/current authoring work and treats a closed, clean context as available. View1 remains independent. Opening a plain library exposes its metadata/owned source to existing SchemaEditing/EditWorkspace contracts; Run is unavailable. Library validation is owned syntax/identity validation, not complete provider linking or C# compilation.

Cold starts serialize under a launch lease. A supervisor drains trusted engine output into the private inbox `engine.log`, permitting the file-open client to exit while the engine remains running. A PID/start-time marker prevents duplicate startup after a timeout; engine startup failure is surfaced with the log path. Connection timeout, unreachable existing owner, lost acknowledgment and project refusal have distinct failures. A request caller must not interpret uncertain delivery as permission to replace current work. Startup waits at most240seconds; one IPC connection waits30seconds, client acknowledgment15seconds. No process replacement or tool installation is attempted.

## Windows acceptance for an existing file outside Recent

Use a disposable synthetic project with a known saved property value and a working Run entry. Copy the entire project to a new local directory named `한글 공백`. Keep its relative dependencies intact. Close the test editor and use a fresh, isolated profile so the copied project has never appeared in Recent. From Windows CMD, substitute the actual disposable directory in these commands.

```bat
set "CONFECTORY_HOME_STORAGE=C:\Confectory Acceptance\profile"
set "CONFECTORY_ENTRY_STORAGE=%CONFECTORY_HOME_STORAGE%"
set "CONFECTORY_MCP_DIRECTORY=C:\Confectory Acceptance\instances"
"C:\Confectory\Confectory.bat" "C:\Confectory Acceptance\한글 공백\project.cproj"
```

Verify that the embedded editor opens the copied project directly without selecting a Recent card. Open the object's properties and compare the displayed value with the known saved value before clicking Run. Confirm that opening the project left its sources unchanged and did not start project execution. Then click Run explicitly and record the expected result and exit code separately. Record the exact step and launcher diagnostic if the path, load, or value check fails. This acceptance requires native Windows execution.

## Windows association installation

On Windows, after the build, run `scripts/windows/internal/register-project-files-windows.bat`. It **only generates** `.confectory/Confectory.cproj.reg` in the installed checkout. Review the file, then import it yourself if desired and select Confectory in Windows Open With/Default Apps. The file uses per-user `HKCU\Software\Classes`, `.cproj`, `OpenWithProgids` and a ProgID invoking the stable source launcher through the Windows system cmd.exe (`/d /v:off /s /c`, fully quoted launcher and `"%1"`). It therefore reaches the output check/repair even if the disposable entry DLL is later removed. It does not force Windows UserChoice or register legacy `.cpack`. Keep that installation at its registered location; regenerate after moving it. Removing association/settings is an explicit user operation. This task did not import a registry file or alter this PC's associations.

Actual Windows double-click, registry import, elevation interoperability, native focus/DPI/IME and runtime checks require Windows and remain unrun here. Registration string/quoting tests and managed Windows target builds are separate evidence.

Linux supports the same CLI and actual same-user pipe/GUI forwarding. An XDG `.desktop`/MIME install is not implemented or applied in this slice; use the command above. Android needs app-owned Activity intent delivery, persisted/granted content URI access, surface/lifecycle/touch/native text providers and an Android toolchain. No desktop named-pipe/window/registry equivalence is claimed. adb, sdkmanager and javac are absent locally; no SDK install, APK build or Android runtime test was performed.

## Verification and handoff

See the increment ledger in `UI_ORDER_NATIVE_INTEGRATION.md` for commands, actual results and independent structural gates. Continue with actual Windows association/native acceptance and Android intent/storage/surface adapters while preserving optional platform checks as asynchronous feedback. Main merge, forced push and deployment remain outside this branch publication authorization. No binaries, images, registry outputs, secrets or raw runtime/chat logs belong in Git.

Registration follows [Microsoft file type/ProgID and per-user registration guidance](https://learn.microsoft.com/en-us/windows/win32/shell/fa-file-types). The generator creates registration data only; actual Windows Shell refresh/Default Apps behavior is an outstanding Windows acceptance check.

## Recover a missing DesktopEntry DLL

The .NET message naming `dotnet-C:\Confectory\targets\desktop-entry\bin\Release\net10.0\Confectory.DesktopEntry.dll` can be the normal missing-DLL/command diagnostic. It does not establish that a space was omitted. A source checkout contains no committed DLLs. The solution includes DesktopEntry in both configurations; the launchers require the Release/net10.0 output selected by Directory.Build.props. The earlier launcher invoked that path without checking/building it, which allowed this failure.

Use the complete current checkout. The root launcher builds the trusted solution before invoking DesktopEntry. A failed build, missing source or SDK, or custom output/framework override can prevent the default installed outputs from being available. Check the original build diagnostics. The launcher does not install an SDK or runtime.

To diagnose the default outputs separately, build the solution in Release and run `scripts\windows\verification\verify-desktop-entry-windows.bat`. It checks six executable tool DLL/deps/runtimeconfig triplets, Core copies for five consumers, and the authoring Roslyn library pair.

Previously imported registration files still point directly at the DLL; this task does not alter them. Rebuilding restores that existing path. To opt into the new repairable launcher route, generate/review a new registration file with scripts/windows/internal/register-project-files-windows.bat and import/select it yourself. Registry import, Windows Shell execution/refresh, actual CMD parsing and native Windows execution remain explicit Windows acceptance checks. The source launcher CMD quoting follows [Microsoft cmd documentation](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/cmd).
