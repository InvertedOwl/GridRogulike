using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Entities.Enemies;
using ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    internal enum BrainNodeCategory
    {
        Attack,
        Move,
        Utility,
        OtherRule,
        Condition
    }

    // One kind of rule or condition the brain editor can add: its class, the name it shows under,
    // and which group it belongs to.
    internal sealed class BrainNodeKind
    {
        public Type Type;
        public string DisplayName;
        public BrainNodeCategory Category;
    }

    // An enemy that runs a brain, with enough to name it and draw it.
    internal sealed class BrainUser
    {
        public string Name;
        public EnemiesData.EnemyEntry Entry;
        public EnemiesData Database;

        public EnemyRig Prefab => Database != null ? Database.BaseEnemyPrefab : null;
    }

    // What the brain editor can offer: every rule and condition class, the assets made from them,
    // every brain, and which enemies run each brain.
    internal static class EnemyBrainCatalog
    {
        private static List<BrainNodeKind> _kinds;

        public static IReadOnlyList<BrainNodeKind> Kinds => _kinds ??= BuildKinds();

        private static List<BrainNodeKind> BuildKinds()
        {
            List<BrainNodeKind> kinds = new List<BrainNodeKind>();
            IEnumerable<Type> types = TypeCache.GetTypesDerivedFrom<EnemyBrainRule>()
                .Concat(TypeCache.GetTypesDerivedFrom<EnemyBrainCondition>());

            foreach (Type type in types)
            {
                if (type.IsAbstract || type.IsGenericTypeDefinition)
                    continue;

                kinds.Add(new BrainNodeKind
                {
                    Type = type,
                    DisplayName = DisplayNameOf(type),
                    Category = CategoryOf(type)
                });
            }

            return kinds.OrderBy(kind => kind.Category).ThenBy(kind => kind.DisplayName).ToList();
        }

        // The last part of the class's Create menu path ("Melee Attack"), or its class name without
        // the Rule/Condition suffix.
        public static string DisplayNameOf(Type type)
        {
            if (type == null)
                return "";

            CreateAssetMenuAttribute menu = type.GetCustomAttribute<CreateAssetMenuAttribute>();
            if (menu != null && !string.IsNullOrEmpty(menu.menuName))
            {
                int slash = menu.menuName.LastIndexOf('/');
                return slash >= 0 ? menu.menuName.Substring(slash + 1) : menu.menuName;
            }

            string name = type.Name;
            foreach (string suffix in new[] { "Rule", "Condition" })
            {
                if (name.EndsWith(suffix) && name.Length > suffix.Length)
                {
                    name = name.Substring(0, name.Length - suffix.Length);
                    break;
                }
            }

            return ObjectNames.NicifyVariableName(name);
        }

        public static BrainNodeCategory CategoryOf(Type type)
        {
            if (type == null)
                return BrainNodeCategory.OtherRule;
            if (typeof(EnemyBrainCondition).IsAssignableFrom(type))
                return BrainNodeCategory.Condition;
            if (typeof(EnemyBrainAttackRule).IsAssignableFrom(type))
                return BrainNodeCategory.Attack;
            if (typeof(EnemyBrainMoveRule).IsAssignableFrom(type))
                return BrainNodeCategory.Move;
            if (typeof(EnemyBrainUtilityRule).IsAssignableFrom(type))
                return BrainNodeCategory.Utility;
            return BrainNodeCategory.OtherRule;
        }

        public static string CategoryLabel(BrainNodeCategory category)
        {
            switch (category)
            {
                case BrainNodeCategory.Attack: return "Attack";
                case BrainNodeCategory.Move: return "Move";
                case BrainNodeCategory.Utility: return "Utility";
                case BrainNodeCategory.Condition: return "Condition";
                default: return "Other";
            }
        }

        public static Color CategoryColor(BrainNodeCategory category)
        {
            switch (category)
            {
                case BrainNodeCategory.Attack: return new Color32(158, 63, 77, 255);
                case BrainNodeCategory.Move: return new Color32(64, 106, 168, 255);
                case BrainNodeCategory.Utility: return new Color32(72, 128, 64, 255);
                case BrainNodeCategory.Condition: return new Color32(156, 117, 43, 255);
                default: return new Color32(120, 80, 110, 255);
            }
        }

        // Every rule a brain can pick, each once: attacks first, then moves, utility and the rest,
        // keeping the brain's order within each.
        public static List<EnemyBrainRule> RulesIn(EnemyBrainData brain)
        {
            if (brain == null || brain.nodes == null)
                return new List<EnemyBrainRule>();

            return brain.nodes
                .Where(node => node != null && node.type == EnemyBrainNodeType.Rule && node.rule != null)
                .Select(node => node.rule)
                .Distinct()
                .OrderBy(rule => CategoryOf(rule.GetType()))
                .ToList();
        }

        // A rule asset's name as words, without a trailing "Rule": HeavyWideAttack becomes "Heavy Wide Attack".
        public static string RuleLabel(EnemyBrainRule rule)
        {
            if (rule == null)
                return "";

            string label = ObjectNames.NicifyVariableName(rule.name);
            return label.EndsWith(" Rule") && label.Length > 5 ? label.Substring(0, label.Length - 5) : label;
        }

        // ---------- Assets ----------

        public static List<EnemyBrainData> FindBrains()
        {
            return FindAssets<EnemyBrainData>(typeof(EnemyBrainData))
                .OrderBy(brain => brain.name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // Every rule or condition asset, found per concrete class since the base classes are abstract.
        public static List<ScriptableObject> FindNodeAssets(bool conditions)
        {
            return Kinds
                .Where(kind => (kind.Category == BrainNodeCategory.Condition) == conditions)
                .SelectMany(kind => FindAssets<ScriptableObject>(kind.Type))
                .Distinct()
                .OrderBy(asset => asset.name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static IEnumerable<T> FindAssets<T>(Type type) where T : UnityEngine.Object
        {
            foreach (string guid in AssetDatabase.FindAssets("t:" + type.Name))
            {
                T asset = AssetDatabase.LoadAssetAtPath(AssetDatabase.GUIDToAssetPath(guid), type) as T;
                if (asset != null)
                    yield return asset;
            }
        }

        public static List<EnemiesData> FindEnemyDatabases()
        {
            return FindAssets<EnemiesData>(typeof(EnemiesData)).ToList();
        }

        // The enemies that run each brain, from the enemies databases (all of them when none are given).
        public static Dictionary<EnemyBrainData, List<BrainUser>> FindBrainUsers(IEnumerable<EnemiesData> databases = null)
        {
            Dictionary<EnemyBrainData, List<BrainUser>> users = new Dictionary<EnemyBrainData, List<BrainUser>>();
            foreach (EnemiesData database in databases ?? FindEnemyDatabases())
            {
                SerializedProperty entries = database != null ? new SerializedObject(database).FindProperty("enemies") : null;
                if (entries == null)
                    continue;

                for (int i = 0; i < entries.arraySize; i++)
                {
                    if (entries.GetArrayElementAtIndex(i).boxedValue is not EnemiesData.EnemyEntry entry || entry.brain == null)
                        continue;

                    if (!users.TryGetValue(entry.brain, out List<BrainUser> list))
                        users[entry.brain] = list = new List<BrainUser>();
                    if (list.All(user => user.Name != entry.enemyName))
                        list.Add(new BrainUser { Name = entry.enemyName, Entry = entry, Database = database });
                }
            }

            return users;
        }

        public static string FolderOf(UnityEngine.Object asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            int slash = path.LastIndexOf('/');
            return slash > 0 ? path.Substring(0, slash) : "Assets";
        }

        // Makes a new rule or condition asset of the given class in the brain's folder.
        public static ScriptableObject CreateNodeAsset(Type type, EnemyBrainData brain)
        {
            ScriptableObject asset = ScriptableObject.CreateInstance(type);
            string path = AssetDatabase.GenerateUniqueAssetPath(FolderOf(brain) + "/" + type.Name + ".asset");
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        // Copies a rule or condition asset into the brain's folder, so the brain can change it alone.
        public static ScriptableObject CopyNodeAsset(ScriptableObject asset, EnemyBrainData brain)
        {
            string target = AssetDatabase.GenerateUniqueAssetPath(FolderOf(brain) + "/" + asset.name + ".asset");
            return AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(asset), target)
                ? AssetDatabase.LoadAssetAtPath<ScriptableObject>(target)
                : null;
        }
    }
}
