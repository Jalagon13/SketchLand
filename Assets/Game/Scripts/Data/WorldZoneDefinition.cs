using System;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public sealed class WorldZoneLayer
    {
        [Tooltip("World Y below which this layer begins. Regenerate after changing boundaries.")]
        [Min(0)] public int StartsBelowY = 312;
        public WorldZoneSO Zone;
    }

    /// <summary>Generated band. MinY is inclusive and MaxY is exclusive.</summary>
    public readonly struct WorldZone
    {
        public WorldZoneSO Definition { get; }
        public int MinY { get; }
        public int MaxY { get; }
        public bool AllowsNaturalDaylight { get; }

        public WorldZone(WorldZoneSO definition, int minY, int maxY, bool surface)
        {
            Definition = definition;
            MinY = minY;
            MaxY = maxY;
            AllowsNaturalDaylight = definition != null ? definition.AllowsNaturalDaylight : surface;
        }
    }
}
