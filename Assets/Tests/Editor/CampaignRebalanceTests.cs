using GravityPuzzle.Core.Grid;
using NUnit.Framework;
using UnityEditor;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// Approved difficulty rebalance of the levels reported as too hard
    /// (Docs/BUGFIX_STATUS.md C5-C7). Each level must still build a clean board.
    /// </summary>
    public sealed class CampaignRebalanceTests
    {
        private const string Campaign = "Assets/Levels/Campaign/";

        private static GravityLevelDefinition Load(string assetName)
        {
            GravityLevelDefinition level = AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(Campaign + assetName + ".asset");
            Assert.That(level, Is.Not.Null, assetName);
            Assert.That(LevelBoardSnapshotBuilder.Build(level).Issues.Count, Is.EqualTo(0), assetName + " board issues");
            return level;
        }

        private static PieceDefinition FindPiece(GravityLevelDefinition level, string pieceName)
        {
            PieceDefinition found = level.pieces.Find(piece => piece.name == pieceName);
            Assert.That(found, Is.Not.Null, $"{level.name}: no piece named '{pieceName}'");
            return found;
        }

        [Test]
        public void Hud40_LockingIceBlockThawsSooner()
        {
            Assert.That(FindPiece(Load("Level40"), "Piece 2").frozenMoveCount, Is.EqualTo(2));
        }

        [Test]
        public void Hud45_HasTimeForItsFiftyBlocks()
        {
            Assert.That(Load("Level45").timeLimit, Is.EqualTo(270f));
        }

        [Test]
        public void Hud46_TimeAndBombAllowTheLongExitRoute()
        {
            GravityLevelDefinition level = Load("Level46");
            Assert.That(level.timeLimit, Is.EqualTo(240f));
            PieceDefinition bomb = level.pieces.Find(piece => piece.specialBlockType == PieceSpecialBlockType.Bomb);
            Assert.That(bomb, Is.Not.Null);
            Assert.That(bomb.bombTimerSeconds, Is.EqualTo(90f));
        }

        [Test]
        public void Hud47_BoxOpensAfterFiveShreds()
        {
            GravityLevelDefinition level = Load("Level47");
            Assert.That(level.boxes, Has.Count.EqualTo(1));
            Assert.That(level.boxes[0].targetShredCount, Is.EqualTo(5));
        }

        [Test]
        public void Hud59_ExitIceThawsSoonerAndHasNoEmptyPieceRecords()
        {
            GravityLevelDefinition level = Load("Level58");
            Assert.That(FindPiece(level, "Piece 16").frozenMoveCount, Is.EqualTo(6));
            Assert.That(FindPiece(level, "Double 30").frozenMoveCount, Is.EqualTo(8));
            Assert.That(level.pieces.Exists(piece => piece.cells == null || piece.cells.Count == 0), Is.False);
        }
    }
}
