# ADR-009: A combined block member leaves the map alone

## Status

Accepted. Supersedes ADR-008. Amended by ADR-012: a member stays while a partner is
held up, so a partner is no longer left behind on an obstacle.

## Context

ADR-008 sent a whole joint group into freefall together, and kept the group on
the grid when it could not leave together. The designer wants the opposite: when
one member reaches the shredder, its spring breaks and only that member is
shredded. The partner stays.

## Decision

* `BlockShredder.TryCapturePiece` treats a joint-group member like any other
  piece. If it passes `ShredderCatchZone.ContainsMapExitFootprint`, only that
  member enters `OpenFreefall`.
* `PrototypeBoard.TryEnterOpenFreefallAtMapExit` breaks the member's joints at
  once. The spring view rides down with the member and snaps when it reaches
  the cutter line (amended 2026-12-10; it used to snap at map exit).
* A partner is not an exit surface. A hanging branch over a partner fails the
  clear-drop check, so the member stays on the grid.
* The group freefall path (`ContainsMapExitGroupFootprint`,
  `TryEnterOpenFreefallGroupAtMapExit`, `FreefallGroup` lockstep, cutter joint
  break) is removed.

## Consequences

* A partner above the leaving member is freed and falls under grid gravity; it
  may reach the exit later and leave on its own.
* A partner that falls after the leaving member is drawn attached to it until the
  ride ends (amended 2026-12-23, `LeavingPartnerRidePresenter`). Before, it waited
  for each freed row, so the pair visibly split and met again at the cutter. The
  rules above are unchanged.
* Members that both left keep their distance while the cutter feeds one of them
  (amended 2026-12-24, `OffBoardPartnerBonds`), so a member beside a taller one is
  shredded slightly later than its own free fall would allow.
* Freefall pieces never carry gameplay joints; only the spring view travels to
  the cutter line.
