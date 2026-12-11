using System.Linq;
using Entities;
using Grid;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// The "auto end turn" setting. Once the player can't move anywhere the move phase ends, and once there's
    /// nothing left to play the turn ends, after a short pause.
    /// </summary>
    public class AutoEndTurn
    {
        private const float DelaySeconds = 0.5f;

        private readonly PlayingState _state;
        private float _readyTime = -1f;

        public AutoEndTurn(PlayingState state)
        {
            _state = state;
        }

        public void ResetTimer()
        {
            _readyTime = -1f;
        }

        public void Tick()
        {
            if (!GameSettings.AutoEndTurn ||
                !_state.AllowUserInput ||
                !_state.IsPlayerTurnActive() ||
                Deck.Instance == null ||
                HexClickPlayerController.instance == null)
            {
                ResetTimer();
                return;
            }

            if (_state.IsMovePhaseActive)
            {
                ResetTimer();
                if (!HasReachableMove())
                    _state.ActivateCardPhase();
                return;
            }

            if (!_state.IsCardPhaseActive ||
                Deck.Instance.Hand.Any(card => card != null && card.played) ||
                Deck.Instance.HasPlayableCard(_state) ||
                HasPendingPlayerAttack())
            {
                ResetTimer();
                return;
            }

            if (DelayHasPassed())
                _state.PlayerEndTurn();
        }

        private bool DelayHasPassed()
        {
            if (_readyTime < 0f)
            {
                _readyTime = Time.time + DelaySeconds;
                return false;
            }

            // Waits out the background's color change too.
            if (Time.time < _readyTime || (SpawnBG.instance != null && SpawnBG.instance.IsColorAnimationRunning))
                return false;

            ResetTimer();
            return true;
        }

        private static bool HasPendingPlayerAttack()
        {
            HexClickPlayerController controller = HexClickPlayerController.instance;
            return controller.ToAttack.Count > 0 || controller.isAttacking;
        }

        private bool HasReachableMove()
        {
            if (!_state.CanPlayerMove ||
                _state.PlayerRestrictions.MovementBlocked ||
                RunInfo.Instance.CurrentSteps <= 0)
            {
                return false;
            }

            return _state.PlayerWalkDistances(_state.player.positionRowCol).Values.Any(distance =>
                distance > 0 && distance <= RunInfo.Instance.CurrentSteps);
        }
    }
}
