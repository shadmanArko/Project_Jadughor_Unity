using System;
using System.Collections;
using System.Collections.Generic;
using ProjectMuseum.Builder;
using ProjectMuseum.Characters;
using ProjectMuseum.Data;
using ProjectMuseum.Narrative;
using UnityEngine;
using Zenject;

namespace ProjectMuseum.Staff
{
    /// <summary>
    /// Recruiting, firing and paying museum staff.
    ///
    /// - <b>Staff ▸ Hiring</b> in the bottom bar lists <see cref="GetHiringCards"/> (one card per
    ///   role: name, hire cost, character sprite as the icon). Clicking a card hires one: the cost is
    ///   paid, the new hire walks in from the entrance tile and settles on a free home tile near it.
    /// - <see cref="Fire"/>: drops their task, walks out through the entrance, is removed.
    /// - Hired staff are saved (<see cref="MuseumData.Staff"/>) and restored on Continue.
    /// - Wages: every new game day, each staff member's daily wage is deducted.
    /// - Staff placed in the scene by hand count as already hired (no fee, not saved) and register
    ///   themselves; they're also the default template to clone when a role has none assigned.
    /// </summary>
    [AddComponentMenu("Project Museum/Staff/Staff Manager")]
    public class StaffManager : MonoBehaviour
    {
        [Serializable]
        public class RoleConfig
        {
            public StaffRole role = StaffRole.Janitor;
            public string displayName = "Janitor";
            [Tooltip("Prefab (or scene object) to clone. Empty = clone the first staff member of " +
                     "this role already in the scene.")]
            public GameObject template;
            [Tooltip("Card icon. Empty = the template's character sprite (idle, facing front).")]
            public Sprite icon;
            [Min(0f)] public float hireCost = 100f;
            [Min(0f)] public float dailyWage = 40f;
        }

        [SerializeField] private List<RoleConfig> roles = new List<RoleConfig> { new RoleConfig() };
        [Tooltip("Museum floor tile new hires appear on and fired staff leave by. " +
                 "Match GuestController's Door Inside Cell.")]
        [SerializeField] private Vector2Int entranceCell = new Vector2Int(5, 0);
        [Tooltip("Sheet frame used for the auto icon (janitor sheet: 16 = idle, facing front).")]
        [SerializeField, Min(0)] private int iconFrame = 16;
        [SerializeField] private bool payDailyWages = true;
        [SerializeField] private Transform staffParent;

        [InjectOptional] private MuseumDataModel _model;
        [InjectOptional] private DiContainer _container;

        private readonly List<StaffAgent> _staff = new List<StaffAgent>();
        private readonly Dictionary<StaffAgent, string> _recordIds = new Dictionary<StaffAgent, string>();
        private readonly Dictionary<StaffRole, Sprite> _autoIcons = new Dictionary<StaffRole, Sprite>();
        private int _lastDayKey = -1;

        public IReadOnlyList<StaffAgent> Staff => _staff;
        public Vector2Int EntranceCell => entranceCell;
        public event Action<StaffAgent> Hired;
        public event Action<StaffAgent> Fired;

        private void OnEnable()
        {
            MuseumActions.OnTimeUpdated += OnClockTick;
            BuilderActions.OnClickBuilderCard += OnClickBuilderCard;
        }

        private void OnDisable()
        {
            MuseumActions.OnTimeUpdated -= OnClockTick;
            BuilderActions.OnClickBuilderCard -= OnClickBuilderCard;
        }

        private IEnumerator Start()
        {
            _model?.EnsureInitialized();
            // Hand-placed staff register in their own Start; wait a frame so they can act as templates.
            yield return null;
            RestoreHiredStaff();
        }

        // ── Roster ─────────────────────────────────────────────────────────

        /// <summary>Hand-placed staff call this from their Start. No fee.</summary>
        public void Register(StaffAgent agent)
        {
            if (agent != null && !_staff.Contains(agent)) _staff.Add(agent);
        }

        public void Unregister(StaffAgent agent)
        {
            _staff.Remove(agent);
            _recordIds.Remove(agent);
        }

