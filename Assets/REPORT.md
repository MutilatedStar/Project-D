# Polarity Shift – implementation report

**Bottom line:** the gameplay layer, five rooms, hazards, HUD, restart/progression flow, menus and stage select are written and wired into your existing stage system. **None of it has been run in Unity** (there is no Unity editor in my environment). What I could verify is listed in section 9; everything else is untested and I say so plainly.

---

## 0. Read this first – the archive is not what the brief describes

I inspected the whole archive (1,523 project files after skipping the bulky third-party art packs; the nested `Assets.7z` is an identical backup). It is the **HALFLIGHT local co-op dungeon / PvP codebase** (Projects B, C, D), not an existing Polarity Shift with rooms in it.

| The brief assumes | What the archive actually has |
|---|---|
| RoomManager, RoomData assets, room prefabs | **None.** The closest equivalent is the stage system: `StageDefinition` + `StageCatalog` + `StageLauncher` + `LevelSelectController` + `LevelResults`/`LevelRecords`. I extended that instead of adding a competing RoomManager. |
| Magnetic pulse, crates, pressure plates, doors, cores, hatch, charging station, arrow trap | **None.** (FloorManager has tile-based lava/water/spike/electric damage; `FoeSpawner`/`FoeController` are chasing enemies.) |
| Room 1 playable, Rooms 2–3 partly laid out | **No rooms existed.** "Preserve Room 1" had nothing to preserve, so all five are new. |
| ModeSettings | `DifficultyRules` (0.5x / 1x / 2x hazard damage) is the existing equivalent; I extended it. |
| Main menu with difficulty selection | A HALFLIGHT "LOCAL CO-OP" menu with PLAY / LEVEL SELECT / PVP. PLAY loaded a scene called `Crawler` that is **not in the archive**. |
| PvP must not exist | PvP existed in menus, stage select, stages and ~a dozen scripts. |
| Unity 2022.1.7 | The code uses **Unity 6 APIs** (`linearVelocity` in 11 files, `FindAnyObjectByType` in 18). It will not compile on 2022.1.7. My new code compiles on both API generations (`#if UNITY_6000_0_OR_NEWER`). |

**Broken references found.** In `Puzzle.unity` and two player-variant prefabs, 122 components (player controller, `FloorManager`, `SwordController`, `HazardTileFx`, `FloorController`, `CoopDowned`, …) pointed at script GUIDs that no `.meta` in the archive owns, while the scripts exist under other GUIDs; in your copy they would show as *Missing script*. **The edited `Puzzle.unity` and the two prefabs (`PF Player (1) Variant`, `PF Player (1) Variant 2`) in this delivery already have those 122 references repaired** (only `guid:` lines of the affected components changed; after the repair no reference that names a project class is left unresolved). `tools/remap_script_guids.py` is the same repair as a standalone tool. `CullingManager` (11 references) has no script file anywhere in the archive and can't be repaired. If your real project already shows no missing scripts, don't copy those three files and use only the additions (the rooms) described in §2b.

## 1. What I built

New, in `Assets/Scripts/Polarity/` (16 files, ~2,400 lines incl. editor tool):

