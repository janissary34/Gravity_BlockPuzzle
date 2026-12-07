using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for the drop ghost: a faint copy of the held piece drawn where it
    /// will come to rest if released now.
    /// </summary>
    [CreateAssetMenu(fileName = "DropGhostPresentationConfig", menuName = "Gravity Puzzle/Config/Drop Ghost Presentation")]
    public sealed class DropGhostPresentationConfig : ScriptableObject
    {
        [Tooltip("Ghost sprite renderers prewarmed at scene load. A held group with more visible sprites draws only this many.")]
        [Min(1)] [SerializeField] private int capacity = 64;
        [Tooltip("Multiplied with each copied sprite's colour; alpha sets how faint the ghost is.")]
        [SerializeField] private Color tint = new Color(1f, 1f, 1f, .3f);
        [Tooltip("Sorting order of the piece's lowest sprite in the ghost. Keep it above the board and below pieces.")]
        [SerializeField] private int sortingOrder = -7;
        [Tooltip("Highest sorting order a ghost sprite may use, so piece badges cannot lift the ghost above real pieces.")]
        [SerializeField] private int maxSortingOrder = -2;

        public int Capacity => capacity;
        public Color Tint => tint;
        public int SortingOrder => sortingOrder;
        public int MaxSortingOrder => maxSortingOrder;
    }
}
