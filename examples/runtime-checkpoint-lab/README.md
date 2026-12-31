# Native Stage and runtime checkpoint lab

A local optional example with two independent Stage owners. It reads a
previous application scalar from the explicit RuntimeCheckpoint slot,
creates fresh owners, advances the existing Stage schedule, performs a
stop-prior transition, re-enters with a new epoch and preserves the
actual model value, then explicitly saves that scalar at a stable
boundary. A new native process restores the data without restoring old
handles. The other Stage remains independent.

The example requires an explicit local Home project slot with
`runtimeCheckpointRoot` pointing to an existing independent local data
directory controlled by the host. The host binds the exact project
slot/source/store/storage identity to that capability, not a browser
path. Copy a dependency-contained sample and explicitly admit its exact
source; this example never needs a real user project.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=runtime-checkpoint
```

The test runs genuine native Build/Run and restarts Home, proving
persistent data and independent editor Save. No implicit save or restore
of arbitrary runtime resources is promised.
