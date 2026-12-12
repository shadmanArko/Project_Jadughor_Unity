using System.Collections;
using ProjectMuseum.Characters;
using ProjectMuseum.Clock;
using ProjectMuseum.Data;
using ProjectMuseum.Narrative;
using ProjectMuseum.Builder;
using TMPro;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using Zenject;

namespace ProjectMuseum.DayEnd
{
    /// <summary>
    /// Ending the day. Port of Godot's <c>DayEndController</c> + the sleep half of its
    /// <c>MuseumTimeSystem</c> + <c>FadeInAndOutUi</c> + the <c>PopUpUi</c>/<c>WarningUI</c> it used:
    ///
    /// - <b>Sleep spot</b>: stepping onto <see cref="sleepCell"/> asks "Are you sure you want to
    ///   save and end the day?" (Yes / No).
    /// - <b>Bedtime</b>: a warning toast at <see cref="warningHour"/>:<see cref="warningMinute"/>,
    ///   forced sleep at <see cref="forcedHour"/>:<see cref="forcedMinute"/> (Godot 22:30 / 23:30).
    /// - <b>Sleep</b>: DayEnded → fade to black → clock jumps to the wake-up hour of the next
    ///   morning → the game is saved (so Continue starts the new day) → fade back in.
    ///   Fires the "SleepAndSave" tutorial action (tutorial 4).
    ///
    /// The popup, toast and fade are built at runtime from plain UI panels and TMP text (no art).
    /// Put one in Museum.unity under the SceneContext.
    /// </summary>
    public class DayEndSystem : MonoBehaviour
    {
        [Header("Sleep spot")]
        [Tooltip("Museum tile that offers Sleep & Save when the player steps on it. Default (0,1): " +
                 "the second tile along the bottom-left edge ((0,0) is the bottom corner).")]
        [SerializeField] private Vector2Int sleepCell = new Vector2Int(0, 1);
        [Tooltip("Floor tile painted on the sleep spot (Godot SaveSpot). Empty = MuseumRuntimeConfig's.")]
        [SerializeField] private TileBase sleepSpotTile;
        [Tooltip("Floor tilemap to paint it on. Empty = the tilemap that has a floor tile on the sleep cell.")]
        [SerializeField] private Tilemap floorTilemap;
        [Tooltip("Optional extra marker art for the sleep spot (your sprite), moved onto the sleep tile.")]
        [SerializeField] private SpriteRenderer sleepSpotMarker;

        [Header("Bedtime (game clock)")]
        [SerializeField, Range(0, 23)] private int warningHour = 22;
        [SerializeField, Range(0, 59)] private int warningMinute = 30;
        [SerializeField, Range(0, 23)] private int forcedHour = 23;
        [SerializeField, Range(0, 59)] private int forcedMinute = 30;
        [Tooltip("Wake-up hour when the player profile has none (Godot PlayerInfo.WakeUpHour = 7).")]
        [SerializeField, Range(0, 23)] private int defaultWakeHour = 7;

        [Header("Fade (real seconds)")]
        [SerializeField, Min(0f)] private float fadeOutSeconds = 0.6f;
        [SerializeField, Min(0f)] private float holdSeconds = 1f;
        [SerializeField, Min(0f)] private float fadeInSeconds = 0.6f;

        [Header("Text")]
        [SerializeField] private string confirmText = "Are you sure you want to save and end the day?";
        [Tooltip("{0} = player name.")]
        [SerializeField] private string lateWarningText = "It is getting late. {0} will sleep soon.";
        [SerializeField, Min(0.5f)] private float warningSeconds = 3.5f;

        [Header("References (auto-found when empty)")]
        [SerializeField] private PlayerController player;
        [SerializeField] private MuseumTimeSystem timeSystem;
        [SerializeField] private Grid grid;

        [InjectOptional] private MuseumDataModel _model;

        private const int DaysPerMonth = 30;   // same calendar as MuseumTimeSystem
        private const int MonthsPerYear = 4;

        private Vector2Int _lastPlayerCell = new Vector2Int(int.MinValue, int.MinValue);
        private bool _sleeping;
        private bool _warnedToday;

        // Runtime UI
        private GameObject _confirm;
        private TMP_Text _confirmLabel;
        private GameObject _toast;
        private TMP_Text _toastLabel;
        private float _toastTimer;
        private CanvasGroup _fade;

        public bool IsSleeping => _sleeping;

        /// <summary>Close the "save and end the day?" prompt if it's open (e.g. a dialogue starts).</summary>
        public void HidePopup()
        {
            if (_confirm != null) _confirm.SetActive(false);
        }

        private void OnEnable()
        {
            MuseumActions.OnTimeUpdated += OnTimeUpdated;
            MuseumActions.OnNeedOfWarning += ShowWarning;
            BuilderActions.OnFloorTilePainted += OnFloorTilePainted;
            BuilderActions.OnMuseumDataReloaded += RepaintSleepSpotNextFrame;
        }

