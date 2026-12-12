using System;
using System.Collections.Generic;
using ProjectMuseum.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Zenject;

namespace ProjectMuseum.Builder
{
    /// <summary>
    /// Places museum objects (Exhibit / DecorationShop / DecorationOther /
    /// Sanitation) using real prefabs — one per (category, footprint size), assigned
    /// in <see cref="PlaceablePrefabConfig"/> — so ghosts and placed objects use an
    /// artist-built shape rather than a runtime-computed sprite size. The prefab is
    /// shared by every variation of that size; the specific look is applied by
    /// swapping in that variation's cropped artwork via
    /// <see cref="PlaceableObjectView.ApplyVariationSprite"/> right after spawning.
    ///
    ///  • Builder card click → look up the variation's size + texture, spawn a ghost
    ///    copy of that size's prefab (with the right sprite already applied) that
    ///    follows the mouse (snapped to the grid), tinted green/red for
    ///    valid+affordable / not.
    ///  • Left-click places (stays in placement mode so you can place several).
    ///  • Right-click / Esc cancels.
    ///  • On Start (and after a save load), every object already in the data is
    ///    respawned from its prefab.
    ///
    /// Flooring/Wallpaper card clicks are ignored here — handled elsewhere.
    /// </summary>
    public class MuseumObjectPlacementSystem : MonoBehaviour
    {
        [Inject] private MuseumDataModel _model;
        [Inject] private BuilderDatabase _database;
        [Inject] private PlaceablePrefabConfig _prefabConfig;
        [Inject] private MuseumArtifactDatabase _artifactDatabase;

        [Header("Scene references")]
        [SerializeField] private Grid grid;
        [Tooltip("Parent for spawned museum objects (keeps hierarchy tidy).")]
        [SerializeField] private Transform objectsParent;
        [Tooltip("Fine-tune nudge (world units) applied after snapping to the tile's " +
                 "corner — use this if objects still sit a few pixels off the tile's " +
                 "front vertex after the bottom-pivot fix (e.g. from cell gap/art padding).")]
        [SerializeField] private Vector2 anchorOffset = Vector2.zero;

        [Header("Ghost preview")]
        [SerializeField] private Color validTint = new Color(0.5f, 1f, 0.5f, 0.75f);
        [SerializeField] private Color invalidTint = new Color(1f, 0.4f, 0.4f, 0.75f);

        [Header("Diagnostics")]
        [Tooltip("Log why a click didn't place anything (over UI / no space / can't afford).")]
        [SerializeField] private bool logPlacementBlocks = true;

        [Header("Rotation (matches Godot: Q/E rotate the pending ghost through its frames)")]
        [Tooltip("Advances the rotation frame forward (+1, wraps). Godot: Q.")]
        [SerializeField] private Key rotateForwardKey = Key.Q;
        [Tooltip("Advances the rotation frame backward (-1, wraps). Godot: E.")]
        [SerializeField] private Key rotateBackwardKey = Key.E;

        [Tooltip("Footprint-aware depth sorter for placed objects + ghost. " +
                 "Auto-added to this GameObject if left empty.")]
        [SerializeField] private MuseumSortingSystem sortingSystem;

        private Camera _cam;

        // Ghost/pending placement state
        private bool _isPlacing;
        private BuilderCardType _pendingType;
        private string _pendingName;
        private BuilderDatabase.PlacementInfo _pendingInfo;
        private int _pendingRotationFrame;
        private GameObject _ghostGo;
        private PlaceableObjectView _ghostView;
        private Vector2Int _lastGhostAnchor;
        private bool _hasGhostAnchor;

        // Move mode (exhibit editor ▸ Move): the ghost relocates an existing object.
        private string _movingId;
        private GameObject _movingOriginal;

        // Spawned visuals by PlacedObjectData.Id (for removal support)
        private readonly Dictionary<string, GameObject> _spawned = new();

