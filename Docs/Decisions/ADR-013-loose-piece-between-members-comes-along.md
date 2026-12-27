# ADR-013: A loose piece between the members of a combined block comes along

## Status

Accepted (2026-12-26). Amends ADR-012.

## Context

ADR-012 counted every piece outside the group as something that holds a partner up.
On Level 84 a block freed from its ropes rested on the lowest member of a combined
block and held up its highest one. The lowest member stood on the exit row but
stayed, because its partner was "held up"; the loose block could not fall, because
it rested on that member. They held each other up and nothing left the board.

## Decision

* `MapExitResolver.CanPartnersFollow` follows the chain down instead of stopping at
  the first outside piece. A loose piece below a partner joins the descent together
  with its own partners and has to pass the same checks: resting, not locked, open
  shredder lanes, no wall below, no closed area on the way.
* When any piece of that chain is held up, ADR-012 is unchanged: no member leaves
  and no joint breaks.
* The pieces still leave one by one (ADR-009). `GravityResolver` already drops such
  an interlocked stack together.
* The loose pieces are drawn attached to the leaving member like its partners
  (`DetachedJointPartner.WasJoined` is false for them). Below the board only former
  partners keep their distance.

## Consequences

* Two combined blocks that rest on each other leave as well.
* Every piece that joined the descent can really finish it: the shapes in all levels
  are solid from top to bottom in each column, so there is always a lowest piece
  with nothing below it. A C-shaped piece that opens sideways would break this and
  needs its own rule first.
