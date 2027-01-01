using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New TerrainTileConfigSO", menuName = "OceanGame/TileConfig/TerrainTileConfigSO")]
    public class TerrainTileConfigSO : TileConfigSO
    {
        public enum PlacementMode { Both, ForegroundOnly, BackgroundOnly }

        [field: Header("Placement")]
        [field: Tooltip("Left click places on the selected layer. Both uses left click for foreground and right click for background.")]
        [field: SerializeField] public PlacementMode Placement { get; private set; } = PlacementMode.Both;

        public WorldManager.LayerType PrimaryLayer => Placement == PlacementMode.BackgroundOnly
            ? WorldManager.LayerType.Background : WorldManager.LayerType.Foreground;

        public override bool CanPlace(TileLayer foreground, TileLayer background, Vector2Int position, WorldManager.LayerType layer)
        {
            return (Placement == PlacementMode.Both || layer == PrimaryLayer)
                && base.CanPlace(foreground, background, position, layer);
        }

        [Header("Physics")]
        [Tooltip("Single-cell foreground tiles fall when disturbed without support.")]
        public bool AffectedByGravity;

        [Header("Lighting")]
        [Tooltip("Blocks natural daylight and applies normal terrain light loss. Disable for glass without changing collision.")]
        public bool BlocksLight = true;

        [Header("Terrain Fill")]
        public Texture2D FillTexture;
        public Color FillTint = Color.white;

        [Tooltip("World units covered by one complete texture repeat.")]
        public Vector2 TextureWorldSize = new(4f, 4f);

        public Vector2 TextureOffset = Vector2.zero;

        [Header("Terrain Outline")]
        public Color OutlineColor = new(0.06f, 0.05f, 0.04f, 1f);

        [Range(0.005f, 0.12f)]
        public float OutlineWidth = 0.04f;

        [Range(0f, 0.08f)]
        public float OutlineWobble = 0.025f;

        [Range(0.1f, 3f)]
        public float OutlineWavelength = 0.65f;

        [Header("Terrain Shape")]
        public const float MaxCornerSoftness = 1f;

        [Tooltip("How far outside corners, inside corners, and diagonal joins curve along a tile edge. Zero keeps foreground tiles square.")]
        [Range(0f, MaxCornerSoftness)]
        public float CornerSoftness = 0.1f;

        [Tooltip("Higher values win when two materials compete for a corner, including corners at surface steps.")]
        public int DiagonalJoinPriority;
    }
}
