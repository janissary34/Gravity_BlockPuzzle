# ADR-010: Deterministic simulation core

## Status

Accepted (2026-12-10; map exit & outcome joined 2026-12-11; drag & release joined
2026-12-11). Gravity, map-exit admission, map-exit destruction counters,
level win/result evaluation, drag stepping, and canonical release snapping all
live in the pure C# simulation core (`Core/Simulation`).

## Context

The grid was already the only authority on where pieces are, but the rules ran
on animation timing. Gravity skipped columns while a release snap or a fall
tween played, refused a fall that could visually catch another, kept a piece
`Falling` until its tween ended, and a dragged piece could not enter a falling
piece's visual sweep. The same moves played at a different speed could end in a
different board.

## Decision

* Rules move into plain C# under `Core/Simulation`. These files may not use the
  Unity API, randomness or the clock (`Tests/Editor/CorePurityTests`).
* Rules the core does not own yet (piece modifiers, reveal areas, shredder
  support) are read through `IBoardRuleQueries`, implemented by `PrototypeBoard`.
  Answers depend on committed state only.
* `BoardSimulationResolver.ResolveToRest` interleaves `GravityResolver` and
  `MapExitResolver` to steady state:
  * each pass settles gravity (`GravityResolver.ResolveToRest`, lowest landing
    first, smallest piece id on ties);
  * then selects the next eligible `Placed` piece whose footprint touches row
    `0` in an unfrozen shredder lane and whose hanging branches drop clear
    (`MapExitResolver.TrySelectNextExit`, lowest world cell `Y` first,
    smallest piece id on ties);
  * clears the exiting piece from `GravityBoardGrid`, transitions it to
    `OpenFreefall`, breaks its joints, and notifies `IBoardRuleQueries` to
    apply Frozen Shredder countdown, Box progress, and logical Key/Scissor
    consumption before the next gravity/exit pass (Ice counter decrements and
    thaw wait until shredder cutter entry);
  * an iteration bound (`pieces x (fineRows + 4)`) stops a rule loop with an
    error log.
* Board rules (`PrototypeBoard.CanMovePiece`, `IsLandingSupportedByShredder`,
  `MapExitResolver`) never inspect `PieceGridFallView.IsAnimating` or off-board
  `BlockShredder` physics bodies.
* Presentation never delays a rule:
  * moves play in commit order; consecutive moves for one piece coalesce into a
    single smooth target (or extend a running fall via `RetargetReleaseTo`);
  * `BlockShredder.BeginCommittedOpenFreefall` starts off-board visual descent
    after the piece reaches its exit pose (or immediately when already there);
  * while a piece falls visually above an active off-board body or slower fall
    in shared columns, `PieceGridFallView` clamps its visual Y above the lower
    visual (`UpdateFallingVisualFloors`) and non-exiting settling holds wait
    with a timeout (`MaxOffBoardVisualWaitSeconds`) so visual queues never
    overlap or deadlock; the floors come from `FallVisualFloorPlanner`, which also
    counts held settling pieces and release-snap pieces as lower visuals and keeps
    the falling members of one combined block rigid (presentation only);
  * an off-board freefall body that overlaps a lower off-board body is lifted
    only up to the first non-empty board cell above it; whatever overlap
    remains waits in place until the lower body moves away, so a block dropped
    into a shredder queue under an obstacle never enters the obstacle;
  * drag priority wins at all times: dragging across a falling or held piece
    clears the visual floor clamp and finishes it at its committed landing;
  * a piece grabbed mid-fall or mid-snap shows its committed cells at once;
  * Key/Lock flights, Scissor/Rope flights, and Ice counter decrements/thaw
    (`DestroyedPieceCount` / `RefreshFreezeState`) run when the exiting piece
    enters the shredder cutter (`cutterSeamY`), while Key/Scissor ids are marked
    consumed immediately at map exit so Box content spawned in the same resolve
    step starts unlocked.
* Simulation runs on events (`WakeUpGravity`, occupancy changes, game state,
  entrance lock) with zero idle polling in `FixedUpdate`.
* `BoardOutcomeResolver` (`Core/Simulation/BoardOutcomeResolver.cs`) owns
  authoritative Win (`LogicallyWonPendingPresentation` / `Completed`) and
  Failure (`UndefusedBombRemoved`, `BombExpired`, `TimeExpired`) rules plus
  `IsFinalRemainingPiece` and `CanResumeAfterTimerExpiry`:
  * once zero playable pieces (`Spawned`, `Placed`, `Dragging`, `Falling`,
    `HandoffToPhysics`) remain and no reveal content is pending, logical win
    is locked (`logicalWinLocked`, pausing level timer countdown and blocking
    timer-expiry failure even while `OpenFreefall`/`Shredding` visuals finish);
  * `GameState.LevelComplete` triggers when all pieces reach `Despawned` and no
    reveal content remains, keeping `WinPanel`/voxel presentations unobstructed.
* `DragMoveResolver`, `DragSessionState`, and `ReleaseSnapResolver`
  (`Core/Simulation`) own fine-grid drag stepping, `1:1` blocked-axis corner
  beveling (`AxisDeadzoneTicks = 1310`), overhanging corner handling, legal
  remainder clamping, orthogonal group traversal (`CanTraverseGroupTo`),
  canonical release snapping, fallback restoration, and pending canonical
  resettle rules using exact `1/65536` fine-cell integer fixed-point ticks
  (`DragSessionState.FixedScale = 65536`) with zero floating-point accumulation
  drift across frame splits. `PuzzleDragController` adapts Unity pointer deltas
  into fixed ticks and renders sub-cell offsets purely as presentation.
* Determinism is guaranteed at the move-script level: the same fine-cell or
  fixed-tick drag steps, releases, booster uses and external events (lock or box
  opening) in the same order give the same board. Raw pointer input sampled on
  different frames is not covered.

## Consequences

* Board falls and shredder exits happen as soon as space/counters open; the
  support-stack batching, boundary capture polling, and `CanMovePiece` /
  map-exit physics-overlap coupling are gone.
* Grabbing an animating piece makes it jump to its landing.
* Off-board `OpenFreefall`/`Shredding` bodies and `PieceGridFallView` affect
  visual clamping/queueing only.
* The shredder queue is not board state (decided 2026-12-16, Level 25). Cells
  an exiting piece's body still covers visually are free to the rules, so a
  player may drag or drop a block there; it briefly overlaps the queue body and
  waits above it. Blocking those cells would need a deterministic core
  reservation (and solver state for it), which was rejected for now.
* Box content moved by gravity is released through
  `RevealAreaCoordinator.NotifyPieceMovedByGravity` instead of a `Falling` check.
