# ADR-003: Tunnel Content Activation

## Status

Accepted.

## Context

Tunnel contents are authored as `PieceDefinition` values under a `BoxRevealDefinition` (the existing serialized name). Before this decision, a Box rendered those definitions as presentation-only previews and rented all real `BlockPiece` roots only after its final opening animation completed. That made a visually exposed lower-row block unavailable to normal board gravity.

The board grid remains the single authority for occupancy, movement, gravity, shredding, and collision legality. A shutter image, preview renderer, collider, or world transform cannot independently authorize gameplay.

## Decision

The `RevealAreaCoordinator` owns one runtime content record for every hidden Box definition. The record is keyed by its authored list index and is the sole source of whether that definition has rented a real gameplay root.

`BoxRevealAreaView` reports a monotonic, normalized shutter exposure value through an explicit presentation-to-gameplay boundary. The coordinator compares that value with the complete authored footprint of each unactivated definition. It may activate a definition only after every block cell is exposed. A multi-cell definition is never split. Contents joined by authored joints (a combined block) form one activation group: the group activates in a single board batch only when every member is fully exposed, and the board resolves the authored joints whose two endpoints are in that batch. Joints between hidden content are therefore never resolved at level start; `ConfigurePieceJoints` covers only initially active pieces. The Level Editor keeps a joint valid when both endpoints belong to the board or to the same Box/Elevator, so locking a Box (which moves its pieces into `hiddenPieces`) preserves the joints of its content. The board performs the same atomic pooled-root, grid-placement, model-registration transaction used by final reveal activation.

An activation record is marked active only after that transaction succeeds. Final rupture activates only records still inactive. This makes an early-activated or moved root the same object that survives final unlock; no second root can be created for it.

The normal Tunnel preview remains the recessed representation of an activated item while that item is inside a partially open Tunnel. Its real root exists and owns grid occupancy, but its renderers are hidden. Exposure releases that root only to the normal grid-gravity planner; it never grants player input while the root remains inside the Tunnel. A legal downward gravity path commits the root out of the Tunnel, where it permanently resumes normal rendering and gameplay. Pool despawn always clears this temporary presentation lease.

While a Tunnel is not fully unlocked:

* no content inside the Tunnel can begin a drag;
* an activated content piece participates in gravity only when its complete footprint is exposed; its legal path may leave the Tunnel but cannot enter a shutter-covered cell;
* an activated content blocked below remains recessed, hidden, and non-draggable inside the Tunnel;
* the opened rows are normal board space for every piece (dragged or falling), except the cells where not-yet-activated content stands; shutter-covered rows stay solid, and a piece already under the shutter (legacy authoring) is held until it is exposed, and may move off hidden content it was authored on;
* Hammer and Rocket targeting reject every content record belonging to the still-partial Tunnel.
* the Tunnel itself remains a Hammer/Rocket target: Hammer lowers its counter by one; Rocket completes final unlock at take-off and carries the Box view away with its counter unchanged.

After full unlock, all remaining definitions activate and every Box-specific movement, gravity, targetability, and presentation restriction is released.

A final rupture can find its remaining content without room: a content piece that was exposed and dropped earlier may rest on cells that a still hidden definition needs. The Tunnel then stays closed with its counter at zero and waits. The coordinator tries the final activation again on every board change, but only once all cells of the inactive definitions are empty, so nothing is polled and no partial batch is placed. `HeadlessRevealAreas` follows the same rule; without it the Tunnel would never open and the level could not be won.

Gravity wakes whenever the shutter exposes another row, not only when content activates. Activation rounds the moving shutter slightly earlier than the movement rule does; without the second wake-up, content that activated a frame before its row became passable would hang in the opening.

## State transitions

| Event | Content record | Gameplay root | Preview / rendering | Movement and gravity |
| --- | --- | --- | --- | --- |
| Tunnel locked | Inactive | Absent | Recessed preview, shutter-covered | No interaction; Shut rows and hidden content cells are a virtual obstacle |
| Shutter fully exposes a definition | Activated inside Tunnel | Rented, placed, registered, `Placed` | Preview remains recessed; real renderers hidden | Normal grid gravity may plan only a legal downward exit; input remains disabled |
| Gravity blocked below | Activated inside Tunnel | Same root, `Placed` | Real root hidden; matching preview remains | Non-draggable and held by the grid support |
| Gravity commits an exit | Activated outside Tunnel | Same root | Normal root presentation permanently restored | Normal gravity and input apply; it may re-enter opened rows |
| Shutter advances | Unchanged | Same root | Other previews update normally | No lifecycle reset or duplicate activation |
| Final rupture | Remaining inactive records activate | Existing roots preserved | Final callback clears Tunnel presentation leases | All Tunnel restrictions release after final activation |
| Final rupture without room | Remaining records stay inactive | Existing roots preserved | Tunnel stays closed at zero | Restrictions stay until a later board change frees every needed cell |

## Consequences

The shutter exposure callback is intentional and documented: it communicates a monotonic visual aperture value, while the coordinator owns all activation and gravity-rule mutations. No gameplay rule reads renderer bounds, colliders, or transforms as authority.

Tunnel virtual-obstacle checks apply the same cell rule to every model (opened row and no hidden content). Gravity planning continues to use the same per-candidate movement predicate, preserving the closed-Tunnel deadlock and tunnelling protections. Elevator virtual occupancy must count only not-yet-activated Tunnel definitions; activated roots are already visible in the board snapshot and must not be mirrored as stale authored occupants.
