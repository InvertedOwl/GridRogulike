using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools.Tests
{
    // The Run scene loads only the effects in the FX Library, so every effect the game plays has to be in
    // it, and nothing should bring the whole FX pack back into the scene.
    public class FXLibraryTests
    {
        private const string RunScene = "Assets/Scenes/Run.unity";

        [Test]
        public void ThereIsExactlyOneFxLibrary()
        {
            Assert.AreEqual(1, AssetDatabase.FindAssets("t:" + nameof(FXLibrary)).Length,
                "The FX key picker and the Run scene expect one FX Library asset.");
        }

        [Test]
        public void EveryLibraryEffectHasAKeyAndAPrefab()
        {
            HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FXManager.FXEntry entry in Library().Effects)
            {
                Assert.IsNotNull(entry, "Empty entry in the FX Library.");
                Assert.IsFalse(string.IsNullOrWhiteSpace(entry.key), "An FX Library effect has no key.");
                Assert.IsNotNull(entry.prefab, entry.key + " has no prefab.");
                Assert.IsTrue(keys.Add(entry.key), entry.key + " is in the FX Library twice.");
            }
        }

        // Keys picked in data, through any [FXKey] field on a ScriptableObject (enemy brain attack rules).
        [Test]
        public void EveryEffectPickedInAnAssetIsInTheLibrary()
        {
            FXLibrary library = Library();
            foreach (FieldInfo field in TypeCache.GetFieldsWithAttribute<FXKeyAttribute>())
            {
                foreach (ScriptableObject asset in AssetsOfTypeOrSubtype(field.DeclaringType))
                {
                    SerializedProperty property = new SerializedObject(asset).FindProperty(field.Name);
                    string key = property?.stringValue;
                    if (!string.IsNullOrWhiteSpace(key))
                    {
                        Assert.IsTrue(library.Contains(key),
                            AssetDatabase.GetAssetPath(asset) + " plays \"" + key + "\", which isn't in the FX Library.");
                    }
                }
            }
        }

        // Keys written into game code, like the shield and move effects. Any string in a script that names
        // a prefab in the FX pack counts.
        [Test]
        public void EveryEffectNamedInCodeIsInTheLibrary()
        {
            FXLibrary library = Library();
            HashSet<string> packEffects = new HashSet<string>(
                PackPrefabPaths(library).Select(Path.GetFileNameWithoutExtension), StringComparer.OrdinalIgnoreCase);
            Regex stringLiteral = new Regex("\"([^\"\\\\\\r\\n]+)\"");

            foreach (string script in Directory.GetFiles(Path.Combine(Application.dataPath, "Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match match in stringLiteral.Matches(File.ReadAllText(script)))
                {
                    string key = match.Groups[1].Value;
                    if (packEffects.Contains(key))
                    {
                        Assert.IsTrue(library.Contains(key),
                            Path.GetFileName(script) + " plays \"" + key + "\", which isn't in the FX Library.");
                    }
                }
            }
        }

        [Test]
        public void RunSceneLoadsOnlyTheLibrarysEffects()
        {
            FXLibrary library = Library();
            HashSet<string> allowed = new HashSet<string>(
                AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(library), true));
            HashSet<string> pack = new HashSet<string>(PackPrefabPaths(library));

            List<string> extra = AssetDatabase.GetDependencies(RunScene, true)
                .Where(path => pack.Contains(path) && !allowed.Contains(path))
                .ToList();

            Assert.IsEmpty(extra, "The Run scene loads FX prefabs that aren't in the FX Library, such as " +
                                  string.Join(", ", extra.Take(5)) + ". Effects belong in the FX Library.");
        }

        private static FXLibrary Library()
        {
            string guid = AssetDatabase.FindAssets("t:" + nameof(FXLibrary)).FirstOrDefault();
            FXLibrary library = guid != null
                ? AssetDatabase.LoadAssetAtPath<FXLibrary>(AssetDatabase.GUIDToAssetPath(guid))
                : null;
            Assert.IsNotNull(library, "No FX Library asset.");
            return library;
        }

        private static IEnumerable<string> PackPrefabPaths(FXLibrary library)
        {
            return AssetDatabase.FindAssets("t:Prefab", new[] { library.PrefabFolder })
                .Select(AssetDatabase.GUIDToAssetPath);
        }

        private static IEnumerable<ScriptableObject> AssetsOfTypeOrSubtype(Type type)
        {
            if (!typeof(ScriptableObject).IsAssignableFrom(type))
                return Enumerable.Empty<ScriptableObject>();

            return TypeCache.GetTypesDerivedFrom(type).Append(type)
                .Where(candidate => !candidate.IsAbstract)
                .SelectMany(candidate => AssetDatabase.FindAssets("t:" + candidate.Name))
                .Distinct()
                .Select(found => AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(found)))
                .Where(asset => asset != null && type.IsInstanceOfType(asset));
        }
    }
}
