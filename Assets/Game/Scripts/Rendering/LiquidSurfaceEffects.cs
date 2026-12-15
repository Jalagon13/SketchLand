using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    // Local visual feedback from rendered positions, including interpolated network entities.
    internal sealed class LiquidSurfaceEffects
    {
        private struct Track
        {
            public Vector2 Position;
            public float LastSplash;
        }

        private Dictionary<Entity, Track> _previous = new();
        private Dictionary<Entity, Track> _current = new();
        private static readonly int Splashes = Shader.PropertyToID("_Splashes");
        private static readonly int SplashCount = Shader.PropertyToID("_SplashCount");
        private static readonly int RippleTime = Shader.PropertyToID("_RippleTime");
        private const float Lifetime = 1.25f;
        private readonly Vector4[] _splashes = new Vector4[12];
        private int _count;

        public void Clear(Material material)
        {
            _previous.Clear();
            _current.Clear();
            _count = 0;
            material.SetInt(SplashCount, 0);
        }

        public void Update(LiquidLayer liquid, RectInt bounds, Material material)
        {
            float now = Time.time;
            int expired = 0;
            while (expired < _count && now - _splashes[expired].z >= Lifetime) expired++;
            if (expired > 0)
            {
                _count -= expired;
                System.Array.Copy(_splashes, expired, _splashes, 0, _count);
            }

            int before = _count;
            var manager = EntityManager.Instance;
            _current.Clear();
            if (manager != null)
            {
                var entities = manager.Entities;
                for (int i = 0; i < entities.Count; i++)
                {
                    Entity entity = entities[i];
                    if (entity == null) continue;
                    Vector2 position = entity.transform.position;
                    Vector2 size = entity.ColliderSize;
                    if (size.x <= 0 || size.y <= 0 || !bounds.Contains(Vector2Int.FloorToInt(position))) continue;
                    if (!_previous.TryGetValue(entity, out Track track))
                        track = new Track { Position = position, LastSplash = -1 };
                    Vector2 travel = position - track.Position;
                    if (travel.sqrMagnitude > 0.000001f && travel.sqrMagnitude < 16f && Time.deltaTime > 0)
                        Trace(liquid, ref track, travel, size, now);
                    track.Position = position;
                    _current[entity] = track;
                }
            }
            (_previous, _current) = (_current, _previous);
            // Animate on the same clock used to record contact, even on a settled mesh.
            if (_count > 0) material.SetVector(RippleTime, new Vector4(now, Lifetime, 0, 0));
            if (expired == 0 && before == _count) return;
            material.SetInt(SplashCount, _count);
            if (_count > 0) material.SetVectorArray(Splashes, _splashes);
        }

        private void Trace(LiquidLayer liquid, ref Track track, Vector2 travel, Vector2 size, float now)
        {
            // Only an initially dry collider can enter. This also excludes
            // upward crossings from below and movement along the liquidline.
            if (_count == _splashes.Length || now - track.LastSplash < 0.09f ||
                liquid.Grid.Sample(track.Position, size).depth > 0f) return;

            // Sweep in short steps so a fast projectile cannot skip the surface.
            float distance = travel.magnitude;
            int steps = Mathf.CeilToInt(distance / 0.2f);
            Vector2 half = size * 0.5f;
            for (int step = 1; step <= steps; step++)
            {
                Vector2 center = track.Position + travel * (step / (float)steps);
                float bottom = center.y - half.y - Mathf.Max(0f, travel.y / steps);
                float top = center.y + half.y - Mathf.Min(0f, travel.y / steps);
                for (int x = Mathf.FloorToInt(center.x - half.x); x <= Mathf.FloorToInt(center.x + half.x); x++)
                for (int y = Mathf.FloorToInt(bottom) - 1; y <= Mathf.FloorToInt(top); y++)
                {
                    float fill = liquid.Fill(x, y);
                    if (fill <= 0 || liquid.Amount(x, y + 1) > 0 || (fill >= 0.99f && !liquid.Open(x, y + 1))) continue;
                    float surface = y + fill;
                    if (bottom >= surface || top <= surface) continue;
                    float speed = distance / Mathf.Max(Time.deltaTime, Time.fixedDeltaTime);
                    float scale = Mathf.Clamp(Mathf.Sqrt(size.x * size.y), 0.35f, 1.2f);
                    float strength = scale * Mathf.Clamp(speed * 0.11f, 0.22f, 1f);
                    // Center the impact on the body when it spans two wet tiles.
                    int middle = Mathf.FloorToInt(center.x);
                    float impactX = liquid.Amount(middle, y) > 0 ? center.x : Mathf.Clamp(center.x, x, x + 1);
                    _splashes[_count++] = new Vector4(impactX, surface, now, strength);
                    track.LastSplash = now;
                    return;
                }
            }
        }
    }
}
