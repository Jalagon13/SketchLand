using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [DisallowMultipleComponent]
    public class StickFigureWardrobe : MonoBehaviour
    {
        private readonly Dictionary<int, EquippedWearable> _equippedItems = new();
        private readonly Dictionary<WearableVisualChannel, EquippedWearable> _channelWinners = new();
        private readonly List<(int EntryId, WearableVisualPiece Piece, Transform Bone)> _resolvedPieces = new();
        private readonly List<SpriteRenderer> _renderers = new();
        private int _nextHandleId;

        private readonly struct EquippedWearable
        {
            public readonly int Id;
            public readonly WearableItemSO Item;
            public readonly int SlotOrder;

            public EquippedWearable(int id, WearableItemSO item, int slotOrder)
            {
                Id = id;
                Item = item;
                SlotOrder = slotOrder;
            }

            public bool TakesPrecedenceOver(EquippedWearable other)
            {
                bool isArmor = Item is ArmorItemSO;
                if (isArmor != (other.Item is ArmorItemSO))
                    return !isArmor;
                if (SlotOrder != other.SlotOrder)
                    return SlotOrder < other.SlotOrder;
                return Id > other.Id;
            }
        }

        public WardrobeHandle EquipVisual(WearableItemSO item, int slotOrder = 0)
        {
            if (item == null)
                return default;

            int id = ++_nextHandleId;
            _equippedItems.Add(id, new EquippedWearable(id, item, slotOrder));
            ApplyVisuals();
            return new WardrobeHandle(this, id);
        }

        public bool UnequipVisual(WardrobeHandle handle)
        {
            if (!ReferenceEquals(handle.Owner, this) || !_equippedItems.Remove(handle.Id))
                return false;

            ApplyVisuals();
            return true;
        }

        private void ApplyVisuals()
        {
            // Hide immediately so replaced pieces do not overlap while Destroy is deferred.
            foreach (SpriteRenderer renderer in _renderers)
            {
                if (renderer == null)
                    continue;
                renderer.enabled = false;
                Destroy(renderer.gameObject);
            }
            _renderers.Clear();

            _channelWinners.Clear();
            _resolvedPieces.Clear();
            foreach (EquippedWearable entry in _equippedItems.Values)
            {
                if (entry.Item == null || entry.Item.Visuals == null)
                    continue;

                foreach (WearableVisualPiece piece in entry.Item.Visuals.Pieces)
                {
                    if (piece == null || piece.Sprite == null)
                        continue;

                    Transform bone = piece.FindBone(transform);
                    if (bone == null)
                    {
                        Debug.LogWarning($"Wearable '{entry.Item.name}' has an invalid bone path '{piece.BonePath}'.", this);
                        continue;
                    }

                    _resolvedPieces.Add((entry.Id, piece, bone));
                    if (piece.Channel != WearableVisualChannel.None &&
                        (!_channelWinners.TryGetValue(piece.Channel, out EquippedWearable winner) ||
                         entry.TakesPrecedenceOver(winner)))
                        _channelWinners[piece.Channel] = entry;
                }
            }

            var rigRenderer = GetComponent<SpriteRenderer>();
            foreach (var (entryId, piece, bone) in _resolvedPieces)
            {
                if (piece.Channel == WearableVisualChannel.None || _channelWinners[piece.Channel].Id == entryId)
                    _renderers.Add(piece.CreateRenderer(bone, rigRenderer));
            }
        }
    }
}
