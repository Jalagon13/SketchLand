using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public class Stat
    {
        private readonly float _baseAmount;
        private readonly List<StatModifier> _modifiers = new();

        private bool _dirty = true;
        private float _finalValue;

        public Stat(float baseAmount)
        {
            _baseAmount = baseAmount;
        }

        public void AddModifier(StatModifier modifier)
        {
            _modifiers.Add(modifier);
            _dirty = true;
        }

        public void RemoveModifier(StatModifier modifier)
        {
            if (_modifiers.Remove(modifier))
            {
                _dirty = true;
            }
        }

        public int GetValue() => Mathf.RoundToInt(GetFloatValue());

        public float GetFloatValue()
        {
            if (_dirty) Recalculate();
            return _finalValue;
        }

        private void Recalculate()
        {
            int flat = 0;
            float percent = 1f;

            foreach (var modifier in _modifiers)
            {
                if (modifier.Type == StatModifierType.Flat)
                {
                    flat += Mathf.RoundToInt(modifier.Value);
                }
                else if (modifier.Type == StatModifierType.Percent)
                {
                    percent += modifier.Value;
                }
            }

            _finalValue = (_baseAmount + flat) * percent;
            _dirty = false;
        }
    }
}
