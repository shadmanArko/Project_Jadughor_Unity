using ProjectMuseum.Builder;
using UnityEngine;

namespace ProjectMuseum.Narrative
{
    /// <summary>
    /// Reports tutorial actions for systems that already raise their own events, so those systems
    /// don't need to know about tutorials. Godot fired these inline; here they're translated:
    ///
    /// | Tutorial action | Godot source                       | Unity event                        |
    /// |-----------------|------------------------------------|------------------------------------|
    /// | SelectItem      | right-click an exhibit (Item.cs)   | BuilderActions.OnExhibitClicked    |
    ///
    /// Actions raised directly in code instead: PlaceArtifactOnDisplaySlot (ExhibitEditorUI drop),
    /// SleepAndSave (DayEndSystem), ClickedTownMap / FoundDiggingBuddy (Town),
    /// ClickedDiggingPermitsButton / SelectedMineSite (MapSelection).
    ///
    /// Put one anywhere in Museum.unity.
    /// </summary>
    public class TutorialActionBridge : MonoBehaviour
    {
        private void OnEnable() => BuilderActions.OnExhibitClicked += OnExhibitClicked;
        private void OnDisable() => BuilderActions.OnExhibitClicked -= OnExhibitClicked;

        private static void OnExhibitClicked(string exhibitId) =>
            MuseumActions.OnPlayerPerformedTutorialRequiringAction?.Invoke("SelectItem");
    }
}
