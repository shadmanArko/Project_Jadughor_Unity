using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMuseum.Narrative
{
    /// <summary>
    /// Runs the story in the Museum scene. Port of Godot's <c>Controllers/StoryController</c>:
    ///
    /// <b>On load</b> — resumes at <c>PlayerInfo.CompletedStoryScene + 1</c> (a new game starts at
    /// scene 1). Scenes that play in the mine (<see cref="mineScenes"/>, 10 and 11) are skipped,
    /// so coming back from the first dig continues at 12 — same rule as Godot.
    ///
    /// <b>Chaining</b> — in Godot every scene <i>without</i> a tutorial played the next one when it
    /// ended (up to scene <see cref="lastStoryScene"/>). Unity's DialogueManager only chains scenes
    /// marked <c>ContinuesStory</c> in the data, so this fills the rest (e.g. 7→8, 12→13→14)
    /// without double-playing the ones DialogueManager already handles. Scenes with a tutorial are
    /// left to the tutorial (which continues the story when its steps are done).
    ///
    /// Put one in Museum.unity and assign the StoryDatabase. Turn off <c>NarrativeDebugTrigger</c>'s
    /// auto-play (and StoryController's Play On Start) so scene 1 doesn't start twice.
    /// </summary>
    public class MuseumStoryDirector : MonoBehaviour
    {
        [SerializeField] private StoryDatabase storyDatabase;

        [Header("Start")]
        [Tooltip("Resume the story when the Museum scene starts.")]
        [SerializeField] private bool playOnStart = true;
        [Tooltip("Real seconds to wait before the first scene (lets the museum finish loading). Godot: ~1 s.")]
        [SerializeField, Min(0f)] private float startDelay = 1f;

        [Header("Rules (Godot StoryController)")]
        [Tooltip("Last scene of the current content. When it ends, OnConceptStoryCompleted fires. Godot: 15.")]
        [SerializeField, Min(1)] private int lastStoryScene = 15;
        [Tooltip("Scenes that play in the mine scene. Never started from the museum: resuming skips past them.")]
        [SerializeField] private List<int> mineScenes = new List<int> { 10, 11 };
        [Tooltip("Play the next scene when a scene without a tutorial ends (Godot behaviour).")]
        [SerializeField] private bool chainScenesWithoutTutorial = true;

        private void OnEnable() => MuseumActions.StorySceneEnded += OnStorySceneEnded;
        private void OnDisable() => MuseumActions.StorySceneEnded -= OnStorySceneEnded;

        private IEnumerator Start()
        {
            if (!playOnStart) yield break;
            if (storyDatabase == null)
            {
                // Added at runtime by MuseumSceneBootstrap: use the database DialogueManager loaded.
                var loaded = Resources.FindObjectsOfTypeAll<StoryDatabase>();
                if (loaded.Length > 0) storyDatabase = loaded[0];
            }
            if (storyDatabase == null)
            {
                Debug.LogError("[MuseumStoryDirector] No StoryDatabase assigned.", this);
                yield break;
            }

            if (startDelay > 0f) yield return new WaitForSecondsRealtime(startDelay);
            Resume();
        }

        /// <summary>Play the scene after the player's last completed one (skipping mine scenes).</summary>
        public void Resume()
        {
            var info = PlayerInfoProvider.Current;
            var completed = info?.CompletedStoryScene ?? 0;

            // Quit mid-tutorial (scene done, its tutorial not)? Replay the tutorial instead of
            // skipping it — Godot lost it in that case. Its completion continues the story.
            var last = completed > 0 ? storyDatabase.GetByScene(completed) : null;
            if (last != null && last.HasTutorial && info != null && info.Tutorial &&
                info.CompletedTutorialScene < last.TutorialNumber && !mineScenes.Contains(completed))
            {
                Debug.Log($"[MuseumStoryDirector] Resuming unfinished tutorial {last.TutorialNumber} (after scene {completed}).", this);
                MuseumActions.PlayTutorial?.Invoke(last.TutorialNumber);
                return;
            }

            var next = NextMuseumScene(completed + 1);

            if (next > lastStoryScene || storyDatabase.GetByScene(next) == null)
            {
                Debug.Log($"[MuseumStoryDirector] Story finished up to scene {completed} — nothing to resume.", this);
                return;
            }

            Debug.Log($"[MuseumStoryDirector] Resuming story at scene {next} (completed {completed}).", this);
            MuseumActions.PlayStoryScene?.Invoke(next);
        }

        private void OnStorySceneEnded(int sceneNo)
        {
            if (!chainScenesWithoutTutorial || storyDatabase == null) return;

            var scene = storyDatabase.GetByScene(sceneNo);
            if (scene == null) return;

            // Tutorials continue the story themselves; ContinuesStory scenes are chained by DialogueManager.
            if (scene.HasTutorial || scene.ContinuesStory) return;

            if (sceneNo >= lastStoryScene)
            {
                Debug.Log("[MuseumStoryDirector] Last story scene finished.", this);
                MuseumActions.OnConceptStoryCompleted?.Invoke();
                return;
            }

            var next = sceneNo + 1;
            if (mineScenes.Contains(next)) return; // plays when the player is in the mine
            if (storyDatabase.GetByScene(next) == null) return;
            MuseumActions.PlayStoryScene?.Invoke(next);
        }

        private int NextMuseumScene(int scene)
        {
            while (mineScenes.Contains(scene)) scene++;
            return scene;
        }
    }
}
