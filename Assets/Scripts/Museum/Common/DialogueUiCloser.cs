using ProjectMuseum.Builder;
using ProjectMuseum.DayEnd;
using ProjectMuseum.MapSelection;
using ProjectMuseum.Narrative;
using UnityEngine;

namespace ProjectMuseum
{
    /// <summary>
    /// When a story dialogue starts, everything the player had open is closed so the scene has the
    /// screen to itself: any placement mode (objects / floor tiles / wallpaper), the builder panel,
    /// the exhibit editor, the town map, the digging-permits map, the sleep prompt and the pause menu.
    /// The tutorial panel is left alone — tutorials belong to the story.
    /// Added automatically by MuseumSceneBootstrap.
    /// </summary>
    public class DialogueUiCloser : MonoBehaviour
    {
        private void OnEnable() => MuseumActions.PlayStoryScene += OnStoryScene;
        private void OnDisable() => MuseumActions.PlayStoryScene -= OnStoryScene;

        private void OnStoryScene(int scene) => CloseAll();

        /// <summary>Close every museum panel and cancel any placement mode.</summary>
        public static void CloseAll()
        {
            BuilderActions.OnRequestCancelPlacement?.Invoke();
            BuilderActions.OnCloseBuilderPanel?.Invoke();
            MuseumActions.OnClickCloseTownUi?.Invoke();

            foreach (var editor in FindObjectsByType<ExhibitEditorUI>(FindObjectsSortMode.None))
                editor.Close();
            foreach (var map in FindObjectsByType<MapSelectionPanelController>(FindObjectsSortMode.None))
                if (map.IsOpen) map.Close();
            foreach (var dayEnd in FindObjectsByType<DayEndSystem>(FindObjectsSortMode.None))
                dayEnd.HidePopup();
            foreach (var pause in FindObjectsByType<PauseMenu>(FindObjectsSortMode.None))
                pause.Close();
        }
    }
}
