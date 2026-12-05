# Independent native picture timeline consumer

This example uses the original RigAsset documents and the ordinary
native RenderAuthoring, RigMotion, WebUI resource, FrameControl and
RunSurface pack contracts. No Sprite logic is built into the editor
core. The example owns its own two-pane sample layout and presents
RGBA pixels through RunSurface. Image-only mode has a single pane with
no Rig. The focused test removes the Rig declaration and RigMotion
registry/dependency entirely and uses an unused local pose provider;
no native motion DLL is required for picture-only frames. For an Action with native motion, the native sampled segment
and exact elapsed time determine the held authored KeyPose image;
the native projected skeleton remains separately visible.

Prepare a **disposable copy** with the same pack/target layout as the
manifest (the NativeAcceptance fixture does this), admit it in local
Home with `frameRuntime: true`, import completed PNG resources and
confirm a picture track in the Render workbench. The first confirmed
track is the sample's selected Action. Explicit Build/Run attaches
only the exact active picture bytes referenced by the admitted native
document, using the existing `web-resources.json` descriptor.
The consumer opens these files through WebUI's compiled
Open/Resource/Close contract, not an HTTP server or source filesystem.
The output is the actual independent native process and existing
editor RunSurface observation. Stop through the owned Run controls;
a separate package can also be produced using explicit runtime
export. The sample presents a small 160×80 viewport at a cooperative
logical 10Hz, with a 32 MiB decoded-raster cache bound. No production
sprite renderer, physical device or arbitrary authored project is
claimed. The native app requires a confirmed track and exact assets;
no source project fallback or placeholder artwork.

Focused reproduction:
`dotnet run --project headless-core/NativeAcceptance -c Release -- --section=rig-picture-runtime`
