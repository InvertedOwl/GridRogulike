using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.IMGUI.Controls;
#endif

public sealed class FXKeyAttribute : PropertyAttribute
{
}

public class FXManager : MonoBehaviour
{
    [Serializable]
    public class FXEntry
    {
        public string key;
        public GameObject prefab;
        public Vector3 spawnOffset;
        [Min(0f)] public float lifetime = 2f;
        public bool usePrefabRotation = true;
        public bool parentToTarget;
    }

    public static FXManager Instance { get; private set; }

    // Only the effects the game plays, so the Run scene doesn't load the whole FX pack with it.
    [Tooltip("The effects this can play, by key. Pick effects with an FX key field and they're added there.")]
    [SerializeField] private FXLibrary library;
    [SerializeField] private int sortingOrder = 200;
    [SerializeField] private Vector3 spawnScale = new Vector3(0.5f, 0.5f, 0.5f);
    [SerializeField, Range(0f, 1f)] private float soundVolume = 1f;
    [SerializeField] private bool randomizeSoundPitch = true;
    [SerializeField] private Vector2 soundPitchRange = new Vector2(0.9f, 1.1f);
    [SerializeField] private AudioMixerGroup sfxOutputGroup;
    [SerializeField] private string sfxOutputGroupName = "SFX";
    [Tooltip("How fast every effect plays, before the animation speed setting. 1 is the effects' own speed; 0.25 plays them at a quarter speed.")]
    [SerializeField, Range(0.05f, 2f)] private float playbackSpeed = 1.2f;

    /// <summary>How fast effects play: the playback speed times the animation speed setting.</summary>
    public static float EffectSpeed =>
        (Instance != null ? Instance.playbackSpeed : 1f) * GameSettings.AnimationSpeed;

    private readonly Dictionary<string, FXEntry> _lookup =
        new Dictionary<string, FXEntry>(StringComparer.OrdinalIgnoreCase);
    private AudioMixerGroup _resolvedSfxOutputGroup;
    private bool _hasTriedResolveSfxOutputGroup;

