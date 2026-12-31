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

## 같은 PNG에서 여러 프레임 제작

1. Home에서 이 예제를 열고 **시각 · 스프라이트**에서 PNG를 가져와 사본을 보관합니다. 이 프로젝트에는 직접 편집할 수 있는 빈 Sprite인 Poster도 등록돼 있습니다. **+ 새 스프라이트**로 같은 PNG를 두 번 선택해 이름이 다른 두 그림을 만들 수 있습니다.
2. 각 그림의 자르기 영역과 기준점을 정한 뒤 **그림 변경 저장**을 누릅니다. 같은 그림을 연결한 프레임은 해당 Sprite의 확정 영역을 공유합니다.
3. Render 객체에서 **그림 및 확정 Action 목록**을 누릅니다. Open을 고르고 **새 프레임 그림**에서 첫 Sprite를 선택한 뒤 **Action 그림 트랙 추가**를 누릅니다. 두 번째 KeyPose의 **프레임 그림**을 다른 Sprite로 바꾸고 Render를 저장합니다. Rig가 없는 그림 트랙에서는 **프레임 추가**와 **지속 시간 (초)**을 사용합니다.
4. **직전 그림 문서 변경 되돌리기**는 직전 단독 변경 전의 문서를 개인 초안으로 가져옵니다. 저장해야 확정됩니다. 기존 초안은 먼저 저장하거나 취소해야 합니다. 그림 트랙은 기존 Render 문서 한 단위로 저장되고 충돌을 판단합니다.
5. Rig의 정면·측면에서 확정본의 Open을 고릅니다. Rig 없는 프로젝트에서는 Render에서 시간을 확인합니다. 새 Sprite의 자르기를 저장했다면 확정 미리보기를 다시 누릅니다. 반복을 끄면 마지막 프레임을 유지합니다.
6. Home에서 Build와 Run을 명시적으로 승인합니다. 이 예제는 첫 트랙을 초당 10단계로 반복합니다. 직접 PNG는 그림 영역에 맞추며 Sprite는 원본 픽셀 크기로 표시합니다. 기준점을 그림 영역 중앙에 두고 넘어가는 부분은 자릅니다. 별도의 합성 또는 스키닝은 하지 않습니다.

`--section=sprite-motion`은 기존 KeyPose 세 개와 Rig 없는 두 그림의 독립 시간을 각각 확인합니다. 편집기의 미리보기는 영역을 표시하며, 실행물의 배치와 클리핑은 네이티브 RunSurface 출력으로 확인합니다.