        private void OnDisable()
        {
            MuseumActions.OnTimeUpdated -= OnTimeUpdated;
            MuseumActions.OnNeedOfWarning -= ShowWarning;
            BuilderActions.OnFloorTilePainted -= OnFloorTilePainted;
            BuilderActions.OnMuseumDataReloaded -= RepaintSleepSpotNextFrame;
        }

        private void Start()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (timeSystem == null) timeSystem = FindFirstObjectByType<MuseumTimeSystem>();
            if (grid == null) grid = FindFirstObjectByType<Grid>();
            if (player == null) Debug.LogWarning("[DayEndSystem] No PlayerController — the sleep spot won't trigger.", this);
            if (timeSystem == null) Debug.LogWarning("[DayEndSystem] No MuseumTimeSystem — sleeping can't advance the clock.", this);

            BuildUi();
            PlaceMarker();
            PaintSleepSpot();
            RepaintSleepSpotNextFrame(); // again after floor sync's own first paint
            if (player != null) _lastPlayerCell = ToCell(player.CurrentCell); // don't prompt for the spawn tile
        }

        private void Update()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f) _toast.SetActive(false);
            }

            if (_sleeping || player == null) return;
            var cell = ToCell(player.CurrentCell);
            if (cell == _lastPlayerCell) return;
            _lastPlayerCell = cell;
            if (cell == sleepCell && !_confirm.activeSelf) ShowConfirm();
        }

        // ── Triggers ───────────────────────────────────────────────────────

        private void OnTimeUpdated(int minutes, int hours, int days, int months, int years)
        {
            if (_sleeping) return;

            if (hours == warningHour && minutes == warningMinute && !_warnedToday)
            {
                _warnedToday = true;
                var name = PlayerInfoProvider.Current?.Name;
                ShowWarning(string.Format(lateWarningText, string.IsNullOrEmpty(name) ? "You" : name));
            }

            if (hours == forcedHour && minutes == forcedMinute)
            {
                _confirm.SetActive(false);
                Sleep();
            }
        }

        /// <summary>End the day now (also callable from a bed, a button, or debug).</summary>
        public void Sleep()
        {
            if (_sleeping) return;
            StartCoroutine(SleepRoutine());
        }

        private IEnumerator SleepRoutine()
        {
            _sleeping = true;
            _confirm.SetActive(false);

            MuseumActions.DayEnded?.Invoke();
            MuseumActions.OnPlayerSleepAndSavedGame?.Invoke();

            yield return Fade(0f, 1f, fadeOutSeconds);

            AdvanceToMorning();
            MuseumActions.OnPlayerSavedGame?.Invoke();
            if (_model != null) _model.Save();
            MuseumActions.OnSleepComplete?.Invoke();
            MuseumActions.OnPlayerPerformedTutorialRequiringAction?.Invoke("SleepAndSave");

            if (holdSeconds > 0f) yield return new WaitForSecondsRealtime(holdSeconds);
            yield return Fade(1f, 0f, fadeInSeconds);

            _warnedToday = false;
            _sleeping = false;
        }

        /// <summary>
        /// Next morning at the wake-up hour. Sleeping after midnight (before wake-up) wakes the
        /// same calendar day — Godot always added a day, which skipped a whole day in that case.
        /// </summary>
        private void AdvanceToMorning()
        {
            if (timeSystem == null) return;
            var now = timeSystem.Now;
            var wake = PlayerInfoProvider.Current != null && PlayerInfoProvider.Current.WakeUpHour > 0
                ? PlayerInfoProvider.Current.WakeUpHour
                : defaultWakeHour;

            int day = now.Days, month = now.Months, year = now.Years;
            if (now.Hours >= wake)
            {
                day++;
                if (day > DaysPerMonth) { day = 1; month++; }
                if (month > MonthsPerYear) { month = 1; year++; }
            }

            timeSystem.SetTime(wake, 0, day, month, year);
        }

        // ── UI ─────────────────────────────────────────────────────────────

        private void ShowConfirm()
        {
            _confirmLabel.text = confirmText;
            _confirm.SetActive(true);
        }

        public void ShowWarning(string message)
        {
            if (_toast == null || string.IsNullOrEmpty(message)) return;
            _toastLabel.text = message;
            _toast.SetActive(true);
            _toastTimer = warningSeconds;
        }

        private IEnumerator Fade(float from, float to, float seconds)
        {
            _fade.gameObject.SetActive(true);
            _fade.blocksRaycasts = true;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                _fade.alpha = Mathf.Lerp(from, to, t / seconds);
                yield return null;
            }
            _fade.alpha = to;
            if (to <= 0f)
            {
                _fade.blocksRaycasts = false;
                _fade.gameObject.SetActive(false);
            }
        }

        private void BuildUi()
        {
            var root = new GameObject("DayEndCanvas", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();

            // Confirm popup (Godot PopUpUi)
            var panel = Panel("Confirm", root.transform, new Color(0.15f, 0.12f, 0.16f, 0.95f));
            Anchor(panel, new Vector2(0.5f, 0.5f), new Vector2(760, 280));
            _confirmLabel = Label(panel.transform, confirmText, 34);
            var lr = _confirmLabel.rectTransform;
            lr.anchorMin = new Vector2(0, 0.4f); lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(40, 0); lr.offsetMax = new Vector2(-40, -30);
            Button(panel.transform, "Yes", new Vector2(-130, 60), Sleep);
            Button(panel.transform, "No", new Vector2(130, 60), () => _confirm.SetActive(false));
            _confirm = panel;
            _confirm.SetActive(false);

            // Warning toast (Godot WarningPanel)
            var toast = Panel("Warning", root.transform, new Color(0.15f, 0.12f, 0.16f, 0.9f));
            var tr = (RectTransform)toast.transform;
            tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.sizeDelta = new Vector2(900, 90);
            tr.anchoredPosition = new Vector2(0, -40);
            _toastLabel = Label(toast.transform, "", 30);
            _toastLabel.rectTransform.anchorMin = Vector2.zero;
            _toastLabel.rectTransform.anchorMax = Vector2.one;
            _toastLabel.rectTransform.offsetMin = _toastLabel.rectTransform.offsetMax = Vector2.zero;
            _toast = toast;
            _toast.SetActive(false);

            // Fade (Godot FadeInAndOutUi)
            var fade = Panel("Fade", root.transform, Color.black);
            var fr = (RectTransform)fade.transform;
            fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one;
            fr.offsetMin = fr.offsetMax = Vector2.zero;
            _fade = fade.AddComponent<CanvasGroup>();
            _fade.alpha = 0f;
            fade.SetActive(false);
        }

        private static GameObject Panel(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            return go;
        }

        private static void Anchor(GameObject go, Vector2 anchor, Vector2 size)
        {
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
        }

        private static TMP_Text Label(Transform parent, string text, float size)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.color = new Color(0.996f, 0.953f, 0.886f);
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        private static void Button(Transform parent, string text, Vector2 pos, UnityEngine.Events.UnityAction onClick)
        {
            var go = Panel(text + " Button", parent, Color.white);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(200, 64);
            rt.anchoredPosition = pos;
            var b = go.AddComponent<Button>();
            var c = b.colors;
            c.normalColor = new Color(0.867f, 0.478f, 0.235f);
            c.highlightedColor = new Color(0.93f, 0.58f, 0.33f);
            c.pressedColor = new Color(0.7f, 0.38f, 0.18f);
            c.selectedColor = c.highlightedColor;
            b.colors = c;
            b.onClick.AddListener(onClick);
            var label = Label(go.transform, text, 30);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        }

        // ── Helpers ────────────────────────────────────────────────────────

        private static Vector2Int ToCell(Vector3Int c) => new Vector2Int(c.x, c.y);

        // ── Sleep spot tile (Godot DayEndController.SetDayEndCell) ─────────

        private void PaintSleepSpot()
        {
            if (sleepSpotTile == null && MuseumRuntimeConfig.Instance != null)
                sleepSpotTile = MuseumRuntimeConfig.Instance.sleepSpotTile;
            if (sleepSpotTile == null) return;

            if (floorTilemap == null)
            {
                var cell = new Vector3Int(sleepCell.x, sleepCell.y, 0);
                foreach (var tm in FindObjectsByType<Tilemap>(FindObjectsSortMode.None))
                    if (tm.HasTile(cell) && tm.GetTile(cell) != sleepSpotTile) { floorTilemap = tm; break; }
                if (floorTilemap == null)
                {
                    Debug.LogWarning($"[DayEndSystem] No floor tilemap with a tile at {sleepCell} — " +
                                     "assign Floor Tilemap to show the sleep spot.", this);
                    return;
                }
            }

            floorTilemap.SetTile(new Vector3Int(sleepCell.x, sleepCell.y, 0), sleepSpotTile);
        }

        // Painting the floor over the sleep spot, or reloading, puts the plain floor back first.
        private void OnFloorTilePainted(Vector2Int cell, string tileName)
        {
            if (cell == sleepCell) RepaintSleepSpotNextFrame();
        }

        private void RepaintSleepSpotNextFrame()
        {
            if (isActiveAndEnabled) StartCoroutine(RepaintNextFrame());
        }

        private IEnumerator RepaintNextFrame()
        {
            yield return null;
            PaintSleepSpot();
        }

        private void PlaceMarker()
        {
            if (sleepSpotMarker == null || grid == null) return;
            var local = grid.CellToLocalInterpolated(new Vector3(sleepCell.x + 0.5f, sleepCell.y + 0.5f, 0f));
            var world = grid.transform.TransformPoint(local);
            world.z = 0f;
            sleepSpotMarker.transform.position = world;
        }
    }
}
