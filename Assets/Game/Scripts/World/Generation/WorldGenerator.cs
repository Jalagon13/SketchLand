using System;
using UnityEngine;

namespace SketchLand
{
    public class WorldGenerator : MonoBehaviour
    {
        public event Action<float, string> OnWorldGenProgressed;

        [field: SerializeField] public WorldGenPipelineSO CurrentWorldGenPreset { get; private set; }

        private bool _isGenerating;

        public void GenerateWorld()
        {
            if (CurrentWorldGenPreset == null)
            {
                Debug.LogError("[WorldGenerator] No WorldGenPipelineSO assigned!");
                return;
            }

            if (_isGenerating || WorldManager.Instance.IsWorldReady) return;

            int? seedOverride = null;
#if UNITY_EDITOR
            seedOverride = WorldGenerationDebugMap.ConsumeReloadSeed();
#endif
            _isGenerating = true;
            StartCoroutine(CurrentWorldGenPreset.RunGenPipelineRoutine(OnWorldGenComplete, OnWorldGenProgress, seedOverride));
        }

        private void OnWorldGenProgress(float progress, string stepName)
        {
            // Update UI loading bars or log progress
            // Debug.Log($"[WorldGen Progress] {progress * 100:F0}% - Current Step: {stepName}");

            OnWorldGenProgressed?.Invoke(progress, stepName);
        }

        private void OnWorldGenComplete(WorldGenContext context)
        {
            Debug.Log($"[WorldGen Complete] Finished generating world ({context.Width}x{context.Height}) with seed: {context.Seed}");

            _isGenerating = false;
            WorldManager.Instance.LoadGeneratedWorld(context);
        }
    }
}