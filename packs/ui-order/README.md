# UI Order 0.1

Public functions: Create() -> string, Update(state, operation, payload) -> string, Compose(state, viewport) -> string, Hit(frame,x,y) -> int[]. This common role pack publishes one ordered frame for drawing, native clipping and pointer hit testing. It has no editor dependency, native host or world-depth policy.

State is an immutable serialized value held by the consumer's UI-thread Owner. Updates return a new value; keep the old frame intact until the next composition. There are no retained global objects, subscriptions or native resources. Closing the consumer releases its value; clear explicitly retires all window state. Native controls remain consumer-owned and must be forgotten/closed when their semantic window closes.

Window budget is 32; each window has a unique positive id, integer order, global bounds, opaque/enabled/modal flags and up to 128 controls. Controls have unique positive IDs within that window and local bounds, visible/enabled flags. Focus identity is the window/control pair; equal control IDs in different windows are valid. Bounds use integer pixels, at most 8192 per dimension and bounded positions. Surface subtraction batches masks through the public BaseUI::ClipRegions contract; composed visible surfaces are bounded to 256 rectangles.

Update operations: open, close, clear, move, shape, order, controls, minimize, restore, show, hide, enable, disable, activate. Open payload includes id, bounds and optional order/flags/controls. Activate includes id and optional control; omitting control preserves that window's field focus. An optional frameRevision rejects stale frame-derived actions. Controls replaces the bounded per-window control layout and clears an ineligible retained field focus. Other operations require id and the relevant bounds/order. No operating-system editing is implemented here.

Compose returns windows in ascending Render Order and then monotonically increasing activation order. Activation never changes Render Order. Each row includes global bounds, final visible regions, input eligibility, active and retained focus, and control global bounds/regions/input eligibility. Render these rows forward; hit testing traverses the same rows backward. Native field clipping must use the published control regions. Noninteractive opaque windows occlude and block lower clicks even when disabled. Transparent panels allow clicks through empty space. A modal barrier excludes underlying windows from activation/input; windows above the barrier remain eligible. Hidden/minimized/closed windows are absent. Keyboard policy uses the frame's active window and eligible controls; a consumer must route native focus deliberately rather than use control ID alone.

Hit returns [windowID, controlID, blocked]. Empty space is [0,0,0]. An eligible opaque window body returns its id with control 0; a disabled opaque panel or modal outside returns blocked=1. Controls use final visible regions. Hit does not mutate state. Use its frame revision for the following activation and recompose once before publishing the resulting presentation. Capture and drag ownership should remain with the window that began the gesture until release/cancellation.

Run examples/ui-order-game through the ordinary CLI for independent public-contract checks of ordering, native field regions, modal/disabled blocking, focus identity, move/minimize/close/reopen, stale-frame rejection and state isolation. This consumer is headless contract validation; it is not native text or real GUI runtime coverage.

Optional window shape is a flat array of up to 256 positive rectangles in local bounds. Omission/null means the full rectangle. Compose and Hit use this same surface, so transparent corners and holes neither occlude nor block underlying controls. Move validates the retained shape against resized bounds; supply shape in the same move to replace it atomically. Optional control radius (0–128 pixels) uses public BaseUI::RoundedHit for matching rounded input geometry.

Opt-in common placement: open/reach can supply `reach:{handle:[localX,localY,w,h],minimum:[visibleW,visibleH]}`; `workarea:{bounds:[x,y,w,h]}` updates available surface geometry. `drag:{id,bounds}` is a user position gesture and cannot resize; `move` remains programmatic geometry/resize. Placement delegates to public WindowPlacement contracts; no anchor math lives in ordering/hit logic. `reach:null` opts out. Windows without this policy retain their previous unrestricted geometry. Stable decimal window ID is the placement key: reuse it only for the same semantic window's reappearance. Close/minimize/hide suspend dependent placement while native/Owner cleanup remains consumer-owned; restore/show/open reapply it. Clear drops placement identities as well as UIOrder state. Workarea, recovery and drag preserve field focus and activation serial. Header drag consumers should activate with retained field focus rather than the header's control zero. See ../window-placement/README.md for anchor, fold, reference, safety and identity limits.

