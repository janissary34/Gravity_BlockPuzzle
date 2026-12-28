using System;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>Full-screen toy shop: every shelf below the other. Shows what it is told and reports taps.</summary>
    [DisallowMultipleComponent]
    public sealed class ToyShopView : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private TMP_Text totalText;
        [SerializeField] private ScrollRect scroll;
        [Tooltip("One for each category, in the order they fill.")]
        [SerializeField] private ToyShelfView[] shelfViews;
        [SerializeField] private ToyViewerView viewer;

        private ToyShelves shelves;

        public event Action ClosePressed;
        public event Action<int> ToyPressed;

        public ToyViewerView Viewer => viewer;

        private void OnEnable()
        {
            closeButton.onClick.AddListener(HandleClosePressed);
            foreach (ToyShelfView shelfView in shelfViews)
                shelfView.ToyPressed += HandleToyPressed;
        }

        private void OnDisable()
        {
            closeButton.onClick.RemoveListener(HandleClosePressed);
            foreach (ToyShelfView shelfView in shelfViews)
                shelfView.ToyPressed -= HandleToyPressed;
        }

        public void Open(ToyShelves shownShelves, BuildStructureCatalog catalog, int builtToys)
        {
            shelves = shownShelves;
            if (shelves.All.Count != shelfViews.Length)
                Debug.LogWarning($"[ToyShop] {shelfViews.Length} shelves for {shelves.All.Count} categories; rebuild the Home scene.", this);

            gameObject.SetActive(true);
            viewer.Close();
            totalText.SetText("{0}/{1}", builtToys, shelves.ToyCount);
            for (int index = 0; index < shelfViews.Length; index++)
            {
                bool isUsed = index < shelves.All.Count;
                shelfViews[index].gameObject.SetActive(isUsed);
                if (isUsed)
                    shelfViews[index].Show(shelves.All[index], catalog, builtToys);
            }

            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }

        public void Close()
        {
            viewer.Close();
            gameObject.SetActive(false);
        }

        /// <summary>Answers a tap on a toy that is not built yet.</summary>
        public void Refuse(int toy)
        {
            int count = Mathf.Min(shelfViews.Length, shelves.All.Count);
            for (int index = 0; index < count; index++)
            {
                if (shelfViews[index].TryRefuse(shelves.All[index], toy))
                    return;
            }
        }

        private void HandleToyPressed(int toy)
        {
            ToyPressed?.Invoke(toy);
        }

        private void HandleClosePressed()
        {
            ClosePressed?.Invoke();
        }
    }
}
