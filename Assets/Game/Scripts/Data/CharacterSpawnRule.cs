using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    public enum CharacterSpawnLocation { Ground, OpenAir }

    [Flags]
    public enum SpawnPhases
    {
        None = 0,
        Sunrise = 1 << (int)DayPhase.Sunrise,
        Day = 1 << (int)DayPhase.Day,
        Sunset = 1 << (int)DayPhase.Sunset,
        Night = 1 << (int)DayPhase.Night,
        Daytime = Sunrise | Day | Sunset,
        All = Daytime | Night
    }

    [Serializable]
    public sealed class CharacterSpawnRule
    {
        public string Name = "New rule";
        public bool Enabled = true;
        [Tooltip("Matches any listed zone at the spawn site. An empty list matches nowhere.")]
        public List<WorldZoneSO> Zones = new();
        [EnumToggleButtons] public SpawnPhases Phases = SpawnPhases.All;
        [Min(0), Tooltip("Relative share among eligible characters. Highest matching rule wins for this character.")]
        public float Weight = 100;
        public CharacterSpawnLocation Location;
        [Tooltip("Require empty background at the foot tile or throughout the flying clearance area.")]
        public bool RequireOpenBackground;
        public bool RequireSkyAccess;

        public bool Matches(WorldZoneSO zone, DayPhase phase) =>
            Enabled && Weight > 0 && (Phases & (SpawnPhases)(1 << (int)phase)) != 0 && Zones.Contains(zone);
    }
}
