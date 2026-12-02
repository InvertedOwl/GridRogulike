using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The effects the game can play, each under a key. Only these load with the Run scene, so this holds
/// just the effects something actually plays, not the whole Epic Toon FX pack. The FX key picker
/// offers every prefab in the prefab folder and adds the one you pick here, so new effects arrive on
/// their own; an effect played from code by a hard-coded key needs adding here by hand.
/// </summary>
[CreateAssetMenu(menuName = "Grid Roguelike/FX Library", fileName = "FXLibrary")]
public class FXLibrary : ScriptableObject
{
    [Tooltip("Where the FX key picker finds effects to offer. Picking one adds it to this library.")]
    [SerializeField] private string prefabFolder = "Assets/Epic Toon FX/Prefabs";

    [Tooltip("How long an effect added by the picker lives before it's removed, in seconds.")]
    [SerializeField, Min(0f)] private float defaultLifetime = 2f;

    [Tooltip("Every effect the game plays. Keys are the prefab names, as the FX key picker uses.")]
    [SerializeField] private List<FXManager.FXEntry> effects = new List<FXManager.FXEntry>();

    public string PrefabFolder => prefabFolder;
    public IReadOnlyList<FXManager.FXEntry> Effects => effects;

    public bool Contains(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;

        foreach (FXManager.FXEntry entry in effects)
        {
            if (entry != null && string.Equals(entry.key, key, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

#if UNITY_EDITOR
    /// <summary>Adds an effect under this key with the default settings, unless the key is already here.</summary>
    public void Add(string key, GameObject prefab)
    {
        if (prefab == null || string.IsNullOrWhiteSpace(key) || Contains(key))
            return;

        UnityEditor.Undo.RecordObject(this, "Add " + key + " to the FX Library");
        effects.Add(new FXManager.FXEntry
        {
            key = key,
            prefab = prefab,
            lifetime = defaultLifetime,
            usePrefabRotation = true
        });
        effects.Sort((a, b) => string.Compare(a?.key, b?.key, StringComparison.OrdinalIgnoreCase));
        UnityEditor.EditorUtility.SetDirty(this);
    }

    // An effect dragged in without a key takes its prefab's name, the key the picker would give it.
    private void OnValidate()
    {
        foreach (FXManager.FXEntry entry in effects)
        {
            if (entry != null && string.IsNullOrWhiteSpace(entry.key) && entry.prefab != null)
                entry.key = entry.prefab.name;
        }
    }
#endif
}
