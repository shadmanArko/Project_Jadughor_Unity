using System.Collections.Generic;
using ProjectMuseum.Data;
using ProjectMuseum.Narrative;
using UnityEngine;
using Zenject;

namespace ProjectMuseum.Clock
{
    /// <summary>
    /// Museum opening and closing. Owns the open/closed state everything else follows:
    ///
    /// - <b>Hours</b>: opens at <see cref="MuseumInfo.OpeningHour"/> and closes at
    ///   <see cref="MuseumInfo.ClosingHour"/> (9:00–18:00 from the starting data, saved with the
    ///   museum). On load it starts in the right state for the current time.
    /// - <b>Manual</b>: clicking the OPEN/CLOSE sign still toggles it; that holds until the next
    ///   opening or closing time.
    /// - <b>World gate</b> (Godot <c>MuseumGate</c> ClosedDoor/OpenDoor): every wall piece showing an
    ///   OPEN gate slice is swapped for the matching CLOSED slice, and back. The pairs come from
    ///   <c>MuseumRuntimeConfig</c> (Entry_Gate_open (4) ↔ Entry_Gate_close (2), same slicing).
    ///
    /// Everything talks through <see cref="MuseumActions.OnClickMuseumGateToggle"/>, which
    /// GuestController (entry) and MuseumGateSign (sign art) already follow.
    /// Added automatically by MuseumSceneBootstrap.
    /// </summary>
    public class MuseumGateController : MonoBehaviour
    {
        [Tooltip("Open/close automatically at the museum's opening and closing hours.")]
        [SerializeField] private bool followOpeningHours = true;

        [Header("World gate (empty = from MuseumRuntimeConfig)")]
        [SerializeField] private Sprite[] openSprites;
        [SerializeField] private Sprite[] closedSprites;

        [InjectOptional] private MuseumDataModel _model;

        private readonly Dictionary<Sprite, Sprite> _toClosed = new Dictionary<Sprite, Sprite>();
        private readonly Dictionary<Sprite, Sprite> _toOpen = new Dictionary<Sprite, Sprite>();
        private bool _open;
        private bool _known;

        public bool IsOpen => _open;

        private void OnEnable() => MuseumActions.OnClickMuseumGateToggle += OnGateToggled;
        private void OnDisable() => MuseumActions.OnClickMuseumGateToggle -= OnGateToggled;

        private void Start()
        {
            BuildSpritePairs();
            MuseumActions.OnTimeUpdated += OnTimeUpdated;

            var clock = _model != null ? _model.Clock : null;
            var open = !followOpeningHours || clock == null || WithinHours(clock.Hours);
            SetOpen(open, force: true);
        }

        private void OnDestroy() => MuseumActions.OnTimeUpdated -= OnTimeUpdated;

        /// <summary>Open or close the museum (sign, guests and gate all follow).</summary>
        public void SetOpen(bool open, bool force = false)
        {
            if (_known && open == _open && !force) return;
            MuseumActions.OnClickMuseumGateToggle?.Invoke(open); // → OnGateToggled
        }

        private void OnGateToggled(bool open)
        {
            _open = open;
            _known = true;
            ApplyGateSprites();
        }

        private void OnTimeUpdated(int minutes, int hours, int days, int months, int years)
        {
            if (!followOpeningHours || _model == null || minutes != 0) return;
            var info = _model.Info;
            if (hours == info.OpeningHour) SetOpen(true);
            else if (hours == info.ClosingHour) SetOpen(false);
        }

        private bool WithinHours(int hour)
        {
            var info = _model.Info;
            return info.OpeningHour <= info.ClosingHour
                ? hour >= info.OpeningHour && hour < info.ClosingHour
                : hour >= info.OpeningHour || hour < info.ClosingHour; // overnight opening
        }

        // ── World gate ─────────────────────────────────────────────────────

        private void BuildSpritePairs()
        {
            var config = MuseumRuntimeConfig.Instance;
            if ((openSprites == null || openSprites.Length == 0) && config != null) openSprites = config.gateOpenSprites;
            if ((closedSprites == null || closedSprites.Length == 0) && config != null) closedSprites = config.gateClosedSprites;

            var count = Mathf.Min(openSprites?.Length ?? 0, closedSprites?.Length ?? 0);
            for (var i = 0; i < count; i++)
            {
                if (openSprites[i] == null || closedSprites[i] == null) continue;
                _toClosed[openSprites[i]] = closedSprites[i];
                _toOpen[closedSprites[i]] = openSprites[i];
            }

            if (_toClosed.Count == 0)
                Debug.LogWarning("[MuseumGateController] No gate open/closed sprite pairs — the world gate won't " +
                                 "change. Set them in Resources/GameData/MuseumRuntimeConfig.", this);
        }

        /// <summary>
        /// Swap every gate piece in the scene. A scene-wide search, but it only runs when the gate
        /// toggles (a few times a game day), and it also catches wall segments rebuilt by expansion.
        /// </summary>
        private void ApplyGateSprites()
        {
            if (_toClosed.Count == 0) return;
            var map = _open ? _toOpen : _toClosed;
            var swapped = 0;
            foreach (var r in FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.sprite == null || !map.TryGetValue(r.sprite, out var replacement)) continue;
                r.sprite = replacement;
                swapped++;
            }
            if (swapped == 0 && !_open)
                Debug.LogWarning("[MuseumGateController] Closed the museum but found no gate wall piece to swap.", this);
        }
    }
}
