using UnityEditor;
using UnityEngine;

namespace SketchLand
{
    // Keep these fields inline. Expanding the default foldout repeatedly crashed
    // the macOS Editor while it was rebuilding native cursor rectangles.
    [CustomPropertyDrawer(typeof(LiquidSettings))]
    public sealed class LiquidSettingsDrawer : PropertyDrawer
    {
        private static readonly string[] Fields =
        {
            nameof(LiquidSettings.TickInterval),
            nameof(LiquidSettings.UpdatesPerTick),
            nameof(LiquidSettings.Water),
            nameof(LiquidSettings.Lava),
            nameof(LiquidSettings.Stone)
        };

        private static float RowHeight => EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUIUtility.singleLineHeight + Fields.Length * RowHeight;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            position.height = EditorGUIUtility.singleLineHeight;
            EditorGUI.LabelField(position, label, EditorStyles.boldLabel);
            foreach (string field in Fields)
            {
                position.y += RowHeight;
                EditorGUI.PropertyField(position, property.FindPropertyRelative(field));
            }
        }
    }
}
