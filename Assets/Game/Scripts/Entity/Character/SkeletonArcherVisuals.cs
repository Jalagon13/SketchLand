using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    // Each stroke is rigidly attached to its animated bone. Round caps overlap at the
    // joints, keeping the silhouette connected even on the bow's tight elbow bend.
    public sealed class SkeletonArcherVisuals : MonoBehaviour
    {
        [SerializeField] private Transform _hip, _spine, _head;
        [SerializeField] private Transform[] _limbs;
        [SerializeField] private Material _material;
        private static Sprite _limb, _ribs, _neck, _skull, _eyes;
        private static readonly Color Bone = new Color32(167, 167, 167, 255);
        private static readonly Color Ink = new Color32(17, 14, 19, 255);

        private void Awake()
        {
            if (!_limb) BuildSprites();
            foreach (var bone in _limbs)
            {
                var end = bone.GetChild(0).localPosition;
                var stroke = Add(bone, _limb, Bone, 1);
                stroke.localRotation = Quaternion.FromToRotation(Vector3.right, end);
                stroke.localScale = new Vector3(end.magnitude / 0.25f, 1f, 1f);
            }
            Add(_hip, _ribs, Bone, 0);
            Add(_spine, _neck, Bone, 0);

            // Local +X follows the head bone upward. Tip the face toward the bow.
            Transform face = Add(_head, _skull, Bone, 2);
            face.localPosition = new Vector3(0.24f, -0.012f);
            face.localRotation = Quaternion.Euler(0f, 0f, -99f);
            face.localScale = new Vector3(1.14f, 1.19f, 1f);
            Add(face, _skull, Color.white, 3).localScale = new Vector3(0.755f, 0.73f, 1f);
            Add(face, _eyes, Ink, 4);
        }

        private Transform Add(Transform parent, Sprite sprite, Color color, int order)
        {
            var renderer = new GameObject(sprite.name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent, false);
            renderer.sprite = sprite;
            renderer.sharedMaterial = _material;
            renderer.color = color;
            renderer.sortingOrder = order;
            return renderer.transform;
        }

        private static void BuildSprites()
        {
            var pen = new Pen();
            pen.Stroke(Vector2.zero, new Vector2(0.25f, 0));
            _limb = pen.Finish("Limb");
            pen.Stroke(new Vector2(0.08f, 0), new Vector2(0.18f, 0));
            _neck = pen.Finish("Neck");

            // Leave a straight waist below the ribs. The spine pivot is 0.375 units above the hip.
            const float ribStart = 0.14f;
            const float ribEnd = 0.455f;
            Vector2 last = new(ribStart, 0f);
            pen.Stroke(Vector2.zero, last);
            for (int i = 1; i <= 48; i++)
            {
                float t = i / 48f;
                float sway = Mathf.Sin(t * Mathf.PI * 4f) * Mathf.SmoothStep(0f, 1f, Mathf.Min(t, 1f - t) * 6f);
                Vector2 next = new(Mathf.Lerp(ribStart, ribEnd, t), 0.105f * sway);
                pen.Stroke(last, next);
                last = next;
            }
            _ribs = pen.Finish("Ribs");

            // Rounded cranium with a short, tapered jaw.
            pen.Fan(Vector2.zero, new Vector2[] {
                new(-.244f,-.056f), new(-.238f,.023f), new(-.214f,.096f), new(-.172f,.151f),
                new(-.119f,.191f), new(-.053f,.214f), new(.016f,.217f), new(.087f,.202f),
                new(.149f,.17f), new(.197f,.121f), new(.23f,.061f), new(.246f,-.009f),
                new(.244f,-.07f), new(.224f,-.104f), new(.19f,-.124f), new(.122f,-.13f),
                new(.098f,-.14f), new(.078f,-.194f), new(.047f,-.21f), new(-.038f,-.21f),
                new(-.071f,-.195f), new(-.091f,-.143f), new(-.115f,-.133f), new(-.184f,-.129f),
                new(-.221f,-.11f), new(-.238f,-.091f)
            });
            _skull = pen.Finish("Skull");
            pen.Dot(new Vector2(-.028f, .026f), .052f);
            pen.Dot(new Vector2(.097f, .008f), .041f);
            _eyes = pen.Finish("Eyes");
        }

        // Build shared vector sprites in a one-unit square; no per-frame mesh updates.
        private sealed class Pen
        {
            private readonly List<Vector2> _points = new();
            private readonly List<ushort> _indices = new();
            private readonly Vector2[] _circle = new Vector2[16];

            public void Dot(Vector2 center, float radius)
            {
                for (int i = 0; i < _circle.Length; i++)
                {
                    float a = -2f * Mathf.PI * i / _circle.Length;
                    _circle[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                }
                Fan(center, _circle);
            }

            public void Stroke(Vector2 start, Vector2 end)
            {
                const float radius = 0.0436f;
                if (_points.Count == 0) Dot(start, radius);
                Vector2 normal = Vector2.Perpendicular(end - start).normalized * radius;
                Fan((start + end) / 2f, new[] { start + normal, end + normal, end - normal, start - normal });
                Dot(end, radius);
            }

            public void Fan(Vector2 center, Vector2[] outline)
            {
                ushort first = (ushort)_points.Count;
                _points.Add(center);
                for (int i = 0; i < outline.Length; i++)
                {
                    _points.Add(outline[i]);
                    _indices.Add(first);
                    _indices.Add((ushort)(first + 1 + i));
                    _indices.Add((ushort)(first + 1 + (i + 1) % outline.Length));
                }
            }

            public Sprite Finish(string name)
            {
                var white = Texture2D.whiteTexture;
                float size = white.width;
                var sprite = Sprite.Create(white, new Rect(0, 0, size, size), Vector2.one * .5f, size, 0, SpriteMeshType.FullRect);
                sprite.name = name;
                for (int i = 0; i < _points.Count; i++)
                    _points[i] = (_points[i] + Vector2.one * .5f) * size;
                sprite.OverrideGeometry(_points.ToArray(), _indices.ToArray());
                _points.Clear();
                _indices.Clear();
                return sprite;
            }
        }
    }
}