        private static readonly BuilderCardType[] PlaceableTypes =
        {
            BuilderCardType.Exhibit, BuilderCardType.DecorationShop,
            BuilderCardType.DecorationOther, BuilderCardType.Sanitation
        };

        // ── Lifecycle ───────────────────────────────────────────────────

        private void Awake()
        {
            _cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            if (grid == null) grid = FindFirstObjectByType<Grid>();
            if (objectsParent == null) objectsParent = transform;
            if (sortingSystem == null)
            {
                sortingSystem = GetComponent<MuseumSortingSystem>();
                if (sortingSystem == null) sortingSystem = gameObject.AddComponent<MuseumSortingSystem>();
            }
        }

        private void OnEnable()
        {
            BuilderActions.OnClickBuilderCard += OnClickBuilderCard;
            BuilderActions.OnRequestMoveObject += BeginMove;
            BuilderActions.OnRequestCancelPlacement += OnCancelRequested;
            BuilderActions.OnObjectRemoved += OnObjectRemoved;
            BuilderActions.OnMuseumDataReloaded += OnDataReloaded;
        }

        private void OnDisable()
        {
            BuilderActions.OnClickBuilderCard -= OnClickBuilderCard;
            BuilderActions.OnRequestMoveObject -= BeginMove;
            BuilderActions.OnRequestCancelPlacement -= OnCancelRequested;
            BuilderActions.OnObjectRemoved -= OnObjectRemoved;
            BuilderActions.OnMuseumDataReloaded -= OnDataReloaded;
            CancelPlacement();
        }

        private void Start()
        {
            if (!ValidateInjection()) return;
            _model.EnsureInitialized(); // guard against Start-vs-IInitializable order races
            SpawnLoadedObjects();
        }

        /// <summary>
        /// Zenject only fills [Inject] fields when a SceneContext with MuseumInstaller
        /// is present. Without it these stay null and every click would silently
        /// throw — fail loudly and disable instead.
        /// </summary>
        private bool ValidateInjection()
        {
            if (_model != null && _database != null && _prefabConfig != null) return true;
            Debug.LogError("[MuseumObjectPlacementSystem] Missing injected dependency — add a " +
                "Zenject SceneContext to this scene with MuseumInstaller in its Scriptable Object " +
                "Installers, and make sure MuseumInstaller has a PlaceablePrefabConfig assigned " +
                "(see README_Builder_Setup.md). Disabling placement.", this);
            enabled = false;
            return false;
        }

        /// <summary>Data was replaced (save load / new game) — rebuild all visuals.</summary>
        private void OnDataReloaded()
        {
            CancelPlacement();
            ClearAllSpawned();
            SpawnLoadedObjects();
        }

        private void ClearAllSpawned()
        {
            foreach (GameObject go in _spawned.Values)
                if (go != null) Destroy(go);
            _spawned.Clear();
            // Everything visual is gone (ghost was cancelled just before this in
            // OnDataReloaded) — reset the sorter; respawning re-registers each object.
            sortingSystem.ClearAll();
        }

        /// <summary>Respawn visuals for every object already in the data (save load).</summary>
        private void SpawnLoadedObjects()
        {
            int count = 0;
            foreach (PlacedObjectData placed in _model.PlacedObjects)
                if (SpawnVisual(placed) != null) count++;
            if (count > 0)
                Debug.Log($"[MuseumObjectPlacementSystem] Respawned {count} saved object(s).");
        }

        // ── Card click → start placing ──────────────────────────────────

