using System;
using System.Collections;
using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    public class SurfaceHeightMapStep : WorldGenStep
    {
        [Serializable]
        private struct FormationSettings
        {
            [Min(0f), Tooltip("Relative frequency among formations. Zero disables this formation.")]
            public float Frequency;
            [Tooltip("Minimum and maximum footprint in tiles.")]
            public Vector2Int Width;
            [Tooltip("Minimum and maximum height or depth in tiles. For clearings, this is the maximum leveling adjustment.")]
            public Vector2 Relief;

            public FormationSettings(float frequency, int minWidth, int maxWidth, float minRelief, float maxRelief)
            {
                Frequency = frequency;
                Width = new Vector2Int(minWidth, maxWidth);
                Relief = new Vector2(minRelief, maxRelief);
            }
        }

        // The order matches the settings array in Execute.
        private enum Formation { Hill, Plateau, Cliff, Outcrop, Clearing, Mountain }

        [Header("Base Surface")]
        [SerializeField, MinValue(0f)] private float _amplitude = 20f;
        [SerializeField, Min(0f)] private float _frequency = 0.01f;

        [Header("Forest Formations")]
        [SerializeField, Tooltip("Minimum and maximum number of ordinary columns between formations.")]
        private Vector2Int _formationSpacing = new Vector2Int(5, 18);
        [SerializeField, Min(0), Tooltip("Keep formations this many tiles from the center spawn column.")]
        private int _spawnClearance = 14;
        [SerializeField] private FormationSettings _rollingHills = new FormationSettings(5.2f, 26, 66, 5f, 12f);
        [SerializeField] private FormationSettings _plateaus = new FormationSettings(2f, 32, 56, 5f, 9f);
        [SerializeField] private FormationSettings _cliffs = new FormationSettings(1f, 17, 29, 3f, 5f);
        [SerializeField] private FormationSettings _outcrops = new FormationSettings(2.5f, 8, 15, 2f, 4f);
        [SerializeField] private FormationSettings _clearings = new FormationSettings(2f, 24, 44, 8f, 14f);
        [SerializeField] private FormationSettings _mountains = new FormationSettings(1.5f, 46, 72, 11f, 20f);

        [Header("Surface Roughness")]
        [SerializeField, MinValue(0f), Tooltip("Strength of local height changes in tiles. Zero disables detail noise.")]
        private float _roughnessAmplitude = 3f;
        [SerializeField, Min(0f), Tooltip("Higher values produce shorter, sharper bumps. Zero disables detail noise.")]
        private float _roughnessFrequency = 0.24f;
        [SerializeField, Min(0f), Tooltip("How quickly smooth and rugged stretches alternate. Zero applies full strength everywhere outside spawn.")]
        private float _roughnessVariationFrequency = 0.012f;

        public override IEnumerator Execute(WorldGenContext ctx)
        {
            // Preserve the two draws from the shared stream so later steps keep their starting random state.
            float offsetX = (float)ctx.Random.NextDouble() * 10000f;
            float offsetY = (float)ctx.Random.NextDouble() * 10000f;
            var random = new System.Random(ctx.Seed ^ 0x5F07E57);
            FormationSettings[] settings = { _rollingHills, _plateaus, _cliffs, _outcrops, _clearings, _mountains };

            float BaseHeight(int x) =>
                ctx.RoughSurfaceHeight + Mathf.PerlinNoise(x * _frequency + offsetX, offsetY) * _amplitude;

            int columnsPerFrame = Mathf.Max(1, ctx.GenColumnsPerFrame);
            int spawnClearance = Mathf.Clamp(_spawnClearance, 0, ctx.Width / 2);
            int spawnStart = ctx.Width / 2 - spawnClearance;
            int spawnEnd = ctx.Width / 2 + spawnClearance + 1;
            int formationStart = 0;
            int formationEnd = 0;
            int nextFormation = 0;
            Formation formation = Formation.Hill;
            float anchorHeight = 0f;
            float relief = 0f;
            float peak = 0.5f;
            bool mirrored = false;
            int previousHeight = 0;

            for (int x = 0; x < ctx.Width; x++)
            {
                if (x == nextFormation)
                {
                    int sectionEnd = x < spawnStart ? spawnStart : ctx.Width;
                    int selection = x >= spawnStart && x < spawnEnd
                        ? -1
                        : SelectFormation(settings, sectionEnd - x, random);
                    if (selection < 0)
                    {
                        nextFormation = x < spawnEnd ? spawnEnd : ctx.Width;
                    }
                    else
                    {
                        formation = (Formation)selection;
                        FormationSettings selected = settings[selection];
                        int minWidth = Mathf.Max(5, selected.Width.x);
                        int maxWidth = Mathf.Clamp(selected.Width.y, minWidth, sectionEnd - x);
                        int width = SampleInclusive(random, minWidth, maxWidth);
                        formationStart = x;
                        formationEnd = x + width;
                        anchorHeight = BaseHeight(x + width / 2);
                        float minRelief = Mathf.Max(0f, selected.Relief.x);
                        relief = Mathf.Lerp(minRelief, Mathf.Max(minRelief, selected.Relief.y), (float)random.NextDouble());
                        peak = Mathf.Lerp(0.34f, 0.62f, (float)random.NextDouble());
                        mirrored = random.Next(2) == 0;

                        int minSpacing = Mathf.Max(1, _formationSpacing.x);
                        int maxSpacing = Mathf.Max(minSpacing, _formationSpacing.y);
                        int spacing = SampleInclusive(random, minSpacing, maxSpacing);
                        nextFormation = formationEnd + Mathf.Min(spacing, sectionEnd - formationEnd);
                    }
                }

                float height = BaseHeight(x);
                int spawnDistance = Mathf.Max(spawnStart - x, x - spawnEnd + 1);
                // Apply detail before shaping so clearings and plateau tops can still level it out.
                if (spawnDistance > 0 && _roughnessAmplitude > 0f && _roughnessFrequency > 0f)
                {
                    float variation = _roughnessVariationFrequency > 0f
                        ? Mathf.PerlinNoise(offsetX + x * _roughnessVariationFrequency, offsetY + 71f)
                        : 1f;
                    float strength = Ramp(variation, 0.25f, 0.75f) * Ramp(spawnDistance, 0f, 8f);
                    float detail = Mathf.PerlinNoise(offsetX + x * _roughnessFrequency, offsetY + 37f);
                    height += (detail * 2f - 1f) * _roughnessAmplitude * strength;
                }

                bool steepFace = false;
                if (x < formationEnd)
                {
                    float interval = 1f / (formationEnd - formationStart - 1);
                    float t = (x - formationStart) * interval;
                    float previousT = t - interval;
                    if (mirrored)
                    {
                        t = 1f - t;
                        previousT = 1f - previousT;
                    }

                    height = ShapeHeight(formation, height, anchorHeight, relief, peak, t, previousT, out steepFace);
                }

                int surfaceHeight = Mathf.Clamp(Mathf.RoundToInt(height), 0, ctx.Height - 1);
                if (x > 0 && !steepFace)
                {
                    int maxStep = spawnDistance <= 0 ? 1 : 3;
                    surfaceHeight = Mathf.Clamp(surfaceHeight, previousHeight - maxStep, previousHeight + maxStep);
                }

                ctx.SurfaceHeightMap[x] = surfaceHeight;
                previousHeight = surfaceHeight;
                if ((x + 1) % columnsPerFrame == 0) yield return null;
            }
        }

        private static int SelectFormation(FormationSettings[] settings, int availableWidth, System.Random random)
        {
            float total = 0f;
            for (int i = 0; i < settings.Length; i++)
            {
                if (CanPlace(settings[i], availableWidth))
                    total += settings[i].Frequency;
            }

            if (total <= 0f) return -1;

            double choice = random.NextDouble() * total;
            int lastCandidate = -1;
            for (int i = 0; i < settings.Length; i++)
            {
                if (!CanPlace(settings[i], availableWidth)) continue;
                lastCandidate = i;
                choice -= settings[i].Frequency;
                if (choice < 0d) return i;
            }

            return lastCandidate;
        }

        private static bool CanPlace(FormationSettings settings, int availableWidth) =>
            settings.Frequency > 0f && Mathf.Max(settings.Relief.x, settings.Relief.y) > 0f &&
            availableWidth >= Mathf.Max(5, settings.Width.x);

        private static int SampleInclusive(System.Random random, int min, int max) =>
            min + (int)(random.NextDouble() * ((double)max - min + 1));

        private static float ShapeHeight(Formation formation, float baseHeight, float anchor, float relief,
            float peak, float t, float previousT, out bool steepFace)
        {
            steepFace = false;
            switch (formation)
            {
                case Formation.Hill:
                    return baseHeight + relief * Shelf(t, peak, peak);

                case Formation.Plateau:
                    return Mathf.Lerp(baseHeight, anchor + relief, Shelf(t, peak - 0.12f, peak + 0.18f));

                case Formation.Cliff:
                    const float cliffEdge = 0.24f;
                    steepFace = CrossesEdge(t, previousT, cliffEdge);
                    float ledge = t >= cliffEdge ? Ramp(t, 1f, 0.49f) : 0f;
                    return Mathf.Lerp(baseHeight, anchor, Shelf(t, cliffEdge, 0.49f)) + relief * ledge;

                case Formation.Outcrop:
                    float shoulder = Shelf(t, 0.27f, 0.67f);
                    float crown = Shelf(t, peak - 0.04f, peak + 0.06f);
                    return baseHeight + relief * (0.35f * shoulder + 0.65f * crown);

                case Formation.Clearing:
                    float leveling = Mathf.Clamp(anchor - baseHeight, -relief, relief);
                    return baseHeight + leveling * Shelf(t, 0.22f, 0.78f);

                case Formation.Mountain:
                    float ridge = Mathf.Min(Mathf.InverseLerp(0f, peak, t), Mathf.InverseLerp(0.85f, peak, t));
                    float spur = Mathf.Min(Mathf.InverseLerp(0.45f, 0.78f, t), Mathf.InverseLerp(1f, 0.78f, t));
                    return baseHeight + relief * Mathf.Max(ridge, 0.68f * spur);

                default:
                    return baseHeight;
            }
        }

        private static float Shelf(float t, float flatStart, float flatEnd) =>
            Ramp(t, 0f, flatStart) * Ramp(t, 1f, flatEnd);

        private static float Ramp(float t, float from, float to) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

        private static bool CrossesEdge(float t, float previousT, float edge) =>
            (t >= edge) != (previousT >= edge);
    }
}
