# FrameControl 0.1

Cooperative frame ownership for local desktop ProjectExecution launches. `Open()->string`, `Begin(owner)->int`, `Complete(owner)->void`, `Close(owner)->void` are ordinary pack contracts. Begin returns 0 paused, 1 ordinary frame or 2 one requested fixed frame. Serialize callbacks on the creating loop thread. Call Complete only after successful actual model/presentation work; it is the sole Step/frame acknowledgement point. Always Close in cleanup. Without an owned launch environment the adapter leaves ordinary scheduling enabled and creates no pipe.

Use the caller's fixed delta for a Step, clear pause backlog, and keep host lifetime/input-close pumping alive while paused. This adapter does not suspend arbitrary code or own native surfaces. Its bounded local pipe is authenticated by launch handle/secret, runtime epoch and request/command sequence. Missed heartbeat pauses the next cooperative boundary; reconnect queries actual state without replay/resume. Existing owned-tree Stop remains available for blocked callbacks.

See [the complete protocol, supported consumers and limits](../../docs/V480_LOCAL_RUN_FRAME_CONTROL.md). Android/browser execution is not advertised. No remote service or Core/compiler dependency.

Optional discrete shared logical input: EnableInput(owner,keys) binds
a bounded authored key list once before any frame. The authenticated
local pipe accepts one independently sequenced pending key for that
owner. TakeInput(owner) consumes it at most once inside a permitted
actual frame; Complete acknowledges that frame only after the consumer's
model/presentation work. Input does not resume, Step, renew the lease,
or acknowledge control commands. An uncertain submission is reconciled
by observation, never replayed; an unconsumed input is interrupted on
lease loss. Older consumers are unchanged unless they opt in. This is
logical input, not OS keyboard injection, physical input capture, or
network multiplayer.

## Opt-in primary tap

EnableTap(owner) is additive. Call it once after EnableInput and before Begin. When the primary software surface is attached, the owner advertises tapEnabled. An authenticated tap uses the same sequence, one pending slot, frame-thread TakeInput, Complete acknowledgement and lease-loss rules as a key. Existing key consumers remain opt-out. The editor does not inject host mouse events.

TakeInput returns either an empty object, a sequence with key, or a sequence with tap. The latter carries publisher, resize sequence, width, height, verified RGBA sha256 and a pair of top-left pixel positions (x,y) and (upX,upY). The browser captures a primary mouse or touch contact over the live output only. It cancels on focus loss, pointer cancellation or lost capture and sends no synthetic click. The host checks the running epoch, surface identity, dimensions, acknowledged resize and digest. The consumer checks the same displayed state before hit testing. A receipt acknowledges consumption, including a miss, and does not assert that an action ran.

This adapter targets one primary surface with stable geometry for identical frames, as in examples/widget-screens. Do not assume it can resolve moving invisible hit targets or independent multitouch gestures. Gameplay routing belongs to the running project and UIOrder.Hit.

## Optional wait between frames

After EnableInput the loop owner can call WaitInput(owner, milliseconds) with a timeout of 0–1000 ms. An accepted logical input wakes the running owner, including when it was queued just before the wait. Waiting releases the protocol lock. The owner must still call Begin, TakeInput and Complete. A wake never grants a frame or acknowledges a press. Paused frames, pending controls and lease checks retain the normal Begin rules. Keep time-based simulation on its own clock.

An accepted pause, step or resume request also wakes a waiting owner. Only
Begin consumes the request. Neither a wake nor a queued input authorizes
work on another thread. If the application's input queue is full it may
sleep for the remaining frame budget instead, leaving the pending input
unacknowledged until capacity is available.

## Passive UI documents

An approved empty key list configures an idle input loop. It can wait between
frames without advertising any keyboard action. A scrollable UI can still
opt in to tap and scrolling. SetInputActive(owner, active) is an optional
frame-thread restriction on the existing launch capabilities. Complete
publishes it with the frame. A passive page hides the input affordance and
stops new submissions from the host while preserving the sequence, pending
receipt and launch allowlist. It cannot grant an unbound key or enable tap.
Older owners without the optional signal retain their launch-wide behavior.
