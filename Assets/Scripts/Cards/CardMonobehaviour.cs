using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards;
using Cards.Actions;
using WorldEvents;
using Cards.CardList;
using Cards.CardStatuses;
using Entities;
using Grid;
using Passives;
using ScriptableObjects;
using StateManager;
using TMPro;
using Types.CardRestrictions;
using Types.Passives;
using Types.Statuses;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Util;

/// <summary>
/// A card object: in the hand, a shop, a reward or the deck view. Shows the card, and in a fight handles
/// selecting it (first click), picking its target or previewing its attack, and playing it (second click, a
/// click on its target, or a drag). Dragging lives in <see cref="CardDrag"/>, and building the card's events
/// in <see cref="CardWorldEventBuilder"/>.
/// </summary>
public class CardMonobehaviour : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerClickHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public TextMeshProUGUI titleText;
    public TextMeshProUGUI costText;
    public bool used = false;
    public bool played;
    public CardStatusDatabase.CardStatus? CardStatus;
    public bool onlyDisplay = false;
    public RandomPitchSound sound;

    public Image rangeIcon;
    public TextMeshProUGUI rangeText;

    // Background of the target band (GOList key "RangeBG"), tinted by the card's target type.
    [Header("Target band colors")]
    [SerializeField] private Color selfTargetColor = new Color(0.19f, 0.33f, 0.23f);
    [SerializeField] private Color areaTargetColor = new Color(0.33f, 0.23f, 0.45f);
    [SerializeField] private Color singleTargetColor = new Color(0.37f, 0.16f, 0.17f);

    public float CostOverride = -1f;
    public GameObject MainPanel;
    public GameObject inactiveImage;
    public GOList GoList;
    public InfoPanelManager InfoPanel;
    public CardStatusDatabase cardStatusDatabase;
    public SpriteDatabase spriteDatabase;

    public float hoverScale = 1.05f;
    public float hoverOffset = 60;
    [SerializeField, Min(0f)] private float clickDragGraceDistance = 30f;

    // The action text objects currently on the card.
    public List<GameObject> types = new List<GameObject>();

    public bool inactive;
    public Action CardClickedCallback;
    public int sortingLayer = 170;
    public int siblingIndex;

    private Card _card;
    private bool _cardSet;
    private bool _isPointerOver;
    // Selected and waiting for the player to click one of its target tiles.
    private bool _waitingForTarget;
    // Played while an earlier play was still landing: it waits in the play queue (see CardPlayQueue).
    private bool _queued;
    private Color? _rangeBgDefaultColor;
    // Each normal action's text, to refresh with preview numbers.
    private readonly Dictionary<TextMeshProUGUI, AbstractAction> _actionTexts = new();
    private CardDrag _drag;
    private CardWorldEventBuilder _events;

    public Card Card => _card;
    public bool IsWaitingForTarget => _waitingForTarget;
    /// <summary>Played while an earlier play was landing, and waiting in the play queue for its turn.</summary>
    public bool IsQueued => _queued;
    /// <summary>The target the player is hovering while picking one; previews use it.</summary>
    public TargetSelection HoveredTargetPreview { get; private set; }

    private CardDrag Drag => _drag ??= new CardDrag(this, clickDragGraceDistance);
    private CardWorldEventBuilder Events => _events ??= new CardWorldEventBuilder(this);
    /// <summary>What the card costs to play: its cost override if it has one.</summary>
    public float CurrentCost => CostOverride > -1 ? CostOverride : _card.Cost;

    private void Update()
    {
        UpdateConditionGlow();

        if (Drag.IsDragging && (!used || !CanDragCard()) || Input.GetMouseButtonDown(1))
            Drag.Cancel();

        if (!Drag.IsDragging && _cardSet)
        {
            if (IsPointerOverCard())
            {
                ApplyHoverEffects();
                bool useMouseDown = onlyDisplay || !GameStateManager.Instance.IsCurrent<PlayingState>();
                HandleCardUsage(useMouseDown && Input.GetMouseButtonDown(0));
            }
            else
            {
                ResetHoverEffects();
            }
        }

        RefreshActionTexts();
    }

    private void OnDisable()
    {
        Drag.Cancel();
        _isPointerOver = false;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            Drag.Cancel();
    }

    #region Pointer and drag events

    public void OnPointerEnter(PointerEventData eventData)
    {
        _isPointerOver = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isPointerOver = false;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        // Gameplay clicks commit on release so a second press can become a drag. Display and reward cards keep
        // their mouse-down callbacks (see Update).
        if (eventData.button == PointerEventData.InputButton.Left && !Drag.IsDragging &&
            !onlyDisplay && GameStateManager.Instance != null &&
            GameStateManager.Instance.IsCurrent<PlayingState>())
        {
            HandleCardUsage(true);
        }
    }

    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && CanDragCard())
            return;

        // Display cards must still allow their containing deck/reward list to scroll.
        GameObject parentDragHandler = transform.parent != null
            ? ExecuteEvents.GetEventHandler<IDragHandler>(transform.parent.gameObject)
            : null;
        eventData.pointerDrag = parentDragHandler;
        if (parentDragHandler != null)
            ExecuteEvents.Execute(parentDragHandler, eventData, ExecuteEvents.initializePotentialDrag);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        Drag.Begin(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        Drag.Drag(eventData);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        Drag.End(eventData);
    }

    internal bool CanDragCard()
    {
        return _cardSet && !onlyDisplay && !inactive && !played && !_queued &&
               Deck.Instance != null && Deck.Instance.Hand.Contains(this) &&
               RunInfo.Instance != null &&
               CanPlayNow() && HasPlayableTarget();
    }

    internal bool TryPlayFromDrag(Vector2 releasePosition)
    {
        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        TargetDefinition targetDefinition = CardTargetResolver.GetModifiedTargetDefinition(
            this, _card, playingState.player, playingState, true);

        if (targetDefinition.RequiresWorldTarget)
        {
            return HexClickPlayerController.instance != null &&
                   HexClickPlayerController.instance.TryPlayDraggedCardAtScreenPosition(this, releasePosition);
        }

        if (!TryPlayFromCardClick())
            return false;

        HexClickPlayerController.instance?.UpdateMovableParticles(playingState);
        playingState.CaptureFinish();
        return true;
    }

    internal void ClearPointerOver()
    {
        _isPointerOver = false;
    }

    #endregion

    #region Showing the card

    public void SetCard(Card card, Action callback = null, bool active = true, float costOverride = -1f)
    {
        Drag.Cancel();
        InfoPanel.RemovePanels();

        CostOverride = costOverride;
        _card = card;
        _cardSet = true;

        titleText.text = _card.CardName;
        costText.color = costOverride > -1f ? Color.darkGreen : Color.black;
        costText.text = CurrentCost.ToString();

        CreateActionTexts();
        UpdateDiagram();
        MainPanel.GetComponent<Image>().color = CardRarityColors.GetColor(card.Rarity);
        SetInactive(!active);

        CardClickedCallback = callback;

        GoList.GetValue("rarityText").GetComponent<TextMeshProUGUI>().text = _card.Rarity.ToString();
        GoList.GetValue("CardSetImage").GetComponent<Image>().sprite =
            spriteDatabase.Get(_card.CardSet.ToString()).Value.sprite;
        SetCardRange();

        SetCardStatus(null);
        UpdateConditionGlow();
    }

    // How a card's target band looks.
    private enum RangeStyle
    {
        // The band keeps its prefab color and shows no range.
        None,
        // Green.
        Self,
        // A bow, the range, and red: one enemy, an empty tile, or one kind of entity (like Arm's turrets).
        Single,
        // "Within", the range, and purple: every enemy in range.
        Area
    }

    private static RangeStyle GetRangeStyle(TargetDefinition target)
    {
        // A card limited to one kind of entity picks one of them, so it looks like a single-target card.
        if (target.EntryName != null)
            return RangeStyle.Single;

        return target.TargetType switch
        {
            TargetType.Self => RangeStyle.Self,
            TargetType.EveryEnemy => RangeStyle.Area,
            TargetType.AnyEnemy or TargetType.RandomEnemy or TargetType.EmptyTile => RangeStyle.Single,
            _ => RangeStyle.None
        };
    }

    private void SetCardRange()
    {
        TargetDefinition target = _card.TargetDefinition;
        RangeStyle style = GetRangeStyle(target);
        string icon = style switch
        {
            RangeStyle.Single => "BowAndArrow",
            RangeStyle.Area => "Within",
            RangeStyle.Self => "pawnup",
            _ => null
        };

        rangeIcon.gameObject.SetActive(icon != null);
        if (icon != null)
        {
            rangeIcon.sprite = spriteDatabase.Get(icon).Value.sprite;
            rangeText.text = target.MaxRange.ToString();

            if (target.MaxRange != null)
            {
                rangeIcon.transform.localPosition = new Vector3(50, rangeIcon.transform.localPosition.y);
            }
            else
            {
                rangeIcon.transform.localPosition = new Vector3(20, rangeIcon.transform.localPosition.y);
            }
        }

        SetRangeBackgroundColor(style);
    }

    // Any style without a color of its own keeps the band's color from the prefab, so a reused card object resets
    // properly.
    private void SetRangeBackgroundColor(RangeStyle style)
    {
        if (!GoList.HasValue("RangeBG"))
            return;

        GameObject rangeBgObject = GoList.GetValue("RangeBG");
        Image rangeBg = rangeBgObject != null ? rangeBgObject.GetComponent<Image>() : null;
        if (rangeBg == null)
            return;

        _rangeBgDefaultColor ??= rangeBg.color;
        rangeBg.color = style switch
        {
            RangeStyle.Self => selfTargetColor,
            RangeStyle.Area => areaTargetColor,
            RangeStyle.Single => singleTargetColor,
            _ => _rangeBgDefaultColor.Value
        };
    }

    /// <summary>Gives the card a card status (or none), shown as a colored border and icon.</summary>
    public void SetCardStatus(CardStatusDatabase.CardStatus cardStatus)
    {
        StartCoroutine(ApplyCardStatusAfterFixedUpdate(cardStatus));
    }

    private IEnumerator ApplyCardStatusAfterFixedUpdate(CardStatusDatabase.CardStatus cardStatus)
    {
        yield return new WaitForFixedUpdate();
        CardStatus = cardStatus;
        if (cardStatus == null)
        {
            GoList.GetValue("CardStatusBorder2").GetComponent<EaseColor>().targetColor = new Color32(29, 59, 94, 0);
            GoList.GetValue("CardStatusIconParent").GetComponent<EaseScale>().SetScale(Vector3.zero);
            GoList.GetValue("CardStatusBorder1").GetComponent<EaseColor>().targetColor = new Color32(29, 59, 94, 255);
            yield break;
        }

        InfoPanel.AddPanels(cardStatus.key);

        GoList.GetValue("CardStatusBorder1").GetComponent<EaseColor>().targetColor = cardStatus.color;
        GoList.GetValue("CardStatusBorder2").GetComponent<EaseColor>().targetColor =
            new Color(cardStatus.color.r, cardStatus.color.g, cardStatus.color.b, .4f);
        GoList.GetValue("CardStatusIconParent").GetComponent<EaseScale>().SetScale(Vector3.one);
        GoList.GetValue("BGColor").GetComponent<Image>().color = cardStatus.color;
        GoList.GetValue("CardStatusIcon").GetComponent<Image>().sprite = cardStatus.sprite;
    }

    public void SetInactive(bool setInactive)
    {
        SetInactive(setInactive, true);
    }

    // darken: dim the card while it's inactive.
    public void SetInactive(bool setInactive, bool darken)
    {
        inactive = setInactive;
        float inactiveAlpha = setInactive && darken ? 0.6f : 0.0f;

        EaseColor inactiveEaseColor = inactiveImage != null ? inactiveImage.GetComponent<EaseColor>() : null;
        if (inactiveEaseColor == null || Mathf.Approximately(inactiveEaseColor.targetColor.a, inactiveAlpha))
            return;

        Color targetColor = inactiveEaseColor.targetColor;
        targetColor.a = inactiveAlpha;
        inactiveEaseColor.targetColor = targetColor;
    }

    public string FormatTextForInfo(string info)
    {
        return InfoPanel != null ? InfoPanel.FormatTextForInfo(info) : info;
    }

    // Draws the card's movement/attack diagram from its actions, centered on the card.
    private void UpdateDiagram()
    {
        if (!GoList.HasValue("diagram") || GoList.GetValue("diagram") == null)
            return;

        GameObject diagram = GoList.GetValue("diagram");
        GameObject tilePrefab = GoList.GetValue("tilePrefab");
        foreach (Transform child in diagram.transform)
            Destroy(child.gameObject);

        List<RectTransform> elements = new List<RectTransform>
        {
            Instantiate(tilePrefab, diagram.transform).GetComponent<RectTransform>()
        };
        foreach (AbstractAction action in _card.Actions)
            elements.AddRange(action.UpdateGraphic(diagram, tilePrefab, GoList.GetValue("arrowPrefab")));

        List<RectTransform> present = elements.Where(element => element != null).ToList();
        if (present.Count == 0)
            return;

        Vector3 averagePosition = present.Aggregate(Vector3.zero, (sum, element) => sum + element.localPosition) /
                                  present.Count;
        foreach (RectTransform element in present)
            element.localPosition -= averagePosition;
    }

    // One text block per visible action. Actions that spawn a passive or grant a power show as a rule panel
    // (name, description, color) and take twice the room.
    private void CreateActionTexts()
    {
        foreach (GameObject type in types)
            Destroy(type);
        types.Clear();
        _actionTexts.Clear();

        int posY = -315;
        foreach (AbstractAction action in _card.Actions.Where(action => action.visible))
        {
            GameObject text;
            bool isRulePanel = TryGetRulePanel(action, out string title, out string description, out Color color);
            if (isRulePanel)
            {
                text = Instantiate(GoList.GetValue("environPrefab"), MainPanel.transform);
                EnvironMonobehavior panel = text.GetComponent<EnvironMonobehavior>();
                panel.SetEnviron(title, description, color);
                InfoPanel.AddTextSources(new[] { panel.title, panel.description });
                text.transform.localScale = new Vector3(4.5f, 4.5f, 1);
                posY -= 140;
            }
            else
            {
                text = Instantiate(GoList.GetValue("normalPrefab"), MainPanel.transform);
                TextMeshProUGUI label = text.transform.GetComponentInChildren<TextMeshProUGUI>();
                label.text = FormatTextForInfo(action.GetText());
                _actionTexts[label] = action;
                InfoPanel.AddTextSource(label);
            }

            types.Add(text);
            text.GetComponent<RectTransform>().localPosition = new Vector2(0, posY);
            posY -= isRulePanel ? 280 : 140;
        }
    }

    private bool TryGetRulePanel(AbstractAction action, out string title, out string description, out Color color)
    {
        switch (action)
        {
            case SpawnPassiveAction spawnPassiveAction:
                PassiveEntry passive = PassiveData.GetPassiveEntry(spawnPassiveAction.GetPassive());
                title = passive.Name;
                description = passive.Desc;
                color = passive.Color;
                return true;

            case GainPowerAction gainPowerAction when gainPowerAction.ShownPower != null:
                PowerStatus power = gainPowerAction.ShownPower;
                title = power.PowerName;
                description = FormatTextForInfo(power.Description);
                color = power.Color;
                return true;

            default:
                title = null;
                description = null;
                color = default;
                return false;
        }
    }

    // Shows each action's numbers as they'd be if played now (after buffs, statuses and so on).
    private void RefreshActionTexts()
    {
        Dictionary<AbstractAction, CardActionPreview> previews = _cardSet
            ? Events.ActionPreviews()
            : new Dictionary<AbstractAction, CardActionPreview>();

        foreach (KeyValuePair<TextMeshProUGUI, AbstractAction> entry in _actionTexts)
        {
            AbstractAction action = entry.Value;
            string text = previews.TryGetValue(action, out CardActionPreview preview)
                ? action.GetText(preview)
                : action.GetText();
            entry.Key.text = FormatTextForInfo(text);
        }
    }

    // The card glows while one of its actions' conditions is met.
    private void UpdateConditionGlow()
    {
        GOList goList = GoList != null ? GoList : GetComponent<GOList>();
        if (goList == null || !goList.HasValue("Glow"))
            return;

        GameObject glow = goList.GetValue("Glow");
        if (glow != null)
            glow.SetActive(HasPassingActionCondition());
    }

    private bool HasPassingActionCondition()
    {
        if (!_cardSet || _card.Actions == null || played || onlyDisplay ||
            GameStateManager.Instance == null ||
            !GameStateManager.Instance.IsCurrent<PlayingState>())
        {
            return false;
        }

        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        if (playingState?.player == null)
            return false;

        CardPlayContext context = new CardPlayContext(
            this, _card, playingState.player, TargetSelection.Empty(_card.TargetDefinition), playingState, true);

        for (int actionIndex = 0; actionIndex < _card.Actions.Count; actionIndex++)
        {
            AbstractAction action = _card.Actions[actionIndex];
            if (action != null &&
                action.TryEvaluateCurrentCondition(context.WithActionIndex(actionIndex), out bool isMet) &&
                isMet)
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Hover

    private void ApplyHoverEffects()
    {
        InfoPanel.gameObject.SetActive(true);
        siblingIndex = transform.GetSiblingIndex();

        // A hovered card stands up straight and lifts straight up, though the hand fans it.
        LerpPosition front = GetFrontLerp();
        Quaternion upright = Quaternion.Inverse(GetHandFanTilt());
        front.targetLocation = upright * new Vector3(0, hoverOffset + GetLoweredHandHoverCompensation() * 5, 0);
        front.targetRotation = upright;
        front.targetScale = front.startScale * hoverScale;

        Canvas canvas = GetComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortingLayer;

        foreach (AbstractAction action in _card.Actions)
            action.Hover();
    }

    internal void ResetHoverEffects()
    {
        InfoPanel.gameObject.SetActive(false);
        LerpPosition front = GetFrontLerp();
        front.targetLocation = Vector2.zero;
        front.targetRotation = Quaternion.identity;
        front.targetScale = front.startScale;
        GetComponent<Canvas>().overrideSorting = false;

        foreach (AbstractAction action in _card.Actions)
            action.NotHover();
    }

    // The hand slides down during the move phase; lift hovered hand cards by the same amount so they still rise
    // to the normal, readable hover height.
    private float GetLoweredHandHoverCompensation()
    {
        if (!IsInHand())
            return 0f;

        PlayingState playingState = GameStateManager.Instance != null
            ? GameStateManager.Instance.GetCurrent<PlayingState>()
            : null;
        return playingState != null && playingState.IsMovePhaseActive ? PlayingState.MovePhaseHandDrop : 0f;
    }

    // The card's front (DisplayFront), which hover lifts, scales and straightens inside the card.
    internal LerpPosition GetFrontLerp()
    {
        return transform.GetChild(0).GetChild(0).GetComponent<LerpPosition>();
    }

    // How far the hand fan tilts this card (see Deck.PositionHandCards). None outside the hand, so display
    // cards and shop cards keep whatever rotation they're given.
    internal Quaternion GetHandFanTilt()
    {
        return IsInHand() ? transform.localRotation : Quaternion.identity;
    }

    private bool IsInHand()
    {
        return !onlyDisplay && Deck.Instance != null && Deck.Instance.Hand.Contains(this);
    }

    private bool IsPointerOverCard()
    {
        // In the open deck view the cards sit in a scrolling list, so check the pointer directly.
        if (onlyDisplay && DeckView.Instance != null && DeckView.Instance.IsOpen)
            _isPointerOver = IsPointerInsideRaycastRect();

        return _isPointerOver;
    }

    private bool IsPointerInsideRaycastRect()
    {
        RectTransform rect = transform.childCount == 0
            ? GetComponent<RectTransform>()
            : transform.GetChild(0) as RectTransform;
        if (rect == null)
            return false;

        Canvas canvas = GetComponentInParent<Canvas>();
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;
        return RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition, eventCamera);
    }

    #endregion

    #region Selecting and playing

    // A click on the card. On display cards and outside fights it runs the click callback. In a fight the first
    // click selects the card (starting its target pick or attack preview) and the second plays it.
    internal void HandleCardUsage(bool isLeftClick)
    {
        if (!_cardSet || inactive || _queued)
            return;

        bool wasUsed = used;
        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();

        if (isLeftClick)
        {
            if (onlyDisplay || playingState == null)
            {
                if (CardClickedCallback != null)
                {
                    CardClickedCallback.Invoke();
                    PlayCardClickSound();
                }

                return;
            }

            if (played || !CanPlayNow() || !HasPlayableTarget())
                return;

            if (!wasUsed)
            {
                Deck.Instance.SetHandToUnused();
                used = true;
                CardClickedCallback?.Invoke();
                BeginTargetPickOrPreview(playingState);
                PlayCardClickSound();
                HexClickPlayerController.instance.UpdateMovableParticles(playingState);
                return;
            }
        }

        if (!wasUsed || onlyDisplay)
            return;

        if (isLeftClick)
            TryPlayFromCardClick();

        HexClickPlayerController.instance.UpdateMovableParticles(GameStateManager.Instance.GetCurrent<PlayingState>());
    }

    // A card that needs a target waits for the player to click one. Any other card shows which tiles its attacks
    // hit; clicking one of them (or the card again) plays it.
    private void BeginTargetPickOrPreview(PlayingState playingState)
    {
        TargetDefinition targetDefinition = CardTargetResolver.GetModifiedTargetDefinition(
            this, _card, playingState.player, playingState, true);

        if (targetDefinition.RequiresWorldTarget)
        {
            _waitingForTarget = true;
            HexClickPlayerController.instance.BeginCardTargeting(this);
            return;
        }

        PreviewTargetlessAttacks();
    }

    private void PreviewTargetlessAttacks()
    {
        if (HexClickPlayerController.instance == null)
            return;

        TargetSelection previewSelection = ResolveAvailableTargets(true);
        if (!KeepsTargetsWithoutPicking(previewSelection.Definition.TargetType))
            previewSelection = TargetSelection.Empty(previewSelection.Definition);

        List<AttackWorldEvent> attackWorldEvents = BuildPreviewEventsForSelection(previewSelection)
            .OfType<AttackWorldEvent>()
            .ToList();

        // Area cards highlight their whole radius, even tiles with nothing to hit.
        IReadOnlyList<Vector2Int> areaPositions = previewSelection.AreaPositions;

        if (attackWorldEvents.Count > 0 || areaPositions.Count > 0)
        {
            HexClickPlayerController.instance.PreviewAttackEvents(attackWorldEvents, areaPositions);
            HexClickPlayerController.instance.BeginAttackPreview(attackWorldEvents, this, areaPositions);
        }
    }

    // Target types whose targets come from the card itself rather than a tile the player picks, so the resolved
    // targets are kept when the card is previewed or played.
    private static bool KeepsTargetsWithoutPicking(TargetType targetType)
    {
        return targetType is TargetType.RandomEnemy or TargetType.EveryEnemy;
    }

    private bool TryPlayFromCardClick()
    {
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is not { } playingState ||
            !CardTargetResolver.TryResolveCardClickSelection(this, _card, playingState.player, playingState,
                out TargetSelection selection))
        {
            return false;
        }

        if (HexClickPlayerController.instance != null)
        {
            HexClickPlayerController.instance.ClearPendingCardTargeting(false);
            HexClickPlayerController.instance.ClearPendingAttackPreview();
            HexClickPlayerController.instance.ClearAttackGlow();
        }

        return TryPlayWithTargets(selection);
    }

    /// <summary>
    /// Plays the selected card on these targets (or queues it, see <see cref="PlayOrQueue"/>), if it can still be
    /// played. Otherwise deselects it.
    /// </summary>
    public bool TryPlayWithTargets(TargetSelection selection)
    {
        if (!used || played || _queued || onlyDisplay || !CanPlayNow())
        {
            CancelTargeting();
            return false;
        }

        PlayOrQueue(selection, () => FindSameTargets(selection));
        return true;
    }

    /// <summary>Plays (or queues) the selected card whose attack preview is showing.</summary>
    public bool TryPlayPreviewedAttack()
    {
        if (!used || played || _queued || onlyDisplay || !CanPlayNow())
            return false;

        PlayOrQueue(PreviewedAttackSelection(), PreviewedAttackSelection);
        return true;
    }

    // A previewed attack card plays on the targets it picks itself (like every enemy in range), or on none.
    private TargetSelection PreviewedAttackSelection()
    {
        TargetSelection selection = TargetSelection.Empty(_card.TargetDefinition);
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playingState &&
            CardTargetResolver.TryResolveCardClickSelection(this, _card, playingState.player, playingState,
                out TargetSelection resolvedSelection) &&
            KeepsTargetsWithoutPicking(resolvedSelection.Definition.TargetType))
        {
            selection = resolvedSelection;
        }

        return selection;
    }

    // Plays the card now, unless an earlier play is still landing (or cards are already waiting): then it joins
    // the play queue and stays up in the hand until its turn. findTargets finds its targets again for then.
    private void PlayOrQueue(TargetSelection selection, Func<TargetSelection> findTargets)
    {
        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        if (playingState.IsResolvingEvents || !playingState.CardQueue.IsEmpty)
        {
            _queued = true;
            _waitingForTarget = false;
            used = true;
            playingState.CardQueue.Enqueue(this, findTargets);
            PlayCardClickSound();
            Deck.Instance?.MarkPlayabilityDirty();
            return;
        }

        PlayCard(selection);
    }

    // The targets a queued card was aimed at, found again on the board as it is now. One aimed at an entity
    // follows it if it moved; one aimed at a tile keeps the tile; one that picks its own targets picks again.
    // Null if they're no longer valid targets.
    private TargetSelection FindSameTargets(TargetSelection chosen)
    {
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is not { } playingState)
            return null;

        TargetSelection found;
        if (chosen.Definition.CanPlayFromCardClick)
        {
            return CardTargetResolver.TryResolveCardClickSelection(
                this, _card, playingState.player, playingState, out found) ? found : null;
        }

        Vector2Int position;
        if (chosen.TargetEntities.Count > 0)
        {
            AbstractEntity entity = chosen.TargetEntities[0];
            if (entity == null || entity.Health <= 0)
                return null;

            position = entity.positionRowCol;
        }
        else if (chosen.TargetPositions.Count > 0)
        {
            position = chosen.TargetPositions[0];
        }
        else
        {
            return null;
        }

        return CardTargetResolver.TryResolveSelectionForClick(
            this, _card, playingState.player, playingState, position, out found) ? found : null;
    }

    /// <summary>
    /// Plays the card from the play queue on its targets found again now. If it can't be played anymore (it left
    /// the hand while it waited, can't be paid for, or lost its target) it drops back into the hand, unplayed.
    /// Returns whether it played.
    /// </summary>
    internal bool PlayFromQueue(Func<TargetSelection> findTargets)
    {
        // A card that left the hand while it waited (a discard, say) had its queued state reset: it doesn't play.
        if (!_queued)
            return false;

        _queued = false;
        TargetSelection selection =
            !played && Deck.Instance != null && Deck.Instance.Hand.Contains(this) && CanPlayNow()
                ? findTargets()
                : null;

        if (selection == null)
        {
            ReturnFromQueue();
            return false;
        }

        PlayCard(selection);
        return true;
    }

    /// <summary>Takes the card out of the queue's waiting state and drops it back into the hand, deselected.</summary>
    internal void ReturnFromQueue()
    {
        _queued = false;
        if (!played)
            CancelTargeting();

        Deck.Instance?.MarkPlayabilityDirty();
    }

    // Pays for the card, counts it as played, resolves its events, and marks it played.
    private void PlayCard(TargetSelection selection)
    {
        if (sound != null)
            sound.PlaySound("play", 0.5f);

        int cost = (int)CurrentCost;
        Player player = GameStateManager.Instance.GetCurrent<PlayingState>().player;

        BattleStats.CardsPlayedThisBattle += 1;
        BattleStats.CardsPlayedThisTurn += 1;

        WorldEventPipeline.ActivateResolved(
            Events.ForPlay(selection ?? TargetSelection.Empty(_card.TargetDefinition)),
            player);
        RunInfo.Instance.CurrentEnergy -= cost;

        _waitingForTarget = false;
        used = true;
        played = true;
    }

    /// <summary>Deselects the card and stops any target pick.</summary>
    public void CancelTargeting()
    {
        Drag.RestoreVisuals();
        _waitingForTarget = false;
        used = false;
    }

    public void ResetPlayState()
    {
        Drag.Cancel();
        used = false;
        played = false;
        _waitingForTarget = false;
        // A queued card that leaves the hand gives up its turn (see PlayFromQueue).
        _queued = false;
    }

    private void PlayCardClickSound()
    {
        if (sound != null)
            sound.PlaySound("hover", 0.5f);
    }

    #endregion

    #region Targets, rules and previews

    public TargetSelection ResolveAvailableTargets(bool previewMode)
    {
        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        return CardTargetResolver.ResolveAvailableTargets(this, _card, playingState?.player, playingState, previewMode);
    }

    public void SetHoveredTargetPreview(TargetSelection selection)
    {
        HoveredTargetPreview = selection;
    }

    public void ClearHoveredTargetPreview()
    {
        HoveredTargetPreview = null;
    }

    public List<AbstractWorldEvent> BuildPreviewEventsForSelection(TargetSelection selection)
    {
        return Events.ForTargetPreview(selection);
    }

    public List<AbstractWorldEvent> BuildRestrictionPreviewEvents()
    {
        return Events.ForRestrictionCheck();
    }

    /// <summary>
    /// Affordable with the energy queued cards haven't set aside, the player's card phase, and allowed by every
    /// restriction and the card's own rule.
    /// </summary>
    public bool CanPlayNow()
    {
        return GameStateManager.Instance != null &&
               GameStateManager.Instance.GetCurrent<PlayingState>() is { } playingState &&
               RunInfo.Instance.CurrentEnergy - playingState.CardQueue.ReservedEnergy >= CurrentCost &&
               playingState.CanPlayerPlayCards &&
               CanPlayByRules(out _);
    }

    /// <summary>Whether the play restrictions in force and the card's own play rule allow it.</summary>
    public bool CanPlayByRules(out string blockedReason)
    {
        if (!CardPlayRestrictionSystem.CanPlay(this, out blockedReason))
            return false;

        if (_card.CanPlayRule != null && !_card.CanPlayRule(_card))
        {
            blockedReason = "";
            return false;
        }

        return true;
    }

    // Outside fights every card counts as having a target.
    public bool HasPlayableTarget()
    {
        if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
            return true;

        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        return CardTargetResolver.HasPlayableTargets(this, _card, playingState.player, playingState);
    }

    #endregion
}
