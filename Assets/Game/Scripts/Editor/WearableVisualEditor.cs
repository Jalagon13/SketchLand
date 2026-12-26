using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.U2D.Animation;

namespace SketchLand
{
    internal sealed class WearableVisualEditor : EditorWindow
    {
        private sealed class DraftPiece
        {
            public string BonePath;
            public WearableVisualChannel Channel;
            public SpriteRenderer Renderer;
        }

        private readonly List<DraftPiece> _pieces = new();
        private List<string> _bonePaths;
        [SerializeField] private WearableItemSO _item;
        private WearablePreviewStage _stage;
        private HelpBox _status;
        private List<WearableVisualPiece> _closedDraft;

        internal static void Open(WearableItemSO item)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || item == null)
                return;

            var window = GetWindow<WearableVisualEditor>("Wearable Visuals");
            window.minSize = new Vector2(310, 260);
            if (window._item == item && window._stage != null && window._stage.Rig != null)
            {
                if (StageUtility.GetCurrentStage() != window._stage)
                    StageUtility.GoToStage(window._stage, true);
                return;
            }

            if (window._item != item && window.hasUnsavedChanges && !EditorUtility.DisplayDialog("Unsaved Wearable Visuals",
                "Discard the unsaved fitting before opening another item?", "Discard", "Keep Editing"))
                return;

