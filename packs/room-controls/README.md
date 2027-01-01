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

## Execution location on an authenticated seat

The optional Lobby provider and the owned-seat-v1 policy on ControlBody
support cooperative calls between a host and a joined **separate Play**. The seat
belongs to one authenticated socket. A name, a button, a local host seat,
an editor login or an MCP grant cannot substitute for that socket.

A linked function declares one location. The ordinary, unmarked contract
stays local. The other three locations require explicit asynchronous,
value-only calculations. Pins and results are integers. Use matching builds
and target. The linker pins each signature, location, graph and selected
dependency bodies. The calling frame alone publishes the returned values.

* Server runs on the host when called by an authenticated participant.
* Client runs on the seat owner. A direct guest call runs there after a
  live lease check. A host call goes to the same seat over its existing
  connection.
* Remote runs on the opposite side of this pair.

Client and Remote require the owner-pull-v1 delivery policy. Offer nominates
a seat for the current open room. Only its authenticated connection can
receive a host request. Offering a different seat makes the implicit target
ambiguous for this entire opening, even after a disconnect. Close and reopen
the room to reset that binding. Each guest can still address the host from
its own seat. No caller can pass a destination identifier. The policy has
no replicated project objects, ownerless fallback, broadcast or shared
object writes. Each invited guest may call published host calculations.
Treat returned numbers as participant input, never as proof of permission.

A guest with incoming functions checks for one pending calculation over
the same ordered TLS stream every 100 ms. Both sides must have a matching
catalog of incoming contracts. Each delivery is bound to the channel and
its unique pull sequence. An outstanding host call expires after five
seconds. Closing, leaving or resuming never resends a call. Cancellation
discards late results and cannot retract work already executed. No new
listener is opened. Opening a room is still explicit.

The CLI fixture in tests/packs/fixtures/owned-seats exercises two authenticated
loopback connections and replay, wrong-channel and revocation handling. The
local-mcp-room and local-mcp-peers sections build and run authored graphs
in two independent Play processes.

An approved host can opt into [SessionFields](../session-fields/README.md)
to bind a Server calculation to a checked integer field of a live instance
before the participant joins. The host alone supplies the mapping. The
guest receives the change on the existing result contract. Client, Remote
and unbound Server calls retain their original behaviour.