Composed rows expose additive placement `contact` metadata from WindowPlacement’s actual anchor classifier. Consumers may highlight the contacted own edges while dragging; ordering, hit masks and native field bounds are unchanged. No signature change or separate snap heuristic is introduced.

Placement contact may additionally map own edges to matching target edges with `targetEdges`; existing consumers still draw `edges` from the final classifier result. Displayed bounds remain the UI/native layout source; the opaque placement state retains unconstrained intent across safety clamping. UIOrder signatures and focus/order policies are unchanged.

### Optional native authoring layout

The additive `PanelLayout` and `ControlLayout` schemas expose the existing
integer rectangle/order/control identity data as ordinary typed project
declarations. The local reconstructed editor shows a data-only visual
projection of selected objects of those exact schemas. Panel position,
size and render order and relative control geometry share the canonical
object drafts; explicit Save uses the ordinary target-only atomic delta
path. The preview does not claim to execute Compose/Hit or the native
window-placement/shape/modal policies.

`ControlLayout.Panel` is a schema-constrained object reference;
`ControlLayout.Action` is an implementation reference of the optional
typed `Activate(int value)->int` contract, not an automatic runtime call.
An actual application declares its Module/provider bindings and explicit
dispatch policy. The acceptance application uses two typed provider
contexts and the original UIOrder Compose/Hit with BrowserWasm
RenderInput/Window/HostLoop. No renderer or event implementation executes
on authoring Save. These are opt-in schemas, not fields required in every
project or a general arbitrary event ABI.

## Optional canvas screens

A project can declare named ScreenLayout objects (Width, Height), CanvasLayout panels and ButtonLayout children. Use the native object ID as the persistent key. Name is a display label. Id is the immutable positive numeric hit route. Panel IDs are unique across the layout and button IDs within the owning panel. A button references a CanvasLayout via Panel and a typed Activate implementation via Action. Image is empty or a canonical managed PNG reference `{"id":"…","hash":"…"}` produced by the owner picker. No file paths or image bytes go into the widget declaration.

Call `Arrange(elements, viewport, panels, buttons)` with the linked elements array encoded as JSON, two actual pixel dimensions and the explicit linked object IDs. The calling application chooses the initial ScreenLayout. Round the sum of absolute offset and parent extent × Anchor% minus widget extent × Pivot% once per placement. Ties round toward positive infinity. Panels and buttons compose in ascending Order, with ordinal object ID as the tie breaker. The existing Compose and Hit contracts apply to the returned frame. The pack does not load pictures or dispatch events. Consumers render the clipped regions and own their resources and input binding.

See `examples/widget-screens`. The bounded editor profile admits a single group of up to 64 direct project declarations including screens and at most 32 panels. The original PanelLayout and ControlLayout schemas remain separate.

CanvasLayout, ButtonLayout, TextLayout, ImageLayout and EmbeddedLayout declare their anchor and pivot percentages as doubles. Each schema uses one numeric profile across both axes and any maximum endpoints. Existing packs with the integer profile keep their original field types, integer editing, and journal values. The editor does not migrate a registered pack or its journal. Use the matching declarations and Arrange implementation together when supplying a new pack.

The five widget schemas also have an independent numeric profile for X, Y and all four margins. Use doubles at 0.01 pixel increments together, or retain the original integer declarations. Keep widths, heights, inner padding and gaps integral. Switching the inspector between outer and inner spacing only changes which fields are visible. Stack cursors accumulate fractional insets in hundredths. Preview, painting and input use the resulting integer rectangles.

The manual diagram uses a 0.1 percentage point pointer step. It snaps to the endpoints, quarters, and thirds on the double profile. Translating a range tests its centre and both edges. The editor retains the double values of 100/3 and 200/3 through the typed numeric transport. The rounded diagram labels never become build inputs. Arrange and preview round only the final pixel edges or fixed-position difference. Integer profiles use whole percentage points and only representable stops.

