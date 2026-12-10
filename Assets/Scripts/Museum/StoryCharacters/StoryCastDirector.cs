using System.Collections;
using System.Collections.Generic;
using ProjectMuseum.Characters;
using ProjectMuseum.Guests;
using ProjectMuseum.Narrative;
using UnityEngine;
using Zenject;

namespace ProjectMuseum.StoryCharacters
{
    /// <summary>
    /// Moves the story characters in step with the dialogue. Port of Godot's
    /// <c>StoryCharacterController</c> (same trigger lines), plus what Godot lacked: on load the
    /// cast is put where the story has left them, so Continue doesn't lose the Professor.
    ///
    /// <code>
    /// scenes 1–4 start  Story player + Professor wait at the door; the real player is hidden
    /// 4a ends           both walk in
    /// 4d ends           the stand-in vanishes, the real player takes over on its tile
    /// 6e ends           Professor leaves
    /// 9a starts         Professor walks in
    /// 9b ends           Buddy (Alex) walks in
    /// 12a starts        Professor walks in (1 s later)
    /// 12c ends          Emily walks in
    /// 14a starts        Emily goes to the ticket counter
    /// </code>
    ///
    /// Tiles are Godot's waypoints converted to Unity cells (unity.x = -godot.y, unity.y = -godot.x).
    /// Characters come from the scene (a StoryCharacter with the matching id) or are spawned from the
    /// prefabs in MuseumRuntimeConfig. Added automatically by MuseumSceneBootstrap.
    /// </summary>
    public class StoryCastDirector : MonoBehaviour
    {
        public const string ProfessorId = "Professor";
        public const string BuddyId = "Buddy";
        public const string EmilyId = "Emily";
        public const string StoryPlayerId = "StoryPlayer";

        [Header("Door (empty = GuestController's door, else these)")]
        [SerializeField] private Vector2Int doorOutsideCell = new Vector2Int(5, -1);
        [SerializeField] private Vector2Int doorInsideCell = new Vector2Int(5, 0);

        [Header("Routes (Godot _professorEnteringCoordinates, converted)")]
        [SerializeField] private List<Vector2Int> professorRoute = new List<Vector2Int> { new Vector2Int(7, 5), new Vector2Int(9, 5) };
        [SerializeField] private List<Vector2Int> buddyRoute = new List<Vector2Int> { new Vector2Int(7, 5), new Vector2Int(8, 6) };
        [SerializeField] private List<Vector2Int> emilyRoute = new List<Vector2Int> { new Vector2Int(7, 5), new Vector2Int(8, 5) };
        [SerializeField] private List<Vector2Int> storyPlayerRoute = new List<Vector2Int> { new Vector2Int(7, 5), new Vector2Int(8, 5) };
        [Tooltip("Emily's ticket-counter tile (Godot (-1,-11)).")]
        [SerializeField] private Vector2Int emilyCounterCell = new Vector2Int(11, 1);

        [Header("Waiting outside (scenes 1–4)")]
        [SerializeField] private Vector2Int storyPlayerWaitCell = new Vector2Int(5, -1);
        [SerializeField] private Vector2Int professorWaitCell = new Vector2Int(6, -1);

        private StoryCharacter _professor, _buddy, _emily, _storyPlayer;
        private PlayerController _player;
        private bool _handedOver;

        private void OnEnable()
        {
            MuseumActions.PlayStoryScene += OnPlayStoryScene;
            MuseumActions.StorySceneEntryStarted += OnEntryStarted;
            MuseumActions.StorySceneEntryEnded += OnEntryEnded;
        }

        private void OnDisable()
        {
            MuseumActions.PlayStoryScene -= OnPlayStoryScene;
            MuseumActions.StorySceneEntryStarted -= OnEntryStarted;
            MuseumActions.StorySceneEntryEnded -= OnEntryEnded;
        }

        private IEnumerator Start()
        {
            // Let the museum, grid and walk graph finish their own Start first.
            yield return null;

            var guests = FindFirstObjectByType<GuestController>();
            if (guests != null)
            {
                doorOutsideCell = guests.DoorOutsideCell;
                doorInsideCell = guests.DoorInsideCell;
            }
            _player = FindFirstObjectByType<PlayerController>();

            var config = MuseumRuntimeConfig.Instance;
            _professor = Find(ProfessorId, config != null ? config.professorPrefab : null, "TalkToProfessor");
            _buddy = Find(BuddyId, config != null ? config.buddyPrefab : null, "");
            _emily = Find(EmilyId, config != null ? config.emilyPrefab : null, "");
            _storyPlayer = Find(StoryPlayerId, config != null ? config.storyPlayerPrefab : null, "");
            if (_storyPlayer != null) _storyPlayer.Configure(StoryPlayerId, ""); // a stand-in, not someone to talk to

            RestoreFromProgress();
        }

        // ── Cast ───────────────────────────────────────────────────────────

