using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards;
using Cards.Actions;
using Entities;
using StateManager;
using TMPro;
using Cards.CardEvents;
using Cards.CardStatuses;
using Cards.CardList;
using Grid;
using Passives;
using ScriptableObjects;
using Types.Passives;
using Types.CardRestrictions;
using Types.Statuses;
using Types.Tiles;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Util;

public class CardMonobehaviour : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerClickHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private bool isPointerOver = false;
    private bool _isDragging;
    private int _dragPointerId;
    private RectTransform _dragParent;
    private Vector3 _dragStartPosition;
    private Vector2 _dragPressPosition;
    private LerpPosition _dragLerp;
    private bool _dragLerpWasEnabled;
    private GraphicRaycaster _dragRaycaster;
    private bool _dragRaycasterWasEnabled;
    private bool _wasUsedAtDragStart;
    private float _maximumPointerDragDistance;

    public bool IsPointerOver => isPointerOver;

    public void OnPointerEnter(PointerEventData eventData)
    {
        isPointerOver = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isPointerOver = false;
    }

    private void OnDisable()
    {
        CancelDrag();
        isPointerOver = false;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            CancelDrag();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        // Gameplay clicks commit on release so a second press can become a drag.
        // Display/reward cards retain their existing mouse-down callbacks.
        if (eventData.button == PointerEventData.InputButton.Left && !_isDragging &&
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
        if (eventData.button != PointerEventData.InputButton.Left || _isDragging)
            return;

        eventData.eligibleForClick = false;
        if (!CanDragCard())
            return;

        bool wasUsedAtDragStart = used;

        RectTransform parentRect = transform.parent as RectTransform;
        if (parentRect == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                parentRect, eventData.pressPosition, eventData.pressEventCamera, out Vector2 pressPosition))
        {
            return;
        }

        if (!used)
            HandleCardUsage(true);
        if (!used)
            return;

        _dragParent = parentRect;
        _dragStartPosition = transform.localPosition;
        _dragPressPosition = pressPosition;
        _dragPointerId = eventData.pointerId;
        _dragLerp = GetComponent<LerpPosition>();
        _dragRaycaster = GetComponent<GraphicRaycaster>();
        _dragLerpWasEnabled = _dragLerp != null && _dragLerp.enabled;
        _dragRaycasterWasEnabled = _dragRaycaster != null && _dragRaycaster.enabled;
        _wasUsedAtDragStart = wasUsedAtDragStart;
        _maximumPointerDragDistance = 0f;

        ResetHoverEffects();
        isPointerOver = false;
        _isDragging = true;

        // The card stands up straight while it's dragged, though the hand fans it.
        LerpPosition front = GetFrontLerp();
        front.targetRotation = Quaternion.Inverse(GetHandFanTilt());

        // Keep the deck's return destination while applying the drag's limited offset.
        if (_dragLerp != null)
            _dragLerp.enabled = false;
        // Let the board beneath the card receive target hover and release raycasts.
        if (_dragRaycaster != null)
            _dragRaycaster.enabled = false;

        Canvas canvas = GetComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortingLayer;
        OnDrag(eventData);
    }



    public void OnDrag(PointerEventData eventData)
    {
        if (!_isDragging || eventData.pointerId != _dragPointerId || _dragParent == null)
            return;

        Vector2 dragOffset = eventData.position - eventData.pressPosition;
        float dragDistance = dragOffset.magnitude;
        _maximumPointerDragDistance = Mathf.Max(_maximumPointerDragDistance, dragDistance);

        Vector2 visualPointerPosition = eventData.position;

        // Start slowing after dragging a certain distance.
        if (dragDistance > dragSlowStartDistance)
        {
            Vector2 dragDirection = dragOffset.normalized;

            // Position where slowdown begins.
            Vector2 slowStartPosition =
                eventData.pressPosition + dragDirection * dragSlowStartDistance;

            // Distance dragged beyond the slowdown point.
            float extraDistance = dragDistance - dragSlowStartDistance;

            // Slow down that extra distance.
            float slowedDistance = Mathf.Min(
                extraDistance * dragFollowAmount,
                maxDragDistance);

            visualPointerPosition =
                slowStartPosition + dragDirection * slowedDistance;
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _dragParent,
                visualPointerPosition,
                eventData.pressEventCamera,
                out Vector2 pointerPosition))
        {
            transform.localPosition =
                _dragStartPosition + (Vector3)(pointerPosition - _dragPressPosition);
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!_isDragging || eventData.pointerId != _dragPointerId)
            return;

        eventData.eligibleForClick = false;
        if (_maximumPointerDragDistance <= clickDragGraceDistance)
        {
            bool shouldCompleteSecondClick = _wasUsedAtDragStart;
            RestoreDragVisuals();

            // The first press selected the card in OnBeginDrag. If it was already
            // selected, preserve the normal second-click behavior as well.
            if (shouldCompleteSecondClick)
                HandleCardUsage(true);
            return;
        }

        try
        {
            Vector2 releasePosition = eventData.position;
            bool isAbovePlayLine = releasePosition.y > Screen.height / 3f &&
                                   releasePosition.y <= Screen.height &&
                                   releasePosition.x >= 0f && releasePosition.x <= Screen.width;
            if (!isAbovePlayLine || !used || !CanDragCard() || !TryPlayFromDrag(releasePosition))
            {
                CancelDrag();
                return;
            }
        }
        finally
        {
            RestoreDragVisuals();
        }
    }

    private bool CanDragCard()
    {
        PlayingState playingState = GameStateManager.Instance != null
            ? GameStateManager.Instance.GetCurrent<PlayingState>()
            : null;
        return _cardSet && !onlyDisplay && !inactive && !played &&
               Deck.Instance != null && Deck.Instance.Hand.Contains(this) &&
               playingState != null && playingState.CanPlayerPlayCards &&
               RunInfo.Instance != null &&
               RunInfo.Instance.CurrentEnergy >= (CostOverride > -1 ? CostOverride : _card.Cost) &&
               CanPlayByRules(out _) && HasPlayableTarget();
    }

    private bool TryPlayFromDrag(Vector2 releasePosition)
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

    private void CancelDrag()
    {
        if (!_isDragging)
            return;

        bool wasSelected = used;
        RestoreDragVisuals();
        if (wasSelected)
            Deck.Instance?.SetHandToUnused();
        CancelTargeting();
    }

    private void RestoreDragVisuals()
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        if (_dragLerp != null)
            _dragLerp.enabled = _dragLerpWasEnabled;
        if (_dragRaycaster != null)
            _dragRaycaster.enabled = _dragRaycasterWasEnabled;
        Canvas canvas = GetComponent<Canvas>();
        if (canvas != null)
            canvas.overrideSorting = false;
        _dragParent = null;
        _wasUsedAtDragStart = false;
        _maximumPointerDragDistance = 0f;
        isPointerOver = false;
        ClearHoveredTargetPreview();
        Deck.Instance?.MarkHandLayoutDirty();
        Deck.Instance?.MarkPlayabilityDirty();
    }

    public Dictionary<TextMeshProUGUI, AbstractAction> TypeTitles = new Dictionary<TextMeshProUGUI, AbstractAction>();

    public TextMeshProUGUI titleText;
    public TextMeshProUGUI costText;
    public TextMeshProUGUI actionText;
    public bool used = false;
    public bool played;
    private bool _waitingForManualAttackResolution;
    private readonly Dictionary<AttackCardEvent, List<AbstractCardEvent>> _manualAttackFollowUpEvents = new();
    private TargetSelection _hoveredTargetPreviewSelection;
    public CardStatusDatabase.CardStatus? CardStatus;
    private Card _card;
    public bool onlyDisplay = false;
    public RandomPitchSound sound;

    public Image rangeIcon;
    public TextMeshProUGUI rangeText;

    // Background of the target band (GOList key "RangeBG"), tinted by the card's target type.
    [Header("Target band colors")]
    [SerializeField] private Color selfTargetColor = new Color(0.19f, 0.33f, 0.23f);
    [SerializeField] private Color areaTargetColor = new Color(0.33f, 0.23f, 0.45f);
    [SerializeField] private Color singleTargetColor = new Color(0.37f, 0.16f, 0.17f);
    private Color? _rangeBgDefaultColor;

    public Card Card => _card;
    public float CostOverride = -1f;

    private bool _cardSet;

    public GameObject MainPanel;

    public GameObject inactiveImage;
    public GOList GoList;

    public InfoPanelManager InfoPanel;

    public CardStatusDatabase cardStatusDatabase;
    public SpriteDatabase spriteDatabase;

    public float hoverScale = 1.05f;
    public float hoverOffset = 60;

    private float dragFollowAmount = 0.1f;
    private float maxDragDistance = 200f;
    private float dragSlowStartDistance = 150f;
    [SerializeField, Min(0f)] private float clickDragGraceDistance = 30f;

    public List<GameObject> types = new List<GameObject>();

    public bool inactive;

    public Action CardClickedCallback;
    public int sortingLayer = 170;
    public int siblingIndex;

    private RandomState _cardRandom;

    public Image modifierBG;

    public void SetCard(Card card, Action callback = null, bool active = true, float costOverride = -1f)
    {
        CancelDrag();
        InfoPanel.RemovePanels();

        this.CostOverride = costOverride;
        _card = card;
        _cardSet = true;

        titleText.text = _card.CardName;

        if (costOverride > -1f)
        {
            costText.color = Color.darkGreen;
        }
        else
        {
            costText.color = Color.black;
        }
        costText.text = (costOverride>-1)?costOverride.ToString():_card.Cost.ToString();


        UpdateTypes();
        UpdateDiagram();
        UpdateBuff();
        MainPanel.GetComponent<Image>().color = CardRarityColors.GetColor(card.Rarity);
        SetInactive(!active);

        this.CardClickedCallback = callback;
        _cardRandom = card.cardRandom;

        GoList.GetValue("rarityText").GetComponent<TextMeshProUGUI>().text = _card.Rarity.ToString();

        SetCardSetIcon();

        SetCardRange();

        SetCardStatus(null);
        UpdateConditionGlow();
    }

    public void SetCardSetIcon()
    {
        GoList.GetValue("CardSetImage").GetComponent<Image>().sprite =
            spriteDatabase.Get(_card.CardSet.ToString()).Value.sprite;
    }

    public void SetCardRange()
    {
        rangeIcon.gameObject.SetActive(false);
        if (_card.TargetDefinition.TargetType is TargetType.AnyEnemy or TargetType.RandomEnemy)
        {
            rangeIcon.gameObject.SetActive(true);
            rangeIcon.sprite = spriteDatabase.Get("BowAndArrow").Value.sprite;
            rangeText.text = _card.TargetDefinition.MaxRange.ToString();
        }
        if (_card.TargetDefinition.TargetType == TargetType.EveryEnemy)
        {
            rangeIcon.gameObject.SetActive(true);
            rangeIcon.sprite = spriteDatabase.Get("Within").Value.sprite;
            rangeText.text = _card.TargetDefinition.MaxRange.ToString();
        }

        SetRangeBackgroundColor(_card.TargetDefinition.TargetType);
    }

    // Self is green, an area (every enemy in range) is purple, a single enemy is red. Any other
    // target type keeps the band's color from the prefab, so a reused card object resets properly.
    private void SetRangeBackgroundColor(TargetType targetType)
    {
        if (!GoList.HasValue("RangeBG"))
            return;

        GameObject rangeBgObject = GoList.GetValue("RangeBG");
        if (rangeBgObject == null)
            return;

        Image rangeBg = rangeBgObject.GetComponent<Image>();
        if (rangeBg == null)
            return;

        _rangeBgDefaultColor ??= rangeBg.color;

        rangeBg.color = targetType switch
        {
            TargetType.Self => selfTargetColor,
            TargetType.EveryEnemy => areaTargetColor,
            TargetType.AnyEnemy or TargetType.RandomEnemy => singleTargetColor,
            _ => _rangeBgDefaultColor.Value
        };
    }

    public void SetCardStatus(CardStatusDatabase.CardStatus cardStatusNullable)
    {
        StartCoroutine(WaitFrameToCardStatus(cardStatusNullable));
    }

    IEnumerator WaitFrameToCardStatus(CardStatusDatabase.CardStatus cardStatusNullable)
    {
        yield return new WaitForFixedUpdate();
        CardStatus = cardStatusNullable;
        if (cardStatusNullable == null)
        {
            GoList.GetValue("CardStatusBorder2").GetComponent<EaseColor>().targetColor = new Color32(29, 59, 94, 0);
            GoList.GetValue("CardStatusIconParent").GetComponent<EaseScale>().SetScale(Vector3.zero);
            GoList.GetValue("CardStatusBorder1").GetComponent<EaseColor>().targetColor = new Color32(29, 59, 94, 255);
            yield break;
        }

        CardStatusDatabase.CardStatus cardStatus = cardStatusNullable;
        InfoPanel.AddPanels(cardStatus.key);

        GoList.GetValue("CardStatusBorder1").GetComponent<EaseColor>().targetColor = cardStatus.color;
        GoList.GetValue("CardStatusBorder2").GetComponent<EaseColor>().targetColor = new Color(cardStatus.color.r, cardStatus.color.g, cardStatus.color.b, .4f);
        GoList.GetValue("CardStatusIconParent").GetComponent<EaseScale>().SetScale(Vector3.one);
        GoList.GetValue("BGColor").GetComponent<Image>().color = cardStatus.color;
        GoList.GetValue("CardStatusIcon").GetComponent<Image>().sprite = cardStatus.sprite;
    }

    public void SetInactive(bool setinactive)
    {
        SetInactive(setinactive, true);
    }

    public void SetInactive(bool setinactive, bool darken)
    {
        this.inactive = setinactive;
        float inactiveAlpha = (setinactive && darken) ? 0.6f : 0.0f;

        if (inactiveImage == null)
            return;

        EaseColor inactiveEaseColor = inactiveImage.GetComponent<EaseColor>();
        if (inactiveEaseColor == null)
            return;

        Color targetColor = inactiveEaseColor.targetColor;
        if (Mathf.Approximately(targetColor.a, inactiveAlpha))
            return;

        targetColor.a = inactiveAlpha;
        inactiveEaseColor.targetColor = targetColor;
    }

    public void ResetPlayState()
    {
        CancelDrag();
        used = false;
        played = false;
        _waitingForManualAttackResolution = false;
        _manualAttackFollowUpEvents.Clear();
    }

    public void CancelManualAttackTargeting()
    {
        CancelTargeting();
    }

    public bool IsResolvingManualAttack => _waitingForManualAttackResolution;

    public string FormatTextForInfo(string info)
    {
        return InfoPanel != null ? InfoPanel.FormatTextForInfo(info) : info;
    }

    private void UpdateBuff()
    {
        // this.Modifier.GetComponent<TextMeshProUGUI>().text = FormatTextForInfo(_card.Modifier.ModifierText);
        // this.Condition.GetComponent<TextMeshProUGUI>().text = FormatTextForInfo(_card.Condition.ConditionText);

    }

    private void UpdateDiagram()
    {
        if (!GoList.HasValue("diagram") || GoList.GetValue("diagram") == null )
            return;

        foreach (Transform child in GoList.GetValue("diagram").transform)
        {
            Destroy(child.gameObject);
        }

        List<RectTransform> allElements = new List<RectTransform>();

        allElements.Add(Instantiate(GoList.GetValue("tilePrefab"), GoList.GetValue("diagram").transform).GetComponent<RectTransform>());

        foreach (AbstractAction action in _card.Actions)
        {
            allElements.AddRange(action.UpdateGraphic(GoList.GetValue("diagram"), GoList.GetValue("tilePrefab"), GoList.GetValue("arrowPrefab")));
        }

        Vector3 averagePos = GetUIAveragePosition(allElements);

        foreach (RectTransform rectTransform in allElements)
        {
            rectTransform.localPosition -= averagePos;
        }
    }

    public static Vector3 GetUIAveragePosition(List<RectTransform> uiElements)
    {
        if (uiElements == null || uiElements.Count == 0)
            return Vector3.zero;

        Vector3 total = Vector3.zero;
        int count = 0;

        foreach (RectTransform rt in uiElements)
        {
            if (rt == null) continue;
            total += rt.localPosition;
            count++;
        }

        return count > 0 ? total / count : Vector3.zero;
    }

    public static Vector2 GetUIBounds(List<RectTransform> uiElements)
    {
        if (uiElements == null || uiElements.Count == 0)
            return Vector2.zero;

        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, 0);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, 0);

        foreach (RectTransform rectTransform in uiElements)
        {
            if (rectTransform == null) continue;

            Vector3[] corners = new Vector3[4];
            rectTransform.GetLocalCorners(corners);

            foreach (Vector3 corner in corners)
            {
                min = Vector3.Min(min, corner);
                max = Vector3.Max(max, corner);
            }
        }

        float width = max.x - min.x;
        float height = max.y - min.y;

        return new Vector2(width, height);
    }


    private void UpdateTypes()
    {

        foreach (GameObject type in types)
        {
            Destroy(type);
        }

        TypeTitles.Clear();

        int posY = -175-140;
        foreach (AbstractAction action in _card.Actions)
        {
            if (!action.visible)
            {
                continue;
            }

            GameObject text = null;
            bool setText = true;
            bool isPassiveAction = false;

            switch (action)
            {
                case SpawnPassiveAction spawnPassiveAction:
                    PassiveEntry passiveEntry = PassiveData.GetPassiveEntry(spawnPassiveAction.GetPassive());
                    text = Instantiate(GoList.GetValue("environPrefab"), MainPanel.transform);
                    EnvironMonobehavior environ = text.GetComponent<EnvironMonobehavior>();
                    environ.SetEnviron(passiveEntry.Name, passiveEntry.Desc, passiveEntry.Color);
                    InfoPanel.AddTextSources(new[] { environ.title, environ.description });
                    text.transform.localScale = new Vector3(4.5f, 4.5f, 1);
                    posY -= 140;
                    setText = false;
                    isPassiveAction = true;
                    break;

                // Shown like a rule: the power's name and what it does, in its color.
                case GainPowerAction gainPowerAction when gainPowerAction.ShownPower != null:
                    PowerStatus power = gainPowerAction.ShownPower;
                    text = Instantiate(GoList.GetValue("environPrefab"), MainPanel.transform);
                    EnvironMonobehavior powerPanel = text.GetComponent<EnvironMonobehavior>();
                    powerPanel.SetEnviron(power.PowerName, FormatTextForInfo(power.Description), power.Color);
                    InfoPanel.AddTextSources(new[] { powerPanel.title, powerPanel.description });
                    text.transform.localScale = new Vector3(4.5f, 4.5f, 1);
                    posY -= 140;
                    setText = false;
                    isPassiveAction = true;
                    break;

                default:
                    text = Instantiate(GoList.GetValue("normalPrefab"), MainPanel.transform);
                    break;
            }

            if (setText)
            {
                TextMeshProUGUI actionText = text.transform.GetComponentInChildren<TextMeshProUGUI>();
                actionText.text = FormatTextForInfo(action.GetText());
                TypeTitles[actionText] = action;
                InfoPanel.AddTextSource(actionText);
            }
            types.Add(text);
            text.GetComponent<RectTransform>().localPosition = new Vector2(0, posY);
            posY -= 140;
            if (isPassiveAction)
                posY -= 140;
        }
    }

    public void UpdateTypesTitles()
    {
        Dictionary<AbstractAction, CardActionPreview> actionPreviews = BuildActionPreviews();

        foreach (TextMeshProUGUI text in TypeTitles.Keys)
        {
            AbstractAction action = TypeTitles[text];
            string actionText = actionPreviews.TryGetValue(action, out CardActionPreview preview)
                ? action.GetText(preview)
                : action.GetText();

            text.text = FormatTextForInfo(actionText);
        }
    }

    private Dictionary<AbstractAction, CardActionPreview> BuildActionPreviews()
    {
        if (!_cardSet ||
            _card.Actions == null ||
            GameStateManager.Instance == null ||
            !GameStateManager.Instance.IsCurrent<PlayingState>())
        {
            return new Dictionary<AbstractAction, CardActionPreview>();
        }

        Dictionary<AbstractAction, CardActionPreview> previews = BuildEmptyActionPreviews();
        int previousCardsPlayedThisBattle = BattleStats.CardsPlayedThisBattle;
        int previousCardsPlayedThisTurn = BattleStats.CardsPlayedThisTurn;

        try
        {
            BattleStats.CardsPlayedThisBattle += 1;
            BattleStats.CardsPlayedThisTurn += 1;

            List<CardEventPreviewSnapshot> baseEventSnapshots;
            List<AbstractCardEvent> modifiedEventQueue = BuildBaseEventQueue(out baseEventSnapshots, previewMode: true);
            modifiedEventQueue = ApplyCardModifiers(modifiedEventQueue, previewMode: true);

            for (int i = 0; i < _card.Actions.Count; i++)
            {
                previews[_card.Actions[i]] = new CardActionPreview(i, baseEventSnapshots, modifiedEventQueue);
            }
        }
        catch
        {
            return previews;
        }
        finally
        {
            BattleStats.CardsPlayedThisBattle = previousCardsPlayedThisBattle;
            BattleStats.CardsPlayedThisTurn = previousCardsPlayedThisTurn;
        }

        return previews;
    }

    private Dictionary<AbstractAction, CardActionPreview> BuildEmptyActionPreviews()
    {
        Dictionary<AbstractAction, CardActionPreview> previews = new Dictionary<AbstractAction, CardActionPreview>();

        for (int i = 0; i < _card.Actions.Count; i++)
        {
            previews[_card.Actions[i]] = new CardActionPreview(
                i,
                new List<CardEventPreviewSnapshot>(),
                new List<AbstractCardEvent>());
        }

        return previews;
    }

    public void RotateArrow(string direction, Transform arrow)
    {
        switch (direction)
        {
            case "e": arrow.eulerAngles = new Vector3(0, 0, -90); break;
            case "w": arrow.eulerAngles = new Vector3(0, 0, 90); break;
            case "ne": arrow.eulerAngles = new Vector3(0, 0, -30); break;
            case "nw": arrow.eulerAngles = new Vector3(0, 0, 30); break;
            case "se": arrow.eulerAngles = new Vector3(0, 0, -150); break;
            case "sw": arrow.eulerAngles = new Vector3(0, 0, 150); break;
        }
    }

    public void Update()
    {
        UpdateConditionGlow();

        if (_isDragging && (!used || !CanDragCard()) || Input.GetMouseButtonDown(1))
            CancelDrag();

        // Mouse events
        if (!_isDragging && IsPointerOverThisUIElement() && _cardSet)
        {
            HandleHoverEffects();
            bool useMouseDown = onlyDisplay || !GameStateManager.Instance.IsCurrent<PlayingState>();
            HandleCardUsage(useMouseDown && Input.GetMouseButtonDown(0));
        }
        else if (!_isDragging && _cardSet)
        {
            ResetHoverEffects();
        }

        UpdateTypesTitles();
    }

    private void UpdateConditionGlow()
    {
        ApplyGlowState(HasPassingActionCondition());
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
            this,
            _card,
            playingState.player,
            TargetSelection.Empty(_card.TargetDefinition),
            playingState,
            true);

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

    private void ApplyGlowState(bool active)
    {
        GOList goList = GoList != null ? GoList : GetComponent<GOList>();
        if (goList == null || !goList.HasValue("Glow"))
            return;

        GameObject glow = goList.GetValue("Glow");
        if (glow != null)
            glow.SetActive(active);
    }

    private bool washover;

    private void HandleHoverEffects()
    {
        InfoPanel.gameObject.SetActive(true);
        siblingIndex = transform.GetSiblingIndex();
        LerpPosition lerpPosition = GetFrontLerp();
        // A hovered card stands up straight and lifts straight up, though the hand fans it.
        Quaternion upright = Quaternion.Inverse(GetHandFanTilt());
        lerpPosition.targetLocation = upright * new Vector3(0, hoverOffset + (GetLoweredHandHoverCompensation() * 5), 0);
        lerpPosition.targetRotation = upright;
        lerpPosition.targetScale = lerpPosition.startScale * hoverScale;
        GetComponent<Canvas>().overrideSorting = true;
        GetComponent<Canvas>().sortingOrder = sortingLayer;
        // transform.SetSiblingIndex(50);


        if (!_cardSet)
            return;
        if (_card.Actions.Count < 0)
            return;

        foreach (AbstractAction action in _card.Actions)
        {
            action.Hover();
        }

        if (!washover)
        {

        }

        washover = true;
    }

    // The hand slides down during the move phase; lift hovered hand cards by the same
    // amount so they still rise to the normal, readable hover height.
    private float GetLoweredHandHoverCompensation()
    {
        if (onlyDisplay || Deck.Instance == null || !Deck.Instance.Hand.Contains(this))
            return 0f;

        PlayingState playingState = GameStateManager.Instance != null
            ? GameStateManager.Instance.GetCurrent<PlayingState>()
            : null;
        return playingState != null && playingState.IsMovePhaseActive ? PlayingState.MovePhaseHandDrop : 0f;
    }

    // The card's front (DisplayFront), which hover lifts, scales and straightens inside the card.
    private LerpPosition GetFrontLerp()
    {
        return transform.GetChild(0).GetChild(0).GetComponent<LerpPosition>();
    }

    // How far the hand fan tilts this card (see Deck.PositionHandCards). None outside the hand, so
    // display cards and shop cards keep whatever rotation they're given.
    private Quaternion GetHandFanTilt()
    {
        if (onlyDisplay || Deck.Instance == null || !Deck.Instance.Hand.Contains(this))
            return Quaternion.identity;

        return transform.localRotation;
    }

    private void ResetHoverEffects()
    {
        InfoPanel.gameObject.SetActive(false);
        LerpPosition lerpPosition = GetFrontLerp();
        lerpPosition.targetLocation = new Vector2(0, 0);
        lerpPosition.targetRotation = Quaternion.identity;
        lerpPosition.targetScale = lerpPosition.startScale * 1f;
        GetComponent<Canvas>().overrideSorting = false;
        foreach (AbstractAction action in _card.Actions)
        {
            action.NotHover();
        }

        washover = false;
    }

    private void HandleCardUsage(bool isLeftClick)
    {

        if (!_cardSet || inactive)
            return;

        bool wasUsed = used;
        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        bool isPlayingState = playingState != null;

        if (isLeftClick)
        {
            if (onlyDisplay)
            {
                if (CardClickedCallback == null)
                    return;

                CardClickedCallback.Invoke();
                PlayCardClickSound();
                return;
            }

            if (!isPlayingState && CardClickedCallback != null)
            {
                CardClickedCallback.Invoke();
                PlayCardClickSound();
                return;
            }

            bool clickHasEnoughEnergy = RunInfo.Instance.CurrentEnergy >= ((CostOverride>-1)?CostOverride:_card.Cost);
            bool clickIsPlayerTurn = isPlayingState && playingState.CanPlayerPlayCards;
            bool clickCanPlayByRules = CanPlayByRules(out _) && HasPlayableTarget();

            if (played || !clickHasEnoughEnergy || !clickIsPlayerTurn || !clickCanPlayByRules)
                return;

            if (!wasUsed)
            {
                Deck.Instance.SetHandToUnused();
                used = true;
                CardClickedCallback?.Invoke();
                BeginSelectionOrPreview(playingState);
                PlayCardClickSound();
                HexClickPlayerController.instance.UpdateMovableParticles(playingState);
                return;
            }
        }

        if (!wasUsed || onlyDisplay)
            return;

        bool hasEnoughEnergy = RunInfo.Instance.CurrentEnergy >= ((CostOverride > -1) ? CostOverride : _card.Cost);
        bool isPlayerTurn = isPlayingState && playingState.CanPlayerPlayCards;
        bool canPlayByRules = CanPlayByRules(out _) && HasPlayableTarget();

        if (isLeftClick && !played && hasEnoughEnergy && isPlayerTurn && canPlayByRules)
        {
            if (TryPlayFromCardClick())
            {
                HexClickPlayerController.instance.UpdateMovableParticles(GameStateManager.Instance.GetCurrent<PlayingState>());
                return;
            }
        }


        HexClickPlayerController.instance.UpdateMovableParticles(GameStateManager.Instance.GetCurrent<PlayingState>());
    }

    private void BeginSelectionOrPreview(PlayingState playingState)
    {
        if (playingState == null)
            return;

        TargetDefinition targetDefinition = CardTargetResolver.GetModifiedTargetDefinition(
            this,
            _card,
            playingState.player,
            playingState,
            true);

        if (targetDefinition.RequiresWorldTarget)
        {
            _waitingForManualAttackResolution = true;
            HexClickPlayerController.instance.BeginCardTargeting(this);
            return;
        }

        PreviewTargetlessAttacks();
    }

    private bool TryPlayFromCardClick()
    {
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is not { } playingState)
            return false;

        if (!CardTargetResolver.TryResolveCardClickSelection(
                this,
                _card,
                playingState.player,
                playingState,
                out TargetSelection selection))
        {
            return false;
        }

        if (HexClickPlayerController.instance != null)
        {
            HexClickPlayerController.instance.ClearPendingCardTargeting(false);
            HexClickPlayerController.instance.ClearPendingNonManualAttackPreview();
            HexClickPlayerController.instance.ClearToAttackEmitters();
        }

        return TryPlayWithTargets(selection);
    }

    public TargetSelection ResolveAvailableTargets(bool previewMode)
    {
        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        return CardTargetResolver.ResolveAvailableTargets(
            this,
            _card,
            playingState?.player,
            playingState,
            previewMode);
    }

    public void SetHoveredTargetPreview(TargetSelection selection)
    {
        _hoveredTargetPreviewSelection = selection;
    }

    public void ClearHoveredTargetPreview()
    {
        _hoveredTargetPreviewSelection = null;
    }

    public List<AbstractCardEvent> BuildPreviewEventsForSelection(TargetSelection selection)
    {
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is not { } playingState)
            return new List<AbstractCardEvent>();

        CardPlayContext context = new CardPlayContext(
            this,
            _card,
            playingState.player,
            selection,
            playingState,
            true);

        List<AbstractCardEvent> eventQueue = new List<AbstractCardEvent>();
        for (int actionIndex = 0; actionIndex < _card.Actions.Count; actionIndex++)
        {
            CardPlayContext actionContext = context.WithActionIndex(actionIndex);
            List<AbstractCardEvent> cardEvents = _card.Actions[actionIndex].Preview(actionContext);
            if (cardEvents == null || cardEvents.Count == 0)
                cardEvents = _card.Actions[actionIndex].Activate(actionContext);

            foreach (AbstractCardEvent cardEvent in cardEvents)
            {
                cardEvent.PreviewSourceActionIndex = actionIndex;
                eventQueue.Add(cardEvent);
            }
        }

        return ApplyCardModifiers(
            eventQueue,
            previewMode: true);
    }

    public bool TryPlayWithTargets(TargetSelection selection)
    {
        bool hasEnoughEnergy = RunInfo.Instance.CurrentEnergy >= ((CostOverride > -1) ? CostOverride : _card.Cost);
        bool isPlayerTurn = false;
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing)
            isPlayerTurn = playing.CanPlayerPlayCards;

        if (!used || played || onlyDisplay || !hasEnoughEnergy || !isPlayerTurn || !CanPlayByRules(out _))
        {
            CancelTargeting();
            return false;
        }

        PlayCard(selection);
        FinishManualAttackResolution();
        return true;
    }

    private void PlayCardClickSound()
    {
        if (sound != null)
            sound.PlaySound("hover", 0.5f);
    }

    private bool HasManualAttackAction()
    {
        return _card.Actions.Any(action => action is AttackAction);
    }

    private void PreviewTargetlessAttacks()
    {
        if (HexClickPlayerController.instance == null)
            return;

        TargetSelection previewSelection = ResolveAvailableTargets(true);
        if (!KeepsTargetsWithoutPicking(previewSelection.Definition.TargetType))
            previewSelection = TargetSelection.Empty(previewSelection.Definition);

        List<AttackCardEvent> attackCardEvents = BuildPreviewEventsForSelection(previewSelection)
            .OfType<AttackCardEvent>()
            .ToList();

        // Area cards highlight their whole radius, even tiles with nothing to hit.
        IReadOnlyList<Vector2Int> areaPositions = previewSelection.AreaPositions;

        if (attackCardEvents.Count > 0 || areaPositions.Count > 0)
        {
            HexClickPlayerController.instance.PreviewAttackEvents(attackCardEvents, areaPositions);
            HexClickPlayerController.instance.BeginNonManualAttackPreview(attackCardEvents, this, areaPositions);
        }
    }

    // Target types whose targets come from the card itself rather than a tile the player picks,
    // so the resolved targets are kept when the card is previewed or played.
    private static bool KeepsTargetsWithoutPicking(TargetType targetType)
    {
        return targetType is TargetType.RandomEnemy or TargetType.EveryEnemy;
    }

    public void CancelTargeting()
    {
        RestoreDragVisuals();
        _waitingForManualAttackResolution = false;
        used = false;
        _manualAttackFollowUpEvents.Clear();
    }

    private bool BeginManualAttackTargeting()
    {
        List<AttackCardEvent> attackCardEvents = BuildRestrictionPreviewEvents()
            .OfType<AttackCardEvent>()
            .Where(attackCardEvent => attackCardEvent.manual)
            .Select(attackCardEvent => attackCardEvent.Copy())
            .ToList();

        if (attackCardEvents.Count == 0)
            return false;

        _waitingForManualAttackResolution = true;
        HexClickPlayerController.instance.BeginCardAttack(attackCardEvents, this);
        return true;
    }

    public bool TryStartManualAttackPlay(out List<AttackCardEvent> attackCardEvents)
    {
        if (!_waitingForManualAttackResolution)
        {
            attackCardEvents = new List<AttackCardEvent>();
            return false;
        }

        bool hasEnoughEnergy = RunInfo.Instance.CurrentEnergy >= ((CostOverride>-1)?CostOverride:_card.Cost);
        bool isPlayerTurn = false;
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing)
            isPlayerTurn = playing.CanPlayerPlayCards;

        if (!hasEnoughEnergy || !isPlayerTurn || !CanPlayByRules(out _))
        {
            attackCardEvents = new List<AttackCardEvent>();
            CancelManualAttackTargeting();
            return false;
        }

        PlayCard(out attackCardEvents);
        return true;
    }

    public bool TryPlayNonManualAttackPreview()
    {
        bool hasEnoughEnergy = RunInfo.Instance.CurrentEnergy >= ((CostOverride > -1) ? CostOverride : _card.Cost);
        bool isPlayerTurn = false;
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playing)
            isPlayerTurn = playing.CanPlayerPlayCards;

        if (!used || played || onlyDisplay || !hasEnoughEnergy || !isPlayerTurn || !CanPlayByRules(out _))
            return false;

        TargetSelection selection = TargetSelection.Empty(_card.TargetDefinition);
        if (GameStateManager.Instance.GetCurrent<PlayingState>() is { } playingState &&
            CardTargetResolver.TryResolveCardClickSelection(
                this,
                _card,
                playingState.player,
                playingState,
                out TargetSelection resolvedSelection))
        {
            if (KeepsTargetsWithoutPicking(resolvedSelection.Definition.TargetType))
                selection = resolvedSelection;
        }

        PlayCard(selection);
        FinishManualAttackResolution();
        return true;
    }

    private void PlayCard(TargetSelection selection)
    {
        sound?.PlaySound("play", 0.5f);
        int currentCost = (int)((CostOverride > -1) ? CostOverride : _card.Cost);
        Player player = GameStateManager.Instance.GetCurrent<PlayingState>().player;

        BattleStats.CardsPlayedThisBattle += 1;
        BattleStats.CardsPlayedThisTurn += 1;

        CardPlayContext context = new CardPlayContext(
            this,
            _card,
            player,
            selection ?? TargetSelection.Empty(_card.TargetDefinition),
            GameStateManager.Instance.GetCurrent<PlayingState>(),
            false);

        List<CardEventPreviewSnapshot> unusedBaseEventSnapshots;
        List<AbstractCardEvent> eventQueue = ApplyCardModifiers(
            BuildBaseEventQueue(out unusedBaseEventSnapshots, context),
            previewMode: false);

        CardEventPipeline.ActivateResolved(eventQueue, player);
        RunInfo.Instance.CurrentEnergy -= currentCost;
    }

    private void PlayCard(out List<AttackCardEvent> attackCardEvents)
    {
        sound.PlaySound("play", 0.5f);
        int currentCost = (int)((CostOverride > -1) ? CostOverride : _card.Cost);
        Player player = GameStateManager.Instance.GetCurrent<PlayingState>().player;

        BattleStats.CardsPlayedThisBattle += 1;
        BattleStats.CardsPlayedThisTurn += 1;

        List<CardEventPreviewSnapshot> unusedBaseEventSnapshots;
        List<AbstractCardEvent> eventQueue = ApplyCardModifiers(
            BuildBaseEventQueue(out unusedBaseEventSnapshots, previewMode: false),
            previewMode: false);

        List<AttackCardEvent> manualAttackEvents = new List<AttackCardEvent>();

        // Extract attack actions for HexClick whatever its called
        foreach (AbstractCardEvent cardEvent in eventQueue)
        {
            if (cardEvent is AttackCardEvent attackCardEvent && attackCardEvent.manual)
            {
                manualAttackEvents.Add(attackCardEvent);
            }
        }

        List<AbstractCardEvent> manualAttackDeferredEvents =
            CollectManualAttackDeferredEvents(eventQueue, manualAttackEvents);

        // Remove attack actions
        HashSet<AbstractCardEvent> manualAttackEventSet = new HashSet<AbstractCardEvent>(manualAttackEvents);
        HashSet<AbstractCardEvent> manualAttackDeferredEventSet = new HashSet<AbstractCardEvent>(manualAttackDeferredEvents);
        eventQueue.RemoveAll(item => manualAttackEventSet.Contains(item) || manualAttackDeferredEventSet.Contains(item));
        attackCardEvents = manualAttackEvents;

        // Activate queue (excluding manual attacks)
        CardEventPipeline.ActivateResolved(eventQueue, player);

        RunInfo.Instance.CurrentEnergy -= currentCost;
    }

    private List<AbstractCardEvent> CollectManualAttackDeferredEvents(
        List<AbstractCardEvent> eventQueue,
        List<AttackCardEvent> manualAttackEvents)
    {
        _manualAttackFollowUpEvents.Clear();
        List<AbstractCardEvent> deferredEvents = new List<AbstractCardEvent>();

        if (manualAttackEvents.Count == 0)
            return deferredEvents;

        foreach (AbstractCardEvent cardEvent in eventQueue)
        {
            if (manualAttackEvents.Contains(cardEvent))
                continue;

            AttackCardEvent attackEvent = FindManualAttackAboveEvent(eventQueue, manualAttackEvents, cardEvent);
            if (attackEvent == null)
                continue;

            deferredEvents.Add(cardEvent);

            if (!_manualAttackFollowUpEvents.TryGetValue(attackEvent, out List<AbstractCardEvent> attackFollowUps))
            {
                attackFollowUps = new List<AbstractCardEvent>();
                _manualAttackFollowUpEvents[attackEvent] = attackFollowUps;
            }

            attackFollowUps.Add(cardEvent);
        }

        return deferredEvents;
    }

    private bool PushEventShouldUseAttackTarget(PushEntityAwayCardEvent pushEvent)
    {
        return pushEvent.target == null &&
               !pushEvent.useTargetPosition &&
               pushEvent.PreviewSourceActionIndex >= 0 &&
               pushEvent.PreviewSourceActionIndex < _card.Actions.Count &&
               _card.Actions[pushEvent.PreviewSourceActionIndex] is PushEnemyAwayAction;
    }

    private AttackCardEvent FindManualAttackAboveEvent(
        List<AbstractCardEvent> eventQueue,
        List<AttackCardEvent> manualAttackEvents,
        AbstractCardEvent followUpEvent)
    {
        int eventIndex = eventQueue.IndexOf(followUpEvent);
        if (eventIndex >= 0)
        {
            for (int i = eventIndex - 1; i >= 0; i--)
            {
                if (eventQueue[i] is AttackCardEvent attackEvent && attackEvent.manual)
                    return attackEvent;
            }
        }

        if (followUpEvent.PreviewSourceActionIndex >= 0)
        {
            AttackCardEvent closestSourceAttack = manualAttackEvents
                .Where(attackEvent =>
                    attackEvent.PreviewSourceActionIndex >= 0 &&
                    attackEvent.PreviewSourceActionIndex < followUpEvent.PreviewSourceActionIndex)
                .OrderByDescending(attackEvent => attackEvent.PreviewSourceActionIndex)
                .FirstOrDefault();

            if (closestSourceAttack != null)
                return closestSourceAttack;
        }

        return null;
    }

    public void ActivateManualAttackFollowUps(
        AttackCardEvent attackEvent,
        AbstractEntity target,
        CardEventResult previousResult = null)
    {
        if (attackEvent == null || target == null)
            return;

        if (!_manualAttackFollowUpEvents.TryGetValue(attackEvent, out List<AbstractCardEvent> followUpEvents))
            return;

        foreach (AbstractCardEvent followUpEvent in followUpEvents)
        {
            if (followUpEvent is ApplyStatusToEntityCardEvent applyStatusEvent && applyStatusEvent.target == null)
            {
                applyStatusEvent.target = target;
            }
            else if (followUpEvent is PushEntityAwayCardEvent pushEvent && PushEventShouldUseAttackTarget(pushEvent))
            {
                pushEvent.target = target;
            }
        }

        Player player = GameStateManager.Instance.GetCurrent<PlayingState>().player;
        CardEventContext context = new CardEventContext();
        if (previousResult != null)
            context.Record(previousResult);

        CardEventPipeline.ActivateResolved(followUpEvents, player, context);

        _manualAttackFollowUpEvents.Remove(attackEvent);
    }

    public bool CanPlayByRestrictions(out string blockedReason)
    {
        return CardPlayRestrictionSystem.CanPlay(this, out blockedReason);
    }

    public bool CanPlayByCardRule()
    {
        return _card.CanPlayRule == null || _card.CanPlayRule(_card);
    }

    public bool CanPlayByRules(out string blockedReason)
    {
        if (!CanPlayByRestrictions(out blockedReason))
            return false;

        if (!CanPlayByCardRule())
        {
            blockedReason = "";
            return false;
        }

        return true;
    }

    public bool HasPlayableTarget()
    {
        if (GameStateManager.Instance == null ||
            !GameStateManager.Instance.IsCurrent<PlayingState>())
        {
            return true;
        }

        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        return CardTargetResolver.HasPlayableTargets(
            this,
            _card,
            playingState.player,
            playingState);
    }

    public List<AbstractCardEvent> BuildRestrictionPreviewEvents()
    {
        int previousCardsPlayedThisBattle = BattleStats.CardsPlayedThisBattle;
        int previousCardsPlayedThisTurn = BattleStats.CardsPlayedThisTurn;

        try
        {
            BattleStats.CardsPlayedThisBattle += 1;
            BattleStats.CardsPlayedThisTurn += 1;

            List<CardEventPreviewSnapshot> unusedBaseEventSnapshots;
            return ApplyCardModifiers(
                BuildBaseEventQueue(out unusedBaseEventSnapshots, previewMode: true),
                previewMode: true);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Could not build card restriction preview events for " + name + ": " + exception.Message);
            return new List<AbstractCardEvent>();
        }
        finally
        {
            BattleStats.CardsPlayedThisBattle = previousCardsPlayedThisBattle;
            BattleStats.CardsPlayedThisTurn = previousCardsPlayedThisTurn;
        }
    }

    private List<AbstractCardEvent> BuildBaseEventQueue(
        out List<CardEventPreviewSnapshot> baseEventSnapshots,
        bool previewMode)
    {
        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        TargetSelection targetSelection = TargetSelection.Empty(_card.TargetDefinition);
        if (previewMode)
        {
            TargetSelection availableTargets = ResolveAvailableTargets(true);

            if (_hoveredTargetPreviewSelection != null)
            {
                targetSelection = _hoveredTargetPreviewSelection;
            }
            else
            {
                // A general card-text preview has no world selection. Keeping every
                // available target here made targeted actions silently use the first
                // nearby entity, even when the player was not hovering it.
                targetSelection = availableTargets.Definition.CanPlayFromCardClick
                    ? availableTargets
                    : TargetSelection.Empty(availableTargets.Definition);
            }
        }

        CardPlayContext context = new CardPlayContext(
            this,
            _card,
            playingState?.player,
            targetSelection,
            playingState,
            previewMode);

        return BuildBaseEventQueue(out baseEventSnapshots, context);
    }

    private List<AbstractCardEvent> BuildBaseEventQueue(
        out List<CardEventPreviewSnapshot> baseEventSnapshots,
        CardPlayContext context)
    {
        baseEventSnapshots = new List<CardEventPreviewSnapshot>();
        List<AbstractCardEvent> eventQueue = new List<AbstractCardEvent>();

        for (int actionIndex = 0; actionIndex < _card.Actions.Count; actionIndex++)
        {
            CardPlayContext actionContext = context.WithActionIndex(actionIndex);
            List<AbstractCardEvent> cardEvents = _card.Actions[actionIndex].Activate(actionContext);

            foreach (AbstractCardEvent cardEvent in cardEvents)
            {
                cardEvent.PreviewSourceActionIndex = actionIndex;
                baseEventSnapshots.Add(new CardEventPreviewSnapshot(cardEvent));
                eventQueue.Add(cardEvent);
            }
        }

        return eventQueue;
    }

    private List<AbstractCardEvent> ApplyCardModifiers(List<AbstractCardEvent> eventQueue, bool previewMode)
    {
        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
        return CardEventPipeline.Apply(eventQueue, playingState?.player, _card, CardStatus, previewMode);
    }

    public void FinishManualAttackResolution()
    {
        if (this == null)
            return;

        _waitingForManualAttackResolution = false;
        used = true;
        played = true;
        _manualAttackFollowUpEvents.Clear();
    }


    bool IsPointerOverThisUIElement()
    {
        if (ShouldUseDeckViewHover())
        {
            isPointerOver = IsPointerInsideRaycastRect();
            return isPointerOver;
        }

        return isPointerOver;
    }

    private bool ShouldUseDeckViewHover()
    {
        return onlyDisplay && DeckView.Instance != null && DeckView.Instance.IsOpen;
    }

    private bool IsPointerInsideOwnRect()
    {
        RectTransform rectTransform = GetComponent<RectTransform>();
        if (rectTransform == null)
            return false;

        return IsPointerInsideRect(rectTransform);
    }

    private bool IsPointerInsideRect(RectTransform rectTransform)
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;

        return RectTransformUtility.RectangleContainsScreenPoint(
            rectTransform,
            Input.mousePosition,
            eventCamera);
    }

    private bool IsPointerInsideRaycastRect()
    {
        if (transform.childCount == 0)
            return IsPointerInsideOwnRect();

        RectTransform raycastRect = transform.GetChild(0) as RectTransform;
        return raycastRect != null && IsPointerInsideRect(raycastRect);
    }
}