| File | Job |
|---|---|
| `MagneticPulse` | Player component. X/right-click switches Attract/Repel, Z/left-click fires a 0.55 s pulse (0.8 s cooldown, radius 6.5). Direction comes from the robot's position; strength falls off with distance; Attract fades out at 1.2 tiles so the crate halts beside the robot. Moves crates by steering force (still through Rigidbody2D physics). Ring + aura visuals. |
| `MagneticCrate` | Zero-gravity, no-rotation, continuous-collision rigidbody with a zero-friction collider. Registers itself in `MagneticCrate.All`, so any number of crates work with no wiring. |
| `PressurePlate`, `BarrierDoor` | Plate is pressed while a crate's centre is on it (polled every physics step, not trigger callbacks). Door opens when *all* its plates are pressed together and then stays open (latched). |
| `EnergyCore`, `ExitHatch`, `ChargingStation` | Core heals 50% max health, scores, counts for the HUD/hatch. Hatch asks `DifficultyRules` (not the room) whether it is unlocked. Charger heals 12%/s, capacity 45% of max. |
| `ElectricFloor` | Always-on lane (`E`) or timed strip (`e`: starts OFF, flashes before ON). Crates cross freely. |
| `ArrowTrap`, `ArrowProjectile` | Fixed wall trap, fires along one direction on a timer after a flashing warning. Never aims. Arrows stop at walls/doors/crates. |
| `PolarityRoom` | One per room. Builds the picked room from its map, attaches pulse + battery drain to the robot, restarts (Backspace or Retry on Lights Out), completes, hands off to `LevelResults`, loads the next room. Hard-mode danger mode (3 min). |
| `PolarityRoomLibrary` | The five maps as plain text (legend in the file) + names/objectives/drain/points. |
| `PolarityHud`, `PolarityRunSummary`, `PolarityOptions` | HUD (room, objective, polarity, cooldown, cores, difficulty, score, timer/danger countdown), run summary after the last room, saved options. |
| `PolarityCore` | Palette, input, damage with invulnerability, run state, procedural sprites. |
| `Assets/Editor/PolarityRoomBuilder.cs` | **Polarity Shift > Build Rooms In Open Scene** and **Check Open Scene**. |

Rooms (all verified structurally, see §9): **1 Intake Bay**, **2 Cable Run** (electric lane the robot never has to cross; plate sits beyond it), **3 Pillar Hall** (central pillar, plate in a bevelled alcove on the right wall, core behind a door), **4 Live Wire Junction** (live lane for the crate, pillar, arrow trap, charger, core behind a short *timed* strip), **5 Reactor Core** (two crates, two plates in separate lanes, exit door needs both).

## 2. Existing files I modified (everything else untouched)

| File | Change |
|---|---|
| `DifficultyRules.cs` (+54/−1) | Added `DangerMode`/`SetDanger`, `ScoreScale` (0.5/1/2), `CoresRequired`, `HatchStartsUnlocked`, `DangerDelaySeconds` (180). `TrapDamageScale` returns 4 in danger mode. All difficulty maths stays here; nothing is duplicated in rooms. |
| `HealthDrain.cs` (+10) | Added `Configure(amount, interval, pauseAfterHeal)` so each room sets its own battery drain. |
| `MainMenuController.cs` (+121/−50) | New title, pages Options/Credits, `QuitGame`, option toggles, PLAY → fresh run in Room 1 (scene named by the catalog, with Build-Settings checks), STAGE SELECT, **PVP removed**. If the scene still has the old baked menu it is replaced at runtime. |
| `MenuUiBuilder.cs` (+95/−30) | Builds the POLARITY SHIFT main page (PLAY / STAGE SELECT / OPTIONS / CREDITS / QUIT), difficulty page text, Options page, Credits page; no PVP page. |
| `LevelSelectController.cs` (+83/−11) | Only the room page is ever shown (old PVP page is destroyed); AVAILABLE / UNAVAILABLE tag on each card (non-room stages are greyed and unclickable); a DIFFICULTY button that cycles Easy/Normal/Hard; starting a room begins a fresh run. Ranks/best scores still come from the existing card code. |

**Removed:** nothing from disk. The builder tool offers (with a dialog, undoable) to delete the old `Stage 0` and PVP-arena stage objects from the scene. The PvP *code* (`PvpMode`, `PvpMatch`, …) is still in the project but nothing in the menus or stages can reach it; deleting it would touch many files I can't compile here.

## 2b. Scene and prefab files (edited as text; see "Not verified")

All in `Assets/Scenes/` and `Assets/Prefabs/Dugeon Crawler/`. Same paths as in your project, so they overwrite the originals.

