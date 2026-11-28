using System.Collections.Generic;
using Cards;
using Cards.CardList;
using Cards.CardEvents;
using Entities;
using UnityEngine;

namespace Types.Statuses
{
    public abstract class AbstractStatus
    {
        public AbstractEntity Entity;
        public int Amount;
        public abstract List<AbstractCardEvent> Modify(List<AbstractCardEvent> cardEvent);
        public virtual List<AbstractCardEvent> Modify(List<AbstractCardEvent> cardEvent, bool previewMode)
        {
            return Modify(cardEvent);
        }

        public virtual int ModifyDrawCount(int drawCount)
        {
            return drawCount;
        }

        public virtual TargetDefinition ModifyTargetDefinition(TargetDefinition targetDefinition, CardPlayContext context)
        {
            return targetDefinition;
        }

        public virtual void OnApply(AbstractEntity entity, int amountAdded)
        {
        }

        // Changes an attack landing on this status's entity. Return true if the attack was changed.
        // In preview mode, only change the attack; never change the status itself.
        public virtual bool ModifyIncomingAttack(AttackCardEvent attackEvent, bool previewMode)
        {
            return false;
        }

        /// <summary>
        /// Called on every status of every entity once a play has fully resolved: a card, an enemy
        /// action, a battle tile or a tile trigger. <paramref name="context"/> holds the results of
        /// that play's events. See <see cref="CardEventPipeline.NotifyCardResolved"/>.
        /// </summary>
        public virtual void OnCardResolved(CardEventContext context)
        {
        }

        public virtual void OnStartTurn()
        {
        }

        public virtual void OnTurnResourcesReady()
        {
        }

        public virtual bool PreservesShieldOnStartTurn(AbstractEntity entity)
        {
            return false;
        }

        public virtual void OnShieldPreservedStartTurn()
        {
        }

        public virtual bool BlocksMovement(AbstractEntity entity, int distance)
        {
            return false;
        }

        public virtual void OnDamageReceived(int damage)
        {
        }

        public virtual void OnDeath()
        {
        }

        public abstract void OnEndTurn();
    }
}
