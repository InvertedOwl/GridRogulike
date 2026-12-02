using System.Collections.Generic;
using System.Linq;
using Entities;
using Entities.Enemies;
using NUnit.Framework;
using ScriptableObjects;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GridRoguelike.EditorTools.Tests
{
    // Every enemy spawns from the one base prefab with an Enemies Database entry applied. These build each
    // entry the way the game does and check the prefab came out as that enemy.
    public class EnemyRigTests
    {
        private Scene _scene;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(_scene);
        }

        [Test]
        public void DatabaseHasABaseEnemyPrefab()
        {
            foreach (EnemiesData database in Databases())
                Assert.IsNotNull(database.BaseEnemyPrefab, database.name + " has no base enemy prefab.");
        }

        [Test]
        public void EveryEntryBuildsItsEnemyFromTheBasePrefab()
        {
            foreach (EnemiesData database in Databases())
            {
                foreach (EnemiesData.EnemyEntry entry in Entries(database))
                {
                    EnemyRig rig = Spawn(database);
                    rig.Apply(entry);
                    string who = database.name + " / " + entry.enemyName;

                    Assert.AreEqual(entry.maxHealth, rig.Entity.initialHealth, who + ": max health");
                    Assert.AreEqual(entry.maxHealth, rig.Entity.Health, who + ": starting health");
                    Assert.AreEqual(entry.EntityType, rig.Entity.entityType, who + ": side");

                    bool thinks = entry.side == EnemiesData.Side.Enemy && entry.brain != null;
                    Assert.AreEqual(thinks, rig.Entity.behavior != null, who + ": acts only with a brain");
                    if (thinks)
                        Assert.AreSame(entry.brain, ((EnemyBrainBehavior)rig.Entity.behavior).BrainData, who + ": brain");

                    Assert.AreEqual(entry.characterOffset, rig.Display.localPosition, who + ": character offset");

                    if (entry.skeleton != null)
                    {
                        Assert.IsTrue(rig.Character.gameObject.activeSelf, who + ": Spine character shown");
                        Assert.AreSame(entry.skeleton, rig.Character.skeletonDataAsset, who + ": skeleton");
                        Assert.IsTrue(rig.Character.IsValid, who + ": Spine character built");
                        Assert.AreSame(rig.Character, rig.Entity.skeletonAnimation, who + ": entity animates it");
                        Assert.IsFalse(rig.Sprite.enabled, who + ": sprite hidden behind the Spine character");
                    }
                    else
                    {
                        Assert.IsFalse(rig.Character.gameObject.activeSelf, who + ": no Spine character");
                        Assert.IsNull(rig.Entity.skeletonAnimation, who + ": nothing to animate");
                        Assert.AreEqual(entry.sprite != null, rig.Sprite.enabled, who + ": sprite shown");
                    }
                }
            }
        }

        [Test]
        public void EveryEnemyInAnEncounterIsInTheDatabase()
        {
            HashSet<string> known = new HashSet<string>(Databases().SelectMany(Entries).Select(entry => entry.enemyName));
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(EncounterDatabase)))
            {
                EncounterDatabase encounters = AssetDatabase.LoadAssetAtPath<EncounterDatabase>(AssetDatabase.GUIDToAssetPath(guid));
                SerializedProperty list = new SerializedObject(encounters).FindProperty("encounters");
                for (int i = 0; i < list.arraySize; i++)
                {
                    SerializedProperty enemies = list.GetArrayElementAtIndex(i).FindPropertyRelative("enemies");
                    for (int j = 0; j < enemies.arraySize; j++)
                    {
                        string name = enemies.GetArrayElementAtIndex(j).stringValue;
                        Assert.IsTrue(known.Contains(name), encounters.name + " encounter " + i + " uses unknown enemy \"" + name + "\".");
                    }
                }
            }
        }

        private EnemyRig Spawn(EnemiesData database)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(database.BaseEnemyPrefab.gameObject, _scene);
            return instance.GetComponent<EnemyRig>();
        }

        private static IEnumerable<EnemiesData> Databases()
        {
            return AssetDatabase.FindAssets("t:" + nameof(EnemiesData))
                .Select(guid => AssetDatabase.LoadAssetAtPath<EnemiesData>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(database => database != null);
        }

        private static IEnumerable<EnemiesData.EnemyEntry> Entries(EnemiesData database)
        {
            SerializedProperty list = new SerializedObject(database).FindProperty("enemies");
            for (int i = 0; i < list.arraySize; i++)
                yield return (EnemiesData.EnemyEntry)list.GetArrayElementAtIndex(i).boxedValue;
        }
    }
}
