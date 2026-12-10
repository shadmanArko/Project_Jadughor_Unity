using System.IO;
using ProjectMuseum.Characters;
using UnityEditor;
using UnityEngine;

namespace ProjectMuseum.StoryCharacters.EditorTools
{
    /// <summary>
    /// Builds the story character prefabs the same way the Player is set up in Museum.unity:
    /// a root with the behaviour (StoryCharacter) and a "Body" child with SpriteRenderer +
    /// SheetSpriteRenderer (sheet, columns × rows, bottom-centre pivot, 32 PPU) + Animator.
    /// Then puts them in Resources/GameData/MuseumRuntimeConfig so StoryCastDirector spawns them.
    ///
    /// Only creates prefabs that don't exist yet — edit the prefabs freely afterwards.
    /// Runs once automatically (back in Edit mode if you were playing) and from
    /// Tools ▸ Project Museum ▸ Story Characters ▸ Build Character Prefabs.
    /// </summary>
    [InitializeOnLoad]
    public static class StoryCharacterPrefabTool
    {
        private const string PrefabFolder = "Assets/Prefabs/Characters";
        private const string SheetFolder = "Assets/2D/Museum/Museum Character Animations";
        private const string AnimFolder = "Assets/Animations/Characters/StoryCharacters";
        private const string ConfigPath = "Assets/Resources/GameData/MuseumRuntimeConfig.asset";
        private const string AutoRunKey = "ProjectMuseum.StoryCharacterPrefabs.v1";

        private struct Spec
        {
            public string Id, Sheet, ConfigField, TutorialAction;
            public int Columns, Rows;
        }

        private static readonly Spec[] Cast =
        {
            new Spec { Id = StoryCastDirector.ProfessorId, Sheet = "Professor_Walk_Idle.png", Columns = 8, Rows = 4,
                       ConfigField = "professorPrefab", TutorialAction = "TalkToProfessor" },
            new Spec { Id = StoryCastDirector.BuddyId, Sheet = "Digging_Buddy_Animation.png", Columns = 8, Rows = 4,
                       ConfigField = "buddyPrefab", TutorialAction = "" },
            new Spec { Id = StoryCastDirector.EmilyId, Sheet = "Ticket Counter Girlll.png", Columns = 10, Rows = 5,
                       ConfigField = "emilyPrefab", TutorialAction = "" },
            new Spec { Id = StoryCastDirector.StoryPlayerId, Sheet = "Male Main Character (2).png", Columns = 8, Rows = 4,
                       ConfigField = "storyPlayerPrefab", TutorialAction = "" },
        };

        static StoryCharacterPrefabTool()
        {
            EditorApplication.delayCall += TryAutoRun;
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAutoRun;
            };
        }

        private static void TryAutoRun()
        {
            var key = AutoRunKey + "@" + Application.dataPath;
            if (EditorPrefs.GetBool(key) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(ConfigPath)) return;
            EditorPrefs.SetBool(key, true);
            Build();
        }

        [MenuItem("Tools/Project Museum/Story Characters/Build Character Prefabs")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(PrefabFolder))
                AssetDatabase.CreateFolder("Assets/Prefabs", "Characters");

            var config = AssetDatabase.LoadAssetAtPath<MuseumRuntimeConfig>(ConfigPath);
            var so = config != null ? new SerializedObject(config) : null;

            foreach (var spec in Cast)
            {
                var path = $"{PrefabFolder}/{spec.Id}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) prefab = CreatePrefab(spec, path);
                if (prefab == null) continue;

                var field = so?.FindProperty(spec.ConfigField);
                if (field != null && field.objectReferenceValue == null) field.objectReferenceValue = prefab;
            }

            if (so != null) so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log($"[StoryCharacterPrefabTool] Story character prefabs ready in {PrefabFolder}.");
        }

        private static GameObject CreatePrefab(Spec spec, string path)
        {
            var sheet = AssetDatabase.LoadAssetAtPath<Texture2D>($"{SheetFolder}/{spec.Sheet}");
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                $"{AnimFolder}/{spec.Id}/{spec.Id}AnimatorController.controller");
            if (sheet == null || controller == null)
            {
                Debug.LogError($"[StoryCharacterPrefabTool] Missing sheet or controller for {spec.Id}.");
                return null;
            }

            var root = new GameObject(spec.Id);
            try
            {
                var character = root.AddComponent<StoryCharacter>();
                var cso = new SerializedObject(character);
                cso.FindProperty("characterId").stringValue = spec.Id;
                cso.FindProperty("tutorialActionOnInteract").stringValue = spec.TutorialAction;
                cso.ApplyModifiedPropertiesWithoutUndo();

                var body = new GameObject("Body");
                body.transform.SetParent(root.transform, false);
                body.AddComponent<SpriteRenderer>();
                var sheetRenderer = body.AddComponent<SheetSpriteRenderer>();
                var sso = new SerializedObject(sheetRenderer);
                sso.FindProperty("_sheet").objectReferenceValue = sheet;
                sso.FindProperty("_hFrames").intValue = spec.Columns;
                sso.FindProperty("_vFrames").intValue = spec.Rows;
                sso.FindProperty("_pivot").vector2Value = new Vector2(0.5f, 0f);
                sso.FindProperty("_pixelsPerUnit").floatValue = 32f;
                sso.FindProperty("Frame").intValue = 2 * spec.Columns; // idle, facing front
                sso.ApplyModifiedPropertiesWithoutUndo();
                body.AddComponent<Animator>().runtimeAnimatorController = controller;

                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
