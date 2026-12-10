using System;
using System.Collections.Generic;
using System.IO;
using UniRx;
using UnityEngine;
using Zenject;
using ProjectMuseum.Builder;

namespace ProjectMuseum.Data
{
    /// <summary>
    /// The single authority over <see cref="MuseumData"/> — every mutation (place,
    /// remove, expand, paint floor) goes through here. Zenject-bound (see
    /// <c>MuseumInstaller</c>), exposes state via UniRx reactive properties and
    /// raises <see cref="BuilderActions"/> events after each mutation.
    ///
    /// Persistence: JSON at <see cref="SavePath"/>. The injected
    /// <see cref="MuseumDataAsset"/> is the live working copy (inspectable in the
    /// editor); the JSON is the real save. Later this folds into the master SaveData.
    /// </summary>
    public class MuseumDataModel : IInitializable, IDisposable
    {
        private readonly MuseumDataAsset _asset;

        private readonly ReactiveProperty<float> _money = new(0f);
        private readonly ReactiveProperty<int> _placedObjectCount = new(0);
        private readonly ReactiveProperty<int> _developedChunkCount = new(0);

        /// <summary>Museum funds. Placement costs are deducted from this.</summary>
        public IReadOnlyReactiveProperty<float> Money => _money;
        public IReadOnlyReactiveProperty<int> PlacedObjectCount => _placedObjectCount;
        public IReadOnlyReactiveProperty<int> DevelopedChunkCount => _developedChunkCount;

        // Runtime O(1) indexes over the serialized lists (rebuilt on load).
        private readonly Dictionary<Vector2Int, MuseumTileData> _tileLookup = new();
        private readonly Dictionary<string, PlacedObjectData> _objectLookup = new();

        private MuseumData Data => _asset.Data;

        /// <summary>Museum name, money, ticket price and opening hours (read; change money via AddMoney).</summary>
        public MuseumInfo Info => Data.Info;
        public IReadOnlyList<PlacedObjectData> PlacedObjects => Data.PlacedObjects;
        public IReadOnlyList<MuseumTileData> Tiles => Data.Tiles;
        public IReadOnlyList<WallData> Walls => Data.Walls;

        /// <summary>
        /// The live clock record. Read it through this property each time — a reload swaps
        /// the whole data object. Old saves without a clock get the new-game start time.
        /// </summary>
        public MuseumTimeData Clock => Data.Clock ??= new MuseumTimeData();

        /// <summary>The single game save (see <see cref="ProjectMuseum.Save.GameSaveService"/>).</summary>
        public static string SavePath => ProjectMuseum.Save.GameSaveService.SavePath;

        public MuseumDataModel(MuseumDataAsset asset)
        {
            _asset = asset;
        }

        // ── Lifecycle ───────────────────────────────────────────────────

        private bool _initialized;

        public void Initialize() => EnsureInitialized();

        /// <summary>
        /// Idempotent init — consumers whose Start may run before Zenject's
        /// IInitializable pass (script-execution-order races) can call this first.
        /// </summary>
        public void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            bool isNewGame = !TryLoadFromDisk();
            if (isNewGame)
                InitializeNewGame();

            RebuildLookups();
            SyncReactive();

            BuilderActions.OnFloorTilePainted += SetFloorTile;
            BuilderActions.OnMuseumChunkExpanded += RegisterExpandedChunk;

            Debug.Log($"[MuseumDataModel] Ready — {Data.Tiles.Count} tiles, " +
                      $"{Data.PlacedObjects.Count} objects, ${_money.Value} funds.");

            // Godot wrote the starting save the moment a new game began, so Continue works
            // even if the player quits before the first Sleep & Save.
            if (isNewGame) Save();
        }

        public void Dispose()
        {
            BuilderActions.OnFloorTilePainted -= SetFloorTile;
            BuilderActions.OnMuseumChunkExpanded -= RegisterExpandedChunk;
            _money.Dispose();
            _placedObjectCount.Dispose();
            _developedChunkCount.Dispose();
        }

        // ── New game / persistence ──────────────────────────────────────