### Nested canvases and stretched axes

For the extended profile, CanvasLayout.ParentId is 0 at the viewport or the stable numeric Id of another linked CanvasLayout. The panel list supplied to Arrange includes descendants. Reject cycles, missing parents and duplicate IDs. Never derive an identity from display names, layer numbers or array positions. The original fixed profile is accepted with its original schema. If updating a pack explicitly, supply the new fields on the participating objects. The editor does not rewrite a project to upgrade its pack.

Each axis is independent. AnchorX and AnchorY are the minimum percentage. AnchorMaxX and AnchorMaxY use -1 for the old fixed point. An equal endpoint also means fixed. For a larger maximum, use the anchor interval within the immediate parent. Add the leading margin to the near edge and subtract the trailing margin from the far edge. Use MarginLeft, MarginRight, MarginTop and MarginBottom in pixels. Each is in [-8192,8192]. Legacy integer insets retain their nonnegative pair sum constraint in the anchor profile. The fractional profile can extend past the parent. Limit the extent to 8192 before ancestor clipping. Both edges round to nearest pixel with ties toward positive infinity. Fixed offsets, extents and pivot stay authored when stretched. Collapsed rectangles do not paint or receive taps.

Each sibling group sorts by Order then ordinal semantic ID. A subtree stays inside its parent's stacking context. Arrange converts that traversal to native window layers and clips to ancestors using existing shapes and BaseUI.ClipRegions. A later opaque button cuts its rectangle from earlier panel subtrees. The resulting frame uses the existing Compose and Hit contract. The sample paints buttons as opaque rectangles under any Image. This profile does not define translucent or rounded widget masks.

### Child slots in CanvasLayout

A panel chooses its children's arrangement independently of its own slot. The original pack without Layout still places children on a canvas. The extended contract adds Layout, Gap, GridColumns and PaddingLeft, PaddingRight, PaddingTop and PaddingBottom. Spacing is 0–8192 pixels and GridColumns is 1–64. A panel and a button can be siblings. Resolve both in a single ordered list before producing native panel and control rectangles.

- `canvas` uses the padded rectangle for all children.
- `row` and `column` reserve fixed extents and gaps on the main axis. A fixed child shifts within its slot by its offset plus its own extent times the anchor minus pivot fraction. Each stretched child reserves its two margins and receives an equal share of the remaining nonnegative space. Cross-axis anchors use the padded rectangle.
- `grid` fills rows from left to right with equal tracks on each axis after subtracting gaps. A short last row leaves vacant slots. Child anchors, margins, offsets and pivots apply within each cell. Ancestor panels still clip the result.

Shared track edges round to the nearest pixel, with half pixels rounded up. This also governs odd extents. Moving a child exchanges its Order with the neighboring sibling, preserving IDs and the subtree. Vertical grid movement advances one row without shifting intervening children. Intrinsic content sizing and proportional fill weights are outside this profile.

### Scrollable panels

For scroll-capable CanvasLayout schemas, Layout additionally accepts `scroll-x` (row), `scroll-y` (column) and `scroll-free` (canvas). ScrollContentWidth and ScrollContentHeight are minimum pixels on the enabled axes, 0–8192. Zero requests the measured extent. A stack measures its direct children, gaps and padding. A free canvas solves direct anchored child edges against the content rectangle. The viewport is the minimum and 8192 is the per-axis layout cap. No persistent position is added to a project object.

The original Arrange entry uses zero offsets. For a running session, `ArrangeScrolled` accepts flat triples of numeric panel Id, x and y, initially empty. Keep the clamped positions from the returned frame's optional scroll rows after every draw, including resizes. A panel's slot stays fixed while its children move inside it. The resulting window and control regions drive both rendering and Hit. `Scroll` takes this same frame, the press coordinates, content displacement and a wheel flag. It chooses the nearest scroll ancestor of the visible hit. Empty output means no matching panel. The caller consumes even a clamped scroll gesture without pressing the underlying control.

