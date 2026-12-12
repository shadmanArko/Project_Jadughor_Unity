using TMPro;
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

        [Header("Story characters")]
        [Tooltip("Key art shown above a character you can talk to (Keyboard Letters ▸ E).")]
        public Sprite interactPromptSprite;
        [Tooltip("Spawned by StoryCastDirector when the scene has no character with that id. " +
                 "Made by Tools ▸ Project Museum ▸ Story Characters ▸ Build Character Prefabs.")]
        public GameObject professorPrefab;
        public GameObject buddyPrefab;
        public GameObject emilyPrefab;
        public GameObject storyPlayerPrefab;

        [Header("HUD")]
        [Tooltip("Font for runtime-built museum UI (pause menu, money/guest bars). The museum UI font.")]
        public TMP_FontAsset uiFont;
        [Tooltip("Pause button (Godot Menu_Icon).")]
        public Sprite pauseButtonSprite;
        [Tooltip("Pause menu panel (Godot Untitled_7).")]
        public Sprite pausePanelSprite;
        [Tooltip("Pause menu buttons (Godot Museum Ui/button).")]
        public Sprite menuButtonSprite;
        [Tooltip("Bottom-bar objects the money / guest count are written into.")]
        public string moneyBarObjectName = "Money Bar";
        public string guestBarObjectName = "Guest Bar";
        [Tooltip("Optional coin icon left of the money (Godot money_icon — not in the project yet).")]
        public Sprite moneyIconSprite;
        [Tooltip("Optional guest icon left of the count (Godot guest_icon — not in the project yet).")]
        public Sprite guestIconSprite;

        [Header("Trash")]
        [Tooltip("Your trash sprites. Used by a runtime-added TrashSystem. Empty = trash is invisible.")]
        public Sprite[] trashSprites;

        private static MuseumRuntimeConfig _cached;

        public static MuseumRuntimeConfig Instance =>
            _cached != null ? _cached : _cached = Resources.Load<MuseumRuntimeConfig>(ResourcePath);
    }
}
