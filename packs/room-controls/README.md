# Room controls in independent Play

Select Confectory.RoomControls and Confectory.MultiPlay 0.1.0, then provide
MultiPlay::Handle with your game implementation or the optional Lobby
presence handler. Bind the functions below to ordinary Widget actions and
their integer results to screen states. Use one explicit room name and
the intended seat (each up to 64 UTF-16 code units).

* Toggle(room) opens a closed room (1) or closes it (0). A new host
  listens only on 127.0.0.2 using its own transient TLS certificate.
* Offer(room, participant) issues a five-minute single-use invitation (2).
  After close and reopen the host can renew a suspended seat. The Play
  participant dialog offers copy and withdrawal for the latest seat.
* Accept(room, participant) consumes an in-process offer for that seat (3).
  In a fresh independent Play, invoke Accept before Toggle to choose guest
  mode. Open participant management, paste the private invitation and
  press Enter. The dialog also handles disconnect and resume. Invoke
  Accept again to read the local result of the last operation (4 awaiting
  participation, 5 in progress, 3 joined). A negative value means refused.
  This status is not a remote heartbeat. A stale continuation fails on
  reconnect. Joining and leaving another process run off the frame loop.

The host and guest run in separate trusted game processes. One process
has one role. Restart Play to switch roles. Game rules and game state
belong to the Handle provider. RoomControls supplies presence, not state
replication. The optional private transfer dialog uses the authenticated
desktop Play frame channel. It is unavailable in a plain terminal runner.
No credential is a Widget state or a normal frame property. Send the
invitation only to the intended recipient and clear the clipboard after
use. Clipboard history and other local software are outside the process
boundary. An invitation authenticates the server relative to a trusted
out-of-band delivery. It is not proof of who sent the invitation.

Closing a room stops admission, withdraws pending invitations, drops
clients and invalidates their continuations. Game state survives until the
host exits. For persistence or separately provisioned private transport
use SessionCheckpoint and MultiPlay directly.

## Owner to server calculations

The optional Lobby provider and the owned-seat-v1 policy on ControlBody
support a cooperative server call from a joined **separate Play**. The seat
belongs to one authenticated socket. A name, a button, a local host seat,
an editor login or an MCP grant cannot substitute for that socket.

Only an explicit server execution contract on a linked project function
publishes a dispatch entry. The linker pins the target, typed contract, graph
and selected dependency bodies. Use the same build on both peers. The sender
passes only integer arguments. The host supplies the function body and returns
the integer result and named outputs on that connection. Each invited seat can
call all such published calculations. Do not use them to expose secrets.
There is no project object, storage path or recipient parameter. The normal
frame owner applies the result to its own states.

Each connection has a fresh channel and strictly ordered requests. Revocation
and close use the normal MultiPlay lease checks. Cancellation can discard an
issued result but cannot retract a calculation already executed by the host.
There is no automatic retry or local fallback. The host does not push calls
to clients, replicate objects or broadcast. Opening a room is still explicit.

The CLI fixture in tests/packs/fixtures/owned-seats exercises two authenticated
loopback connections and replay, wrong-channel and revocation handling. The
local-mcp-room acceptance section builds and runs the actual authored graph.
