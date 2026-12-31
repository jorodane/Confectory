# Optional Augment

Chief-only proposal management, not a runtime/game prerequisite. Open borrows a matching WorkerTasks project/chief session and EditWorkspace; it owns only bounded augmentation history and generation jobs. Context and Authorize("augment") enforce the existing chief-executor contract. Ordinary Helpers/Workers do not receive augmentation powers. Local actor strings/handles are trusted application identities, not internet authentication.

Reroll yields exactly three validated cards via an explicitly selected Provider(generate/cancel). Empty direction is ordinary reroll; a natural-language direction changes the request, without a complex settings panel. Default generation refuses. The consumer fixture is deterministic simulation; no live creative model or paid image call is implied. Stable request IDs and owner/source fences discard stale/late results; newer requests remain current. Failed/interrupted requests are preserved and never automatically replayed.

Cards expose core idea, 2–4 tags, relative effort/risk and rarity standard/variation/discovery/breakthrough. Rarity means deviation from the existing direction, not quality or completion. Custom prose creates a narrative-only candidate, Skip retains history, and exactly-scoped Yogi uses stable semantic targets/selected fields. Generated history and selected Task records are distinct; selected cards create ordinary ready Worker Tasks, never source changes or completed outcomes.

First draft adapter supports one existing explicitly scoped scalar metadata field. Stage edits only the shared draft at its expected revision; Review produces a version-bound review token; Confirm calls normal ChangeSet validation/publication. Narrative-only ideas require ordinary Task implementation. Source-confirmed is distinct from Worker/domain completion. Active implemented tags require a completed linked Task and unchanged confirmed source; selection alone contributes no implemented tag. Cancel is for unstaged selection and records reason; staged/confirmed withdrawal requires ordinary draft/impact/removal workflows, never deletion of a card.

Versioned augment.json preserves batches/custom ideas/selections/command identities/history using public FileStream optimistic CAS. Pending selection/staging/confirmation intent is recorded before side effects. Duplicate active selection coalesces; cancelled selections can be deliberately reselected. Closed/deleted/revised targets reject proposal use. Bounds: 8 targets/8 selected fields, 256 batches/custom ideas/selections, 2048 history/commands, 64KiB provider response and 8MiB history. Full capacity fails instead of silently pruning. Scoring, tag weights, retention beyond these limits and work/risk units remain policy questions. No automatic execution, live AI, permanent Helper recovery, Mesh or broad physics expansion.

A generate provider may return {"kind":"error","errorCode":"<safe-code>"}; allowlisted reasons persist on the failed batch. Pending generation is cleared while prior cards/history remain. This does not retry or fabricate cards. Proposal metadata scope continues to exclude project/pack manifests and implementation bodies.

The actual Home consumer also uses Command's additive `skip-current` and `discard-custom` operations. `skip-current` compares the displayed current batch ID and rejects pending generation under the existing command replay/journal lock. It clears only that current generated presentation. A retry of the same successful command is idempotent even after current becomes null. Legacy Skip retains its existing signature. `discard-custom` archives a preserved custom proposal, keeps its history and selected Task, and prevents new selection of that archived card. Snapshot projects active customCards with fresh target eligibility separately from the generated three-card batch. Neither operation starts a provider, drops task/source changes, or silently prunes history.

### Decision history

The native `Command` journal also accepts `decide` with a stable
`commandID`, `card`, `decision` (hold, reject or replace), and a
nonblank `reason`. Replace requires a different `replacement` card ID.
Both proposals must be current, unassigned, not archived, and match
the complete confirmed scope. An explicit hold retains the card for a
later choice subject to the existing validity and supersession checks.
Rejected and replaced cards remain in history and cannot be selected.
Naming a replacement never assigns it. An existing ready assignment must
use the matching cancellation contract. No decision retires authored work.

The existing CAS event now carries a structured decision with the proposal
and, where applicable, selection or replacement ID. A successful reroll
records its direction, scope and batch via its first card. Select accepts
an optional reason in its command payload. Skip-current and cancellation
retain their reasons. Records from older versions are left untouched.
Only Snapshot's existing `activeImplementedTags` is authoritative for
implemented tags. A decision, a ready Task or source confirmation alone
cannot earn them.

#### Receipt-backed local Worker selection

An explicit typed selection can carry a host-provided `workerTarget`.
This requires exactly one scalar change matching the selected field,
value basis and revision. The native Task retains the same selection and
the exact target. The ordinary file-staging path is disabled for such
a Task. A trusted host must verify its own durable Worker receipt and
current field before requesting completion. The local Home adapter
uses the confirmed project journal and passes no browser-supplied
receipt, target value or verification claim to this operation.

After WorkerTasks completion, `record-verified` checks the linked native
Task, evidence, Worker result, current projected value, next field version
and source hash. It records one implementation decision and reuses the
existing Snapshot confirmation check. Repeating that same verified
transition after interruption is safe. The Home host also checks live
project provenance on positive status reads since a peer can change the
field between commands. This is a bounded scalar implementation receipt,
without a new project writer or general prose verifier.
