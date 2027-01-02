# Confectory.MeshAuthoring 0.1.0

An optional **Attach** operation for an existing part. The Function is
pure and has no project, rendering, storage, or network dependency.
A caller supplies three strings to `Confectory.MeshAuthoring::Attach`.

* `geometry` holds a UTF-8 OBJ part in the chosen joint's local frame.
  Supply positions as `v x y z` and triangles as `f i j k`. Indices
  start at 1 and must refer to earlier vertices. Blank lines and comments
  are allowed. Unsupported records, material libraries, texture or normal
  indices and unbounded coordinates fail the operation. The subset allows
  2,048 vertices, 4,096 triangles, 1,024 characters per line, coordinate
  magnitudes up to 10,000 and a total of 131,072 characters.
* `pose` is the v1 JSON result of RigMotion.Evaluate for a chosen Motion
  and time. The caller owns sampling, joint membership and pose validity.
* `joint` names one exact joint. Local points use row vectors and the
  sampled world matrix including the parent chain. The result is JSON
  containing `joint`, `vertices` (XYZ world coordinates) and `triangles`
  (zero-based indices in source order).

One part moves rigidly. No attachment, skinning, rest-pose conversion or
Part identity is inferred from a name or a layer. Choosing a different
joint reinterprets the supplied coordinates in that local frame. This
operation does not touch Rig, Render layer, equipment or material data.

## Local editor

A project with a supported local RigMotion and RenderAuthoring document
pair may also register and depend on this exact pack. Select a managed
OBJ and joint from the local Home Rig panel. The preview runs the trusted
pack implementation compiled into the host. Authoring uses the existing
confirmed sample and the original typed asset identity. A project can
independently bind the same Function in a runtime implementation during
an explicit Build. Registering this pack does not start that implementation.

The editor can stage a transparent PNG of the current projection or a
static world-space OBJ containing the same triangle geometry. These
copies have their own identities after explicit confirmation. The OBJ
is a posed output, so applying the same joint transform to it again
would double-transform it. An existing finished PNG needs neither
this pack nor a Rig. No AI service, texture generator, automatic part
segmentation, weighted skin or animation-clip export is included.

## Named Parts and Part Layers

A project can opt into one persistent Part document alongside its native
Rig and Render pair. Author the empty document once in the project
template. For example, the rig-lab fixture uses the following declaration.

```
object Example.RigAsset::Parts extends Confectory.MeshAuthoring::PartDocument {
  value document = "{\"schemaVersion\":1,\"rig\":\"Crane\",\"parts\":[]}";
}
```

Register the object with the project manifest and include it in the
runtime closure when needed. The editor binds existing managed OBJ copies
after admission. The version 1 document can hold up to 16 named Parts.
Each has a stable ID, a nullable parent Part ID and one to eight layers.
Each layer has its own stable ID, an explicit joint and a mesh reference
containing the managed ID and SHA-256. The total limit is 32 attachments.
These are implementation budgets for the local profile.

* **Plan** accepts a document and an optional Rig or sampled pose string.
  An empty second string requests shape checks only. The result lists
  the ordered Part, layer, joint, resource ID and hash bindings.
  Parent IDs form an acyclic semantic hierarchy. They do not compose
  transforms or choose joints. RigMotion controls spatial inheritance.
* **Assemble** takes the document, a single RigMotion sample and a JSON
  dictionary from the referenced IDs to their exact UTF-8 OBJ strings.
  Preserve any leading BOM for hash verification. Include each required
  ID once and no unrelated IDs. The dictionary is bounded to 1,048,576
  characters. The combined budget is 2,048 vertices and 4,096 triangles.
  The result includes world vertices, zero-based triangles and groups
  giving each layer's vertex and face ranges. The same positions supply
  the editor's three projections and static OBJ output.

A Part Layer and a RenderAuthoring drawing layer are independent.
Changing equipment preserves the Part and Part Layer IDs. Moving a
Part under another Part keeps its original joint bindings. To animate
it independently, select a separate joint with authored Motion.

