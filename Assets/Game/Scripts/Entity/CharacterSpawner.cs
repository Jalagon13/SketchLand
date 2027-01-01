using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class CharacterSpawner
    {
        private RectInt _spawnArea; // Area around player characters can spawn
        public RectInt SpawnArea => _spawnArea;

        private RectInt _noSpawnArea; // Area around the player where mobs cannots spawn (so they dont just spawn within the view of the player)
        public RectInt NoSpawnArea => _noSpawnArea;

        private RectInt _activeArea; // any characters out any active areas will instantly despawn
        public RectInt ActiveArea => _activeArea;

        private RectInt _timerSafeArea; // Any characters outside this area will tick a despawn timer
        public RectInt TimerSafeArea => _timerSafeArea;

        private readonly ServerCharacter _host;
        public ServerCharacter Host => _host;

        private readonly HashSet<ServerCharacter> _ownedCharacters = new();
        public float LocalSpawnCost
        {
            get
            {
                float count = 0f;
                foreach (var character in _ownedCharacters)
                    if (character != null && character.Data != null)
                        count += character.Data.SpawnCost;
                return count;
            }
        }

        public CharacterSpawnCircumstance CurrentCircumstance { get; private set; }

        private static readonly Vector2Int _spawnAreaDimensions = new(84, 46);
        private static readonly Vector2Int _noSpawnAreaDimensions = new(62, 36);
        private static readonly Vector2Int _activeAreaDimensions = new(252, 142);
        private static readonly Vector2Int _timerSafeAreaDimensions = new(62, 36);

        public CharacterSpawner(ServerCharacter host)
        {
            _host = host;
        }

        private readonly Dictionary<CharacterSO, (float weight, Vector2 position)> _eligible = new();

        private CharacterSpawnCircumstance GetCircumstance()
        {
            var world = WorldManager.Instance;
            var pos = _host.transform.position;
            return new CharacterSpawnCircumstance(world.GetZoneAtPosition(pos.x, pos.y).Definition, world.Clock.CurrentPhase);
        }

        public void TickSpawner()
        {
            UpdateAreas();
            CurrentCircumstance = GetCircumstance();
            float used = LocalSpawnCost;
            float limit = CurrentCircumstance.MaxSpawnCost;
            if (used >= limit) return;

            var manager = CharacterManager.Instance;
            float chance = CurrentCircumstance.PerSecondSpawnChance * manager.SpawnMultiplier(used / limit);
            if (Random.value >= ConvertSpawnChancePerSecondToPerTick(chance)) return;

            float available = Mathf.Min(limit - used, manager.RemainingSpawnCost);
            if (available <= 0) return;
            if (!TrySelectSpawn(available, out var character, out var position)) return;
            if (character.NaturalSpawnChance < 1f && Random.value >= character.NaturalSpawnChance) return;
            manager.TrySpawnCharacter(this, character.CharacterPrefab, position, out _);
        }

        private bool TrySelectSpawn(float available, out CharacterSO character, out Vector2 position)
        {
            // The first valid site sets the zone. Give both placement types a chance
            // to compete there so plentiful air tiles don't override the authored weights.
            var world = WorldManager.Instance;
            _eligible.Clear();
            WorldZoneSO zone = null;
            bool needAir = true, needGround = true;
            for (int attempt = 0; attempt < 50 && (needAir || needGround); attempt++)
            {
                var candidate = new Vector2Int(Random.Range(_spawnArea.xMin, _spawnArea.xMax),
                    Random.Range(_spawnArea.yMin, _spawnArea.yMax));
                if (!world.Chunks.IsInBounds(candidate.x, candidate.y) ||
                    world.Tiles.GetForeground(candidate.x, candidate.y).HasTile) continue;

                if (needAir && !_noSpawnArea.Contains(candidate))
                    CheckSite(candidate, CharacterSpawnLocation.OpenAir, ref needAir);
                if (needGround && TryFindGround(candidate, out var ground))
                    CheckSite(ground, CharacterSpawnLocation.Ground, ref needGround);
            }

            float total = 0;
            foreach (var choice in _eligible.Values) total += choice.weight;
            float roll = Random.value * total;
            int remaining = _eligible.Count;
            foreach (var pair in _eligible)
            {
                roll -= pair.Value.weight;
                if (roll > 0 && --remaining > 0) continue;
                character = pair.Key;
                position = pair.Value.position;
                return true;
            }
            character = null;
            position = default;
            return false;

            void CheckSite(Vector2Int tile, CharacterSpawnLocation location, ref bool needed)
            {
                var band = world.GetZoneAtPosition(tile.x, tile.y);
                if (zone && band.Definition != zone) return;
                if (!CollectAt(tile, band, location, available)) return;
                needed = false;
                if (zone) return;
                zone = band.Definition;
                var pool = GameDataRegistry.Instance.SpawnPool;
                var phase = world.Clock.CurrentPhase;
                needAir &= pool.GetEntries(zone, phase, CharacterSpawnLocation.OpenAir).Count > 0;
                needGround &= pool.GetEntries(zone, phase, CharacterSpawnLocation.Ground).Count > 0;
            }
        }

        private bool CollectAt(Vector2Int tile, WorldZone zone, CharacterSpawnLocation location, float available)
        {
            var world = WorldManager.Instance;
            var entries = GameDataRegistry.Instance.SpawnPool.GetEntries(zone.Definition, world.Clock.CurrentPhase, location);
            bool found = false;
            bool? sky = null;
            for (int i = 0; i < entries.Count; i++)
            {
                var character = entries[i].Character;
                var rule = entries[i].Rule;
                if (character.SpawnCost > available ||
                    (_eligible.TryGetValue(character, out var best) && best.weight >= rule.Weight)) continue;
                if (rule.RequireOpenBackground && !world.Tiles.GetBackground(tile.x, tile.y).IsAir) continue;
                if (rule.RequireSkyAccess && !(sky ??= HasOpenSky(world.Tiles.Foreground, tile))) continue;

                Vector2 position = (Vector2)tile + Vector2.one * 0.5f;
                if (location == CharacterSpawnLocation.OpenAir)
                {
                    if (!CharacterSpawnSpace.IsOpenAir(world.Tiles.Foreground, world.Tiles.Background, zone, position,
                        character.BodyColliderSize, rule.RequireOpenBackground)) continue;
                }
                else if (!TestSpotForSpace(character, tile, out position)) continue;
                _eligible[character] = (rule.Weight, position);
                found = true;
            }
            return found;
        }

        private static bool HasOpenSky(TileLayer grid, Vector2Int spot)
        {
            for (int y = spot.y + 1; y < grid.Height; y++)
                if (grid.GetTileData(spot.x, y).IsSolid)
                    return false;

            return true;
        }

        private bool TestSpotForSpace(CharacterSO character, Vector2Int foundGroundSpot, out Vector2 spawnPosition)
        {
            TileLayer grid = WorldManager.Instance.Tiles.Foreground;
            Vector2 size = character.BodyColliderSize;
            Vector2 halfSize = size * 0.5f;
            
            spawnPosition = new(foundGroundSpot.x + 0.5f, foundGroundSpot.y + 0.5f + halfSize.y);

            float left = spawnPosition.x - halfSize.x;
            float right = spawnPosition.x + halfSize.x;
            float bottom = spawnPosition.y - halfSize.y;
            float top = spawnPosition.y + halfSize.y;

            int minX = Mathf.FloorToInt(left);
            int maxX = Mathf.CeilToInt(right) - 1;
            int minY = Mathf.FloorToInt(bottom);
            int maxY = Mathf.CeilToInt(top) - 1;

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (!grid.IsInBounds(x, y))
                        return false;

                    TileData tile = grid.GetTileData(x, y);

                    if (tile.IsSolid)
                        return false;
                }
            }

            return true;
        }

        private bool TryFindGround(Vector2Int candidate, out Vector2Int spawnSpot)
        {
            spawnSpot = default;

            // If it is empty space, seach 22 tiles down to find solid ground
            for (int searchAttempt = 0; searchAttempt < 22; searchAttempt++)
            {
                var grid = WorldManager.Instance.Tiles.Foreground;
            
                Vector2Int posToCheck = new(candidate.x, candidate.y - searchAttempt);
                Vector2Int belowPosToCheck = new(candidate.x, candidate.y - (searchAttempt + 1));

                if(!_spawnArea.Contains(posToCheck))
                    continue;
                    
                if (!grid.IsInBounds(posToCheck.x, posToCheck.y) || !grid.IsInBounds(belowPosToCheck.x, belowPosToCheck.y))
                    continue;

                TileData checkTile = grid.GetTileData(posToCheck.x, posToCheck.y);
                TileData belowTile = grid.GetTileData(belowPosToCheck.x, belowPosToCheck.y);

                if (checkTile.IsAir && belowTile.IsSolid)
                {
                    if (_noSpawnArea.Contains(posToCheck))
                        continue;

                    spawnSpot = posToCheck;
                    return true;
                }
            }
            
            return false;
        }

        public bool CanSpawnCharacter(CharacterSO character)
        {
            return character != null && character.SpawnCost > 0 &&
                LocalSpawnCost + character.SpawnCost <= GetCircumstance().MaxSpawnCost &&
                character.SpawnCost <= CharacterManager.Instance.RemainingSpawnCost;
        }

        public void RegisterOwnedCharacter(ServerCharacter character)
        {
            if (character != null)
            {
                _ownedCharacters.Add(character);
            }
        }

        public void UnregisterOwnedCharacter(ServerCharacter character)
        {
            _ownedCharacters.Remove(character);
        }

        private void UpdateAreas()
        {
            Vector3 hostPos = _host.transform.position;
            Vector2Int hostPosInt = new((int)hostPos.x, (int)hostPos.y);

            _spawnArea = CreateRectCenteredAt(hostPosInt, _spawnAreaDimensions);
            _noSpawnArea = CreateRectCenteredAt(hostPosInt, _noSpawnAreaDimensions);
            _activeArea = CreateRectCenteredAt(hostPosInt, _activeAreaDimensions);
            _timerSafeArea = CreateRectCenteredAt(hostPosInt, _timerSafeAreaDimensions);
        }

        private float ConvertSpawnChancePerSecondToPerTick(float perSecondChance)
        {
            float spawnChancePerSecond = Mathf.Clamp01(perSecondChance);

            // Convert per second chance to per tick chance
            float perTickChance = 1f - Mathf.Pow(1f - spawnChancePerSecond, Time.fixedDeltaTime);

            return perTickChance;
        }

        private RectInt CreateRectCenteredAt(Vector2Int center, Vector2Int size)
        {
            Vector2Int position = center - (size / 2);
            return new RectInt(position, size);
        }
    }

    
}
