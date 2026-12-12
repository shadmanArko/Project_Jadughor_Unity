using ProjectMuseum.Builder;
using ProjectMuseum.Clock;
using ProjectMuseum.Data;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Zenject;

namespace ProjectMuseum
{
    /// <summary>
    /// Pause menu — port of Godot's <c>Scenes/Pause Menu</c>: a Menu_Icon button in the top-right
    /// corner (or Esc) opens a "Menu" panel with Back, Settings, Main Menu and Desktop.
    ///
    /// - Opening pauses the museum clock (and gameplay, via MuseumTimeSystem); Back restores the
    ///   speed/pause state it found.
    /// - Main Menu / Desktop save the game first (Godot didn't — progress since the last Sleep &amp; Save
    ///   was lost).
    /// - Settings is shown but disabled until the settings menu is ported.
    /// - Esc is ignored while a placement mode is active (Esc cancels placement there).
    ///
    /// Built at runtime from the art in MuseumRuntimeConfig; added by MuseumSceneBootstrap.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        [SerializeField] private string mainMenuScene = "MainMenu";
        [SerializeField] private Key toggleKey = Key.Escape;

        [InjectOptional] private MuseumDataModel _model;

        private GameObject _panel;
        private MuseumTimeSystem _time;
        private bool _wasPaused;
        private bool _placing;
        private TMP_FontAsset _font;

        public bool IsOpen => _panel != null && _panel.activeSelf;

        private void OnEnable()
        {
            BuilderActions.OnPlacementStarted += OnPlacementStarted;
            BuilderActions.OnPlacementCancelled += OnPlacementCancelled;
        }

        private void OnDisable()
        {
            BuilderActions.OnPlacementStarted -= OnPlacementStarted;
            BuilderActions.OnPlacementCancelled -= OnPlacementCancelled;
        }

        private void OnPlacementStarted(BuilderCardType type, string name) => _placing = true;
        private void OnPlacementCancelled() => _placing = false;

        private void Start()
        {
            _time = FindFirstObjectByType<MuseumTimeSystem>();
            Build();
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || toggleKey == Key.None || !kb[toggleKey].wasPressedThisFrame) return;
            if (IsOpen) Close();
            else if (!_placing) Open();
        }

        public void Open()
        {
            if (_panel == null || IsOpen) return;
            _wasPaused = _time != null && _time.IsPaused;
            if (_time != null) _time.SetPaused(true);
            _panel.SetActive(true);
        }

        /// <summary>Back: close the menu and restore the clock as it was.</summary>
        public void Close()
        {
            if (_panel == null || !IsOpen) return;
            _panel.SetActive(false);
            if (_time != null) _time.SetPaused(_wasPaused);
        }

        private void GoToMainMenu()
        {
            _model?.Save();
            SceneManager.LoadScene(mainMenuScene);
        }

        private void QuitToDesktop()
        {
            _model?.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ── UI (Godot pause_menu.tscn, 1280×720 → ×1.5) ────────────────────

        private void Build()
        {
            var config = MuseumRuntimeConfig.Instance;
            _font = config != null ? config.uiFont : null;

            var root = new GameObject("PauseMenuCanvas", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 85;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();

            // Corner button (Godot: 50×50 at the top-right).
            var open = MakeImage("Pause Button", root.transform, config != null ? config.pauseButtonSprite : null);
            var ort = open.rectTransform;
            ort.anchorMin = ort.anchorMax = ort.pivot = new Vector2(1f, 1f);
            ort.sizeDelta = new Vector2(75f, 75f);
            ort.anchoredPosition = new Vector2(-12f, -12f);
            open.preserveAspect = true;
            open.gameObject.AddComponent<Button>().onClick.AddListener(Open);

            // Panel with a dim backdrop that swallows clicks.
            _panel = new GameObject("Pause Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _panel.transform.SetParent(root.transform, false);
            var dim = _panel.GetComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.45f);
            Stretch((RectTransform)_panel.transform);

            var box = MakeImage("Menu", _panel.transform, config != null ? config.pausePanelSprite : null);
            box.preserveAspect = true;
            var brt = box.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(720f, 651f);

            var title = Label("Title", box.transform, "Menu", 75f, new Color(0.576f, 0.204f, 0.122f));
            var trt = title.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.sizeDelta = new Vector2(0f, 100f);
            trt.anchoredPosition = new Vector2(0f, -70f);

            var buttonSprite = config != null ? config.menuButtonSprite : null;
            MenuButton(box.transform, buttonSprite, "Back", 0, Close, true);
            MenuButton(box.transform, buttonSprite, "Settings", 1, null, false);
            MenuButton(box.transform, buttonSprite, "Main Menu", 2, GoToMainMenu, true);
            MenuButton(box.transform, buttonSprite, "Desktop", 3, QuitToDesktop, true);

            _panel.SetActive(false);
        }

        private void MenuButton(Transform parent, Sprite sprite, string text, int index,
            UnityEngine.Events.UnityAction onClick, bool interactable)
        {
            var img = MakeImage(text + " Button", parent, sprite);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(400f, 100f);
            rt.anchoredPosition = new Vector2(0f, -190f - index * 112f);
            var b = img.gameObject.AddComponent<Button>();
            b.interactable = interactable;
            if (onClick != null) b.onClick.AddListener(onClick);
            var label = Label("Label", img.transform, interactable ? text : text + " (soon)", 44f, new Color(0.996f, 0.953f, 0.886f));
            Stretch(label.rectTransform);
            if (!interactable) label.alpha = 0.6f;
        }

        private static Image MakeImage(string name, Transform parent, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            if (sprite == null) img.color = new Color(0.36f, 0.18f, 0.10f, 0.95f); // no art assigned: plain panel
            return img;
        }

        private TMP_Text Label(string name, Transform parent, string text, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