    public IReadOnlyList<FXEntry> Effects => library != null ? library.Effects : Array.Empty<FXEntry>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Multiple FXManager instances found. Using the newest one.", this);
        }

        Instance = this;
        RebuildLookup();
    }

    private void OnValidate()
    {
        _resolvedSfxOutputGroup = null;
        _hasTriedResolveSfxOutputGroup = false;
        RebuildLookup();
    }

    public bool HasEffect(string key)
    {
        return !string.IsNullOrWhiteSpace(key) && _lookup.ContainsKey(key);
    }

    public GameObject Play(string key, Transform target)
    {
        if (target == null)
            return null;

        return Play(key, target.position, target.rotation, target);
    }

    public bool TryPlay(string key, Transform target)
    {
        return TryPlay(key, target, out _);
    }

    public bool TryPlay(string key, Transform target, out GameObject instance)
    {
        instance = null;
        if (target == null)
            return false;

        return TryPlay(key, target.position, target.rotation, target, out instance);
    }

    public GameObject Play(string key, Vector3 position)
    {
        return Play(key, position, Quaternion.identity);
    }

    public bool TryPlay(string key, Vector3 position)
    {
        return TryPlay(key, position, Quaternion.identity, null, out _);
    }

    public bool TryPlay(string key, Vector3 position, out GameObject instance)
    {
        return TryPlay(key, position, Quaternion.identity, null, out instance);
    }

    /// <summary>
    /// Plays an effect at a point and attaches it to target, so it moves along with it (like an entity
    /// sliding to its next tile).
    /// </summary>
    public bool TryPlayAttached(string key, Transform target, Vector3 position, out GameObject instance)
    {
        instance = null;
        if (target == null || !TryPlay(key, position, out instance))
            return false;

        instance.transform.SetParent(target, worldPositionStays: true);
        return true;
    }

    public GameObject Play(string key, Vector3 position, Quaternion rotation, Transform target = null)
    {
        if (!TryGetEntry(key, out FXEntry entry))
        {
            Debug.LogWarning($"FXManager could not find effect key '{key}'.", this);
            return null;
        }

        return Spawn(entry, position, rotation, target);
    }

    public bool TryPlay(
        string key,
        Vector3 position,
        Quaternion rotation,
        Transform target,
        out GameObject instance)
    {
        instance = null;
        if (!TryGetEntry(key, out FXEntry entry))
            return false;

        instance = Spawn(entry, position, rotation, target);
        return instance != null;
    }

    public GameObject PlayAtIndex(int index, Vector3 position)
    {
        IReadOnlyList<FXEntry> effects = Effects;
        if (index < 0 || index >= effects.Count)
        {
            Debug.LogWarning($"FXManager effect index {index} is out of range.", this);
            return null;
        }

        return Spawn(effects[index], position, Quaternion.identity, null);
    }

    private bool TryGetEntry(string key, out FXEntry entry)
    {
        entry = null;

        if (string.IsNullOrWhiteSpace(key))
            return false;

        if (_lookup.TryGetValue(key, out entry))
            return true;

        RebuildLookup();
        return _lookup.TryGetValue(key, out entry);
    }

    private GameObject Spawn(FXEntry entry, Vector3 position, Quaternion rotation, Transform target)
    {
        if (entry == null || entry.prefab == null)
            return null;

        Vector3 spawnPosition = position + entry.spawnOffset;
        Quaternion spawnRotation = entry.usePrefabRotation ? entry.prefab.transform.rotation : rotation;
        Transform parent = entry.parentToTarget ? target : null;

        GameObject instance = Instantiate(entry.prefab, spawnPosition, spawnRotation, parent);
        instance.name = string.IsNullOrWhiteSpace(entry.key) ? entry.prefab.name : $"FX_{entry.key}";
        instance.transform.localScale = spawnScale;
        ApplySortingOrder(instance);
        ApplyAudioSettings(instance);
        ApplyEffectSpeed(instance);

        if (entry.lifetime > 0f)
        {
            // Slower effects need longer to finish. Faster ones keep the full lifetime, so their sound
            // isn't cut off.
            Destroy(instance, entry.lifetime / Mathf.Min(1f, EffectSpeed));
        }

        return instance;
    }

    // Plays a new effect at EffectSpeed. It multiplies the prefab's own speeds, so call it once per
    // instance. Sounds keep their pitch.
    private static void ApplyEffectSpeed(GameObject instance)
    {
        float speed = EffectSpeed;
        if (Mathf.Approximately(speed, 1f))
            return;

        foreach (ParticleSystem particleSystem in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = particleSystem.main;
            main.simulationSpeed *= speed;
        }

        foreach (Animator animator in instance.GetComponentsInChildren<Animator>(true))
            animator.speed *= speed;

        foreach (EpicToonFX.ETFXLightFade lightFade in instance.GetComponentsInChildren<EpicToonFX.ETFXLightFade>(true))
            lightFade.life /= speed;
    }

    private void ApplySortingOrder(GameObject instance)
    {
        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            renderer.sortingOrder = sortingOrder;
        }
    }

    private void ApplyAudioSettings(GameObject instance)
    {
        float minPitch = Mathf.Min(soundPitchRange.x, soundPitchRange.y);
        float maxPitch = Mathf.Max(soundPitchRange.x, soundPitchRange.y);
        AudioMixerGroup outputGroup = GetSfxOutputGroup();

        foreach (AudioSource audioSource in instance.GetComponentsInChildren<AudioSource>(true))
        {
            if (outputGroup != null)
            {
                audioSource.outputAudioMixerGroup = outputGroup;
            }

            audioSource.volume *= soundVolume;

            if (randomizeSoundPitch)
            {
                audioSource.pitch *= UnityEngine.Random.Range(minPitch, maxPitch);
            }
        }
    }

    private AudioMixerGroup GetSfxOutputGroup()
    {
        if (sfxOutputGroup != null)
            return sfxOutputGroup;

        if (_hasTriedResolveSfxOutputGroup)
            return _resolvedSfxOutputGroup;

        _hasTriedResolveSfxOutputGroup = true;

        if (string.IsNullOrWhiteSpace(sfxOutputGroupName))
            return null;

        foreach (AudioMixerGroup group in Resources.FindObjectsOfTypeAll<AudioMixerGroup>())
        {
            if (group != null &&
                string.Equals(group.name, sfxOutputGroupName, StringComparison.OrdinalIgnoreCase))
            {
                _resolvedSfxOutputGroup = group;
                return _resolvedSfxOutputGroup;
            }
        }

        return null;
    }

    private void RebuildLookup()
    {
        _lookup.Clear();

        foreach (FXEntry entry in Effects)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.key) || entry.prefab == null)
                continue;

            if (!_lookup.ContainsKey(entry.key))
            {
                _lookup.Add(entry.key, entry);
            }
        }
    }
}

#if UNITY_EDITOR
// Picks an effect key: one the FX Library already has, or any prefab in its prefab folder. Picking one
// that isn't in the library yet adds it there, so the game can play it.
[CustomPropertyDrawer(typeof(FXKeyAttribute))]
public sealed class FXKeyDrawer : PropertyDrawer
{
    private const string NoneLabel = "None";