A rigid Part layer may carry a local `transform` with three required XYZ
vectors (`position`, `rotation` in degrees, `scale`). Each has numeric
`x`, `y`, `z` components. Position and rotation are bounded to ±100000,
scale to [0.0001, 100000]. Omitting the transform means identity.
Assembly scales OBJ vertices, applies intrinsic XYZ Euler rotation
(Z then Y then X on column vectors), translates, then applies the
sampled joint world matrix. Part ownership does not introduce another
transform. Previewing a standalone OBJ never changes it or a layer.
Only an explicitly applied and saved layer persists its own transform.

## Explicit v2 model skin

An empty v1 PartDocument can instead bind one skin using a separate v2 document.
The rig and its Render document remain v1. The editor requires the captured
Plan, Assemble and schema supporting v2. Older captured packs retain their own
v1 runtime. Neither selecting a file nor inspecting a binding upgrades any asset.

* The root contains schemaVersion 2, rig (the native Rig ID), parts (empty) and
  skin. The skin holds the immutable managed id and SHA-256 hash of the model,
  the mesh node index and joints in source palette order (skin.joints for GLB). Each mapping has a
  node index, an imported Rig id and parent ID (null for Root). No name matching.
* Pass the exact managed binary as a base64 value in the Assemble sources JSON
  object keyed by that id. Use ProjectResources.Runtime read data directly.
  The SHA-256 covers the original binary. The v1 path still takes OBJ text.
* One self-contained GLB 2.0 up to 4 MiB, one scene, one skin, one mesh node
  with identity transform, 1–32 TRIANGLES primitives. Direct joint hierarchy.
  A common rotation-only parent chain of the root joint and mesh can be
  folded into the imported root bind, without extra bones or a second mesh
  transform. Independent mesh transforms are unsupported. Imported bind and parents must match
  the committed rig on connection. Attributes are float VEC3 POSITION,
  unsigned byte or short VEC4 JOINTS_0 and float or normalized unsigned byte
  or short VEC4 WEIGHTS_0. Require finite nonnegative weights summing to one
  (float tolerance 1e-6), distinct positive influences, in-range palette
  indices, at most 16384 vertices and 32768 faces across all primitives. Shared
  accessors are expanded per primitive with rebased indices. No sparse,
  morph, second weight set, textures, extensions, URIs or retargeting.
* Optional unit FLOAT NORMAL and FLOAT or normalized unsigned byte/short
  TEXCOORD_0 are accepted. The extended result includes normals transformed
  with the inverse transpose of the blended linear map and unchanged UVs
  (null per missing attribute), primitive ranges, material indices, opaque
  base colors and source clip count. A degenerate normal transform fails.
  Home previews the base color with flat shading. PBR appearance and embedded
  animations remain in the original bytes and are not reproduced in Motion.
  The earlier v2 pack accepts only its original subset and retains its
  existing output shape. There is no asset migration.
* The optional inverse bind accessor holds one nonsingular float affine MAT4 per
  palette entry, otherwise identity. Each point is transformed by the inverse
  bind and then the sampled world transform, before taking its weighted sum.
  Matrix indexing uses RigMotion row vectors, the transpose of glTF's column
  convention. Mesh node transforms are never applied a second time. The result
  includes world vertices, triangles, groups and per-vertex positive influences.
  This is the CPU geometry contract, independent of any GPU pipeline.
* In Home, store the model explicitly before importing its skeleton. In the empty
  Part, select the same managed source, inspect its weights and apply to the
  private draft. Save commits just the association. Undo and Save restore the
  empty v1 document, retaining the source. Motion selection is view-only.
  An approved program must include resources and explicitly invoke Assemble.


### Model placement in a v2 Part

* A skin may also carry the same optional `transform` as a rigid layer and
  an optional `joint` from its exact imported palette. Identity placement
  and native deformation require neither field. The managed source,
  original node, hash and joint map are retained when changing placement.
* With no attachment joint, the model transform follows the animated skin
  in row-vector order. For each influence the matrix is inverse bind ×
  sampled world × model TRS. With a joint selected it becomes inverse bind ×
  **source bind world** × model TRS × **selected joint world**. Restoring
  the native skeleton first prevents double movement. The selected joint
  includes its ancestors. Part grouping adds no spatial transform.
