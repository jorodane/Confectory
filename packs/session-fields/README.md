# SessionFields

An optional native host pack that connects an existing live ObjectModel
field to an authored Server calculation in an invitation-only RoomControls
game. Both sides use the same approved Server declaration and target.
The guest can use the ordinary action, frame and result pins.

1. Link ObjectModel, MultiPlay, RoomControls with Lobby, and SessionFields.
   Author a Server function from approved value calculations. Its input
   must include the expected value of the field. Pick a named output or
   `$return` for the new value.
2. The game host opens the room and issues an Offer. Before sharing the
   invitation, call Bind with the room, reserved participant, linked function
   ID, input and output names, live instance, nominal owner, field ID and
   exact field hash. Check the returned bool. On refusal or an invalid
   ObjectModel contract, withhold and withdraw the offer. The project pack
   is responsible for choosing a field it owns and may write.
3. The participant joins via the ordinary private invitation. Pass the
   expected value on the bound input. The host checks the authenticated
   seat and compares the expected value to its field before executing.
   It commits the selected output with an atomic compare-and-exchange.
   On mismatch the call fails. Do not retry a lost acknowledgement.
4. The requesting caller receives the ordinary declared results. A changed
   field carries a revision and an index into those results. Equal values
   produce no delta. No other instance data, local field names or object
   handles travel with the result. The project decides how to present it.

Only initialized v2 single int fields with a checked RefCell qualify.
A trusted native pack supplies the actual instance. No editor grant, wire
parameter or user-supplied object ID can create this capability. An instance
cannot be shared between seats. Bind at most one field per seat and route
and use each cell only once. While a route has field grants, other seats
cannot invoke it. Use side-effect-free computations. A local write during
calculation can cause a commit to fail. Comparing a value cannot detect
changes that restore the same value before the comparison.

The seat is frozen on admission. Disconnect preserves the assignment
for authenticated resume with a new channel. Withdrawal discards a pending
assignment. Revocation invalidates the seat. To assign the instance to
another seat, close the room, reopen it and explicitly grant a fresh offer.
There is no live handoff, automatic catch-up, persistence or multicast.
Room close clears bindings while the game retains its own instances.
The field revision orders changed replies within this host lifetime.
Project Save, collaboration history, editor ownership and private drafts
are independent. The owner-only result is not a broadcast of shared state.

The native fixture in tests/packs/fixtures/owned-seats checks isolation and
named outputs. NativeAcceptance local-mcp-fields uses the test project's
seat-unit pack and the regular function document and private Play windows.