The sample opts in with FrameControl.EnableScroll after EnableTap when a scrollable panel is linked. Wheel values are bounded and carried with the existing paired coordinates under the same publisher, pixel digest, resize and input acknowledgement checks. A drag is committed on release. Input while another command awaits acknowledgement is not queued.

### PressedBinding

A project declares one PressedBinding per action. Its stable ID identifies the action. Button references a ButtonLayout with an existing typed Activate implementation. The legacy single KeyCode holds one exact physical code (such as KeyA, Digit1, Enter or ArrowLeft), optionally prefixed with Ctrl+, Alt+, Shift+, Meta+ in that order. Each modifier appears at most once. For example Shift+KeyA and Ctrl+Shift+KeyA are distinct, and neither matches KeyA. Unmodified bindings keep their original string. Capture and the game surface sample the modifier flags at keydown without retaining a held-key state across focus changes. The key selects only an approved binding in the running snapshot. A frame run accepts up to 32 distinct configured keys. Sound is empty or the canonical managed resource ID and SHA-256 pair. Volume is an integer percentage from 0 to 100. The project links the implementation and consumes the confirmed binding at runtime. See examples/widget-screens for the FrameControl, RunSurface and RunAudio flow.

A keyboard action can instead fire once on release. Its KeyCode uses the exact logical route `released:Ctrl+KeyA` for a Ctrl+A release, for example. Bare chords continue to fire on press. The chord remains unique across both phases. The focused game surface remembers the original chord until the main key goes up, even if a modifier goes up first. Blur, pause or session teardown cancels pending releases. Mouse bindings use Mouse0 through Mouse4 (left, middle, right, back, forward) with the same modifier order and phase prefix. For example `released:Shift+Mouse0` captures Shift+left on down and fires on release only inside the same focused game surface and viewport. Moving five or more logical image pixels cancels a pending release, even on a return trip. A press fires immediately and cannot be undone by a later drag. An exact mouse binding consumes that gesture instead of sending a second UIOrder tap. Unmatched primary clicks and touch retain the native tap and scroll path. Wheel motion is distinct from the middle button. No held-key timer or additional transport message is involved.

Multiple physical inputs share one action, button, sound and trigger. The authoring value of KeyCode can be a compact v1 JSON string, for example `{"v":1,"trigger":"released","bindings":[{"id":"primary","code":"Shift+KeyA"},{"id":"ba2f8937001145178319a25f7bc12d13","code":"Ctrl+Mouse0"}]}`. An original single chord has the implicit action-local ID `primary`. Added bindings have distinct lowercase 32-digit hexadecimal IDs. Changing the chord preserves the ID. Removing a sibling never renumbers survivors. Empty bindings leave only button hit testing. The trigger is `pressed` or `released` for the whole action. The draft and journal store the complete set in one field. The limit is 1024 characters per action and 32 unique physical chords across the layout, irrespective of trigger.

Keyboard bindings may include an optional `layout` field. The v923 layouts are `us` (default), `ko`, `de`, `fr` and `jp`. For example, `{"id":"primary","code":"Shift+KeyA","layout":"fr"}` displays Shift+Q. Key glyphs, editor language and text input never determine the approved route. Saving just the layout retains the binding ID and code. A mouse binding cannot carry keyboard metadata. A change back to US can reuse the original single string when only the primary binding remains. The editor map and desktop Play share the keycap table. Modifiers remain chord flags. System shortcuts, keyboard firmware and IME handling can prevent browser key events, even for a key shown in the map.

For the desktop frame path, Build projects one logical key per action into the native data. The approved Play window and embedded preview map only the snapshot's configured chords to that action's first qualified key. A button with no physical inputs registers a private logical key for native taps only. The application receives one event through the existing FrameControl queue. It cannot distinguish aliases by the logical key. Source packages keep the authoring value. Standalone consumers outside this desktop input path must supply their own device mapping.

