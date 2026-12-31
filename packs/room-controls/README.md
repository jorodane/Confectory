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
