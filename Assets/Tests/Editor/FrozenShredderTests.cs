using System.Collections.Generic;
using GravityPuzzle.Gameplay.Shredder;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class FrozenShredderTests
    {
        private sealed class RecordingPresentation : IFrozenShredderSectionPresentation
        {
            public readonly List<int> Shown = new List<int>();
            public int ThawCount;
            public int ReleaseCount;

            public void ShowRemaining(int remaining, bool animate) => Shown.Add(remaining);
            public void PlayThaw() => ThawCount++;
            public void Release() => ReleaseCount++;
        }

        private int wakeCount;

        [SetUp]
        public void SetUp()
        {
            wakeCount = 0;
        }

        private FrozenShredderCoordinator CreateCoordinator(int columns, int subdivisions, params FrozenShredderSectionDefinition[] sections)
        {
            FrozenShredderCoordinator coordinator = new FrozenShredderCoordinator(() => wakeCount++);
            coordinator.Configure(new List<FrozenShredderSectionDefinition>(sections), columns, subdivisions, -5f, -4f);
            return coordinator;
        }

        private static FrozenShredderSectionDefinition Section(int start, int count, int required)
        {
            return new FrozenShredderSectionDefinition
            {
                startColumn = start,
                columnCount = count,
                requiredPieceCount = required
            };
        }

        [Test]
        public void SingleSection_ThawsAfterRequiredDestroyedPieces()
        {
            FrozenShredderCoordinator coordinator = CreateCoordinator(6, 4, Section(0, 2, 2));
            Assert.That(coordinator.IsCoarseColumnFrozen(1), Is.True);

            Assert.That(coordinator.NotifyPieceDestroyed(), Is.False);
            Assert.That(coordinator.GetRemainingCount(0), Is.EqualTo(1));
            Assert.That(wakeCount, Is.EqualTo(0));

            Assert.That(coordinator.NotifyPieceDestroyed(), Is.True);
            Assert.That(coordinator.IsSectionFrozen(0), Is.False);
            Assert.That(coordinator.IsCoarseColumnFrozen(1), Is.False);
            Assert.That(wakeCount, Is.EqualTo(1));

            // Further destructions never go below zero or wake again.
            Assert.That(coordinator.NotifyPieceDestroyed(), Is.False);
            Assert.That(coordinator.GetRemainingCount(0), Is.EqualTo(0));
            Assert.That(wakeCount, Is.EqualTo(1));
        }

        [Test]
        public void MultipleSections_EachDestructionLowersEveryFrozenSection()
        {
            FrozenShredderCoordinator coordinator = CreateCoordinator(6, 4, Section(0, 2, 2), Section(4, 2, 4));

            coordinator.NotifyPieceDestroyed();
            coordinator.NotifyPieceDestroyed();
            Assert.That(coordinator.IsSectionFrozen(0), Is.False);
            Assert.That(coordinator.IsSectionFrozen(1), Is.True);
            Assert.That(coordinator.GetRemainingCount(1), Is.EqualTo(2));
            Assert.That(coordinator.HasFrozenSections, Is.True);

            coordinator.NotifyPieceDestroyed();
            coordinator.NotifyPieceDestroyed();
            Assert.That(coordinator.HasFrozenSections, Is.False);
            Assert.That(wakeCount, Is.EqualTo(2));
        }

        [Test]
        public void NotifyPieceDestroyed_DeferredWake_DoesNotWakeGravity()
        {
            FrozenShredderCoordinator coordinator = CreateCoordinator(4, 4, Section(0, 1, 1));
            Assert.That(coordinator.NotifyPieceDestroyed(wakeGravityOnThaw: false), Is.True);
            Assert.That(wakeCount, Is.EqualTo(0));
        }

        [Test]
        public void HammerHit_LowersOnlyTargetSectionAndThawsAtZero()
        {
            FrozenShredderCoordinator coordinator = CreateCoordinator(6, 4, Section(0, 2, 2), Section(4, 2, 2));

            Assert.That(coordinator.TryApplyHammerHit(0), Is.True);
            Assert.That(coordinator.GetRemainingCount(0), Is.EqualTo(1));
            Assert.That(coordinator.GetRemainingCount(1), Is.EqualTo(2));
            Assert.That(wakeCount, Is.EqualTo(0));

            Assert.That(coordinator.TryApplyHammerHit(0), Is.True);
            Assert.That(coordinator.IsSectionFrozen(0), Is.False);
            Assert.That(wakeCount, Is.EqualTo(1));

            Assert.That(coordinator.TryApplyHammerHit(0), Is.False, "A thawed section is no longer a Hammer target.");
            Assert.That(coordinator.TryApplyHammerHit(7), Is.False);
        }

        [Test]
        public void Presentation_ReceivesCountsThawAndRelease()
        {
            FrozenShredderCoordinator coordinator = CreateCoordinator(4, 4, Section(1, 2, 2));
            RecordingPresentation presentation = new RecordingPresentation();
            coordinator.RegisterPresentation(0, presentation);
            Assert.That(presentation.Shown, Is.EqualTo(new[] { 2 }));

            coordinator.NotifyPieceDestroyed();
            coordinator.TryApplyHammerHit(0);
            Assert.That(presentation.Shown, Is.EqualTo(new[] { 2, 1 }));
            Assert.That(presentation.ThawCount, Is.EqualTo(1));

            coordinator.Reset();
            Assert.That(presentation.ReleaseCount, Is.EqualTo(1));
            Assert.That(coordinator.SectionCount, Is.EqualTo(0));
        }

        [Test]
        public void ColumnQueries_DisjointSections_AlignWithSubdivisions()
        {
            FrozenShredderCoordinator coordinator = CreateCoordinator(6, 4, Section(0, 2, 2), Section(4, 2, 4));

            Assert.That(coordinator.IsCoarseColumnFrozen(0), Is.True);
            Assert.That(coordinator.IsCoarseColumnFrozen(1), Is.True);
            Assert.That(coordinator.IsCoarseColumnFrozen(2), Is.False);
            Assert.That(coordinator.IsCoarseColumnFrozen(3), Is.False);
            Assert.That(coordinator.IsCoarseColumnFrozen(4), Is.True);
            Assert.That(coordinator.IsCoarseColumnFrozen(5), Is.True);

            // Fine columns 0..7 are coarse 0..1; 8..15 open; 16..23 frozen.
            Assert.That(coordinator.IsFineColumnFrozen(7), Is.True);
            Assert.That(coordinator.IsFineColumnFrozen(8), Is.False);
            Assert.That(coordinator.IsFineColumnFrozen(15), Is.False);
            Assert.That(coordinator.IsFineColumnFrozen(16), Is.True);
            Assert.That(coordinator.IsFineColumnFrozen(-1), Is.False);
            Assert.That(coordinator.IsFineColumnFrozen(9, 2), Is.True, "Explicit subdivisions: fine 9 / 2 = coarse 4.");
        }

        [Test]
        public void Configure_ClampsOutOfBoardSectionsAndSkipsEmptyOnes()
        {
            FrozenShredderSectionDefinition outside = Section(8, 2, 3);
            FrozenShredderSectionDefinition straddling = Section(3, 4, 3);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("outside"));
            FrozenShredderCoordinator coordinator = CreateCoordinator(5, 4, outside, straddling);

            Assert.That(coordinator.SectionCount, Is.EqualTo(1));
            Assert.That(coordinator.TryGetSectionColumns(0, out int start, out int end), Is.True);
            Assert.That(start, Is.EqualTo(3));
            Assert.That(end, Is.EqualTo(5));
        }

        [Test]
        public void TargetResolution_UsesSectionBandAndIgnoresThawedSections()
        {
            // Board of 6 columns spans world X -3..3; section 0 covers X -3..-1.
            FrozenShredderCoordinator coordinator = CreateCoordinator(6, 4, Section(0, 2, 1));

            Assert.That(coordinator.TryResolveTargetableSection(new Vector2(-2f, -4.5f), out int index, out Bounds bounds), Is.True);
            Assert.That(index, Is.EqualTo(0));
            Assert.That(bounds.min.x, Is.EqualTo(-3f).Within(1e-4f));
            Assert.That(bounds.max.x, Is.EqualTo(-1f).Within(1e-4f));
            Assert.That(coordinator.TryResolveTargetableSection(new Vector2(0f, -4.5f), out _, out _), Is.False);
            Assert.That(coordinator.TryResolveTargetableSection(new Vector2(-2f, 0f), out _, out _), Is.False);

            List<Bounds> targetable = new List<Bounds>();
            coordinator.CollectTargetableBounds(targetable);
            Assert.That(targetable.Count, Is.EqualTo(1));

            coordinator.NotifyPieceDestroyed();
            Assert.That(coordinator.TryResolveTargetableSection(new Vector2(-2f, -4.5f), out _, out _), Is.False);
            targetable.Clear();
            coordinator.CollectTargetableBounds(targetable);
            Assert.That(targetable.Count, Is.EqualTo(0));
        }

        [Test]
        public void Validation_ReportsDeadlockOverlapBoundsAndUnreachableCounter()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            try
            {
                level.boardColumns = 4;
                level.pieces.Add(new PieceDefinition { cells = new List<PieceCellDefinition> { new PieceCellDefinition(Vector2Int.zero, default) } });
                level.frozenShredderSections.Add(Section(0, 3, 1));
                level.frozenShredderSections.Add(Section(2, 3, 5));

                List<string> messages = new List<string>();
                FrozenShredderLevelValidation.Collect(level, messages);

                Assert.That(messages.Exists(m => m.Contains("DEADLOCK")), Is.True, string.Join("\n", messages));
                Assert.That(messages.Exists(m => m.Contains("overlaps")), Is.True, string.Join("\n", messages));
                Assert.That(messages.Exists(m => m.Contains("outside")), Is.True, string.Join("\n", messages));
                Assert.That(messages.Exists(m => m.Contains("needs 5 destroyed pieces")), Is.True, string.Join("\n", messages));
            }
            finally
            {
                Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void Validation_OpenColumnLeft_HasNoDeadlock()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            try
            {
                level.boardColumns = 6;
                level.frozenShredderSections.Add(Section(0, 2, 1));
                level.frozenShredderSections.Add(Section(4, 2, 1));
                for (int index = 0; index < 3; index++)
                    level.pieces.Add(new PieceDefinition { cells = new List<PieceCellDefinition> { new PieceCellDefinition(Vector2Int.zero, default) } });

                List<string> messages = new List<string>();
                FrozenShredderLevelValidation.Collect(level, messages);
                Assert.That(messages, Is.Empty, string.Join("\n", messages));
            }
            finally
            {
                Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void WheelLayout_MatchesFullWidthCoverageAndColumnMembership()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            try
            {
                level.boardColumns = 6;
                level.boardRows = 8;
                level.shredderRadius = .5f;
                ShredderWheelLayout layout = ShredderWheelLayout.Compute(level, 1f, 1f);

                Assert.That(layout.Count, Is.EqualTo(6));
                Assert.That(layout.LeftEdge, Is.EqualTo(-3f).Within(1e-4f));
                Assert.That(layout.RightEdge, Is.EqualTo(3f).Within(1e-4f));
                Assert.That(layout.TopY, Is.EqualTo(-5f).Within(1e-4f));

                // One wheel per column: wheels 0,1 are under columns 0..1 only.
                Assert.That(layout.IsWheelUnderColumns(0, 0, 2), Is.True);
                Assert.That(layout.IsWheelUnderColumns(1, 0, 2), Is.True);
                Assert.That(layout.IsWheelUnderColumns(2, 0, 2), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(level);
            }
        }
    }
}