            window.BeginFitting(item, window._item == item ? window._closedDraft : null);
        }

        private void BeginFitting(WearableItemSO item, List<WearableVisualPiece> draft)
        {
            string itemPath = AssetDatabase.GetAssetPath(item);
            ClosePreview();
            _item = item;
            _pieces.Clear();
            _stage = CreateInstance<WearablePreviewStage>();
            StageUtility.GoToStage(_stage, true);
            _item = AssetDatabase.LoadAssetAtPath<WearableItemSO>(itemPath);
            if (_stage == null || _stage.Rig == null || _item == null)
            {
                CreateGUI();
                return;
            }

            _stage.Closing += PreserveDraft;
            Transform rig = _stage.Rig;
            _bonePaths = rig.GetComponentsInChildren<SpriteSkin>(true)
                .SelectMany(skin => skin.boneTransforms)
                .Where(bone => bone != null && bone != rig && bone.IsChildOf(rig))
                .Select(bone => AnimationUtility.CalculateTransformPath(bone, rig))
                .Distinct()
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .ToList();

            foreach (WearableVisualPiece piece in draft ?? _item.Visuals.Pieces)
            {
                if (piece != null)
                    AddPiece(piece);
            }

            _closedDraft = null;
            hasUnsavedChanges = draft != null;
            saveChangesMessage = $"Save changes to {_item.name}?";
            CreateGUI();
            _stage.FramePlayer();

            if (_pieces.Count > 0)
                Selection.activeGameObject = _pieces[0].Renderer.gameObject;
        }

        private void OnEnable()
        {
            Undo.postprocessModifications += TrackTransformEdits;
        }

        private void OnDisable()
        {
            Undo.postprocessModifications -= TrackTransformEdits;
        }

        private void OnDestroy() => ClosePreview();

        private void ClosePreview()
        {
            if (_stage != null)
            {
                _stage.Closing -= PreserveDraft;
                if (StageUtility.GetCurrentStage() == _stage)
                    StageUtility.GoBackToPreviousStage();
            }
            _stage = null;
        }

        private void PreserveDraft()
        {
            _closedDraft = hasUnsavedChanges
                ? _pieces.Where(piece => piece.Renderer != null).Select(CapturePiece).ToList()
                : null;
            _stage = null;
            CreateGUI();
        }

        private UndoPropertyModification[] TrackTransformEdits(UndoPropertyModification[] changes)
        {
            foreach (UndoPropertyModification change in changes)
            {
                if (_pieces.Exists(piece => piece.Renderer != null &&
                    (change.currentValue.target == piece.Renderer.transform || change.currentValue.target == piece.Renderer)))
                {
                    hasUnsavedChanges = true;
                    break;
                }
            }
            return changes;
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            if (_stage == null || _stage.Rig == null || _bonePaths == null || _item == null)
            {
                if (_item != null)
                    root.Add(new Button(() => Open(_item)) { text = "Reopen " + _item.name + " Preview" });
                else
                    root.Add(new HelpBox("Open a wearable item with Edit Wearable Visuals to start fitting.", HelpBoxMessageType.Info));
                return;
            }

            var itemLabel = new Label(_item.name);
            itemLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            root.Add(itemLabel);
            root.Add(new HelpBox("Select a piece and use Unity’s move, rotate, and scale tools in the Scene view.", HelpBoxMessageType.Info));

            var list = new ScrollView();
            list.style.flexGrow = 1;
            root.Add(list);
            for (int i = 0; i < _pieces.Count; i++)
                DrawPiece(list, _pieces[i], i + 1);

            var actions = new VisualElement();
            actions.style.flexDirection = FlexDirection.Row;
            root.Add(actions);
            actions.Add(new Button(AddBlankPiece) { text = "Add Sprite" });
            actions.Add(new Button(() => TrySave()) { text = "Save to Item" });
            actions.Add(new Button(() => _stage.FramePlayer()) { text = "Frame Player" });
            _status = new HelpBox();
            _status.style.display = DisplayStyle.None;
            root.Add(_status);
        }

        private void DrawPiece(VisualElement list, DraftPiece piece, int number)
        {
            SpriteRenderer renderer = piece.Renderer;
            var section = new VisualElement();
            section.style.marginBottom = 8;
            list.Add(section);
            if (renderer == null)
            {
                section.Add(new Button(() => RemovePiece(piece)) { text = $"Remove deleted piece {number}" });
                return;
            }

            var sprite = new ObjectField("Sprite") { objectType = typeof(Sprite), allowSceneObjects = false, value = renderer.sprite };
            sprite.RegisterValueChangedCallback(change =>
            {
                renderer.sprite = change.newValue as Sprite;
                renderer.name = renderer.sprite != null ? $"Wearable ({renderer.sprite.name})" : "Wearable Sprite";
                MarkChanged();
            });
            section.Add(sprite);

            var bone = new PopupField<string>("Bone", _bonePaths, Mathf.Max(0, _bonePaths.IndexOf(piece.BonePath)),
                BoneLabel, BoneLabel);
            if (!_bonePaths.Contains(piece.BonePath))
            {
                bone.SetValueWithoutNotify(piece.BonePath);
                section.Add(new HelpBox("Select a bone to repair this piece’s missing attachment.", HelpBoxMessageType.Warning));
            }
            bone.RegisterValueChangedCallback(change =>
            {
                piece.BonePath = change.newValue;
                renderer.transform.SetParent(_stage.Rig.Find(piece.BonePath), true);
                SelectPiece(piece);
                MarkChanged();
                CreateGUI();
            });
            section.Add(bone);

            var order = new IntegerField("Draw Order") { value = renderer.sortingOrder, isDelayed = true };
            order.RegisterValueChangedCallback(change =>
            {
                renderer.sortingOrder = Mathf.Clamp(change.newValue, short.MinValue, short.MaxValue);
                order.SetValueWithoutNotify(renderer.sortingOrder);
                MarkChanged();
            });
            section.Add(order);

            var channel = new EnumField("Replaces", piece.Channel);
            channel.RegisterValueChangedCallback(change =>
            {
                piece.Channel = (WearableVisualChannel)change.newValue;
                MarkChanged();
            });
            section.Add(channel);

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            section.Add(buttons);
            buttons.Add(new Button(() => SelectPiece(piece)) { text = $"Select Piece {number}" });
            buttons.Add(new Button(() => RemovePiece(piece)) { text = "Remove" });
        }

        private static string BoneLabel(string path)
        {
            if (string.IsNullOrEmpty(path))
                return "Missing bone";

            string name = path.Substring(path.LastIndexOf('/') + 1);
            if (path.Contains("/Right_Upper_Arm"))
                return $"{name} (front arm)";
            if (path.Contains("/Left_Upper_Arm"))
                return $"{name} (back arm)";
            return name;
        }

        private void AddBlankPiece()
        {
            if (_bonePaths.Count == 0)
            {
                ShowStatus("PlayerRig has no available bones.", HelpBoxMessageType.Error);
                return;
            }

            string headPath = _bonePaths.Find(path => path.EndsWith("/Head", System.StringComparison.Ordinal));
            var piece = new WearableVisualPiece(null, headPath ?? _bonePaths[0], Vector3.zero,
                Quaternion.identity, Vector3.one, 1, WearableVisualChannel.None);
            AddPiece(piece);
            SelectPiece(_pieces[_pieces.Count - 1]);
            hasUnsavedChanges = true;
            CreateGUI();
        }

        private void AddPiece(WearableVisualPiece piece)
        {
            Transform rig = _stage.Rig;
            Transform bone = piece.FindBone(rig);
            var renderer = piece.CreateRenderer(bone != null ? bone : rig, rig.GetComponent<SpriteRenderer>());
            SceneVisibilityManager.instance.EnablePicking(renderer.gameObject, false);
            _pieces.Add(new DraftPiece { Renderer = renderer, BonePath = piece.BonePath, Channel = piece.Channel });
        }

        private void RemovePiece(DraftPiece piece)
        {
            if (piece.Renderer != null)
                DestroyImmediate(piece.Renderer.gameObject);
            _pieces.Remove(piece);
            hasUnsavedChanges = true;
            CreateGUI();
        }

        private void SelectPiece(DraftPiece piece)
        {
            if (_stage != null && StageUtility.GetCurrentStage() != _stage)
                StageUtility.GoToStage(_stage, true);
            Selection.activeGameObject = piece.Renderer.gameObject;
            SceneView.RepaintAll();
        }

        private void MarkChanged()
        {
            hasUnsavedChanges = true;
            SceneView.RepaintAll();
        }

        private void ShowStatus(string message, HelpBoxMessageType type)
        {
            if (_status == null)
                return;
            _status.text = message;
            _status.messageType = type;
            _status.style.display = DisplayStyle.Flex;
        }

        private static WearableVisualPiece CapturePiece(DraftPiece piece)
        {
            SpriteRenderer renderer = piece.Renderer;
            Transform placement = renderer.transform;
            return new WearableVisualPiece(renderer.sprite, piece.BonePath, placement.localPosition,
                placement.localRotation, placement.localScale, renderer.sortingOrder, piece.Channel);
        }

        private bool TrySave()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || _item == null || _stage == null || _stage.Rig == null)
            {
                ShowStatus("Reopen the item’s fitting preview in Edit Mode to save.", HelpBoxMessageType.Warning);
                return false;
            }

            var savedPieces = new List<WearableVisualPiece>(_pieces.Count);
            foreach (DraftPiece piece in _pieces)
            {
                SpriteRenderer renderer = piece.Renderer;
                if (renderer == null || renderer.sprite == null || !_bonePaths.Contains(piece.BonePath) ||
                    renderer.transform.parent != _stage.Rig.Find(piece.BonePath))
                {
                    ShowStatus("Each piece needs a sprite and a valid bone. Repair or remove the incomplete piece.", HelpBoxMessageType.Warning);
                    return false;
                }

                savedPieces.Add(CapturePiece(piece));
            }

            if (savedPieces.Count == 0 && _item.Visuals.Pieces.Count > 0 &&
                !EditorUtility.DisplayDialog("Remove all wearable visuals?",
                    $"Saving will remove every sprite from {_item.name}.", "Remove All", "Cancel"))
                return false;

            Undo.RecordObject(_item, "Save Wearable Visuals");
            _item.Visuals.SetPieces(savedPieces);
            EditorUtility.SetDirty(_item);
            AssetDatabase.SaveAssetIfDirty(_item);
            hasUnsavedChanges = false;
            ShowStatus("Saved to " + _item.name, HelpBoxMessageType.Info);
            return true;
        }

        public override void SaveChanges()
        {
            if (_stage == null && _closedDraft != null && _item != null && !EditorApplication.isPlayingOrWillChangePlaymode)
                BeginFitting(_item, _closedDraft);
            if (TrySave())
                base.SaveChanges();
        }
    }
}
