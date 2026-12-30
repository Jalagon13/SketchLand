using UnityEngine;

namespace SketchLand
{
    [DefaultExecutionOrder(10000)]
    public sealed class WorldRenderer : MonoBehaviour
    {
        [SerializeField] private TerrainChunkRenderer _terrain;

        [Header("Foreground")]
        [SerializeField] private SpriteTileRenderer _foregroundObjects;
        [SerializeField] private DamageOverlayRenderer _foregroundDamage;

        [Header("Background")]
        [SerializeField] private SpriteTileRenderer _backgroundObjects;
        [SerializeField] private DamageOverlayRenderer _backgroundDamage;

        private LiquidRenderer _water, _lava;
        private TileLayer _foreground;
        private TileLayer _background;
        private PlayerCamera _view;

        private bool _refreshRequested = true;
        private bool _refreshDamageRequested;

        private void OnEnable()
        {
            TileConfigSO.VisualsChanged += RequestRefresh;
            _refreshRequested = true;
        }

        private void OnDisable()
        {
            TileConfigSO.VisualsChanged -= RequestRefresh;

            Disconnect();
            ClearViews();

            _refreshRequested = true;
        }

        private void LateUpdate()
        {
            WorldManager world = WorldManager.Instance;
            PlayerCamera view = PlayerCamera.Instance;

            if (world == null || !world.IsWorldReady || view == null)
            {
                if (_foreground != null)
                {
                    Disconnect();
                    ClearViews();
                }

                return;
            }

            if (_foreground != world.Tiles.Foreground || _background != world.Tiles.Background || _view != view)
            {
                Disconnect();
                ClearViews();

                _foreground = world.Tiles.Foreground;
                _background = world.Tiles.Background;
                _view = view;

                _foreground.OnTileDataChanged += OnTileChanged;
                _water ??= new LiquidRenderer(transform, LiquidType.Water);
                _lava ??= new LiquidRenderer(transform, LiquidType.Lava);
                _foreground.OnTileDataChanged += _water.MarkDirty;
                _foreground.OnTileDataChanged += _lava.MarkDirty;
                _background.OnTileDataChanged += OnTileChanged;

                _foreground.OnBreakProgressChanged += RequestDamageRefresh;
                _background.OnBreakProgressChanged += RequestDamageRefresh;

                _view.OnVisibleTileBoundsChanged += OnBoundsChanged;

                RequestRefresh();
            }

            // Terrain checks its visible chunks each frame.
            // Only dirty chunks rebuild their meshes.
            _terrain.Render(world);
            _lava.Render(world.Liquids.Lava, view.CurrentVisibleTileBounds);
            _water.Render(world.Liquids.Water, view.CurrentVisibleTileBounds);

            if (!_refreshRequested && !_refreshDamageRequested)
                return;

            bool refreshGeometry = _refreshRequested;
            _refreshRequested = false;
            _refreshDamageRequested = false;

            RectInt bounds = _view.CurrentVisibleTileBounds;

            if (refreshGeometry)
            {
                _backgroundObjects.Render(_background, bounds);
                _foregroundObjects.Render(_foreground, bounds, _background);
            }

            _backgroundDamage.Render(_background, bounds, _backgroundObjects.Tilemap, background: true, refreshGeometry: refreshGeometry);
            _foregroundDamage.Render(_foreground, bounds, _foregroundObjects.Tilemap, background: false, refreshGeometry: refreshGeometry);
        }

        public void RequestRefresh()
        {
            _refreshRequested = true;
        }

        private void RequestDamageRefresh() => _refreshDamageRequested = true;

        private void OnTileChanged(Vector2Int position)
        {
            RequestRefresh();
        }

        private void OnBoundsChanged(RectInt oldBounds, RectInt newBounds)
        {
            RequestRefresh();
        }

        private void Disconnect()
        {
            if (_foreground != null)
            {
                _foreground.OnTileDataChanged -= OnTileChanged;
                _foreground.OnTileDataChanged -= _water.MarkDirty;
                _foreground.OnTileDataChanged -= _lava.MarkDirty;
                _foreground.OnBreakProgressChanged -= RequestDamageRefresh;
            }

            if (_background != null)
            {
                _background.OnTileDataChanged -= OnTileChanged;
                _background.OnBreakProgressChanged -= RequestDamageRefresh;
            }

            if (_view != null)
            {
                _view.OnVisibleTileBoundsChanged -= OnBoundsChanged;
            }

            _foreground = null;
            _background = null;
            _view = null;
        }

        private void OnDestroy()
        {
            _water?.Dispose();
            _lava?.Dispose();
        }

        private void ClearViews()
        {
            _water?.Clear();
            _lava?.Clear();
            if (_terrain != null)
                _terrain.Clear();

            if (_foregroundObjects != null)
                _foregroundObjects.Clear();

            if (_backgroundObjects != null)
                _backgroundObjects.Clear();

            if (_foregroundDamage != null)
                _foregroundDamage.Clear();

            if (_backgroundDamage != null)
                _backgroundDamage.Clear();
        }

        
    }
}
