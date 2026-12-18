using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Shredder
{
    /// <summary>
    /// Owns the board cells an exited piece's off-board body still covers (ADR-011).
    /// The reservation is committed with the map exit, so the rules stay deterministic.
    /// It is only ever released: cell by cell as the shredder body leaves each cell,
    /// or all at once when the body is gone or a safety timeout elapses. Every release
    /// wakes gravity so pieces above can fall into the freed cells.
    /// </summary>
    public sealed class ExitedFootprintReservations
    {
        private struct Entry
        {
            public int PieceId;
            public float StartTime;
        }

        // A body edge that only grazes a cell must not keep it reserved.
        private const float OverlapEpsilon = .02f;

        private readonly List<Entry> entries = new List<Entry>(8);
        private readonly List<Bounds> bodyBounds = new List<Bounds>(16);
        private readonly Func<int, PuzzlePiece> findBody;
        private readonly Action wakeGravity;

        public ExitedFootprintReservations(Func<int, PuzzlePiece> findBody, Action wakeGravity)
        {
            this.findBody = findBody;
            this.wakeGravity = wakeGravity;
        }

        public bool HasReservations => entries.Count > 0;

        /// <summary>Forgets every entry; the grid is rebuilt together with the board.</summary>
        public void Clear()
        {
            entries.Clear();
        }

        /// <summary>Reserves the footprint the piece just vacated. Changes nothing when it cannot.</summary>
        public bool TryReserve(LevelBoardSnapshot snapshot, PieceModel piece, float now)
        {
            if (snapshot == null || piece == null || !snapshot.Grid.TryReserveExitedFootprint(piece))
                return false;

            entries.Add(new Entry { PieceId = piece.Id, StartTime = now });
            return true;
        }

        public void Tick(LevelBoardSnapshot snapshot, GravityLevelDefinition level, float now, float maxSeconds)
        {
            if (entries.Count == 0 || snapshot == null || level == null)
                return;

            bool releasedAny = false;
            for (int index = entries.Count - 1; index >= 0; index--)
            {
                Entry entry = entries[index];
                if (!snapshot.TryGetPiece(entry.PieceId, out PieceModel model))
                {
                    entries.RemoveAt(index);
                    continue;
                }

                PuzzlePiece body = findBody(entry.PieceId);
                bool bodyGone = body == null || !body.gameObject.activeInHierarchy;
                if (bodyGone || now - entry.StartTime >= maxSeconds)
                {
                    releasedAny |= ReleaseAll(snapshot.Grid, model);
                    entries.RemoveAt(index);
                    continue;
                }

                // Until the body leaves its exit pose (grid fall presentation still
                // running) it has not started descending, so nothing is clear yet.
                if (body.PhysicsProfile != PiecePhysicsProfile.Grid)
                    releasedAny |= ReleaseCellsLeftBy(snapshot.Grid, level, model, body);

                if (!snapshot.Grid.HasReservedCells(model))
                    entries.RemoveAt(index);
            }

            if (releasedAny)
                wakeGravity?.Invoke();
        }

        private static bool ReleaseAll(GravityBoardGrid grid, PieceModel model)
        {
            bool released = false;
            for (int index = 0; index < model.LocalCells.Count; index++)
                released |= grid.TryReleaseReservedCell(model.GetWorldCell(index), model.Id);
            return released;
        }

        private bool ReleaseCellsLeftBy(
            GravityBoardGrid grid,
            GravityLevelDefinition level,
            PieceModel model,
            PuzzlePiece body)
        {
            body.GetActiveCellBounds(bodyBounds);
            float half = .5f / Mathf.Max(1, level.subdivisions);
            bool released = false;
            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                GridCoordinate cell = model.GetWorldCell(index);
                Vector2 center = GravityLevelGridCoordinates.FineCellToWorld(level, cell);
                if (!IsCoveredByBody(center, half))
                    released |= grid.TryReleaseReservedCell(cell, model.Id);
            }

            return released;
        }

        private bool IsCoveredByBody(Vector2 cellCenter, float half)
        {
            for (int index = 0; index < bodyBounds.Count; index++)
            {
                Bounds bounds = bodyBounds[index];
                if (bounds.min.x < cellCenter.x + half - OverlapEpsilon &&
                    bounds.max.x > cellCenter.x - half + OverlapEpsilon &&
                    bounds.min.y < cellCenter.y + half - OverlapEpsilon &&
                    bounds.max.y > cellCenter.y - half + OverlapEpsilon)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