In the focused Play surface, a highlighted, underlined label identifies a held physical binding. This state is independent of the delivery receipt. The first down for a configured main key fixes its chord until up or cancellation. Duplicate downs do not fire another press or replace an armed release. Simultaneous main keys are tracked separately. Holding a key introduces no repeat trigger, transport message or frame wait.

In Home, open the project and select the input actions in Finder → UI 배치. Choose **직접 추가** for a new binding or **변경** on a specific binding to load its device, physical code, layout and modifiers. Select a key or one of the five mouse buttons on the diagram. You can also change only the modifiers. Switching devices clears the main code, so choose a new one before applying. **입력 받기** captures a physical candidate and **그림에서 직접 선택** returns to manual editing. Escape cancels manual editing. During capture, Escape itself is a candidate, so use **취소** to cancel. **적용** updates the private draft. Use the existing checked Save to commit the chosen actions before building for Play.

The editor accepts standard Gamepad buttons 0 through 16 from the device diagram or the expanded capture monitor. The physical codes are `GamepadButton0` through `GamepadButton16`, with no keyboard modifiers or layout metadata. Use the same press and release triggers as for keys. The binding stores neither device identity nor vendor labels. Axes and nonstandard devices remain observational only in the editor.

The focused desktop Play surface samples approved button routes once per browser animation frame when exactly one connected pad reports the standard mapping. Digital pressed is active, and analog button values enter at 0.65 and stay active down to 0.45. A button already down in the first sample must be released before a new gesture. Blur, device loss, ambiguous devices and reconnects cancel armed edges without synthesizing a release. Sampling can miss transitions shorter than a sample. Held highlighting does not add a native level query or a repeating action.

The region-enabled PressedBinding adds integer TrimStartSample and TrimEndSample and Boolean Loop. The default is 0, 0, false. Screen editing displays seconds and rounds to nearest source sample at 16000 Hz. An empty end means the source tail. These fields are owner-controlled with the sound reference. The previous four-field schema remains valid with its original pack. Updating a pack does not rewrite existing project files.

The caption-enabled binding adds optional content in StandardCaptions and ClosedCaptions. An empty string disables a track. Each nonempty string stores the v923 track subset `mode` (none, single, segments), `single` and `cues`. Direct captions have source text, text and a speaker with mode none or text and a text value. Cues also carry a stable ID and start/end in original WAV seconds, minimum interval 0.01 seconds. Turning a track off retains both modes' content. Each track is one owner-controlled revision target with the existing 1024 UTF-16 unit limit including metadata and up to four cues. The earlier binding contracts are still recognized. Language, sentence, noun and runtime variable references are not interpreted as literals.

With the optional Confectory.Language profile, the caption source can also be `sentence` with a `sentenceId`, and a speaker can have mode `word` with a `wordId`. These reference linked local Sentence and Noun objects respectively. Retained direct text is available on switching back to manual input, never used as an implicit translation. Selection and audition do not select a definition for Save. The application resolves references using the built linkage before calling RunAudio.

### Text widgets in screen layouts

For projects using the screen profile with the matching `TextLayout` schema, the owner can open a panel from Finder → UI 배치 → ＋ 텍스트. Enter a widget name and a separate line of display text. 생성 저장 creates the declaration. Subsequent edits use the same selected layout Save and Undo as the other controls. A line can be empty or have up to 160 UTF-16 units. The display text is literal, including markup characters. It never resolves an identically named language definition.

Pass each linked text object ID with the other leaves to ArrangeScrolled. Its positive immutable Id is unique among controls inside the panel identified by ParentId. The output uses the existing ordered controls and clipped regions, with input disabled for text. Keep the button action list separate. Consumers can call `TextMask(text, width)` for an 8-bit coverage mask (base64, width × 24, top down, 1–8192 pixels wide). Center the strip vertically and blend inside the control regions. Cache by text and computed width. Empty lines and widths up to 8 pixels have no coverage. The desktop implementation uses system Pango/Cairo on Linux and GDI on Windows. Glyph availability and metrics depend on installed fonts. The widget-screens consumer shows how to draw these labels into RunSurface. An existing custom renderer must opt in to drawing them.

