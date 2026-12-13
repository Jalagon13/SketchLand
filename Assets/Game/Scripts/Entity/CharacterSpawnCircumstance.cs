namespace SketchLand
{
    public readonly struct CharacterSpawnCircumstance
    {
        public float MaxSpawnCost { get; }
        public float PerSecondSpawnChance { get; }

        public CharacterSpawnCircumstance(WorldZoneSO zone, DayPhase phase)
        {
            var settings = zone != null && zone.EnableSpawning ? zone.SettingsFor(phase) : null;
            MaxSpawnCost = settings?.MaxSpawnCost ?? 0;
            PerSecondSpawnChance = settings?.SpawnChancePerSecond ?? 0;
        }
    }
}
