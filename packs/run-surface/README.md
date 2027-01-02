# RunSurface software output 0.1

Optional producer pack. Open(frameOwner) explicitly attaches the primary software output to the
caller's existing cooperative frame owner; another active attachment is rejected. Present accepts
1..640 per axis, at most 262144 pixels, at most 1 MiB, canonical base64 of top-down straight-alpha sRGB RGBA8 pixels and
returns its monotonic submitted revision. Publication copies bytes and atomically replaces the
latest complete image. Wire encoding is unpadded base64url to avoid JSON escaping amplification.

The project explicitly imports this pack and calls Present at its rendering boundary. It does not
run a renderer, discover/capture Window, infer pixels from stdout, emit audio or alter existing C#.
The existing authenticated CurrentUserOnly FrameControl channel serves latest image reads, tied to
its actual runtime epoch. Image reads do not ACK/advance a frame or renew its execution heartbeat.
No extra socket/environment capability/cleanup class is introduced. Without an owned launch the
frame loop remains local, with no IPC. Close must run on the owning loop thread and detaches only
its own reader. Frame ownership may close first; the output can then retire safely. Pixels/owners
are volatile, never files or layout data. GPU, native Window capture, render FPS, resizing and
Android/browser execution are outside this software-output slice.

Explicit size control is optional: ConfigureSize(owner, initialWidth, initialHeight) once before
first pixels; consume RequestedSize(owner) on the frame owner thread at a permitted frame. The
existing readonly output is unchanged unless the project opts in. Custom requests are 240..640 per axis within 262144 pixels,
initial sizes 1..640 with the same pixel budget. A distinct publisher/size sequence/command CAS permits one pending request,
up to 64 per runtime. Only matching actual Present pixels acknowledge the request. This never
resumes/steps a loop, acknowledges FrameControl commands or renews its heartbeat. Input/receipt
failure is reconciled by observation, not automatic replay; Stop/new owner clears runtime requests.
UI auto/presets use separate adapters to this size API. Larger pixel budgets, GPU capture and audio remain outside this bounded size API.

The authored 640x360 option, immutable max/maxPixels capability, legacy512 compatibility and paired-version limits are documented in [the bounded output flow](../../docs/V8_RUN_WIDE.md). Full RGBA bytes and pipe packet ceilings are unchanged.

Explicit HD opt-in is a separate OpenHD API followed by ConfigureSize before first Present. It permits at most1280 per axis/921600 pixels (1280x720,720x1280,1024x768) with bounded verified parts; existing Open retains640 axes/262144 pixels. See [HD flow and compatibility](../../docs/V8_RUN_HD.md).


Explicit FHD: `OpenFHD(frameOwner)` selects at most1920 per axis/2073600 RGBA8 pixels,
with ConfigureSize before Present and the existing RequestedSize/actual-size ACK contract.
Open/OpenHD stay at their existing640/1280 profiles. The shared implementation accepts only
known profiles0(default),1(HD),2(FHD),3(QHD); it adds no execution or capture authority. Authenticated
multipart frames remain bounded per packet, up to11 parts; paired new readers are required.
See `docs/V8_RUN_FHD.md` and `examples/fhd-output`. Existing user C# is never rewritten.

Explicit QHD: `OpenQHD(frameOwner)` selects profile3, at most2560 per axis/3686400 RGBA8 pixels. ConfigureSize/RequestedSize/actual ACK and all existing default/HD/FHD profiles remain unchanged. At most19 verified parts use the same packet/pipe/authentication limits. See `docs/V8_RUN_QHD.md` and `examples/qhd-output`.

Explicit4K: `Open4K(frameOwner)` selects profile4 with axis4096/8847360 RGBA8 pixels. ConfigureSize/RequestedSize and actual frame ACK remain required. Default/HD/FHD/QHD remain unchanged. At most45 verified parts use the existing packet/pipe/authentication limits. See `docs/V8_RUN_4K.md` and `examples/4k-output`.

OpenCustom(frameOwner) explicitly enables profile5:8192 axes,8847360 pixels, same RGBA/packet/I/O bounds as4K. The complete8192-square range is outside this budget. Legacy Open/OpenHD/OpenFHD/OpenQHD/Open4K and profiles0–4 keep their contracts. Paired native/UI readers must recognize8192; old readers reject it.

### Input across paint changes

An interactive producer may use `PresentInteractive(owner,width,height,rgba,layoutHash)`.
The last argument is the lowercase SHA-256 of the exact input layout. Include
hit order, clipping, scroll offsets and any mutable routing state. Publish this
identity with the pixels and check it again on the owner thread when consuming
a tap. The widget sample has immutable routes and hashes its ordered UIOrder
tree. Only paint may change while queued contacts refer to the same layout.

Home keeps up to 16 previous verified pixel digests for this layout within the
same publisher and acknowledged viewport. It invalidates them on a change of
layout, publisher or size command. A producer without the optional identity
retains the exact current pixel digest check. A frame receipt confirms consumption,
including a hit-test miss. It does not prove an action fired.

### Optional packed interactive frames

An explicit PresentWords import is available alongside PresentInteractive.
It takes the owner, dimensions, an int[] containing one RGBA8 word per
pixel (red in bits 0–7, alpha in bits 24–31), the input layout hash and a
long basis. Supply basis 0 for a full image. The caller owns the array and
must not mutate it during the call. The surface snapshots it once, so a
producer can immediately reuse it, even while a subscriber holds the prior
frame. An empty array repeats only the same surface's last packed image.
Pass its exact returned revision, dimensions and layout. Every publication
returns a new revision. Resizing the image or changing layout needs a full
publication. Only the surface's owner thread may use this path. A foreign
provider without this binding keeps its string ABI. No lookup by alias alone
selects a new pack. Timed Widget documents opt in with this additional import
on the approved entry implementation.

    import Confectory.RunSurface::PresentWords as PresentWords (string,int,int,int[],string,long) -> long;

### Optional packed layout metadata

    import Confectory.RunSurface::PresentLayout as PresentLayout (string,int,int,int[],string,long,int[]) -> long;

This provider follows the PresentWords pixel, layout digest, owner and basis
contract. For a new frame the final argument contains up to 256 visible
rectangles in pixel coordinates (flat x, y, width, height, positive extents
inside the published frame). Empty rectangles here mean an empty list. To
reuse a frame, pass empty arrays for **both** pixels and geometry and the
exact prior revision. The bounds travel with the original image. Updating
geometry requires a new frame. The existing PresentBounds limit remains 16.

Only an editor-owned View requests the UIOrder projection. No names,
values, project coordinates, draft state or visibility preferences travel
in these rectangles. They confer no input authority. The Home/Play viewer
draws the optional guides outside the game bitmap. Unannotated providers
still support the viewport grid.
