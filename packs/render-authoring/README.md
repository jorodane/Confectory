# Confectory.RenderAuthoring 0.1

Dependency-free public contracts `Validate(document)`, `Resolve(document)` and `Capabilities()` exchange JSON strings. `RenderDefinitionSchema`/`RenderDefinitionDocument` make the document usable through existing workspace contracts. `Command` is the explicit common validation/resolution policy boundary.

[fixture-render.json](../../examples/rig-lab/fixture-render.json) is the complete version 1 example. Categories inherit style/rules maps, base Actions, common Rig reference and independently grouped layers. Child Actions preserve inherited meaning; motion references may be refined. Explicit `removeActions`/`removeLayers` support removal before redefinition. All category lineages are validated, including unused categories. Missing parents, cycles, meaning changes without removal, absent removal targets and duplicate effective layer orders are rejected.

The Object carries expression, optional reference and selected category/rig, optional Concept with directional/structural reference harness, and Phenotype states referencing available Actions. References remain metadata; no remote asset fetch or generation happens. The example consumer explicitly validates common Rig identity, layer joint references and Action motion/meaning against RigMotion. These cross-document checks belong to composition, not to either dependency-free pack alone.

Layers have stable ID/name, order [-128,128], visibility, RGB color and one or more joint IDs. Groups may share joints. Layers are never automatically synthesized per joint. Resolve yields deterministic sorted layers and inherited maps/Actions; the geometric consumer draws them in order. Masks, skinning, image/model generation and production output remain later work. Object expression/reference and Concept harness are retained metadata, not claimed visual generation.

## Optional finished picture tracks

Version 1 documents can additionally carry an optional object-level
`picture: {id, hash}` (a managed resource identity and exact SHA-256),
and `pictureTracks: [{action, mode, frames}]`. Frame IDs are unique,
stable names within the document. For an Action without native motion,
`mode: "pictures"` uses ordered `{id, picture, duration}` entries,
with bounded positive seconds, half-open frame intervals, looping
modulo the total duration, and a held last frame at the nonloop end.
No Rig is required. For an Action with native motion, `mode: "poses"`
uses ordered `{id, picture, keyPose}` entries; the companion
rig-lab Compose contract verifies the exact native KeyPose sequence.
There is no duplicated pose timing or synthesized tween picture.

`Command("picture", document, arguments)` selects a frame from
`{action,time,loop}` (and the exact sampled `keyPose` for pose mode).
It returns the picture identity/hash and frame identity, not image bytes
or a filesystem path. The object-level picture is the still fallback.
The host that manages resources is responsible for access policy,
resource/hash validation and actual presentation. Older documents
without these optional fields retain their existing resolve shape.
No URL fetch, texture atlas, generated artwork or mandatory Rig is
introduced by this contract.

### Native raster conversion

`Command("raster", canonicalBase64Png, "{\"hash\":\"<sha256>\"}")`
returns `{width,height,rgba}` (canonical base64 top-down straight-alpha
RGBA8). It is a pure, bounded PNG-to-sample conversion, not a file
loader, renderer owner or image generator. Exact bytes and hash, PNG
chunk CRC, static noninterlaced format, row filters and decompressed
size are checked. 512 KiB compressed, 2048 maximum axis and 1,048,576
maximum pixels. Palette, grayscale and RGB(A) samples are expanded
to RGBA8; this is not an ICC/color-management or APNG implementation.
The native consumer uses the returned samples with the existing
RunSurface output contract. Earlier exact picture-capable pack
captures retain their own earlier Command implementation; the
new command is not silently installed in an old project.