### Button display text

A screen-profile button can declare `data Text = "";` with the extended ButtonLayout schema. In Home, select its panel in Finder, open UI 배치 and select the button. Change 표시 글자 and 그림 · 스프라이트 together, then save the layout. The display line uses the same 160 UTF-16 unit limit and plain-text rules as TextLayout. The name identifies the widget in the editor. An empty caption shows no text in the game. Existing schemas without this field and buttons without a local Text value keep their original visual and input contracts. Opening them does not insert a value or offer an unsupported edit.

Use the resolved control bounds for the background, optional image and centered literal, in that order. `AlignedTextMask(text, width, true)` centers the line using the system layout engine. The original `TextMask(text, width)` still provides left alignment. Clip the mask with the button regions and cache by text, width and alignment. The widget-screens consumer uses immutable per-run text and alignment, so only the width needs rechecking within each control. The caption never enters the hit list or owns a separate Action.

### Image decorations

For the screen profile with the exact `ImageLayout` schema, import a managed PNG in Home, then use Finder → UI 배치 → panel → ＋ 이미지. Choose a name and picture, then 생성 저장. Select the image to edit 그림 표시 방식 and 배율. The `Image` field holds the approved project asset ID and hash or the empty string. A button's image and Action stay on the button.

Pass linked image IDs with the other leaves. `ImageBounds(bounds, original, fit, display, scale)` returns a centered paint rectangle in logical pixels. Use `contain` for the largest aspect-preserving fit, `stretch` for the widget's aspect ratio or `fixed` for the two display dimensions in pixels. Apply scale 0.01–16 once. The display dimensions and scaled fixed output are limited to 1–8192 per axis. The slot stays unchanged. Sample the original raster only where the result intersects the visible control regions.

When `ArrangeScrolled` returns a `paint` array, draw its rows in order instead of drawing `windows`. Each row supplies a panel ID, background regions and controls with absolute bounds and clipped regions. This preserves the order of images and nested panels even when an image has transparent pixels. Use the original frame for Hit and Scroll. Image controls never handle input. See the widget-screens consumer for an implementation.

### Image content sizing

On an ImageLayout that declares `SizeToContent`, choose 크기 방식 → 내용에 맞춤. Older schemas keep their existing slot behavior. The layout editor updates the width and height drafts together with the sizing, picture or presentation fields. Saving the layout commits this set once. The host checks the proposed dimensions against the approved PNG metadata or the specified dimensions. An empty source keeps the last dimensions in the two fit modes.

For `contain` and `stretch`, multiply the original PNG dimensions by the scale, round to the nearest integer (ties up) and clamp each axis to 1–8192. Pass scale 1 to ImageBounds for these content-sized slots. For `fixed`, apply the same calculation to the specified display dimensions and let ImageBounds scale those unscaled display dimensions once. Clip after positioning. Neither viewport changes nor changes to a parent resize the saved PNG.

ArrangeScrolled reserves the resulting extent on the stack axis. A grid retains equal tracks, with the image positioned within its cell. A content-sized image with a ranged anchor uses its pivot to choose the anchor point within the range. The widget-screens consumer reuses its composition until the viewport or scroll changes.

### Referencing another canvas

On projects with the optional EmbeddedLayout schema, the Home owner can select a canvas in Finder, open UI 배치 and choose ＋ 다른 UI under a panel. The dialog lists eligible top-level canvases. 생성 저장 creates one visual instance. Pick 원본 UI to reconnect an instance and save the layout to commit edits. Changes to referenced descendants affect every instance. Instance position, sibling order and sizing remain local to that placement.

