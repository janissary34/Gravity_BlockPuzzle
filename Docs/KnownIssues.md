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

## L-block atlas art misalignment (Level 11, Level 24)

The L blocks look wrong because of painted pixels, not geometry. `BB_3x2_L_D`
(`Assets/Art/BrickBlocks.png`, rect x=1198 y=1382, 465x310) draws its upper
vertical arm about 4 px right of the 310 px module boundary and 145 px wide
instead of 150-151 px, so its studs miss the lower module and leave a wide inner
gap. `BB_2x2_C` (rect x=54 y=1369, 310x310) has an 8 px inner-arm gap against
2-3 px on the outer edge. The `_ShineMask` atlas `BrickBlocks_Dark.png` shares the
rects. Grid footprints and the 155 px-per-module rect scale are correct
(`Tests/Editor/BrickAtlasDiagnosticsTests`); the fix is a repaint of those two
sprites in both atlases, not code.

## LevelSequence slots with missing level assets

`Assets/Resources/LevelSequence.asset` entries 89 and 99 reference GUIDs
(`2875ae192fd2c4ab2814d71d56c0a574`, `fe03ea92ed24640f5837500aeda67f52`) that no
longer match any asset; the campaign `.meta` GUIDs were regenerated in commit
`6744f2f80`. `Level88.asset` and `Level91.asset` exist but are not in the sequence.
Reassign the two slots in the LevelSequence inspector to the intended levels.

## Shredder debris ignores ShredderConfig

`BlockShredder` and `ShredderDebrisParticleSystem` share one GameObject in Scene1.
`BlockShredder.Awake` calls `debrisParticleSystem.Configure` before the debris component
has cached its `ParticleSystem` in its own `Awake`, so `Configure` returns early and the
debris runs with the settings authored in the scene (measured in the Editor: material
`Sprites-Default`, 1000 particles, local space) instead of `DebrisMaterial`,
`DebrisLifetime`, `DebrisGravityModifier` and the rest. Fixing the order changes how the
debris looks, so it needs a visual check.

## Level73 can reach a dead end

Status: accepted by the level owner on 2026-12-27.

About 26% of the simulated plays (without the plays that jam on purpose) end in a
board that cannot be won, above the 2% limit in `LevelDesignSkill.md`. The joined
two-cell pieces on both sides wedge in the narrow middle. Trimming one cell from four of
them removes the dead end but shortens the solution from 20 to 11 moves (`03da9897`),
so the original board was restored.

## Level 5 (`Layout_Cig`) shows mechanics before their introduction

* **Since:** `344e7621` (2026-12-28) added ice, bombs, a key/lock pair and the Hard tag to the hook level.
* **Effect:** The ice, bomb and key/lock introduction popups no longer resolve at levels 16, 23 and 66, level 5 resolves the ice popup instead, and the x2 reward button unlocks at 5 instead of 14.
* **Evidence:** Four `FeatureMilestoneTests` cases fail (levels 5, 16, 23, 66). The solver found no solution within its default budget, which proves nothing either way.
* **Fix:** Put an obstacle-free, easy level back at 5 (the original board is in `a3491a91`).
