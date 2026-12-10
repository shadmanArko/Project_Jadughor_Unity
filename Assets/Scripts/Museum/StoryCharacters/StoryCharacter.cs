using System;
using System.Collections.Generic;
using ProjectMuseum.Builder;
using ProjectMuseum.Characters;
using ProjectMuseum.Data;
using ProjectMuseum.Guests;
using ProjectMuseum.Narrative;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Zenject;

namespace ProjectMuseum.StoryCharacters
{
    /// <summary>
    /// A story character (Professor, the digging buddy, Emily, the opening-scene stand-in player).
    /// Port of Godot's <c>PathNavigatorCharacter</c> + <c>UncontrolledCharacter</c>, built like the
    /// player: this root object moves tile by tile, a "Body" child holds the SheetSpriteRenderer +
    /// Animator (walk_forward / walk_backward / idle_front_facing / idle_back_facing).
    ///
    /// - <see cref="WalkRoute"/>: walk through waypoint tiles in order (Godot StartFollowingDirection),
    ///   pathing around exhibits; then <see cref="Arrived"/> fires.
    /// - <see cref="ShowAt"/> / <see cref="Hide"/>: appear standing on a tile, or vanish.
    /// - Talking: stand next to the character and face them → your E-key art appears above them;
    ///   E (or clicking them) raises <see cref="MuseumActions.OnPlayerInteractWith"/>, plus
    ///   <see cref="tutorialActionOnInteract"/> (the Professor's is "TalkToProfessor").
    ///
    /// Driven by <see cref="StoryCastDirector"/>; it never decides where to go on its own.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryCharacter : MonoBehaviour
    {
        [Header("Identity")]
        [Tooltip("Id used by the story director and OnPlayerInteractWith (e.g. Professor, Buddy, Emily, StoryPlayer).")]
        [SerializeField] private string characterId = "Professor";

        [Header("Movement")]
        [Tooltip("Seconds per tile. The player takes 0.2; Godot story characters walked slower.")]
        [SerializeField, Min(0.05f)] private float stepDuration = 0.4f;
        [Tooltip("Same switch as PlayerController: which axis uses the mirrored art.")]
        [SerializeField] private bool flipOnXAxis = true;

        [Header("Talking")]
        [SerializeField] private bool interactable = true;
        [SerializeField] private Key interactKey = Key.E;
        [Tooltip("The player must face the character, as in Godot.")]
        [SerializeField] private bool requireFacing = true;
        [Tooltip("Tutorial action reported when talked to (Professor: TalkToProfessor). Empty = none.")]
        [SerializeField] private string tutorialActionOnInteract = "";
        [Tooltip("Key prompt shown above the head when the player can talk. Empty = MuseumRuntimeConfig's.")]
        [SerializeField] private Sprite promptSprite;
        [Tooltip("Prompt height above the character's feet, in world units.")]
        [SerializeField] private float promptHeight = 1.75f;

        [Header("Animator states")]
        [SerializeField] private string walkDownState = "walk_forward";
        [SerializeField] private string walkUpState = "walk_backward";
        [SerializeField] private string idleDownState = "idle_front_facing";
        [SerializeField] private string idleUpState = "idle_back_facing";

        [Header("Sorting")]
        [SerializeField] private string insideSortingLayer = "PlacedMuseumObject";
        [Tooltip("Outside the museum (the entrance step) the character draws over the front walls, like guests.")]
        [SerializeField] private string outsideSortingLayer = "Guest";

        [InjectOptional] private MuseumDataModel _model;

        private Grid _grid;
        private Animator _animator;
        private SheetSpriteRenderer _sheet;
        private SpriteRenderer[] _renderers;
        private MuseumSortingSystem _sorting;
        private GuestController _walkGraph;
        private PlayerController _player;
        private GuestPathfinder _pathfinder;
        private Camera _cam;

        private readonly List<Vector2Int> _path = new List<Vector2Int>(64);
        private readonly List<Vector2Int> _route = new List<Vector2Int>();
        private int _pathIndex, _routeIndex;
        private bool _stepping;
        private Vector2Int _stepTarget;
        private Vector3 _stepFrom, _stepTo;
        private float _stepTime;
        private Action _onRouteDone;

        private bool _facingDown = true;
        private bool _flipped;
        private string _currentState;
        private bool _registered;
        private Vector2Int _sortedCell;
        private int _insideLayer, _outsideLayer;

        private SpriteRenderer _prompt;
        private bool _resolved;

        public string Id => characterId;
        public Vector2Int Cell { get; private set; }
        public bool IsShown { get; private set; }
        public bool IsWalking => _stepping || _pathIndex < _path.Count || _routeIndex < _route.Count;

        /// <summary>Raised when a route finishes.</summary>
        public event Action<StoryCharacter> Arrived;

        public void Configure(string id, string tutorialAction)
        {
            characterId = id;
            tutorialActionOnInteract = tutorialAction ?? "";
        }

        // ── Lifecycle ──────────────────────────────────────────────────────

        private void Awake()
        {
            _animator = GetComponentInChildren<Animator>(true);
            _sheet = GetComponentInChildren<SheetSpriteRenderer>(true);
            _renderers = GetComponentsInChildren<SpriteRenderer>(true);
            _pathfinder = new GuestPathfinder(CanStep);
            foreach (var y in GetComponentsInChildren<YSortable>(true)) y.enabled = false;
        }

        private void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            _grid = FindFirstObjectByType<Grid>();
            _walkGraph = FindFirstObjectByType<GuestController>();
            _player = FindFirstObjectByType<PlayerController>();
            _cam = Camera.main;
            _insideLayer = SortingLayer.NameToID(insideSortingLayer);
            _outsideLayer = SortingLayer.NameToID(outsideSortingLayer);
            if (promptSprite == null && MuseumRuntimeConfig.Instance != null)
                promptSprite = MuseumRuntimeConfig.Instance.interactPromptSprite;
            BuildPrompt();
        }

