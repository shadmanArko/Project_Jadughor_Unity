using ProjectMuseum.Clock;
using ProjectMuseum.DayEnd;
using ProjectMuseum.Economy;
using ProjectMuseum.Narrative;
using ProjectMuseum.Save;
using ProjectMuseum.Staff;
using ProjectMuseum.StoryCharacters;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

namespace ProjectMuseum
{
    /// <summary>
    /// Adds the museum's runtime systems when the Museum scene loads, so they work without
    /// hand-wiring Museum.unity (the open editor overwrites YAML edits to that scene).
    ///
    /// Runs on <c>SceneManager.sceneLoaded</c> — after the scene's Awake/OnEnable (Zenject has
    /// injected it) and before any Start — and only adds what the scene doesn't already have, so a
    /// component you place by hand (with your own settings) always wins. New components are injected
    /// through the scene's SceneContext like scene objects.
    ///
    /// Asset references they need (sleep-spot tile, janitor controller, trash sprites…) come from
    /// <c>Resources/GameData/MuseumRuntimeConfig.asset</c>.
    /// </summary>
    public static class MuseumSceneBootstrap
    {
        /// <summary>Scene this applies to (the scene that has the museum).</summary>
        public const string MuseumSceneName = "Museum";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != MuseumSceneName) return;

            ActivateNarrativeHosts();

            var context = Object.FindFirstObjectByType<SceneContext>();
            var host = new GameObject("Museum Systems (runtime)");
            SceneManager.MoveGameObjectToScene(host, scene);

            Ensure<MuseumStoryDirector>(host);
            Ensure<TutorialActionBridge>(host);
            Ensure<DayEndSystem>(host);
            Ensure<TicketCounter>(host);
            Ensure<QuickSaveController>(host);
            Ensure<MuseumGateController>(host);
            Ensure<StaffManager>(host);
            Ensure<TrashSystem>(host);
            Ensure<StoryCastDirector>(host);
            Ensure<DialogueUiCloser>(host);
            Ensure<PauseMenu>(host);
            Ensure<MuseumInfoHud>(host);
            EnsureJanitor();

            if (context != null) context.Container.InjectGameObject(host);
            else Debug.LogWarning("[MuseumSceneBootstrap] No SceneContext — runtime systems run without MuseumDataModel.");
        }

        /// <summary>
        /// DialogueManager and TutorialPanelController sit on "Dialogue Panel" / "TutorialPanel",
        /// which are saved inactive in Museum.unity — so their OnEnable (where they subscribe to
        /// PlayStoryScene / OnTutorialUpdated) never ran and no dialogue or tutorial ever showed.
        /// Their visible part is a child root they hide themselves in Awake, so activating the
        /// host is how they're meant to run.
        /// </summary>
        private static void ActivateNarrativeHosts()
        {
            Activate<DialogueManager>();
            Activate<TutorialPanelController>();
            Activate<TutorialManager>();
        }

        private static void Activate<T>() where T : Component
        {
            var component = Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
            if (component == null || component.gameObject.activeSelf) return;
            component.gameObject.SetActive(true);
            Debug.Log($"[MuseumSceneBootstrap] Activated '{component.gameObject.name}' so {typeof(T).Name} can run.");
        }

        private static void Ensure<T>(GameObject host) where T : Component
        {
            if (Object.FindFirstObjectByType<T>(FindObjectsInactive.Include) == null) host.AddComponent<T>();
        }

        /// <summary>The scene janitor gets its brain (and its animator controller) if it has none.</summary>
        private static void EnsureJanitor()
        {
            var config = MuseumRuntimeConfig.Instance;
            var name = config != null ? config.janitorObjectName : "Janitor";
            var janitor = GameObject.Find(name);
            if (janitor == null || janitor.GetComponent<StaffAgent>() != null) return;

            var animator = janitor.GetComponentInChildren<Animator>(true);
            if (animator != null && config != null && config.janitorAnimator != null &&
                (animator.runtimeAnimatorController == null || !HasState(animator, "sweeping_front")))
                animator.runtimeAnimatorController = config.janitorAnimator;

            var agent = janitor.AddComponent<JanitorAgent>();
            var context = Object.FindFirstObjectByType<SceneContext>();
            if (context != null) context.Container.Inject(agent);
        }

        private static bool HasState(Animator animator, string state)
        {
            var controller = animator.runtimeAnimatorController;
            if (controller == null) return false;
            foreach (var clip in controller.animationClips)
                if (clip != null && clip.name == state) return true;
            return false;
        }
    }
}
