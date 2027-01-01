# Confectory.RigMotion 0.1

Dependency-free public element contracts `Validate(document)`, `Evaluate(document, action, time, loop)`, `Project(pose, plane)`, and `Capabilities()` exchange JSON strings. `RigSchema`/`RigDocument` provide a scalar document for existing workspace authoring. `Command(operation, document, arguments)` is the declared shared policy boundary; wrappers do not imply separate policy ownership.

The complete fixture is [fixture-rig.json](../../examples/rig-lab/fixture-rig.json). Schema version 1 requires a bounded ID, 1–256 joints with a single root, existing parents and an acyclic hierarchy. Every bind transform and every KeyPose has translation `[x,y,z]`, unit quaternion rotation `[x,y,z,w]`, and positive scale `[x,y,z]`. KeyPoses specify every joint. The complete document must fit in 131,072 UTF-16 code units. Projects retaining the previous RigMotion or MeshAuthoring provider keep their 32-joint editor limit. The 1–16 Actions carry stable meanings, 2–32 KeyPoses, and consecutive AnimationDeltas: `from`, `to`, duration and cubic-Bezier `easing:[x1,y1,x2,y2]`. IDs are local identifiers, not globally resolved asset references.

A joint may carry an optional editor display `name` (1–64 UTF-16 code units, trimmed, no control characters). Its fallback is the unchanged joint ID. Labels are never lookup keys. The editor prevents introducing duplicate names within a Rig and distinguishes existing ambiguous labels by ID. Evaluated poses, projections, hierarchy, transforms and attachments continue to use IDs. Providers predating this field keep ID labels and cannot write names.

Translation components are finite and bounded by 10000; scales .001–100; quaternion norm tolerance 1e-5. Delta durations .001–600 seconds, Action total at most 3600. Curves have monotonic x control points in [0,1] and bounded y controls allowing overshoot. Unknown fields, dangling parents, cycles, malformed transforms, incomplete poses and invalid timings are rejected. Validation checks structure and authored transforms; evaluation additionally rejects invalid interpolated scale/translation and composed matrices, including overshoot or extreme hierarchy multiplication. Validation alone does not prove all intermediate poses valid.

The optional Action field `duration` is an explicit playback end in seconds (0.01–600, at least the sum of the deltas). Omitting it preserves the existing sum, including legacy Actions longer than 600 seconds. From the last key to this end, evaluation holds the last pose and its bound picture. Neither key IDs nor their times change. Earlier providers that require the original field set cannot write this extension. The loop flag remains a sampling argument.

Evaluation inverts Bezier x for time, evaluates its y blend, linearly interpolates translation/scale and spherically interpolates normalized quaternions. Child world matrices use local × parent under System.Numerics row-vector conventions. Output contains the coherent sampled local transforms, world matrices and positions. `loop=true` wraps at total duration; otherwise time clamps. Input time is finite [0,1e9]. Motion is the common time source for all projections, independent of any world simulation.

Projection supports front (x,y), side (z,y), top (x,z), retaining the remaining depth component. It consumes the bounded pose representation produced by Evaluate. This is geometric orthographic preview, not perspective rendering, skinning, IK, retargeting or production mesh generation. No Stage, Physics, Helper, Window, table, or editor dependency is imposed.

## Importing a finished Action into an existing Rig

In the integrated Rig window, **완성 Motion 가져오기** reads a local UTF-8
version 1 Rig JSON file such as the fixture above. Select a compatible
Action and explicitly apply it to the local document draft. The file
picker never uploads the source file. The editor accepts a matching
Rig ID, joint sequence, parents and bind transforms and an existing
Action with the same ID and meaning. This replaces that Action including
its local edits. Other Actions and current document edits stay in place.
Changing the target document invalidates a pending selection.

The ordinary Save applies native Rig and paired document validation and
negotiates the same document revision. A saved KeyPose picture mapping
cannot be bypassed by importing an incompatible Action. The file limit is
512 KiB and the resulting editor document is limited to 65,536 characters.
There is no retargeting, automatic joint inference or foreign file conversion.

### Independent joint keys

An Action can opt individual joints into `jointTracksV1`. The existing full poses,
intervals and picture IDs remain authoritative for every joint without a lane.
For example, a local joint called `hinge` may have the following Action member.

```json
"jointTracksV1": {
  "hinge": {
    "frameRate": 30,
    "keys": [
      {"frame": 0, "translation": [0,0,0], "degrees": [0,0,170], "scale": [1,1,1]},
      {"frame": 6, "translation": [1,0,0], "degrees": [0,0,-170], "scale": [1,1,1]}
    ]
  }
}
```

Frame numbers are unique ascending integers from zero through
`max(1, floor(duration * frameRate + 0.5))`. Durations use seconds and include
the optional hold. Lanes require 0.01–600 seconds, 1–240 integral fps and at
most 36000 frames. All lanes in one action share a rate. A rate edit retains integer frame numbers and leaves the underlying full pose times intact.
Sampling uses the clip clock in seconds times the lane rate, linear local
translation and scale and the shortest signed XYZ angular deltas in degrees
(−180 inclusive, +180 exclusive). Absolute authored angles are bounded by
100000 degrees as in the joint controls. Output uses the normal unit quaternion
and composes parent matrices after sampling each local transform. Before and
after the keys the nearest endpoint holds. At nonloop completion the clock
reaches the rounded final frame, even if the duration is a fractional frame. A present empty lane uses the bind
transform. Removing the lane restores the full pose curve. Whole pose and
picture timing does not move. The native payload and editor document limits
still apply. A pre-track provider cannot opt into this extension.

## Action playback and shared preview

Check `Capabilities().actionPlaybackV1` before authoring optional Action fields
`loop` (boolean) and `frameRate` (integer 1–240). The latter must agree with
every joint track. The existing 0.01–600 second and 36,000 frame limits
apply when a frame rate is set. Frame numbers stay fixed during a rate
change. The editor extends the hold through the last lane key when necessary.
Complete pose keys remain in seconds. A rate alone does not quantize sampling.
An explicit `Evaluate` loop argument always wins. To use a stored loop setting,
call `Command("evaluate",document,arguments)` with action and time only. Supply
loop explicitly when it is absent in the data. Browsing does not write defaults.

Use `workspace_list(motion=true)` and optionally `motionId` for confirmed
playback settings. A writable scope can stage one action on one rig through
`workspace_stage` with motion=true, revision and changes containing the rig id,
action field, document version and a value with loop and/or frameRate.
The owner reviews the proposed settings. A rate change is a single document
edit across the lanes. Other actions, keys and picture identities are retained.
A stale review must be refreshed. No asset, build or execution rights are granted.

Selecting all layers in the motion preview requires one complete confirmed
rigid Part document with one common target. MeshAuthoring.Assemble owns the
geometry and order. Private pose edits apply the change in each joint world
matrix to its group's vertices. A v2 weighted skin remains an alternative to
the rigid document. Render layers and the finished picture for a keyed pose
retain their own contracts and are not extra meshes.
