using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation-only. Members of a combined block whose joint broke at the map exit
    /// (ADR-009) keep their distance below the board too: the cutter feeds one member far
    /// slower than another falls beside it. A bond ends when either body is gone or when
    /// they no longer stand in the columns they were joined in.
    /// </summary>
    public sealed class OffBoardPartnerBonds
    {
        private const float ColumnEpsilon = .01f;

        private struct Bond
        {
            public PuzzlePiece Leader;
            public PuzzlePiece Partner;
            public int LeaderId;
            public int PartnerId;
            public Vector2 PartnerOffset;
        }

        private readonly List<Bond> bonds = new List<Bond>(4);

        /// <param name="partnerOffset">Joined position of the partner relative to the leader.</param>
        public void Add(PuzzlePiece leader, PuzzlePiece partner, Vector2 partnerOffset)
        {
            RemoveEnded();
            if (leader == null || partner == null)
                return;

            bonds.Add(new Bond
            {
                Leader = leader,
                Partner = partner,
                LeaderId = leader.SourcePieceId,
                PartnerId = partner.SourcePieceId,
                PartnerOffset = partnerOffset,
            });
        }

        public void Clear()
        {
            bonds.Clear();
        }

        /// <summary>
        /// The body <paramref name="piece"/> was joined to in bond <paramref name="index"/>,
        /// and the Y at which <paramref name="piece"/> still stands joined to it.
        /// </summary>
        public bool TryGetJoinedY(int index, PuzzlePiece piece, out PuzzlePiece other, out float joinedY)
        {
            Bond bond = bonds[index];
            other = null;
            joinedY = 0f;
            if (!IsAlive(bond) || (bond.Leader != piece && bond.Partner != piece))
                return false;

            Vector2 offset = bond.Partner.transform.position - bond.Leader.transform.position;
            if (Mathf.Abs(offset.x - bond.PartnerOffset.x) > ColumnEpsilon)
                return false;

            bool isPartner = bond.Partner == piece;
            other = isPartner ? bond.Leader : bond.Partner;
            joinedY = other.transform.position.y + (isPartner ? bond.PartnerOffset.y : -bond.PartnerOffset.y);
            return true;
        }

        public int Count => bonds.Count;

        private void RemoveEnded()
        {
            for (int index = bonds.Count - 1; index >= 0; index--)
            {
                if (!IsAlive(bonds[index]))
                    bonds.RemoveAt(index);
            }
        }

        private static bool IsAlive(Bond bond)
        {
            return IsAlive(bond.Leader, bond.LeaderId) && IsAlive(bond.Partner, bond.PartnerId);
        }

        private static bool IsAlive(PuzzlePiece piece, int id)
        {
            return piece != null && piece.gameObject.activeInHierarchy && piece.SourcePieceId == id;
        }
    }
}
