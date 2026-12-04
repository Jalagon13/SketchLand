using System;

namespace SketchLand
{
    [Serializable]
    public class FlyRootState : CharacterRootState
    {
        public override CharacterRootState CreateInstance() => new FlyRootState();
    }
}
