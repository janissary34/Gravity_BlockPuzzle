# Known Issues

Only verified unresolved issues belong here. Update or remove an entry in the same change that resolves it.

## Joint spring placement for uncalibrated sprites

The 28 `BrickBlocks` atlas sprites and the generated straight sprites
(`BrickBlock_3x1_Generated`, `BrickBlock_1x3_Generated`, including `SpriteDrawMode.Tiled`
4x1/1x4 and joined bars) have measured stud layouts in `JointAnchorConfig.asset`.
Other atlases or non-simple/unauthored sprites may still fall back to legacy seam-offset
placement. The manually adjusted `Spring Calibration Example` supplied approximate
reference-fit points. Runtime alignment, including vertical joins, has not yet been
visually validated on device. Editing the example does not automatically update those
reference-fit points.

## Runtime-created pin objects

Status: architectural debt; current behaviour is functional.

Board background, frame, map collision, obstacles, and reveal presentations now
use authored assets or prewarmed typed pools (`LevelRuntimeRoot`, `RevealAreaPool`,
`JointSpringPool`). Generated pin objects still retain their older runtime-construction paths.

Do not extend that path. Migrate pin objects to authored or prewarmed adapters in a
separate change while preserving pin collision behaviour.

## Mid-drag shredder capture guards

Status: guarded in the simulation core (`MapExitResolver`).

Starting a drag moves every joint-group member to `Dragging`
(`PrototypeBoard.TryBeginPieceDrag`). Both `MapExitResolver` (which admits only
`Placed` models) and `PrototypeBoard.CanAdmitToMapExit` skip `Dragging` / `IsSelected`
pieces and their held partners, and the legacy `ShredderCatchZone` map-exit gate has
been removed, so held groups cannot be torn mid-drag.
