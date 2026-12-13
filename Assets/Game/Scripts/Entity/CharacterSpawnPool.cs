using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    // Shared index of authored rules. Placement and available cost are specific to each attempt.
    public sealed class CharacterSpawnPool
    {
        public readonly struct Entry
        {
            public readonly CharacterSO Character;
            public readonly CharacterSpawnRule Rule;
            public Entry(CharacterSO character, CharacterSpawnRule rule)
            {
                Character = character;
                Rule = rule;
            }
        }

        private readonly Dictionary<(WorldZoneSO, DayPhase, CharacterSpawnLocation), List<Entry>> _entries = new();

        public CharacterSpawnPool(IEnumerable<CharacterSO> characters)
        {
            foreach (var character in characters)
            {
                if (!character || !character.EnableNaturalSpawning || character.SpawnCost <= 0 ||
                    !character.CharacterPrefab || character.CharacterPrefab.Data != character) continue;
                foreach (var rule in character.SpawnRules)
                {
                    if (rule == null) continue;
                    foreach (var zone in rule.Zones)
                    {
                        if (!zone) continue;
                        for (DayPhase phase = DayPhase.Sunrise; phase <= DayPhase.Night; phase++)
                        {
                            if (!rule.Matches(zone, phase)) continue;
                            var key = (zone, phase, rule.Location);
                            if (!_entries.TryGetValue(key, out var entries))
                                _entries.Add(key, entries = new());
                            entries.Add(new Entry(character, rule));
                        }
                    }
                }
            }
        }

        public IReadOnlyList<Entry> GetEntries(WorldZoneSO zone, DayPhase phase, CharacterSpawnLocation location)
        {
            if (zone && zone.EnableSpawning && _entries.TryGetValue((zone, phase, location), out var entries))
                return entries;
            return System.Array.Empty<Entry>();
        }
    }
}
