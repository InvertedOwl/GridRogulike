using System;
using System.Linq;
using Cards.CardStatuses;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Picks a card status key from the ones the game defines. A key that no longer exists stays
    // selected and is marked, so it isn't silently replaced.
    [CustomPropertyDrawer(typeof(CardStatusKeyAttribute))]
    public sealed class CardStatusKeyDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.String)
            {
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            string[] keys = CardStatusDatabase.StatusKeys.ToArray();
            string current = property.stringValue;
            int index = Array.IndexOf(keys, current);

            string[] options = index >= 0
                ? keys
                : keys.Prepend(string.IsNullOrEmpty(current) ? "(none)" : current + " (missing)").ToArray();
            int shown = index >= 0 ? index : 0;

            EditorGUI.BeginProperty(position, label, property);
            EditorGUI.BeginChangeCheck();
            int picked = EditorGUI.Popup(position, label.text, shown, options);
            if (EditorGUI.EndChangeCheck())
            {
                int keyIndex = index >= 0 ? picked : picked - 1;
                if (keyIndex >= 0 && keyIndex < keys.Length)
                    property.stringValue = keys[keyIndex];
            }

            EditorGUI.EndProperty();
        }
    }
}