| File | What changed |
|---|---|
| `Puzzle.unity` | **+5 rooms** under `Stages` (Intake Bay, Cable Run, Pillar Hall, Live Wire Junction, Reactor Core), each a GameObject with `StageDefinition` (Puzzle, order 1–5, id, objective text), `PolarityRoom`, and a `P1 Spawn` child on the robot's start tile, placed at x = 400 + 60·(n−1), y = 400. **PVP Arena 1 removed** (nothing referred to it). **Stage 0**: only its `StageDefinition` component is removed (it leaves the Stage Select list); the object and its spawn point stay because `FloorController` uses that spawn as its floor-1 start. `StageLauncher.testStageId` = `intake-bay`, so Play from this scene starts in Room 1. Plus the 122 script-reference repairs. Nothing else touched (the dungeon, camera, player, UI and every other object are byte-for-byte the same). |
| `Mainmenu.unity` | The old baked HALFLIGHT canvas (190 objects, with the PVP button/page) is removed and `MainMenuController` is reset to the new values (title POLARITY SHIFT, `uiBuilt: 0`, all page references empty, "{0} rooms"). |
| `LevelSelect.unity` | The old baked canvas (227 objects, including the PVP page) is removed and `LevelSelectController` is reset the same way (rooms wording, `uiBuilt: 0`, no page references). |
| `PF Player (1) Variant.prefab`, `PF Player (1) Variant 2.prefab` | Script-reference repair only. |

**The menu screens are not hand-written into the two menu scenes.** Your project already has `MenuUiBakeTool`: the first time a menu scene opens with `uiBuilt` off and no UI, Unity builds the menu into the scene by itself (the Console says so). So when you open `Mainmenu.unity` and `LevelSelect.unity` the new UI **appears within a moment; press Ctrl+S to keep it**. That is deliberate: hand-writing ~200 UI objects as YAML would be far more likely to produce a scene that fails to load than the tool that built your original menu. If you press Play before saving, the same UI is built in code, so it works either way.

New `.meta` files (fixed GUIDs, so the scene can reference `PolarityRoom`) are included next to every new script.

## 2c. Rooms built with the Tile Palette (this round)

The rooms now use the project's **Tile Palette, Project D, `Pixel_Sci-Fi_Tileset_v1.0`**: the same sheet the dungeon's walls and floors come from, so the look matches the existing game.

| Where | What |
|---|---|
| **Puzzle scene** | Each room object has a painted **`Grid`** child (cell 0.16 × scale 6.25 = one world unit per map tile, so the maps and the checked physics stay 1:1) with a **`Floor`** tilemap and a **`Walls`** tilemap (with a collider). Painted tiles per room, floor / wall: R1 65 / 49, R2 53 / 45, R3 189 / 81, R4 229 / 90, R5 193 / 102. Open the scene and you will see them in the Scene view. |
| **Tile assets** (new) | `Tile Palette/Project D/Polarity Shift/`: `PS_Floor_A/B/C` (sprites 25, 26, 27), `PS_Wall_A/B` (0, 1), `PS_Wall_Edge` (20, the lit top edge). Same Tile format as your own `spritesheet_N.asset` tiles. Open them in the Tile Palette window to paint more. |
| **`Assets/Resources/PolarityTileSet.asset`** (new) | The sprites for everything that moves or switches: crate (46), pressure plate (40), door closed / open (36 / 38), exit hatch (49), energy core (48), charging station (68), electric floor (hazard stripes 12, energy grid 13, zig-zag 56), arrow trap (65). Drag other sprites onto the slots to re-skin. |
| **Bevelled corners** | Still built at start (no tile is a triangle). They use the wall sprite shown through a triangle sprite mask so they match the walls. |
| **Sorting** | Floor tilemap on the robot's own layer below it, walls on the dungeon's Wall layer above it (like the dungeon), crates / cores / arrows above the robot. Room objects take their material from the painted tilemap so lighting matches. |
| **Fallback** | No tile set asset: objects draw as the earlier plain shapes. No painted `Grid` on a room: it draws its own floor and walls from the same map. Neither case breaks the game. |
| **Stage Select** | `Resources/StageCatalog.asset` now lists the five rooms (id, name, order, objective, thumbnail), and the old Stage 0 and PVP Arena entries are gone. Each room has a **thumbnail** (`Stages/Thumbnails/polarity-N-*.png`) rendered from the same tiles, so the Level Select cards show a picture of the room, plus the AVAILABLE tag, ranks, and the difficulty button. Saving the Puzzle scene rebuilds the same catalog from the room objects (which carry the thumbnails). |
| **Editor** | **Polarity Shift > Repaint Room Tilemaps** repaints every room's Floor and Walls from its map text (use it after editing a map). **Check Open Scene** now also reports a missing painted grid or tile set. |

