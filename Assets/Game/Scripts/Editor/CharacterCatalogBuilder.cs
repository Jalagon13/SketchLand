using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine.SceneManagement;

namespace SketchLand
{
    public sealed class CharacterCatalogBuilder : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var registry in root.GetComponentsInChildren<GameDataRegistry>(true))
                    registry.BakeCharacters();
        }
    }
}
