using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New Furnace Recipe", menuName = "OceanGame/FurnaceRecipeSO")]
    public class FurnaceRecipeSO : ScriptableObject
    {
        [field: SerializeField] public ItemSO InputItem { get; private set; }
        [field: SerializeField] public ItemSO OutputItem { get; private set; }
        [field: SerializeField, Min(1)] public int OutputAmount { get; private set; } = 1;
        [field: SerializeField, Min(0.01f)] public float DurationSeconds { get; private set; } = 8f;
    }
}
