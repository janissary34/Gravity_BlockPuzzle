using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Pieces
{
    /// <summary>
    /// The Scissor/Rope contract a piece exposes to <see cref="RopeScissorCoordinator"/>.
    /// Each piece owns its own Scissor and rope state; the coordinator only
    /// decides when a rope may be cut. Implemented by <see cref="PuzzlePiece"/>.
    /// </summary>
    public interface IRopeScissorPiece
    {
        /// <summary>True for a Scissor piece whose Scissor has not been consumed.</summary>
        bool IsScissor { get; }

        /// <summary>A Scissor piece's own authored Piece Id; null for other pieces.</summary>
        string ScissorLinkId { get; }

        /// <summary>True while at least one rope of this Rope piece is uncut.</summary>
        bool IsRopeLocked { get; }

        bool HasActiveRope(string scissorId);

        /// <summary>Appends this piece's uncut rope Scissor ids to <paramref name="buffer"/>.</summary>
        void CopyActiveRopeIds(List<string> buffer);

        /// <summary>
        /// Removes the Scissor icon so its flight can start and returns where
        /// the flight begins. Called once, when the Scissor piece is destroyed.
        /// </summary>
        Vector3 DetachScissorBadgeForFlight();

        /// <summary>Its rope was cut without it (Hammer): the Scissor icon breaks in place.</summary>
        void BreakScissorBadge();

        /// <summary>
        /// Starts a Scissor flight to the rope cut by <paramref name="scissorId"/>.
        /// <paramref name="onArrived"/> runs only when that flight completes.
        /// Returns false when no flight can be presented; the caller must then
        /// cut the rope immediately.
        /// </summary>
        bool TryBeginScissorArrival(string scissorId, Vector3 worldStart, Action<IRopeScissorPiece, string> onArrived);

        /// <summary>Cuts one rope. Returns false when nothing changed.</summary>
        bool TryCutRope(string scissorId);

        /// <summary>
        /// Cuts every remaining rope at once (Hammer) and appends their Scissor
        /// ids to <paramref name="releasedScissorIds"/>. Returns false when
        /// nothing changed.
        /// </summary>
        bool TryReleaseAllRopes(List<string> releasedScissorIds);
    }
}
