using DG.Tweening;
using GravityPuzzle.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation of the level coin reward on the win panel. The balance is
    /// already credited by gameplay; this only counts the panel amount up, flies
    /// coins from the panel icon to the HUD counter and ticks the HUD from the
    /// previous balance to the new one. Lives on an always-active full-screen
    /// layer drawn above the win panel, so its coin images are prewarmed at scene load.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class WinCoinRewardPresentation : MonoBehaviour
    {
        [SerializeField] private CoinRewardPresentationConfig config;
        [Tooltip("Win panel coin amount text that counts up.")]
        [SerializeField] private TMP_Text panelAmountText;
        [Tooltip("Win panel coin icon the coins burst from.")]
        [SerializeField] private RectTransform flightSource;
        [Tooltip("HUD coin icon the coins fly to and punch.")]
        [SerializeField] private RectTransform hudTarget;
        [Tooltip("HUD coin balance text that ticks up as coins arrive.")]
        [SerializeField] private TMP_Text hudAmountText;
        [Tooltip("Inactive coin Image child of this layer, cloned at prewarm.")]
        [SerializeField] private Image coinTemplate;

        private RectTransform flightLayer;
        private Camera flightLayerCamera;
        private Camera sourceCamera;
        private Camera targetCamera;
        private RectTransform[] coins;
        private Vector3 hudBaseScale = Vector3.one;
        private Sequence sequence;
        private Tween hudPunch;
        private float panelCountValue;
        private int reward;
        private int fromBalance;
        private int toBalance;
        private int arrivedCoins;
        private bool playing;

        private void Awake()
        {
            flightLayer = (RectTransform)transform;
            flightLayerCamera = ResolveCanvasCamera(flightLayer);
            sourceCamera = ResolveCanvasCamera(flightSource);
            targetCamera = ResolveCanvasCamera(hudTarget);
            if (hudTarget != null)
                hudBaseScale = hudTarget.localScale;

            PrewarmCoins();
        }

        private void OnDisable()
        {
            Finish();
        }

        /// <summary>Keeps the HUD at the balance before the reward until the coins land.</summary>
        public void HoldHudAt(int balance)
        {
            if (hudAmountText != null)
                hudAmountText.SetText("{0}", balance);
        }

        public void Play(int rewardAmount, int previousBalance, int newBalance)
        {
            Finish();
            if (config == null || coins == null || rewardAmount <= 0)
            {
                Debug.LogWarning($"[WinCoinRewardPresentation] Skipped on '{name}': config, coins or reward missing.", this);
                return;
            }

            reward = rewardAmount;
            fromBalance = previousBalance;
            toBalance = newBalance;
            arrivedCoins = 0;
            playing = true;
            panelCountValue = 0f;
            SetPanelAmount(0);
            HoldHudAt(previousBalance);

            sequence = DOTween.Sequence()
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .AppendInterval(config.CountDelay)
                .Append(DOTween.To(() => panelCountValue, SetPanelCount, reward, config.CountDuration)
                    .SetEase(config.CountEase))
                .AppendCallback(LaunchCoins);
        }

        private void LaunchCoins()
        {
            Vector2 source = ToLayerPoint(flightSource, sourceCamera);
            Vector2 target = ToLayerPoint(hudTarget, targetCamera);
            for (int index = 0; index < coins.Length; index++)
            {
                RectTransform coin = coins[index];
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
                    .OnComplete(() => HandleCoinArrived(coin));
            }
        }

        private void HandleCoinArrived(RectTransform coin)
        {
            coin.gameObject.SetActive(false);
            arrivedCoins++;
            int balance = arrivedCoins >= coins.Length
                ? toBalance
                : Mathf.RoundToInt(Mathf.Lerp(fromBalance, toBalance, (float)arrivedCoins / coins.Length));
            HoldHudAt(balance);
            PunchHud();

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

        /// <summary>Snaps every value to its final state and returns coins to the pool.</summary>
        private void Finish()
        {
            sequence?.Kill();
            sequence = null;
            hudPunch?.Kill();
            hudPunch = null;
            if (hudTarget != null)
                hudTarget.localScale = hudBaseScale;

            if (coins != null)
            {
                for (int index = 0; index < coins.Length; index++)
                {
                    coins[index].DOKill();
                    coins[index].gameObject.SetActive(false);
                }
            }

            if (!playing)
                return;

            playing = false;
            SetPanelAmount(reward);
            HoldHudAt(toBalance);
        }

        private void SetPanelCount(float value)
        {
            panelCountValue = value;
            SetPanelAmount(Mathf.RoundToInt(value));
        }

        private void SetPanelAmount(int amount)
        {
            if (panelAmountText != null)
                panelAmountText.SetText("{0}", amount);
        }

        private void PrewarmCoins()
        {
            if (config == null || coinTemplate == null || flightSource == null || hudTarget == null)
            {
                Debug.LogWarning($"[WinCoinRewardPresentation] '{name}' needs config, coin template, flight source and HUD target.", this);
                return;
            }

            coinTemplate.raycastTarget = false;
            coinTemplate.gameObject.SetActive(false);
            coins = new RectTransform[config.CoinCount];
            coins[0] = coinTemplate.rectTransform;
            for (int index = 1; index < coins.Length; index++)
            {
                Image clone = Instantiate(coinTemplate, flightLayer);
                clone.name = coinTemplate.name + " " + index;
                coins[index] = clone.rectTransform;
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
