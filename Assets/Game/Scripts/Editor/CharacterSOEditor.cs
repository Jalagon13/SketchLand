using UnityEditor;
using UnityEngine;
using Sirenix.OdinInspector.Editor;

namespace SketchLand
{
    [CustomEditor(typeof(CharacterSO), true)]
    public class CharacterSOEditor : OdinEditor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            var character = (CharacterSO)target;
            if (!character.EnableNaturalSpawning) return;
            if (!character.CharacterPrefab || character.CharacterPrefab.Data != character)
                EditorGUILayout.HelpBox("Natural spawning needs a prefab whose Data points back to this asset.", MessageType.Warning);
            if (!character.SpawnRules.Exists(rule => rule != null && rule.Enabled && rule.Weight > 0 &&
                rule.Phases != SpawnPhases.None && rule.Zones.Exists(zone => zone && zone.EnableSpawning)))
                EditorGUILayout.HelpBox("No active rule. Choose a zone, phase and positive weight.", MessageType.Warning);
        }
    }
}
