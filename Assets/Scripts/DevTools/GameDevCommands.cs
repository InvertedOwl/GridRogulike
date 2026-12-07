using System.Collections.Generic;
using System.Linq;
using Cards;
using Cards.CardList;
using Entities;
using Entities.Enemies;
using StateManager;
using UnityEngine;

namespace DevTools
{
    // Starter developer console commands. To add one, write a static method with [DevCommand] anywhere in
    // the game scripts; it's found automatically. Mark an argument [DevSuggest("name")] to autocomplete it
    // from a [DevSuggestions("name")] method.
    public static class GameDevCommands
    {
        // ---------- Console ----------

        [DevCommand("help", "List commands, or show how to use one")]
        private static string Help([DevSuggest("commands")] string command = "")
        {
            if (!string.IsNullOrWhiteSpace(command))
            {
                if (!DevCommandRegistry.TryGetCommand(command, out DevCommand found))
                    throw new DevCommandException($"Unknown command '{command}'.");

                return found.Usage + "    <color=#8a93a6>" + found.Description + "</color>";
            }

            foreach (DevCommand each in DevCommandRegistry.Commands)
                DevConsole.Print(each.Usage + "    <color=#8a93a6>" + each.Description + "</color>");

            return "";
        }

        [DevSuggestions("commands")]
        private static IEnumerable<DevSuggestion> CommandSuggestions()
        {
            return DevCommandRegistry.Commands.Select(command => new DevSuggestion(command.Name, command.Description));
        }

        [DevCommand("clear", "Clear the console")]
        private static void Clear()
        {
            DevConsole.ClearOutput();
        }

        [DevCommand("unityconsole", "Toggle Unity's own development console, which pops up when something logs an error (builds only)")]
        private static string ToggleUnityConsole()
        {
            if (Application.isEditor)
                return "Unity's development console is only in builds. In the editor, errors go to the Console window.";

            bool enabled = !Debug.developerConsoleEnabled;
            Debug.developerConsoleEnabled = enabled;
            Debug.developerConsoleVisible = enabled;
            return enabled
                ? "Unity's development console is on. It pops up when something logs an error."
                : "Unity's development console is off.";
        }

        // ---------- Cards ----------

        [DevCommand("givecard", "Add a card to your deck, and to your hand during a fight")]
        private static string GiveCard([DevSuggest("cards")] string card, int count = 1)
        {
            if (Deck.Instance == null)
                throw new DevCommandException("There's no deck yet. Start a run first.");

            string id = ResolveCardId(card);
            count = Mathf.Clamp(count, 1, 20);
            bool inFight = TryGetFight(out _);

            for (int i = 0; i < count; i++)
            {
                Card newCard = CardDefinitionRegistry.CreateCard(id);
                if (inFight)
                    Deck.Instance.Hand.Add(Deck.Instance.CreateCard(newCard));
                else
                    Deck.Instance.Cards.Add(newCard);
            }

            if (inFight)
                Deck.Instance.PositionHandCards(0);

            string copies = count == 1 ? id : $"{count}x {id}";
            return inFight ? $"Added {copies} to your deck and hand." : $"Added {copies} to your deck.";
        }

        public enum StarterDeck
        {
            Starting,
            Developer,
            All
        }

        [DevCommand("deck", "Replace your deck with a starting deck: starting, developer or all (one of every card)")]
        private static string ReplaceDeck(StarterDeck deck)
        {
            if (Deck.Instance == null)
                throw new DevCommandException("There's no deck yet. Start a run first.");

            StartingDecks source = deck switch
            {
                StarterDeck.Developer => StartingDecks.developer,
                StarterDeck.All => StartingDecks.allCards,
                _ => StartingDecks.basic
            };

            List<Card> cards = CardData.GetStarter(source);
            if (cards.Count == 0)
                throw new DevCommandException($"The {deck} deck has no cards.");

            Deck.Instance.ReplaceCards(cards);

            bool drewHand = TryGetFight(out PlayingState fight) && fight.IsPlayerTurnActive();
            if (drewHand)
                Deck.Instance.DrawHand();

            return $"Your deck is now the {deck} deck ({cards.Count} cards)" +
                   (drewHand ? " and you drew a new hand." : ".");
        }

        [DevSuggestions("cards")]
        private static IEnumerable<DevSuggestion> CardSuggestions()
        {
            return CardDefinitionRegistry.Definitions.Values
                .OrderBy(definition => definition.Id)
                .Select(definition => new DevSuggestion(definition.Id, definition.Rarity.ToString()));
        }

        // Exact id first (ignoring case and spaces), then the only id starting with what was typed.
        private static string ResolveCardId(string typed)
        {
            string wanted = DevCommandRegistry.Normalize(typed);
            List<string> ids = CardDefinitionRegistry.AllIds.ToList();

            string exact = ids.FirstOrDefault(id => DevCommandRegistry.Normalize(id) == wanted);
            if (exact != null)
                return exact;

            List<string> matches = ids.Where(id => DevCommandRegistry.Normalize(id).StartsWith(wanted)).ToList();
            if (matches.Count == 1)
                return matches[0];

            if (matches.Count > 1)
                throw new DevCommandException($"'{typed}' could be {string.Join(", ", matches.Take(5))}.");

            throw new DevCommandException($"No card called '{typed}'. Press Tab after givecard to see cards.");
        }

