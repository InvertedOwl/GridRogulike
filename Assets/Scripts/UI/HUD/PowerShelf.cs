using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards.Actions;
using Entities;
using TMPro;
using Types.Statuses;
using UnityEngine;

namespace Util
{
    /// <summary>
    /// Shows the player's powers in a column on the side of the screen, one rules-style panel each, and
    /// each time a power fires, pulses its panel and slides out the actions it ran as card action lines.
    /// Powers never show on the player. Follows the player's statuses, so panels come and go on their own
    /// (and clear when combat ends).
    /// </summary>
    public class PowerShelf : MonoBehaviour
    {
        [Tooltip("Panel for each power. Use the rules panel (Prefabs/UI/Environ); it needs an EnvironMonobehavior.")]
        public GameObject powerPanelPrefab;
        [Tooltip("Where power panels go: an object with a Vertical Layout Group, on the left (the rules column is on the right).")]
        public Transform shelfParent;
        [Tooltip("One line per action in the trigger pop-out. Use the card's action line (Prefabs/UI/Action Texts/Normal Text).")]
        public GameObject actionLinePrefab;
        [Tooltip("Where pop-outs go. Keep it outside any layout group, under the same canvas as the shelf. Defaults to this object.")]
        public RectTransform popOutParent;

        [Header("Look")]
        public float panelScale = 1f;
        public float actionLineScale = 1f;
        [Tooltip("Gap between action lines in a pop-out, in the pop-out parent's units.")]
        public float actionLineSpacing = 40f;
        [Tooltip("Where a pop-out slides to from its power's panel, in the pop-out parent's units. Positive x is right, toward the board from a shelf on the left.")]
        public Vector2 popOutOffset = new Vector2(260f, 0f);
        [Tooltip("How much a panel grows when its power fires.")]
        public float pulseScale = 1.15f;

        [Header("Timing (seconds at animation speed 1)")]
        public float pulseSeconds = 0.3f;
        public float popOutSlideSeconds = 0.25f;
        public float popOutHoldSeconds = 1.2f;
        public float popOutFadeSeconds = 0.3f;

        private class ShelfPanel
        {
            public GameObject Root;
            public EnvironMonobehavior Environ;
            public int ShownAmount = int.MinValue;
            public Coroutine Pulse;
            public int OpenPopOuts;
        }

        private readonly Dictionary<PowerStatus, ShelfPanel> _panels = new Dictionary<PowerStatus, ShelfPanel>();
        private readonly List<PowerStatus> _currentPowers = new List<PowerStatus>();
        // Pop-outs still showing. A coroutine stopped by disabling skips its finally, so these are cleared here.
        private readonly HashSet<GameObject> _popOuts = new HashSet<GameObject>();

        private void OnEnable()
        {
            PowerStatus.Triggered += OnPowerTriggered;
        }

        private void OnDisable()
        {
            PowerStatus.Triggered -= OnPowerTriggered;

            foreach (GameObject popOut in _popOuts)
            {
                if (popOut != null)
                    Destroy(popOut);
            }

            _popOuts.Clear();
            foreach (ShelfPanel panel in _panels.Values)
            {
                panel.OpenPopOuts = 0;
                panel.Pulse = null;
                if (panel.Root != null)
                    panel.Root.transform.localScale = Vector3.one * panelScale;
            }
        }

        private void Update()
        {
            CollectPlayerPowers(_currentPowers);

            foreach (PowerStatus gone in _panels.Keys.Where(power => !_currentPowers.Contains(power)).ToList())
            {
                if (_panels[gone].Root != null)
                    Destroy(_panels[gone].Root);
                _panels.Remove(gone);
            }

            foreach (PowerStatus power in _currentPowers)
            {
                ShelfPanel panel = GetOrAddPanel(power);
                if (panel != null && panel.ShownAmount != power.Amount)
                    ShowPower(panel, power);
            }
        }

        private static void CollectPlayerPowers(List<PowerStatus> powers)
        {
            powers.Clear();
            Player player = Player.Instance;
            if (player == null || player.statusManager == null)
                return;

            foreach (AbstractStatus status in player.statusManager.statusList)
            {
                if (status is PowerStatus power && power.Amount > 0)
                    powers.Add(power);
            }
        }

        private ShelfPanel GetOrAddPanel(PowerStatus power)
        {
            if (_panels.TryGetValue(power, out ShelfPanel existing))
                return existing;

            if (powerPanelPrefab == null || shelfParent == null)
                return null;

            GameObject root = Instantiate(powerPanelPrefab, shelfParent);
            root.name = power.PowerName;
            root.transform.localScale = Vector3.one * panelScale;
            ShelfPanel panel = new ShelfPanel
            {
                Root = root,
                Environ = root.GetComponent<EnvironMonobehavior>()
            };
            _panels[power] = panel;

            // Flips in like a new rule does.
            EaseRotation flip = root.GetComponent<EaseRotation>();
            if (flip != null)
            {
                flip.InstantSend(new Vector3(110, 0, 0));
                flip.SendToRotation(Vector3.zero);
            }

            return panel;
        }

