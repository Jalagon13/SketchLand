using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New TileitemSO", menuName = "OceanGame/Item/TileItemSO")]
    public class TileItemSO : ItemSO
    {
        [field: Header("Tile Item Settings")]
        [field: SerializeField] public TileConfigSO PlaceTileDataSO { get; private set; }

        private WorldManager.LayerType PrimaryLayer => PlaceTileDataSO is TerrainTileConfigSO terrain
            ? terrain.PrimaryLayer : WorldManager.LayerType.Foreground;

        public override string GetDescription()
        {
            if (PlaceTileDataSO == null) return base.GetDescription();
            return string.IsNullOrWhiteSpace(Description) ? "Placeable" : $"{Description}<br>Placeable";
        }

        public override void OnPrimaryActionStarted(Player player)
        {
            PlacingManager.Instance.StartPlacing(this, PrimaryLayer);
        }

        public override void OnPrimaryActionHeld(Player player)
        {
            PlacingManager.Instance.TickPlacing(this, PrimaryLayer);
        }

        public override void OnPrimaryActionRelease(Player player)
        {
            PlacingManager.Instance.StopPlacing();
        }

        public override bool HasHeldSecondaryAction =>
            PlaceTileDataSO is TerrainTileConfigSO { Placement: TerrainTileConfigSO.PlacementMode.Both };

        public override void OnSecondaryActionStarted(Player player)
        {
            if (HasHeldSecondaryAction)
                PlacingManager.Instance.StartPlacing(this, WorldManager.LayerType.Background);
        }

        public override void OnSecondaryActionHeld(Player player) =>
            PlacingManager.Instance.TickPlacing(this, WorldManager.LayerType.Background);

        public override void OnSecondaryActionRelease(Player player) => PlacingManager.Instance.StopPlacing();
    }
}
