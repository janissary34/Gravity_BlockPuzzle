using System;
using System.Collections.Generic;
using System.IO;
using GravityPuzzle.Core.Simulation.Solver;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Turns a finished blueprint into a level asset. Looks, rewards and
    /// booster counts come from the source level. Main thread only.
    /// </summary>
    public static class LevelVariationWriter
    {
        public const string OutputFolder = "Assets/Levels/Generated";

        // Campaign levels give 4 to 10 seconds per solver move; 6 is the usual pace.
        private const float FewestSecondsPerMove = 4f;
        private const float MostSecondsPerMove = 10f;
        private const float UsualSecondsPerMove = 6f;
        private const int SecondsStep = 5;

        // Only a few campaign bombs have less, and the player has to find them first.
        private const float ShortestBombSeconds = 10f;
        private const int Subdivisions = LevelBlueprint.Subdivisions;

        /// <summary>An unsaved level. The caller owns it.</summary>
        /// <param name="keepWalls">Leaves the walls as the source draws them; the blueprint must have the same ones.</param>
        public static GravityLevelDefinition CreateLevel(
            LevelBlueprint blueprint,
            SolveReport solution,
            GravityLevelDefinition source,
            SolveReport sourceSolution,
            LevelDesignCatalog catalog,
            bool keepWalls)
        {
            GravityLevelDefinition level = Object.Instantiate(source);
            level.name = level.levelName = $"{source.name} variation";
            level.boardColumns = blueprint.Columns;
            level.boardRows = blueprint.Rows;
            level.subdivisions = Subdivisions;
            level.useAutomaticCameraFit = true;
            level.exitWidth = Mathf.Clamp(level.exitWidth, 1f, blueprint.Columns);
            level.pieces.Clear();
            level.joints.Clear();
            level.boxes.Clear();
            level.elevators.Clear();
            if (!keepWalls)
                ReplaceWalls(level, blueprint);
            List<PieceDefinition> pieces = CreatePieces(blueprint, catalog);
            AddAreas(level, blueprint);
            for (int index = 0; index < pieces.Count; index++)
                GetContainer(level, blueprint, blueprint.Pieces[index].Area).Add(pieces[index]);
            AddJoints(level, blueprint, pieces);
            SetTimes(level, pieces, solution, source, sourceSolution);
            return level;
        }

        /// <summary>Saves the level and its record as new files. Never replaces one. Returns the level's path.</summary>
        public static string Save(GravityLevelDefinition level, LevelVariationRecord record)
        {
            if (!AssetDatabase.IsValidFolder(OutputFolder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(OutputFolder), Path.GetFileName(OutputFolder));

            string path = AssetDatabase.GenerateUniqueAssetPath($"{OutputFolder}/{record.source}_Variation.asset");
            GravityLevelDefinition copy = Object.Instantiate(level);
            copy.hideFlags = HideFlags.None;
            copy.levelName = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssetIfDirty(copy);

            string recordPath = LevelVariationRecord.GetPath(path);
            File.WriteAllText(recordPath, JsonUtility.ToJson(record, true));
            AssetDatabase.ImportAsset(recordPath);
            return path;
        }

        private static void ReplaceWalls(GravityLevelDefinition level, LevelBlueprint blueprint)
        {
            level.obstacles.Clear();
            level.inactiveBoardCells.Clear();
            level.inactiveFineCells.Clear();
            for (int y = 0; y < blueprint.Rows; y++)
            for (int x = 0; x < blueprint.Columns; x++)
            {
                if (!blueprint.Walls[x, y])
                    continue;

                level.obstacles.Add(new ObstacleDefinition
                {
                    name = $"Obstacle {level.obstacles.Count + 1}",
                    usesGridCells = true,
                    gridCell = new Vector2Int(x, y)
                });
            }
        }

        private static List<PieceDefinition> CreatePieces(LevelBlueprint blueprint, LevelDesignCatalog catalog)
        {
            List<PieceDefinition> pieces = new List<PieceDefinition>();
            foreach (BlueprintPiece piece in blueprint.Pieces)
            {
                PieceDefinition definition = new PieceDefinition
                {
                    pieceId = GetId(blueprint, piece),
                    name = $"{piece.Shape.Name} {pieces.Count + 1}",
                    paletteId = piece.PaletteId,
                    color = catalog.GetColor(piece.PaletteId),
                    origin = piece.Position * Subdivisions,
                    specialBlockType = piece.Type == PieceSpecialBlockType.Normal && piece.IceCount > 0
                        ? PieceSpecialBlockType.Ice
                        : piece.Type,
                    frozenMoveCount = piece.IceCount
                };
                foreach (Vector2Int block in piece.Shape.Blocks)
                for (int y = 0; y < Subdivisions; y++)
                for (int x = 0; x < Subdivisions; x++)
                    definition.cells.Add(new PieceCellDefinition(block * Subdivisions + new Vector2Int(x, y), PieceCellType.Block));

                foreach (BlueprintPiece opener in piece.WaitsFor)
                {
                    if (piece.Type == PieceSpecialBlockType.Lock)
                        definition.lockKeyPieceId = GetId(blueprint, opener);
                    else
                        definition.ropeScissorPieceIds.Add(GetId(blueprint, opener));
                }

                pieces.Add(definition);
            }

            return pieces;
        }

        private static string GetId(LevelBlueprint blueprint, BlueprintPiece piece)
        {
            return $"piece-{blueprint.Pieces.IndexOf(piece) + 1:00}";
        }

        private static void AddAreas(GravityLevelDefinition level, LevelBlueprint blueprint)
        {
            foreach (BlueprintArea area in blueprint.Areas)
            {
                RevealAreaDefinition definition;
                if (area.IsBox)
                {
                    BoxRevealDefinition box = new BoxRevealDefinition { targetShredCount = area.Target };
                    level.boxes.Add(box);
                    definition = box;
                    definition.name = $"Box {level.boxes.Count}";
                }
                else
                {
                    ElevatorRevealDefinition elevator = new ElevatorRevealDefinition();
                    level.elevators.Add(elevator);
                    definition = elevator;
                    definition.name = $"Elevator {level.elevators.Count}";
                }

                definition.areaId = Guid.NewGuid().ToString();
                definition.bounds = new RevealAreaBounds(area.Origin * Subdivisions, area.Size * Subdivisions);
                definition.editorLocked = true;
            }
        }

        private static List<PieceDefinition> GetContainer(GravityLevelDefinition level, LevelBlueprint blueprint, int area)
        {
            if (area == LevelBlueprint.OnBoard)
                return level.pieces;

            bool isBox = blueprint.Areas[area].IsBox;
            int sameKindBefore = blueprint.Areas.GetRange(0, area).FindAll(other => other.IsBox == isBox).Count;
            return isBox ? level.boxes[sameKindBefore].hiddenPieces : level.elevators[sameKindBefore].hiddenPieces;
        }

        private static void AddJoints(GravityLevelDefinition level, LevelBlueprint blueprint, List<PieceDefinition> pieces)
        {
            foreach (BlueprintJoint joint in blueprint.Joints)
            {
                level.joints.Add(new JointDefinition
                {
                    jointId = $"joint-{level.joints.Count + 1:00}",
                    endpointA = CreateEndpoint(pieces[blueprint.Pieces.IndexOf(joint.PieceA)], joint.BlockA),
                    endpointB = CreateEndpoint(pieces[blueprint.Pieces.IndexOf(joint.PieceB)], joint.BlockB)
                });
            }
        }

        private static JointEndpointDefinition CreateEndpoint(PieceDefinition piece, Vector2Int block)
        {
            return new JointEndpointDefinition { pieceId = piece.pieceId, localBlockOrigin = block * Subdivisions };
        }

        /// <summary>Gives the player as many seconds per move as the source does.</summary>
        private static void SetTimes(
            GravityLevelDefinition level,
            List<PieceDefinition> pieces,
            SolveReport solution,
            GravityLevelDefinition source,
            SolveReport sourceSolution)
        {
            bool isSourceSolved = sourceSolution != null && sourceSolution.Status == SolveStatus.Solved;
            if (source.timeLimit > 0f)
            {
                float perMove = isSourceSolved ? source.timeLimit / sourceSolution.Moves.Count : UsualSecondsPerMove;
                level.timeLimit = RoundUp(solution.Moves.Count * Mathf.Max(FewestSecondsPerMove, perMove));
            }

            float seconds = 0f;
            int moves = 0;
            for (int index = 0; isSourceSolved && index < sourceSolution.BombExits.Count; index++)
            {
                seconds += sourceSolution.BombExits[index].Seconds;
                moves += sourceSolution.BombExits[index].MovesWhileTicking;
            }

            float bombPace = moves > 0
                ? Mathf.Clamp(seconds / moves, FewestSecondsPerMove, MostSecondsPerMove)
                : UsualSecondsPerMove;
            foreach (BombExit bomb in solution.BombExits)
                pieces[bomb.PieceSlot].bombTimerSeconds =
                    RoundUp(Mathf.Max(ShortestBombSeconds, bomb.MovesWhileTicking * bombPace));
        }

        private static float RoundUp(float seconds)
        {
            return Mathf.CeilToInt(seconds / SecondsStep) * SecondsStep;
        }
    }
}