        private void OnClickBuilderCard(BuilderCardType type, string cardName)
        {
            if (Array.IndexOf(PlaceableTypes, type) < 0)
            {
                // Flooring/wallpaper card — those systems take over; drop any
                // pending object ghost so two placement modes never run at once.
                CancelPlacement();
                return;
            }
            if (_model == null || _database == null || _prefabConfig == null) return; // guarded + logged in Start

            if (!_database.TryGetPlacementInfo(type, cardName, out BuilderDatabase.PlacementInfo info))
            {
                Debug.LogWarning($"[MuseumObjectPlacementSystem] Unknown variation '{cardName}' ({type}).");
                return;
            }

            GameObject prefab = _prefabConfig.GetPrefab(type, info.WidthInTiles, info.LengthInTiles);
            if (prefab == null) return; // PlaceablePrefabConfig already logged the configured sizes

            CancelPlacement(); // replace any pending ghost

            _pendingType = type;
            _pendingName = cardName;
            _pendingInfo = info;
            _pendingRotationFrame = 0; // fresh session for a newly-selected card starts unrotated
            _isPlacing = true;

            _ghostGo = Instantiate(prefab);
            _ghostGo.name = $"Ghost_{cardName}";
            _ghostView = _ghostGo.GetComponent<PlaceableObjectView>();
            if (_ghostView == null) _ghostView = _ghostGo.AddComponent<PlaceableObjectView>();
            RefreshGhostSprite();
            StripGhostComponents(_ghostGo);

            // Museum sorting owns depth for grid objects — register the ghost at the
            // currently hovered cell; Update() re-registers it whenever the cell changes.
            Mouse mouseNow = Mouse.current;
            Vector2Int startAnchor = mouseNow != null ? MouseCell(mouseNow) : Vector2Int.zero;
            sortingSystem.RegisterObject(_ghostGo, startAnchor, info.WidthInTiles, info.LengthInTiles);
            _lastGhostAnchor = startAnchor;
            _hasGhostAnchor = true;

            BuilderActions.OnPlacementStarted?.Invoke(type, cardName);
        }

        /// <summary>
        /// A ghost shouldn't collide or otherwise act like a real placed object —
        /// and it must not carry an active YSortable, or it would fight the
        /// MuseumSortingSystem over sortingOrder.
        /// </summary>
        private static void StripGhostComponents(GameObject go)
        {
            foreach (Collider2D c in go.GetComponentsInChildren<Collider2D>(true)) c.enabled = false;
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (YSortable y in go.GetComponentsInChildren<YSortable>(true)) Destroy(y);
        }

        /// <summary>Re-crop the ghost's sprite to the current pending rotation frame.</summary>
        private void RefreshGhostSprite()
        {
            _ghostView.ApplyVariationSprite(BuilderSpriteUtil.PlacementFrame(
                _pendingInfo.Texture, _pendingInfo.Frames, _pendingInfo.NumberOfFrames, _pendingRotationFrame));
        }

        /// <summary>
        /// Q/E step the pending object through its rotation frames (Godot parity —
        /// there it's a Sprite2D.Frame swap, not a transform rotation, wrapping at
        /// NumberOfFrames; footprint size never changes with rotation). A no-op if
        /// the variation only has one frame. Rotation persists across placing
        /// several objects in the same session (only resets when a new card is
        /// clicked) so you can lay down a row all facing the same way.
        /// </summary>
        private void HandleRotationInput(Keyboard kb)
        {
            if (kb == null || _pendingInfo.NumberOfFrames <= 1) return;

            int frames = _pendingInfo.NumberOfFrames;
            int delta = 0;
            if (kb[rotateForwardKey].wasPressedThisFrame) delta = 1;
            else if (kb[rotateBackwardKey].wasPressedThisFrame) delta = -1;
            if (delta == 0) return;

            _pendingRotationFrame = ((_pendingRotationFrame + delta) % frames + frames) % frames;
            RefreshGhostSprite();
            BuilderActions.OnPlacementRotated?.Invoke(_pendingRotationFrame);
        }

        // ── Ghost follow + place/cancel ──────────────────────────────────

