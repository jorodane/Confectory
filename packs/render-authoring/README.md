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

## Optional Concept workflow in Home

Open the admitted Render document. **Concept · 제작 방향** edits the
existing object Concept expression and the six directional and structural
harness notes. Existing textual references are retained. This is the
RenderAuthoring Concept metadata, separate from classification in Finder.

In the host editor **그림 선택** lists authorized managed PNGs. The
reference selector previews one image locally in this window. Closing
the window releases the preview. It creates no track, export dependency
or project edit. To use an image, explicitly choose it as **기본 완성 그림**
or assign it to a frame and Save. Importing a file into managed storage
remains its own explicit operation with its own resource revision. A
resource export that includes the entire library can still include any
managed file. The reference preview confers no special privacy on an
already shared file.

When the corresponding native documents are admitted and readable,
**Rig · Motion 열기** and **Mesh · Part 열기** reuse their existing
workspace windows. Open these directly at any time without a Concept,
reference or prior image step. Existing Part bindings use confirmed OBJ
identities and a selected joint. See the [RigMotion workflow](../rig-motion/README.md)
for loading a previously authored Action. No generation service is involved.

## Static managed sprites

The optional native `Confectory.RenderAuthoring::Sprite` schema carries a display name, an exact managed PNG descriptor in SourceImage (empty when unassigned), an integer top-left pixel rectangle X/Y/Width/Height and a bottom-left pivot PivotX/PivotY in thousandths. The project owns Sprite instances and their qualified IDs. An opting-in UIOrder project can bind its button Image to `sprite:<qualified object ID>` or continue to supply the original direct PNG descriptor. The widget editor admits only explicitly linked, complete local Sprite instances with the exact schema. Its asset selection and editing require the existing Home owner role.

The raster command accepts an optional six-integer `sprite` array in that same order alongside the required SHA-256 hash. It decodes the approved source and returns a cropped RGBA raster plus the pixel anchor originX/originY measured from the top left. The consuming project controls placement, clipping and hit policy. The unchanged hash-only request continues to decode the full picture for existing render consumers.

### Sprite source lifetime in Home

Choose a managed PNG when creating a Sprite. Its confirmed source stays fixed, including after restart. A declaration imported with a source is treated as bound too. Edit the region, pivot or density independently. To use a different atlas, create another Sprite and rebind the intended button or picture frame.

Existing empty declarations support first assignment. For those legacy slots only, the owner's resource usage dialog can explicitly retarget selected references to another approved PNG that fits all retained crops. A slot used by a confirmed frame is protected. Swaps preserve asset bytes and use the normal field versions and grouped inverse. A later widget reference blocks an inverse that would clear its source. Live save constraints do not rewrite previously accepted journal entries.

### Pixels per unit

The extended Sprite schema adds a finite double `PixelsPerUnit` from 0.001 through 100000. New Sprites start at 100. Home shows the implicit 100 read-only for the earlier eight-field schema. The selected width and height divided by this density give the Sprite's local extent. Editing the crop or density updates this measurement independently of atlas dimensions and editor zoom.

For `raster`, add `pixelsPerUnit` alongside the PNG hash and six-value `sprite` rectangle to obtain `unitWidth`, `unitHeight` and the unrounded bottom-left `pivotUnitsX` and `pivotUnitsY`. Existing calls retain their response shape. The integer raster origin still uses the top left. Neither the cropped RGBA nor pixel-space UI and picture placement changes with density. This operation can also measure a frame from a rendered Part strip. It leaves the source mesh and projection unchanged.

## Sprite sources on picture frames

A frame's `picture` can now hold exactly one qualified project Sprite
link, for example `{"sprite":"Example.RigAsset::Poster"}`, or the
original managed PNG descriptor. The object-level still remains a direct
PNG. The existing `picture` command returns the chosen frame and that
source. The native track still owns frame IDs, timing, order and KeyPose
matching. No new clock, source bytes, crop copy or transform track is
stored on a frame.

In local Home, the owner selects a linked Sprite with a confirmed PNG.
The journal checks the project ID, exact Sprite contract and nonempty
source on every affected document or source change. The build carries
the confirmed typed values and immutable PNG. The game resolves the
Sprite ID and sends the crop and pivot through the existing raster
command. Two crops can share one PNG. The current PNG-only reusable
pack exporter refuses project-local Sprite links, as it cannot include
their owning declaration through that path. Older picture-only Command
implementations do not offer these frame sources.
