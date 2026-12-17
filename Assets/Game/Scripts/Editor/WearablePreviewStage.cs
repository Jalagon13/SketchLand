using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SketchLand
{
    internal sealed class WearablePreviewStage : PreviewSceneStage
    {
        private const string PlayerPrefabPath = "Assets/Game/Content/Prefabs/Characters/Player_Prefab.prefab";
        public event System.Action Closing;
        public Transform Rig { get; private set; }

        protected override bool OnOpenStage()
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Transform source = player != null ? player.transform.Find("Visuals/PlayerRig") : null;
            if (source == null || !base.OnOpenStage())
                return false;

            var previewRoot = new GameObject("Player Wearable Preview");
            SceneManager.MoveGameObjectToScene(previewRoot, scene);
            previewRoot.transform.localScale = source.parent.lossyScale;
            Rig = Instantiate(source.gameObject, previewRoot.transform, false).transform;
            Rig.name = source.name;
            if (Rig.TryGetComponent(out StickFigureCurveRenderer curves))
                curves.RefreshNow();
            SceneVisibilityManager.instance.DisablePicking(previewRoot, true);
            return true;
        }

        protected override GUIContent CreateHeaderContent() => new("Wearable Preview");

        protected override void OnCloseStage()
        {
            Closing?.Invoke();
            Rig = null;
            base.OnCloseStage();
        }

        public void FramePlayer()
        {
            if (StageUtility.GetCurrentStage() != this)
                StageUtility.GoToStage(this, true);
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null)
                return;
            view.in2DMode = true;
            Bounds bounds = Rig.GetComponent<SpriteRenderer>().bounds;
            bounds.Expand(0.6f);
            view.Frame(bounds, true);
        }
    }
}
