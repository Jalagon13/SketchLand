using UnityEngine;
using UnityEngine.Rendering;

namespace SketchLand
{
    public sealed class WormBody : MonoBehaviour
    {
        [SerializeField] private Transform _head;
        [SerializeField] private SpriteRenderer[] _rings;
        [SerializeField, Min(0.02f)] private float _debrisInterval = 0.045f;
        private ParticleSystem _debris;
        private float _debrisTimer;
        private readonly System.Random _random = new();

        private WormRootState _settings;
        private Vector2[] _from, _to;
        private float _facing;

        internal void ReleaseChain()
        {
            if (_debris) _debris.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            _debrisTimer = 0f;
            _settings = null;
        }

        internal bool ResetChain(ServerCharacter worm, WormRootState settings)
        {
            if (!_head || _rings == null || _rings.Length == 0) return false;
            foreach (var ring in _rings)
                if (!ring || !ring.sprite) return false;

            int count = _rings.Length;
            _settings = settings;
            worm.BodySegments = new (Vector2, Vector2)[count];
            if (_to == null || _to.Length != count + 1)
            {
                _from = new Vector2[count + 1];
                _to = new Vector2[count + 1];
            }

            _facing = worm.FacingDirection;
            Vector2 behind = worm.Velocity.sqrMagnitude > 0.0001f
                ? -worm.Velocity.normalized : Vector2.left * _facing;
            _from[0] = _to[0] = worm.transform.position;
            for (int i = 0; i < count; i++)
            {
                var ring = _rings[i];
                Vector2 size = Vector2.Scale(ring.sprite.bounds.size, ring.transform.localScale) * 0.9f;
                Vector2 center = _to[i] + behind * settings.SegmentSpacing;
                _from[i + 1] = _to[i + 1] = center;
                worm.BodySegments[i] = (center, size);
            }
            _head.localRotation = Quaternion.identity;
            Render(1f);
            return true;
        }

        internal void Follow(ServerCharacter worm)
        {
            (_from, _to) = (_to, _from);
            _facing = worm.FacingDirection;
            _to[0] = worm.transform.position;
            float spacing = _settings.SegmentSpacing;
            for (int i = 1; i < _to.Length; i++)
            {
                // Keep the bend from the previous pose, but enforce the link length every tick.
                Vector2 offset = _from[i] - _to[i - 1];
                if (offset.sqrMagnitude < 0.000001f) offset = _from[i] - _from[i - 1];
                _to[i] = _to[i - 1] + offset.normalized * spacing;
                worm.BodySegments[i - 1].Center = _to[i];
            }
        }

        private void LateUpdate()
        {
            if (_settings == null) return;
            // Interpolate world poses, leaving gameplay hitboxes on the physics tick.
            Render(Mathf.Clamp01((float)((Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime)));
            _debrisTimer -= Time.deltaTime;
            if (_debrisTimer > 0f || Time.deltaTime <= 0f) return;
            _debrisTimer = Mathf.Max(0f, _debrisTimer + _debrisInterval);
            var world = WorldManager.Instance;
            if (!world || world.Tiles == null) return;
            ScatterDebris(world.Tiles.Foreground, _head.position, 3);
            foreach (var ring in _rings)
                ScatterDebris(world.Tiles.Foreground, ring.transform.position, 2);
        }

        private void ScatterDebris(TileLayer grid, Vector2 position, int count)
        {
            var tile = grid.GetTileData(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
            if (!tile.HasTile || !tile.IsSolid) return;

            if (!_debris) CreateDebris();
            if (!_debris.isPlaying) _debris.Play(false);
            Color ground = tile.TileConfig.MapColor;
            for (int i = 0; i < count; i++)
            {
                float angle = Range(0f, 2f * Mathf.PI);
                Vector2 outward = new(Mathf.Cos(angle), Mathf.Sin(angle));
                var chip = new ParticleSystem.EmitParams
                {
                    position = position + outward * Range(0.03f, 0.17f),
                    velocity = outward * Range(0.7f, 2.1f) + Vector2.up * 0.8f,
                    startSize = Range(0.045f, 0.105f),
                    startLifetime = Range(0.10f, 0.19f),
                    rotation = Range(0f, 90f),
                    startColor = Color.Lerp(ground, i == 0 ? Color.black : Color.white, Range(0.35f, 0.65f))
                };
                _debris.Emit(chip, 1);
            }
        }

        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)_random.NextDouble());

        private void CreateDebris()
        {
            var root = new GameObject("Burrowing debris");
            root.transform.SetParent(transform, false);
            // Escape the worm's sorting group so only the chips draw above foreground terrain.
            var group = root.AddComponent<SortingGroup>();
            group.sortAtRoot = true;
            group.sortingOrder = 3;
            _debris = root.AddComponent<ParticleSystem>();
            _debris.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _debris.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 96;
            // SketchLand uses custom physics, so project-wide gravity is zero.
            var force = _debris.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.y = -16f;
            var emission = _debris.emission;
            emission.enabled = false;
            var shape = _debris.shape;
            shape.enabled = false;
            var size = _debris.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            root.GetComponent<ParticleSystemRenderer>().sharedMaterial = _rings[0].sharedMaterial;
        }

        private void Render(float alpha)
        {
            _head.position = Vector2.Lerp(_from[0], _to[0], alpha);
            _head.localScale = new Vector3(-_facing, 1, 1);
            float blend = 1f - Mathf.Exp(-22f * Time.deltaTime);
            float pitch = Mathf.Clamp((_to[0].y - _from[0].y) / Time.fixedDeltaTime * 2f, -16f, 16f);
            _head.localRotation = Quaternion.Slerp(_head.localRotation, Quaternion.Euler(0, 0, pitch * _facing), blend);
            // Interpolate directions so the visible chain cannot shorten between physics ticks.
            Vector2 center = _head.position;
            float spacing = _settings.SegmentSpacing;
            for (int i = 1; i < _to.Length; i++)
            {
                Vector2 previous = _from[i] - _from[i - 1];
                Vector2 current = _to[i] - _to[i - 1];
                Vector2 offset = Vector2.Lerp(previous, current, alpha);
                if (offset.sqrMagnitude < 0.000001f) offset = current;
                center += offset.normalized * spacing;
                _rings[i - 1].transform.position = center;
            }
        }
    }
}
