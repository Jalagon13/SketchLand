using UnityEngine;

namespace SketchLand
{
    public abstract class CraftingMenuUI : MonoBehaviour
    {
        public abstract bool TryInitialize(CrafterIB crafter, Vector2Int cell);
    }
}
