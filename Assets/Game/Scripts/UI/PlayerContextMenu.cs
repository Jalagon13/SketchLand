using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SketchLand
{
    [DefaultExecutionOrder(500)]
    public sealed class PlayerContextMenu : MonoBehaviour
    {
        internal static PlayerContextMenu Instance { get; private set; }

        [Header("Desktop menu (pixels)")]
        [SerializeField] private Font _font;
        [SerializeField, Range(10, 16)] private int _fontSize = 13;
        [SerializeField, Min(145)] private int _width = 158;
        [SerializeField, Min(20)] private int _rowHeight = 23;
        [SerializeField, Min(0)] private int _cursorOffset = 5;
        [SerializeField] private Color _highlight = new Color32(49, 106, 197, 255);
        [SerializeField] private Color _surface = new Color32(240, 239, 233, 255);

        [Header("Selection (pixels)")]
        [SerializeField, Min(0)] private int _padding = 5;
        [SerializeField, Range(4, 12)] private int _handleSize = 7;
        [SerializeField, Range(2, 10)] private int _dashLength = 4;
        [SerializeField, Range(0, 32)] private float _pixelsPerSecond = 10;

        private const int Border = 3, Separator = 5, Shadow = 3;
        private (string label, DesktopPixelArt.Glyph icon, Action execute)[] _commands;
        private (Image background, Text label)[] _rows;
        private GameObject _overlay;
        private RectTransform _panel;
        private PlayerPropertiesFrame _properties;
        private Text _hp, _defense, _walkSpeed;
        private (int hp, int max, int defense, float speed)? _lastStats;
        private TransformSelection _selection;
        private ReturnHomeGraphic _processing;
        private ServerCharacter _target;
        private Vector2 _anchor;
        private Font _systemFont;
        private int Height => Border * 2 + _commands.Length * (_rowHeight + Separator) - Separator;
        private int RowTop(int i) => Border + i * (_rowHeight + Separator);

        private void Awake()
        {
            Instance = this;
            _commands = new (string, DesktopPixelArt.Glyph, Action)[]
            {
                ("Return Home", DesktopPixelArt.Glyph.House, BeginReturnHome),
                ("Properties", DesktopPixelArt.Glyph.Document, ShowProperties)
            };
        }

        private void OnDisable()
        {
            ReturnHomeSequence.Local?.Finish();
            Dismiss();
            if (_overlay != null) _overlay.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_overlay != null) Destroy(_overlay);
            if (_systemFont != null) Destroy(_systemFont);
        }

        private bool CanSelect(ServerCharacter character)
        {
            var input = GameInput.Instance;
            return isActiveAndEnabled && Time.timeScale > 0 && WorldManager.Instance != null &&
                WorldManager.Instance.IsWorldReady && !input.IsGameplayInputBlocked &&
                input.MoveInput == Vector2.zero && !input.JumpHold &&
                InventoryInputManager.Instance?.IsInventoryOpen != true &&
                character != null && character.IsSpawned && character.IsOwner &&
                character.Health.CurrentLifeState.Value == LifeState.Alive;
        }

        // Project only the physics body, independent of held sprites and animation.
        private static Rect Body(ServerCharacter character)
        {
            var camera = Camera.main;
            Vector3 center = character.transform.position;
            Vector3 half = character.ColliderSize * 0.5f;
            Vector2 min = camera.WorldToScreenPoint(center - half);
            Vector2 max = camera.WorldToScreenPoint(center + half);
            return new Rect(min, max - min);
        }

        internal bool RightClick(Vector2 point)
        {
            if (Dismiss()) return true;
            var character = Player.Instance?.Character;
            if (!CanSelect(character) || WorldManager.Instance.MouseOverUI || !Body(character).Contains(point))
                return false;

            if (_overlay == null) Build();
            _panel.gameObject.SetActive(true);
            if (_properties != null) _properties.gameObject.SetActive(false);
            _target = character;
            // Leave the handles visible even when the click was in the torso.
            Rect body = Body(character);
            float gap = _padding + _handleSize / 2f;
            float right = body.xMax + gap;
            float left = body.xMin - gap;
            _anchor = new Vector2(right + _cursorOffset + _width + Shadow <= Screen.width
                ? right + _cursorOffset : left - _cursorOffset - _width, point.y);
            _overlay.SetActive(true);
            Layout();
            return true;
        }

        internal bool LeftClick(Vector2 point)
        {
            if (_target == null) return false;
            if (_properties != null && _properties.gameObject.activeSelf)
            {
                if (_properties.ShouldClose(point)) Dismiss();
                return true;
            }
            int row = HitRow(point);
            if (row >= 0 && CanSelect(_target) && Player.Instance.Character == _target)
                _commands[row].execute();
            else
                Dismiss();
            return true;
        }

        internal bool Dismiss()
        {
            if (_target == null) return false;
            _target = null;
            // Keep the raycast shield through EventSystem.Update on the closing click.
            return true;
        }

        private void BeginReturnHome()
        {
            Dismiss();
            var recall = Player.Instance.Character.Recall;
            recall.Begin();
            if (!recall.Active) return;
            _panel.gameObject.SetActive(false);
            _processing.gameObject.SetActive(true);
        }

        internal void EndReturnHome()
        {
            if (_overlay == null) return;
            _processing.gameObject.SetActive(false);
            _overlay.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_overlay == null || !_overlay.activeSelf) return;
            var mouse = Mouse.current;
            if (ReturnHomeSequence.Local is { } recall)
            {
                RectInt box = Follow(Player.Instance.Character, recall.VisualScale);
                recall.Draw(_processing, box);
                return;
            }
            if (!CanSelect(_target) || Player.Instance.Character != _target || mouse == null ||
                Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                mouse.middleButton.wasPressedThisFrame || mouse.backButton.wasPressedThisFrame ||
                mouse.forwardButton.wasPressedThisFrame)
            {
                _target = null;
                _overlay.SetActive(false);
                return;
            }

            Follow(_target, 1);
            if (_properties != null && _properties.gameObject.activeSelf)
            {
                UpdateProperties(mouse.position.ReadValue());
                return;
            }

            Layout();
            int hover = HitRow(mouse.position.ReadValue());
            for (int i = 0; i < _rows.Length; i++)
            {
                _rows[i].background.color = i == hover ? _highlight : Color.clear;
                _rows[i].label.color = i == hover ? Color.white : Color.black;
            }
        }

        private void ShowProperties()
        {
            if (_properties == null) BuildProperties();
            _panel.gameObject.SetActive(false);
            _properties.gameObject.SetActive(true);
        }

        private void UpdateProperties(Vector2 pointer)
        {
            const int width = PlayerPropertiesFrame.Width;
            const int height = PlayerPropertiesFrame.Height;
            const int shadow = PlayerPropertiesFrame.Shadow;
            Rect body = Body(_target);
            float gap = _padding + _handleSize * .5f + _cursorOffset;
            float x = body.xMax + gap;
            if (x + width + shadow > Screen.width) x = body.xMin - gap - width;
            float y = Screen.height - body.center.y - height * .5f;
            _properties.rectTransform.anchoredPosition = new Vector2(
                Mathf.Round(Mathf.Clamp(x, 0, Mathf.Max(0, Screen.width - width - shadow))),
                -Mathf.Round(Mathf.Clamp(y, 0, Mathf.Max(0, Screen.height - height - shadow))));
            _properties.Hover(pointer);

            var health = _target.Health;
            float speed = _target.RootState is PlayerRootState player ? player.WalkSpeed : _target.Data.BaseSpeed;
            var stats = (hp: health.CurrentHealth.Value, max: health.Maximum,
                defense: _target.Stats.Defense.GetValue(), speed: speed);
            if (_lastStats == stats) return;
            _lastStats = stats;
            _hp.text = $"{stats.hp} / {stats.max}";
            _defense.text = stats.defense.ToString();
            _walkSpeed.text = $"{stats.speed:0.##} tiles/s";
        }

        private void BuildProperties()
        {
            const int width = PlayerPropertiesFrame.Width;
            _properties = Add<PlayerPropertiesFrame>(_overlay.transform, "Player Properties", 0, 0,
                width + PlayerPropertiesFrame.Shadow, PlayerPropertiesFrame.Height + PlayerPropertiesFrame.Shadow);
            var frame = _properties.transform;
            Add<DesktopPixelArt>(frame, "Document", 6, 7, 16, 16).Icon = DesktopPixelArt.Glyph.Document;
            var title = Label("Player Properties", 26, 3, width-55, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            title.color = Color.white;
            _hp = Row("HP", DesktopPixelArt.Glyph.Heart, 35);
            _defense = Row("Defense", DesktopPixelArt.Glyph.Shield, 61);
            _walkSpeed = Row("Walk speed", DesktopPixelArt.Glyph.Boot, 87);

            Text Row(string label, DesktopPixelArt.Glyph icon, int y)
            {
                Add<DesktopPixelArt>(frame, label + " icon", 13, y+4, 16, 16).Icon = icon;
                Label(label, 36, y, 86, TextAnchor.MiddleLeft);
                return Label("", 122, y, width-136, TextAnchor.MiddleRight);
            }

            Text Label(string value, int x, int y, int w, TextAnchor alignment)
            {
                var label = Add<Text>(frame, value.Length == 0 ? "Value" : value, x, y, w, 24);
                label.font = _rows[0].label.font;
                label.fontSize = Mathf.Min(_fontSize, 13);
                label.alignment = alignment;
                label.color = Color.black;
                label.text = value;
                return label;
            }
        }

        private RectInt Follow(ServerCharacter target, float scale)
        {
            Rect body = Body(target);
            Vector2 size = (body.size + Vector2.one * (2 * _padding)) * scale;
            RectInt box = new(Vector2Int.RoundToInt(body.center - size * .5f), Vector2Int.RoundToInt(size));
            _selection.Follow(box, _handleSize, _dashLength, _pixelsPerSecond);
            return box;
        }

        private void Layout()
        {
            float x = _anchor.x;
            float y = Screen.height - _anchor.y + _cursorOffset;
            x = Mathf.Min(x, Screen.width - _width - Shadow);
            if (y + Height + Shadow > Screen.height) y = Screen.height - _anchor.y - Height - _cursorOffset;
            y = Mathf.Min(y, Screen.height - Height - Shadow);
            _panel.anchoredPosition = new Vector2(Mathf.Round(Mathf.Max(0, x)), -Mathf.Round(Mathf.Max(0, y)));
        }

        private int HitRow(Vector2 screen)
        {
            Vector2 local = new Vector2(screen.x, screen.y - Screen.height) - _panel.anchoredPosition;
            if (local.x < Border || local.x >= _width - Border) return -1;
            for (int i = 0; i < _commands.Length; i++)
                if (-local.y >= RowTop(i) && -local.y < RowTop(i) + _rowHeight) return i;
            return -1;
        }

        private void Build()
        {
            _overlay = new GameObject("Player Context Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer), typeof(GraphicRaycaster));
            var canvas = _overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            var shield = _overlay.AddComponent<Image>();
            shield.color = Color.clear;
            _selection = Add<TransformSelection>(_overlay.transform, "Selection", 0, 0, 0, 0);
            var selection = _selection.rectTransform;
            selection.anchorMin = selection.anchorMax = selection.pivot = Vector2.zero;
            selection.anchorMax = Vector2.one;

            _processing = Add<ReturnHomeGraphic>(_overlay.transform, "Return Home Progress", 0, 0, 0, 0);
            var progress = _processing.rectTransform;
            progress.anchorMin = progress.pivot = Vector2.zero;
            progress.anchorMax = Vector2.one;
            _processing.gameObject.SetActive(false);

            _panel = Add<Image>(_overlay.transform, "Menu", 0, 0, _width+Shadow, Height+Shadow).rectTransform;
            _panel.GetComponent<Image>().color = Color.clear;
            Fill(_panel, "Shadow", Shadow, Shadow, _width, Height, new Color(0,0,0,0.26f));
            Fill(_panel, "Border", 0, 0, _width, Height, new Color32(74,74,74,255));
            Fill(_panel, "Bevel", 1, 1, _width-2, Height-2, Color.white);
            Fill(_panel, "Face", 2, 2, _width-3, Height-3, _surface);

            if (_font == null)
                _systemFont = Font.CreateDynamicFontFromOSFont(new[] { "Tahoma", "Verdana", "Arial", "DejaVu Sans" }, _fontSize);
            _rows = new (Image, Text)[_commands.Length];
            for (int i = 0; i < _commands.Length; i++)
            {
                int top = RowTop(i);
                if (i > 0)
                {
                    Fill(_panel, "Divider", 5, top-3, _width-10, 1, new Color32(165,165,165,255));
                    Fill(_panel, "Inset", 5, top-2, _width-10, 1, Color.white);
                }
                var row = Add<Image>(_panel, _commands[i].label, Border, top, _width-2*Border, _rowHeight);
                row.color = Color.clear;
                Add<DesktopPixelArt>(row.transform, "Icon", 4, (_rowHeight-16)/2, 16, 16).Icon = _commands[i].icon;
                var text = Add<Text>(row.transform, "Label", 27, 0, _width-34, _rowHeight);
                text.font = _font != null ? _font : _systemFont != null ? _systemFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.fontSize = _fontSize;
                text.alignment = TextAnchor.MiddleLeft;
                text.supportRichText = false;
                text.text = _commands[i].label;
                _rows[i] = (row, text);
            }
        }

        private static void Fill(Transform parent, string name, int x, int y, int w, int h, Color color) =>
            Add<Image>(parent, name, x, y, w, h).color = color;

        private static T Add<T>(Transform parent, string name, int x, int y, int w, int h) where T : Graphic
        {
            var rect = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            var graphic = rect.gameObject.AddComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }
    }
}
