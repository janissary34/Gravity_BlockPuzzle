using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation of the level coin reward. The balance is already credited
    /// by gameplay; this keeps the HUD counter at the old balance and above the
    /// win panel's dark background, then on claim flies a few symbolic coins
    /// from the panel icon to the HUD. Each arrival counts the counter toward the
    /// new balance, punches it, plays a small gold sparkle and a coin sound.
    /// Lives on an always-active full-screen layer drawn above the win panel,
    /// so its images are prewarmed at scene load. The Home screen flies its coins with it too.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class WinCoinRewardPresentation : MonoBehaviour
    {
        [SerializeField] private CoinRewardPresentationConfig config;
        [Tooltip("Win panel coin icon the coins burst from.")]
        [SerializeField] private RectTransform flightSource;
        [Tooltip("HUD coin icon the coins fly to and punch.")]
        [SerializeField] private RectTransform hudTarget;
        [Tooltip("HUD coin balance text that ticks up as coins arrive.")]
        [SerializeField] private TMP_Text hudAmountText;
        [Tooltip("Canvas on the HUD coin object; raised above the win panel's dark background while the panel is open.")]
        [SerializeField] private Canvas hudCoinCanvas;
        [Tooltip("Inactive small coin Image child of this layer, cloned at prewarm.")]
        [SerializeField] private Image coinTemplate;
        [Tooltip("Inactive gold sparkle Image child of this layer, cloned at prewarm.")]
        [SerializeField] private Image sparkleTemplate;

        private RectTransform flightLayer;
        private Camera flightLayerCamera;
        private Camera sourceCamera;
        private Camera targetCamera;
        private RectTransform[] coins;
        private Image[] sparkles;
        private Vector3 hudBaseScale = Vector3.one;
        private Color sparkleBaseColor = Color.white;
        private Tween hudPunch;
        private Tween balanceRoll;
        private TweenCallback<int> showBalanceCallback;
        private int shownBalance;
        private int rollTarget;
        private bool hudRaised;
        private bool hudBaseOverrideSorting;
        private int hudBaseSortingOrder;
        private int fromBalance;
        private int toBalance;
        private int arrivedCoins;
        private bool playing;

        private void Awake()
        {
            showBalanceCallback = ShowBalance;
            flightLayer = (RectTransform)transform;
            flightLayerCamera = ResolveCanvasCamera(flightLayer);
            sourceCamera = ResolveCanvasCamera(flightSource);
            targetCamera = ResolveCanvasCamera(hudTarget);
            if (hudTarget != null)
                hudBaseScale = hudTarget.localScale;

            Prewarm();
        }

        private void OnDisable()
        {
            Complete();
            LowerHud();
        }

        /// <summary>Keeps the HUD at the balance before the reward until the coins land.</summary>
        public void HoldHudAt(int balance)
        {
            balanceRoll?.Kill();
            balanceRoll = null;
            ShowBalance(balance);
        }

        /// <summary>Counts the HUD from one balance to another. False when nothing can be shown.</summary>
        public bool TryRollHud(int previousBalance, int newBalance)
        {
            if (hudAmountText == null || config == null || !isActiveAndEnabled)
                return false;

            HoldHudAt(previousBalance);
            RollHudTo(newBalance);
            return true;
        }

        private void RollHudTo(int balance)
        {
            balanceRoll?.Kill();
            rollTarget = balance;
            balanceRoll = DOVirtual.Int(shownBalance, balance, config.CounterRollDuration, showBalanceCallback)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable);
        }

        private void ShowBalance(int balance)
        {
            shownBalance = balance;
            if (hudAmountText != null)
                hudAmountText.SetText("{0}", balance);
        }

        /// <summary>Draws the HUD coin counter above the win panel's dark background.</summary>
        public void RaiseHudAboveOverlay()
        {
            if (hudCoinCanvas == null || config == null || hudRaised)
                return;

            hudBaseOverrideSorting = hudCoinCanvas.overrideSorting;
            hudBaseSortingOrder = hudCoinCanvas.sortingOrder;
            hudCoinCanvas.overrideSorting = true;
            hudCoinCanvas.sortingOrder = config.HudCoinSortingOrder;
            hudRaised = true;
        }

        /// <summary>
        /// Flies the claim coins to the HUD. Returns the seconds until the last
        /// coin has landed (0 when nothing plays), so the caller can wait on time
        /// instead of on a tween callback. <paramref name="source"/> replaces the
        /// authored icon the coins leave from and must be on the same canvas.
        /// </summary>
        public float PlayClaim(int previousBalance, int newBalance, RectTransform source = null)
        {
            Complete();
            if (config == null || coins == null)
            {
                HoldHudAt(newBalance);
                return 0f;
            }

            fromBalance = previousBalance;
            toBalance = newBalance;
            arrivedCoins = 0;
            playing = true;
            HoldHudAt(previousBalance);
            LaunchCoins(source != null ? source : flightSource);
            return config.ClaimDuration;
        }

        private void LaunchCoins(RectTransform sourceIcon)
        {
            Vector2 source = ToLayerPoint(sourceIcon, sourceCamera);
            Vector2 target = ToLayerPoint(hudTarget, targetCamera);
            for (int index = 0; index < coins.Length; index++)
            {
                RectTransform coin = coins[index];
                int coinIndex = index;
                Vector2 burst = source + Random.insideUnitCircle * config.BurstRadius;
                coin.localPosition = source;
                coin.localScale = Vector3.zero;
                coin.gameObject.SetActive(true);

                DOTween.Sequence()
                    .SetUpdate(true)
                    .SetLink(coin.gameObject, LinkBehaviour.KillOnDisable)
                    .Append(coin.DOLocalMove(burst, config.BurstDuration).SetEase(config.BurstEase))
                    .Join(coin.DOScale(1f, config.BurstDuration).SetEase(config.BurstEase))
                    .AppendInterval(index * config.FlightStagger)
                    .Append(coin.DOLocalMove(target, config.FlightDuration).SetEase(config.FlightEase))
                    .Join(coin.DOScale(config.ArrivalScale, config.FlightDuration).SetEase(config.FlightEase))
                    .OnComplete(() => HandleCoinArrived(coinIndex, target));
            }
        }

        private void HandleCoinArrived(int coinIndex, Vector2 target)
        {
            coins[coinIndex].gameObject.SetActive(false);
            arrivedCoins++;
            int balance = arrivedCoins >= coins.Length
                ? toBalance
                : Mathf.RoundToInt(Mathf.Lerp(fromBalance, toBalance, (float)arrivedCoins / coins.Length));
            RollHudTo(balance);
            PunchHud();
            PlaySparkle(sparkles[coinIndex], target);
            SoundFeedbackRuntime.CoinCollected();

            if (arrivedCoins >= coins.Length)
                playing = false;
        }

        private void PunchHud()
        {
            if (hudTarget == null)
                return;

            hudPunch?.Kill();
            hudTarget.localScale = hudBaseScale;
            hudPunch = hudTarget
                .DOPunchScale(hudBaseScale * config.HudPunchScale, config.HudPunchDuration, 1, 0f)
                .SetUpdate(true)
                .SetLink(hudTarget.gameObject, LinkBehaviour.KillOnDisable);
        }

        private void PlaySparkle(Image sparkle, Vector2 target)
        {
            if (sparkle == null)
                return;

            RectTransform rect = sparkle.rectTransform;
            rect.localPosition = target;
            rect.localScale = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            sparkle.color = sparkleBaseColor;
            sparkle.gameObject.SetActive(true);

            float duration = config.SparkleDuration;
            DOTween.Sequence()
                .SetUpdate(true)
                .SetLink(sparkle.gameObject, LinkBehaviour.KillOnDisable)
                .Append(rect.DOScale(config.SparkleScale, duration * .4f).SetEase(Ease.OutQuad))
                .Append(rect.DOScale(0f, duration * .6f).SetEase(Ease.InQuad))
                .Insert(0f, rect.DOLocalRotate(new Vector3(0f, 0f, config.SparkleRotation), duration))
                .Insert(duration * .4f, sparkle.DOFade(0f, duration * .6f))
                .OnComplete(() => sparkle.gameObject.SetActive(false));
        }

        /// <summary>Snaps the counter to its final value and returns every image to the pool.</summary>
        public void Complete()
        {
            hudPunch?.Kill();
            hudPunch = null;
            if (hudTarget != null)
                hudTarget.localScale = hudBaseScale;

            if (balanceRoll != null && balanceRoll.IsActive())
                HoldHudAt(rollTarget);

            DeactivateAll(coins);
            if (sparkles != null)
            {
                for (int index = 0; index < sparkles.Length; index++)
                {
                    if (sparkles[index] == null)
                        continue;

                    sparkles[index].rectTransform.DOKill();
                    sparkles[index].DOKill();
                    sparkles[index].gameObject.SetActive(false);
                }
            }

            if (!playing)
                return;

            playing = false;
            HoldHudAt(toBalance);
        }

        private void LowerHud()
        {
            if (!hudRaised || hudCoinCanvas == null)
                return;

            hudCoinCanvas.overrideSorting = hudBaseOverrideSorting;
            hudCoinCanvas.sortingOrder = hudBaseSortingOrder;
            hudRaised = false;
        }

        private static void DeactivateAll(RectTransform[] rects)
        {
            if (rects == null)
                return;

            for (int index = 0; index < rects.Length; index++)
            {
                rects[index].DOKill();
                rects[index].gameObject.SetActive(false);
            }
        }

        private void Prewarm()
        {
            if (config == null || coinTemplate == null || flightSource == null || hudTarget == null)
            {
                Debug.LogWarning($"[WinCoinRewardPresentation] '{name}' needs config, coin template, flight source and HUD target.", this);
                return;
            }

            int count = config.CoinCount;
            coins = new RectTransform[count];
            sparkles = new Image[count];
            coinTemplate.raycastTarget = false;
            coinTemplate.gameObject.SetActive(false);
            coins[0] = coinTemplate.rectTransform;
            if (sparkleTemplate != null)
            {
                sparkleTemplate.raycastTarget = false;
                sparkleTemplate.gameObject.SetActive(false);
                sparkleBaseColor = sparkleTemplate.color;
                sparkles[0] = sparkleTemplate;
            }

            for (int index = 1; index < count; index++)
            {
                Image coin = Instantiate(coinTemplate, flightLayer);
                coin.name = coinTemplate.name + " " + index;
                coins[index] = coin.rectTransform;
                if (sparkleTemplate != null)
                {
                    Image sparkle = Instantiate(sparkleTemplate, flightLayer);
                    sparkle.name = sparkleTemplate.name + " " + index;
                    sparkles[index] = sparkle;
                }
            }

            // Sparkles draw above the arriving coins.
            if (sparkleTemplate != null)
            {
                for (int index = 0; index < count; index++)
                    sparkles[index].rectTransform.SetAsLastSibling();
            }
        }

        private Vector2 ToLayerPoint(RectTransform rect, Camera rectCamera)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(rectCamera, rect.position);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(flightLayer, screen, flightLayerCamera, out Vector2 local);
            return local;
        }

        private static Camera ResolveCanvasCamera(Transform rect)
        {
            if (rect == null)
                return null;

            Canvas canvas = rect.GetComponentInParent<Canvas>(true);
            if (canvas == null)
                return null;

            canvas = canvas.rootCanvas;
            return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }
    }
}
