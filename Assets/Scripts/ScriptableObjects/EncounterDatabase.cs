using System.Collections.Generic;
using System.Linq;
using Entities.Enemies;
using UnityEngine;

namespace ScriptableObjects
{
    [CreateAssetMenu(fileName = "EncountersDatabase", menuName = "Game/Encounters Database")]
    public class EncounterDatabase : ScriptableObject
    {
        [SerializeField] private List<EncounterData> encounters = new List<EncounterData>();

        // In the order the Encounter Builder numbers them (#1 is the first).
        public IReadOnlyList<EncounterData> Encounters => encounters;

        public EncounterData GetRandomEncounter(
            float difficulty,
            EnemyType enemyType,
            RandomState random,
            HashSet<EncounterData> usedEncounters = null)
        {
            List<EncounterData> validEncounters = encounters
                .Where(e => e != null &&
                            difficulty >= e.DifficultyMin &&
                            difficulty <= e.DifficultyMax &&
                            e.EncounterType == enemyType)
                .ToList();

            // MapState warns about this with the node's details, so stay quiet here.
            if (validEncounters.Count == 0)
                return null;

            if (usedEncounters != null)
            {
                List<EncounterData> unseenEncounters = validEncounters
                    .Where(encounter => !usedEncounters.Contains(encounter))
                    .ToList();

                if (unseenEncounters.Count == 0)
                {
                    usedEncounters.Clear();
                    unseenEncounters = validEncounters;
                }

                validEncounters = unseenEncounters;
            }

            if (random == null)
                random = RunInfo.NewRandom("encounters");

            EncounterData selectedEncounter = validEncounters[random.Next(0, validEncounters.Count)];
            usedEncounters?.Add(selectedEncounter);
            return selectedEncounter;
        }
    }
}
