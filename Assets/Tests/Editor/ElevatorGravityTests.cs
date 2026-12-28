using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Editor;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Reveal;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class ElevatorGravityTests
    {
        private sealed class DeferredPresentation : IRevealAreaPresentation
        {
            private Action pendingCompletion;

            public void SetBoxRemaining(int remaining, int targetCount)
            {
            }

            public void PlayOpening(RevealAreaKind kind, Action onCompleted)
            {
                pendingCompletion = onCompleted;
            }

            public void FinishOpening()
            {
                Action callback = pendingCompletion;
                pendingCompletion = null;
                callback?.Invoke();
            }
        }

        private static GravityLevelDefinition CreateLevelWithElevator(
            string areaId,
            int originX,
            int originY,
            int sizeX,
            int sizeY)
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            level.boardColumns = 4;
            level.boardRows = 10;
            level.subdivisions = 1;
            level.elevators.Add(new ElevatorRevealDefinition
            {
                areaId = areaId,
                bounds = new RevealAreaBounds
                {
                    origin = new Vector2Int(originX, originY),
                    size = new Vector2Int(sizeX, sizeY)
                }
            });
            return level;
        }

        private static PieceModel CreatePiece(int id, int anchorX, int anchorY)
        {
            return new PieceModel(
                id,
                new GridCoordinate(anchorX, anchorY),
                new GridCoordinate(0, 0),
                new List<GridCoordinate> { new GridCoordinate(0, 0) });
        }

        [Test]
        public void UnlockedElevator_AllowsPieceAboveCornerToFallThroughClearedBounds()
        {
            const string elevatorId = "elev-lower";
            GravityLevelDefinition level = CreateLevelWithElevator(elevatorId, 0, 1, 4, 4);
            GameObject boardGo = new GameObject("ElevatorTestBoard");
            try
            {
                PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
                GravityBoardGrid grid = new GravityBoardGrid(4, 10);
                PieceModel cornerPiece = CreatePiece(1, 1, 5);
                Assert.That(grid.TryPlace(cornerPiece), Is.True);

                LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                    grid,
                    new List<PieceModel> { cornerPiece },
                    new List<LevelBoardSnapshotIssue>());
                board.InitializeBoardSnapshot(snapshot);

                RevealAreaCoordinator coordinator = new RevealAreaCoordinator();
                board.ConfigureRevealAreas(coordinator);
                coordinator.Initialize(board, level);

                // With no top-layer occupants and no deferred presentation,
                // the elevator unlocks synchronously and clears the board space.
                Assert.That(coordinator.HasPendingRevealContent, Is.False);
                bool moved = grid.TryGetFallTarget(
                    cornerPiece,
                    out GridCoordinate targetAnchor,
                    board.CanMovePieceDelegate);

                Assert.That(moved, Is.True);
                Assert.That(targetAnchor.Y, Is.EqualTo(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(boardGo);
                UnityEngine.Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void UnlockingElevator_BlocksExternalEntryUntilDoorFinish_ThenAllowsFallThrough()
        {
            const string elevatorId = "elev-opening";
            GravityLevelDefinition level = CreateLevelWithElevator(elevatorId, 0, 1, 4, 4);
            GameObject boardGo = new GameObject("ElevatorOpeningTestBoard");
            try
            {
                PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
                GravityBoardGrid grid = new GravityBoardGrid(4, 10);
                PieceModel cornerPiece = CreatePiece(1, 2, 5);
                Assert.That(grid.TryPlace(cornerPiece), Is.True);

                LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                    grid,
                    new List<PieceModel> { cornerPiece },
                    new List<LevelBoardSnapshotIssue>());
                board.InitializeBoardSnapshot(snapshot);

                RevealAreaCoordinator coordinator = new RevealAreaCoordinator();
                DeferredPresentation presentation = new DeferredPresentation();
                coordinator.RegisterPresentation(elevatorId, presentation);
                board.ConfigureRevealAreas(coordinator);
                coordinator.Initialize(board, level);

                // While doors are still animating open (Unlocking), external piece waits at Y=5.
                Assert.That(coordinator.HasPendingRevealContent, Is.True);
                Assert.That(coordinator.CanMovePiece(cornerPiece, new GridCoordinate(2, 4)), Is.False);

                // Interior piece starting inside the elevator can still exit downward.
                PieceModel interiorPiece = CreatePiece(2, 2, 1);
                Assert.That(coordinator.CanMovePiece(interiorPiece, new GridCoordinate(2, 0)), Is.True);

                // Once the door animation completes (Unlocked), external piece falls cleanly to Y=0.
                presentation.FinishOpening();
                Assert.That(coordinator.HasPendingRevealContent, Is.False);
                bool moved = grid.TryGetFallTarget(
                    cornerPiece,
                    out GridCoordinate targetAnchor,
                    board.CanMovePieceDelegate);

                Assert.That(moved, Is.True);
                Assert.That(targetAnchor.Y, Is.EqualTo(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(boardGo);
                UnityEngine.Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void MapExitedOccupant_OpensElevatorWithoutWaitingForShredToFinish()
        {
            const string elevatorId = "elev-exit";
            GravityLevelDefinition level = CreateLevelWithElevator(elevatorId, 0, 1, 4, 4);
            GameObject boardGo = new GameObject("ElevatorMapExitTestBoard");
            try
            {
                PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
                GravityBoardGrid grid = new GravityBoardGrid(4, 10);
                // Vertical 1x3 piece on the exit row whose upper cells cover the elevator.
                PieceModel occupant = new PieceModel(
                    1,
                    new GridCoordinate(1, 0),
                    new GridCoordinate(0, 0),
                    new List<GridCoordinate>
                    {
                        new GridCoordinate(0, 0),
                        new GridCoordinate(0, 1),
                        new GridCoordinate(0, 2)
                    });
                Assert.That(grid.TryPlace(occupant), Is.True);
                board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                    grid,
                    new List<PieceModel> { occupant },
                    new List<LevelBoardSnapshotIssue>()));

                RevealAreaCoordinator coordinator = new RevealAreaCoordinator();
                coordinator.RegisterPresentation(elevatorId, new DeferredPresentation());
                int unlockStarts = 0;
                coordinator.AreaUnlockStarted += _ => unlockStarts++;
                board.ConfigureRevealAreas(coordinator);
                coordinator.Initialize(board, level);
                Assert.That(unlockStarts, Is.EqualTo(0), "An occupied elevator stays closed.");

                // Map exit commit: grid cleared, piece leaves the board but is
                // still OpenFreefall/Shredding until its shred presentation ends.
                grid.ClearPiece(occupant);
                Assert.That(occupant.TrySetState(PieceState.HandoffToPhysics), Is.True);
                Assert.That(occupant.TrySetState(PieceState.OpenFreefall), Is.True);
                coordinator.NotifyBoardChanged();

                Assert.That(
                    unlockStarts,
                    Is.EqualTo(1),
                    "A piece that left the board must not keep the elevator closed until it is Despawned.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(boardGo);
                UnityEngine.Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void ReservedShredFeedOccupant_OpensElevatorWhileGridStillHoldsItsFootprint()
        {
            const string elevatorId = "elev-feed";
            GravityLevelDefinition level = CreateLevelWithElevator(elevatorId, 0, 1, 4, 4);
            GameObject boardGo = new GameObject("ElevatorShredFeedTestBoard");
            try
            {
                PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
                GravityBoardGrid grid = new GravityBoardGrid(4, 10);
                PieceModel occupant = CreatePiece(1, 1, 1);
                Assert.That(grid.TryPlace(occupant), Is.True);
                board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                    grid,
                    new List<PieceModel> { occupant },
                    new List<LevelBoardSnapshotIssue>()));

                RevealAreaCoordinator coordinator = new RevealAreaCoordinator();
                coordinator.RegisterPresentation(elevatorId, new DeferredPresentation());
                int unlockStarts = 0;
                coordinator.AreaUnlockStarted += _ => unlockStarts++;
                board.ConfigureRevealAreas(coordinator);
                coordinator.Initialize(board, level);
                Assert.That(unlockStarts, Is.EqualTo(0), "An occupied elevator stays closed.");

                // Legacy shredder feed / rocket handoff: the piece is committed to
                // leaving but the grid keeps a Reserved footprint (and IsOnBoard).
                Assert.That(grid.TryReserve(occupant), Is.True);
                Assert.That(occupant.TrySetState(PieceState.HandoffToPhysics), Is.True);
                coordinator.NotifyBoardChanged();

                Assert.That(
                    unlockStarts,
                    Is.EqualTo(1),
                    "A piece being fed to the shredder must not keep the elevator closed.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(boardGo);
                UnityEngine.Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void SetRevealAreaOrigin_ShiftsHiddenPiecesBySameDeltaAndKeepsThemInsideBounds()
        {
            ElevatorRevealDefinition elevator = new ElevatorRevealDefinition
            {
                name = "TestElevator",
                editorLocked = true,
                bounds = new RevealAreaBounds
                {
                    origin = new Vector2Int(0, 16),
                    size = new Vector2Int(16, 12)
                },
                hiddenPieces = new List<PieceDefinition>
                {
                    new PieceDefinition
                    {
                        name = "HiddenA",
                        origin = new Vector2Int(4, 28),
                        cells = new List<PieceCellDefinition>
                        {
                            new PieceCellDefinition(new Vector2Int(0, -4), PieceCellType.Block),
                            new PieceCellDefinition(new Vector2Int(3, -1), PieceCellType.Block)
                        }
                    }
                }
            };

            GravityLevelEditorWindow.SetRevealAreaOrigin(elevator, new Vector2Int(0, 4));

            Assert.That(elevator.bounds.origin, Is.EqualTo(new Vector2Int(0, 4)));
            Assert.That(elevator.hiddenPieces[0].origin, Is.EqualTo(new Vector2Int(4, 16)));
            Assert.That(
                GravityLevelDefinition.IsPieceFullyInsideRevealArea(elevator.hiddenPieces[0], elevator.bounds),
                Is.True);
        }

        [Test]
        public void LockingArea_KeepsTopPieceThatOverlapsInteriorOnTheBoard()
        {
            PieceDefinition cover = CreateSingleCellPiece("Cover", new Vector2Int(1, 4));
            PieceDefinition outside = CreateSingleCellPiece("Outside", new Vector2Int(9, 4));
            PieceDefinition interior = CreateSingleCellPiece("Interior", new Vector2Int(1, 4));
            PieceDefinition interiorNeighbour = CreateSingleCellPiece("InteriorNeighbour", new Vector2Int(2, 4));
            ElevatorRevealDefinition elevator = new ElevatorRevealDefinition
            {
                bounds = new RevealAreaBounds { origin = new Vector2Int(0, 4), size = new Vector2Int(4, 3) }
            };

            // Unlocking appends the interior after the pieces lying on top.
            List<PieceDefinition> boardPieces =
                new List<PieceDefinition> { cover, outside, interior, interiorNeighbour };

            int captured = GravityLevelEditorWindow.CaptureRevealAreaPieces(boardPieces, elevator, out int keptOnTop);

            Assert.That(captured, Is.EqualTo(2));
            Assert.That(keptOnTop, Is.EqualTo(1));
            Assert.That(elevator.hiddenPieces, Is.EqualTo(new[] { interior, interiorNeighbour }));
            Assert.That(boardPieces, Is.EqualTo(new[] { cover, outside }));
        }

        private static PieceDefinition CreateSingleCellPiece(string name, Vector2Int origin)
        {
            return new PieceDefinition
            {
                name = name,
                origin = origin,
                cells = new List<PieceCellDefinition>
                {
                    new PieceCellDefinition(Vector2Int.zero, PieceCellType.Block)
                }
            };
        }

        [Test]
        public void RuntimeValidator_WarnsOnOutOfBoundsRevealHiddenPiece()
        {
            GravityLevelDefinition level = CreateLevelWithElevator("elev-bounds", 0, 1, 4, 3);
            level.elevators[0].hiddenPieces.Add(new PieceDefinition
            {
                name = "OutOfBoundsPiece",
                origin = new Vector2Int(0, 4),
                cells = new List<PieceCellDefinition>
                {
                    new PieceCellDefinition(Vector2Int.zero, PieceCellType.Block)
                }
            });

            GameObject boardGo = new GameObject("ElevatorBoundsValidatorBoard");
            try
            {
                GravityBoardGrid grid = new GravityBoardGrid(4, 10);
                LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                    grid,
                    new List<PieceModel>(),
                    new List<LevelBoardSnapshotIssue>());

                LogAssert.Expect(
                    LogType.Warning,
                    new System.Text.RegularExpressions.Regex(@"\[LevelSnapshot\] Out-of-bounds Elevator hidden piece detected"));

                LevelBoardSnapshotRuntimeValidator.Validate(level, snapshot, new List<PuzzlePiece>(), boardGo);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(boardGo);
                UnityEngine.Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void L77LevelAsset_ElevatorHiddenPiecesStayInsideBounds()
        {
            GravityLevelDefinition level = AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(
                AssetDatabase.GUIDToAssetPath("e1bee3046c19a45b8b0893d7858f1bff")); // campaign level formerly named L77
            Assert.That(level, Is.Not.Null);
            Assert.That(level.elevators, Is.Not.Null.And.Not.Empty);

            for (int areaIndex = 0; areaIndex < level.elevators.Count; areaIndex++)
            {
                ElevatorRevealDefinition elevator = level.elevators[areaIndex];
                if (elevator?.hiddenPieces == null)
                    continue;

                for (int pieceIndex = 0; pieceIndex < elevator.hiddenPieces.Count; pieceIndex++)
                {
                    PieceDefinition piece = elevator.hiddenPieces[pieceIndex];
                    if (piece == null || piece.cells == null || piece.cells.Count == 0)
                        continue;

                    Assert.That(
                        GravityLevelDefinition.IsPieceFullyInsideRevealArea(piece, elevator.bounds),
                        Is.True,
                        $"Elevator '{elevator.name}' hidden piece '{piece.name}' must remain inside its bounds.");
                }
            }
        }
    }
}
