using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Shredder
{
    /// <summary>
    /// Presentation of one frozen shredder section (overlay + frozen wheels).
    /// It observes the coordinator's counter; it never decides it.
    /// </summary>
    public interface IFrozenShredderSectionPresentation
    {
        void ShowRemaining(int remaining, bool animate);
        void PlayThaw();
        /// <summary>Level reset: drop every visual without animation.</summary>
        void Release();
    }

    /// <summary>
    /// Owns the per-level frozen shredder sections. Each section blocks map-exit
    /// admission for its coarse board columns until its counter reaches zero.
    /// Every destroyed piece lowers every frozen section by one; a Hammer hit
    /// lowers one section by one. <see cref="PrototypeBoard"/> owns the instance;
    /// authored definitions are copied, never written back.
    /// </summary>
    public sealed class FrozenShredderCoordinator
    {
        private sealed class Section
        {
            public int StartColumn;
            public int EndColumnExclusive;
            public int RemainingCount;
            public Bounds WorldBounds;
            public IFrozenShredderSectionPresentation Presentation;

            public bool IsFrozen => RemainingCount > 0;
        }

        private readonly List<Section> sections = new List<Section>();
        private readonly Action wakeGravity;
        private int boardColumns;
        private int subdivisions = 1;

        public FrozenShredderCoordinator(Action wakeGravity)
        {
            this.wakeGravity = wakeGravity;
        }

        public int SectionCount => sections.Count;

        public bool HasFrozenSections
        {
            get
            {
                for (int index = 0; index < sections.Count; index++)
                {
                    if (sections[index].IsFrozen)
                        return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Copies authored sections into runtime records. Out-of-board column
        /// ranges are clamped; empty ranges are skipped with a warning.
        /// <paramref name="bandBottomY"/>/<paramref name="bandTopY"/> describe the
        /// wheel band used for Hammer targeting.
        /// </summary>
        public void Configure(
            IReadOnlyList<FrozenShredderSectionDefinition> definitions,
            int columns,
            int fineSubdivisions,
            float bandBottomY,
            float bandTopY)
        {
            Reset();
            boardColumns = Mathf.Max(0, columns);
            subdivisions = Mathf.Max(1, fineSubdivisions);
            if (definitions == null)
                return;

            for (int index = 0; index < definitions.Count; index++)
            {
                FrozenShredderSectionDefinition definition = definitions[index];
                if (definition == null || definition.requiredPieceCount <= 0)
                    continue;

                int start = Mathf.Clamp(definition.startColumn, 0, boardColumns);
                int end = Mathf.Clamp(definition.EndColumnExclusive, 0, boardColumns);
                if (end <= start)
                {
                    Debug.LogWarning(
                        $"[FrozenShredder] Section '{definition.name}' (start {definition.startColumn}, " +
                        $"count {definition.columnCount}) lies outside the {boardColumns}-column board and was skipped.");
                    continue;
                }

                float leftX = -boardColumns * .5f + start;
                float rightX = -boardColumns * .5f + end;
                Vector3 center = new Vector3((leftX + rightX) * .5f, (bandBottomY + bandTopY) * .5f, 0f);
                Vector3 size = new Vector3(rightX - leftX, Mathf.Abs(bandTopY - bandBottomY), 0f);
                sections.Add(new Section
                {
                    StartColumn = start,
                    EndColumnExclusive = end,
                    RemainingCount = definition.requiredPieceCount,
                    WorldBounds = new Bounds(center, size)
                });
            }
        }

        public void Reset()
        {
            for (int index = 0; index < sections.Count; index++)
                sections[index].Presentation?.Release();

            sections.Clear();
        }

        public void RegisterPresentation(int sectionIndex, IFrozenShredderSectionPresentation presentation)
        {
            if (!IsValidIndex(sectionIndex))
                return;

            Section section = sections[sectionIndex];
            section.Presentation = presentation;
            presentation?.ShowRemaining(section.RemainingCount, false);
        }

        public bool TryGetSectionColumns(int sectionIndex, out int startColumn, out int endColumnExclusive)
        {
            startColumn = 0;
            endColumnExclusive = 0;
            if (!IsValidIndex(sectionIndex))
                return false;

            startColumn = sections[sectionIndex].StartColumn;
            endColumnExclusive = sections[sectionIndex].EndColumnExclusive;
            return true;
        }

        public bool TryGetSectionWorldBounds(int sectionIndex, out Bounds bounds)
        {
            bounds = default;
            if (!IsValidIndex(sectionIndex))
                return false;

            bounds = sections[sectionIndex].WorldBounds;
            return true;
        }

        public int GetRemainingCount(int sectionIndex)
        {
            return IsValidIndex(sectionIndex) ? sections[sectionIndex].RemainingCount : 0;
        }

        public bool IsSectionFrozen(int sectionIndex)
        {
            return IsValidIndex(sectionIndex) && sections[sectionIndex].IsFrozen;
        }

        public bool IsCoarseColumnFrozen(int coarseColumn)
        {
            for (int index = 0; index < sections.Count; index++)
            {
                Section section = sections[index];
                if (section.IsFrozen &&
                    coarseColumn >= section.StartColumn &&
                    coarseColumn < section.EndColumnExclusive)
                    return true;
            }

            return false;
        }

        public bool IsFineColumnFrozen(int fineColumn, int fineSubdivisions)
        {
            if (fineColumn < 0)
                return false;

            return IsCoarseColumnFrozen(fineColumn / Mathf.Max(1, fineSubdivisions));
        }

        /// <summary>Fine-column query using the configured level subdivisions.</summary>
        public bool IsFineColumnFrozen(int fineColumn)
        {
            return IsFineColumnFrozen(fineColumn, subdivisions);
        }

        /// <summary>
        /// A piece was destroyed: every still-frozen section loses one. Returns
        /// true when at least one section thawed. Gravity is woken only when
        /// <paramref name="wakeGravityOnThaw"/> is set, so callers that defer
        /// their own wakeup keep control of it.
        /// </summary>
        public bool NotifyPieceDestroyed(bool wakeGravityOnThaw = true)
        {
            bool anyThawed = false;
            for (int index = 0; index < sections.Count; index++)
            {
                Section section = sections[index];
                if (!section.IsFrozen)
                    continue;

                anyThawed |= LowerCounter(section);
            }

            if (anyThawed && wakeGravityOnThaw)
                wakeGravity?.Invoke();

            return anyThawed;
        }

        /// <summary>Hammer: lowers one frozen section's counter by one.</summary>
        public bool TryApplyHammerHit(int sectionIndex)
        {
            if (!IsSectionFrozen(sectionIndex))
                return false;

            if (LowerCounter(sections[sectionIndex]))
                wakeGravity?.Invoke();

            return true;
        }

        public bool TryResolveTargetableSection(Vector2 worldPosition, out int sectionIndex, out Bounds worldBounds)
        {
            for (int index = 0; index < sections.Count; index++)
            {
                Section section = sections[index];
                Bounds bounds = section.WorldBounds;
                if (!section.IsFrozen ||
                    worldPosition.x < bounds.min.x || worldPosition.x > bounds.max.x ||
                    worldPosition.y < bounds.min.y || worldPosition.y > bounds.max.y)
                    continue;

                sectionIndex = index;
                worldBounds = bounds;
                return true;
            }

            sectionIndex = -1;
            worldBounds = default;
            return false;
        }

        /// <summary>Read-only: bounds of every frozen section, for targeting presentation.</summary>
        public void CollectTargetableBounds(List<Bounds> results)
        {
            if (results == null)
                return;

            for (int index = 0; index < sections.Count; index++)
            {
                if (sections[index].IsFrozen)
                    results.Add(sections[index].WorldBounds);
            }
        }

        private static bool LowerCounter(Section section)
        {
            section.RemainingCount--;
            if (section.RemainingCount > 0)
            {
                section.Presentation?.ShowRemaining(section.RemainingCount, true);
                return false;
            }

            section.RemainingCount = 0;
            section.Presentation?.PlayThaw();
            return true;
        }

        private bool IsValidIndex(int sectionIndex)
        {
            return sectionIndex >= 0 && sectionIndex < sections.Count;
        }
    }
}