SourceUI is a typed reference to a linked project CanvasLayout. The source root's authored Width and Height define its native viewport. Its own parent-relative transform only applies to the original window. ScreenLayout presets select outer viewports. Content sizing reserves the native dimensions. Fixed or stretched slots scale the clipped native surface independently along each axis, then clip it against the parent. Containment and reference edges must remain acyclic. Composition admits up to 256 expanded panel visits and 8,847,360 native pixels across distinct source roots.

Include referenced roots in the panel list and EmbeddedLayout IDs in the leaf list passed to ArrangeScrolled. In paint order, a control with sourcePanel draws the corresponding native layers in sources within its bounds and regions. The widget-screens consumer shares inactive rasters and separates the one active path during a draw. This creates no second button bindings or input windows.

### Reusable UI documents

A linked project CanvasLayout can declare a nonempty `DocumentTitle` and `ParentId = 0` to serve as a source document. Its own Width and Height are the viewport. It paints only through EmbeddedLayout, never as an additional main window or hit target. Without that data field a regular root retains its original main-window behavior, including when referenced. Projects with earlier CanvasLayout schemas need no migration. Document titles may repeat. The panel Name remains unique and SourceUI still references the exact qualified declaration, never the title or panel number.

From Finder open UI 배치, search UI 문서 or choose ＋ 다른 UI under a panel. With the instance selected, 이 배치의 원본 열기 enters the source viewport. 돌아가기 restores the previous selection and comparison settings. Only explicitly checked edits in the active scope are submitted. Navigation and filtering are local. On authoring-enabled projects with the full CanvasLayout contract and a linked screen, the project owner can select ＋ UI 문서, enter a title and a reference width and height (1–8192 px), then select 생성 저장. This explicitly creates an empty root in one native declaration transaction. Choosing a source or cancelling the dialog has no save effect. A second document with the same title gets a distinct panel name and declaration ID. Use ＋ 다른 UI to place it separately. Group Undo applies to saved field edits such as title and reference width. It does not remove the declaration. The editor only previews these instances. Game input is handled by the running application.

### Reordering widgets in the layout tree

In UI 배치, drag a widget name to the upper or lower quarter of a row to place it before or after that sibling. Drop in the middle of a panel to append a child. Escape cancels. Only panels can become screen roots. A document root stays fixed. A button retains its qualified Panel reference type and its action. Other children use the parent's immutable numeric Id. Parent changes preserve authored offsets, anchors, pivots and sizes. Canvas uses those values in the destination coordinate system. Stacks and grids recalculate slots from sibling order.

The editor rotates Order values within the destination or uses a free integer on insertion. It will decline a move that would silently select another unchecked draft. Check the affected items and use 배치 변경 저장 to submit the changes together. Multi-field moves use the existing grouped Undo. Dragging does not submit a revision or change the running game.

### Pointer input in referenced canvases

Use `HitPath(frame,x,y)` on the exact ArrangeScrolled frame that was displayed. Unembedded frames delegate to `Hit`. The result starts with the same three integers (panel, control, blocked). An embedded hit appends each containing panel ID and placement ID in outside-to-inside order. Both IDs are needed because control IDs are unique within a panel. The path is transient and belongs to this frame. Keep the legacy `Hit` interface for window-only consumers.

The canvas profile walks final paint layers backwards. It checks clipped regions, skips text and image decorations, and stops at the first button or opaque panel. For a reference, sample the destination pixel centre relative to the *unclipped* slot and enter the source surface at that whole pixel. Repeat for every level. Use the complete hit path for press/release equality and feedback. Dispatch one existing binding by the leaf panel/control pair only after that check succeeds. Keyboard actions have no placement path. Do not write focus, highlight or capture into the source.

This covers rectangular UIOrder canvases and buttons. It does not extend native modal/rounded window semantics to embedded surfaces. Window-only frames still use the original window hit.

### Scroll positions in occurrences

