# Explicit software audio output

Open(frameOwner) attaches one PCM stream through the public FrameControl audio role. Append accepts
canonical base64 mono PCM16LE at 16kHz, 1..1600 sample frames per complete chunk. Input is copied,
validated and SHA256-bound before atomic publication. Sequence and sample positions are Int64
strings on the wire; the queue keeps at most64 chunks/32000 samples. Reads never block production,
ACK/advance execution frames or renew heartbeat. No new socket, device, environment grant or source
rewriting. Close retires only its own reader on its owner thread.

Empty cursors establish a live baseline with no old samples. Retention loss or a publisher change
returns an explicit reset rather than inventing missing audio. Existing programs stay silent until
they import/use this pack. The caller owns sample production and its clock; a reader does not infer
frame/task completion from samples. This is bounded software preview transport, not a real-time DSP,
GPU/speaker driver or multi-channel device backend. Actual hardware output requires host validation.

### DecodeWave

This common function accepts a base64 WAV, its lowercase SHA-256 and an integer volume percentage. It verifies the exact bytes and accepts a 44-byte RIFF PCM header with mono, 16-bit little-endian, 16000 Hz audio up to 512 KiB including the header. The result is base64 PCM scaled toward zero. Feed bounded chunks to Append. The caller controls input, interruption and lifetime. No path lookup, resampling, mixing or device access occurs in DecodeWave.

### Bounded clip playback

`DecodeRegion(wave, sha256, volume, first, end)` uses DecodeWave, including its digest and PCM checks. Positions use source sample frames at 16 kHz. The first frame is included and the end is excluded. Zero end means EOF. An explicit end must be at least 160 frames after the start, and is capped at EOF. An empty effective range fails. The 512 KiB file limit permits at most 262122 sample frames. Volume scaling and the interval are applied once before repetition.

`PlayClip(owner, pcm, repeat)` replaces the owner's voice on the frame thread. `PumpClip(owner, frames)` publishes at most 1600 frames per invocation. Loop boundaries can occur several times within a block. A finite clip emits a short final block with no added tail. An empty replacement retires a previous voice using one zero sample. The first replacement chunk carries a Boolean `replace` marker. Home checks the usual packet continuity, byte budgets and SHA-256 for every chunk, discards superseded blocks in that response, and stops queued sources before starting the new voice. Raw Append clients keep their existing packet semantics.

The example advances 1200 samples per 75 ms simulation tick, priming two extra blocks to span the polling interval. Delivery is bounded software playback. A stalled host can underrun or discard a backlog. Stop and output teardown retire playback. The pump does not time-stretch, pitch-shift, mix voices or synchronize physical device clocks.

### Source-timed captions

`CaptionLines(standard, closed, first, frames)` reads the two optional UIOrder tracks. It clips them to the decoded interval and returns an ordered list of display lines with start-inclusive and end-exclusive offsets in 16 kHz samples. Ties retain declaration order within a track. Closed captions precede standard captions. The pack resolves direct text and a fixed speaker only.

`PlayCaptioned(owner, pcm, repeat, lines)` replaces the same voice as PlayClip. Each read carrying new audio from a captioned clip includes its start on the Int64 sample timeline, length and ordered lines. A replacement takes effect on publication of the first new block. The output client applies that timeline to the final replacement in the read and counts samples from the scheduled AudioContext start of each block, modulo clip length. It clears the overlay on queue retirement, gaps, playback end or output teardown. The overlay uses plain text, does not intercept pointer events and is drawn at display refresh rate. A cue shorter than a refresh interval may not be visible. No separate subtitle server, wall clock or font rasterizer is required.

### Optional clip transform

A UIOrder consumer opts in by importing both DecodeRegion and TransformClip. Store the settings on the binding's Sound descriptor, alongside its managed id and hash. Omit both settings at the default speed (1) and pitch (0). WAVs are still looked up, verified and packaged solely by id and digest.

1. Call DecodeRegion once on the original WAV and pass its actual frame count and original first sample to CaptionLines.
2. Call `TransformClip(pcm, lines, sound)` once before playback. It accepts the base64 region, the caption JSON and the Sound descriptor. Pass the resulting JSON object's `pcm` string and serialized `lines` array to PlayCaptioned. Repeat the transformed region without resampling again.
3. `playbackRate` (0.25–4) controls duration. Convert each clipped source boundary and length to the first output sample at or after that boundary, using ceil(index / rate) with a 1e-8 sample tolerance. Reject outputs longer than 262122 samples. `pitchSemitones` (−24 to +24) controls the grain read stride and leaves all these boundaries alone.

The pack and private preview perform bounded offline overlap/add, with 12 ms hops, up to 8 ms search and a cosine crossfade, shortened for small regions. Samples outside the cut never participate. At default settings the original PCM passes through unchanged. This approach may color transients or alias high notes. It does not promise bit identity to a browser media element or live pitch changes.

### Clip priming

Immediately after a nonempty clip change, `PrimeClip(owner, frames, blocks)` advances the actual clip cursor under one reader lock. The ordinary pump still produces each verified chunk. The batch is bounded to 1–6 blocks and at most 7200 samples. The widget example primes 450 ms for a loop and up to 225 ms for a single play, then advances one 75 ms block per tick. This does not delay the first audible block. Replacement cancels queued sources and caption spans. Home polls at 40 ms with active sources and 100 ms when idle. The 750 ms backlog limit and reset behavior are unchanged. A stall longer than the queued data can still interrupt playback.
