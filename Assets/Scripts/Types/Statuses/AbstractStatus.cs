using System.Collections.Generic;
using Cards;
using Cards.CardList;
using WorldEvents;
using Entities;
using UnityEngine;

namespace Types.Statuses
{
    public abstract class AbstractStatus
    {
        public AbstractEntity Entity;
        public int Amount;

        /// <summary>
        /// Sprite database key for a status with no icon built into the entity prefab. StatusManager makes its icon
        /// from a copy of another status icon showing this sprite. Null shows no icon.
        /// </summary>
        public virtual string IconKey => null;
        // Changes the events of a play made by this status's own entity.
        public abstract List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent);
        public virtual List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent, bool previewMode)
        {
            return Modify(worldEvent);
        }

        /// <summary>
        /// Called on every status of every entity in the fight for every play, whoever makes it.
        /// <paramref name="owner"/> is the entity this status is on and <paramref name="actor"/> is the one making
        /// the play. By default a status only changes its own entity's plays (see <see cref="Modify(List{AbstractWorldEvent}, bool)"/>);
        /// override this for one that reaches other entities' plays, like a power that buffs turrets.
        /// Use <paramref name="owner"/> rather than <see cref="Entity"/>: a status can be asked before it's applied.
        /// </summary>
        public virtual List<AbstractWorldEvent> ModifyAnyPlay(
            List<AbstractWorldEvent> worldEvent,
            AbstractEntity owner,
            AbstractEntity actor,
            bool previewMode)
        {
            return owner == actor ? Modify(worldEvent, previewMode) : worldEvent;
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
        // The attacker is whoever made the attack, or null if it isn't known.
        // In preview mode, only change the attack; never change the status itself.
        public virtual bool ModifyIncomingAttack(AttackWorldEvent attackEvent, AbstractEntity attacker, bool previewMode)
        {
            return false;
        }

        /// <summary>
        /// Called on every status of every entity once a play has fully resolved: a card, an enemy
        /// action, a battle tile or a tile trigger. <paramref name="context"/> holds the results of
        /// that play's events. See <see cref="WorldEventPipeline.NotifyCardResolved"/>.
        /// </summary>
        public virtual void OnCardResolved(WorldEventContext context)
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

        /// <summary>
        /// How much of the damage about to reach this status's entity's health (after shield) gets through. Called
        /// for all damage, not only attacks. Only ever asked about positive damage.
        /// </summary>
        public virtual float LimitHealthDamage(float damage)
        {
            return damage;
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
