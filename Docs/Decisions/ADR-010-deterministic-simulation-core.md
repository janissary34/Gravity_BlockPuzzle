# ADR-010: Deterministic simulation core

## Status

Accepted (2026-12-10). Gravity is in the core; map exit, win/result and drag
follow in later steps of the same plan.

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
* `GravityResolver.ResolveToRest` settles gravity in one step: lowest landing
  first, smallest piece id on ties, until nothing can fall. A commit bound of
  pieces x fine rows stops a rule loop with an error log.
* A moved piece is `Placed` at its landing at once. Grid gravity does not enter
  `Falling`; `PieceGridFallView.IsAnimating` says whether its fall still plays.
* The vacated path is open at once. Presentation never delays a rule:
  * moves play in commit order; a second move of a falling piece extends its
    running fall;
  * a dragged selection that crosses a fall's remaining sweep finishes that fall
    at once;
  * a piece grabbed mid-fall or mid-snap shows its committed cells at once;
  * a new fall's start speed is bounded by the falls below and above it in a
    shared column, so falls do not overlap on screen.
* Gravity resolves on events. Until map exit joins the core, `FixedUpdate`
  requests a resolve every step while off-board freefall bodies exist, because
  `CanMovePiece` still refuses landings that overlap them.
* Determinism is guaranteed at the move-script level: the same fine-cell drag
  steps, releases, booster uses and external events (lock or box opening) in the
  same order give the same board. Raw pointer input sampled on different frames
  is not covered.

## Consequences

* Board falls happen as soon as space opens; the support-stack batching,
  shared-column waiting and retarget planner are gone.
* Grabbing an animating piece makes it jump to its landing.
* The map-exit visual gate checks `IsAnimating` instead of `Falling`.
* Box content moved by gravity is released through
  `RevealAreaCoordinator.NotifyPieceMovedByGravity` instead of a `Falling` check.
