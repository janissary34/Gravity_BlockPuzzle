# ADR-008: A combined block leaves the map as one group

## Status

Superseded by ADR-009 (2026-12-09)

## Context

Map-exit freefall used to be per piece. When the lowest member of a combined
block reached the exit, it entered `OpenFreefall` alone and its joints broke.
The partner stayed on the grid, fell later and entered freefall slower, so a
gap opened in the air. At the cutter the lower piece slowed to the feed speed
and the partner landed on it again, so the block looked joined, split and joined
again. The spring view travelled with the lower piece through all of this.

## Decision

* When a joint-group member reaches the map exit, the whole group leaves if
  every member's exposed branches rest on the exit lane, or have a clear drop
  (empty cells or other members) down to an open, unfrozen lane column
  (`ShredderCatchZone.ContainsMapExitGroupFootprint`).
* `BlockShredder` reserves every member, and
  `PrototypeBoard.TryEnterOpenFreefallGroupAtMapExit` clears all their grid
  footprints and enters `OpenFreefall` in one step. All members use the same
  entry speed. A failure after admission rolls the reservation back.
* Joints stay intact in freefall. Members share a `FreefallGroup` key. After the
  per-piece descent limits, every member is set to the slowest allowed speed,
  and members do not treat each other as obstacles.
* Each member's joints break when it is captured at the cutter. Its springs
  move to the feed and release near the cutter, as for any shredder handoff.
* If the group cannot leave together (for example a member rests on an
  obstacle, floor outside the exit lane, another piece, or is movement-locked),
  no member leaves at the map exit; the whole group stays intact on the grid
  with its joints unbroken until freed or split by a booster.

## Consequences

* Joints can now exist between pieces that have no grid footprint. Joint
  consumers on the grid (gravity planning, drag, Hammer, Rocket) never see them,
  because the whole group is off the grid.
* Upper members can be over board cells while in freefall. The existing
  off-board blocked-row projection keeps grid pieces out of those cells.
* A group where no single member passes the per-piece exit check (members that
  rest only on each other at the exit row) is not admitted. This matches the
  behaviour before this change.