        private StoryCharacter Find(string id, GameObject prefab, string tutorialAction)
        {
            foreach (var c in FindObjectsByType<StoryCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.Id == id) return Prepare(c, id, tutorialAction);

            if (prefab == null)
            {
                Debug.LogWarning($"[StoryCastDirector] No '{id}' in the scene and no prefab in MuseumRuntimeConfig — " +
                                 "run Tools ▸ Project Museum ▸ Story Characters ▸ Build Character Prefabs.", this);
                return null;
            }

            var context = FindFirstObjectByType<SceneContext>();
            var go = context != null ? context.Container.InstantiatePrefab(prefab, transform) : Instantiate(prefab, transform);
            go.name = id;
            return Prepare(go.GetComponent<StoryCharacter>(), id, tutorialAction);
        }

        private static StoryCharacter Prepare(StoryCharacter c, string id, string tutorialAction)
        {
            if (c == null) return null;
            c.gameObject.SetActive(true);
            c.Configure(id, tutorialAction);
            c.Hide();
            return c;
        }

        // ── Load: put everyone where the story left them ───────────────────

        private void RestoreFromProgress()
        {
            int done = PlayerInfoProvider.Current?.CompletedStoryScene ?? 0;

            // Professor: in after 4a (until 6e), and from 12a on (Godot brings him back at 12a).
            if (done >= 4 && done <= 5 || done >= 12) StandAtEnd(_professor, professorRoute, true);
            // Buddy: walked in at 9b and stays.
            if (done >= 9) StandAtEnd(_buddy, buddyRoute, true);
            // Emily: walked in at 12c; at the counter from 14a.
            if (done >= 14) Show(_emily, emilyCounterCell, true);
            else if (done >= 12) StandAtEnd(_emily, emilyRoute, false);

            // Scenes 1–4 not finished: the story player is a stand-in until 4d.
            _handedOver = done >= 4;
            if (_player != null && !_handedOver && done == 0) _player.SetHidden(true);
        }

        private static void StandAtEnd(StoryCharacter c, List<Vector2Int> route, bool faceFront)
        {
            if (c == null || route.Count == 0) return;
            c.ShowAt(route[route.Count - 1], faceFront);
        }

        private static void Show(StoryCharacter c, Vector2Int cell, bool faceFront)
        {
            if (c != null) c.ShowAt(cell, faceFront);
        }

        // ── Dialogue triggers (Godot StoryCharacterController) ─────────────

        private void OnPlayStoryScene(int scene)
        {
            if (scene > 4 || _handedOver) return;
            // Opening scenes: both wait at the door, the real player is hidden until 4d.
            if (_player != null) _player.SetHidden(true);
            if (_storyPlayer != null && !_storyPlayer.IsShown) _storyPlayer.ShowAt(storyPlayerWaitCell, true);
            if (_professor != null && !_professor.IsShown) _professor.ShowAt(professorWaitCell, true);
        }

        private void OnEntryStarted(string entry)
        {
            switch (entry)
            {
                case "9a":
                    Enter(_professor, professorRoute, true);
                    break;
                case "12a":
                    StartCoroutine(After(1f, () => Enter(_professor, professorRoute, true)));
                    break;
                case "14a":
                    if (_emily != null)
                    {
                        if (!_emily.IsShown) _emily.ShowAt(doorInsideCell, true);
                        _emily.WalkRoute(new[] { emilyCounterCell }, () => _emily.FaceFrontOrBack(true));
                    }
                    break;
            }
        }

        private void OnEntryEnded(string entry)
        {
            switch (entry)
            {
                case "4a":
                    Walk(_storyPlayer, storyPlayerRoute, false);
                    Walk(_professor, professorRoute, true);
                    break;
                case "4d":
                    HandOverToPlayer();
                    break;
                case "6e":
                    Leave(_professor);
                    break;
                case "9b":
                    Enter(_buddy, buddyRoute, true);
                    break;
                case "12c":
                    Enter(_emily, emilyRoute, false);
                    break;
            }
        }

        /// <summary>Come in from outside the door and walk the route (Godot StartFollowingDirection).</summary>
        private void Enter(StoryCharacter c, List<Vector2Int> route, bool faceFrontAtEnd)
        {
            if (c == null) return;
            if (!c.IsShown) c.ShowAt(doorOutsideCell, false);
            Walk(c, route, faceFrontAtEnd);
        }

        private static void Walk(StoryCharacter c, List<Vector2Int> route, bool faceFrontAtEnd)
        {
            if (c == null) return;
            c.WalkRoute(route, () => c.FaceFrontOrBack(faceFrontAtEnd));
        }

        /// <summary>Walk out through the door and vanish (Godot ExitMuseum).</summary>
        private void Leave(StoryCharacter c)
        {
            if (c == null || !c.IsShown) return;
            c.WalkRoute(new[] { doorInsideCell, doorOutsideCell }, c.Hide);
        }

        private void HandOverToPlayer()
        {
            _handedOver = true;
            if (_player == null) return;
            if (_storyPlayer != null && _storyPlayer.IsShown)
            {
                _player.TeleportTo(new Vector3Int(_storyPlayer.Cell.x, _storyPlayer.Cell.y, 0));
                _storyPlayer.Hide();
            }
            _player.SetHidden(false);
        }

        private static IEnumerator After(float seconds, System.Action action)
        {
            yield return new WaitForSeconds(seconds);
            action();
        }
    }
}
