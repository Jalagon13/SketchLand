using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public enum WearableVisualChannel
    {
        None = 0,
        Headwear = 1,
        Footwear = 2
    }

    [Serializable]
    public class WearableVisualData
    {
        [SerializeField] private List<WearableVisualPiece> _pieces = new();
        public IReadOnlyList<WearableVisualPiece> Pieces => _pieces;

        public void SetPieces(IEnumerable<WearableVisualPiece> pieces)
        {
            _pieces = new List<WearableVisualPiece>(pieces);
        }
    }

    [Serializable]
    public class WearableVisualPiece
    {
        [field: SerializeField] public Sprite Sprite { get; private set; }
        [field: SerializeField] public string BonePath { get; private set; }
        [field: SerializeField] public Vector3 LocalPosition { get; private set; }
        [field: SerializeField] public Quaternion LocalRotation { get; private set; }
        [field: SerializeField] public Vector3 LocalScale { get; private set; }
        [field: SerializeField] public int SortingOrder { get; private set; }
        [field: SerializeField] public WearableVisualChannel Channel { get; private set; }

        public WearableVisualPiece(Sprite sprite, string bonePath, Vector3 localPosition,
            Quaternion localRotation, Vector3 localScale, int sortingOrder, WearableVisualChannel channel)
        {
            Sprite = sprite;
            BonePath = bonePath;
            LocalPosition = localPosition;
            LocalRotation = localRotation;
            LocalScale = localScale;
            SortingOrder = sortingOrder;
            Channel = channel;
        }

        public Transform FindBone(Transform rig)
        {
            return string.IsNullOrEmpty(BonePath) ? null : rig.Find(BonePath);
        }

        public SpriteRenderer CreateRenderer(Transform bone, SpriteRenderer rigRenderer)
        {
            var piece = new GameObject(Sprite != null ? $"Wearable ({Sprite.name})" : "Wearable Sprite");
            piece.layer = bone.gameObject.layer;
            piece.transform.SetParent(bone, false);
            piece.transform.SetLocalPositionAndRotation(LocalPosition, LocalRotation);
            piece.transform.localScale = LocalScale;
            var renderer = piece.AddComponent<SpriteRenderer>();
            renderer.sprite = Sprite;
            renderer.sortingOrder = SortingOrder;
            if (rigRenderer != null)
            {
                renderer.sharedMaterial = rigRenderer.sharedMaterial;
                renderer.sortingLayerID = rigRenderer.sortingLayerID;
            }
            return renderer;
        }
    }
}
