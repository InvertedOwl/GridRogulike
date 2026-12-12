using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards;
using Cards.Actions;
using Cards.CardList;
using Cards.CardStatuses;
using Entities;
using Grid;
using StateManager;
using StateManager.Combat;
using Types.Statuses;
using UnityEngine;
using Util;

/// <summary>
/// The player's deck and its piles (draw, hand, discard, scrap, and powers played this combat), and the card
/// objects for them. Lays out the hand each frame and keeps each hand card dimmed when it can't be played.
/// </summary>
public class Deck : MonoBehaviour
{
    private const int HandSize = 5;
    // How far a selected hand card lifts.
    private const float SelectedCardLift = 50f;

    public static Deck Instance;

    public List<Card> Cards = new List<Card>();

    public GameObject actionPrefab;
    public Transform drawTransform;
    public Transform discardTransform;
    public Transform playTransform;
    public Transform scrapTransform;
    [Tooltip("Where played power cards sit during combat, like the other pile spots (a sibling of the draw, discard and scrap spots). Uses the scrap spot if empty.")]
    public Transform powersTransform;

    // The hand fans out: a card tilts and dips more the further it sits from the middle of the hand, so the cards
    // at either end of a full hand get the whole angle and dip, and a small hand barely fans.
    [Header("Hand fan")]
    [Tooltip("Tilt of a card at either end of the hand, in degrees.")]
    [SerializeField, Range(0f, 20f)] private float handFanAngle = 4f;
    [Tooltip("How far a card at either end of the hand sits below the middle, in the same units as a selected card's lift (50).")]
    [SerializeField, Min(0f)] private float handFanDip = 20f;

    private readonly List<CardMonobehaviour> _draw = new List<CardMonobehaviour>();
    private readonly List<CardMonobehaviour> _discard = new List<CardMonobehaviour>();
    private readonly List<CardMonobehaviour> _hand = new List<CardMonobehaviour>();
    private readonly List<CardMonobehaviour> _scrap = new List<CardMonobehaviour>();
    // Power cards played this combat. Out of the draw and discard piles, so they can't be drawn or fetched
    // again, and back in the deck once the combat is over (see ReturnHandDiscardAndPowersToDraw).
    private readonly List<CardMonobehaviour> _powers = new List<CardMonobehaviour>();

    private RandomState _randomDeck;
    private RectTransform _handRect;

    // Playability is only rechecked when something it depends on changed, since checking a card's play
    // restrictions builds its events.
    private bool _playabilityDirty = true;
    private bool _hasPlayabilitySignature;
    private int _lastPlayabilitySignature;

    // Card statuses waiting for the next hand to be drawn (an enemy gave them while the hand was discarded).
    private readonly List<(string statusKey, RandomState random)> _pendingHandCardStatuses = new();
    private bool _drawingFirstPartOfHand;

    public List<CardMonobehaviour> Draw => _draw;
    public List<CardMonobehaviour> Discard => _discard;
    public List<CardMonobehaviour> Hand => _hand;
    public List<CardMonobehaviour> Scrap => _scrap;
    public List<CardMonobehaviour> Powers => _powers;

    private IEnumerable<CardMonobehaviour> AllPiles => _draw.Concat(_discard).Concat(_hand).Concat(_scrap).Concat(_powers);

