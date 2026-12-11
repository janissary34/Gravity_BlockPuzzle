using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Pieces
{
    /// <summary>
    /// Owns the per-level Scissor/Rope state. A Rope piece carries up to
    /// <see cref="PieceDefinition.MaxRopeScissorCount"/> ropes, each cut by one
    /// Scissor piece. When a Scissor piece is destroyed its Scissor flies to
    /// the Rope and cuts only its own rope on arrival (ADR-006 arrival
    /// contract, generalised in ADR-007). Each Rope piece owns its own rope
    /// list; this coordinator only records consumed Scissors and decides when
    /// a rope may be cut. Independent of <see cref="KeyLockCoordinator"/>.
    /// <see cref="PrototypeBoard"/> owns the instance.
    /// </summary>
    public sealed class RopeScissorCoordinator
    {
        private readonly HashSet<string> consumedScissorIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> launchedFlightScissorIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> scissorIdBuffer = new List<string>(PieceDefinition.MaxRopeScissorCount);
        private readonly Action wakeGravity;
        private readonly Action<IRopeScissorPiece, string> scissorArrivedHandler;

        public RopeScissorCoordinator(Action wakeGravity)
        {
            this.wakeGravity = wakeGravity;
            scissorArrivedHandler = HandleScissorArrived;
        }

        public void Reset()
        {
            consumedScissorIds.Clear();
            launchedFlightScissorIds.Clear();
            scissorIdBuffer.Clear();
        }

        public bool IsScissorConsumed(string scissorId)
        {
            return !string.IsNullOrEmpty(scissorId) && consumedScissorIds.Contains(scissorId);
        }

        /// <summary>
        /// Marks a Scissor id as logically consumed when the Scissor exits the
        /// map in the simulation core, so Ropes revealed in the same step
        /// start cut. Visual flight launches once shredding begins.
        /// </summary>
        public void ConsumeScissorId(string scissorId)
        {
            if (!string.IsNullOrEmpty(scissorId))
                consumedScissorIds.Add(scissorId);
        }

        /// <summary>
        /// Consumes a destroyed Scissor piece's Scissor and sends it to every
        /// active Rope piece holding its rope. Ropes not yet on the board
        /// (inside a Box) are created already cut, through <see cref="IsScissorConsumed"/>.
        /// </summary>
        public void NotifyPieceDestroyed<TPiece>(IRopeScissorPiece destroyedPiece, IReadOnlyList<TPiece> activePieces)
            where TPiece : class, IRopeScissorPiece
        {
            if (destroyedPiece == null || !destroyedPiece.IsScissor ||
                string.IsNullOrEmpty(destroyedPiece.ScissorLinkId) ||
                !launchedFlightScissorIds.Add(destroyedPiece.ScissorLinkId))
                return;

            consumedScissorIds.Add(destroyedPiece.ScissorLinkId);

            string scissorId = destroyedPiece.ScissorLinkId;
            Vector3 flightStart = destroyedPiece.DetachScissorBadgeForFlight();
            if (activePieces == null)
                return;

            bool anyOpenedImmediately = false;
            for (int index = 0; index < activePieces.Count; index++)
            {
                TPiece ropePiece = activePieces[index];
                if (ropePiece == null || ReferenceEquals(ropePiece, destroyedPiece) ||
                    !ropePiece.IsRopeLocked || !ropePiece.HasActiveRope(scissorId))
                    continue;

                // Without a presentable flight the rope must still be cut.
                if (!ropePiece.TryBeginScissorArrival(scissorId, flightStart, scissorArrivedHandler) &&
                    ropePiece.TryCutRope(scissorId) && !ropePiece.IsRopeLocked)
                    anyOpenedImmediately = true;
            }

            if (anyOpenedImmediately)
                wakeGravity?.Invoke();
        }

        /// <summary>
        /// A Hammer hit cuts every remaining rope of a locked Rope piece. Their
        /// Scissors are consumed and every linked Scissor still on the board
        /// loses its icon and becomes a normal piece. Returns false when the
        /// Rope could not be opened. Gravity is woken by the Hammer.
        /// </summary>
        public bool TryBreakRopeWithHammer<TPiece>(IRopeScissorPiece ropePiece, IReadOnlyList<TPiece> activePieces)
            where TPiece : class, IRopeScissorPiece
        {
            scissorIdBuffer.Clear();
            if (ropePiece == null || !ropePiece.TryReleaseAllRopes(scissorIdBuffer))
                return false;

            ConsumeAndBreakScissors(ropePiece, activePieces);
            return true;
        }

        /// <summary>
        /// Defensive path mirroring <see cref="KeyLockCoordinator.NotifyLockCarriedAway"/>:
        /// a still-locked Rope leaving the board consumes its remaining
        /// Scissors, whose pieces become normal pieces. The Rope itself stays
        /// locked until it despawns.
        /// </summary>
        public void NotifyRopeCarriedAway<TPiece>(IRopeScissorPiece ropePiece, IReadOnlyList<TPiece> activePieces)
            where TPiece : class, IRopeScissorPiece
        {
            scissorIdBuffer.Clear();
            if (ropePiece == null || !ropePiece.IsRopeLocked)
                return;

            ropePiece.CopyActiveRopeIds(scissorIdBuffer);
            ConsumeAndBreakScissors(ropePiece, activePieces);
        }

        private void ConsumeAndBreakScissors<TPiece>(IRopeScissorPiece ropePiece, IReadOnlyList<TPiece> activePieces)
            where TPiece : class, IRopeScissorPiece
        {
            for (int idIndex = 0; idIndex < scissorIdBuffer.Count; idIndex++)
            {
                string scissorId = scissorIdBuffer[idIndex];
                if (!consumedScissorIds.Add(scissorId) || activePieces == null)
                    continue;

                for (int index = 0; index < activePieces.Count; index++)
                {
                    TPiece scissorPiece = activePieces[index];
                    if (scissorPiece == null || ReferenceEquals(scissorPiece, ropePiece) ||
                        !scissorPiece.IsScissor ||
                        !string.Equals(scissorPiece.ScissorLinkId, scissorId, StringComparison.Ordinal))
                        continue;

                    scissorPiece.BreakScissorBadge();
                }
            }

            scissorIdBuffer.Clear();
        }

        private void HandleScissorArrived(IRopeScissorPiece ropePiece, string scissorId)
        {
            if (ropePiece != null && ropePiece.TryCutRope(scissorId) && !ropePiece.IsRopeLocked)
                wakeGravity?.Invoke();
        }
    }
}
