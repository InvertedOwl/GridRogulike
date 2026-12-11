using System;
using System.Collections.Generic;
using System.Linq;
using WorldEvents;
using StateManager;
using UnityEngine;

namespace Cards.CardStatuses
{
    [CreateAssetMenu(fileName = "CardStatusDatabase", menuName = "Game/Card Status Database")]
    public class CardStatusDatabase : ScriptableObject, ISerializationCallbackReceiver
    {
        [System.Serializable]
        public class CardStatus
        {
            public string key;
            public Sprite sprite;
            public Color color;
            [NonSerialized] public Func<List<AbstractWorldEvent>, Card, List<AbstractWorldEvent>> ModifyPlay;
            [NonSerialized] public Func<Card, bool> OnDiscard;
            [NonSerialized] public Action<Card> NotPlayed;

            public CardStatus() { }

            public CardStatus(
                string key,
                Sprite sprite,
                Color color,
                Func<List<AbstractWorldEvent>, Card, List<AbstractWorldEvent>> modifyPlay = null,
                Func<Card, bool> onDiscard = null,
                Action<Card> notPlayed = null)
            {
                this.key = key;
                this.sprite = sprite;
                this.color = color;
                this.ModifyPlay = modifyPlay;
                this.OnDiscard = onDiscard;
                this.NotPlayed = notPlayed;
            }
        }

        private static readonly Dictionary<string, Action<CardStatus>> StatusLogic = new()
        {
            ["sticky"] = s => { s.OnDiscard = card => false; },
            ["burning"] = s =>
            {
                s.NotPlayed = card =>
                {
                    GameStateManager.Instance.GetCurrent<PlayingState>().player.Damage(5);
                };
            },
            ["bramble"] = s =>
            {
                s.ModifyPlay = (List<AbstractWorldEvent> events, Card card) =>
                {
                    events.Add(new DamageSelfWorldEvent(2));
                    return events;
                };
            }
        };

        // Every status the game defines, for the inspector.
        public static IEnumerable<string> StatusKeys => StatusLogic.Keys;

        [SerializeField] private List<CardStatus> cardStatuses = new();

        private Dictionary<string, CardStatus> _lookup;

        public void OnAfterDeserialize()
        {
            _lookup = null;
        }

        public void OnBeforeSerialize() { }

        private void SyncKeys()
        {
            var existing = cardStatuses.ToDictionary(s => s.key, s => s);
            cardStatuses.Clear();

            foreach (var key in StatusLogic.Keys)
            {
                if (existing.TryGetValue(key, out var entry))
                    entry.key = key;
                else
                    entry = new CardStatus(key, null, Color.white);

                cardStatuses.Add(entry);
            }
        }

        private void BuildLookup()
        {
            SyncKeys();
            _lookup = new Dictionary<string, CardStatus>();
            foreach (var data in cardStatuses)
            {
                if (StatusLogic.TryGetValue(data.key, out var apply))
                    apply(data);
                _lookup[data.key] = data;
            }
        }

        public CardStatus? Get(string key)
        {
            if (_lookup == null) BuildLookup();
            return _lookup.TryGetValue(key, out var status) ? status : null;
        }
    }
}