        /// <summary>
        /// Reset to a fresh museum: chunk (0,0) seeded with default tiles, then the Godot
        /// new-game starting data applied (money, ticket counter, clock, the starting exhibit
        /// and the artifacts in storage) — see <see cref="NewGameStartingData"/>.
        /// </summary>
        public void InitializeNewGame()
        {
            _asset.ResetToNewGame();
            SeedChunkTiles(Vector2Int.zero);
            Data.DevelopedChunks.Add(Vector2Int.zero);
            RebuildLookups();
            ApplyStartingData(NewGameStartingData.Load(_asset.NewGameStartingData));
            SyncReactive();
            Debug.Log($"[MuseumDataModel] New game initialized — {Data.PlacedObjects.Count} starting object(s), " +
                      $"{Data.Artifacts.Count} artifact(s) in storage.");
        }

        private void ApplyStartingData(NewGameStartingData start)
        {
            if (start == null) return;

            Data.Info.Name = string.IsNullOrEmpty(start.MuseumName) ? Data.Info.Name : start.MuseumName;
            Data.Info.Money = start.Money;
            Data.Info.TicketPrice = start.TicketPrice;
            Data.Info.OpeningHour = start.OpeningHour;
            Data.Info.ClosingHour = start.ClosingHour;
            if (start.Clock != null) Data.Clock = start.Clock;

            foreach (NewGameStartingData.StartingObject o in start.Objects)
            {
                // Same bookkeeping as PlaceObject, minus cost and the OnObjectPlaced event:
                // nothing is listening yet, and the placement system spawns everything in
                // PlacedObjects on Start anyway.
                Vector2Int anchor = new Vector2Int(o.X, o.Y);
                if (!CanPlace(anchor, o.WidthInTiles, o.LengthInTiles))
                {
                    Debug.LogWarning($"[MuseumDataModel] Starting {o.VariationName} at {anchor} doesn't fit — skipped.");
                    continue;
                }

                var placed = new PlacedObjectData
                {
                    Id = Guid.NewGuid().ToString(),
                    Type = o.Type,
                    VariationName = o.VariationName,
                    X = o.X,
                    Y = o.Y,
                    WidthInTiles = o.WidthInTiles,
                    LengthInTiles = o.LengthInTiles,
                    RotationFrame = o.RotationFrame,
                    OccupiedTiles = FootprintCells(anchor, o.WidthInTiles, o.LengthInTiles)
                };
                Data.PlacedObjects.Add(placed);
                _objectLookup[placed.Id] = placed;
                foreach (Vector2Int cell in placed.OccupiedTiles)
                    if (_tileLookup.TryGetValue(cell, out MuseumTileData tile))
                    {
                        tile.OccupantId = placed.Id;
                        tile.Walkable = false;
                    }
                if (o.Type == BuilderCardType.Exhibit) Data.Exhibits.Add(new ExhibitData { Id = placed.Id });
            }

            foreach (NewGameStartingData.StartingArtifact a in start.Artifacts)
                Data.Artifacts.Add(new OwnedArtifactData
                {
                    InstanceId = Guid.NewGuid().ToString(),
                    RawArtifactId = a.RawArtifactId,
                    Condition = a.Condition,
                    Rarity = a.Rarity
                });
        }

        /// <summary>Write the museum (and the live player profile) to the game save.</summary>
        public void Save()
        {
            ProjectMuseum.Save.GameSaveService.SaveMuseum(Data);
            Debug.Log($"[MuseumDataModel] Saved → {SavePath}");
        }

        /// <summary>
        /// Re-read the save from disk and raise <see cref="BuilderActions.OnMuseumDataReloaded"/>
        /// so visual systems rebuild (respawn objects, repaint floors, reapply wallpapers).
        /// Returns false (and changes nothing) if there is no readable save file.
        /// </summary>
        public bool ReloadFromDisk()
        {
            if (!TryLoadFromDisk())
            {
                Debug.LogWarning("[MuseumDataModel] No save file to load.");
                return false;
            }
            RebuildLookups();
            SyncReactive();
            BuilderActions.OnMuseumDataReloaded?.Invoke();
            return true;
        }

        /// <summary>Wipe to a fresh museum at runtime and notify visual systems.</summary>
        public void NewGame()
        {
            InitializeNewGame();
            BuilderActions.OnMuseumDataReloaded?.Invoke();
        }