        private void OnDestroy()
        {
            Unregister();
            if (_prompt != null) Destroy(_prompt.gameObject);
        }

        // ── Commands (StoryCastDirector) ───────────────────────────────────

        /// <summary>Appear standing on a tile, facing front (toward the camera) or back.</summary>
        public void ShowAt(Vector2Int cell, bool faceFront)
        {
            Resolve();
            StopWalking();
            Cell = cell;
            transform.position = CellToWorld(cell);
            SetShown(true);
            FaceFrontOrBack(faceFront);
            UpdateSorting(cell);
        }

        public void Hide()
        {
            StopWalking();
            SetShown(false);
            Unregister();
            if (_prompt != null) _prompt.enabled = false;
        }

        /// <summary>
        /// Walk through <paramref name="waypoints"/> in order, then call <paramref name="onDone"/>.
        /// Shows the character if hidden. A waypoint that can't be reached is jumped to, so the
        /// story never stalls on a blocked tile.
        /// </summary>
        public void WalkRoute(IList<Vector2Int> waypoints, Action onDone = null)
        {
            Resolve();
            if (!IsShown) ShowAt(Cell, true);
            _route.Clear();
            if (waypoints != null) _route.AddRange(waypoints);
            _routeIndex = 0;
            _onRouteDone = onDone;
            _path.Clear();
            _pathIndex = 0;
            NextLeg();
        }

        public void FaceFrontOrBack(bool front)
        {
            _facingDown = front;
            SetFlip(flipOnXAxis ? false : true); // front/back art unmirrored, like an S/W key press
            PlayState(front ? idleDownState : idleUpState);
        }

        private void StopWalking()
        {
            _stepping = false;
            _path.Clear();
            _pathIndex = 0;
            _route.Clear();
            _routeIndex = 0;
            _onRouteDone = null;
        }

        // ── Main loop ──────────────────────────────────────────────────────

        private void Update()
        {
            if (!IsShown) return;
            var dt = Time.deltaTime;

            if (_stepping)
            {
                ContinueStep(dt);
                if (!_stepping) AfterStep();
            }
            else if (_pathIndex < _path.Count) StartStep();

            UpdateAnimation();
            UpdateTalking();
        }

