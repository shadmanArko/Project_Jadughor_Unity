using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectMuseum.EditorTools
{
    /// <summary>
    /// Creates the money / guest text objects inside the bottom bar of the open Museum scene, as real
    /// scene objects (MuseumInfoHud only writes their text at runtime):
    /// <code>
    /// Money Bar ─ Money Text        (black, the balance)
    ///           └ Money Added Text  (green "+$x" flash, hidden until money comes in)
    /// Guest Bar ─ Guest Count Text  (black, guests inside)
    /// </code>
    /// Only adds what's missing, with Undo. Runs once by itself when the Museum scene is open in Edit
    /// mode; also Tools ▸ Project Museum ▸ HUD ▸ Add Money &amp; Guest Text. Save the scene afterwards.
    /// </summary>
    [InitializeOnLoad]
    public static class MuseumInfoHudSetupTool
    {
        private const string AutoRunKey = "ProjectMuseum.MuseumInfoHudText.v1";
        private const string ConfigPath = "Assets/Resources/GameData/MuseumRuntimeConfig.asset";

        static MuseumInfoHudSetupTool()
        {
            EditorApplication.delayCall += TryAutoRun;
            EditorSceneManager.sceneOpened += (scene, mode) => EditorApplication.delayCall += TryAutoRun;
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAutoRun;
            };
        }

        private static void TryAutoRun()
        {
            var key = AutoRunKey + "@" + Application.dataPath;
            if (EditorPrefs.GetBool(key) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (FindInScene("Money Bar") == null) return; // Museum scene not open yet — try again later
            if (AddTextObjects() >= 0) EditorPrefs.SetBool(key, true);
        }

        [MenuItem("Tools/Project Museum/HUD/Add Money & Guest Text")]
        private static void Menu() => AddTextObjects();

        /// <returns>Objects created, or -1 if the bars weren't found.</returns>
        private static int AddTextObjects()
        {
            var config = AssetDatabase.LoadAssetAtPath<MuseumRuntimeConfig>(ConfigPath);
            var font = config != null ? config.uiFont : null;
            var moneyBar = FindInScene(config != null ? config.moneyBarObjectName : "Money Bar");
            var guestBar = FindInScene(config != null ? config.guestBarObjectName : "Guest Bar");
            if (moneyBar == null && guestBar == null)
            {
                Debug.LogWarning("[MuseumInfoHudSetupTool] Open the Museum scene first (no 'Money Bar' / 'Guest Bar' found).");
                return -1;
            }

            int created = 0;
            if (moneyBar != null)
            {
                if (moneyBar.Find(MuseumInfoHud.MoneyTextName) == null)
                {
                    Text(moneyBar, MuseumInfoHud.MoneyTextName, "$1,000", font, 30f, Color.black, 0.10f, 0.78f);
                    created++;
                }
                if (moneyBar.Find(MuseumInfoHud.MoneyAddedTextName) == null)
                {
                    var gain = Text(moneyBar, MuseumInfoHud.MoneyAddedTextName, "+$12.5", font, 18f,
                        new Color(0f, 0.55f, 0f), 0.70f, 1.10f);
                    gain.gameObject.SetActive(false);
                    created++;
                }
            }
            if (guestBar != null && guestBar.Find(MuseumInfoHud.GuestTextName) == null)
            {
                Text(guestBar, MuseumInfoHud.GuestTextName, "0", font, 30f, Color.black, 0.10f, 0.90f);
                created++;
            }

            if (created > 0)
            {
                EditorSceneManager.MarkSceneDirty((moneyBar != null ? moneyBar : guestBar).gameObject.scene);
                Debug.Log($"[MuseumInfoHudSetupTool] Added {created} money/guest text object(s) to the bottom bar — " +
                          "save the scene (Ctrl+S) to keep them.");
            }
            return created;
        }

        private static TextMeshProUGUI Text(Transform bar, string name, string sample, TMP_FontAsset font, float size,
            Color color, float yMin, float yMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            Undo.RegisterCreatedObjectUndo(go, "Add " + name);
            go.transform.SetParent(bar, false);
            go.layer = bar.gameObject.layer;

            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = sample;
            t.color = color;
            t.enableAutoSizing = true;
            t.fontSizeMax = size;
            t.fontSizeMin = size * 0.5f;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;

            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0f, yMin);
            rt.anchorMax = new Vector2(1f, yMax);
            rt.offsetMin = new Vector2(12f, 0f);
            rt.offsetMax = new Vector2(-12f, 0f);
            return t;
        }

        private static Transform FindInScene(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if (t.name == name) return t;
            }
            return null;
        }
    }
}