        private void Update()
        {
            if (!_isPlacing || _ghostGo == null) return;

            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            Keyboard kb = Keyboard.current;

            if (mouse.rightButton.wasPressedThisFrame || (kb != null && kb.escapeKey.wasPressedThisFrame))
            {
                CancelPlacement();
                BuilderActions.OnPlacementCancelled?.Invoke();
                return;
            }

            HandleRotationInput(kb);

            Vector2Int anchor = MouseCell(mouse);
            _ghostGo.transform.position = CellToWorld(anchor);
            // Re-sort whenever the ghost lands on a new cell (dynamic, like Godot's
            // OnItemUpdated re-sort) — no need to re-run while it stays on one tile.
            if (!_hasGhostAnchor || anchor != _lastGhostAnchor)
            {
                sortingSystem.UpdateObjectFootprint(_ghostGo, anchor,
                    _pendingInfo.WidthInTiles, _pendingInfo.LengthInTiles);
                _lastGhostAnchor = anchor;
                _hasGhostAnchor = true;
            }

            bool canPlace = _model.CanPlace(anchor, _pendingInfo.WidthInTiles, _pendingInfo.LengthInTiles, _movingId);
            bool canAfford = _model.CanAfford(_pendingInfo.Cost);
            bool valid = canPlace && canAfford;
            _ghostView.SetGhostTint(valid ? validTint : invalidTint);

            if (!mouse.leftButton.wasPressedThisFrame) return;

            bool overUi = IsPointerOverUi();
            if (overUi)
            {
                if (logPlacementBlocks)
                    Debug.Log("[MuseumObjectPlacementSystem] Click ignored — pointer is over UI.");
            }
            else if (!valid)
            {
                if (logPlacementBlocks)
                    Debug.Log($"[MuseumObjectPlacementSystem] Can't place at {anchor} — " +
                        (!canPlace ? "blocked or undeveloped tile(s)." : $"can't afford (${_pendingInfo.Cost})."));
            }
            else
            {
                TryPlaceAt(anchor);
            }
        }

        private void TryPlaceAt(Vector2Int anchor)
        {
            if (_movingId != null)
            {
                FinishMove(anchor);
                return;
            }

            PlacedObjectData placed = _model.PlaceObject(
                _pendingType, _pendingName, anchor,
                _pendingInfo.WidthInTiles, _pendingInfo.LengthInTiles, _pendingInfo.Cost,
                _pendingRotationFrame);
            if (placed == null) return; // model already logged why

            SpawnVisual(placed);
            // Stays in placement mode so several can be placed in a row; right-click/Esc to stop.
        }

        // ── Move mode ───────────────────────────────────────────────────

        /// <summary>
        /// Pick up a placed object (exhibit editor ▸ Move): the original hides and a free ghost
        /// follows the mouse — same rotation (Q/E still work) and validity rules, with the
        /// object's own tiles counting as free. Left-click drops it (same Id, so an exhibit keeps
        /// its artifacts); right-click/Esc puts it back untouched.
        /// </summary>
        public void BeginMove(string objectId)
        {
            if (_model == null || _database == null || _prefabConfig == null) return;
            PlacedObjectData placed = null;
            foreach (PlacedObjectData p in _model.PlacedObjects)
                if (p.Id == objectId) { placed = p; break; }
            if (placed == null) return;

            OnClickBuilderCard(placed.Type, placed.VariationName); // builds the ghost
            if (!_isPlacing) return;

            _movingId = objectId;
            _pendingInfo.Cost = 0f;
            _pendingRotationFrame = placed.RotationFrame;
            RefreshGhostSprite();
            if (_spawned.TryGetValue(objectId, out GameObject original) && original != null)
            {
                _movingOriginal = original;
                original.SetActive(false);
            }
        }

        private void FinishMove(Vector2Int anchor)
        {
            string id = _movingId;
            if (!_model.MoveObject(id, anchor, _pendingRotationFrame)) return;

            if (_movingOriginal != null)
            {
                sortingSystem.UnregisterObject(_movingOriginal);
                Destroy(_movingOriginal);
            }
            _spawned.Remove(id);
            _movingOriginal = null;
            _movingId = null;

            CancelPlacement();
            BuilderActions.OnPlacementCancelled?.Invoke();

            foreach (PlacedObjectData p in _model.PlacedObjects)
                if (p.Id == id) { SpawnVisual(p); break; }
        }

