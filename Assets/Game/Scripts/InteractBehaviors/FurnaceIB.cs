using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class FurnaceIB : CrafterIB
    {
        [field: SerializeField] public List<FurnaceRecipeSO> Recipes { get; private set; } = new();
    }
}