    private static FXLibrary _library;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.PropertyField(position, property, label);
            return;
        }

        EditorGUI.BeginProperty(position, label, property);
        Rect buttonRect = EditorGUI.PrefixLabel(position, label);
        string currentKey = property.stringValue;
        FXLibrary library = FindLibrary();

        GUIContent button = new GUIContent(string.IsNullOrWhiteSpace(currentKey) ? NoneLabel : currentKey);
        if (!string.IsNullOrWhiteSpace(currentKey) && library != null && !library.Contains(currentKey))
        {
            button.text = currentKey + " (not in the FX Library)";
            button.tooltip = "The game can't play this until it's in the FX Library. Pick it again to add it.";
        }

        if (EditorGUI.DropdownButton(buttonRect, button, FocusType.Keyboard))
        {
            UnityEngine.Object[] targets = property.serializedObject.targetObjects;
            string propertyPath = property.propertyPath;
            FXKeyDropdown dropdown = new FXKeyDropdown(
                new AdvancedDropdownState(),
                library,
                choice => ApplySelection(targets, propertyPath, library, choice));
            dropdown.Show(buttonRect);
        }

        EditorGUI.EndProperty();
    }

    private static FXLibrary FindLibrary()
    {
        if (_library != null)
            return _library;

        foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(FXLibrary)))
        {
            _library = AssetDatabase.LoadAssetAtPath<FXLibrary>(AssetDatabase.GUIDToAssetPath(guid));
            if (_library != null)
                break;
        }

        return _library;
    }

    private static void ApplySelection(UnityEngine.Object[] targets, string propertyPath, FXLibrary library, FXChoice choice)
    {
        if (library != null && choice.PrefabPath != null)
            library.Add(choice.Key, AssetDatabase.LoadAssetAtPath<GameObject>(choice.PrefabPath));

        foreach (UnityEngine.Object target in targets)
        {
            if (target == null)
                continue;

            SerializedObject serializedTarget = new SerializedObject(target);
            SerializedProperty targetProperty = serializedTarget.FindProperty(propertyPath);
            if (targetProperty == null)
                continue;

            Undo.RecordObject(target, $"Select {targetProperty.displayName}");
            targetProperty.stringValue = choice.Key;
            serializedTarget.ApplyModifiedProperties();
            EditorUtility.SetDirty(target);
        }
    }

    private sealed class FXChoice
    {
        public string Key;
        public string PrefabPath; // set when picking it means adding it to the library
    }

    private sealed class FXKeyDropdown : AdvancedDropdown
    {
        private readonly FXLibrary library;
        private readonly Action<FXChoice> onSelected;

        public FXKeyDropdown(AdvancedDropdownState state, FXLibrary library, Action<FXChoice> onSelected) : base(state)
        {
            this.library = library;
            this.onSelected = onSelected;
            minimumSize = new Vector2(280f, 360f);
        }

        protected override AdvancedDropdownItem BuildRoot()
        {
            AdvancedDropdownItem root = new AdvancedDropdownItem("Effects");
            root.AddChild(new FXKeyDropdownItem(NoneLabel, new FXChoice { Key = string.Empty }));

            if (library == null)
            {
                root.AddChild(new AdvancedDropdownItem("No FX Library asset found") { enabled = false });
                return root;
            }

            // What the game already plays.
            List<string> keys = new List<string>();
            foreach (FXManager.FXEntry entry in library.Effects)
            {
                if (entry != null && !string.IsNullOrWhiteSpace(entry.key) && !keys.Contains(entry.key))
                    keys.Add(entry.key);
            }

            keys.Sort(StringComparer.OrdinalIgnoreCase);
            root.AddSeparator();
            foreach (string key in keys)
                root.AddChild(new FXKeyDropdownItem(key, new FXChoice { Key = key }));

            // Everything in the pack, in its folders. Picking one adds it to the library.
            string folder = library.PrefabFolder?.Replace("\\", "/").TrimEnd('/');
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
                return root;

            AdvancedDropdownItem pack = new AdvancedDropdownItem("All effects (adds the one you pick)");
            Dictionary<string, AdvancedDropdownItem> folders = new Dictionary<string, AdvancedDropdownItem>();
            List<string> paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
                paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            paths.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (string path in paths)
            {
                string[] parts = path.Substring(folder.Length + 1).Split('/');
                AdvancedDropdownItem parent = pack;
                string folderKey = "";
                for (int i = 0; i < parts.Length - 1; i++)
                {
                    folderKey += parts[i] + "/";
                    if (!folders.TryGetValue(folderKey, out AdvancedDropdownItem child))
                    {
                        child = new AdvancedDropdownItem(parts[i]);
                        parent.AddChild(child);
                        folders[folderKey] = child;
                    }

                    parent = child;
                }

                string key = System.IO.Path.GetFileNameWithoutExtension(path);
                parent.AddChild(new FXKeyDropdownItem(key, new FXChoice
                {
                    Key = key,
                    PrefabPath = library.Contains(key) ? null : path
                }));
            }

            root.AddSeparator();
            root.AddChild(pack);
            return root;
        }

        protected override void ItemSelected(AdvancedDropdownItem item)
        {
            if (item is FXKeyDropdownItem fxItem)
                onSelected?.Invoke(fxItem.Choice);
        }
    }

    private sealed class FXKeyDropdownItem : AdvancedDropdownItem
    {
        public FXChoice Choice { get; }

        public FXKeyDropdownItem(string name, FXChoice choice) : base(name)
        {
            Choice = choice;
        }
    }
}
#endif
