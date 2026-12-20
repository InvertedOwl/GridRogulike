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
        [Tooltip("What this encounter is called, like \"Sniper Nest\". Shown in the encounter editors.")]
        public string encounterName;
        public float DifficultyMin;
        public float DifficultyMax;
        public List<string> enemies;
        public List<string> environmentPassives = new List<string>();
        public EnemyType EncounterType;
        [Tooltip("Starting combats are what the run's first fight picks from, and later fights leave them out. " +
                 "Either side falls back to the other when it has nothing of the type it needs.")]
        public bool startingCombat;
        public int PerlinNoiseSeed;
        [Tooltip("Enemies that join partway through the fight. Once the last of them arrive, the list starts over, " +
                 "for as long as the fight lasts. The fight is still won once every enemy on the board is down.")]
        public List<TimedSpawn> timedSpawns = new();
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
                encounterName = encounterName,
                startingCombat = startingCombat,
                DifficultyMin = DifficultyMin,
                DifficultyMax = DifficultyMax,
                enemies = enemies != null ? new List<string>(enemies) : new List<string>(),
                environmentPassives = environmentPassives != null
                    ? new List<string>(environmentPassives)
                    : new List<string>(),
                EncounterType = EncounterType,
                PerlinNoiseSeed = perlinNoiseSeed,
                timedSpawns = timedSpawns?.Where(spawn => spawn != null).Select(spawn => spawn.Copy()).ToList()
                              ?? new List<TimedSpawn>(),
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

            // MapState warns about this with the node's details, so stay quiet here.
            if (validEncounter.Count == 0)
                return null;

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
