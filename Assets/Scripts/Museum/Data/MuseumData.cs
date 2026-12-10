using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectMuseum.Builder;

namespace ProjectMuseum.Data
{
    /// <summary>
    /// The complete persistent state of the museum — tiles, placed objects,
    /// expansion progress and general info. This exact block is what will be
    /// embedded in the master SaveData later; keep it plain and JsonUtility-safe
    /// (no dictionaries — runtime lookups are rebuilt by <c>MuseumDataModel</c>).
    /// </summary>
    [Serializable]
    public class MuseumData
    {
        public MuseumInfo Info = new MuseumInfo();

        /// <summary>Lattice coords of developed chunks. A new game starts with (0,0).</summary>
        public List<Vector2Int> DevelopedChunks = new List<Vector2Int>();

        /// <summary>One record per tile of every developed chunk (undeveloped land has none).</summary>
        public List<MuseumTileData> Tiles = new List<MuseumTileData>();

        /// <summary>Every placed object of every category — the single placement list.</summary>
        public List<PlacedObjectData> PlacedObjects = new List<PlacedObjectData>();

        /// <summary>
        /// Exhibit-only side data (artifact slots), keyed by the exhibit's
        /// <see cref="PlacedObjectData.Id"/>. Created together with the placement.
        /// </summary>
        public List<ExhibitData> Exhibits = new List<ExhibitData>();

        /// <summary>
        /// Every registered wall segment and its current wallpaper. Registered by
        /// <c>MuseumWallpaperSystem</c> from the scene's wall containers.
        /// </summary>
        public List<WallData> Walls = new List<WallData>();

        /// <summary>
        /// Artifacts the player owns (collected from the mine). Each is either free
        /// (shown in the exhibit editor's storage list) or assigned to an exhibit
        /// slot — see <see cref="ExhibitData.Slots"/>.
        /// </summary>
        public List<OwnedArtifactData> Artifacts = new List<OwnedArtifactData>();

        /// <summary>The museum clock / calendar, advanced by <c>MuseumTimeSystem</c>.</summary>
        public MuseumTimeData Clock = new MuseumTimeData();

        /// <summary>
        /// Litter lying on the floor (dropped by guests, or debug-spawned). At most one per
        /// tile. Swept up by janitors — see <c>ProjectMuseum.Staff.JanitorAgent</c>.
        /// </summary>
        public List<TrashData> Trash = new List<TrashData>();

        /// <summary>Staff hired through Staff ▸ Hiring (hand-placed scene staff aren't listed).</summary>
        public List<HiredStaffData> Staff = new List<HiredStaffData>();
    }

    /// <summary>One hired staff member: role and designated home tile.</summary>
    [Serializable]
    public class HiredStaffData
    {
        public string Id;      // GUID
        /// <summary><c>ProjectMuseum.Staff.StaffRole</c> as an int (0 = Janitor).</summary>
        public int Role;
        public int HomeX;
        public int HomeY;
        public Vector2Int HomeCell => new Vector2Int(HomeX, HomeY);
    }

    /// <summary>One piece of litter on a museum floor tile.</summary>
    [Serializable]
    public class TrashData
    {
        public string Id;      // GUID
        public int X;
        public int Y;
        /// <summary>Which trash sprite to show (index into TrashSystem's sprite list).</summary>
        public int Variant;
        public Vector2Int Cell => new Vector2Int(X, Y);
    }

    /// <summary>
    /// Museum date and time (Godot <c>ProjectMuseum.Models.Time</c>). Calendar: 60 min,
    /// 24 h, 30 days per month, 4 months (seasons) per year. Defaults are the Godot
    /// new-game start (Game Data/Starting Data/time.json): 09:50, day 1, month 1, year 1.
    /// </summary>
    [Serializable]
    public class MuseumTimeData
    {
        public int Minutes = 50;
        public int Hours = 9;
        public int Days = 1;
        public int Months = 1;
        public int Years = 1;
        /// <summary>Real seconds accumulated toward the next 10-minute tick.</summary>
        public float Seconds;
    }

