using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Tilemaps;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New SpriteTileConfigSO", menuName = "OceanGame/TileConfig/SpriteTileConfigSO")]
    public class SpriteTileConfigSO : TileConfigSO
    {
        [field: Header("Harvesting")]
        [field: Tooltip("Also breaks instantly when hit by a combat swing or projectile.")]
        [field: SerializeField, FormerlySerializedAs("<BreakOnPlayerHit>k__BackingField")]
        public bool BreakOnAttackHit { get; private set; }

        [field: Header("Support")]
        [field: Tooltip("For single-cell tiles. Requires a solid foreground tile directly below this tile.")]
        [field: SerializeField] public bool RequiresSolidTileBelow { get; private set; }

        [field: Header("Sprite Rendering")]
        [field: SerializeField] public TileBase DrawTile { get; private set; }

        public override bool CanPlace(TileLayer foreground, TileLayer background, Vector2Int position, WorldManager.LayerType layer)
        {
            return base.CanPlace(foreground, background, position, layer) && HasRequiredSupport(foreground, position);
        }

        public override void OnSupportChanged(TileLayer foreground, TileLayer background, Vector2Int position)
        {
            if (!Indestructible && !HasRequiredSupport(foreground, position))
                foreground.DestroyTile(position.x, position.y);
        }

        private bool HasRequiredSupport(TileLayer foreground, Vector2Int position)
        {
            if (!RequiresSolidTileBelow || IsMultiTile) return true;

            var below = foreground.GetTileData(position.x, position.y - 1);
            return below.HasTile && below.IsSolid;
        }

        public virtual TileBase GetTileForRendering(TileLayer grid, TileLayer background, Vector2Int position, byte state)
        {
            return GetStateInterpretedTileForRendering(state);
        }

        public virtual TileBase GetStateInterpretedTileForRendering(byte state)
        {
            return DrawTile;
        }
    }
}
