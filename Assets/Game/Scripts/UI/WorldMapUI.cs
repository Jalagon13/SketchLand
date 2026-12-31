using System;
using System.Collections;
using System.Globalization;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.SinglePlayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SketchLand
{
    public sealed class WorldMapUI : MonoBehaviour
    {
        private const float PanelWidth = 272f;
        private const float Padding = 18f;
        private static readonly Color ViewportColor = new Color32(20, 27, 35, 255);
        private static readonly Color PanelColor = new Color32(33, 43, 55, 255);
        private static readonly Color ControlColor = new Color32(56, 71, 88, 255);
        private static readonly Color SecondaryText = new Color32(183, 202, 222, 255);

        private static int? _reloadSeed;
        private WorldManager _world;
        private GameInput _input;
        private GameObject _overlay;
        private RectTransform _viewport;
        private RawImage _map;
        private RectTransform _playerMarker;
        private TMP_InputField _seedInput;
        private TMP_Text _seedDisplay;
        private TMP_Text _coordinates;
        private TMP_Text _status;
        private CanvasGroup _controls;
        private MapManager _source;
        private Texture2D _texture => _source.Texture;
        private TMP_Text _fogLabel;
#if UNITY_EDITOR
        private Vector2Int? _teleportCell;
#endif

        private bool _openAfterReload;
        private bool _open;
        private bool _regenerating;
        private float _previousTimeScale;
        private bool _dragging;
        private Vector2 _lastPointer;
        private Vector2 _origin;
        private float _zoom;
        private Vector2 _viewportSize;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetReloadSeed() => _reloadSeed = null;

        internal static int? ConsumeReloadSeed()
        {
            int? seed = _reloadSeed;
            _reloadSeed = null;
            return seed;
        }

        private void Awake()
        {
            _world = GetComponent<WorldManager>();
            _source = GetComponent<MapManager>();
            // Awake runs before MultiplayerManager starts the host and consumes the seed.
            _openAfterReload = _reloadSeed.HasValue;
        }

        private void Update()
        {
            if (_regenerating || ReturnHomeSequence.Local != null) return;

            bool toggle = Keyboard.current?.mKey.wasPressedThisFrame == true;
            if (_open)
            {
                if (toggle)
                {
#if UNITY_EDITOR
                    if (_teleportCell is Vector2Int cell && IsLocalHost() && Player.Instance != null)
                        Player.Instance.TeleportFromMap(cell);
#endif
                    Close();
                    return;
                }

                if (_texture == null) return;
                if (_viewport.rect.size != _viewportSize) FitWorld();
                UpdatePointer();
                UpdatePlayerMarker();
                return;
            }

            if (!_openAfterReload && !toggle) return;
            if (!_world.IsWorldReady || Player.Instance == null || Player.Instance.Character == null) return;
            if (_texture == null || Time.timeScale <= 0f || FindFirstObjectByType<PauseMenuUI>()?.IsPauseMenuOpen == true)
                return;

            _openAfterReload = false;
            Open();
        }

        private static bool IsLocalHost()
        {
            var network = NetworkManager.Singleton;
            return network != null && network.IsHost && !network.ShutdownInProgress
                && network.NetworkConfig.NetworkTransport is SinglePlayerTransport;
        }

        private void Open()
        {
            if (_overlay == null) BuildOverlay();

            _input = GameInput.Instance;
            _previousTimeScale = Time.timeScale;
            _open = true;
            _input.SetGameplayInputBlocked(true);
            Player.Instance.JumpPressed = false;
            if (IsLocalHost()) Time.timeScale = 0f;

            EventSystem.current?.SetSelectedGameObject(null);
            _overlay.SetActive(true);
#if UNITY_EDITOR
            if (_fogLabel != null) _fogLabel.text = _source.ShowAll ? "Discovery fog: Off" : "Discovery fog: On";
            if (_seedInput != null)
                _seedInput.SetTextWithoutNotify(_world.Seed.ToString(CultureInfo.InvariantCulture));
            _seedDisplay.text = $"Current seed  {_world.Seed}";
#endif
            _coordinates.text = "Tile  —";
            Canvas.ForceUpdateCanvases();
            _map.texture = _texture;
            FitWorld();
            UpdatePlayerMarker();
        }

        private void Close()
        {
            if (!_open) return;

            if (_overlay != null)
            {
                var events = EventSystem.current;
                if (events != null && events.currentSelectedGameObject != null
                    && events.currentSelectedGameObject.transform.IsChildOf(_overlay.transform))
                    events.SetSelectedGameObject(null);

                _overlay.SetActive(false);
            }

            _open = false;
            _dragging = false;
#if UNITY_EDITOR
            _teleportCell = null;
            if (_status != null) _status.text = "";
#endif
            if (IsLocalHost()) Time.timeScale = _previousTimeScale;
            if (!_regenerating && _input != null) _input.SetGameplayInputBlocked(false);

        }

        private void OnDisable() => Close();

        private Vector2 WorldSize => new(_texture.width, _texture.height);

        private float FitZoom()
        {
            Vector2 space = _viewport.rect.size - Vector2.one * (2f * Padding);
            return Mathf.Max(0.001f, Mathf.Min(space.x / _texture.width, space.y / _texture.height));
        }

        private void FitWorld()
        {
            if (_texture == null) return;

            _viewportSize = _viewport.rect.size;
            _zoom = FitZoom();
            _origin = -WorldSize * _zoom * 0.5f;
            ApplyView();
        }

        private void CenterOnPlayer()
        {
            if (_texture == null || Player.Instance.Character == null) return;

            _origin = -(Vector2)Player.Instance.Character.transform.position * _zoom;
            ApplyView();
        }

        private void ApplyView()
        {
            _map.rectTransform.anchoredPosition = _origin;
            _map.rectTransform.sizeDelta = WorldSize * _zoom;
        }

        private void UpdatePointer()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _viewport, mouse.position.ReadValue(), null, out Vector2 pointer);
            bool overViewport = _viewport.rect.Contains(pointer);

            if (mouse.leftButton.wasPressedThisFrame)
            {
                _dragging = overViewport;
                _lastPointer = pointer;
            }
            if (!mouse.leftButton.isPressed) _dragging = false;
            if (_dragging)
            {
                _origin += pointer - _lastPointer;
                _lastPointer = pointer;
                ApplyView();
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (overViewport && scroll != 0f)
            {
                float fit = FitZoom();
                float zoom = Mathf.Clamp(_zoom * (scroll > 0f ? 1.2f : 1f / 1.2f), fit * 0.5f, Mathf.Max(32f, fit));
                _origin = pointer - (pointer - _origin) * (zoom / _zoom);
                _zoom = zoom;
                ApplyView();
            }

            Vector2Int cell = Vector2Int.FloorToInt((pointer - _origin) / _zoom);
            bool overWorld = overViewport && _world.Chunks.IsInBounds(cell.x, cell.y);
            _coordinates.text = overWorld ? $"Tile  {cell.x}, {cell.y}" : "Tile  —";
#if UNITY_EDITOR
            if (overWorld && mouse.rightButton.wasPressedThisFrame && IsLocalHost())
            {
                bool valid = Player.Instance.TryGetMapDestination(cell, out _);
                _teleportCell = valid ? cell : null;
                _status.text = valid
                    ? $"M to teleport to {cell.x}, {cell.y}"
                    : "Can't teleport there. Choose an open tile.";
            }
#endif
        }

        private void UpdatePlayerMarker()
        {
            var player = Player.Instance.Character;
            if (player != null)
            {
                Vector2 position = player.transform.position;
#if UNITY_EDITOR
                if (_teleportCell is Vector2Int cell)
                    position = cell + Vector2.one * 0.5f;
#endif
                _playerMarker.anchoredPosition = _origin + position * _zoom;
            }

            _playerMarker.gameObject.SetActive(player != null && _viewport.rect.Contains(_playerMarker.anchoredPosition));
        }

#if UNITY_EDITOR
        private void GenerateFromSeed()
        {
            if (int.TryParse(_seedInput.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
                BeginRegeneration(seed);
            else
                _status.text = "Enter a signed 32-bit integer seed.";
        }

        private void BeginRegeneration(int seed)
        {
            if (_regenerating || !IsLocalHost()) return;

            int sceneIndex = gameObject.scene.buildIndex;
            if (sceneIndex < 0)
            {
                _status.text = "The gameplay scene is missing from the build scene list.";
                return;
            }

            _regenerating = true;
            _controls.interactable = false;
            _status.text = "Restarting world…";
            StartCoroutine(ReloadWorld(NetworkManager.Singleton, sceneIndex, seed));
        }

        private IEnumerator ReloadWorld(NetworkManager network, int sceneIndex, int seed)
        {
            _world.BeginDebugReload();
            network.Shutdown(discardMessageQueue: true);
            while (network.IsListening || network.ShutdownInProgress)
                yield return null;

            // The scene owns the grids, renderers, inventory, and spawned objects. Re-enter
            // its usual startup path once Netcode has finished despawning the old session.
            _reloadSeed = seed;
            SceneManager.LoadSceneAsync(sceneIndex, LoadSceneMode.Single);
        }

#endif
        private void BuildOverlay()
        {
            _overlay = new GameObject("WorldMapUICanvas", typeof(RectTransform));
            _overlay.SetActive(false);
            _overlay.transform.SetParent(transform, false);
            var canvas = _overlay.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;

            var scaler = _overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution = new Vector2(1280, 720);
            _overlay.AddComponent<GraphicRaycaster>();

            _viewport = MakeRect(canvas.transform, "MapViewport");
            Stretch(_viewport, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-PanelWidth, 0f));
            _viewport.gameObject.AddComponent<UnityEngine.UI.Image>().color = ViewportColor;
            _viewport.gameObject.AddComponent<RectMask2D>();

            _map = MakeRect(_viewport, "MapTexture").gameObject.AddComponent<RawImage>();
            _map.rectTransform.pivot = Vector2.zero;
            _map.raycastTarget = false;

            _playerMarker = MakeRect(_viewport, "PlayerMarker");
            _playerMarker.sizeDelta = new Vector2(11f, 11f);
            _playerMarker.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var marker = _playerMarker.gameObject.AddComponent<UnityEngine.UI.Image>();
            marker.color = new Color32(255, 223, 94, 255);
            marker.raycastTarget = false;
            var outline = _playerMarker.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(1f, -1f);

            var panel = MakeRect(canvas.transform, "Controls");
            Stretch(panel, Vector2.right, Vector2.one, new Vector2(-PanelWidth, 0f), Vector2.zero);
            panel.gameObject.AddComponent<UnityEngine.UI.Image>().color = PanelColor;
            _controls = panel.gameObject.AddComponent<CanvasGroup>();

            MakeLabel(Row(panel, "Title", 16f, 32f), "World Map", 24f, Color.white);
            MakeButton(panel, "Fit World to Screen", 58f, FitWorld);
            MakeButton(panel, "Center on Player", 98f, CenterOnPlayer);
            _coordinates = MakeLabel(Row(panel, "Coordinates", 144f, 28f), "", 18f, Color.white);
            string shortcuts = "Drag to pan\nScroll to zoom\nM to close";
#if UNITY_EDITOR
            MakeLabel(Row(panel, "Debug", 198f, 26f), "DEVELOPER TOOLS", 17f, new Color32(255, 223, 94, 255));
            _fogLabel = MakeButton(panel, "Discovery fog: On", 234f, () =>
            {
                _source.ToggleFog();
                _fogLabel.text = _source.ShowAll ? "Discovery fog: Off" : "Discovery fog: On";
            });
            _seedDisplay = MakeLabel(Row(panel, "CurrentSeed", 280f, 26f), "", 17f, SecondaryText);
            if (IsLocalHost())
            {
                _seedInput = MakeSeedInput(Row(panel, "SeedInput", 314f, 34f));
                MakeButton(panel, "Generate From Seed", 358f, GenerateFromSeed);
                MakeButton(panel, "Generate Random World", 398f,
                    () => BeginRegeneration(UnityEngine.Random.Range(0, int.MaxValue)));
                MakeLabel(Row(panel, "Teleport", 442f, 26f), "Right-click to set teleport", 16f, Color.white);
                _status = MakeLabel(Row(panel, "Status", 472f, 58f), "", 16f, SecondaryText);
                _status.textWrappingMode = TextWrappingModes.Normal;
                _status.alignment = TextAlignmentOptions.TopLeft;
            }
#endif
            var help = MakeRect(panel, "MapShortcuts");
            Stretch(help, Vector2.zero, Vector2.right, new Vector2(Padding, 16f), new Vector2(-Padding, 92f));
            var helpText = MakeLabel(help, shortcuts, 16f, SecondaryText);
            helpText.alignment = TextAlignmentOptions.BottomLeft;
        }

        private static TMP_InputField MakeSeedInput(RectTransform rect)
        {
            var background = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            background.color = ControlColor;

            var textViewport = MakeRect(rect, "TextViewport");
            Stretch(textViewport, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f));
            textViewport.gameObject.AddComponent<RectMask2D>();
            TMP_Text text = MakeLabel(textViewport, "", 18f, Color.white);
            text.richText = false;

            var input = rect.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = background;
            input.navigation = new Navigation { mode = Navigation.Mode.None };
            input.textViewport = textViewport;
            input.textComponent = text;
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            return input;
        }

        private static TMP_Text MakeButton(RectTransform panel, string label, float top, UnityEngine.Events.UnityAction action)
        {
            var rect = Row(panel, label.Replace(" ", ""), top, 34f);
            var background = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = background;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors;
            colors.normalColor = ControlColor;
            colors.highlightedColor = new Color32(72, 93, 116, 255);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color32(44, 57, 72, 255);
            colors.disabledColor = PanelColor;
            button.colors = colors;
            button.onClick.AddListener(action);

            TMP_Text text = MakeLabel(rect, label, 16f, Color.white);
            text.alignment = TextAlignmentOptions.Center;
            return text;
        }

        private static TMP_Text MakeLabel(RectTransform parent, string text, float fontSize, Color color)
        {
            var rect = MakeRect(parent, "Text");
            Stretch(rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = fontSize;
            label.color = color;
            label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            return label;
        }

        private static RectTransform Row(RectTransform panel, string name, float top, float height)
        {
            var rect = MakeRect(panel, name);
            Stretch(rect, Vector2.up, Vector2.one, new Vector2(Padding, -top - height), new Vector2(-Padding, -top));
            return rect;
        }

        private static RectTransform MakeRect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
    }
}