Pass the full frame into `Scroll`. It resolves the visible leaf via `HitPath`, then matches its panel and complete placement path to the nearest scroll owner. A clamped inner scroll remains consumed. A scrollable ancestor can contain other documents, including ones without their own scroll owner. Wheel steps are content units. Drag displacement is converted from viewport pixels into the scroll owner's units using the cumulative horizontal and vertical scale.

Keep all `id,x,y` triples returned by `Scroll` and normalize them from the next arranged frame as before. Negative IDs in scroll rows are opaque, run-local slots for occurrences. Positive IDs continue to represent top-level document tree panels. Each nested row also has the source panel ID and placement path. Slots are assigned in immutable sibling order including fully clipped slots, so a resize does not reassign an offset. Clear the triples with the run. Never persist them to declarations.

For referenced controls, `sourcePanel` identifies the original source. Resolve the paint raster in `sources` by `surface` if present, falling back to `sourcePanel` for earlier frames. Different placements can share an identical composition until their visible content diverges. Cache keys are valid for one composition only.

### Copying a widget in UI 배치

Choose **복제** on a tree row or press Ctrl/Cmd+D with that row focused. Review the number of widgets and choose **복제 묶음 저장** or cancel with Escape. The owner copies the confirmed subtree in one journal revision. The original drafts stay in the browser. A copy has fresh declaration and layout IDs. Its internal Panel and ParentId links point to the new parents. External SourceUI, image, Sprite and Action references retain their original targets. A separate PressedBinding remains attached to its original button.

The editor reserves the next sibling position using the same Order and ordinal ID comparison as Arrange. If the slot is unavailable without editing another widget, the operation is refused. A group accepts at most 16 widgets and respects the layout limits. A standalone document root is outside this command. **위젯 복제 Undo** applies to the latest copy revision and protects dirty copies. A game must consume the linked UIOrder declarations to include new controls. The widget-screens acceptance fixture discovers linked buttons and checks their action against its declared provider.

### Content-sized labels

In UI 배치, choose 내용에 맞춤 on a TextLayout or ButtonLayout with the optional sizing fields. The editor measures the literal locally. Width and Height remain authored values for other modes. A single nonempty line uses the desktop mask's 16px font, four pixels on each side and 24 rows. Empty content has a one-pixel minimum. An approved button raster shares the label's slot. Take the larger extent per axis, allowing for a sprite's pivot. The surrounding slot limits each dimension before positioning. Picture fitting and input still use the resulting rectangle.

A desktop renderer calls UIOrder.MeasureLabel once per content-sized label after resolving the approved text and pictures. Pass an empty array for text alone, the decoded pixel dimensions for a PNG, or those dimensions and the pixel origin for a cropped sprite. Add the resulting integer pair as labelPixels to that element in the transient input to ArrangeScrolled. See examples/widget-screens/MainBody.csbody. Do not persist measurements in project data or edit the approved linkage file. A missing measurement fails explicitly. A renderer changing the displayed text or picture at runtime must invalidate its own measurement and layout. Browser font selection and shaping can differ from the Linux Pango and Windows GDI providers.

### Anchor edits in content canvases

A widget can declare the optional pair `CanvasFitWidth` and `CanvasFitHeight`. The UI picker initializes both to −1, which requests the ordinary edge calculation. A value from 0 to 8192 is that child's contribution to the content extent along one axis. It is neither the viewport nor the child's displayed size. Earlier declarations with neither field retain edge calculation. A partial pair is invalid.

On a position-based axis inside a content-sized free canvas or a free scroll region, the inspector records the child's previous contribution when it rebases the offset for an anchor or pivot change. Other children, padding, minimum scroll lengths and the viewport can still determine the final extent. Edits to position, length or insets discard the affected contribution. Reparenting, changing sizing or editing the content resets both. A stretched axis uses its actual insets. A content-sized embedded document whose source length changed skips the previous contribution on that axis.

Use UI 배치 to edit references and geometry together. The two fields are part of the widget's checked Save and group Undo. Loading a preview, dragging the scroll view or resizing a game window writes no layout state. The game resolves only approved values with ArrangeScrolled.