        public RoleConfig GetConfig(StaffRole role) => roles.Find(r => r.role == role);

        public int CountOf(StaffRole role)
        {
            var n = 0;
            foreach (var s in _staff) if (s != null && s.Role == role) n++;
            return n;
        }

        // ── Hiring cards (Staff ▸ Hiring) ──────────────────────────────────

        public List<BuilderCardData> GetHiringCards()
        {
            var cards = new List<BuilderCardData>();
            foreach (var r in roles)
                cards.Add(new BuilderCardData(BuilderCardType.Staff, r.displayName, $"${r.hireCost:0.##}", IconFor(r)));
            return cards;
        }

        private void OnClickBuilderCard(BuilderCardType type, string cardName)
        {
            if (type != BuilderCardType.Staff) return;
            var config = roles.Find(r => r.displayName == cardName);
            if (config == null) return;

            if (!TryChooseHomeCell(out var home))
            {
                MuseumActions.OnNeedOfWarning?.Invoke("No free floor tile for a new staff member.");
                return;
            }

            var agent = Hire(config.role, home);
            if (agent != null)
                MuseumActions.OnNeedOfWarning?.Invoke($"Hired a {config.displayName} for ${config.hireCost:0.##}.");
        }

        // ── Hire / fire ────────────────────────────────────────────────────

        /// <summary>
        /// Recruit one staff member who will live on <paramref name="homeCell"/>.
        /// Returns null if the role isn't configured, there's no template, or funds are short.
        /// </summary>
        public StaffAgent Hire(StaffRole role, Vector2Int homeCell)
        {
            var config = GetConfig(role);
            if (config == null)
            {
                Debug.LogWarning($"[StaffManager] No config for role {role}.", this);
                return null;
            }

            if (_model != null && !_model.CanAfford(config.hireCost))
            {
                MuseumActions.OnNeedOfWarning?.Invoke($"Not enough money to hire a {config.displayName} (${config.hireCost:0.##}).");
                return null;
            }

            var agent = Spawn(config, entranceCell, homeCell);
            if (agent == null) return null;

            _model?.AddMoney(-config.hireCost);
            if (_model != null) _recordIds[agent] = _model.AddHiredStaff((int)role, homeCell).Id;
            Hired?.Invoke(agent);
            StaffActions.OnStaffHired?.Invoke(agent);
            Debug.Log($"[StaffManager] Hired {role} for ${config.hireCost}; home {homeCell}.", this);
            return agent;
        }

        /// <summary>The staff member walks out through the entrance, then is destroyed.</summary>
        public void Fire(StaffAgent agent)
        {
            if (agent == null || !_staff.Remove(agent)) return;
            if (_recordIds.TryGetValue(agent, out var id)) _model?.RemoveHiredStaff(id);
            _recordIds.Remove(agent);
            Fired?.Invoke(agent);
            StaffActions.OnStaffFired?.Invoke(agent);
            agent.Dismiss(entranceCell, () => Destroy(agent.gameObject));
        }

        private StaffAgent Spawn(RoleConfig config, Vector2Int startCell, Vector2Int homeCell)
        {
            var template = config.template != null ? config.template : FindSceneTemplate(config.role);
            if (template == null)
            {
                Debug.LogWarning($"[StaffManager] No template for {config.role} — assign one, or place one in the scene.", this);
                return null;
            }

            var parent = staffParent != null ? staffParent : transform;
            var go = _container != null ? _container.InstantiatePrefab(template, parent) : Instantiate(template, parent);
            go.name = $"{config.displayName} (hired)";
            go.SetActive(true);

            var agent = go.GetComponent<StaffAgent>();
            if (agent == null)
            {
                Debug.LogError($"[StaffManager] Template '{template.name}' has no StaffAgent.", this);
                Destroy(go);
                return null;
            }

            agent.BeginHired(startCell, homeCell, this);
            _staff.Add(agent);
            return agent;
        }

