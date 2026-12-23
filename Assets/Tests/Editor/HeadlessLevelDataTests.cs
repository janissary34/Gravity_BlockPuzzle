using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// The solver's scene-free level data must describe the same opening board
    /// as <see cref="LevelBoardSnapshotBuilder"/>, without touching the asset.
    /// </summary>
    public sealed class HeadlessLevelDataTests
    {
        [Test]
        public void EveryCampaignLevel_OpensWithTheSameBoardAsTheSnapshotBuilder()
        {
            int loadedLevels = 0;
            foreach (GravityLevelDefinition level in HeadlessTestLevels.LoadCampaign())
            {
                loadedLevels++;
                GravityLevelDefinition copy = Object.Instantiate(level);
                LevelBoardSnapshot expected = LevelBoardSnapshotBuilder.Build(copy);
                SimulationBoardState actual = SimulationBoardState.Create(HeadlessLevelDataBuilder.Build(level));

                AssertSameGrid(level.name, expected.Grid, actual.Snapshot.Grid);
                AssertSamePieces(level.name, expected, actual.Snapshot);
                AssertAuthoredBoardJoints(copy, expected, actual.Joints);
                Object.DestroyImmediate(copy);
            }

            Assert.That(loadedLevels, Is.GreaterThan(90), "The campaign sequence did not load.");
        }

        [Test]
        public void EveryCampaignLevel_IsLeftUnchangedByTheBuilder()
        {
            foreach (GravityLevelDefinition level in HeadlessTestLevels.LoadCampaign())
            {
                string before = JsonUtility.ToJson(level);
                bool wasDirty = EditorUtility.IsDirty(level);
                HeadlessLevelDataBuilder.Build(level);
                Assert.That(JsonUtility.ToJson(level), Is.EqualTo(before), level.name);
                Assert.That(EditorUtility.IsDirty(level), Is.EqualTo(wasDirty), level.name);
            }
        }

        [Test]
        public void EveryCampaignLevel_KeepsEveryHiddenPieceAndContainedJoint()
        {
            foreach (GravityLevelDefinition level in HeadlessTestLevels.LoadCampaign())
            {
                HeadlessLevelData data = HeadlessLevelDataBuilder.Build(level);
                int authoredPieces = 0;
                foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
                {
                    if (piece != null && piece.cells.Exists(cell => cell.type == PieceCellType.Block))
                        authoredPieces++;
                }

                Assert.That(data.Pieces.Count, Is.EqualTo(authoredPieces), level.name);
                Assert.That(data.Joints.Count, Is.EqualTo(level.joints.Count), $"{level.name}: a joint was dropped.");
            }
        }

        [Test]
        public void UnlockedBox_CapturesItsPiecesLikeTheRuntime_WithoutMutatingTheLevel()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 4);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("outside", 0, 0));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("inside-a", 8, 8));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("half-inside", 4, 8, 2));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("inside-b", 12, 8));
            level.boxes.Add(new BoxRevealDefinition
            {
                areaId = "box",
                bounds = new RevealAreaBounds(8, 8, 8, 8),
                targetShredCount = 2,
                hiddenPieces = new List<PieceDefinition> { HeadlessTestLevels.CreateBlock("hidden", 8, 12) }
            });

            HeadlessLevelData data = HeadlessLevelDataBuilder.Build(level);

            Assert.That(level.pieces.Count, Is.EqualTo(4), "The builder must not move authored pieces.");
            Assert.That(level.boxes[0].editorLocked, Is.False);
            Assert.That(level.boxes[0].hiddenPieces.Count, Is.EqualTo(1));

            level.LockUnlockedBoxes();
            Assert.That(data.Boxes.Count, Is.EqualTo(1));
            Assert.That(data.Boxes[0].TargetCount, Is.EqualTo(2));
            Assert.That(data.Boxes[0].ContentSlots.Count, Is.EqualTo(level.boxes[0].hiddenPieces.Count));
            for (int index = 0; index < level.boxes[0].hiddenPieces.Count; index++)
            {
                HeadlessPieceData content = data.Pieces[data.Boxes[0].ContentSlots[index]];
                Assert.That(content.Name, Is.EqualTo(level.boxes[0].hiddenPieces[index].name));
                Assert.That(content.BoardPieceId, Is.EqualTo(HeadlessPieceData.Hidden));
            }

            SimulationBoardState state = SimulationBoardState.Create(data);
            Assert.That(state.Snapshot.Pieces.Count, Is.EqualTo(level.pieces.Count));
            for (int index = 0; index < level.pieces.Count; index++)
                Assert.That(data.Pieces[index].Name, Is.EqualTo(level.pieces[index].name));
            Object.DestroyImmediate(level);
        }

        [Test]
        public void Links_ResolveByAuthoredPieceId_AndIceAppliesToEveryBlockType()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(6, 4);
            PieceDefinition key = HeadlessTestLevels.CreateBlock("key", 0, 0);
            key.specialBlockType = PieceSpecialBlockType.Key;
            key.frozenMoveCount = 3;
            PieceDefinition lockPiece = HeadlessTestLevels.CreateBlock("lock", 4, 0);
            lockPiece.specialBlockType = PieceSpecialBlockType.Lock;
            lockPiece.lockKeyPieceId = "key";
            PieceDefinition scissor = HeadlessTestLevels.CreateBlock("scissor", 8, 0);
            scissor.specialBlockType = PieceSpecialBlockType.Scissor;
            PieceDefinition rope = HeadlessTestLevels.CreateBlock("rope", 12, 0);
            rope.specialBlockType = PieceSpecialBlockType.Rope;
            rope.ropeScissorPieceIds = new List<string> { "scissor", "", "scissor", "key" };
            PieceDefinition unlinkedLock = HeadlessTestLevels.CreateBlock("unlinked", 16, 0);
            unlinkedLock.specialBlockType = PieceSpecialBlockType.Lock;
            PieceDefinition plain = HeadlessTestLevels.CreateBlock("plain", 20, 0);
            plain.lockKeyPieceId = "key";
            PieceDefinition bomb = HeadlessTestLevels.CreateBlock("bomb", 0, 4);
            bomb.specialBlockType = PieceSpecialBlockType.Bomb;
            bomb.bombTimerSeconds = 25f;
            level.pieces.AddRange(new[] { key, lockPiece, scissor, rope, unlinkedLock, plain, bomb });

            IReadOnlyList<HeadlessPieceData> pieces = HeadlessLevelDataBuilder.Build(level).Pieces;

            Assert.That(pieces[0].IceCount, Is.EqualTo(3), "The game freezes any block type with a count.");
            Assert.That(pieces[0].ReleasesLink, Is.Not.EqualTo(HeadlessPieceData.NoLink));
            Assert.That(pieces[1].WaitsForLinks, Is.EqualTo(new[] { pieces[0].ReleasesLink }));
            Assert.That(pieces[2].ReleasesLink, Is.Not.EqualTo(HeadlessPieceData.NoLink));
            Assert.That(pieces[3].WaitsForLinks.Count, Is.EqualTo(2), "Empty and repeated links are ignored.");
            Assert.That(pieces[3].WaitsForLinks[0], Is.EqualTo(pieces[2].ReleasesLink));
            Assert.That(pieces[3].WaitsForLinks[1], Is.Not.EqualTo(pieces[0].ReleasesLink), "A Key never cuts a rope.");
            Assert.That(pieces[4].WaitsForLinks, Is.Empty);
            Assert.That(pieces[5].WaitsForLinks, Is.Empty);
            Assert.That(pieces[5].BombSeconds, Is.EqualTo(0f));
            Assert.That(pieces[6].BombSeconds, Is.EqualTo(25f));
            Object.DestroyImmediate(level);
        }

        private static void AssertSameGrid(string levelName, GravityBoardGrid expected, GravityBoardGrid actual)
        {
            Assert.That(actual.Columns, Is.EqualTo(expected.Columns), levelName);
            Assert.That(actual.Rows, Is.EqualTo(expected.Rows), levelName);
            for (int y = 0; y < expected.Rows; y++)
            for (int x = 0; x < expected.Columns; x++)
            {
                GridCoordinate cell = new GridCoordinate(x, y);
                bool expectedOccupied = expected.TryGetOccupantId(cell, out int expectedId);
                bool actualOccupied = actual.TryGetOccupantId(cell, out int actualId);
                if (actual.GetCellState(cell) != expected.GetCellState(cell) ||
                    actualOccupied != expectedOccupied || actualId != expectedId)
                {
                    Assert.Fail(
                        $"{levelName} ({x},{y}): expected {expected.GetCellState(cell)}/{expectedId}, " +
                        $"was {actual.GetCellState(cell)}/{actualId}.");
                }
            }
        }

        private static void AssertSamePieces(string levelName, LevelBoardSnapshot expected, LevelBoardSnapshot actual)
        {
            Assert.That(actual.Pieces.Count, Is.EqualTo(expected.Pieces.Count), levelName);
            Assert.That(actual.NextPieceId, Is.EqualTo(expected.NextPieceId), levelName);
            for (int index = 0; index < expected.Pieces.Count; index++)
            {
                PieceModel expectedPiece = expected.Pieces[index];
                PieceModel actualPiece = actual.Pieces[index];
                Assert.That(actualPiece.Id, Is.EqualTo(expectedPiece.Id), levelName);
                Assert.That(actualPiece.Anchor, Is.EqualTo(expectedPiece.Anchor), levelName);
                Assert.That(actualPiece.PivotOffset, Is.EqualTo(expectedPiece.PivotOffset), levelName);
                Assert.That(actualPiece.State, Is.EqualTo(expectedPiece.State), levelName);
                Assert.That(actualPiece.LocalCells, Is.EqualTo(expectedPiece.LocalCells), levelName);
            }
        }

        private static void AssertAuthoredBoardJoints(
            GravityLevelDefinition level,
            LevelBoardSnapshot snapshot,
            PieceJointGraph actual)
        {
            Dictionary<string, int> boardIdByPieceId = new Dictionary<string, int>();
            for (int index = 0; index < level.pieces.Count; index++)
            {
                if (snapshot.TryGetPiece(index, out _) && !string.IsNullOrEmpty(level.pieces[index].pieceId))
                    boardIdByPieceId[level.pieces[index].pieceId] = index;
            }

            int expectedJoints = 0;
            List<int> members = new List<int>();
            for (int index = 0; index < level.joints.Count; index++)
            {
                JointDefinition joint = level.joints[index];
                if (!boardIdByPieceId.TryGetValue(joint.endpointA.pieceId, out int memberA) ||
                    !boardIdByPieceId.TryGetValue(joint.endpointB.pieceId, out int memberB))
                {
                    continue;
                }

                expectedJoints++;
                actual.CollectGroupMembers(memberA, members);
                Assert.That(members.Contains(memberB), Is.True, $"{level.name}: joint {index} is not connected.");
            }

            Assert.That(actual.JointCount, Is.EqualTo(expectedJoints), level.name);
        }
    }
}