        // ---------- Encounters ----------

        [DevCommand("encounter", "Start a fight by its number in the Encounter Builder")]
        private static string Encounter([DevSuggest("encounters")] int number)
        {
            GameStateManager manager = GameStateManager.Instance;
            if (manager == null)
                throw new DevCommandException("Start a run first (the Run scene).");

            IReadOnlyList<EncounterData> encounters = GetEncounters();
            if (encounters.Count == 0)
                throw new DevCommandException("No encounters found. MapState needs an Encounter Database.");
            if (number < 1 || number > encounters.Count)
                throw new DevCommandException($"Pick an encounter from 1 to {encounters.Count}.");

            EncounterData encounter = encounters[number - 1];
            PlayingState.encounterData = encounter.CreateRuntimeCopy(Random.Range(0, int.MaxValue));

            // Leaving a fight early: stop its enemy turns and other routines before it starts over.
            if (manager.IsCurrent<PlayingState>())
                manager.GetCurrent<PlayingState>().StopAllCoroutines();

            manager.Change(typeof(PlayingState));
            return $"Started encounter #{number} ({Describe(encounter)}).";
        }

        [DevSuggestions("encounters")]
        private static IEnumerable<DevSuggestion> EncounterSuggestions()
        {
            IReadOnlyList<EncounterData> encounters = GetEncounters();
            for (int i = 0; i < encounters.Count; i++)
                yield return new DevSuggestion((i + 1).ToString(), Describe(encounters[i]));
        }

        private static IReadOnlyList<EncounterData> GetEncounters()
        {
            MapState map = GameStateManager.Instance != null ? GameStateManager.Instance.GetState<MapState>() : null;
            if (map == null)
                return new List<EncounterData>();

            if (map.encounterDatabase != null)
                return map.encounterDatabase.Encounters;

            EnemyData fallback = map.GetComponent<EnemyData>();
            return fallback != null && fallback.enemies != null ? fallback.enemies : new List<EncounterData>();
        }

        private static string Describe(EncounterData encounter)
        {
            if (encounter == null)
                return "empty";

            string enemies = encounter.enemies != null && encounter.enemies.Count > 0
                ? string.Join(", ", encounter.enemies)
                : "no enemies";
            return $"{encounter.EncounterType}: {enemies}";
        }

        [DevCommand("win", "Defeat every enemy in the current fight")]
        private static string Win()
        {
            if (!TryGetFight(out PlayingState fight))
                throw new DevCommandException("You're not in a fight.");

            int defeated = 0;
            foreach (AbstractEntity entity in fight.GetEntities().ToList())
            {
                if (entity == null || entity.entityType != EntityType.Enemy || entity.Health <= 0)
                    continue;

                entity.Damage(999999, triggerDamageReceivedStatuses: false);
                defeated++;
            }

            fight.CaptureFinish();
            return $"Defeated {defeated} enemies.";
        }

        // ---------- Resources ----------

        [DevCommand("hp", "Set your health (raises max health if needed)")]
        private static string Hp(int amount)
        {
            Player player = Player.Instance;
            if (player == null)
                throw new DevCommandException("There's no player yet. Start a run first.");

            amount = Mathf.Max(1, amount);
            if (amount > player.initialHealth)
                player.initialHealth = amount;

            player.Health = amount;
            return $"Health is {player.Health}/{player.initialHealth}.";
        }

        [DevCommand("money", "Set your money")]
        private static string Money(int amount)
        {
            RequireRun().Money = Mathf.Max(0, amount);
            return $"Money is {RunInfo.Instance.Money}.";
        }

        [DevCommand("energy", "Set your energy this turn")]
        private static string Energy(int amount)
        {
            RequireRun().CurrentEnergy = Mathf.Max(0, amount);
            return $"Energy is {RunInfo.Instance.CurrentEnergy}.";
        }

        [DevCommand("steps", "Set your movement steps this turn")]
        private static string Steps(int amount)
        {
            RequireRun().CurrentSteps = Mathf.Max(0, amount);
            return $"Steps are {RunInfo.Instance.CurrentSteps}.";
        }

        // ---------- Developer mode ----------

        [DevCommand("devmode", "Toggle developer mode: runs start with the developer deck, lots of health and money, and lots of steps each turn")]
        private static string ToggleDeveloperMode()
        {
            DeveloperMode.Enabled = !DeveloperMode.Enabled;

            if (DeveloperMode.Enabled)
            {
                return "Developer mode is on. From your next run you start with the developer deck, " +
                       $"{DeveloperMode.StartingPlayerHealth} health and {DeveloperMode.StartingMoney} money, and from your next " +
                       $"turn you get {DeveloperMode.StepsPerTurn} steps a turn. Use deck, hp and money to change this run now.";
            }

            return "Developer mode is off. Your next run starts normally, and steps go back to normal from your next turn.";
        }

        // ---------- Helpers ----------

        private static RunInfo RequireRun()
        {
            if (RunInfo.Instance == null)
                throw new DevCommandException("There's no run yet. Start a run first.");

            return RunInfo.Instance;
        }

        private static bool TryGetFight(out PlayingState fight)
        {
            fight = GameStateManager.Instance != null && GameStateManager.Instance.IsCurrent<PlayingState>()
                ? GameStateManager.Instance.GetCurrent<PlayingState>()
                : null;
            return fight != null;
        }
    }
}
