# ADR-011: An exited block's footprint stays reserved while its shredder body covers it

## Status

Accepted (2026-12-18). Supersedes the "shredder queue is not board state" bullet
of ADR-010 (decided 2026-12-16, Level 25).

## Context

The map exit clears the grid at once, so cells that an exiting block's off-board
body still covers were free to the rules. A player could drag or drop another
block into the queue body and it overlapped visually (BUGFIX_STATUS A2).

## Decision

* On a runtime map exit (`PrototypeBoard.OnPieceCommittedMapExit`, only when a
  live `PuzzlePiece` exists) `GravityBoardGrid.TryReserveExitedFootprint` marks
  the exit footprint `Reserved` for the exited piece, which stays off board. The
  commit stays deterministic; headless simulations and the solver skip it and
  keep treating the footprint as empty.
* Reserved cells already block placement, drag and grid gravity. A piece resting
  on them keeps its fine-cell Y (`OpenFreefall` joins `HandoffToPhysics` and
  `Shredding` as shredder support).
* `ExitedFootprintReservations` (owned by `PrototypeBoard`, ticked from its
  `Update` only while a reservation exists) only ever releases: a cell is freed
  once the body's cells no longer overlap it, never before the body leaves the
  grid-fall exit pose (`PhysicsProfile != Grid`); everything is freed when the
  body is gone or after `ShredderConfig.ExitedFootprintMaxSeconds`. Every
  release wakes gravity. A release is a monotonic "cell cleared" event in the
  same family as ADR-006's key arrival.
* The map exit itself ignores these reservations: a hanging branch above them does
  not hold its piece back (`MapExitResolver`), because the exited body leaves first
  and the freefall order keeps the follower above it. Otherwise a nested L hung on
  the exit row until the body below was fed (Level 5). A reservation of a piece still
  on board (Rocket) keeps blocking.
* `ShredderConfig.ReserveExitedFootprint` switches the whole behaviour off.

## Consequences

* A block cannot be dragged through, or dropped into, the exit footprint of a
  block still on its way into the shredder; it waits on top and falls as rows
  clear. Stacks behind an exiting block wait for it, as before visually.
* A body that is lifted above its exit footprint by a queue below it is not
  covered; the presentation clamp (A1, ADR-010) still keeps it out of obstacles.
* A leaked reservation would block cells, so the timeout and the body-gone
  check are mandatory safety nets.
* The solver is unaffected: it treats the footprint as empty at once, which only
  makes it slightly optimistic by the body's descent time.