At start, the painted `Walls` tilemap gets a static body and a composite collider (added in code), so a crate sliding along a wall never catches on a tile seam. The tilemap itself is a normal tilemap you can edit; if you move a wall by hand, remember the crate/plate/door positions still come from the map text, and the solvability checks no longer apply.

## 3. How to put it in your project

1. **Close Unity**, back up (or commit) your project, then copy `Assets/` from the zip over your project's `Assets/`. (Scripts are new files plus the 5 modified ones; the scenes and two prefabs overwrite the originals.)
2. Open Unity. Open `Puzzle.unity` → **Polarity Shift > Check Open Scene**. It should report five rooms with painted floor and walls, spawn points set, the tile set present, and no missing scripts (other than `CullingManager` if you use it). Its **Build Rooms In Open Scene** command is no longer needed (the rooms are already in the scene) but is safe to run: it repairs rather than duplicates, and also adds Mainmenu / LevelSelect / Puzzle to Build Settings if they are missing (I could not edit `ProjectSettings`, which was not in the archive).
3. Open `Mainmenu.unity`: wait for the Console message that the menu UI was built, **Ctrl+S**. Do the same for `LevelSelect.unity`. Put your name in the credits text on *Main Menu Controller*.
4. Press Play from `Mainmenu.unity`, or from `Puzzle.unity` to start in Room 1.

## 4. How the systems connect

```
Mainmenu: PLAY -> difficulty -> DifficultyRules.Choose, PolarityRun.ResetRun, StageSelection.Select(first room) -> load Puzzle
          STAGE SELECT -> LevelSelect (cards, ranks, difficulty button) -> StageSelection.Select(room) -> load Puzzle
Puzzle:   StageLauncher puts the robot on the room's "P1 Spawn"            (existing)
          PolarityRoom (the picked one) builds the room from PolarityRoomLibrary,
             adds MagneticPulse + HealthDrain to the robot, opens PolarityHud, disables FoeSpawner
          pulse -> MagneticCrate.Steer (physics) -> crate on PressurePlate -> BarrierDoor opens (collider off)
          robot on EnergyCore -> PolarityRun.AddCore, +health (CoopHealth.AddHealth), +score (CoopScore), HUD
          ElectricFloor / ArrowProjectile -> PolarityDamage.Hurt -> DifficultyRules.TrapDamageScale -> CoopHealth.ApplyDamage (+1 s invulnerability)
          robot on ExitHatch -> unlocked? (DifficultyRules + core count) -> PolarityRoom.CompleteRoom
             -> points -> LevelResults.Complete (rank, saved record)   (existing)
             -> next room: StageSelection.Select(next) + scene reload      | last room: PolarityRunSummary -> Stage Select / Main Menu
          death -> existing Lights Out screen; Retry -> PolarityRoom rebuilds the room.   Backspace = restart room.
          Hard, 3 min in a room -> DifficultyRules.SetDanger(true): 4x damage, robot tinted red
```
Restart = destroy and rebuild the room's contents from the map, so crates, plate, door, core, arrows and hazards cannot keep stale state.