        private void LateUpdate()
        {
            if (_prompt != null && _prompt.enabled)
                _prompt.transform.position = transform.position + new Vector3(0f, promptHeight, 0f);
        }

        private void AfterStep()
        {
            if (_pathIndex < _path.Count) StartStep();
            else NextLeg();
        }

        private void NextLeg()
        {
            while (_routeIndex < _route.Count)
            {
                var goal = _route[_routeIndex++];
                if (goal == Cell) continue;
                if (_pathfinder.FindPath(Cell, goal, _path, GetInstanceID()) && _path.Count > 0)
                {
                    _pathIndex = 0;
                    StartStep();
                    return;
                }
                // Unreachable (exhibit in the way, wall): jump so the story keeps going.
                Debug.LogWarning($"[StoryCharacter] {characterId} can't reach {goal} from {Cell} — placing it there.", this);
                Cell = goal;
                transform.position = CellToWorld(goal);
                UpdateSorting(goal);
            }

            var done = _onRouteDone;
            _onRouteDone = null;
            done?.Invoke();
            Arrived?.Invoke(this);
        }

        private void StartStep()
        {
            var next = _path[_pathIndex];
            if (!CanStep(Cell, next))
            {
                // Something was placed on the route since planning: re-plan the rest of this leg.
                var goal = _path[_path.Count - 1];
                if (!_pathfinder.FindPath(Cell, goal, _path, GetInstanceID()) || _path.Count == 0)
                {
                    _path.Clear();
                    _pathIndex = 0;
                    NextLeg();
                    return;
                }
                _pathIndex = 0;
                next = _path[0];
            }

            _stepTarget = next;
            _stepFrom = transform.position;
            _stepTo = CellToWorld(next);
            _stepTime = 0f;
            _stepping = true;
            Face(next - Cell);
        }

        private void ContinueStep(float dt)
        {
            _stepTime += dt;
            var t = Mathf.Clamp01(_stepTime / stepDuration);
            transform.position = Vector3.Lerp(_stepFrom, _stepTo, t);
            if (t >= 0.5f) UpdateSorting(_stepTarget);
            if (t < 1f) return;

            transform.position = _stepTo;
            _stepping = false;
            _pathIndex++;
            Cell = _stepTarget;
        }

        // Same walk graph as guests when there is one (museum floor + sidewalks, door pair only),
        // so a character can walk in from outside; otherwise walkable museum floor.
        private bool CanStep(Vector2Int from, Vector2Int to)
        {
            if (_walkGraph != null) return _walkGraph.CanStep(from, to);
            return _model != null && _model.TryGetTile(to, out var tile) && tile.Walkable;
        }

        private bool IsMuseumCell(Vector2Int cell) => _model != null && _model.TryGetTile(cell, out _);

        // ── Talking ────────────────────────────────────────────────────────

        private void UpdateTalking()
        {
            if (_prompt == null) return;
            bool canTalk = CanPlayerTalk();
            _prompt.enabled = canTalk;
            if (!canTalk) return;

            var kb = Keyboard.current;
            bool pressed = kb != null && kb[interactKey].wasPressedThisFrame;
            var mouse = Mouse.current;
            if (!pressed && mouse != null && mouse.leftButton.wasPressedThisFrame && IsMouseOverMe(mouse)) pressed = true;
            if (pressed) Interact();
        }

        private bool CanPlayerTalk()
        {
            if (!interactable || _stepping || _player == null || _player.IsHidden) return false;
            var p = _player.CurrentCell;
            var delta = Cell - new Vector2Int(p.x, p.y);
            if (Mathf.Abs(delta.x) + Mathf.Abs(delta.y) != 1) return false; // orthogonal neighbour
            return !requireFacing || _player.FacingDirection == delta;
        }

        private bool IsMouseOverMe(Mouse mouse)
        {
            if (_cam == null || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) return false;
            var world = _cam.ScreenToWorldPoint(mouse.position.ReadValue());
            world.z = 0f;
            foreach (var r in _renderers)
                if (r != null && r.enabled && r.bounds.Contains(new Vector3(world.x, world.y, r.bounds.center.z))) return true;
            return false;
        }

