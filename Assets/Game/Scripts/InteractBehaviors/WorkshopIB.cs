using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class WorkbenchIB : CrafterIB
    {
        [field: SerializeField] public List<RecipeSO> Recipes { get; private set; } = new();
    }
}
