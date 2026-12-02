# ADR-007: Frozen shredder sections gate map-exit admission

Status: accepted.

## Context

Levels need parts of the bottom shredder row that stay closed until enough
pieces are destroyed (like the ice counter), with more than one independent
section per level and a Hammer interaction. Pieces must not slip into a closed
column, and the wheels must visibly stop.

## Decision

* A section is authored data (`FrozenShredderSectionDefinition`) in coarse board
  columns. `FrozenShredderCoordinator`, a plain class owned by `PrototypeBoard`,
  owns the runtime counters; the level asset is never written at runtime.
* The gate lives in the established admission owner, `ShredderCatchZone`: any
  exposed bottom-row cell in a frozen fine column (or, for the physics island,
  any cell) rejects admission. No second admission path, reservation, or
  collider is introduced; the full-width wheel row and single catch zone stay.
* Counters fall on the existing `PrototypeBoard.NotifyPieceDestroyed` path
  (shredder, Rocket, final Hammer cell) and on a Hammer hit through
  `BoardTargetResolver`, mirroring the closed Box target.
* Thaw is immediate in gameplay and wakes grid gravity. Wheels, overlay, and
  tweens only observe the counter (ADR-001).

## Consequences

* A piece partly over a frozen column waits on the bottom row; the player can
  slide it onto an open column or wait for the thaw.
* If every column is frozen, only the Hammer can open the shredder; the editor
  and runtime validators report this as a deadlock.
* The overlay is a pooled presentation object; a missing prefab removes only
  the cover art.
