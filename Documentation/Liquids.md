# Water in SketchLand

Each 16 × 16 world chunk owns one array of liquid cells alongside its two tile layers. The WORLD object's World Manager starts the LiquidSystem with the same chunks used by the TileSystem. The default tick interval is 0.06 seconds with a budget of 512 updates per liquid layer. Generated liquid cells start full.

Hold Space to rise in water.

## Extending the simulation

- Each LiquidData cell stores a type byte and an amount byte (0–128). Use world.Liquids.GetCell(x, y) for both in one lookup. Use Amount for exact quantities and Fill for normalized height. SetAmount explicitly replaces the quantity, so use it for generation, tools or intentional addition and removal. Keep internal movement paired through Transfer.
- WorldManager advances the simulation independently of visibility. Each tick processes a bounded queue of wet cells and placement searches. Water falls before spreading. Adjacent cells share volume, with a short surface search to smooth integer rounding. A last droplet can follow a nearby drop one tile at a time.
- TileLayer.OnTileDataChanged wakes water around foreground edits. LiquidDisplacement holds the quantity displaced by a solid block while searching for nearby space. A sealed remainder stays associated with the block until it is mined. Include this stored quantity as well as visible cells in any future save implementation.
- ServerCharacter samples its collider before each fixed state-machine tick. AI can read `_ctx.IsInWater` for any contact, `_ctx.WaterDepth` for average submerged height in tiles, and `_ctx.WaterCurrent` for the weighted flow from the latest liquid tick. Each root state chooses its response. PlayerRootState enables swimming at 0.25 tiles of immersion and suppresses fall damage while swimming or climbing. The animation presenter ignores passive drift when choosing a walk cycle.
- LiquidRenderer listens to Changed and rebuilds one visible mesh when necessary. The debug map reads the same grid. Neither view advances simulation.
- The world is still bounded. Flow queues use world coordinates so transfers can cross chunk boundaries. Future streaming needs shared boundary handling, persistence for displaced water and reactivation of unfinished work when chunks load.

## Regression checks

Run this from the project root with Unity open.

```sh
unity command script run --file Tools/Validation/LiquidChecks.cs --entry LiquidChecks.Run
```

The checks use isolated chunks and a fixed random seed. They cover flow direction, partial submersion, drainage, volume conservation, work limits, sealed pockets and settlement across 60 terrain layouts.
