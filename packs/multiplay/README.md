# Optional MultiPlay

Public Policy selects bounded loopback TCP/local-star topology, client/frame/time limits; Handle is a replaceable public room callback. Core and RuntimeBase have no networking dependency. OpenServer returns separate server ownership and an opaque endpoint; Connect establishes real TCP client sessions. Four-byte bounded UTF-8 frames, explicit join/leave and request serialization preserve connection state. Extra Views from the same participant do not create a new editing candidate in the collaboration policy.

OpenServer and OpenSession accept only IPv4 loopback. No internet listener, account, firewall, manifest permission or security settings are changed. Endpoint nonce is an ephemeral local routing capability, not a remote identity/authentication framework. Trusted local callers retain host permissions. The default profiles use local TCP. The optional RoomControls host adds pinned TLS on a second loopback address. Neither offers arbitrary P2P, internet discovery or host migration.

Disconnect releases one connection; draft/editor/participant ownership belongs to the composing pack. CloseServer cancels listener/connections and waits boundedly for owned workers. Policy/handler errors do not delete source or saves. Complete Android managed compilation is distinct from Android app permissions/native socket execution, which are unverified.

# Local session admission

Use OpenSession(room, inviteSeconds) for invitations. The local owner retains
result[0]. This opaque host handle is never a network credential. result[1]
is initial routing metadata with port zero. No socket is listening until
the host reads Admission(server, "status", "") and calls Admission(server,
"open", version). Use the returned route and version. The version changes
on each successful transition. Admission(server, "close", version)
stops admission and the listener, withdraws all tickets, invalidates
continuations, detaches the clients and retains the host and game state.
After another explicit open use Admission(server, "renew", participant)
to issue a fresh one-use invitation for a suspended game identity only
after identifying that participant. Treat it as a private credential.
Neither a new Invite nor renew may reuse a revoked identity. CloseServer
remains the separate final shutdown operation. A durable server process
restart also starts closed. After the operator opens it, an unexpired
continuation from before shutdown can be rebound only if it was not
invalidated by a room close or revocation.

Invite(server, participant) returns a private endpoint
for exactly that identity. The authority generates 192 random bits for each
ticket, consumes it once and measures its 1–300 second deadline with the
monotonic clock. Keep endpoints out of logs, command arguments and project data.

Connect(endpoint, participant) uses the existing loopback transport. Keep
Continuation(client) private before calling Disconnect. After the host observes
leave or socket loss, pass that endpoint to Connect with the same participant.
Successful reconnection replaces the proof. It cannot evict a live game peer.
A transport error is not a retry instruction. If a join reply is lost there
is no proof recovery or replay of an unacknowledged action. The host may revoke
the identity. The room pack decides how to reconcile confirmed gameplay state.

Revoke(server, participant) withdraws a pending ticket or fences a member
and shuts down its active connection. A revoked member ID is retired for the
room lifetime to avoid assigning their state to another invitee. The local
game profile reserves up to Policy.maxClients identities (including active,
disconnected and retired members plus outstanding invitations). A disconnected
member keeps one seat until host shutdown. CloseServer ends the listener,
releases sockets and waits for the owned workers. The TCP provider accepts
only IPv4 loopback. It is for trusted local processes. There is no encryption,
public endpoint, discovery or host transfer.

OpenSession.csbody is compiled into the MultiPlay pack and linked directly
into the editor host. The shared code owns tickets, participant/lease bindings,
connection generations and invalidation. Room control stays behind the host
handle. The editor authenticates a durable member first, then attaches
each view separately. A reconnect presenting that member's active generation
fences just that view. The editor retains its own 40-second idle rule, 300-second
invites, roster and view caps, scope, owner, approval and confirmed journal.
A host process never gains project ownership by running this transport.

OpenServer is retained only for existing trusted local rooms with the old
routing nonce and no principal authentication. Its connections and new
invitation-only rooms use separate listeners and cannot downgrade each other.
The game handler receives only admitted participant IDs, operations and
their payloads. No editor token or game position crosses that boundary.

## Persistent rooms

The optional Confectory.SessionCheckpoint pack installs the storage and
pinned TLS adapter for a dedicated local room. OpenSession and OpenServer
alone remain ephemeral. Use CheckpointCursor on the private server handle
to retain the latest confirmed digest outside the slot. Use Rebind before
Connect when refreshing a durable continuation after restart. See
../session-checkpoint/README.md for scope, credential and failure semantics.

## Endpoint policy

Endpoint is also compiled into the editor participant transport. Both use
the same canonical IP, directly connected peer and server certificate
rules. The active editor host decides when to admit guests. Its TLS
listener may return a rejection while the room is closed. Editor identity,
approval and local owner access stay with the project. The optional game
checkpoint adapter binds a TCP listener only on explicit admission.
Its opt-in private transport also requires Policy.optInTransport set to
private-ipv4-tls. See the checkpoint pack for enrollment.


## Pending admission

Admission(server, "pending", seat) returns pending or absent, without
returning a credential. Admission(server, "withdraw", seat) returns
withdrawn or absent and affects only a pending invitation. Revocation
of an admitted identity remains a distinct operation. Neither operation
grants a client the host handle.
