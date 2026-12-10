# Story Characters

The Professor, the digging buddy (Alex in the story text), Emily (ticket counter), and the story
stand-in for the player in the opening scenes. This is a port of Godot's `PathNavigatorCharacter`,
`UncontrolledCharacter` and `StoryCharacterController`.

| File | Role |
|---|---|
| `StoryCharacter.cs` | One character: tile walking (waypoint routes, re-paths around exhibits), standing, leaving, sorting, and talking (E prompt and interaction) |
| `StoryCastDirector.cs` | Moves the cast on dialogue lines, puts them in place when a save loads, and hands control from the stand-in to the real player |
| `Editor/StoryCharacterPrefabTool.cs` | Builds the prefabs and registers them in `MuseumRuntimeConfig` |

## Setup: automatic

- The prefabs are built once into `Assets/Prefabs/Characters/` (Professor, Buddy, Emily,
  StoryPlayer). They're set up like the Player: a root with `StoryCharacter`, and a **Body** child
  with SpriteRenderer, SheetSpriteRenderer (32 PPU) and an Animator using
  `Animations/Characters/StoryCharacters/<Name>/`. Existing prefabs are never overwritten, so edit
  them freely. To rebuild missing ones, use **Tools ▸ Project Museum ▸ Story Characters ▸ Build
  Character Prefabs**.
- `MuseumSceneBootstrap` adds a `StoryCastDirector`, which spawns the prefabs. To place a
  character by hand instead, put the prefab in the scene and the director uses that one.

| Character | Sheet | Grid | Idle frames |
|---|---|---|---|
| Professor | `Professor_Walk_Idle.png` | 8×4 | 16–21 / 24–29 (all six drawn frames) |
| Buddy | `Digging_Buddy_Animation.png` | 8×4 | 16–20 / 24–28 |
| Emily | `Ticket Counter Girlll.png` | 10×5 | 20–24 / 30–34 |
| StoryPlayer | `Male Main Character (2).png` | 8×4 | same as the player |

## Choreography (Godot lines)

| When | What |
|---|---|
| Scenes 1–4 start | The stand-in and the Professor wait at the door; the real player is hidden |
| 4a ends | Both walk in |
| 4d ends | The stand-in vanishes; the real player appears on its tile and is yours |
| 6e ends | The Professor walks out |
| 9a starts | The Professor walks in |
| 9b ends | The Buddy walks in |
| 12a starts | The Professor walks in (1 s later) |
| 12c ends | Emily walks in |
| 14a starts | Emily walks to the ticket counter |

Routes are Godot's waypoints converted to Unity cells, all editable on the director:

| Character | Route | Ends facing |
|---|---|---|
| Professor | (7,5) → (9,5) | front |
| Buddy | (7,5) → (8,6) | front |
| Emily | (7,5) → (8,5) | back |
| Stand-in | (7,5) → (8,5) | — |

Emily's counter is (11,1). Characters enter from the door outside cell, and leave through the
inside cell and then the outside cell.

**Loading a save:** Godot left everyone hidden after a load. Here the cast is put where the story
left them:
- **Professor:** present after scene 4–5, and from scene 12 on.
- **Buddy:** present from scene 9 on.
- **Emily:** present from scene 12 on, and at the counter from scene 14 on.

## Talking

Stand on a tile next to a character, facing them, as in Godot. The **E** key from
`Keyboard Letters and Symbols` appears above their head. Press **E**, or click them, and:
- `MuseumActions.OnPlayerInteractWith("<id>")` fires;
- for the Professor, the tutorial action **TalkToProfessor** fires as well (tutorial 7).

No extra dialogue plays on talk, same as Godot. Hook `OnPlayerInteractWith` to add lines later.
