using System.Collections.Generic;
using System.Linq;
using StateManager;
using TMPro;
using UnityEngine;
using Util;

namespace Grid
{
    /// <summary>
    /// Markers drawn on board tiles during the player's turn: a red glow on tiles an attack can hit, particles
    /// on tiles the player can walk to, and the step count on the hovered tile.
    /// </summary>
    public class TileHighlights
    {
        private const float AttackGlowAlpha = 0.6f;

        // Particle objects already started in step with the global clock, so every tile pulses together.
        private readonly HashSet<int> _syncedParticleObjects = new HashSet<int>();

        public void GlowAttackTile(Vector2Int position)
        {
            EaseColor glow = RedGlow(position);
            glow.SendToColor(WithAlpha(glow.targetColor, AttackGlowAlpha));
        }

        public void ClearAttackGlow()
        {
            if (GameStateManager.Instance == null || !GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            foreach (Vector2Int position in HexGridManager.Instance.BoardDictionary.Keys)
            {
                EaseColor glow = RedGlow(position);
                glow.targetColor = WithAlpha(glow.targetColor, 0f);
            }
        }

        /// <summary>Shows particles on every tile the player can walk to with the steps they have left.</summary>
        public void ShowMovableTiles(PlayingState state)
        {
            if (!GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            bool canWalk = !state.PlayerRestrictions.MovementBlocked && state.CanPlayerMove;
            foreach (KeyValuePair<Vector2Int, int> entry in state.PlayerWalkDistances(state.player.positionRowCol))
            {
                bool reachable = canWalk && entry.Value > 0 && entry.Value <= RunInfo.Instance.CurrentSteps;
                SetParticlesActive(HexGridManager.Instance.GetWorldHexObject(entry.Key).GetComponent<GOList>(), reachable);
            }
        }

        public void HideMovableTiles()
        {
            if (HexGridManager.Instance == null)
                return;

            HideStepsHere();

            foreach (Vector2Int position in HexGridManager.Instance.BoardDictionary.Keys)
            {
                if (HexGridManager.Instance._hexObjects.TryGetValue(position, out GameObject hex) && hex != null)
                    SetParticlesActive(hex.GetComponent<GOList>(), false);
            }
        }

        /// <summary>Shows how many steps walking to a tile costs, when the player can walk there.</summary>
        public void ShowStepsHere(Vector2Int position, PlayingState state)
        {
            if (state == null || !state.CanPlayerMove || state.PlayerRestrictions.MovementBlocked)
                return;

            if (!state.PlayerWalkDistances(state.player.positionRowCol).TryGetValue(position, out int steps) ||
                steps <= 0)
            {
                return;
            }

            GameObject stepsHere = GetStepsHereObject(position);
            if (stepsHere == null)
                return;

            TMP_Text text = stepsHere.GetComponent<TMP_Text>() ?? stepsHere.GetComponentInChildren<TMP_Text>(true);
            if (text != null)
                text.text = $"<sprite name=\"footsteps\">{steps}";

            stepsHere.SetActive(true);
        }

        public void HideStepsHere()
        {
            if (HexGridManager.Instance == null)
                return;

            foreach (Vector2Int position in HexGridManager.Instance.BoardDictionary.Keys)
            {
                GameObject stepsHere = GetStepsHereObject(position);
                if (stepsHere != null)
                    stepsHere.SetActive(false);
            }
        }

        private static EaseColor RedGlow(Vector2Int position)
        {
            return HexGridManager.Instance.GetWorldHexObject(position)
                .GetComponent<GOList>()
                .GetValue("RedGlow")
                .GetComponent<EaseColor>();
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, alpha);
        }

        private void SetParticlesActive(GOList list, bool active)
        {
            if (list == null || !list.HasValue("Particles"))
                return;

            GameObject particles = list.GetValue("Particles");
            if (particles == null)
                return;

            int particlesId = particles.GetInstanceID();
            if (!active)
            {
                _syncedParticleObjects.Remove(particlesId);
                particles.SetActive(false);
                return;
            }

            particles.SetActive(true);
            if (_syncedParticleObjects.Add(particlesId))
                SyncParticlesToGlobalTime(particles);
        }

        private static void SyncParticlesToGlobalTime(GameObject particles)
        {
            foreach (ParticleSystem particleSystem in particles.GetComponentsInChildren<ParticleSystem>(true))
            {
                float duration = Mathf.Max(particleSystem.main.duration, 0.01f);
                float time = Mathf.Repeat(Time.time, duration);

                particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                particleSystem.useAutoRandomSeed = false;
                particleSystem.randomSeed = 1;
                particleSystem.Simulate(time, true, true, true);
                particleSystem.Play(true);
            }
        }

        private static GameObject GetStepsHereObject(Vector2Int position)
        {
            if (HexGridManager.Instance == null ||
                !HexGridManager.Instance._hexObjects.TryGetValue(position, out GameObject hex) ||
                hex == null)
            {
                return null;
            }

            GOList list = hex.GetComponent<GOList>();
            if (list != null && list.TryGetValue("StepsHere", out GameObject registeredStepsHere))
                return registeredStepsHere;

            Transform stepsHere = hex.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(child => child.name == "StepsHere");
            return stepsHere != null ? stepsHere.gameObject : null;
        }
    }
}
