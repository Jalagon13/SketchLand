// unity command script run --file Tools/Validation/LiquidChecks.cs --entry LiquidChecks.Run
using System;
using UnityEngine;
using SketchLand;

public static class LiquidChecks
{
    public static string Run()
    {
        var rock = new TileData { TileId = 1, IsSolid = true };
        var definition = ScriptableObject.CreateInstance<LiquidDefinitionSO>();
        try
        {
            CheckFlowAndContact(rock, definition);
            CheckDrainage(rock, definition);
            CheckDisplacement(rock, definition);
            CheckRandomBasins(rock, definition);
        }
        finally { UnityEngine.Object.DestroyImmediate(definition); }
        return "Liquid flow, contact, drainage, displacement and 60 randomized basins passed";
    }

    private static Vector2 Current(LiquidSystem water, int x, int y) =>
        water.Sample(new Vector2(x + 0.5f, y + 0.5f), Vector2.one).current;

    private static void CheckFlowAndContact(TileData rock, LiquidDefinitionSO definition)
    {
        var gridTiles = new TileSystem(new ChunkGrid(11, 4));
        var grid = gridTiles.Foreground;
        var settings = new LiquidSettings { Water = definition, Lava = definition, TickInterval = 0.125f };
        using var water = new LiquidSystem(gridTiles, settings);
        water.SetAmount(LiquidType.Water, 5, 0, LiquidSystem.Capacity);
        water.Advance(0.0625f);
        Check(water.Amount(4, 0) == 0, "Early tick");
        water.Advance(0.0625f);
        Check(Current(water, 4, 0).x < 0 && Current(water, 6, 0).x > 0, "Outward currents");
        Check(Current(water, 5, 0) == Vector2.zero, "Symmetric flow");
        var contact = water.Sample(new Vector2(4.5f, 0.5f), Vector2.one);
        Check(contact.depth == water.Fill(4, 0) && contact.current.x < 0, "Partial immersion");
        Check(water.Sample(new Vector2(4.5f, 1.5f), Vector2.one).depth == 0, "Dry collider");
        water.Advance(20);
        Check(water.Pending == 0 && Current(water, 4, 0) == Vector2.zero, "Resting currents");
        Check(water.Amount(-1, 0) == 0 && water.Amount(11, 0) == 0, "Out of bounds");

        var ledgeTiles = new TileSystem(new ChunkGrid(10, 3));
        var ledge = ledgeTiles.Foreground;
        for (int x = 0; x < 9; x++) ledge.SetTileData(x, 0, rock);
        ledge.SetTileData(5, 1, rock);
        using var drop = new LiquidSystem(ledgeTiles, settings);
        drop.SetAmount(LiquidType.Water, 4, 1, 1);
        drop.Advance(1);
        Check(drop.Amount(4, 1) == 1, "Crossed wall");
        ledge.SetTileData(5, 1, TileData.Air);
        drop.Advance(settings.TickInterval);
        Check(drop.Amount(5, 1) == 1, "Skipped intervening dry tiles");
        drop.Advance(2);
        Check(drop.Amount(9, 0) == 1 && drop.Pending == 0, "Lost droplet");
    }

    private static void CheckDrainage(TileData rock, LiquidDefinitionSO definition)
    {
        var gridTiles = new TileSystem(new ChunkGrid(17, 24));
        var grid = gridTiles.Foreground;
        for (int x = 0; x < grid.Width; x++) grid.SetTileData(x, 14, rock);
        for (int y = 15; y < 20; y++)
        {
            grid.SetTileData(4, y, rock);
            grid.SetTileData(12, y, rock);
        }

        var config = new LiquidSettings { Water = definition, Lava = definition, UpdatesPerTick = 5 };
        using var water = new LiquidSystem(gridTiles, config);
        float Total()
        {
            float total = 0;
            for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
            {
                float level = water.Fill(x, y);
                Check(level >= 0 && level <= 1, "Invalid finite level");
                Check(level == 0 || !grid.GetTileData(x, y).IsSolid, "Water inside terrain");
                total += level;
            }
            return total;
        }

        void Settle(float expected)
        {
            for (int i = 0; i < 5000 && water.Pending != 0; i++)
            {
                water.Advance(config.TickInterval);
                Check(Total() == expected, "Volume changed on tick " + i);
            }
            Check(water.Pending == 0 && Total() == expected, "Finite water failed to settle");
        }

        for (int y = 15; y <= 16; y++)
        for (int x = 5; x <= 11; x++) water.SetAmount(LiquidType.Water, x, y, LiquidSystem.Capacity);
        Settle(14);
        Check(water.Fill(8, 16) == 1 && Current(water, 8, 16) == Vector2.zero, "Still pool");
        grid.SetTileData(8, 15, rock);
        Settle(14);
        grid.SetTileData(8, 15, TileData.Air);
        Settle(14);
        grid.SetTileData(8, 14, TileData.Air);
        water.Advance(config.TickInterval);
        Check(Current(water, 8, 14).y < 0, "Falling current");
        Settle(14);
        for (int x = 5; x <= 11; x++) Check(water.Fill(x, 15) == 0, "Undrained bank " + x);
        for (int x = 0; x < grid.Width; x++)
            Check(Mathf.Abs(water.Fill(x, 0) - 14f / grid.Width) < 0.075f, "Uneven basin");
        float removed = water.Fill(0, 0);
        water.SetAmount(LiquidType.Water, 0, 0, 0);
        Settle(14 - removed);
        water.SetAmount(LiquidType.Water, 8, 20, LiquidSystem.Capacity);
        Settle(15 - removed);
    }

