// unity command script run --file Tools/Validation/ChunkChecks.cs --entry ChunkChecks.Run
// Use ChunkChecks.Runtime in a running game for checks that require the live tile registry.
using System;
using SketchLand;
using UnityEditor;
using UnityEngine;

public static class ChunkChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static string Run()
    {
        var chunks = new ChunkGrid(33, 19);
        var tiles = new TileSystem(chunks);
        Check(chunks.Count == 6 && chunks[5].Bounds == new RectInt(32, 16, 1, 3), "Partial corner");
        Check(WorldChunk.CoordinateOf(-1) == -1 && WorldChunk.CoordinateOf(-16) == -1 &&
            WorldChunk.CoordinateOf(-17) == -2, "Negative coordinates");
        int writes = 0;
        tiles.Foreground.OnTileDataChanged += _ => writes++;
        for (int y = 0; y < chunks.Height; y++)
        for (int x = 0; x < chunks.Width; x++)
        {
            Check(chunks.TryGetChunkAtTile(x, y, out var chunk) && chunk == chunks.GetChunk(x / 16, y / 16)
                && chunk.Bounds.Contains(new Vector2Int(x, y)), "Wrong chunk");
            ushort id = (ushort)(1 + y * chunks.Width + x);
            tiles.Foreground.SetTileData(x, y, new TileData { TileId = id });
            tiles.Background.SetTileData(x, y, new TileData { TileId = (ushort)(id + 1000) });
        }

        // Read through a second system to catch data accidentally stored in a layer instead of the chunks.
        var other = new TileSystem(chunks);
        for (int y = 0; y < chunks.Height; y++)
        for (int x = 0; x < chunks.Width; x++)
        {
            int id = 1 + y * chunks.Width + x;
            Check(other.GetForeground(x, y).TileId == id && other.GetBackground(x, y).TileId == id + 1000,
                "Cell aliasing or layer mismatch");
        }
        tiles.Foreground.SetTileData(33, 18, TileData.Air);
        Check(writes == 33 * 19 && tiles.GetForeground(33, 18).IsOutOfBounds &&
            tiles.GetBackground(-1, 0).IsOutOfBounds && tiles.GetForeground(1, 19).IsOutOfBounds,
            "Layer events or edge padding");

        var seam = new TileSystem(new ChunkGrid(32, 32));
        var center = new Vector2(16.5f, 16.5f);
        var zone = new WorldZone(null, 0, 32, true);
        bool Open() => CharacterSpawnSpace.IsOpenAir(seam.Foreground, seam.Background, zone, center, Vector2.one, true);
        Check(Open(), "Empty spawn at chunk corner");
        var obstacle = new TileData { TileId = 1, IsSolid = true };
        seam.Background.SetTileData(15, 15, obstacle);
        Check(!Open(), "Missed neighboring background obstruction");
        seam.Background.SetTileData(15, 15, TileData.Air);
        seam.Foreground.SetTileData(15, 16, obstacle);
        Check(!Open() && !seam.Foreground.HasLineOfSight(center, center + Vector2.left * 3),
            "Missed neighboring foreground obstruction");
        seam.Foreground.SetTileData(15, 16, TileData.Air);
        Check(Open() && seam.Foreground.HasLineOfSight(center, center + Vector2.left * 3), "Stale obstruction");

        var settings = new LiquidSettings();
        using (var liquid = new LiquidSystem(tiles, settings))
        {
            liquid.SetAmount(LiquidType.Water, 15, 16, 77);
            liquid.SetAmount(LiquidType.Lava, 32, 18, 33);
        }
        using var reader = new LiquidSystem(other, settings);
        Check(reader.Amount(15, 16) == 77 && reader.TypeAt(32, 18) == LiquidType.Lava &&
            reader.Amount(32, 18) == 33 && reader.Amount(33, 18) == 0, "Liquid ownership");
        return "Chunk lookup, boundaries, independent tile layers, events and liquid ownership passed";
    }

    public static string Runtime()
    {
        var world = WorldManager.Instance;
        Check(world != null && world.IsWorldReady, "Start a game and wait for generation");
        var plant = AssetDatabase.LoadAssetAtPath<SaplingTileConfigSO>(
            "Assets/Game/Content/Data/TileConfigs/Forageables/Sapling_TileConfig.asset");
        var asset = new SerializedObject(plant);
        var soil = (TileConfigSO)asset.FindProperty("_allowedSoil").GetArrayElementAtIndex(0).objectReferenceValue;
        var tree = (TreeTileConfigSO)asset.FindProperty("_matureTree").objectReferenceValue;
        var tiles = new TileSystem(new ChunkGrid(32, 32));
        var fg = tiles.Foreground;
        var ground = new TileData(soil.GetId());
        fg.SetTileData(15, 13, ground);
        fg.SetTileData(15, 14, new TileData(plant.GetId()), placedByPlayer: true);
        var ticks = new RandomTickSystem(tiles, new RandomTickSettings(), 12345);
        fg.SetTileData(15, 16, ground);
        for (int i = 0; i < 500; i++) ticks.Tick(1f);
        Check(tiles.GetForeground(15, 14).State == 0, "Blocked plant advanced");
        fg.SetTileData(15, 16, TileData.Air);
        for (int i = 0; i < 2000 && tiles.GetForeground(15, 14).TileId != tree.GetId(); i++)
            ticks.Tick(1f);
        for (int y = 0; y < tree.Size.y; y++)
        {
            var tile = tiles.GetForeground(15, 14 + y);
            Check(tile.TileId == tree.GetId() && tile.OffsetY == y, "Tree crossing horizontal seam");
        }
        fg.AdvanceBreakProgress(new Vector2Int(15, 16), 0.001, 1f, 0);
        Check(fg.TileBreakProgress.ContainsKey(new Vector2Int(15, 14)), "Mining did not find root");
        fg.SetTileData(15, 16, TileData.Air);
        Check(fg.TileBreakProgress.Count == 0, "Stale mining progress");

        var settings = (LiquidSettings)typeof(WorldManager).GetField("_liquidSettings",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(world);
        using var liquids = new LiquidSystem(tiles, settings);
        liquids.SetAmount(LiquidType.Water, 15, 3, 100);
        liquids.SetAmount(LiquidType.Lava, 16, 3, 50);
        liquids.Advance(0);
        Check(tiles.GetForeground(16, 3).TileId == settings.Stone.GetId() &&
            liquids.Amount(15, 3) == 50 && liquids.Amount(16, 3) == 0, "Water/lava across vertical seam");
        return "Sapling obstruction, cross-chunk growth, mining and water/lava reaction passed";
    }
}
