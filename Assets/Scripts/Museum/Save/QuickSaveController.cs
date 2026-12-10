using System.Collections;
using ProjectMuseum.Data;
using ProjectMuseum.DayEnd;
using ProjectMuseum.Narrative;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Zenject;

namespace ProjectMuseum.Save
{
    /// <summary>
    /// Ctrl+S saves the game anywhere in the museum: shows "Saving…", writes Saves/save.json
    /// (museum + player profile, via MuseumDataModel → GameSaveService), then "Game saved".
    /// Main menu Continue loads exactly this. Ignored while the day-end fade is running.
    /// Added automatically by MuseumSceneBootstrap.
    /// </summary>
    public class QuickSaveController : MonoBehaviour
    {
        [SerializeField] private Key modifier = Key.LeftCtrl;
        [SerializeField] private Key saveKey = Key.S;
        [Tooltip("Real seconds the 'Saving…' label stays up before the result shows.")]
        [SerializeField, Min(0f)] private float minimumSavingSeconds = 0.6f;
        [SerializeField, Min(0.2f)] private float resultSeconds = 1.5f;

        [InjectOptional] private MuseumDataModel _model;

        private DayEndSystem _dayEnd;
        private GameObject _badge;
        private TMP_Text _label;
        private bool _saving;

        private void Start()
        {
            _dayEnd = FindFirstObjectByType<DayEndSystem>();
            if (_model == null) Debug.LogWarning("[QuickSaveController] No MuseumDataModel — Ctrl+S can't save.", this);
            BuildBadge();
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || _saving) return;

            var ctrl = kb[modifier].isPressed || kb.rightCtrlKey.isPressed;
            if (ctrl && kb[saveKey].wasPressedThisFrame) Save();
        }

        /// <summary>Save now with the on-screen indicator (also callable from a menu button).</summary>
        public void Save()
        {
            if (_saving || _model == null) return;
            if (_dayEnd != null && _dayEnd.IsSleeping) return;
            StartCoroutine(SaveRoutine());
        }

        private IEnumerator SaveRoutine()
        {
            _saving = true;
            _label.text = "Saving...";
            _badge.SetActive(true);
            yield return null; // let the label draw before the (synchronous) write

            var started = Time.unscaledTime;
            MuseumActions.OnPlayerSavedGame?.Invoke();
            _model.Save();
            var ok = GameSaveService.HasSave;

            var wait = minimumSavingSeconds - (Time.unscaledTime - started);
            if (wait > 0f) yield return new WaitForSecondsRealtime(wait);

            _label.text = ok ? "Game saved" : "Save failed — see Console";
            yield return new WaitForSecondsRealtime(resultSeconds);
            _badge.SetActive(false);
            _saving = false;
        }

        private void BuildBadge()
        {
            var root = new GameObject("QuickSaveCanvas", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 95;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            _badge = new GameObject("Saving Badge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _badge.transform.SetParent(root.transform, false);
            _badge.GetComponent<Image>().color = new Color(0.15f, 0.12f, 0.16f, 0.9f);
            _badge.GetComponent<Image>().raycastTarget = false;
            var rt = (RectTransform)_badge.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
            rt.sizeDelta = new Vector2(320, 70);
            rt.anchoredPosition = new Vector2(-30, 30);

            var text = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            text.transform.SetParent(_badge.transform, false);
            _label = text.GetComponent<TextMeshProUGUI>();
            _label.fontSize = 30;
            _label.color = new Color(0.996f, 0.953f, 0.886f);
            _label.alignment = TextAlignmentOptions.Center;
            _label.raycastTarget = false;
            var lt = _label.rectTransform;
            lt.anchorMin = Vector2.zero;
            lt.anchorMax = Vector2.one;
            lt.offsetMin = lt.offsetMax = Vector2.zero;

            _badge.SetActive(false);
        }
    }
}
