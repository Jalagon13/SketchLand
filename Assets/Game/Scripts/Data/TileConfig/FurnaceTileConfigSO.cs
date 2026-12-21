using UnityEngine;
using UnityEngine.Tilemaps;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "TC_Furnace", menuName = "OceanGame/TileConfig/FurnaceTileConfigSO")]
    public sealed class FurnaceTileConfigSO : SpriteTileConfigSO
    {
        public const byte Off = 0;
        public const byte On = 1;

        [field: Header("Furnace Sprites")]
        [field: SerializeField] public Sprite OffSprite { get; private set; }
        [field: SerializeField] public Sprite OnSprite { get; private set; }

        private readonly Tile[] _drawTiles = new Tile[2];

        public override TileBase GetStateInterpretedTileForRendering(byte state)
        {
            int index = state == On ? On : Off;
            var sprite = index == On ? OnSprite : OffSprite;
            if (sprite == null) return DrawTile;

            var tile = _drawTiles[index];
            if (tile == null)
            {
                tile = CreateInstance<Tile>();
                tile.hideFlags = HideFlags.HideAndDontSave;
                tile.flags = TileFlags.LockAll;
                _drawTiles[index] = tile;
            }

            var source = DrawTile as AutoTile;
            tile.sprite = sprite;
            tile.gameObject = source != null ? source.m_DefaultGameObject : null;
            tile.colliderType = source != null ? source.m_DefaultColliderType : Tile.ColliderType.None;
            return tile;
        }

        private void OnDisable()
        {
            for (int i = 0; i < _drawTiles.Length; i++)
            {
                if (_drawTiles[i] == null) continue;
                if (Application.isPlaying) Destroy(_drawTiles[i]);
                else DestroyImmediate(_drawTiles[i]);
                _drawTiles[i] = null;
            }
        }
    }
}
