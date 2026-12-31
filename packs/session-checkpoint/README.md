# Optional local dedicated session checkpoint

OpenDurable(room, inviteSeconds, options) returns the same private host
handle and public route pair as MultiPlay.OpenSession. The adapter supplies
storage and server authentication for the shared session authority. Listener,
lease rotation, expiry and admission stay in MultiPlay. The editor continues
to own its separate member credentials, permissions and project journal.

Use a fresh application room handle for each attempt. Handle receives
snapshot and restore only from the host under room serialization, with
an empty participant. Return a bounded, stable snapshot string and accept
restore only into a fresh game instance, returning "restored" after validation.
Join and message must either reject without changing state or complete
a mutation. Leave only releases ephemeral presence. All persisted game
changes must flow through this adapter. Timers and out-of-band side effects
are outside this contract. Snapshot the complete application data needed
to reconstruct this small room. Never serialize editor, socket or operator state.

## Operator boundary

Use the existing RuntimeCheckpoint root and project identity in a private,
local owner-only directory. The checkpoint and .owner sidecar require a
filesystem with exclusive opens and atomic replacement. Do not share a
writable directory with another principal. The persistent file is authenticated
but not encrypted. Do not put secrets in game data. Options is a private
JSON string with these fields.

* slot and contract select the existing runtime slot and application version.
* expected is "missing" only for explicit creation. For recovery supply
  the exact SHA-256 (lowercase hex) of the last confirmed slot bytes. Keep an
  independent trusted cursor via MultiPlay.CheckpointCursor(server) to detect replay of an older valid file. Reading
  the digest from the same untrusted disk cannot detect a full rollback.
* storageKey is a separately provisioned 32-byte random secret in hex.
* certificate and privateKey are matching current, operator-provided PEMs.
* resumeSeconds is a positive int. Each attach or successful rotation sets
  an absolute UTC deadline. A running connection stays live. After the
  deadline it cannot resume. The server depends on a trustworthy clock.

Acquire one exclusive slot lease and re-read under that lease before opening.
The authenticated image binds the project, slot, format, certificate digest,
generation, random session identity, lifetime, verifier list, retired IDs and
game snapshot. Connections restore offline. Outstanding invites expire at
shutdown. A revoked or expired member's ID remains reserved. Another server
identity cannot load the image. Restarting requires the same keys and policy.
Storage capacity follows the existing RuntimeCheckpoint encoded size limits.
An uncertain save fences the listener. Reopen from a verified image with a
fresh game instance. A lost reply can mean the action already committed or a
proof rotated. Never automatically replay a mutation or recover a spent proof.

## Transport

IPv4 loopback is the default. Hand over each private invitation through
a trusted confidential channel. The client authenticates the exact pinned
server certificate and checks its lifetime before sending the membership
proof over TLS 1.2 or 1.3. No public PKI, external revocation lookup, LAN
discovery, account service or client certificates are required by this
profile. The participant proves possession of a scoped bearer credential.
This is not proof of a person's real identity. A copied current secret or
compromised invitation channel is outside the threat model. Rebind accepts
only the existing scope and pin and changes only the selected port and
ephemeral room handle. A new session cannot import another session's ticket.
Existing non-durable local profiles retain their trusted-process transport.
## Host-managed latest generation

Keep the existing expected-only path for applications with an operator
that already supplies an independently maintained exact digest. A separate
anchored-1 contract is available for small local dedicated rooms. It cannot
be opened by supplying the hash of a game file to the old adapter.

The host provisions a second private directory in
CONFECTORY_SESSION_ANCHOR_ROOT outside the runtime checkpoint tree and a
different 32-byte random anchorKey in hex through the private operator
channel. Only the server needs these. Use anchorMode "create" once for
an empty pair and "open" thereafter. An optional expected parameter
further requires an exact match against a separate trusted image digest.
Losing either key or the trusted record requires independent recovery.
The host never enrolls an existing image by hashing it on startup.

The host serializes access with exclusive sidecars in both directories.
RuntimeCheckpoint.plan computes the precise next generation and byte
digest using the same bounded serializer as write, without mutating data.
The signed host record contains the current storage generation, digest
and at most one pending digest. The game revision is opaque application
data. A reconnect can advance storage without advancing gameplay.

1. Replace the verified host record with the authenticated old and planned
   digests, using compare-and-swap on the prior host bytes.
2. Replace the old game image with the approved next image through the
   existing runtime checkpoint CAS. Verify the exact published digest.
3. Commit the new host generation and clear pending before acknowledging.
   A write conflict fences the room. Do not replay an unacknowledged input.

After process loss, validate the host MAC, project, slot, contract,
certificate, policy and keys. Accept only the current image or that exact
pending successor. Validate the application snapshot before finalizing a
transition. An interrupted first create with no image and a valid generation
zero intent can retry initialization. Any other missing or inconsistent
record fails closed. No console commands or host paths enter gameplay.

Assumes host-controlled directories with exclusive file opens and atomic
replacement, and trusted application code. A second directory on the same
device is not an independent anti-rollback authority. Replaying both old
valid files together requires an independently maintained external cursor
or trusted monotonic store to detect. Whole-device failure, power-loss
durability and untrusted code running as the operator are outside this
local process restart contract.

## Enrolling a pinned private IPv4 endpoint

A deployment may supply a canonical address in the private OpenDurable
options. For a non-loopback address the host must independently set
CONFECTORY_MULTIPLAY_BIND to that exact IP. The client operator selects
CONFECTORY_MULTIPLAY_HOST and CONFECTORY_MULTIPLAY_CLIENT_BIND before
Connect. The latter must be a local address on the same subnet as the
selected host. Each endpoint must be a unicast IPv4 literal in 10/8,
172.16/12 or 192.168/16. The local interface must be active with exactly
one matching assignment and a nonzero mask. No wildcard, name lookup,
port forwarding, network discovery or internet fallback is provided.

The server must present a current certificate with a matching IP SAN and
a private key. The client verifies the exact leaf pin from a trusted
invitation and validates the IP and lifetime before sending a proof.
Only an original pinned 127.0.0.1 game can still accept a localhost leaf
without SAN. The origin IP is fixed on rebind. The stored slot and host
anchor authenticate that deployment address even with multi-IP leaves.
Keep a separate slot for each deployment. Do not change a working slot's
IP or pin in place. No client account, user verification or safe secret
delivery channel is implied. Never put a credential into a Widget field,
an editor journal, a public event, a log or a project's source assets.
