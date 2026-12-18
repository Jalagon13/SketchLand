using System;
using UnityEngine;

namespace SketchLand
{
    public sealed class WormBody : MonoBehaviour
    {
        [SerializeField] private Transform _head;
        [SerializeField] private SpriteRenderer[] _rings;

        private const float MinSample = 0.01f;
        private const float MaxStretch = 0.1f;
        private const float LinkSpacing = 0.42f;
        private struct SegmentMotion
        {
            public float Speed, Stretch, Drop, FallSpeed;
        }

        private WormRootState _settings;
        private Vector2[] _path;
        private int _newest, _sampleCount;
        private SegmentMotion[] _motion;
        private Vector2[] _from, _to;
        private float _facing;

        internal void ReleaseChain()
        {
            _settings = null;
            _sampleCount = 0;
        }

        internal bool ResetChain(ServerCharacter worm, WormRootState settings)
        {
            if (!_head || _rings == null || _rings.Length == 0) return false;
            foreach (var ring in _rings)
                if (!ring || !ring.sprite) return false;

            int count = _rings.Length;
            _settings = settings;
            worm.BodySegments = new (Vector2, Vector2)[count];
            if (_motion == null || _motion.Length != count)
            {
                _from = new Vector2[count + 1];
                _to = new Vector2[count + 1];
                _motion = new SegmentMotion[count];
            }
            else Array.Clear(_motion, 0, count);

            _facing = worm.FacingDirection;
            Vector2 head = worm.transform.position;
            float reach = 0f;
            float width = worm.ColliderSize.x;
            for (int i = 0; i < count; i++)
            {
                var ring = _rings[i];
                Vector2 size = Vector2.Scale(ring.sprite.bounds.size, ring.transform.localScale) * 0.9f;
                worm.BodySegments[i] = (head, size);
                reach += (width + size.x) * LinkSpacing * (1f + MaxStretch);
                width = size.x;
            }

            // Enough history for a fully stretched chain even at minimum sample spacing.
            int capacity = Mathf.CeilToInt(reach / MinSample) + 2;
            if (_path == null || _path.Length < capacity) _path = new Vector2[capacity];
            _newest = 0;
            _sampleCount = 2;
            _path[0] = head;
            _path[1] = head - Vector2.right * (_facing * reach);
            _head.localRotation = Quaternion.identity;
            Follow(worm, 0f);
            Array.Copy(_to, _from, _to.Length);
            Render(1f);
            return true;
        }

        internal void Follow(ServerCharacter worm, float dt)
        {
            (_from, _to) = (_to, _from);
            _facing = worm.FacingDirection;
            Vector2 head = worm.transform.position;
            _to[0] = head;
            if ((head - _path[_newest]).sqrMagnitude >= MinSample * MinSample)
            {
                _newest = _newest == 0 ? _path.Length - 1 : _newest - 1;
                _path[_newest] = head;
                _sampleCount = Mathf.Min(_sampleCount + 1, _path.Length);
            }

            // Spring along the route so inertia cannot cut corners or pull rings off ledges.
            float leaderSpeed = dt > 0f ? Vector2.Distance(head, _from[0]) / dt : 0f;
            Vector2 point = head;
            int cursor = 0;
            float width = worm.ColliderSize.x;
            for (int i = 0; i < _rings.Length; i++)
            {
                ref var motion = ref _motion[i];
                ref var part = ref worm.BodySegments[i];
                float link = (width + part.Size.x) * LinkSpacing;
                width = part.Size.x;
                if (dt > 0f)
                {
                    leaderSpeed = FollowSpeed(ref motion, leaderSpeed, link, dt);
                    link += motion.Stretch;
                }
                float remaining = link;
                while (cursor < _sampleCount)
                {
                    Vector2 sample = _path[(_newest + cursor) % _path.Length];
                    Vector2 delta = sample - point;
                    float length = delta.magnitude;
                    if (length > remaining)
                    {
                        point += delta * (remaining / length);
                        break;
                    }
                    remaining -= length;
                    point = sample;
                    cursor++;
                }

                // Gravity acts relative to the recorded arc. Tension limits the
                // sag, and terrain supports each ring without bouncing the chain.
                motion.FallSpeed += ServerCharacter.GravityForce * dt;
                float slack = Mathf.Max(0f, (worm.ColliderSize.y - part.Size.y) * 0.5f + 0.1f);
                float drop = Mathf.Min(slack, motion.Drop + motion.FallSpeed * dt);
                var floor = GridPhysics.MoveAndResolve(point, Vector2.down * drop, part.Size, 1f, stopOnImpact: true);
                motion.Drop = Mathf.Max(0f, point.y - floor.NewPosition.y);
                if (floor.TouchingBottom || drop >= slack) motion.FallSpeed = 0f;

                // Correct only the pose, never the path used by the next ring.
                Vector2 offset = floor.NewPosition - _to[i];
                part.Center = _to[i + 1] = _to[i] + Vector2.ClampMagnitude(offset, link);
            }

        }

        private float FollowSpeed(ref SegmentMotion motion, float leaderSpeed, float link, float dt)
        {
            // Match the preceding ring's speed first, then ease out any spacing error.
            float target = Mathf.Max(0f, leaderSpeed + motion.Stretch * _settings.SpacingResponse);
            motion.Speed = Mathf.Lerp(motion.Speed, target, 1f - Mathf.Exp(-_settings.SpeedResponse * dt));
            float next = motion.Stretch + (leaderSpeed - motion.Speed) * dt;

            // Keep silhouettes overlapping even on a hard hit. Pass the actual
            // distance travelled to the next ring, including any spacing correction.
            float stretch = Mathf.Clamp(next, -_settings.MaxCompression * link, MaxStretch * link);
            float speed = leaderSpeed + (motion.Stretch - stretch) / dt;
            motion.Stretch = stretch;
            return speed;
        }

        private void LateUpdate()
        {
            if (_settings == null) return;
            // Interpolate world poses, leaving gameplay hitboxes on the physics tick.
            Render(Mathf.Clamp01((float)((Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime)));
        }

        private void Render(float alpha)
        {
            _head.position = Vector2.Lerp(_from[0], _to[0], alpha);
            _head.localScale = new Vector3(-_facing, 1, 1);
            float blend = 1f - Mathf.Exp(-22f * Time.deltaTime);
            float pitch = Mathf.Clamp((_to[0].y - _from[0].y) / Time.fixedDeltaTime * 2f, -16f, 16f);
            _head.localRotation = Quaternion.Slerp(_head.localRotation, Quaternion.Euler(0, 0, pitch * _facing), blend);
            for (int i = 1; i < _to.Length; i++)
                _rings[i - 1].transform.position = Vector2.Lerp(_from[i], _to[i], alpha);
        }
    }
}