* In both modes model TRS uses the existing local XYZ Euler convention
  (degrees) and positive scales. GLB normals use the resulting palette.
  Neither mode edits the skeleton, the pose sample or the source file.
  A captured provider without placement support keeps its original behavior.
  Switching to another source requires explicitly clearing the binding.

### FBX in the same v2 Part

Binary 7400/7500, one Mesh geometry with triangles, one linear Skin and
normalized Clusters. Use the same source and extracted rest hierarchy. The
palette uses the extractor's preorder over 64-bit object connections. The mesh
node follows the last joint. The reader checks the saved indices and parent
IDs. Blender-style Cluster Transform maps a control point from mesh space to
joint bind space. The TransformLink matrices must agree on a common outer
armature frame and a common mesh frame. The sampled pose supplies the joint
world matrices. This uses the same weighted point computation as GLB.

The managed source limit is 4 MiB. Only needed arrays are read (raw or zlib,
at most 4 MiB decoded in total). Allow 1–256 joints, up to 16384 points and
32768 triangles, with 1–4 distinct positive influences per point summing to
one within 1e-6. Multi-mesh skins, polygons other than triangles, additive
weights and dual quaternion skinning are unsupported. The FBX reader does
not load external files or reproduce normals, UVs, materials or embedded
animations. Skeleton-only inspection skips geometry and is less restrictive.

## Reference check

Use the unchanged [Rigged Simple](https://github.com/KhronosGroup/glTF-Sample-Assets/blob/main/Models/RiggedSimple/README.md)
GLB © 2017 Cesium, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
Set CONFECTORY_RIGGED_SIMPLE to its local path for NativeAcceptance
--section=glb-skin. This opt-in check creates a new 60-degree bend and
simplified shaded previews. The reference binary is not bundled.
For the separate synthetic two-primitive UV test unset that variable and
set CONFECTORY_GLB_PRIMITIVES=1. Leave both unset for the original v2 test.

## Draw a posed mesh in a running View

A game can use the existing Motion and Part documents as the source for
its own software frame. In an implementation that depends on MeshAuthoring,
import the same target-neutral function for rigid and skinned geometry.

```text
import Confectory.MeshAuthoring::Draw as Draw (string,string,double[],double,int[],int[],int[],int[]) -> int[];
```

The caller selects the authorized Rig, Part, action, camera and control.
Load the Part's exact sources through ProjectResources once. For each changed
pose, use the control's current UIOrder bounds and visible regions. For example,
given aliases for Evaluate, Assemble, Draw and PresentWords:

```csharp
var pose = calls.Evaluate.Invoke(rig, action, seconds, loop);
var mesh = calls.Assemble.Invoke(part, pose, sources);
var frame = calls.Draw.Invoke(mesh, plane, center, pixelsPerUnit,
    viewport, bounds, regions, background);
long revision = calls.PresentWords.Invoke(surface, viewport[0], viewport[1],
    frame, layoutHash, 0);
```

* The first input is the original result of Assemble or Attach. No editor
  files, private pose drafts, runtime handles or resource permissions are read.
* Use RigMotion planes front (X/Y), side (Z/Y) or top (X/Z). The projected
  world XYZ center maps to the center of the **unclipped** control, with Y
  pointing up in projected space. A fixed camera keeps translation visible.
* Supply the logical viewport pair, one XYWH control rectangle and its flat
  array of visible XYWH regions from Arrange. Hidden regions stay untouched.
  Pass one packed RGBA8 word per pixel, red in the low byte, as for RunSurface
  PresentWords. Draw returns a new array and leaves the input intact. Compose
  subsequent controls in UIOrder order. Depth testing is local to one mesh.
* The CPU path follows Home's two-sided flat shading, opaque linear base
  colors converted to sRGB, pixel centers and larger-depth-wins rule. It
  omits textures, perspective, lights from the source model and GPU APIs.
  Up to 16,384 vertices, 32,768 triangles, 8 Mi characters of geometry,
  1,024 clip regions and 4 million clipped triangle bounding-box samples
  per call. The viewport is bounded by RunSurface's custom profile.
* The owner of the frame still handles input, timing, resizing, publication
  and shutdown. A preview selection never changes a game's camera or entry.
  Existing captured projects without Draw keep their original dependencies.
