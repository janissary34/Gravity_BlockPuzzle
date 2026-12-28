using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using TMPro;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>A category of toys on its shelf boards, with how many of them are built.</summary>
    [DisallowMultipleComponent]
    public sealed class ToyShelfView : MonoBehaviour
    {
        [SerializeField] private ToyShopConfig config;
        [SerializeField] private TMP_Text titleText;
        [Tooltip("Optional.")]
        [SerializeField] private TMP_Text countText;
        [Tooltip("Board by board from the left. Places without a toy are hidden.")]
        [SerializeField] private ToyCellView[] cells;
        [SerializeField] private GameObject[] boards;

        private int shownToys;

        /// <summary>The player tapped this toy, built or not.</summary>
        public event Action<int> ToyPressed;

        private void OnEnable()
        {
            foreach (ToyCellView cell in cells)
                cell.Pressed += HandlePressed;
        }

        private void OnDisable()
        {
            foreach (ToyCellView cell in cells)
                cell.Pressed -= HandlePressed;
        }

        public void Show(ToyShelf shelf, BuildStructureCatalog catalog, int builtToys)
        {
            IReadOnlyList<int> toys = shelf.Toys;
            if (toys.Count > cells.Length)
                Debug.LogWarning($"[ToyShop] {name} has {cells.Length} places for {toys.Count} toys; rebuild the Home scene.", this);

            shownToys = Mathf.Min(toys.Count, cells.Length);
            titleText.SetText(config.GetName(shelf.Category));
            if (countText != null)
                countText.SetText("{0}/{1}", shelf.CountBuilt(builtToys), toys.Count);
            for (int index = 0; index < cells.Length; index++)
            {
                cells[index].gameObject.SetActive(index < shownToys);
                if (index < shownToys)
                    cells[index].Show(toys[index], catalog.GetThumbnail(toys[index]), toys[index] < builtToys, config);
            }

            int cellsOnBoard = cells.Length / boards.Length;
            for (int index = 0; index < boards.Length; index++)
                boards[index].SetActive(index * cellsOnBoard < shownToys);
        }

        /// <summary>The toy at this place, or null past the last one.</summary>
        public RectTransform GetPicture(int index)
        {
            return index < shownToys ? cells[index].Picture : null;
        }

        /// <returns>False when the toy stands on another shelf.</returns>
        public bool TryRefuse(ToyShelf shelf, int toy)
        {
            for (int index = 0; index < shownToys; index++)
            {
                if (shelf.Toys[index] != toy)
                    continue;

                cells[index].Refuse(config);
                return true;
            }

            return false;
        }

        private void HandlePressed(int toy)
        {
            ToyPressed?.Invoke(toy);
        }
    }
}
