using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public static class GridPhysics
    {
        private const float SKIN_SIZE = 0.01f;
        private const float ContactInset = 0.02f;
        private const float GeometryEpsilon = 0.0001f;
        private const float RegularRampGradient = 1f / 0.50f;
        private const float BumpRampGradient = 1f / 0.35f;
        private static readonly float MaxRampGradient = Mathf.Max(RegularRampGradient, BumpRampGradient);

        // Keep ground following local so a fast walker still walks off a real ledge.
        private const float MaxGroundTravel = 0.125f;

        public struct CollisionResult
        {
            public Vector2 NewPosition;
            public bool TouchingLeft;
            public bool TouchingRight;
            public bool TouchingBottom;
            public bool TouchingTop;
            public int? PlatformRow;
            public Vector2 GroundNormal;
            public Vector2 ImpactNormal;
            public bool FollowedSlope;
        }

        public static CollisionResult MoveAndResolve(Vector2 currentPos, Vector2 velocity, Vector2 size, float deltaTime,
            bool ignoreCollisions = false, bool collideWithLadderTops = false, bool collideWithPlatforms = false,
            int? ignoredPlatformRow = null, bool followGround = false, bool stopOnImpact = false)
        {
            if (ignoreCollisions)
                return new CollisionResult { NewPosition = currentPos + velocity * deltaTime };

            return MoveAndResolve(WorldManager.Instance.Tiles.Foreground, currentPos, velocity * deltaTime, size,
                collideWithLadderTops, collideWithPlatforms, ignoredPlatformRow, followGround, stopOnImpact);
        }

        internal static CollisionResult MoveAndResolve(TileLayer grid, Vector2 position, Vector2 displacement,
            Vector2 size, bool collideWithLadderTops, bool collideWithPlatforms, int? ignoredPlatformRow,
            bool followGround, bool stopOnImpact)
        {
            Vector2 halfSize = size * 0.5f;
            if (stopOnImpact)
            {
                CollisionResult impact = new() { NewPosition = position + displacement };
                if (Sweep(grid, position, halfSize, displacement, out TerrainHit hit, hitInitialOverlap: true))
                {
                    impact.NewPosition = position + displacement * hit.Time;
                    impact.ImpactNormal = hit.Normal;
                    SetContact(ref impact, hit.Normal);
                }
                return impact;
            }

            GetEntombedAxes(grid, position, halfSize, out bool entombedX, out bool entombedY);
            bool followedSlope = false;
            if (!entombedX && displacement.x != 0f)
            {
                if (followGround && !entombedY && displacement.y <= 0f)
                    followedSlope = MoveAlongGround(grid, ref position, halfSize, displacement.x);
                else
                    MoveAxis(grid, ref position, halfSize, new Vector2(displacement.x, 0f));
            }

            float startBottom = position.y - halfSize.y;
            if (!entombedY && displacement.y != 0f)
            {
                MoveAxis(grid, ref position, halfSize, new Vector2(0f, displacement.y));
                if (displacement.y < 0f)
                {
                    if (collideWithLadderTops)
                    {
                        int highestRung = Mathf.FloorToInt(startBottom) - 1;
                        int lowestRung = Mathf.CeilToInt(position.y - halfSize.y) - 1;
                        for (int y = highestRung; y >= lowestRung; y--)
                        {
                            if (!TryFindLadderTop(grid, position.x, halfSize.x, y, out _)) continue;
                            position.y = y + 1f + halfSize.y;
                            break;
                        }
                    }

                    if (collideWithPlatforms && TryFindPlatformRow(grid, position.x, halfSize.x,
                        position.y - halfSize.y, startBottom, ignoredPlatformRow, out int landingRow))
                        position.y = landingRow + PlatformTileConfigSO.SurfaceHeight + halfSize.y;
                }
            }

            CollisionResult result = new() { NewPosition = position };
            Vector2 insetWidth = new(InsetHalfExtent(halfSize.x), halfSize.y);
            Vector2 insetHeight = new(halfSize.x, InsetHalfExtent(halfSize.y));
            // The full footprint finds an uphill foot. Flat contacts use the inset to ignore corner grazes.
            if ((TryGetGround(grid, position, halfSize, SKIN_SIZE, out TerrainHit ground) && ground.Normal.x != 0f) ||
                TryGetGround(grid, position, insetWidth, SKIN_SIZE, out ground))
            {
                SetContact(ref result, ground.Normal);
                result.FollowedSlope = followedSlope;
            }

            if (!result.TouchingBottom && collideWithLadderTops && TryGetLadderTopSupport(grid, position, size, out _))
                SetContact(ref result, Vector2.up);

            float feet = position.y - halfSize.y;
            if (!result.TouchingBottom && collideWithPlatforms &&
                TryFindPlatformRow(grid, position.x, halfSize.x, feet - SKIN_SIZE, feet,
                    ignoredPlatformRow, out int standingRow))
            {
                SetContact(ref result, Vector2.up);
                result.PlatformRow = standingRow;
            }

            result.TouchingTop = Sweep(grid, position, insetWidth, Vector2.up * SKIN_SIZE, out TerrainHit top)
                && top.Normal == Vector2.down;
            result.TouchingLeft = Sweep(grid, position, insetHeight, Vector2.left * SKIN_SIZE, out TerrainHit left)
                && left.Normal == Vector2.right;
            result.TouchingRight = Sweep(grid, position, insetHeight, Vector2.right * SKIN_SIZE, out TerrainHit right)
                && right.Normal == Vector2.left;

            if (entombedX) result.TouchingLeft = result.TouchingRight = true;
            if (entombedY) result.TouchingBottom = result.TouchingTop = true;
            return result;
        }

        private static float InsetHalfExtent(float extent) => Mathf.Max(extent - ContactInset, extent * 0.5f);

        private static void SetContact(ref CollisionResult result, Vector2 normal)
        {
            if (normal.y > 0f)
            {
                result.TouchingBottom = true;
                result.GroundNormal = normal;
            }
            else if (normal.y < 0f) result.TouchingTop = true;
            else if (normal.x > 0f) result.TouchingLeft = true;
            else if (normal.x < 0f) result.TouchingRight = true;
        }

        private static bool TryGetGround(TileLayer grid, Vector2 position, Vector2 halfSize, float distance,
            out TerrainHit ground)
        {
            return Sweep(grid, position, halfSize, Vector2.down * distance, out ground) && ground.Normal.y > 0f;
        }

        private static bool MoveAlongGround(TileLayer grid, ref Vector2 position, Vector2 halfSize, float travel)
        {
            float destination = position.x + travel;
            bool followedSlope = false;
            while (Mathf.Abs(destination - position.x) > GeometryEpsilon)
            {
                if (!TryGetGround(grid, position, halfSize, SKIN_SIZE, out TerrainHit startingGround))
                {
                    MoveAxis(grid, ref position, halfSize, new Vector2(destination - position.x, 0f));
                    break;
                }

                Vector2 start = position;
                float nextX = Mathf.MoveTowards(position.x, destination, MaxGroundTravel);
                MoveUphill(grid, ref position, halfSize, nextX);

                float horizontalTravel = Mathf.Abs(position.x - start.x);
                float drop = horizontalTravel * MaxRampGradient + SKIN_SIZE;
                if (TryGetGround(grid, position, halfSize, drop, out TerrainHit ground))
                {
                    position.y -= drop * ground.Time;
                    followedSlope |= Mathf.Abs(position.y - start.y) > GeometryEpsilon &&
                        (startingGround.Normal.x != 0f || ground.Normal.x != 0f);
                }
                if (Mathf.Abs(position.x - nextX) > GeometryEpsilon) break;
            }
            return followedSlope;
        }

        private static void MoveUphill(TileLayer grid, ref Vector2 position, Vector2 halfSize, float nextX)
        {
            // A short move can cross a tile seam. Each face can request its own rise.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Vector2 across = new(nextX - position.x, 0f);
                if (!Sweep(grid, position, halfSize, across, out TerrainHit hit))
                {
                    position.x = nextX;
                    return;
                }

                position += across * hit.Time;
                if (hit.Normal.y <= 0f || hit.Normal.x == 0f) return;

                float top = hit.Shape.TopOver(nextX - halfSize.x - hit.Cell.x, nextX + halfSize.x - hit.Cell.x);
                float rise = hit.Cell.y + top + halfSize.y - position.y;
                if (rise <= GeometryEpsilon) return;

                float startY = position.y;
                MoveAxis(grid, ref position, halfSize, new Vector2(0f, rise));
                if (position.y - startY < rise - GeometryEpsilon)
                {
                    // Take any remaining horizontal room below the ceiling.
                    MoveAxis(grid, ref position, halfSize, new Vector2(nextX - position.x, 0f));
                    return;
                }
            }
        }

        private static void MoveAxis(TileLayer grid, ref Vector2 position, Vector2 halfSize, Vector2 displacement)
        {
            position += displacement * (Sweep(grid, position, halfSize, displacement, out TerrainHit hit) ? hit.Time : 1f);
        }

        private static void GetEntombedAxes(TileLayer grid, Vector2 position, Vector2 halfSize,
            out bool entombedX, out bool entombedY)
        {
            Vector2 min = position - halfSize;
            Vector2 max = position + halfSize;
            bool left = false, right = false, bottom = false, top = false;
            for (int x = Mathf.FloorToInt(min.x); x <= Mathf.FloorToInt(max.x); x++)
            {
                for (int y = Mathf.FloorToInt(min.y); y <= Mathf.FloorToInt(max.y); y++)
                {
                    if (!TryGetTerrainShape(grid, x, y, out TerrainShape shape)) continue;
                    float overlapLeft = Mathf.Max(min.x, x);
                    float overlapRight = Mathf.Min(max.x, x + 1f);
                    float surface = y + shape.TopOver(overlapLeft - x, overlapRight - x);
                    if (overlapRight - overlapLeft <= GeometryEpsilon || max.y <= y + GeometryEpsilon ||
                        min.y >= surface - GeometryEpsilon) continue;

                    left |= min.x > x && min.x < x + 1f && min.y < y + shape.TopAt(min.x - x) - GeometryEpsilon;
                    right |= max.x > x && max.x < x + 1f && min.y < y + shape.TopAt(max.x - x) - GeometryEpsilon;
                    bottom |= min.y > y && min.y < surface - GeometryEpsilon;
                    top |= max.y > y && max.y < surface - GeometryEpsilon;
                }
            }
            entombedX = left && right;
            entombedY = bottom && top;
        }

        private static bool IsBlocking(TileData tile) => tile.IsOutOfBounds || (tile.HasTile && tile.IsSolid);

        private static bool IsSolidTerrain(TileData tile) => tile.HasTile && tile.IsSolid &&
            tile.TileConfig is TerrainTileConfigSO { IsMultiTile: false };

        private static bool IsLowStep(TileLayer grid, int x, int y)
        {
            TileData neighbor = grid.GetTileData(x, y);
            // A platform continues the flat surface even though it allows passage from below.
            if (IsBlocking(neighbor) || (neighbor.HasTile && neighbor.TileConfig is PlatformTileConfigSO))
                return false;

            return IsSolidTerrain(grid.GetTileData(x, y - 1));
        }

        private static bool TryGetTerrainShape(TileLayer grid, int x, int y, out TerrainShape shape)
        {
            TileData tile = grid.GetTileData(x, y);
            shape = default;
            if (!IsBlocking(tile)) return false;

            if (!tile.IsOutOfBounds && !IsBlocking(grid.GetTileData(x, y + 1)) && IsSolidTerrain(tile) &&
                IsSolidTerrain(grid.GetTileData(x, y - 1)))
            {
                shape = new TerrainShape(IsLowStep(grid, x - 1, y), IsLowStep(grid, x + 1, y));
            }
            return true;
        }

        private readonly struct TerrainShape
        {
            public readonly bool LowLeft;
            public readonly bool LowRight;

            public TerrainShape(bool lowLeft, bool lowRight)
            {
                LowLeft = lowLeft;
                LowRight = lowRight;
            }

            public float Gradient => LowLeft && LowRight ? BumpRampGradient : RegularRampGradient;
            public float TopAt(float x) => TopOver(x, x);

            public float TopOver(float left, float right)
            {
                float height = 1f;
                if (LowLeft) height = Mathf.Min(height, right * Gradient);
                if (LowRight) height = Mathf.Min(height, (1f - left) * Gradient);
                return Mathf.Max(0f, height);
            }
        }

        private readonly struct TerrainHit
        {
            public readonly float Time;
            public readonly Vector2 Normal;
            public readonly Vector2Int Cell;
            public readonly TerrainShape Shape;

            public TerrainHit(float time, Vector2 normal, int x, int y, TerrainShape shape)
            {
                Time = time;
                Normal = normal;
                Cell = new Vector2Int(x, y);
                Shape = shape;
            }
        }

        private static bool Sweep(TileLayer grid, Vector2 position, Vector2 halfSize, Vector2 displacement,
            out TerrainHit nearest, bool hitInitialOverlap = false)
        {
            nearest = default;
            if (displacement.x == 0f && displacement.y == 0f) return false;

            Vector2 end = position + displacement;
            Vector2 min = Vector2.Min(position, end) - halfSize;
            Vector2 max = Vector2.Max(position, end) + halfSize;
            float bestTime = float.PositiveInfinity;
            for (int x = Mathf.CeilToInt(min.x) - 1; x <= Mathf.FloorToInt(max.x); x++)
            {
                for (int y = Mathf.CeilToInt(min.y) - 1; y <= Mathf.FloorToInt(max.y); y++)
                {
                    if (!TryGetTerrainShape(grid, x, y, out TerrainShape shape)) continue;
                    Vector2 local = position - new Vector2(x, y);
                    if (!SweepShape(shape, local, halfSize, displacement, hitInitialOverlap, out float time, out Vector2 normal))
                        continue;

                    // A true wall wins over a ramp when both are reached at the same instant.
                    if (time > bestTime || (time == bestTime && (normal.y != 0f || nearest.Normal.y == 0f))) continue;
                    bestTime = time;
                    nearest = new TerrainHit(time, normal, x, y, shape);
                }
            }
            return bestTime <= 1f;
        }

        private static bool SweepShape(TerrainShape shape, Vector2 position, Vector2 halfSize, Vector2 displacement,
            bool hitInitialOverlap, out float time, out Vector2 normal)
        {
            float entry = float.NegativeInfinity;
            float exit = float.PositiveInfinity;
            normal = default;
            time = 0f;

            // Clip the collider center against the tile's convex shape expanded by the collider's half extents.
            // The box axes are needed even when a slope ends in a point.
            if (!ClipFace(Vector2.left, 0f, position, halfSize, displacement, ref entry, ref exit, ref normal) ||
                !ClipFace(Vector2.right, 1f, position, halfSize, displacement, ref entry, ref exit, ref normal) ||
                !ClipFace(Vector2.down, 0f, position, halfSize, displacement, ref entry, ref exit, ref normal) ||
                !ClipFace(Vector2.up, 1f, position, halfSize, displacement, ref entry, ref exit, ref normal))
                return false;

            float gradient = shape.Gradient;
            if ((shape.LowLeft && !ClipFace(new Vector2(-gradient, 1f), 0f,
                    position, halfSize, displacement, ref entry, ref exit, ref normal)) ||
                (shape.LowRight && !ClipFace(new Vector2(gradient, 1f), gradient,
                    position, halfSize, displacement, ref entry, ref exit, ref normal)))
                return false;

            if (entry > 1f || exit <= 0f || entry >= exit ||
                (!hitInitialOverlap && entry < 0f)) return false;

            time = Mathf.Max(0f, entry);
            // At a ramp's low corner, the box plane and slope meet. Roundoff can select the box plane.
            float feetAtImpact = position.y + displacement.y * time - halfSize.y;
            if (normal.y == 0f && Mathf.Abs(feetAtImpact) <= GeometryEpsilon &&
                ((normal.x < 0f && shape.LowLeft) || (normal.x > 0f && shape.LowRight)))
                normal = new Vector2(normal.x * gradient, 1f);

            normal.Normalize();
            return true;
        }

        private static bool ClipFace(Vector2 face, float plane, Vector2 position, Vector2 halfSize,
            Vector2 displacement, ref float entry, ref float exit, ref Vector2 normal)
        {
            float expandedPlane = plane + Mathf.Abs(face.x) * halfSize.x + Mathf.Abs(face.y) * halfSize.y;
            float distance = Vector2.Dot(face, position) - expandedPlane;
            if (Mathf.Abs(distance) <= GeometryEpsilon) distance = 0f;
            float speed = Vector2.Dot(face, displacement);
            if (speed == 0f) return distance < 0f;

            float time = -distance / speed;
            if (speed > 0f)
                exit = Mathf.Min(exit, time);
            else if (time >= entry)
            {
                entry = time;
                normal = face;
            }
            return entry < exit;
        }

        private static bool TryFindPlatformRow(TileLayer grid, float centerX, float halfWidth, float minHeight,
            float maxHeight, int? ignoredRow, out int row)
        {
            int minX = Mathf.FloorToInt(centerX - halfWidth + ContactInset);
            int maxX = Mathf.FloorToInt(centerX + halfWidth - ContactInset);
            int firstRow = Mathf.FloorToInt(maxHeight - PlatformTileConfigSO.SurfaceHeight);
            int lastRow = Mathf.CeilToInt(minHeight - PlatformTileConfigSO.SurfaceHeight);
            for (int y = firstRow; y >= lastRow; y--)
            {
                if (y == ignoredRow) continue;

                for (int x = minX; x <= maxX; x++)
                {
                    TileData tile = grid.GetTileData(x, y);
                    if (!tile.HasTile || tile.TileConfig is not PlatformTileConfigSO) continue;

                    row = y;
                    return true;
                }
            }

            row = default;
            return false;
        }

        public static bool TryGetLadderTopSupport(TileLayer grid, Vector2 position, Vector2 size, out Vector2Int rung)
        {
            float feet = position.y - size.y * 0.5f;
            int surface = Mathf.FloorToInt(feet);
            if (feet - surface <= SKIN_SIZE)
                return TryFindLadderTop(grid, position.x, size.x * 0.5f, surface - 1, out rung);

            rung = default;
            return false;
        }

        private static bool TryFindLadderTop(TileLayer grid, float centerX, float halfWidth, int y, out Vector2Int rung)
        {
            int minX = Mathf.FloorToInt(centerX - halfWidth + ContactInset);
            int maxX = Mathf.FloorToInt(centerX + halfWidth - ContactInset);
            int centerCell = Mathf.FloorToInt(centerX);
            if (LadderTileConfigSO.IsTopRung(grid, centerCell, y))
            {
                rung = new Vector2Int(centerCell, y);
                return true;
            }

            for (int x = minX; x <= maxX; x++)
            {
                if (x == centerCell || !LadderTileConfigSO.IsTopRung(grid, x, y)) continue;
                rung = new Vector2Int(x, y);
                return true;
            }

            rung = default;
            return false;
        }

        public static void CheckOverlap(List<Entity> entities)
        {
            for (int i = 0; i < entities.Count; i++)
            {
                Entity first = entities[i];
                if (first == null) continue;

                for (int j = i + 1; j < entities.Count; j++)
                {
                    Entity second = entities[j];
                    if (second == null) continue;

                    if (!Overlaps(first, second)) continue;

                    first.OnEntityOverlap(second);
                    if (first == null) break;
                    if (second != null)
                    {
                        second.OnEntityOverlap(first);
                    }
                }
            }
        }

        private static bool Overlaps(Entity first, Entity second)
        {
            // Return on the first contact so piercing projectiles and touch damage
            // still see one entity even when multiple segments overlap.
            for (int i = 0; i < first.HitboxCount; i++)
            {
                var a = first.Hitbox(i);
                for (int j = 0; j < second.HitboxCount; j++)
                {
                    var b = second.Hitbox(j);
                    if (IsOverlapping(a.Center, a.Size, b.Center, b.Size)) return true;
                }
            }
            return false;
        }

        // Pure mathematical evaluation: checks if two rectangular boundary definitions intersect
        public static bool IsOverlapping(float b1Left, float b1Right, float b1Bottom, float b1Top, float b2Left, float b2Right, float b2Bottom, float b2Top)
        {
            return b1Right > b2Left && b1Left < b2Right && b1Top > b2Bottom && b1Bottom < b2Top;
        }

        public static bool IsOverlapping(Vector2 centerA, Vector2 sizeA, Vector2 centerB, Vector2 sizeB)
        {
            Vector2 halfA = sizeA * 0.5f;
            Vector2 halfB = sizeB * 0.5f;
            
            return IsOverlapping(
                centerA.x - halfA.x, centerA.x + halfA.x, centerA.y - halfA.y, centerA.y + halfA.y,
                centerB.x - halfB.x, centerB.x + halfB.x, centerB.y - halfB.y, centerB.y + halfB.y
            );
        }
    }
}