    public static void ResetStatics()
    {
        Instance = null;
    }

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        _randomDeck = RunInfo.NewRandom("deck");
        Debug.Log("SEED: " + RunInfo.seed);
    }

    private void Update()
    {
        for (int i = _hand.Count - 1; i >= 0; i--)
        {
            if (_hand[i].played)
                MovePlayedCardOutOfHand(_hand[i]);
        }

        PositionHandCards(0);
        UpdatePlayability();
    }

    // Builds the starting deck for a new run. A loaded run already has its cards.
    public void StartGame()
    {
        if (Cards.Count != 0)
            return;

        StartingDecks startingDeck = DevTools.DeveloperMode.Enabled ? StartingDecks.developer : StartingDecks.basic;
        foreach (Card startingCard in CardData.GetStarter(startingDeck))
            _draw.Add(CreateCard(startingCard));

        ShuffleDrawPile();
        MarkPlayabilityDirty();
    }

    #region Playability

    public void SetInactive(bool inactive)
    {
        SetInactive(inactive, true);
    }

    public void SetInactive(bool inactive, bool darken)
    {
        foreach (CardMonobehaviour card in AllPiles)
            card.SetInactive(inactive, darken);

        MarkPlayabilityDirty();
    }

    public void MarkPlayabilityDirty()
    {
        _playabilityDirty = true;
    }

    /// <summary>
    /// Deselects every hand card and drops any pending target pick or attack preview. Queued cards stay up: they're
    /// already played, just waiting their turn.
    /// </summary>
    public void SetHandToUnused()
    {
        if (HexClickPlayerController.instance != null)
            HexClickPlayerController.instance.ClearPendingCardActions();

        foreach (CardMonobehaviour card in _hand)
        {
            if (!card.IsQueued)
                card.used = false;
        }

        MarkPlayabilityDirty();
    }

    // Dims every hand card that can't be played now. A card waiting for its target stays lit, and a queued one
    // stays up and undimmed but can't be picked again.
    public void UpdatePlayability()
    {
        if (GameStateManager.Instance == null ||
            !GameStateManager.Instance.IsCurrent<PlayingState>() ||
            RunInfo.Instance == null)
        {
            RememberPlayabilitySignature();
            return;
        }

        int signature = GetPlayabilitySignature();
        if (!_playabilityDirty && _hasPlayabilitySignature && signature == _lastPlayabilitySignature)
            return;

        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();

        // Events landing don't stop card plays (a card played meanwhile queues), so the hand shows what can be
        // played the whole time.
        foreach (CardMonobehaviour card in _hand)
        {
            if (card.IsQueued)
            {
                card.SetInactive(true, false);
                continue;
            }

            bool lit = card.IsWaitingForTarget
                ? !card.played && playingState.CanPlayerPlayCards
                : IsPlayable(card);
            card.SetInactive(!lit);
        }

        RememberPlayabilitySignature();
    }

    /// <summary>Whether any card in hand could be played right now (auto end turn waits while one can).</summary>
    public bool HasPlayableCard()
    {
        return _hand.Any(card => card != null && !card.onlyDisplay && IsPlayable(card));
    }

    // Affordable, allowed, has a target, and it's the card phase.
    private static bool IsPlayable(CardMonobehaviour card)
    {
        return card != null && !card.played && card.CanPlayNow() && card.HasPlayableTarget();
    }

    private void RememberPlayabilitySignature()
    {
        _lastPlayabilitySignature = GetPlayabilitySignature();
        _hasPlayabilitySignature = true;
        _playabilityDirty = false;
    }

    // Changes whenever anything a hand card's playability depends on might have changed.
    private int GetPlayabilitySignature()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + (GameStateManager.Instance == null ? 0 : GameStateManager.Instance.IsCurrent<PlayingState>() ? 1 : 2);

            if (RunInfo.Instance != null)
                hash = hash * 31 + RunInfo.Instance.CurrentEnergy;

            if (GameStateManager.Instance != null && GameStateManager.Instance.IsCurrent<PlayingState>())
            {
                PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
                if (playingState != null)
                {
                    hash = hash * 31 + (playingState.AllowUserInput ? 1 : 0);
                    hash = hash * 31 + playingState.GetTurnPhaseSignature();
                    hash = hash * 31 + playingState.PlayerRestrictions.GetSignature();
                    hash = AppendCombatSignature(hash, playingState);
                }
            }

            hash = hash * 31 + _hand.Count;
            foreach (CardMonobehaviour card in _hand)
            {
                hash = hash * 31 + (card != null ? card.GetInstanceID() : 0);
                if (card == null)
                    continue;

                hash = hash * 31 + (card.used ? 1 : 0);
                hash = hash * 31 + (card.IsQueued ? 1 : 0);
                hash = hash * 31 + (card.played ? 1 : 0);
                hash = hash * 31 + (card.inactive ? 1 : 0);
                hash = hash * 31 + (card.IsWaitingForTarget ? 1 : 0);
                hash = hash * 31 + (card.onlyDisplay ? 1 : 0);
                hash = hash * 31 + Mathf.RoundToInt(card.CostOverride * 100f);
                hash = hash * 31 + Mathf.RoundToInt(card.Card.Cost * 100f);
            }

            return hash;
        }
    }

    // Where everyone stands, their health, and the player's statuses: targets and conditions depend on them.
    private static int AppendCombatSignature(int hash, PlayingState playingState)
    {
        unchecked
        {
            if (playingState.player != null)
            {
                hash = hash * 31 + playingState.player.positionRowCol.x;
                hash = hash * 31 + playingState.player.positionRowCol.y;

                if (playingState.player.statusManager != null)
                {
                    foreach (AbstractStatus status in playingState.player.statusManager.statusList)
                    {
                        hash = hash * 31 + (status != null ? status.GetType().FullName.GetHashCode() : 0);
                        hash = hash * 31 + (status != null ? status.Amount : 0);
                    }
                }
            }

            foreach (AbstractEntity entity in playingState.GetEntities())
            {
                if (entity == null)
                    continue;

                hash = hash * 31 + entity.GetInstanceID();
                hash = hash * 31 + entity.positionRowCol.x;
                hash = hash * 31 + entity.positionRowCol.y;
                hash = hash * 31 + Mathf.RoundToInt(entity.Health);
                hash = hash * 31 + (int)entity.entityType;
            }

            return hash;
        }
    }

    #endregion

    #region Creating and removing cards

    /// <summary>Adds a card to the deck and makes its card object.</summary>
    public CardMonobehaviour CreateCard(Card card)
    {
        Cards.Add(card);
        return CreateCardMono(card);
    }

    /// <summary>Makes a card object at the draw pile, without adding the card to the deck.</summary>
    public CardMonobehaviour CreateCardMono(Card card)
    {
        GameObject cardObject = Instantiate(actionPrefab, transform);
        cardObject.transform.position = drawTransform.position;

        CardMonobehaviour cardMono = cardObject.GetComponentInChildren<CardMonobehaviour>();
        cardMono.SetCard(card);
        // A card that kills the last enemy ends the fight.
        cardMono.CardClickedCallback = () =>
        {
            if (!GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
            if (playingState.GetFightOutcome() == FightOutcome.PlayerWon)
                playingState.CaptureFinish();
        };

        MarkPlayabilityDirty();
        return cardMono;
    }

    // TODO: Add destroying animation
    public void DestroyCard(string cardId)
    {
        Cards.RemoveAll(c => c.UniqueId == cardId);
        foreach (List<CardMonobehaviour> pile in new[] { _hand, _draw, _discard, _scrap, _powers })
            DestroyCardObjects(pile, cardId);

        PositionHandCards(0);
        MarkPlayabilityDirty();
    }

    private void DestroyCardObjects(List<CardMonobehaviour> pile, string cardId)
    {
        for (int i = pile.Count - 1; i >= 0; i--)
        {
            if (pile[i].Card.UniqueId != cardId)
                continue;

            Destroy(pile[i].gameObject);
            pile.RemoveAt(i);
            MarkPlayabilityDirty();
        }
    }

    /// <summary>Rebuilds every card object from the deck's cards, all in a freshly shuffled draw pile.</summary>
    public void UpdateDeck()
    {
        ReturnHandDiscardAndPowersToDraw();
        _draw.ForEach(card => Destroy(card.gameObject));
        _draw.Clear();
        Cards.ForEach(card => _draw.Add(CreateCardMono(card)));
        ShuffleDrawPile();
        MarkPlayabilityDirty();
    }

    // Swaps the whole deck for these cards and rebuilds every pile, scrap included. The hand ends up empty, so
    // draw a new one if it's the player's turn.
    public void ReplaceCards(IEnumerable<Card> cards)
    {
        if (HexClickPlayerController.instance != null)
            HexClickPlayerController.instance.ClearPendingCardActions();

        _scrap.ForEach(card => { if (card != null) Destroy(card.gameObject); });
        _scrap.Clear();
        Cards.Clear();
        Cards.AddRange(cards);
        UpdateDeck();
        PositionHandCards(0);
    }

    // Hand, discard and played powers go back to the draw pile. The scrap pile isn't touched here; scrapped cards
    // come back because UpdateDeck rebuilds the draw pile from the deck's Cards.
    private void ReturnHandDiscardAndPowersToDraw()
    {
        _draw.AddRange(_hand);
        _draw.AddRange(_discard);
        _draw.AddRange(_powers);
        _hand.Clear();
        _discard.Clear();
        _powers.Clear();
        _pendingHandCardStatuses.Clear();
        MarkPlayabilityDirty();
    }

    #endregion

    #region Moving cards between piles

    // A card that gives a power goes to the powers pile when played, not the discard.
    private void MovePlayedCardOutOfHand(CardMonobehaviour card)
    {
        card.ResetPlayState();
        bool givesPower = card.Card.Actions != null && card.Card.Actions.Any(action => action is GainPowerAction);
        (givesPower ? _powers : _discard).Add(card);
        _hand.Remove(card);
        MarkPlayabilityDirty();
        PositionHandCards();
    }

    public void DiscardRandomFromHand()
    {
        if (_hand.Count > 0)
            DiscardCard(_hand[_randomDeck.Next(0, _hand.Count)].Card.UniqueId);
    }

    // Discards the hand card unless its card status keeps it in hand (like Sticky).
    public void DiscardCard(string cardId)
    {
        CardMonobehaviour card = _hand.Find(handCard => handCard.Card.UniqueId == cardId);
        if (card == null || StaysInHandOnDiscard(card))
            return;

        card.ResetPlayState();
        SendToPile(card, discardTransform.localPosition);
        _discard.Add(card);
        _hand.Remove(card);
        MarkPlayabilityDirty();
        PositionHandCards(0);
    }

    /// <summary>The end turn's discard: every hand card goes to the discard, except ones their status keeps.</summary>
    public void DiscardHand()
    {
        if (HexClickPlayerController.instance != null)
            HexClickPlayerController.instance.ClearPendingCardActions();

        List<CardMonobehaviour> kept = new List<CardMonobehaviour>();
        foreach (CardMonobehaviour card in _hand)
        {
            bool keep = StaysInHandOnDiscard(card);
            card.ResetPlayState();

            if (keep)
            {
                kept.Add(card);
                continue;
            }

            SendToPile(card, discardTransform.localPosition);
            _discard.Add(card);
        }

        _hand.Clear();
        _hand.AddRange(kept);
        MarkPlayabilityDirty();
        PositionHandCards(0);
    }

    private static bool StaysInHandOnDiscard(CardMonobehaviour card)
    {
        return card.CardStatus?.OnDiscard != null && !card.CardStatus.OnDiscard(card.Card);
    }

    // The discard button: a fresh hand, after a short pause to see the old one go.
    public void DiscardButton()
    {
        // Not while a card's events are still landing.
        if (GameStateManager.Instance != null &&
            GameStateManager.Instance.GetCurrent<PlayingState>() is { IsResolvingEvents: true })
        {
            return;
        }

        StartCoroutine(DiscardThenDrawHand());
    }

    private IEnumerator DiscardThenDrawHand()
    {
        DiscardHand();
        yield return new WaitForSeconds(0.25f / GameSettings.AnimationSpeed);
        DrawHand();
    }

    public void DrawHand()
    {
        FullDrawHand(GetModifiedHandDrawCount(HandSize));
        PositionHandCards(0);
    }

    // Statuses like Haste change how many cards a hand draws.
    private static int GetModifiedHandDrawCount(int baseDrawCount)
    {
        if (Player.Instance?.statusManager == null)
            return baseDrawCount;

        int drawCount = baseDrawCount;
        foreach (AbstractStatus status in Player.Instance.statusManager.statusList.ToList())
            drawCount = status.ModifyDrawCount(drawCount);

        return Mathf.Max(0, drawCount);
    }

    /// <summary>Draws a specific card from the draw pile, if it's there.</summary>
    public void DrawCard(Card card)
    {
        int index = _draw.FindIndex(drawCard => drawCard.Card.Equals(card));
        if (index >= 0)
        {
            CardMonobehaviour drawnCard = _draw[index];
            _draw.RemoveAt(index);
            MoveToHand(drawnCard, index);
        }

        MarkPlayabilityDirty();
        PositionHandCards(0);
    }

    /// <summary>
    /// Draws cards from the top of the draw pile. When it runs out, the discard is shuffled in and the rest are
    /// drawn a frame later. Never draws more cards than the deck has.
    /// </summary>
    public void FullDrawHand(int numToDraw)
    {
        numToDraw = Mathf.Min(numToDraw, Cards.Count);

        if (_draw.Count < numToDraw)
        {
            int firstPart = _draw.Count;
            // The rest of the hand arrives after the shuffle, so hold pending card statuses until then.
            _drawingFirstPartOfHand = true;
            FullDrawHand(firstPart);
            _drawingFirstPartOfHand = false;

            foreach (CardMonobehaviour card in _discard)
            {
                card.transform.localPosition = drawTransform.localPosition;
                card.GetComponent<LerpPosition>().targetLocation = drawTransform.localPosition;
            }

            _draw.AddRange(_discard);
            _discard.Clear();
            ShuffleDrawPile();
            MarkPlayabilityDirty();
            StartCoroutine(DrawNextFrame(numToDraw - firstPart));
            return;
        }

        for (int i = 0; i < numToDraw; i++)
        {
            CardMonobehaviour drawnCard = _draw[0];
            _draw.RemoveAt(0);
            MoveToHand(drawnCard, i);
        }

        if (!_drawingFirstPartOfHand)
            ApplyPendingHandCardStatuses();

        MarkPlayabilityDirty();
        PositionHandCards(0);
    }

    private IEnumerator DrawNextFrame(int numToDraw)
    {
        yield return null;
        FullDrawHand(numToDraw);
    }

    // The card flies from the draw pile into the hand, fresh (not selected or played).
    private void MoveToHand(CardMonobehaviour card, int siblingIndex)
    {
        _hand.Add(card);
        card.transform.position = drawTransform.position;
        card.GetComponent<LerpPosition>().targetLocation = drawTransform.localPosition;
        card.ResetPlayState();
        card.transform.SetSiblingIndex(siblingIndex);
        card.siblingIndex = siblingIndex;
    }

    private void ShuffleDrawPile()
    {
        _randomDeck ??= RunInfo.NewRandom("deck");

        for (int i = _draw.Count - 1; i > 0; i--)
        {
            int swapIndex = _randomDeck.Next(0, i + 1);
            (_draw[i], _draw[swapIndex]) = (_draw[swapIndex], _draw[i]);
        }

        for (int i = 0; i < _draw.Count; i++)
        {
            if (_draw[i] == null)
                continue;

            _draw[i].transform.SetSiblingIndex(i);
            _draw[i].siblingIndex = i;
        }
    }

    public void ScrapCard(string cardId)
    {
        CardMonobehaviour card =
            _hand.Find(c => c.Card.UniqueId == cardId) ??
            _draw.Find(c => c.Card.UniqueId == cardId) ??
            _discard.Find(c => c.Card.UniqueId == cardId) ??
            _scrap.Find(c => c.Card.UniqueId == cardId);

        if (card == null)
            return;

        ScrapCard(card);
        PositionHandCards(0);
    }

    // Moves the card to the scrap pile from wherever it is. It's out for the rest of this combat only: the card stays
    // in the deck's Cards, so the next combat's UpdateDeck builds it into the draw pile again.
    public void ScrapCard(CardMonobehaviour card)
    {
        _hand.Remove(card);
        _draw.Remove(card);
        _discard.Remove(card);

        if (!_scrap.Contains(card))
            _scrap.Add(card);

        if (scrapTransform != null)
            SendToPile(card, scrapTransform.localPosition);

        MarkPlayabilityDirty();
    }

    #endregion

    #region Card statuses for the next hand

    /// <summary>Gives a random card in the next hand drawn the card status, once that hand is in.</summary>
    public void QueueCardStatusForNextHand(string statusKey, RandomState random = null)
    {
        if (!string.IsNullOrWhiteSpace(statusKey))
            _pendingHandCardStatuses.Add((statusKey, random));
    }

    private void ApplyPendingHandCardStatuses()
    {
        if (_pendingHandCardStatuses.Count == 0)
            return;

        var pending = new List<(string statusKey, RandomState random)>(_pendingHandCardStatuses);
        _pendingHandCardStatuses.Clear();

        // SetCardStatus lands a frame later, so track the cards given one here to spread them out.
        HashSet<CardMonobehaviour> given = new HashSet<CardMonobehaviour>();
        foreach ((string statusKey, RandomState random) in pending)
        {
            List<CardMonobehaviour> candidates = _hand
                .Where(card => card != null && !card.onlyDisplay && card.cardStatusDatabase != null)
                .ToList();
            if (candidates.Count == 0)
                break;

            List<CardMonobehaviour> fresh = candidates.Where(card => !given.Contains(card)).ToList();
            if (fresh.Count > 0)
                candidates = fresh;

            RandomState roll = random ?? RunInfo.NewRandom("pendinghandcardstatus");
            CardMonobehaviour target = candidates[roll.Next(0, candidates.Count)];

            CardStatusDatabase.CardStatus status = target.cardStatusDatabase.Get(statusKey);
            if (status == null)
            {
                Debug.LogWarning("Card status not found: " + statusKey);
                continue;
            }

            target.SetCardStatus(status);
            given.Add(target);
        }

        MarkPlayabilityDirty();
    }

    #endregion

    #region Layout

    /// <summary>
    /// Fans the hand across the hand area and sends every other card to its pile's spot. Outside fights every
    /// card but scrapped ones waits at the draw pile. animationDelayFactor staggers the hand cards' moves.
    /// </summary>
    public void PositionHandCards(float animationDelayFactor = 0.2f)
    {
        if (!GameStateManager.Instance.IsCurrent<PlayingState>())
        {
            foreach (CardMonobehaviour card in _draw.Concat(_discard).Concat(_hand).Concat(_powers))
                SendToPile(card, drawTransform.localPosition);

            if (scrapTransform != null)
                SendPileTo(_scrap, scrapTransform);

            return;
        }

        LayOutHand(animationDelayFactor);

        SendPileTo(_discard, discardTransform);
        SendPileTo(_draw, drawTransform);
        if (scrapTransform != null)
            SendPileTo(_scrap, scrapTransform);
        SendPileTo(_powers, powersTransform != null ? powersTransform : scrapTransform != null ? scrapTransform : discardTransform);
    }

    private void LayOutHand(float animationDelayFactor)
    {
        int cardCount = _hand.Count;
        if (cardCount == 0)
            return;

        if (_handRect == null)
            _handRect = GetComponent<RectTransform>();

        float fullWidth = _handRect.rect.width;
        // A small hand bunches toward the middle instead of spreading edge to edge.
        float width = cardCount <= 3 ? fullWidth * 0.65f : fullWidth;

        for (int i = 0; i < cardCount; i++)
        {
            CardMonobehaviour card = _hand[i];
            float xHandLocal = cardCount == 1 ? 0f : Mathf.Lerp(-width / 2f, width / 2f, i / (float)(cardCount - 1));

            // Convert hand-local -> world -> card parent local (prevents off-screen issues).
            Vector3 worldPoint = _handRect.TransformPoint(new Vector3(xHandLocal, 0f, 0f));
            Vector3 parentLocal = card.transform.parent.InverseTransformPoint(worldPoint);
            Vector2 targetPos = new Vector2(parentLocal.x, parentLocal.y);

            // -1 at the left end of a full hand, 0 in the middle, 1 at the right end.
            float fromMiddle = fullWidth > 0f ? Mathf.Clamp(xHandLocal / (fullWidth / 2f), -1f, 1f) : 0f;
            targetPos += new Vector2(0, -handFanDip * fromMiddle * fromMiddle);
            Quaternion targetRotation = Quaternion.Euler(0f, 0f, -handFanAngle * fromMiddle);

            if (card.used)
                targetPos += new Vector2(0, SelectedCardLift);

            card.transform.SetAsLastSibling();

            float delay = i * animationDelayFactor;
            if (delay > 0f)
                StartCoroutine(MoveCardAfter(delay, card, targetPos, targetRotation));
            else
                MoveCard(card, targetPos, targetRotation);
        }
    }

    private static void SendPileTo(List<CardMonobehaviour> pile, Transform spot)
    {
        foreach (CardMonobehaviour card in pile)
            SendToPile(card, spot.localPosition);
    }

    private IEnumerator MoveCardAfter(float delaySeconds, CardMonobehaviour card, Vector2 position, Quaternion rotation)
    {
        yield return new WaitForSeconds(delaySeconds / GameSettings.AnimationSpeed);
        MoveCard(card, position, rotation);
    }

    private static void MoveCard(CardMonobehaviour card, Vector3 position, Quaternion rotation)
    {
        LerpPosition lerp = card.GetComponent<LerpPosition>();
        lerp.targetLocation = position;
        lerp.targetRotation = rotation;
    }

    // Piles hold their cards straight; only the hand fans.
    private static void SendToPile(CardMonobehaviour card, Vector3 position)
    {
        MoveCard(card, position, Quaternion.identity);
    }

    #endregion
}
