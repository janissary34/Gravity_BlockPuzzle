using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle
{
    public enum RevealAreaState
    {
        Locked,
        PartiallyRevealed,
        Unlocking,
        Unlocked
    }

    [Serializable]
    public struct RevealAreaBounds
    {
        [Tooltip("Bottom-left coordinate in fine-grid cells.")]
        public Vector2Int origin;
        [Tooltip("Width and height in fine-grid cells.")]
        public Vector2Int size;

        public RevealAreaBounds(int originX, int originY, int sizeX, int sizeY)
        {
            origin = new Vector2Int(originX, originY);
            size = new Vector2Int(sizeX, sizeY);
        }

        public RevealAreaBounds(Vector2Int origin, Vector2Int size)
        {
            this.origin = origin;
            this.size = size;
        }

        public int XMin => origin.x;
        public int YMin => origin.y;
        public int XMaxExclusive => origin.x + Mathf.Max(1, size.x);
        public int YMaxExclusive => origin.y + Mathf.Max(1, size.y);
    }

    [Serializable]
    public abstract class RevealAreaDefinition
    {
        [Tooltip("Stable identifier used to bind an authored RevealAreaPresentation in the scene.")]
        public string areaId = Guid.Empty.ToString();
        public string name = "Reveal Area";
        public RevealAreaBounds bounds = new RevealAreaBounds
        {
            origin = Vector2Int.zero,
            size = Vector2Int.one
        };
        [Tooltip("Editor-only authoring state. It never changes runtime reveal rules.")]
        public bool editorLocked;
        public List<PieceDefinition> hiddenPieces = new List<PieceDefinition>();

        /// <summary>World rectangle of this area on the centred board.</summary>
        public Rect GetWorldRect(GravityLevelDefinition level)
        {
            float cellsPerUnit = Mathf.Max(1, level.subdivisions);
            Vector2 size = (Vector2)bounds.size / cellsPerUnit;
            Vector2 min = (Vector2)bounds.origin / cellsPerUnit -
                          new Vector2(level.boardColumns, level.boardRows) * .5f;
            return new Rect(min, size);
        }
    }

    [Serializable]
    public sealed class BoxRevealDefinition : RevealAreaDefinition
    {
        [Min(0)]
        [Tooltip("Number of pieces fully removed by the shredder or Hammer required to open this box.")]
        public int targetShredCount = 1;
    }

    [Serializable]
    public sealed class ElevatorRevealDefinition : RevealAreaDefinition
    {
    }
}
