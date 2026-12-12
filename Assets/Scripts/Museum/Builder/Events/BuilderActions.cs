using System;
using ProjectMuseum.Data;

namespace ProjectMuseum.Builder
{
    /// <summary>
    /// Static event hub for the builder panel — the Unity port of the builder slice
    /// of Godot's <c>MuseumActions</c>. Kept separate from the narrative hub
    /// (<c>ProjectMuseum.Narrative.MuseumActions</c>) so the two systems stay tidy.
    ///
    /// As with the narrative hub, these are static delegates — always unsubscribe in
    /// OnDisable/OnDestroy to avoid leaks across scene reloads.
    /// </summary>
    public static class BuilderActions
    {
        /// <summary>
        /// A bottom-bar category button was clicked. The panel opens and lists that
        /// category (or closes if the same category is clicked while already open).
        /// </summary>
        public static Action<BuilderCardType> OnBottomPanelBuilderCardToggleClicked;

        /// <summary>
        /// Close the builder panel outright, whatever category it is showing. Raised
        /// when the bottom bar leaves a category for the top-level row, where there is
        /// no longer a selected category for the panel to belong to.
        /// </summary>
        public static Action OnCloseBuilderPanel;

        /// <summary>
        /// A specific object card was clicked (carries its category + card name).
        /// Placement systems subscribe to this to begin placing the object.
        /// </summary>
        public static Action<BuilderCardType, string> OnClickBuilderCard;

        // ── Placement ───────────────────────────────────────────────────

        /// <summary>Ghost placement began for a variation (type, cardName).</summary>
        public static Action<BuilderCardType, string> OnPlacementStarted;

        /// <summary>The pending placement was cancelled (right-click / Esc).</summary>
        public static Action OnPlacementCancelled;

        /// <summary>
        /// The PENDING ghost's rotation frame changed (Q/E) — carries the new frame
        /// index. Mirrors Godot's <c>OnItemRotated</c>. Only fires while a ghost is
        /// active; already-placed objects have no rotate-in-place interaction yet.
        /// </summary>
        public static Action<int> OnPlacementRotated;

        /// <summary>An object was placed and recorded in the museum data.</summary>
        public static Action<PlacedObjectData> OnObjectPlaced;

        /// <summary>An object was removed from the museum data.</summary>
        public static Action<PlacedObjectData> OnObjectRemoved;

        /// <summary>Ask the placement system to pick up a placed object and move it (exhibit editor ▸ Move).</summary>
        public static Action<string> OnRequestMoveObject;

        /// <summary>Ask every placement mode (objects, floor tiles, wallpaper) to stop, e.g. when a dialogue starts.</summary>
        public static Action OnRequestCancelPlacement;

        /// <summary>A placed object changed anchor/rotation (MuseumDataModel.MoveObject). Same Id, same exhibit data.</summary>
        public static Action<PlacedObjectData> OnObjectMoved;

        // ── World changes the data model listens to ─────────────────────

        /// <summary>A floor tile was painted at a cell (cell, tile asset name).</summary>
        public static Action<UnityEngine.Vector2Int, string> OnFloorTilePainted;

        /// <summary>A museum chunk finished expanding (lattice coords).</summary>
        public static Action<UnityEngine.Vector2Int> OnMuseumChunkExpanded;

        /// <summary>
        /// A wall-segment container was built by expansion (container GameObject,
        /// isBackWall). The wallpaper system registers it — and marks it selectable
        /// only when it's a back wall — so newly expanded walls can be wallpapered.
        /// </summary>
        public static Action<UnityEngine.GameObject, bool> OnMuseumWallBuilt;

        /// <summary>
        /// A wall-segment container was removed/deactivated (e.g. torn down at a
        /// seam when two chunks join). The wallpaper system unregisters its segments.
        /// </summary>
        public static Action<UnityEngine.GameObject> OnMuseumWallRemoved;

        /// <summary>A wall's wallpaper changed (wallId, wallpaperName; "" = cleared).</summary>
        public static Action<string, string> OnWallpaperChanged;

        // ── Exhibits / artifacts ────────────────────────────────────────

        /// <summary>A placed exhibit was clicked — open its editor UI (carries exhibit Id).</summary>
        public static Action<string> OnExhibitClicked;

        /// <summary>An exhibit's artifact slot assignments changed (carries exhibit Id).</summary>
        public static Action<string> OnExhibitArtifactsChanged;

        // ── Data lifecycle ──────────────────────────────────────────────

        /// <summary>
        /// MuseumData was replaced wholesale (save loaded / new game). Visual
        /// systems must rebuild from data: respawn objects, repaint floors,
        /// reapply wallpapers.
        /// </summary>
        public static Action OnMuseumDataReloaded;
    }
}