        private void OnCancelRequested()
        {
            if (!_isPlacing) return;
            CancelPlacement();
            BuilderActions.OnPlacementCancelled?.Invoke();
        }

        private void CancelPlacement()
        {
            if (_movingId != null)
            {
                if (_movingOriginal != null) _movingOriginal.SetActive(true); // cancelled: put it back
                _movingId = null;
                _movingOriginal = null;
            }

            _isPlacing = false;
            if (_ghostGo != null)
            {
                if (sortingSystem != null) sortingSystem.UnregisterObject(_ghostGo);
                Destroy(_ghostGo);
            }
            _ghostGo = null;
            _ghostView = null;
            _hasGhostAnchor = false;
        }

        private void OnObjectRemoved(PlacedObjectData placed)
        {
            if (_spawned.TryGetValue(placed.Id, out GameObject go) && go != null)
            {
                sortingSystem.UnregisterObject(go);
                Destroy(go);
            }
            _spawned.Remove(placed.Id);
        }

        // ── Visual spawning ──────────────────────────────────────────────

        private GameObject SpawnVisual(PlacedObjectData placed)
        {
            if (!_database.TryGetPlacementInfo(placed.Type, placed.VariationName,
                    out BuilderDatabase.PlacementInfo info))
            {
                Debug.LogWarning($"[MuseumObjectPlacementSystem] No variation data for saved " +
                                 $"object '{placed.VariationName}' ({placed.Type}) — skipped.");
                return null;
            }

            GameObject prefab = _prefabConfig.GetPrefab(placed.Type, info.WidthInTiles, info.LengthInTiles);
            if (prefab == null) return null; // PlaceablePrefabConfig already logged the configured sizes

            GameObject go = Instantiate(prefab, objectsParent);
            go.name = $"{placed.Type}_{placed.VariationName}";
            go.transform.position = CellToWorld(placed.AnchorCell);

            var view = go.GetComponent<PlaceableObjectView>();
            if (view == null) view = go.AddComponent<PlaceableObjectView>();
            view.ApplyVariationSprite(BuilderSpriteUtil.PlacementFrame(
                info.Texture, info.Frames, info.NumberOfFrames, placed.RotationFrame));
            view.Initialize(placed);

            // Exhibits display their assigned artifacts on their pre-placed slot renderers.
            // Runs BEFORE RegisterObject so the artifacts' sort-offset markers are in
            // place when the sorting system captures this object's renderers.
            if (view is ExhibitObjectView exhibitView)
                exhibitView.SetupArtifacts(_model, _artifactDatabase, placed.WidthInTiles);

            // MuseumSortingSystem now owns depth for placed objects — remove any
            // YSortable the prefab carries so the two never fight over sortingOrder.
            foreach (YSortable y in go.GetComponentsInChildren<YSortable>(true)) Destroy(y);
            sortingSystem.RegisterObject(go, placed.AnchorCell, placed.WidthInTiles, placed.LengthInTiles);

            _spawned[placed.Id] = go;
            return go;
        }

        // ── Helpers ───────────────────────────────────────────────────────

        private Vector2Int MouseCell(Mouse mouse)
        {
            Vector3 world = _cam.ScreenToWorldPoint(mouse.position.ReadValue());
            world.z = 0f;
            Vector3Int cell = grid.WorldToCell(world);
            return new Vector2Int(cell.x, cell.y);
        }

        private Vector3 CellToWorld(Vector2Int cell)
        {
            // NOT GetCellCenterWorld: for an Isometric grid, the cell's CENTER and its
            // CORNER differ diagonally in world space (not just vertically), which is
            // why objects were rendering offset down-and-right of the hovered tile.
            // CellToWorld gives the corner — the tile's front/bottom vertex — which is
            // what a bottom-pivoted sprite should be anchored to.
            Vector3 pos = grid.CellToWorld(new Vector3Int(cell.x, cell.y, 0)) + (Vector3)anchorOffset;
            pos.z = 0f;
            return pos;
        }

        private static bool IsPointerOverUi() =>
            EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }
}
