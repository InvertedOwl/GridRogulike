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

        // Enemy names whose prefab runs each brain, from the enemies database.
        public static Dictionary<EnemyBrainData, List<string>> FindBrainUsers()
        {
            Dictionary<EnemyBrainData, List<string>> users = new Dictionary<EnemyBrainData, List<string>>();
            foreach (EnemiesData database in FindAssets<EnemiesData>(typeof(EnemiesData)))
            {
                SerializedProperty entries = new SerializedObject(database).FindProperty("enemies");
                if (entries == null)
                    continue;

                for (int i = 0; i < entries.arraySize; i++)
                {
                    SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                    string name = entry.FindPropertyRelative("enemyName").stringValue;
                    if (entry.FindPropertyRelative("enemyPrefab").objectReferenceValue is not GameObject prefab)
                        continue;

                    EnemyBrainData brain = FindBrainOn(prefab);
                    if (brain == null)
                        continue;

                    if (!users.TryGetValue(brain, out List<string> names))
                        users[brain] = names = new List<string>();
                    if (!names.Contains(name))
                        names.Add(name);
                }
            }

            return users;
        }

        public static EnemyBrainData FindBrainOn(GameObject prefab)
        {
            if (prefab == null)
                return null;

            foreach (EnemyBrainBehavior behavior in prefab.GetComponentsInChildren<EnemyBrainBehavior>(true))
            {
                if (new SerializedObject(behavior).FindProperty("brainData")?.objectReferenceValue is EnemyBrainData brain)
                    return brain;
            }

            return null;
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
