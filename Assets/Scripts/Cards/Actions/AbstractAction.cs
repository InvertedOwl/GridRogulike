using System;
using System.Collections.Generic;
using Entities;
using StateManager;
using Cards.CardEvents;
using Newtonsoft.Json;
using UnityEngine;


namespace Cards.Actions
{
    [Serializable]
    public abstract class AbstractAction
    {
        [SerializeField] public int _baseCost;
        [SerializeField] public string _color;
        [JsonIgnore] private AbstractEntity _entity;
        [SerializeField] public bool visible = true;

        public virtual string Icon
        {
            get
            {
                return "Question";
            }
        }

        public virtual string ToSimpleText()
        {
            return this.GetType().Name;
        }
        
        
        public static RandomState guidRandom = RunInfo.NewRandom("aguid");
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetStaticsOnLoad()
        {
            ResetStatics();
        }

        public static void ResetStatics()
        {
            guidRandom = RunInfo.NewRandom("aguid");
        }
        
        public static string GenerateDeterministicId()
        {
            byte[] bytes = new byte[16];
            guidRandom.NextBytes(bytes);
            return new Guid(bytes).ToString();
        }
        
        protected RandomState _actionRandom = RunInfo.NewRandom(GenerateDeterministicId());
        
        [JsonIgnore]
        public AbstractEntity entity
        {
            get
            {
                
                if (_entity != null)
                {
                    return _entity;
                }

                try
                {
                    return GameStateManager.Instance.GetCurrent<PlayingState>().player;
                }
                catch (Exception _)
                {
                    return null;
                }
            } 
            set { _entity = value; } 
        }
        
        // Update later to check if cost has changed (?)
        public int Cost { get { return _baseCost; } }
        
        public AbstractAction(int baseCost, string color, AbstractEntity entity, bool visible = true)
        {
            this._baseCost = baseCost;
            this._color = color;
            this.entity = entity;
            this.visible = visible;
        }
        
        /// <summary>
        /// Builds this action's events. Card plays pass the card, its targets and the player;
        /// enemies pass a context from <see cref="CardPlayContext.ForEntity"/> with no card or targets.
        /// </summary>
        public abstract List<AbstractCardEvent> Activate(CardPlayContext context);

        /// <summary>
        /// Reports whether this action has a condition that can be evaluated before the card is played,
        /// and returns the condition's current state without activating the action.
        /// </summary>
        public virtual bool TryEvaluateCurrentCondition(CardPlayContext context, out bool isMet)
        {
            isMet = false;
            return false;
        }

        protected RandomState GetActionRandom(bool previewMode)
        {
            return previewMode ? _actionRandom.Clone() : _actionRandom;
        }

        protected RandomState GetStableActionRandom(CardPlayContext context, string stream = "default")
        {
            // Enemy actions have no card, so they use the action's own random. Previews must use a
            // clone so that looking at an enemy's intent doesn't change what it rolls for real.
            if (context == null || string.IsNullOrEmpty(context.Card.UniqueId))
                return GetActionRandom(context?.PreviewMode ?? false);

            return context.GetStableActionRandom(GetType().FullName, stream);
        }

        /// <summary>
        /// Events to show in a card's preview. Returning an empty list makes the preview fall back
        /// to <see cref="Activate"/> with a preview context.
        /// </summary>
        public virtual List<AbstractCardEvent> Preview(CardPlayContext context)
        {
            return new List<AbstractCardEvent>();
        }

        public bool hovering = false;

        public void Hover()
        {
            if (!hovering)
            {
                hovering = true;
                HoverOn();
            }
        }
        public void NotHover()
        {
            if (hovering)
            {
                hovering = false;
                HoverOff();
            }
        }


        public virtual void HoverOn()
        {
            
        }
        public virtual void HoverOff()
        {
            
        }
        
        public abstract string GetText();

        public virtual string GetText(CardActionPreview preview)
        {
            return GetText();
        }

        public abstract List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab);
        
        public string FixDirection(string direction)
        {
            return direction.Replace("n", "u").Replace("e", "r").Replace("s", "d").Replace("w", "l").ToUpper();
        }
        
        public override string ToString()
        {
            return "Abstract Action. THIS IS AN ERROR.";
        }
    }
}
