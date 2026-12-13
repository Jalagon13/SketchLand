using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class PopulationSettings
    {
        [Min(0), Tooltip("Shared budget for wildlife and enemies owned by this player's spawner.")]
        public float MaxSpawnCost = 6;
        [Range(0, 1), Tooltip("Base probability of an attempt per second. Low populations increase this chance.")]
        public float SpawnChancePerSecond = 0.02f;
    }

    [CreateAssetMenu(menuName = "SketchLand/World Zone")]
    public sealed class WorldZoneSO : ScriptableObject
    {
        public bool AllowsNaturalDaylight;
        public TerrainTileConfigSO BackgroundTerrain;

        [Header("Natural Spawning")]
        [Tooltip("Controls attempts for players here and eligibility of spawn sites here.")]
        public bool EnableSpawning = true;
        [ShowIf(nameof(EnableSpawning))]
        public bool SeparateNightSettings;
        [ShowIf(nameof(EnableSpawning)), LabelText("@SeparateNightSettings ? \"Daytime (Sunrise to Sunset)\" : \"All Day\"")]
        public PopulationSettings Daytime = new();
        [ShowIf("@EnableSpawning && SeparateNightSettings")]
        public PopulationSettings Nighttime = new();

        public PopulationSettings SettingsFor(DayPhase phase) =>
            SeparateNightSettings && phase == DayPhase.Night ? Nighttime : Daytime;
    }
}
