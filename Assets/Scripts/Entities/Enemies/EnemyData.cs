using System;
using System.Collections.Generic;
using System.Linq;
using Grid;
using Newtonsoft.Json;
using StateManager;
using UnityEngine;

namespace Entities.Enemies
{
    [Serializable]
    public class EncounterData
    {
        public float DifficultyMin; 
        public float DifficultyMax;
        public List<string> enemies;
        public List<string> environmentPassives = new List<string>();
        public EnemyType EncounterType;
        public int PerlinNoiseSeed;
        public int TurnsLeft = 5;
        // Additional victory rewards; map-node gold is supplied by PlayingState separately.
        public List<EncounterResult> rewards = new();

        // Boards this encounter can be fought on; one is picked per fight. Empty uses the default
        // hexagon board. Not saved: the save file keeps the picked board in SelectedBoard instead.
        [JsonIgnore]
        [Tooltip("Boards this encounter can use. One is picked per fight. Leave empty for the default board.")]
        public List<BoardMap> maps = new();

        // The board picked for this fight. Saved with the fight so a resumed fight gets the same board.
        // A property so Unity doesn't show or store it on the encounter asset.
        public BoardMapData SelectedBoard { get; set; }

        public EncounterData CreateRuntimeCopy(int perlinNoiseSeed)
        {
            EncounterData copy = new EncounterData
            {
                DifficultyMin = DifficultyMin,
                DifficultyMax = DifficultyMax,
                enemies = enemies != null ? new List<string>(enemies) : new List<string>(),
                environmentPassives = environmentPassives != null
                    ? new List<string>(environmentPassives)
                    : new List<string>(),
                EncounterType = EncounterType,
                PerlinNoiseSeed = perlinNoiseSeed,
                TurnsLeft = TurnsLeft,
                rewards = rewards?.Select(result => result?.Copy()).ToList() ?? new List<EncounterResult>(),
                maps = maps != null ? new List<BoardMap>(maps) : new List<BoardMap>()
            };

            // Pick the board now, not when the fight starts: the game saves a checkpoint as it
            // switches into the fight, before the fight sets anything up. The maps list isn't
            // saved, so the board has to already be chosen by then for a reload to rebuild it.
            copy.SelectedBoard = copy.PickBoard(new RandomState(perlinNoiseSeed));
            return copy;
        }

        // Picks one of this encounter's maps. Returns null when it has none.
        public BoardMapData PickBoard(RandomState random)
        {
            List<BoardMap> options = maps?.Where(map => map != null && map.data != null).ToList();
            if (options == null || options.Count == 0)
                return null;

            return options[random.Next(options.Count)].data.Copy();
        }
    }
    
    public class EnemyData : MonoBehaviour
    {
        [SerializeField]
        public List<EncounterData> enemies;

        public EncounterData GetRandomEncounter(
            float difficulty,
            EnemyType enemyType,
            RandomState random,
            HashSet<EncounterData> usedEncounters = null)
        {
            var validEncounter = enemies
                .Where(e => e != null && difficulty >= e.DifficultyMin && difficulty <= e.DifficultyMax)
                .Where(e => e.EncounterType == enemyType)
                .ToList();

            if (validEncounter.Count == 0)
            {
                Debug.LogError($"No encounter found for difficulty {difficulty} or encounter type {enemyType}");
                return null;
            }

            if (usedEncounters != null)
            {
                List<EncounterData> unseenEncounters = validEncounter
                    .Where(encounter => !usedEncounters.Contains(encounter))
                    .ToList();

                if (unseenEncounters.Count == 0)
                {
                    usedEncounters.Clear();
                    unseenEncounters = validEncounter;
                }

                validEncounter = unseenEncounters;
            }

            EncounterData selectedEncounter = validEncounter[random.Next(0, validEncounter.Count)];
            usedEncounters?.Add(selectedEncounter);
            return selectedEncounter;
        }
    }
}