        /// <summary>Debug helper: deletes the whole game save (museum and player profile).</summary>
        public void DeleteSaveFile() => ProjectMuseum.Save.GameSaveService.DeleteSave();

        private bool TryLoadFromDisk()
        {
            try
            {
                MuseumData loaded = ProjectMuseum.Save.GameSaveService.Load(fromDisk: true)?.Museum;
                if (loaded == null || loaded.DevelopedChunks == null || loaded.DevelopedChunks.Count == 0)
                    return false;
                _asset.Data = loaded;
                Debug.Log($"[MuseumDataModel] Loaded save ← {SavePath}");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MuseumDataModel] Load failed ({e.Message}) — starting new game.");
                return false;
            }
        }

        // ── Tiles ───────────────────────────────────────────────────────

        public bool TryGetTile(Vector2Int cell, out MuseumTileData tile) =>
            _tileLookup.TryGetValue(cell, out tile);

        /// <summary>Record the floor tile painted at a cell (no-op on undeveloped land).</summary>
        public void SetFloorTile(Vector2Int cell, string tileVariationName)
        {
            if (_tileLookup.TryGetValue(cell, out MuseumTileData tile))
                tile.TileVariationName = tileVariationName;
        }

        /// <summary>Add tile records for a newly developed chunk (called via BuilderActions).</summary>
        public void RegisterExpandedChunk(Vector2Int chunk)
        {
            if (Data.DevelopedChunks.Contains(chunk)) return;
            Data.DevelopedChunks.Add(chunk);
            SeedChunkTiles(chunk);
            RebuildLookups();
            _developedChunkCount.Value = Data.DevelopedChunks.Count;
            Debug.Log($"[MuseumDataModel] Chunk {chunk} registered ({Data.Tiles.Count} tiles total).");
        }

        private void SeedChunkTiles(Vector2Int chunk)
        {
            int x0 = chunk.x * _asset.ChunkSize.x;
            int y0 = chunk.y * _asset.ChunkSize.y;
            for (int x = 0; x < _asset.ChunkSize.x; x++)
                for (int y = 0; y < _asset.ChunkSize.y; y++)
                    Data.Tiles.Add(new MuseumTileData
                    {
                        X = x0 + x,
                        Y = y0 + y,
                        TileVariationName = _asset.DefaultTileVariationName,
                        Walkable = true,
                        OccupantId = ""
                    });
        }

        // ── Placement ───────────────────────────────────────────────────

        /// <summary>The cells a footprint covers, extending from the anchor.</summary>
        public static List<Vector2Int> FootprintCells(Vector2Int anchor, int width, int length)
        {
            var cells = new List<Vector2Int>(Mathf.Max(1, width * length));
            for (int i = 0; i < Mathf.Max(1, width); i++)
                for (int j = 0; j < Mathf.Max(1, length); j++)
                    cells.Add(new Vector2Int(anchor.x + i, anchor.y + j));
            return cells;
        }

        /// <summary>Every footprint cell must exist (developed) and be unoccupied.</summary>
        public bool CanPlace(Vector2Int anchor, int width, int length) => CanPlace(anchor, width, length, null);

        /// <summary>
        /// As <see cref="CanPlace(Vector2Int,int,int)"/>, but tiles occupied by
        /// <paramref name="ignoreObjectId"/> count as free (moving an object onto/near itself).
        /// </summary>
        public bool CanPlace(Vector2Int anchor, int width, int length, string ignoreObjectId)
        {
            foreach (Vector2Int cell in FootprintCells(anchor, width, length))
            {
                if (!_tileLookup.TryGetValue(cell, out MuseumTileData tile)) return false;
                if (tile.IsOccupied && tile.OccupantId != ignoreObjectId) return false;
            }
            return true;
        }

        /// <summary>
        /// Move a placed object to a new anchor/rotation, keeping its Id — so an exhibit keeps its
        /// artifacts. Frees the old tiles, occupies the new ones, raises
        /// <see cref="BuilderActions.OnObjectMoved"/>. False if the new spot isn't free.
        /// </summary>
        public bool MoveObject(string id, Vector2Int anchor, int rotationFrame)
        {
            if (!_objectLookup.TryGetValue(id, out PlacedObjectData placed)) return false;
            if (!CanPlace(anchor, placed.WidthInTiles, placed.LengthInTiles, id)) return false;

            foreach (Vector2Int cell in placed.OccupiedTiles)
                if (_tileLookup.TryGetValue(cell, out MuseumTileData tile) && tile.OccupantId == id)
                {
                    tile.OccupantId = "";
                    tile.Walkable = true;
                }

            placed.X = anchor.x;
            placed.Y = anchor.y;
            placed.RotationFrame = rotationFrame;
            placed.OccupiedTiles = FootprintCells(anchor, placed.WidthInTiles, placed.LengthInTiles);
            foreach (Vector2Int cell in placed.OccupiedTiles)
                if (_tileLookup.TryGetValue(cell, out MuseumTileData tile))
                {
                    tile.OccupantId = placed.Id;
                    tile.Walkable = false;
                }
            foreach (Vector2Int cell in placed.OccupiedTiles)
                if (TryGetTrashAt(cell, out TrashData litter)) RemoveTrash(litter.Id);

            BuilderActions.OnObjectMoved?.Invoke(placed);
            return true;
        }

        /// <summary>Show/hide an exhibit's glass case (saved). Re-renders the exhibit.</summary>
        public void SetExhibitGlass(string exhibitId, bool on)
        {
            ExhibitData exhibit = GetExhibitData(exhibitId);
            if (exhibit == null || exhibit.GlassOn == on) return;
            exhibit.GlassOn = on;
            BuilderActions.OnExhibitArtifactsChanged?.Invoke(exhibitId);
        }

        public bool CanAfford(float cost) => _money.Value >= cost;

        /// <summary>
        /// Validate, deduct cost, create the record (plus <see cref="ExhibitData"/>
        /// for exhibits), mark tiles occupied and raise <see cref="BuilderActions.OnObjectPlaced"/>.
        /// Returns null if the placement is invalid or unaffordable.
        /// </summary>
        public PlacedObjectData PlaceObject(BuilderCardType type, string variationName,
                                            Vector2Int anchor, int width, int length, float cost,
                                            int rotationFrame = 0)
        {
            if (!CanPlace(anchor, width, length))
            {
                Debug.Log($"[MuseumDataModel] Can't place {variationName} at {anchor} — blocked/undeveloped.");
                return null;
            }
            if (!CanAfford(cost))
            {
                Debug.Log($"[MuseumDataModel] Can't afford {variationName} (${cost}), funds ${_money.Value}.");
                return null;
            }

            var placed = new PlacedObjectData
            {
                Id = Guid.NewGuid().ToString(),
                Type = type,
                VariationName = variationName,
                X = anchor.x,
                Y = anchor.y,
                WidthInTiles = width,
                LengthInTiles = length,
                RotationFrame = rotationFrame,
                OccupiedTiles = FootprintCells(anchor, width, length)
            };

            Data.PlacedObjects.Add(placed);
            _objectLookup[placed.Id] = placed;

            foreach (Vector2Int cell in placed.OccupiedTiles)
                if (_tileLookup.TryGetValue(cell, out MuseumTileData tile))
                {
                    tile.OccupantId = placed.Id;
                    tile.Walkable = false;
                }

            if (type == BuilderCardType.Exhibit)
                Data.Exhibits.Add(new ExhibitData { Id = placed.Id });

            // Litter under a new object would be unreachable forever — the object covers it.
            foreach (Vector2Int cell in placed.OccupiedTiles)
                if (TryGetTrashAt(cell, out TrashData litter)) RemoveTrash(litter.Id);

            AddMoney(-cost);
            _placedObjectCount.Value = Data.PlacedObjects.Count;
            BuilderActions.OnObjectPlaced?.Invoke(placed);
            return placed;
        }

        /// <summary>Remove an object, free its tiles and raise <see cref="BuilderActions.OnObjectRemoved"/>.</summary>
        public bool RemoveObject(string id)
        {
            if (!_objectLookup.TryGetValue(id, out PlacedObjectData placed)) return false;

            foreach (Vector2Int cell in placed.OccupiedTiles)
                if (_tileLookup.TryGetValue(cell, out MuseumTileData tile) && tile.OccupantId == id)
                {
                    tile.OccupantId = "";
                    tile.Walkable = true;
                }

            Data.PlacedObjects.Remove(placed);
            Data.Exhibits.RemoveAll(e => e.Id == id);
            _objectLookup.Remove(id);
            _placedObjectCount.Value = Data.PlacedObjects.Count;
            BuilderActions.OnObjectRemoved?.Invoke(placed);
            return true;
        }

        public ExhibitData GetExhibitData(string placedObjectId) =>
            Data.Exhibits.Find(e => e.Id == placedObjectId);

        // ── Artifacts ───────────────────────────────────────────────────

        public IReadOnlyList<OwnedArtifactData> OwnedArtifacts => Data.Artifacts;

        /// <summary>Add an owned artifact instance (from mining, or a debug seed). Returns it.</summary>
        public OwnedArtifactData AddOwnedArtifact(string rawArtifactId)
        {
            var owned = new OwnedArtifactData
            {
                InstanceId = Guid.NewGuid().ToString(),
                RawArtifactId = rawArtifactId
            };
            Data.Artifacts.Add(owned);
            return owned;
        }

        public OwnedArtifactData GetOwnedArtifact(string instanceId) =>
            Data.Artifacts.Find(a => a.InstanceId == instanceId);

        /// <summary>The instance ids currently sitting in some exhibit slot.</summary>
        public HashSet<string> GetPlacedArtifactInstanceIds()
        {
            var set = new HashSet<string>();
            foreach (ExhibitData ex in Data.Exhibits)
                foreach (ArtifactSlotAssignment s in ex.Slots)
                    if (!string.IsNullOrEmpty(s.ArtifactInstanceId)) set.Add(s.ArtifactInstanceId);
            return set;
        }

        /// <summary>Owned artifacts not currently in any exhibit slot (the storage list).</summary>
        public List<OwnedArtifactData> GetUnplacedArtifacts()
        {
            HashSet<string> placed = GetPlacedArtifactInstanceIds();
            var free = new List<OwnedArtifactData>();
            foreach (OwnedArtifactData a in Data.Artifacts)
                if (!placed.Contains(a.InstanceId)) free.Add(a);
            return free;
        }

        /// <summary>
        /// Put an owned artifact into an exhibit slot. Any previous occupant of that
        /// slot, and any previous placement of this instance (in this or another
        /// exhibit), are cleared first — an instance lives in at most one slot.
        /// </summary>
        public bool AssignArtifactToSlot(string exhibitId, int slotIndex, string instanceId)
        {
            ExhibitData exhibit = GetExhibitData(exhibitId);
            if (exhibit == null || string.IsNullOrEmpty(instanceId)) return false;

            // Remove this instance from wherever it currently sits.
            foreach (ExhibitData ex in Data.Exhibits)
            {
                int before = ex.Slots.Count;
                ex.Slots.RemoveAll(s => s.ArtifactInstanceId == instanceId);
                if (ex.Slots.Count != before && ex.Id != exhibitId)
                    BuilderActions.OnExhibitArtifactsChanged?.Invoke(ex.Id);
            }

            // Free the target slot, then assign.
            exhibit.Slots.RemoveAll(s => s.SlotIndex == slotIndex);
            exhibit.Slots.Add(new ArtifactSlotAssignment { SlotIndex = slotIndex, ArtifactInstanceId = instanceId });

            BuilderActions.OnExhibitArtifactsChanged?.Invoke(exhibitId);
            return true;
        }

        /// <summary>Clear a slot (its artifact returns to storage).</summary>
        public bool RemoveArtifactFromSlot(string exhibitId, int slotIndex)
        {
            ExhibitData exhibit = GetExhibitData(exhibitId);
            if (exhibit == null) return false;
            int removed = exhibit.Slots.RemoveAll(s => s.SlotIndex == slotIndex);
            if (removed > 0) BuilderActions.OnExhibitArtifactsChanged?.Invoke(exhibitId);
            return removed > 0;
        }

        // ── Walls / wallpaper ───────────────────────────────────────────

        /// <summary>Ensure a wall record exists for a scene wall segment id.</summary>
        public WallData EnsureWall(string wallId)
        {
            WallData wall = Data.Walls.Find(w => w.Id == wallId);
            if (wall == null)
            {
                wall = new WallData { Id = wallId };
                Data.Walls.Add(wall);
            }
            return wall;
        }

        /// <summary>Set one wall's wallpaper ("" clears it) and notify listeners.</summary>
        public void SetWallWallpaper(string wallId, string wallpaperName)
        {
            WallData wall = EnsureWall(wallId);
            wall.WallpaperName = wallpaperName ?? "";
            BuilderActions.OnWallpaperChanged?.Invoke(wall.Id, wall.WallpaperName);
        }

        /// <summary>Apply a wallpaper to every registered wall (basic all-walls flow for now).</summary>
        public void SetAllWallpapers(string wallpaperName)
        {
            foreach (WallData wall in Data.Walls)
            {
                wall.WallpaperName = wallpaperName ?? "";
                BuilderActions.OnWallpaperChanged?.Invoke(wall.Id, wall.WallpaperName);
            }
        }

        public void ClearAllWallpapers() => SetAllWallpapers("");

        // ── Trash ───────────────────────────────────────────────────────
        // Linear scans on purpose: TrashSystem caps litter at a few dozen pieces.

        public IReadOnlyList<TrashData> Trash => Data.Trash ??= new List<TrashData>();

        /// <summary>
        /// Drop litter on a walkable museum tile. One piece per tile; returns null if the tile
        /// is undeveloped, blocked by an object, or already littered.
        /// </summary>
        public TrashData AddTrash(Vector2Int cell, int variant = 0)
        {
            if (!_tileLookup.TryGetValue(cell, out MuseumTileData tile) || !tile.Walkable) return null;
            if (TryGetTrashAt(cell, out _)) return null;

            var trash = new TrashData { Id = Guid.NewGuid().ToString(), X = cell.x, Y = cell.y, Variant = variant };
            Data.Trash.Add(trash);
            ProjectMuseum.Staff.StaffActions.OnTrashAdded?.Invoke(trash);
            return trash;
        }

        public bool RemoveTrash(string id)
        {
            List<TrashData> list = Data.Trash;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id != id) continue;
                TrashData removed = list[i];
                list.RemoveAt(i);
                ProjectMuseum.Staff.StaffActions.OnTrashRemoved?.Invoke(removed);
                return true;
            }
            return false;
        }

        public TrashData FindTrash(string id)
        {
            if (Data.Trash == null || string.IsNullOrEmpty(id)) return null;
            foreach (TrashData t in Data.Trash)
                if (t.Id == id) return t;
            return null;
        }

        public bool TryGetTrashAt(Vector2Int cell, out TrashData trash)
        {
            trash = null;
            if (Data.Trash == null) return false;
            foreach (TrashData t in Data.Trash)
                if (t.X == cell.x && t.Y == cell.y) { trash = t; return true; }
            return false;
        }

        // ── Hired staff ─────────────────────────────────────────────────

        public IReadOnlyList<HiredStaffData> HiredStaff => Data.Staff ??= new List<HiredStaffData>();

        public HiredStaffData AddHiredStaff(int role, Vector2Int home)
        {
            var record = new HiredStaffData { Id = Guid.NewGuid().ToString(), Role = role, HomeX = home.x, HomeY = home.y };
            (Data.Staff ??= new List<HiredStaffData>()).Add(record);
            return record;
        }

        public void RemoveHiredStaff(string id) => Data.Staff?.RemoveAll(s => s.Id == id);

        // ── Money ───────────────────────────────────────────────────────

        public void AddMoney(float delta)
        {
            Data.Info.Money += delta;
            _money.Value = Data.Info.Money;
        }

        // ── Internals ───────────────────────────────────────────────────

        private void RebuildLookups()
        {
            _tileLookup.Clear();
            foreach (MuseumTileData tile in Data.Tiles)
                _tileLookup[tile.Cell] = tile;

            _objectLookup.Clear();
            foreach (PlacedObjectData obj in Data.PlacedObjects)
                _objectLookup[obj.Id] = obj;
        }

        private void SyncReactive()
        {
            _money.Value = Data.Info.Money;
            _placedObjectCount.Value = Data.PlacedObjects.Count;
            _developedChunkCount.Value = Data.DevelopedChunks.Count;
        }
    }
}
