using System;
using System.Collections.Generic;
using WorldEvents;
using DevTools;
using Grid;
using Serializer;
using StateManager;
using Types.Tiles;
using UnityEngine;
using Util;

namespace Entities
{
    public class Player : AbstractEntity
    {

        public static Player Instance;

        public static void ResetStatics()
        {
            Instance = null;
        }

        public void Awake ()
        {
            Instance = this;
            if (DeveloperMode.Enabled)
            {
                initialHealth = DeveloperMode.StartingPlayerHealth;
                _health = DeveloperMode.StartingPlayerHealth;
            }
        }
        

        public override void StartTurn()
        {
            base.StartTurn();
            Deck.Instance.DrawHand();
            RunInfo.Instance.CurrentEnergy = RunInfo.Instance.MaxEnergy;
            TriggerTurnResourcesReadyStatuses();
            PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
            playingState.AllowUserInput = true;
            
            playingState.ResetForPlayerTurn();
            playingState.TileTriggers.TriggerPlayerTile(positionRowCol, this, TriggerEventTime.StartTurn);

            // Gain movement at start of turn
            int stepsToGain = 3;
            if (DeveloperMode.Enabled)
            {
                stepsToGain = DeveloperMode.StepsPerTurn;
            }
            foreach (AbstractWorldEvent worldEvent in ModifyEvents(new List<AbstractWorldEvent> { new GainStepsWorldEvent(stepsToGain) }, false))
            {
                worldEvent.Activate(this);
            }

            HexClickPlayerController.instance?.UpdateMovableParticles(playingState);
        }

        public override void EndTurn()
        {
            // Runs the player's statuses' OnEndTurn (powers like Static Field, Poison, Fall).
            base.EndTurn();

            foreach (CardMonobehaviour card in Deck.Instance.Hand)
            {
                if (card.CardStatus?.NotPlayed != null)
                    card.CardStatus?.NotPlayed(card.Card);
            }
            
            Deck.Instance.DiscardHand();
            if (GameStateManager.Instance.IsCurrent<PlayingState>())
                GameStateManager.Instance.GetCurrent<PlayingState>().AllowUserInput = false;
            RunInfo.Instance.CurrentSteps = 0;
            PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
            playingState.TileTriggers.TriggerPlayerTile(positionRowCol, this, TriggerEventTime.EndTurn);

        }
        
        
        public PlayerSaveData CaptureSaveData()
        {
            return new PlayerSaveData()
            {
                maxHealth = initialHealth,
                health = _health
            };
        }
        
        public void RestoreFromSaveData(PlayerSaveData data)
        {
            if (data == null) return;
            initialHealth = data.maxHealth;
            _health = data.health;
        }
    }
}
