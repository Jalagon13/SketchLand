using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New CrafterTileConfigSO", menuName = "OceanGame/TileConfig/CrafterTileConfigSO")]
    public sealed class CrafterTileConfigSO : SpriteTileConfigSO
    {
        [field: Header("Crafting")]
        [field: SerializeField] public string StationName { get; private set; }
        [field: SerializeField] public int CraftingSortOrder { get; private set; }
        [field: SerializeField] public List<RecipeSO> Recipes { get; private set; } = new();
    }
}
