# ADR-007: A Rope opens when its last Scissor's flight arrives

## Status

Accepted

## Context

A Rope piece is held by up to ten ropes, each cut by one Scissor piece. While
any rope is uncut the Rope cannot move, like an unopened Lock. Several Scissors
can be destroyed close together (one shredder feed after another, a Rocket, a
Hammer), so several Scissor flights may be in the air towards the same Rope.
Key/Lock already defines a presentation-to-gameplay arrival contract (ADR-006)
for a single Key; its presentation owns one flight renderer only. The mechanic
must also coexist with Key/Lock in one level without sharing state.

## Decision

* Scissor/Rope is a separate mechanic: `PieceSpecialBlockType.Scissor` and
  `Rope`, a separate `RopeScissorCoordinator` (owned by `PrototypeBoard`, reset
  with the level) and a separate presentation, `RopeBadgePresentation`. Key/Lock
  code paths are unchanged.
* The ADR-006 arrival contract is generalised per rope: the coordinator
  consumes a Scissor on the board's authoritative piece-destruction
  notification, then each Rope holding that rope plays a flight. The rope is
  cut only when **that** flight, including its closing snip, completes
  (`OnComplete` reports the Scissor id).
  The Rope stays `IsRopeLocked` until its last rope is cut; then gravity wakes.
* If a flight cannot be presented (no sprite, no band, frozen, no free slot,
  no `TweenConfig`) the rope is cut immediately. Flights are killed only when
  the Rope leaves the board or its ropes are all released, where no cut is
  required, so no timeout or polling is needed.
* `RopeBadgePresentation` keeps a fixed-capacity array of band and flight
  entries with callbacks allocated once, so concurrent flights never overwrite
  each other. Bands keep a fixed layout slot (from the authored rope order), so
  remaining bands do not move when one is cut.
* The coordinator depends on `IRopeScissorPiece`, not on `PuzzlePiece`, so its
  rules are unit-tested without Unity objects.
* Hammer on a locked Rope cuts every remaining rope at once (same rule as a
  Lock); the released Scissors are consumed and their icons break on any
  Scissor piece still on the board, which becomes a normal piece. Ice always
  breaks first. A Rope spawned after some of its Scissors were consumed starts
  with those ropes cut.
* Scissor flight and band break reuse the `TweenConfig` Key flight and Lock
  break values, so both mechanics feel the same and have one tuning owner.

## Consequences

* A Rope's opening time follows the last Scissor's flight, which stays short.
* Up to ten bands and ten flights borrow the Rope piece's own pooled ice
  slots; slot exhaustion degrades to an immediate cut with a warning.
* Authoring mistakes (no links, duplicates, missing ids, a Scissor on several
  Ropes or on none) are warned by the level editor and
  `LevelBoardSnapshotRuntimeValidator`; runtime ignores duplicate or extra
  links instead of failing.