## 5. Foe spawner – deliberately NOT connected

The project's `FoeSpawner` spawns `FoeController` enemies, which **chase** the player. The brief excludes chasing enemies, and says to keep an existing meaning of "Foe". So rather than connect it, `PolarityRoom` clears it and disables it when a room starts (no foes can appear or survive a transition), and the fixed hazards (electric floor, arrow traps) are the room's "foes". If you want something spawned at configured positions, tell me which fixed prefab and I'll add a small spawner for it.

## 6. Decisions I made that you may want to change

- **Door latch:** doors stay open once opened (can't be re-locked or crush the robot).
- **Room 4 fairness:** the core sits behind a short *timed* strip, so it can be crossed with zero damage by timing it. A permanently live strip would make some damage unavoidable.
- **Damage/heal are fractions of max health** (I couldn't read the prefab's max health): electric 8%, arrow 12%, drain 0.3–0.5%/s per room, core +50%, charger +45% total. Tune on the components / `PolarityRoomLibrary`.
- **Danger mode is per room** (3 min since that room attempt began) and scales hazard damage only, not the battery drain.
- **Rooms are code-defined maps, not prefabs.** I can't author prefabs without Unity, and map-as-text let me check solvability. Art is procedural (no art files).
- **Controls** chosen to avoid the existing keys: Z/LMB pulse, X/RMB polarity, Backspace restart.
- **Single player enforced** at room start (`CoopRules.SinglePlayerMode`), so a leftover Player 2 can't take damage or score.

## 7. Files

**Created:** 17 scripts (+ a `.meta` for each) in `Assets/Scripts/Polarity/` (including `PolarityTileSet`), 6 Tile assets, `Resources/PolarityTileSet.asset`, 5 thumbnails in `Stages/Thumbnails/` (with metas), `Assets/Editor/PolarityRoomBuilder.cs`, `tools/remap_script_guids.py`, `tools/room_sim/*`, `tools/scene_edit/*` (the asset / scene generators and checker used for §2b and §2c), `tools/compile_check/UnityStubs.cs`, `tools/LogicTest.cs.txt`, this report.
**Modified:** the 5 scripts in §2, the 3 scenes and 2 prefabs in §2b, `Resources/StageCatalog.asset` (five rooms).   **Removed:** nothing from disk (inside scenes: the PVP arena marker and the old baked menu canvases, see §2b).

## 8. Remaining issues / not done

- **Nothing was run in Unity.** Expect first-run friction (see §9 "Not verified").
- Sorting layer ids (robot layer `-1869315837`, wall layer `714069359`) come from your scene and the PF Player prefab; if the `PF Player (1) Variant` overrides its sorting layer, set `itemLayerId` on `PolarityTileSet.asset` to match.
- Room positions (x=400+60n, y=400) are far from the old dungeon; if the camera has bounds, rooms may sit outside them.
- The player prefab variants had missing-script references in the archive. They are repaired in the delivered prefabs/scene; if you keep your own copies, the robot can't move until that is fixed.
- `Crawler` scene is not in the archive; the menu no longer needs it.
- PvP/co-op code remains in the project, unreachable from menus (see §2).
- Rank tiers for the new rooms come from the existing `RankSettings`; I did not tune them.
- Chasing-foe spawner not connected (§5). No audio added.

## 9. Testing report

**Verified (and how)**

| What | How | Result |
|---|---|---|
| New scripts compile | `mcs` against stand-in Unity/project stubs, both the Unity-6 and the older-API branch | Clean. *Caveat: stubs are mine, written from the real project signatures I read plus Unity APIs from memory; real Unity may still object.* |
| Patched existing files + editor tool | `mcs --parse` (syntax only) | OK. **Not type-checked** (they depend on large parts of the project). |
| Logic | 16 checks run under mono: five distinct room ids, old stage/PVP ids are "unavailable", crate counts, run totals accumulate across rooms, restart takes cores back out, fresh run zeroes | All pass |
| Maps | script: one start, plate/crate counts, door, core, hatch, sealed borders; robot reachability with hazards forbidden | Room 2: core and hatch reachable, plate **not** reachable by the robot (crate must cross the electric floor). Room 4: only the timed strip stands between the robot and the core; the live lane is never needed. All maps in the C# library are identical to the ones simulated. |
| Puzzle solvability | headless simulation of the pulse model (velocity-steering force, damping, wall sliding; bevels treated as full walls = harder) searching over robot positions and polarities | Shortest solution found: R1 2 pulses, R2 2, **R3 5** (no 1–4 pulse shortcut past the pillar), R4 5, R5 4 per crate. |
| Room 5 independence | replay: moving crate A, where does B go, and vice versa | B is nudged once (stays in the left chamber), B's 4 pulses never move A off its plate. |
| GUID repair tool | applied to a throwaway copy | Only script-guid lines changed; second pass finds nothing. |
| Edited scenes: YAML | every document of the original and the edited scenes/prefabs parsed with a real YAML parser | All parse. |
| Painted tilemaps | the generated Floor / Walls Tilemap documents compared with the dungeon's own Wall tilemap | Same fields in the same order; every tile index valid; reference counts add up; painted cells lie inside the declared bounds; YAML parses. |
| Asset references | every `guid:` in the edited scenes, the catalog and the tile set looked up against every `.meta` in your project plus the delivery | All resolve, except the URP sprite material `a97c1056…` (a package asset the dungeon's own tilemaps use 19 times already). |
| Editor tool | runtime scripts + `PolarityRoomBuilder` compiled together against editor / tilemap stand-ins | Clean (still my stand-ins, not Unity). |
| Edited scenes: structure | script checks: every parent/child pair agrees, every GameObject lists only components that exist and belong to it, `SceneRoots` is complete, no reference points at a deleted object | Edited scenes are no worse than the originals (the two oddities the checker reports in `Puzzle.unity`, a child with father 0 and a component with no GameObject, are in your original file too). Line diff of `Puzzle.unity` against the original shows only the intended removals and additions. |

*Simulation caveats: it is my model, not Box2D; it ignores the robot's own collider; the robot stands on tile centres; crate positions are quantised to 0.25. Parameters (radius 6.5, speed 12, damping 3.5, 0.55 s) are what the rooms were checked against, so change them and re-run `tools/room_sim/sim.py`.*

**Not verified – needs you to run it in Unity**

**The scenes were edited as text and never opened in Unity**, so that Unity loads them without complaint (including the five painted Grids), that the tiles actually render at one world unit per tile, that the floor sits below and the walls above the robot, that the lighting matches the dungeon's, that the Grid-shaped tile colliders merge into one wall collider and the bevel sprite masks show the wall art, that the thumbnails import as sprites and appear on the Level Select cards, that the five rooms show up in the Hierarchy and Stage Select, and that the menu bakes on open are all untested. Everything that is runtime behaviour: that it compiles in your Unity version; real physics feel (crates wedging, robot–crate collisions, overshoot); that the robot's colliders and sorting look right with the generated sprites; pulse input with your input-handling setting; plates/doors/cores/hatch/charger in play; electric and arrow damage and the 1 s invulnerability; health drain pacing and whether a room is beatable before the robot runs out; Hard-mode danger mode and the red tint; `LevelResults` showing and saving ranks for the new rooms; scene reload between rooms and the final run summary; Lights Out → Retry rebuilding the room; the camera framing the far-off rooms; the menus (new main page, Options, Credits, Quit, Stage Select tags and difficulty button, PLAY → Room 1); that no PVP page or button appears. **I have not claimed any room "works" in the game, only that its geometry and force model are solvable in my simulation.**

Suggested first test: Build Rooms → Play from `Puzzle.unity` (starts Room 1) → press **Z** near the crate; then try each room in Stage Select on Easy.