    private static void CheckDisplacement(TileData rock, LiquidDefinitionSO definition)
    {
        var config = new LiquidSettings { Water = definition, Lava = definition, UpdatesPerTick = 1 };
        var channelTiles = new TileSystem(new ChunkGrid(80, 1));
        var channel = channelTiles.Foreground;
        using var water = new LiquidSystem(channelTiles, config);
        for (int x = 0; x < 79; x++) water.SetAmount(LiquidType.Water, x, 0, LiquidSystem.Capacity);
        channel.SetTileData(0, 0, rock);
        water.Advance(config.TickInterval);
        Check(water.Amount(79, 0) == 0, "Displacement bypassed work budget");
        water.Advance(30);
        Check(water.Pending == 0 && water.Amount(79, 0) == LiquidSystem.Capacity, "Displacement failed");

        // A completely enclosed cell has no displacement capacity.
        var sealedGridTiles = new TileSystem(new ChunkGrid(1, 1));
        var sealedGrid = sealedGridTiles.Foreground;
        using var pocket = new LiquidSystem(sealedGridTiles, config);
        pocket.SetAmount(LiquidType.Water, 0, 0, LiquidSystem.Capacity);
        sealedGrid.SetTileData(0, 0, rock);
        Check(pocket.Fill(0, 0) == 0, "Blocked cell");
        pocket.Advance(1);
        Check(pocket.Pending == 0, "Sealed pocket kept updating");
        sealedGrid.SetTileData(0, 0, TileData.Air);
        Check(pocket.Fill(0, 0) == 1, "Sealed displacement lost water");
    }

    private static void CheckRandomBasins(TileData rock, LiquidDefinitionSO definition)
    {
        var random = new System.Random(142857);
        for (int trial = 0; trial < 60; trial++)
        {
            var config = new LiquidSettings { Water = definition, Lava = definition, UpdatesPerTick = 1 + trial % 31 };
            var terrainTiles = new TileSystem(new ChunkGrid(40, 16));
            var terrain = terrainTiles.Foreground;
            using var water = new LiquidSystem(terrainTiles, config);
            int expected = 0;
            for (int y = 0; y < terrain.Height; y++)
            for (int x = 0; x < terrain.Width; x++)
            {
                if (random.Next(6) == 0) terrain.SetTileData(x, y, rock);
                else if (random.Next(7) == 0)
                {
                    int amount = random.Next(1, LiquidSystem.Capacity + 1);
                    water.SetAmount(LiquidType.Water, x, y, amount);
                    expected += amount;
                }
            }

            for (int tick = 0; tick < 100000 && water.Pending > 0; tick++)
                water.Advance(config.TickInterval);
            Check(water.Pending == 0, "Unsettled basin " + trial);
            int actual = 0;
            for (int y = 0; y < terrain.Height; y++)
            for (int x = 0; x < terrain.Width; x++)
            {
                int amount = water.Amount(x, y);
                Check(amount <= LiquidSystem.Capacity, "Overfilled cell");
                Check(amount == 0 || !terrain.GetTileData(x, y).IsSolid, "Flooded solid");
                actual += amount;
            }
            Check(actual == expected, "Volume changed in basin " + trial);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