        // The description follows Amount, so it's redrawn when the power stacks.
        private static void ShowPower(ShelfPanel panel, PowerStatus power)
        {
            panel.ShownAmount = power.Amount;
            if (panel.Environ != null)
                panel.Environ.SetEnviron(power.PowerName, InfoPanelManager.FormatText(power.Description), power.Color);
        }

        private void OnPowerTriggered(PowerStatus power, IReadOnlyList<AbstractAction> actions)
        {
            if (power == null || power.Entity == null || power.Entity != Player.Instance)
                return;

            ShelfPanel panel = GetOrAddPanel(power);
            if (panel == null || panel.Root == null)
                return;

            ShowPower(panel, power);

            if (panel.Pulse != null)
                StopCoroutine(panel.Pulse);
            panel.Pulse = StartCoroutine(PulsePanel(panel));

            StartCoroutine(PopOut(panel, power, actions));
        }

        private static float AnimationSpeed => Mathf.Max(0.1f, GameSettings.AnimationSpeed);

        private IEnumerator PulsePanel(ShelfPanel panel)
        {
            Transform target = panel.Root.transform;
            Vector3 restScale = Vector3.one * panelScale;
            float duration = Mathf.Max(0.01f, pulseSeconds / AnimationSpeed);

            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                if (target == null)
                    yield break;

                // Up and back down: 0 -> 1 -> 0 over the pulse.
                float bump = Mathf.Sin(elapsed / duration * Mathf.PI);
                target.localScale = restScale * Mathf.Lerp(1f, pulseScale, bump);
                yield return null;
            }

            if (target != null)
                target.localScale = restScale;
            panel.Pulse = null;
        }

        private IEnumerator PopOut(ShelfPanel panel, PowerStatus power, IReadOnlyList<AbstractAction> actions)
        {
            if (actionLinePrefab == null || actions == null)
                yield break;

            List<AbstractAction> shown = actions.Where(action => action != null && action.visible).ToList();
            if (shown.Count == 0)
                yield break;

            RectTransform parent = popOutParent != null ? popOutParent : transform as RectTransform;
            if (parent == null)
                yield break;

            GameObject popOut = new GameObject(power.PowerName + " Pop-out", typeof(RectTransform), typeof(CanvasGroup));
            RectTransform popOutRect = popOut.GetComponent<RectTransform>();
            popOutRect.SetParent(parent, false);
            CanvasGroup group = popOut.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0f;
            _popOuts.Add(popOut);

            // One action line each, stacked and centred on the panel.
            float top = (shown.Count - 1) * actionLineSpacing * 0.5f;
            for (int i = 0; i < shown.Count; i++)
            {
                GameObject line = Instantiate(actionLinePrefab, popOutRect);
                line.transform.localScale = Vector3.one * actionLineScale;
                line.transform.localPosition = new Vector3(0f, top - i * actionLineSpacing, 0f);
                TextMeshProUGUI lineText = line.GetComponentInChildren<TextMeshProUGUI>();
                if (lineText != null)
                    lineText.text = InfoPanelManager.FormatText(shown[i].GetText());
            }

            // A power that fires again before its last pop-out is gone stacks the new one below it.
            float stackDrop = panel.OpenPopOuts * (shown.Count + 1) * actionLineSpacing;
            panel.OpenPopOuts++;

            Vector3 PanelPoint() => parent.InverseTransformPoint(panel.Root.transform.position);
            Vector3 offset = new Vector3(popOutOffset.x, popOutOffset.y - stackDrop, 0f);

            try
            {
                float slide = Mathf.Max(0.01f, popOutSlideSeconds / AnimationSpeed);
                for (float elapsed = 0f; elapsed < slide; elapsed += Time.deltaTime)
                {
                    if (panel.Root == null)
                        yield break;

                    float t = EaseRotation.EaseInOutCubic(elapsed / slide);
                    popOutRect.localPosition = PanelPoint() + offset * t;
                    group.alpha = t;
                    yield return null;
                }

                float hold = popOutHoldSeconds / AnimationSpeed;
                for (float elapsed = 0f; elapsed < hold; elapsed += Time.deltaTime)
                {
                    if (panel.Root == null)
                        yield break;

                    popOutRect.localPosition = PanelPoint() + offset;
                    group.alpha = 1f;
                    yield return null;
                }

                float fade = Mathf.Max(0.01f, popOutFadeSeconds / AnimationSpeed);
                for (float elapsed = 0f; elapsed < fade; elapsed += Time.deltaTime)
                {
                    if (panel.Root == null)
                        yield break;

                    popOutRect.localPosition = PanelPoint() + offset;
                    group.alpha = 1f - elapsed / fade;
                    yield return null;
                }
            }
            finally
            {
                panel.OpenPopOuts = Mathf.Max(0, panel.OpenPopOuts - 1);
                _popOuts.Remove(popOut);
                if (popOut != null)
                    Destroy(popOut);
            }
        }
    }
}
