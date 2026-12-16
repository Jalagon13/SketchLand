using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SketchLand
{
    public class MainMenuUI : MonoBehaviour
    {
        [SerializeField] private Relay _relay;
        [SerializeField] private TMP_Text _clock;
        [SerializeField] private GameObject _startMenu;
        [SerializeField] private GameObject _folder;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _address;
        [SerializeField] private GameObject _playerFile;
        [SerializeField] private GameObject _worldFile;

        [Header("Game launch")]
        [SerializeField] private GameObject _launchOverlay;
        [SerializeField] private RectTransform _hourglass;
        [SerializeField] private RectTransform _gameWindow;
        [SerializeField] private GameObject _taskButton;

        private void Awake()
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            Time.timeScale = 1f;
            InvokeRepeating(nameof(UpdateClock), 0f, 1f);
        }

        private void UpdateClock()
        {
            _clock.text = DateTime.Now.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
        }

        public void LaunchGame()
        {
            if (!_launchOverlay.activeSelf)
                StartCoroutine(OpenGame());
        }

        private IEnumerator OpenGame()
        {
            HideStart();
            _launchOverlay.SetActive(true);
            _gameWindow.gameObject.SetActive(false);
            _taskButton.SetActive(false);
            _hourglass.gameObject.SetActive(Mouse.current != null);

            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < 0.22f)
            {
                if (Mouse.current != null)
                    _hourglass.position = Mouse.current.position.ReadValue();
                yield return null;
            }

            _hourglass.gameObject.SetActive(false);
            _taskButton.SetActive(true);
            _gameWindow.gameObject.SetActive(true);
            _gameWindow.sizeDelta = new Vector2(648, 519);
            _gameWindow.anchoredPosition = new Vector2(0, -20);
            yield return new WaitForSecondsRealtime(0.32f);

            // Step the frame out past the screen edges, leaving only the black client area.
            Vector2 initialSize = _gameWindow.sizeDelta;
            Vector2 screen = ((RectTransform)_launchOverlay.transform).rect.size;
            for (int step = 1; step <= 5; step++)
            {
                float t = step / 5f;
                _gameWindow.sizeDelta = Vector2.Lerp(initialSize, screen + new Vector2(8, 39), t);
                _gameWindow.anchoredPosition = new Vector2(0, Mathf.Lerp(-20, 15.5f, t));
                yield return new WaitForSecondsRealtime(0.025f);
            }

            _relay.CreateRelay();
            // A remote Relay attempt can leave the menu open. Allow another try.
            yield return null;
            _launchOverlay.SetActive(false);
        }

        public void Quit() => Application.Quit();
        public void ToggleStart() => _startMenu.SetActive(!_startMenu.activeSelf);
        public void HideStart() => _startMenu.SetActive(false);
        public void CloseFolder() => _folder.SetActive(false);

        public void OpenCharacters() => ShowFolder("Characters", true);
        public void OpenWorlds() => ShowFolder("Worlds", false);

        private void ShowFolder(string folder, bool characters)
        {
            HideStart();
            _title.text = folder;
            _address.text = @"C:\SketchLand\" + folder;
            _playerFile.SetActive(characters);
            _worldFile.SetActive(!characters);
            _folder.SetActive(true);
        }
    }
}
