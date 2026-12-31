# Optional local MultiPlay lab

The sample selects the existing MultiPlay loopback TCP provider and supplies
its own room callback. The authored project schema drives a simple finite
position update. Two independently connected native client sessions send
different logical inputs to the same room, disconnect and rejoin. Room state
belongs solely to the runtime process, not the editor's collaboration state
or confirmed source journal. No public listener, remote endpoint or
external service is involved.

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=runtime-multiplay
```

This exercise is two actual TCP sessions within one native executable; it
does not claim independent devices, Internet play, multiplayer discovery or
production network authentication.

## Dedicated local process exercise

Build the project for linux with Confectory.Cli and pass the resulting
Confectory.App.dll path to python3 tests/native/local_session_processes.py.
The driver launches that same game in separate host and client processes
with private redirected pipes. No editor, account or Internet connection
is needed. Without arguments the original in-process scenario runs.

The optional --local-host mode accepts an invitation lifetime in seconds
(default 300). It owns the room, initially closed. Use status, then open
with the returned version. Use close with the current version to end
participation without ending the host. The private controller also
accepts invite, renew, revoke and stop. Only open rooms issue invitations. Each
--local-client accepts join, input, leave and stop. Join returns the next
private reconnect endpoint. Supply it only over a trusted channel. The
host and clients exchange gameplay messages through loopback TCP, not
through the driver's pipes. The sample's RoomBody owns position updates.
A mutation returns a revision and the one changed position. An explicit
observe returns the authoritative snapshot including online count. Restarting
the host creates a different room. No game state is persisted here.

## Dedicated room with restart

The separate durable.cpack entry imports SessionCheckpoint and binds four
FileStream implementations. It is a headless process harness, not a GUI
launcher. Build it with the .NET target, copy the output alone, and run
tests/native/durable_session_processes.py with the absolute path of its
Confectory.App.dll. This Linux test uses Python, dotnet and openssl for
temporary private certificates. No editor host is needed.

The --local-host control pipe accepts the private host configuration on
its first line. After opening the room the host's route operation returns fresh public loopback
coordinates, session scope and pin. To rejoin after restart, send the
previous continuation as endpoint and the new public route as route to
the client's join operation. Keep the new continuation for the next use.
The game handler validates its own snapshot version, step size, revision
and positions. Online membership is reconstructed from live connections.
A host owns one room per process in this lab. The default project.cpack
continues to use ephemeral sessions without a storage dependency.

For the host-managed variant use tests/native/anchored_session_processes.py
with the same separated executable on Linux. The test provisions independent
private directories and uses the real storage transaction locks to interrupt
the dedicated process on each side of game publication. No network access
outside the IPv4 loopback is used.
