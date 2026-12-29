using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Switches, scenes and timing of the screens around a level. Times count from the
    /// moment the screen they belong to opens.
    /// </summary>
    [CreateAssetMenu(fileName = "UiFlowConfig", menuName = "Gravity Puzzle/Config/UI Flow")]
    public sealed class UiFlowConfig : ScriptableObject
    {
        [Header("Switch")]
        [Tooltip("Off returns the previous win panel. Nothing else has to change.")]
        [SerializeField] private bool useNewWinFlow = true;
        [Tooltip("Off goes from the rewards straight to the next level. Needs the new win flow.")]
        [SerializeField] private bool showHome = true;
        [Tooltip("On collects the coins and the other rewards on the Home screen. Off flies the coins on the reward screen and opens Home with everything already counted.")]
        [SerializeField] private bool collectRewardsOnHome = true;
        [Tooltip("On shows the structure the player builds in the middle of Home and opens the build screen. Off shows the next level there.")]
        [SerializeField] private bool showBuild = true;
        [Tooltip("On closes the build screen by itself when the player's last block was placed. Off waits for the close button.")]
        [SerializeField] private bool leaveBuildWithoutBlocks = true;
        [Tooltip("On also closes the build screen on a tap beside its controls. Off leaves only the close button.")]
        [SerializeField] private bool leaveBuildOnTapOutside = true;
        [Tooltip("On shows a play button on the build screen when there is nothing to build. Off shows only the hint.")]
        [SerializeField] private bool playFromBuild = true;
        [Tooltip("On opens the toy shop from its tab on Home, where the built toys stand and turn in 3D. Off keeps the tab locked.")]
        [SerializeField] private bool showToyShop = true;
        [Tooltip("On tells the story of the toy workshop when the player first comes to Home, and celebrates every full shelf with a look at the next one. Needs building switched on.")]
        [SerializeField] private bool showToyStory = true;
        [Tooltip("On takes a life for every lost attempt. Off lets the player try forever. Needs Home, which shows the lives.")]
        [SerializeField] private bool useLives = true;
        [Tooltip("On shows a quit button in the settings of a level. It leads to Home after a warning about the lost life, so it needs lives.")]
        [SerializeField] private bool showQuitButton = true;
        [Tooltip("On sells an unlocked booster for coins once the player has none left. Off locks its button then.")]
        [SerializeField] private bool sellBoosters = true;
        [Tooltip("On opens a chest with rewards on Home at every level chest. Off leaves the chest on the progress bar closed. Needs Home.")]
        [SerializeField] private bool openLevelChests = true;
        [Tooltip("On explains building and lives when the player first comes to Home. Needs at least one of them switched on.")]
        [SerializeField] private bool showHomeTutorial = true;
        [Tooltip("On lets the Home screen beat, float and twinkle while it waits for the player. Off keeps it still.")]
        [SerializeField] private bool animateHome = true;
        [Tooltip("Off shows the start-up picture on every loading cover. The game always starts with that picture.")]
        [SerializeField] private bool useNewLoadingLook = true;
        [Tooltip("The new look stays fully closed at least this long, so its text never just flashes.")]
        [Min(0f)] [SerializeField] private float loadingLookMinimumSeconds = .45f;

        [Header("Scenes")]
        [SerializeField] private string homeSceneName = "Home";
        [SerializeField] private string gameplaySceneName = "Scene1";

        [Header("Celebration Screen")]
        [Tooltip("Off opens the reward screen directly.")]
        [SerializeField] private bool showCelebration = true;
        [Tooltip("The reward screen opens after this time, or on a tap.")]
        [Min(0f)] [SerializeField] private float celebrationDuration = 2.5f;
        [Tooltip("Taps are ignored this long, so the last move of the level cannot skip the celebration.")]
        [Min(0f)] [SerializeField] private float celebrationSkipDelay = .5f;
        [Min(0f)] [SerializeField] private float medallionDelay = .1f;
        [Min(.01f)] [SerializeField] private float medallionPopDuration = .4f;
        [Tooltip("How far the medallion grows past its size before it settles.")]
        [Min(0f)] [SerializeField] private float medallionOvershoot = 3f;
        [Min(0f)] [SerializeField] private float logoLetterDelay = .18f;
        [Min(0f)] [SerializeField] private float logoLetterStagger = .045f;
        [Min(.01f)] [SerializeField] private float logoLetterPopDuration = .18f;
        [Min(0f)] [SerializeField] private float logoLetterOvershoot = 3f;
        [Min(0f)] [SerializeField] private float logoWordDelay = .5f;
        [Min(.01f)] [SerializeField] private float logoWordPopDuration = .3f;
        [Min(0f)] [SerializeField] private float logoWordOvershoot = 4.5f;
        [Min(0f)] [SerializeField] private float fireworksDelay = .95f;
        [Tooltip("Delay between two fireworks.")]
        [Min(0f)] [SerializeField] private float fireworkStagger = .13f;
        [Min(0f)] [SerializeField] private float logoExitDelay = 1.95f;
        [Min(.01f)] [SerializeField] private float logoExitDuration = .32f;

        [Header("Reward Screen")]
        [Tooltip("The streak panel is alone on screen until the piggy bank, rewards and level text pop in.")]
        [Min(0f)] [SerializeField] private float contentDelay = .3f;
        [Min(.01f)] [SerializeField] private float contentPopDuration = .2f;
        [SerializeField] private Ease popEase = Ease.OutBack;
        [Min(0f)] [SerializeField] private float titleDelay = .4f;
        [Tooltip("Delay between two letters of the title.")]
        [Min(0f)] [SerializeField] private float titleLetterStagger = .09f;
        [Min(.01f)] [SerializeField] private float titleLetterPopDuration = .22f;
        [Min(0f)] [SerializeField] private float buttonsDelay = 1.1f;
        [Tooltip("The doubled coins stay readable this long when the coins are collected on the Home screen.")]
        [Min(0f)] [SerializeField] private float doubledCoinsHold = .7f;

        [Header("Win Streak")]
        [Min(0f)] [SerializeField] private float streakFillDelay = .35f;
        [Min(.01f)] [SerializeField] private float streakFillDuration = .25f;
        [Tooltip("Extra scale of the reward icon when the streak is complete.")]
        [Min(0f)] [SerializeField] private float streakRewardPunchScale = .35f;
        [Min(.01f)] [SerializeField] private float streakRewardPunchDuration = .45f;
        [Tooltip("Extra scale of the line that tells about the unlimited lives.")]
        [Min(0f)] [SerializeField] private float livesHintPunchScale = .18f;

        [Header("Piggy Bank")]
        [Min(0f)] [SerializeField] private float piggyCoinDelay = .5f;
        [Min(0f)] [SerializeField] private float piggyCoinStagger = .1f;
        [Min(.01f)] [SerializeField] private float piggyCoinFallDuration = .28f;
        [SerializeField] private Ease piggyCoinFallEase = Ease.InQuad;
        [Tooltip("Extra scale of the piggy bank on each coin it receives.")]
        [Min(0f)] [SerializeField] private float piggyPunchScale = .06f;
        [Min(.01f)] [SerializeField] private float piggyPunchDuration = .12f;

        public bool UseNewWinFlow => useNewWinFlow;
        public bool ShowHome => showHome;
        public bool CollectRewardsOnHome => collectRewardsOnHome;
        public bool ShowBuild => showBuild;
        public bool LeaveBuildWithoutBlocks => leaveBuildWithoutBlocks;
        public bool LeaveBuildOnTapOutside => leaveBuildOnTapOutside;
        public bool PlayFromBuild => playFromBuild;
        public bool ShowToyShop => showToyShop && showBuild;
        public bool ShowToyStory => showToyStory && showBuild;
        public bool UseLives => useLives && useNewWinFlow && showHome;
        public bool ShowQuitButton => showQuitButton && UseLives;
        public bool OpenLevelChests => openLevelChests && useNewWinFlow && showHome;
        public bool SellBoosters => sellBoosters;
        public bool ShowHomeTutorial => showHomeTutorial;
        public bool AnimateHome => animateHome;
        public bool UseNewLoadingLook => useNewLoadingLook;
        public float LoadingLookMinimumSeconds => Mathf.Max(0f, loadingLookMinimumSeconds);
        public string HomeSceneName => homeSceneName;
        public string GameplaySceneName => gameplaySceneName;
        public bool ShowCelebration => showCelebration;
        public float CelebrationDuration => celebrationDuration;
        public float CelebrationSkipDelay => celebrationSkipDelay;
        public float MedallionDelay => medallionDelay;
        public float MedallionPopDuration => medallionPopDuration;
        public float MedallionOvershoot => medallionOvershoot;
        public float LogoLetterDelay => logoLetterDelay;
        public float LogoLetterStagger => logoLetterStagger;
        public float LogoLetterPopDuration => logoLetterPopDuration;
        public float LogoLetterOvershoot => logoLetterOvershoot;
        public float LogoWordDelay => logoWordDelay;
        public float LogoWordPopDuration => logoWordPopDuration;
        public float LogoWordOvershoot => logoWordOvershoot;
        public float FireworksDelay => fireworksDelay;
        public float FireworkStagger => fireworkStagger;
        public float LogoExitDelay => logoExitDelay;
        public float LogoExitDuration => logoExitDuration;
        public float ContentDelay => contentDelay;
        public float ContentPopDuration => contentPopDuration;
        public Ease PopEase => popEase;
        public float TitleDelay => titleDelay;
        public float TitleLetterStagger => titleLetterStagger;
        public float TitleLetterPopDuration => titleLetterPopDuration;
        public float ButtonsDelay => buttonsDelay;
        public float DoubledCoinsHold => doubledCoinsHold;
        public float StreakFillDelay => streakFillDelay;
        public float StreakFillDuration => streakFillDuration;
        public float StreakRewardPunchScale => streakRewardPunchScale;
        public float StreakRewardPunchDuration => streakRewardPunchDuration;
        public float LivesHintPunchScale => livesHintPunchScale;
        public float PiggyCoinDelay => piggyCoinDelay;
        public float PiggyCoinStagger => piggyCoinStagger;
        public float PiggyCoinFallDuration => piggyCoinFallDuration;
        public Ease PiggyCoinFallEase => piggyCoinFallEase;
        public float PiggyPunchScale => piggyPunchScale;
        public float PiggyPunchDuration => piggyPunchDuration;
    }
}
