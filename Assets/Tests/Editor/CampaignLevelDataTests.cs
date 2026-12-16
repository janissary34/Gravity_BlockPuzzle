using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;
using UnityEditor;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// Authored campaign data checks run through the simulation core. HUD level
    /// numbers differ from LevelN.asset names from HUD 49 on (LevelSequence).
    /// </summary>
    public sealed class CampaignLevelDataTests
    {
        [Test]
        public void HudLevel51_Level50Asset_CombinedPairDoesNotSplitAtLevelStart()
        {
            CampaignBoard board = CampaignBoard.Load("Assets/Levels/Campaign/Level50.asset");
            Assert.That(board.Snapshot.Issues.Count, Is.EqualTo(0), "Level50 must place every authored piece.");
            int authoredJoints = board.Joints.JointCount;
            Assert.That(authoredJoints, Is.GreaterThan(0));

            List<MapExitEvent> exits = board.ResolveToRest(new List<GridGravityMove>());

            for (int index = 0; index < exits.Count; index++)
            {
                Assert.That(
                    board.JointMemberIds.Contains(exits[index].PieceId),
                    Is.False,
                    $"Combined member '{board.Level.pieces[exits[index].PieceId].name}' left the board at level start.");
            }

            Assert.That(board.Joints.JointCount, Is.EqualTo(authoredJoints));
        }

        [Test]
        public void HudLevel14_Level14Asset_PlacesEveryPieceAndStartsAtRest()
        {
            CampaignBoard board = CampaignBoard.Load("Assets/Levels/Campaign/Level14.asset");
            for (int index = 0; index < board.Snapshot.Issues.Count; index++)
            {
                LevelBoardSnapshotIssue issue = board.Snapshot.Issues[index];
                TestContext.WriteLine($"Issue: {issue.PieceName} {issue.PlacementResult}");
            }

            Assert.That(board.Snapshot.Issues.Count, Is.EqualTo(0), "Hidden obstacles under authored pieces reject their placement.");

            List<GridGravityMove> moves = new List<GridGravityMove>();
            List<MapExitEvent> exits = board.ResolveToRest(moves);
            Assert.That(moves.Count, Is.EqualTo(0), "No piece may fall when Level 14 opens.");
            Assert.That(exits.Count, Is.EqualTo(0), "No piece may leave when Level 14 opens.");
        }

        /// <summary>
        /// Builds the authored board and joint graph from a campaign asset and
        /// resolves it with the solver's rule assumptions: every column is a
        /// shredder lane and Ice pieces neither fall nor exit while frozen.
        /// </summary>
        private sealed class CampaignBoard
        {
            public GravityLevelDefinition Level;
            public LevelBoardSnapshot Snapshot;
            public readonly PieceJointGraph Joints = new PieceJointGraph();
            public readonly HashSet<int> JointMemberIds = new HashSet<int>();

            public static CampaignBoard Load(string path)
            {
                GravityLevelDefinition level = AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(path);
                Assert.That(level, Is.Not.Null, path);

                CampaignBoard board = new CampaignBoard
                {
                    Level = level,
                    Snapshot = LevelBoardSnapshotBuilder.Build(level),
                };

                Dictionary<string, int> idByPieceId = new Dictionary<string, int>();
                List<int> memberIds = new List<int>();
                for (int index = 0; index < level.pieces.Count; index++)
                {
                    if (!board.Snapshot.TryGetPiece(index, out _))
                        continue;

                    memberIds.Add(index);
                    if (!string.IsNullOrEmpty(level.pieces[index].pieceId))
                        idByPieceId[level.pieces[index].pieceId] = index;
                }

                List<PieceJointGraph.Joint> joints = new List<PieceJointGraph.Joint>();
                for (int index = 0; index < level.joints.Count; index++)
                {
                    JointDefinition joint = level.joints[index];
                    if (joint?.endpointA == null || joint.endpointB == null ||
                        !idByPieceId.TryGetValue(joint.endpointA.pieceId, out int memberA) ||
                        !idByPieceId.TryGetValue(joint.endpointB.pieceId, out int memberB))
                    {
                        continue;
                    }

                    joints.Add(new PieceJointGraph.Joint(index, memberA, memberB, default, default));
                    board.JointMemberIds.Add(memberA);
                    board.JointMemberIds.Add(memberB);
                }

                board.Joints.Configure(memberIds, joints);
                return board;
            }

            public List<MapExitEvent> ResolveToRest(List<GridGravityMove> moves)
            {
                List<MapExitEvent> exits = new List<MapExitEvent>();
                BoardSimulationResolver resolver = new BoardSimulationResolver(new SolverAssumptionRules(Level, Snapshot.Grid.Columns));
                resolver.ResolveToRest(
                    Snapshot,
                    Joints,
                    Level.subdivisions,
                    moves,
                    exits,
                    out bool hitLimit);
                Assert.That(hitLimit, Is.False);
                return exits;
            }
        }

        private sealed class SolverAssumptionRules : IBoardRuleQueries
        {
            private readonly GravityLevelDefinition level;
            private readonly int columns;

            public SolverAssumptionRules(GravityLevelDefinition level, int columns)
            {
                this.level = level;
                this.columns = columns;
            }

            public bool CanParticipateInGravity(PieceModel piece)
            {
                PieceDefinition definition = level.pieces[piece.Id];
                return definition.specialBlockType != PieceSpecialBlockType.Ice || definition.frozenMoveCount <= 0;
            }

            public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor) => true;

            public bool IsLandingSupportedByShredder(
                IReadOnlyList<PieceModel> pieces,
                IReadOnlyList<GridCoordinate> targetAnchors) => false;

            public bool CanAdmitToMapExit(PieceModel piece) => CanParticipateInGravity(piece);

            public bool IsInsideShredderLane(int fineColumn) => fineColumn >= 0 && fineColumn < columns;

            public bool IsShredderFineColumnFrozen(int fineColumn) => false;

            public void OnBeforePieceExitMap(PieceModel piece)
            {
            }

            public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState)
            {
            }
        }
    }
}
