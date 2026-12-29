using System;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Infrastructure.Services;

namespace GravityPuzzle.Presentation.Views
{
    public enum HomeTutorialState
    {
        /// <summary>Until Home takes input and there is something to explain.</summary>
        Waiting,
        Story,
        OpenBuild,
        Hold,
        Building,
        HoldAgain,
        LeaveBuild,
        Lives,
        Done
    }

    /// <summary>
    /// Tells a player who comes to Home for the first time the story of the toy workshop,
    /// leads them to the build screen, lets them build and then explains the lives. It follows the two screens and changes neither
    /// blocks nor lives. Play stays closed until it is over.
    /// </summary>
    public sealed class HomeTutorialController : IDisposable
    {
        private readonly HomeTutorialView view;
        private readonly HomeFlowController flow;
        private readonly BuildScreenController buildScreen;
        private readonly IPlayerBuildService build;
        private readonly bool explainsBuild;
        private readonly bool explainsLives;
        private readonly Action storyTold;
        private readonly Action finished;
        private readonly StateMachine<HomeTutorialState> state = new StateMachine<HomeTutorialState>(
            HomeTutorialState.Waiting,
            new[]
            {
                new StateTransition<HomeTutorialState>(HomeTutorialState.Waiting, HomeTutorialState.Story),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Story, HomeTutorialState.Waiting),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Waiting, HomeTutorialState.OpenBuild),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Waiting, HomeTutorialState.Done),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Waiting, HomeTutorialState.Lives),
                new StateTransition<HomeTutorialState>(HomeTutorialState.OpenBuild, HomeTutorialState.Hold),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Hold, HomeTutorialState.Building),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Building, HomeTutorialState.HoldAgain),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Building, HomeTutorialState.LeaveBuild),
                // The screen closes by itself when the blocks run out.
                new StateTransition<HomeTutorialState>(HomeTutorialState.Building, HomeTutorialState.Lives),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Building, HomeTutorialState.Done),
                new StateTransition<HomeTutorialState>(HomeTutorialState.HoldAgain, HomeTutorialState.Building),
                new StateTransition<HomeTutorialState>(HomeTutorialState.HoldAgain, HomeTutorialState.Lives),
                new StateTransition<HomeTutorialState>(HomeTutorialState.HoldAgain, HomeTutorialState.Done),
                new StateTransition<HomeTutorialState>(HomeTutorialState.LeaveBuild, HomeTutorialState.Lives),
                new StateTransition<HomeTutorialState>(HomeTutorialState.LeaveBuild, HomeTutorialState.Done),
                new StateTransition<HomeTutorialState>(HomeTutorialState.Lives, HomeTutorialState.Done)
            });

        private bool hasStoryToTell;

        /// <param name="storyTold">Called once, when the player went on from the story.</param>
        /// <param name="finished">Called once, when the player has seen everything else.</param>
        public HomeTutorialController(
            HomeTutorialView view,
            HomeFlowController flow,
            BuildScreenController buildScreen,
            IPlayerBuildService build,
            bool tellsStory,
            bool explainsBuild,
            bool explainsLives,
            Action storyTold,
            Action finished)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.flow = flow ?? throw new ArgumentNullException(nameof(flow));
            this.buildScreen = buildScreen ?? throw new ArgumentNullException(nameof(buildScreen));
            this.build = build ?? throw new ArgumentNullException(nameof(build));
            this.storyTold = storyTold ?? throw new ArgumentNullException(nameof(storyTold));
            this.finished = finished ?? throw new ArgumentNullException(nameof(finished));
            hasStoryToTell = tellsStory;
            this.explainsBuild = explainsBuild;
            this.explainsLives = explainsLives;
            flow.StateChanged += HandleFlowChanged;
            buildScreen.Opened += HandleBuildScreenOpened;
            buildScreen.StateChanged += HandleBuildScreenChanged;
            view.Tapped += HandleTapped;
        }

        public HomeTutorialState State => state.Current;

        public void Dispose()
        {
            flow.StateChanged -= HandleFlowChanged;
            buildScreen.Opened -= HandleBuildScreenOpened;
            buildScreen.StateChanged -= HandleBuildScreenChanged;
            view.Tapped -= HandleTapped;
        }

        private void HandleFlowChanged(HomeFlowState flowState)
        {
            if (flowState != HomeFlowState.Idle)
                return;

            if (state.Current == HomeTutorialState.Waiting && hasStoryToTell)
                Show(HomeTutorialState.Story, HomeTutorialStep.Story, HomeInputLock.Everything);
            else if (state.Current == HomeTutorialState.Waiting)
                Explain();
            else if (state.Current != HomeTutorialState.Done)
                ExplainLivesOrFinish();
        }

        private void Explain()
        {
            if (!explainsBuild)
                ExplainLivesOrFinish();
            // Without blocks there is nothing to try. The next win brings some.
            else if (build.CanBuild)
                Show(HomeTutorialState.OpenBuild, HomeTutorialStep.OpenBuild);
        }

        private void HandleBuildScreenOpened()
        {
            if (state.Current == HomeTutorialState.OpenBuild)
                Show(HomeTutorialState.Hold, HomeTutorialStep.Hold);
        }

        private void HandleBuildScreenChanged(BuildScreenState screenState)
        {
            if (screenState == BuildScreenState.Opening && state.Current == HomeTutorialState.OpenBuild)
            {
                view.Hide();
            }
            else if (screenState == BuildScreenState.Building &&
                (state.Current == HomeTutorialState.Hold || state.Current == HomeTutorialState.HoldAgain))
            {
                state.TryTransition(HomeTutorialState.Building);
                view.Hide();
            }
            else if (screenState == BuildScreenState.Idle && state.Current == HomeTutorialState.Building)
            {
                if (build.CanBuild)
                    Show(HomeTutorialState.HoldAgain, HomeTutorialStep.HoldAgain);
                else
                    Show(HomeTutorialState.LeaveBuild, HomeTutorialStep.LeaveBuild);
            }
        }

        private void HandleTapped()
        {
            if (state.Current == HomeTutorialState.Lives)
                Finish();
            else if (state.Current == HomeTutorialState.Story)
                EndStory();
        }

        private void EndStory()
        {
            hasStoryToTell = false;
            storyTold();
            flow.InputLock = HomeInputLock.None;
            state.TryTransition(HomeTutorialState.Waiting);
            Explain();
            if (state.Current == HomeTutorialState.Waiting)
                view.Hide();
        }

        private void ExplainLivesOrFinish()
        {
            if (explainsLives)
                Show(HomeTutorialState.Lives, HomeTutorialStep.Lives);
            else
                Finish();
        }

        private void Show(
            HomeTutorialState next, HomeTutorialStep step, HomeInputLock inputLock = HomeInputLock.OnlyBuild)
        {
            if (!state.TryTransition(next))
                return;

            flow.InputLock = inputLock;
            view.Show(step);
        }

        private void Finish()
        {
            if (!state.TryTransition(HomeTutorialState.Done))
                return;

            flow.InputLock = HomeInputLock.None;
            view.Hide();
            // After the story alone there is no tutorial to remember.
            if (explainsBuild || explainsLives)
                finished();
        }
    }
}
