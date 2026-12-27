# ADR-012: A held partner keeps a combined block on the board

## Status

Accepted (2026-12-25). Amends ADR-009. Amended by ADR-013: a loose piece between the
members does not hold them up when it can come down with them.

## Context

ADR-009 let any member on the exit row leave alone, also when its partner rested
on an obstacle. On Level 14 a block left from under one member, the pair dropped,
the partner landed on the obstacle and the other member was torn off and followed
the queue. The shredder is drawn below the exit row, so to the player the block
split in the air for no reason. The queue itself played no part: the same member
left without one.

## Decision

* A member leaves only while every partner could come down behind it
  (`MapExitResolver.CanPartnersFollow`). A partner is held up by a wall, a piece
  outside the group, a frozen or missing shredder lane, a closed Box, or its own
  Ice, Lock or Rope. While one is, no member leaves and no joint breaks.
* When all can follow, ADR-009 is unchanged: members leave one by one, the joint
  breaks at the map exit and the spring snaps at the cutter line.
* The held-piece push (`IsExitEligibleWhileHeld`), `LeavingPartnerDropPlanner` and
  the solver's wall check (`SolverEscapeCheck`) use the same rule.

## Consequences

* A partner is never left behind on an obstacle. The player has to move the block
  to where all of it can come down, or break it with a booster.
* A level where only one member of a block fits the way out cannot be won without
  boosters; the solver reports the block as trapped.
* All 44 campaign levels with combined blocks were solved under both rules on
  2026-12-25: 40 are solvable under both, and four (HUD 40, 46, 55, 89) exceed the
  solver's budget under both, so nothing is known about them.
