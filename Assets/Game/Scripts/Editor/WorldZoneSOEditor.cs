using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace SketchLand
{
    [CustomEditor(typeof(WorldZoneSO))]
    public sealed class WorldZoneSOEditor : OdinEditor
    {
        private CharacterSO[] _characters;
        private DayPhase _phase = DayPhase.Day;

        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            var zone = (WorldZoneSO)target;
            if (!zone.EnableSpawning) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Natural spawn preview", EditorStyles.boldLabel);
            _phase = (DayPhase)EditorGUILayout.EnumPopup("Time at spawn site", _phase);
            if (_characters == null || GUILayout.Button("Refresh character list"))
                _characters = GameDataRegistry.FindCharacters();
            EditorGUILayout.HelpBox("Rules before terrain and budget checks. Only the highest valid weight per character counts. Click an asset to locate it.", MessageType.Info);
            int matches = 0;
            foreach (var character in _characters)
            {
                if (!character || !character.EnableNaturalSpawning) continue;
                foreach (var rule in character.SpawnRules)
                {
                    if (rule == null || !rule.Matches(zone, _phase)) continue;
                    matches++;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.ObjectField(character, typeof(CharacterSO), false);
                        EditorGUILayout.LabelField($"{rule.Location}   Weight {rule.Weight:g}   Cost {character.SpawnCost:g}", GUILayout.Width(190));
                    }
                    if (!character.CharacterPrefab || character.CharacterPrefab.Data != character)
                        EditorGUILayout.HelpBox("Skipped. Check the prefab and its character data reference.", MessageType.Warning);
                }
            }
            if (matches == 0) EditorGUILayout.LabelField("No matching rules for this phase.");
        }
    }
}