        private void RestoreHiredStaff()
        {
            if (_model == null) return;
            foreach (var record in _model.HiredStaff)
            {
                var config = GetConfig((StaffRole)record.Role);
                if (config == null) continue;
                var agent = Spawn(config, record.HomeCell, record.HomeCell); // already working here: start at home
                if (agent != null) _recordIds[agent] = record.Id;
            }
        }

        private GameObject FindSceneTemplate(StaffRole role)
        {
            foreach (var s in _staff)
                if (s != null && s.Role == role && !_recordIds.ContainsKey(s)) return s.gameObject;
            foreach (var s in _staff)
                if (s != null && s.Role == role) return s.gameObject;
            return null;
        }

        /// <summary>
        /// A free walkable tile near the entrance (2+ tiles in), not next to another staff home,
        /// so hires spread out instead of stacking on one tile.
        /// </summary>
        private bool TryChooseHomeCell(out Vector2Int home)
        {
            home = default;
            if (_model == null) return false;

            var best = int.MaxValue;
            var found = false;
            foreach (var tile in _model.Tiles)
            {
                if (!tile.Walkable) continue;
                var d = Mathf.Abs(tile.X - entranceCell.x) + Mathf.Abs(tile.Y - entranceCell.y);
                if (d < 2 || d >= best || IsNearAnotherHome(tile.Cell)) continue;
                best = d;
                home = tile.Cell;
                found = true;
            }
            return found;
        }

        private bool IsNearAnotherHome(Vector2Int cell)
        {
            foreach (var s in _staff)
                if (s != null && Mathf.Abs(s.HomeCell.x - cell.x) + Mathf.Abs(s.HomeCell.y - cell.y) <= 1) return true;
            return false;
        }

        // ── Icons ──────────────────────────────────────────────────────────

        private Sprite IconFor(RoleConfig config)
        {
            if (config.icon != null) return config.icon;
            if (_autoIcons.TryGetValue(config.role, out var cached) && cached != null) return cached;

            var template = config.template != null ? config.template : FindSceneTemplate(config.role);
            var sheet = template != null ? template.GetComponentInChildren<SheetSpriteRenderer>(true) : null;
            if (sheet == null || sheet.Sheet == null || sheet.Columns <= 0 || sheet.Rows <= 0) return null;

            // Cut one cell out of the character's existing sheet (row 0 = top, like the frame index).
            var tex = sheet.Sheet;
            int cw = tex.width / sheet.Columns, ch = tex.height / sheet.Rows;
            int frame = Mathf.Clamp(iconFrame, 0, sheet.Columns * sheet.Rows - 1);
            int col = frame % sheet.Columns, row = frame / sheet.Columns;
            var icon = Sprite.Create(tex, new Rect(col * cw, tex.height - (row + 1) * ch, cw, ch), new Vector2(0.5f, 0f), 32f);
            icon.name = config.displayName + " Icon";
            _autoIcons[config.role] = icon;
            return icon;
        }

        // ── Wages ──────────────────────────────────────────────────────────

        private void OnClockTick(int minutes, int hours, int days, int months, int years)
        {
            var key = (years * 4 + months) * 31 + days;
            if (_lastDayKey < 0) { _lastDayKey = key; return; }
            if (key == _lastDayKey) return;
            _lastDayKey = key;

            if (!payDailyWages || _model == null) return;
            var total = 0f;
            foreach (var s in _staff)
            {
                if (s == null) continue;
                var config = GetConfig(s.Role);
                if (config != null) total += config.dailyWage;
            }

            if (total <= 0f) return;
            _model.AddMoney(-total);
            Debug.Log($"[StaffManager] Paid ${total} in wages to {_staff.Count} staff.", this);
        }

        // ── Debug ──────────────────────────────────────────────────────────

        [ContextMenu("Hire Janitor")]
        private void DebugHireJanitor()
        {
            if (TryChooseHomeCell(out var home)) Hire(StaffRole.Janitor, home);
        }

        [ContextMenu("Fire Last Staff Member")]
        private void DebugFireLast()
        {
            if (_staff.Count > 0) Fire(_staff[_staff.Count - 1]);
        }
    }
}
