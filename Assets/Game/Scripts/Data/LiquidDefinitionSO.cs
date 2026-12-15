using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    public enum LiquidType : byte { None, Water, Lava }

    [CreateAssetMenu(menuName = "SketchLand/Liquid Definition")]
    public sealed class LiquidDefinitionSO : ScriptableObject
    {
        [Header("Simulation")]
        [MinValue(0.01f)] public float SimulationSpeed = 1f;
        [Header("Movement relative to water")]
        [MinValue(0.01f)] public float HorizontalSpeed = 1f;
        [MinValue(0.01f)] public float AscentSpeed = 1f;
        [MinValue(0.01f)] public float SinkSpeed = 1f;
        [MinValue(0)] public float CurrentStrength = 1f;
        [Header("Contact")]
        [MinValue(0)] public int ContactDamage;
        [MinValue(0.01f)] public float DamageInterval = 1f;
        [Header("Appearance")]
        [ColorUsage(false)] public Color Tint = new(0.08f, 0.48f, 1f);
        [ColorUsage(false)] public Color DeepColor = new(0.0304f, 0.2352f, 0.51f);
        [ColorUsage(false)] public Color SurfaceColor = new(0.82f, 0.97f, 1f);
        [Range(0, 1)] public float Opacity = 0.62f;
        [ColorUsage(false)] public Color MapColor = new Color32(20, 94, 244, 255);
        [Header("Lighting")]
        [Range(0, 1)] public float LightIntensity;
        [ColorUsage(false)] public Color LightColor = Color.white;
    }
}