    /// <summary>One artifact the player owns. <see cref="InstanceId"/> is unique per
    /// physical copy; <see cref="RawArtifactId"/> keys into the artifact catalog.</summary>
    [Serializable]
    public class OwnedArtifactData
    {
        public string InstanceId;
        public string RawArtifactId;
        /// <summary>Godot artifact condition ("Decrepit", "Good"…). Empty = unknown.</summary>
        public string Condition = "";
        /// <summary>Godot artifact rarity ("Common", "Rare"…). Empty = unknown.</summary>
        public string Rarity = "";
    }

    /// <summary>
    /// One wall segment. <see cref="Id"/> is derived from the scene hierarchy
    /// ("&lt;container&gt;/&lt;childIndex&gt;") so it's stable across sessions.
    /// Empty <see cref="WallpaperName"/> = bare wall (original sprite).
    /// </summary>
    [Serializable]
    public class WallData
    {
        public string Id;
        public string WallpaperName = "";
    }

    /// <summary>General museum state (name, money — ticket counter etc. later).</summary>
    [Serializable]
    public class MuseumInfo
    {
        public string Name = "My Museum";
        public float Money = 1000f;
        /// <summary>Ticket counter (Godot museum.json → MuseumTicketCounter).</summary>
        public float TicketPrice = 12.5f;
        public int OpeningHour = 9;
        public int ClosingHour = 18;
    }

    /// <summary>One grid cell of the museum floor.</summary>
    [Serializable]
    public class MuseumTileData
    {
        public int X;
        public int Y;
        /// <summary>Which floor tile is painted here (TileBase asset name).</summary>
        public string TileVariationName;
        public bool Walkable = true;
        /// <summary>Id of the <see cref="PlacedObjectData"/> standing on this tile ("" = free).</summary>
        public string OccupantId = "";

        public Vector2Int Cell => new Vector2Int(X, Y);
        public bool IsOccupied => !string.IsNullOrEmpty(OccupantId);
    }

    /// <summary>
    /// One placed object of any category. Carries its own identity, type, anchor
    /// (front tile) and footprint, so placement/removal/loading is a single code
    /// path. Static properties (price, frames, beauty…) stay in
    /// <c>BuilderDatabase</c>, keyed by <see cref="VariationName"/>.
    /// </summary>
    [Serializable]
    public class PlacedObjectData
    {
        public string Id;                 // GUID
        public BuilderCardType Type;      // Exhibit / DecorationShop / DecorationOther / Sanitation
        public string VariationName;      // key into BuilderDatabase
        public int X;                     // anchor = front tile (where the player clicked)
        public int Y;
        public int WidthInTiles = 1;      // footprint copied from the variation at placement
        public int LengthInTiles = 1;
        public int RotationFrame;
        public List<Vector2Int> OccupiedTiles = new List<Vector2Int>();

        public Vector2Int AnchorCell => new Vector2Int(X, Y);
    }

    /// <summary>
    /// Exhibit-only data: which artifacts sit in this exhibit. <see cref="Id"/> is
    /// the same GUID as the exhibit's <see cref="PlacedObjectData.Id"/>.
    /// Artifact placement itself comes in a later phase.
    /// </summary>
    [Serializable]
    public class ExhibitData
    {
        public string Id;
        /// <summary>Glass case shown (exhibit editor ▸ Glass toggle). Old saves default to on.</summary>
        public bool GlassOn = true;
        /// <summary>Which owned artifact sits in which display slot of this exhibit.</summary>
        public List<ArtifactSlotAssignment> Slots = new List<ArtifactSlotAssignment>();
    }

    /// <summary>One filled display slot: an owned artifact instance at a slot index.</summary>
    [Serializable]
    public class ArtifactSlotAssignment
    {
        public int SlotIndex;
        public string ArtifactInstanceId;
    }
}
