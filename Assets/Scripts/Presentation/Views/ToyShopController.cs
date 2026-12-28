using System;
using GravityPuzzle.Config;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;

namespace GravityPuzzle.Presentation.Views
{
    public enum ToyShopState
    {
        Closed,
        Shelves,
        Looking
    }

    /// <summary>Runs the toy shop: the shelves and, from there, one built toy at a time. It changes no progress.</summary>
    public sealed class ToyShopController : IDisposable
    {
        private readonly ToyShopView view;
        private readonly IPlayerBuildService build;
        private readonly BuildStructureCatalog catalog;
        private readonly ToyShelves shelves;
        private readonly StateMachine<ToyShopState> state = new StateMachine<ToyShopState>(
            ToyShopState.Closed,
            new[]
            {
                new StateTransition<ToyShopState>(ToyShopState.Closed, ToyShopState.Shelves),
                new StateTransition<ToyShopState>(ToyShopState.Shelves, ToyShopState.Closed),
                new StateTransition<ToyShopState>(ToyShopState.Shelves, ToyShopState.Looking),
                new StateTransition<ToyShopState>(ToyShopState.Looking, ToyShopState.Shelves)
            });

        public ToyShopController(
            ToyShopView view, IPlayerBuildService build, BuildStructureCatalog catalog, ToyShelves shelves)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.build = build ?? throw new ArgumentNullException(nameof(build));
            this.catalog = catalog != null ? catalog : throw new ArgumentNullException(nameof(catalog));
            this.shelves = shelves ?? throw new ArgumentNullException(nameof(shelves));
            view.ClosePressed += HandleClosePressed;
            view.ToyPressed += HandleToyPressed;
            view.Viewer.ClosePressed += HandleViewerClosePressed;
        }

        public ToyShopState State => state.Current;

        /// <summary>The player left the shop.</summary>
        public event Action Closed;

        public void Open()
        {
            if (state.Current == ToyShopState.Closed && state.TryTransition(ToyShopState.Shelves))
                view.Open(shelves, catalog, build.FinishedStructures);
        }

        public void Dispose()
        {
            view.ClosePressed -= HandleClosePressed;
            view.ToyPressed -= HandleToyPressed;
            view.Viewer.ClosePressed -= HandleViewerClosePressed;
        }

        private void HandleToyPressed(int toy)
        {
            if (state.Current != ToyShopState.Shelves)
                return;

            if (toy >= build.FinishedStructures)
                view.Refuse(toy);
            else if (state.TryTransition(ToyShopState.Looking))
                view.Viewer.Open(catalog.CreateSolid(toy), catalog.GetName(toy), catalog.GetCategory(toy));
        }

        private void HandleViewerClosePressed()
        {
            if (state.Current == ToyShopState.Looking && state.TryTransition(ToyShopState.Shelves))
                view.Viewer.Close();
        }

        private void HandleClosePressed()
        {
            if (state.Current != ToyShopState.Shelves || !state.TryTransition(ToyShopState.Closed))
                return;

            view.Close();
            Closed?.Invoke();
        }
    }
}
