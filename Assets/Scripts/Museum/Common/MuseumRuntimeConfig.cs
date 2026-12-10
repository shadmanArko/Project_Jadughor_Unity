using UnityEngine;
using UnityEngine.Tilemaps;

namespace ProjectMuseum
{
    /// <summary>
    /// Asset references for museum systems that are added at runtime by
    /// <see cref="MuseumSceneBootstrap"/> (so they work without hand-wiring Museum.unity, whose
    /// YAML the open editor overwrites). Lives at <c>Resources/GameData/MuseumRuntimeConfig.asset</c>.
    /// A component's own inspector field always wins over this config.
    /// </summary>
    [CreateAssetMenu(fileName = "MuseumRuntimeConfig", menuName = "Config/Museum/Runtime Config")]
    public class MuseumRuntimeConfig : ScriptableObject
    {
        public const string ResourcePath = "GameData/MuseumRuntimeConfig";

        [Header("Day end")]
        [Tooltip("Floor tile painted on the sleep spot (Godot SaveSpot).")]
        public TileBase sleepSpotTile;

        [Header("Museum gate")]
        [Tooltip("Gate wall pieces while OPEN (the slices the wall segments use, in order).")]
        public Sprite[] gateOpenSprites;
        [Tooltip("Matching gate wall pieces while CLOSED (same order and slicing as the open ones).")]
        public Sprite[] gateClosedSprites;

        [Header("Staff")]
        [Tooltip("Animator controller with the janitor states (sweeping, cleaning_glass…).")]
        public RuntimeAnimatorController janitorAnimator;
        [Tooltip("Scene object that is the janitor (gets a JanitorAgent if it has none).")]
        public string janitorObjectName = "Janitor";

        [Header("Trash")]
        [Tooltip("Your trash sprites. Used by a runtime-added TrashSystem. Empty = trash is invisible.")]
        public Sprite[] trashSprites;

        private static MuseumRuntimeConfig _cached;

        public static MuseumRuntimeConfig Instance =>
            _cached != null ? _cached : _cached = Resources.Load<MuseumRuntimeConfig>(ResourcePath);
    }
}