        /// <summary>The player talked to this character.</summary>
        public void Interact()
        {
            // Turn to the player, as people do.
            if (_player != null)
            {
                var p = _player.CurrentCell;
                Face(new Vector2Int(p.x, p.y) - Cell);
                PlayState(_facingDown ? idleDownState : idleUpState);
            }
            MuseumActions.OnPlayerInteractWith?.Invoke(characterId);
            if (!string.IsNullOrEmpty(tutorialActionOnInteract))
                MuseumActions.OnPlayerPerformedTutorialRequiringAction?.Invoke(tutorialActionOnInteract);
        }

        private void BuildPrompt()
        {
            if (promptSprite == null || _prompt != null) return;
            var go = new GameObject($"{characterId} Talk Prompt");
            go.transform.SetParent(transform.parent, false);
            // Key art is imported at 100 PPU; scale it to the characters' 32 PPU pixel size.
            float scale = promptSprite.pixelsPerUnit / 32f;
            go.transform.localScale = new Vector3(scale, scale, 1f);
            _prompt = go.AddComponent<SpriteRenderer>();
            _prompt.sprite = promptSprite;
            _prompt.sortingLayerID = _outsideLayer;
            _prompt.sortingOrder = short.MaxValue;
            _prompt.enabled = false;
        }

        // ── Presentation ───────────────────────────────────────────────────

        private void SetShown(bool shown)
        {
            IsShown = shown;
            foreach (var r in _renderers) if (r != null) r.enabled = shown;
            _currentState = null;
        }

        private void Face(Vector2Int direction)
        {
            if (direction == Vector2Int.zero) return;
            direction = new Vector2Int(Math.Sign(direction.x), Math.Sign(direction.y));
            if (direction.x != 0 && direction.y != 0) direction.y = 0;
            _facingDown = direction.x < 0 || direction.y < 0;
            var flip = direction.x != 0;
            SetFlip(flipOnXAxis ? flip : !flip);
        }

        private void SetFlip(bool flip)
        {
            if (flip == _flipped) return;
            _flipped = flip;
            if (_sheet != null) _sheet.FlipX = flip;
        }

        private void UpdateAnimation()
        {
            if (_stepping) PlayState(_facingDown ? walkDownState : walkUpState);
            else if (!IsWalking) PlayState(_facingDown ? idleDownState : idleUpState);
        }

        private void PlayState(string state)
        {
            if (_animator == null || string.IsNullOrEmpty(state) || state == _currentState) return;
            if (_animator.runtimeAnimatorController == null) return;
            _currentState = state;
            _animator.Play(state, 0, 0f);
        }

        private void UpdateSorting(Vector2Int cell)
        {
            bool inside = IsMuseumCell(cell);
            if (!inside)
            {
                Unregister();
                foreach (var r in _renderers)
                {
                    if (r == null) continue;
                    r.sortingLayerID = _outsideLayer;
                    r.sortingOrder = -Mathf.RoundToInt(transform.position.y * 100f);
                }
                return;
            }

            foreach (var r in _renderers) if (r != null) r.sortingLayerID = _insideLayer;
            if (_registered && cell == _sortedCell) return;
            if (_sorting == null) _sorting = FindFirstObjectByType<MuseumSortingSystem>();
            if (_sorting == null) return;
            _sortedCell = cell;
            _registered = true;
            _sorting.UpdateObjectFootprintDeferred(gameObject, cell, 1, 1);
        }

        private void Unregister()
        {
            if (!_registered || _sorting == null) return;
            _registered = false;
            _sorting.UnregisterObjectDeferred(gameObject);
        }

        private Vector3 CellToWorld(Vector2Int cell)
        {
            if (_grid == null) return transform.position;
            var world = _grid.transform.TransformPoint(_grid.CellToLocalInterpolated(new Vector3(cell.x, cell.y, 0f)));
            world.z = 0f;
            return world;
        }
    }
}
