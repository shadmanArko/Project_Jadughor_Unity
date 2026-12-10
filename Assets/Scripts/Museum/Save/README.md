# Save / Load, New Game, Story Flow (Godot port)

This port keeps the museum side only, with no HTTP and no mine data.

## The save: `Saves/save.json`

One JSON file in `Application.persistentDataPath/Saves/`, like Godot's single `SaveData`:

```json
{ "Version": 1, "SavedAtUtc": "…", "PlayerInfo": { … }, "Museum": { … } }
```

- **PlayerInfo**: name, gender, tutorial switch, `CompletedStoryScene` / `CompletedTutorialScene`, wake/sleep hours.
- **Museum** (`MuseumData`): money and ticket counter, developed chunks, tiles, placed objects,
  exhibits and their artifact slots, owned artifacts, walls/wallpapers, clock, trash.

`GameSaveService` (static) owns the file. `MuseumDataModel.Save()` and `PlayerProfileStore` both
write through it, so the two halves are always saved together. Writes go to a temp file, and the
previous save is kept as `save.json.bak`, which is used if the main file is unreadable. The older
`museumData.json` / `playerInfo.json` files are migrated automatically on first run.

**When it saves:**

| Moment | Who |
|---|---|
| New game starts | `MuseumDataModel` writes the starting museum right after it's built |
| Story or tutorial progress | `PlayerInfoProvider` on `OnPlayerInfoUpdated` (this writes the whole save) |
| Sleep & Save / forced bedtime | `DayEndSystem`, after the clock moves to the next morning |
| Before leaving for the mine | `MapSelectionPanelController` |
| Debug | `MuseumSaveTester` F5 save / F9 load |

## New game: `Resources/GameData/NewGameStartingData.json`

Godot's `Game Data/Starting Data` (museum, exhibit, artifactStorage, time) converted to Unity cells.
Originals are kept in `Assets/GameData/Source/StartingData/` for reference. Edit the JSON to change
what a new game starts with:

- "my Museum", $1000, ticket price 12.5, open 9:00–18:00, clock 09:50 day 1
- One `BasicExhibit1x1` at Unity cell (4,17), against the back wall like Godot's (-17,-4)
- Six artifacts in storage (tomahawk, 2 bowls, 3 shell currency), all Decrepit/Common

Godot → Unity cells: `unity.x = -godot.y`, `unity.y = -godot.x`. Both use isometric axes, swapped
and flipped.

Main menu **New Game** wipes the save, stores the new profile and loads the Museum scene.
`MuseumDataModel` then finds no museum in the save, builds it from this file and saves.
**Continue** is enabled only when a save with a museum exists.

## Story flow in the Museum scene

`MuseumStoryDirector` (port of Godot `StoryController`):

- **On load:** it resumes at `CompletedStoryScene + 1`, so a new game starts at scene 1.
  Mine scenes (10, 11) are skipped, so returning from the first dig continues at 12. If the player
  quit after a scene but before finishing its tutorial, it replays that tutorial instead of
  skipping it.
- **Chaining:** a scene without a tutorial plays the next one when it ends, up to scene 15, as in
  Godot. Scenes marked `ContinuesStory` are left to `DialogueManager`, and tutorial scenes are left
  to the tutorial.

### Museum tutorials and what completes them

