# Native Physics experiment

Optional authored example, not part of the common editor/core. Two independently
created Physics2D world instances follow the same logical fixed frame sequence.
CaseA and CaseB are native typed scene objects: gravity, initial Cartesian x/y,
circle radius, and restitution. The original pack owns all integration/contact
policy; the consumer draws the actual committed positions through RunSurface.
The two cases share frame control only, not body/world state. They are **not**
multiplayer sessions.

Use a host-selected disposable admission copy with all declared dependencies
inside its source root, and enable FrameRuntime in Home. Edit either case in
the normal semantic editor, save its confirmed fields and explicitly Build/Run.
Pause/Step/Resume apply to both worlds at the same logical frame boundary.
The original project and existing running revision are not changed by later
editor saves. Stop and Run the new confirmed revision to see changed parameters.
The finite diagnostic mode CONFECTORY_PHYSICS_EXPERIMENT_VERIFY=1 runs the same
native worlds without a frame surface, checks contact and closes both owners.
No keyboard injection, arbitrary placement engine or general physics solver is
supplied by this demonstration.
