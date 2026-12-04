using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Entities.Enemies;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Target selector dropdown. The tile selectors (Random Empty Tile ...) only show on fields marked
    // [AllowTileTargets], since other rules need an entity. A tile selector already set on a field that
    // can't use it stays visible and is marked, so it isn't silently changed.
    [CustomPropertyDrawer(typeof(EnemyBrainTargetSelector))]
    public sealed class EnemyBrainTargetSelectorDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.Enum)
            {
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            bool allowTiles = fieldInfo != null && fieldInfo.GetCustomAttribute<AllowTileTargetsAttribute>() != null;
            EnemyBrainTargetSelector current = (EnemyBrainTargetSelector)property.intValue;

            List<EnemyBrainTargetSelector> choices = Enum.GetValues(typeof(EnemyBrainTargetSelector))
                .Cast<EnemyBrainTargetSelector>()
                .Where(selector => allowTiles || !EnemyBrainTargeting.IsTileSelector(selector) || selector == current)
                .ToList();
            GUIContent[] labels = choices
                .Select(selector => new GUIContent(LabelFor(selector, allowTiles)))
                .ToArray();

            EditorGUI.BeginProperty(position, label, property);
            EditorGUI.BeginChangeCheck();
            int picked = EditorGUI.Popup(position, label, choices.IndexOf(current), labels);
            if (EditorGUI.EndChangeCheck() && picked >= 0 && picked < choices.Count)
                property.intValue = (int)choices[picked];

            EditorGUI.EndProperty();
        }

        private static string LabelFor(EnemyBrainTargetSelector selector, bool allowTiles)
        {
            string label = ObjectNames.NicifyVariableName(selector.ToString());
            return !allowTiles && EnemyBrainTargeting.IsTileSelector(selector)
                ? label + " (not supported here)"
                : label;
        }
    }
}