| Tutorial | Steps | Fired by |
|---|---|---|
| 1 (after S4) | WASD, scroll | `TutorialManager` key checks |
| 2 (after S5) | **SelectItem**: click the starting exhibit | `TutorialActionBridge` (on `BuilderActions.OnExhibitClicked`) |
|  | **PlaceArtifactOnDisplaySlot**: drop an artifact in it | `ExhibitEditorUI.DropOnCell` |
| 3 (after S6) | ClickedTownMap, FoundDiggingBuddy | `Town/*` (already wired) |
| 4 (after S8) | **SleepAndSave**: step on the sleep tile, then Yes, or wait for 23:30 | `DayEndSystem` |
| 5 (after S9) | ClickedDiggingPermitsButton, SelectedMineSite | `MapSelection/*` (already wired) |
| 6 | mine actions | the mine (not part of this port) |
| 7 (after S14) | **TalkToProfessor** | **not yet**: needs the story-character port (see below) |
| 8 (S17) | zoning | not in Godot either (never reached: Godot's story stopped at 15) |

## Scene setup: none needed

`MuseumSceneBootstrap` adds these when the Museum scene loads, but only those not already in the
scene, so a hand-placed one with your own settings always wins:
`MuseumStoryDirector`, `TutorialActionBridge`, `DayEndSystem`, `TicketCounter`,
`QuickSaveController`, `MuseumGateController`, `StaffManager`, `TrashSystem`, and a `JanitorAgent`
on the scene object `Janitor` (its Animator is switched to `JanitorAnimatorController`). They're
injected through the scene's SceneContext.

Asset references they use live in `Resources/GameData/MuseumRuntimeConfig.asset`:

| Field | Set to | Notes |
|---|---|---|
| Sleep Spot Tile | `TileMaps/SaveSpot` | Godot's save-spot tile |
| Janitor Animator | `JanitorAnimatorController` | |
| Gate Open / Closed Sprites | `Entry_Gate_open (4)` slices ↔ `Entry_Gate_close (2)` slices | The gate pieces in Bottom Right Walls swap between these |
| Trash Sprites | empty | **Assign your trash art here** |

`NarrativeDebugTrigger` no longer auto-plays scene 1 when the story director is present. F1/F2/F3
still work.

**Dialogue and tutorial panels:** in Museum.unity, "Dialogue Panel" and "TutorialPanel" are saved
**inactive**, so `DialogueManager` and `TutorialPanelController` never subscribed and nothing
showed. The bootstrap activates those hosts at load. Each still hides its own `Panel Bg` until
needed. You can also tick them active in the scene; the bootstrap then does nothing.

## Controls and behaviour

- **Ctrl+S**: saves anywhere in the museum. Shows "Saving..." and then "Game saved" (bottom-right).
  Continue in the main menu loads that save, and the story resumes where it was.
- **Sleep spot**: the SaveSpot tile is painted on the sleep cell (0,1), the second tile along the bottom-left edge. Stepping
  on it asks to save and end the day. Bedtime: warning at 22:30, forced at 23:30.
- **Opening hours**: the museum opens at 9:00 and closes at 18:00 (`MuseumInfo`, saved). On load
  it starts in the right state for the time. The OPEN/CLOSE sign follows, and clicking it still
  overrides until the next opening or closing time. The world gate door shows while closed and
  shows the open or closed gate pieces in the Bottom Right Walls. Closed means no new guests come in; guests already inside finish and leave.
- **Tutorials**: shown when the New Game "Show Tutorial" switch was on (`PlayerInfo.Tutorial`).
  With it off, tutorial steps are skipped and the story continues.

## Builder panel additions

Every placeable with art in `Assets/2D/Museum` is now a builder card. The variation JSON in
`Assets/GameData/Source/` is the source, and `BuilderAutoImport` rebuilds `BuilderDatabase.asset`
whenever that JSON changes. Run **Tools ▸ Project Museum ▸ Import Builder JSON** by hand if cards
look stale.

| Category | Added | Prefab used |
|---|---|---|
| Exhibits | DarkExhibit1x1, GreyExhibit1x1, WoodenExhibit1x1 | Exhibit 1x1 |
|  | DarkExhibit2x2, GreyExhibit2x2, WoodenExhibit2x2 | Exhibit 2x2 |
| Decorations | PlantMiniTree1, PlantMiniTree2, TicketCounter (and the two ferns, now placeable) | **Decoration 1x1** (new) |
|  | WoodenBench, WoodenBenchWithBack (2×2, so every rotation frame fits) | **Decoration 2x2** (new) |
| Sanitation | Toilet1 (now placeable) | **Sanitation 2x2** (new) |
| Staff ▸ Hiring | Janitor, $100, icon = janitor sprite | none (hires) |

**Art import:** the new sheets, plus the ferns and Toilet1, are re-imported exactly like the
fixed `BasicExhibit1x1`: Point filter, 32 PPU, one tight bottom-centre slice per frame.

**Placed size:** the three new prefabs tick `PlaceableObjectView` ▸ **Use Native Pixel Size**. Each
variation is then drawn at its real pixel size (32 px = 1 tile), instead of being stretched to the
prefab's placeholder width. Without it, a 23 px mini tree would render as wide as a 33 px vending
machine. Existing prefabs keep the option off, so they behave as before.

The new prefabs are copies of the team's `Vending Machine 1x1` variant of `BasePlaceableObject`.
Their placeholder sprites are the same size references the shop and exhibit prefabs use, and they
are registered in `PlaceablePrefabConfig`. Variations whose art file name differs from the card
name use the new optional `IconFile` field.

Not added:
- **Wooden 1×2 / 2×1 exhibits**: they would need new exhibit prefabs with artifact-slot layouts.
- **Red ribbon divider**: its frames aren't evenly spaced in the sheet.
- **sky_blue / grey_basic wallpapers**: different frame size from the other wallpapers.

**Hiring**: clicking the Janitor card pays $100. The new janitor walks in from the entrance and
takes a free home tile near the door. Hired staff are saved (`MuseumData.Staff`) and come back on
Continue. Each staff member is paid a daily wage ($40) at the start of every new game day.

## Port status: still missing from Godot (museum side)

In rough order of importance to the core loop:

1. **Story characters**: professor, Alex, Emily and the story player walking their Godot paths on
   dialogue lines (4a, 4d, 6e, 9a/9b, 12a/12c, 14a), plus **TalkToProfessor** for tutorial 7.
2. **Day-end report**: tickets sold and revenue for the day. `TicketCounter` already keeps the tally.
3. **Guest needs, shops, products, washrooms**: `GuestBuilderParameter`, `ProductData` and
   `coreShop*` data. Shops and washrooms are placeable but have no effect yet.
4. **Move / delete placed objects** (the model supports it; the UI buttons are stubs).
5. **Artifact scoring + lens UI**. Godot's scores came from its server, so the formula has to be
   written from `ArtifactScore/*.json`.
6. Audio (SFX, museum music), settings menu, day/night tint and street lamps, wall-height
   cutaway, loading bar, EN/FR menu text.
