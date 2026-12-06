# Tile Palette - Polarity Shift (reorganised)

Everything from your old zip is still here, only moved and titled. **No asset got a new GUID**, so the tile references in your scenes keep working.

## Install, in this order
1. Close Unity (or at least do this before it reimports). **Delete your old Tile_Palette folder**, because the files moved and Unity would otherwise see every asset twice (duplicate GUID warnings).
2. Unzip this into the same place.
3. Copy the new `Puzzle.unity` over your old one (it keeps your scene's own .meta, so nothing that points at the scene changes).
4. Let Unity compile `07_Room_Scripts` (three small scripts, see below). You can move them to your Scripts folder if you like.

## What is where
| Folder | What it holds |
|---|---|
| `01_Palettes` | Tile Palette prefabs. **`Polarity Shift Rooms`** is new: every tile the five rooms use, in rows (ground, middle, foreground, walls, hazards, healing, lights and decor). `Title Maker` and `Bigger Sprities` are yours, untouched. |
| `02_Tiles_Ready_To_Paint` | Every tile asset, sorted by job: `Levels_3D/L0_Background_Ground`, `L1_Middleground`, `L2_Foreground`, `Walls`, `Floors_And_Panels`, `Hazards_Fire_Lava`, `Hazards_Water`, `Hazards_Electric`, `Hazards_Spikes`, `Healing`, `Torches_Lights`, `Decor_Props`, `Pickups`, `Polarity_Shift_Core_Room`. |
| `03_Art_Sheets` | The source art (Sci-Fi sheet, SpritePilot strips, dungeon sheet, bricks and banners, Caiso, SignalLab) and `Polarity_Shift_New_Animated_Strips` (the electric floor, heal pad and fountain art made for this). |
| `04_Props_And_Lights` | Karsiori lanterns, Idylwild campfires. |
| `05_Earlier_Project_Palettes` | Project A, B, C and the now-empty Project D folder. |
| `06_Loose_Tiles_Unsorted` | The four loose arctic / violet tiles that were at the top level. |
| `07_Room_Scripts` | `PsDrone`, `PsCellToggler`, `PsPulseVent` (+ .meta). |

## The three levels (your fake 3D)
- **L0 Background** = ground, Unity layer 20. **L1 Middleground** = raised, layer 21. **L2 Foreground** = highest, layer 22. Same tiles, layers and tilemap names as the main Grid, so DepthEdgeShadows, FakeDepthShadows and the jump / fall system treat the rooms like the main map.
- You climb one level by **jumping** at an edge, and **drop** by walking off.
- FloorManager reads hazard tiles on **every** tilemap and ignores levels, so a bridge never has a hazard tile under it (hazards sit only beside it).

## Tile names the game scripts look for (do not rename these)
| Tile | Name must contain | Read by | Effect |
|---|---|---|---|
| Lava Fire Hazard | `lava` | FloorManager | heats Player 1 (2.5 s to die in your scene) |
| Water Hazard | `water` | FloorManager | slows and hurts (see Water Hurts below) |
| Electric Floor | `electric` | FloorManager | 5 damage per tick, all players |
| Spike Trap Hazard | `spike` | FloorManager | spike frames |
| Heal Tile | exactly `Heal Tile` | FloorController | +10 HP every second while you stand on it (and it pauses the battery tick) |
| Healing Fountain | exactly `Healing Fountain` | FloorController | heals to full, once; the used look is `Fountain Basin Dry` |

## The five rooms
The old room is kept as the puzzle core (same cells, same walls, same spawn) apart from a 2-cell doorway cut in one wall and heal pads added in its corners. Each room now has a big side hall wrapped around it, joined by a doorway with a raised sill (you jump up in, drop back out).

| Room | Side hall | Walkable floor cells (old room -> now) | What is in it | Gimmicks | Heal pad cells / fountain |
|---|---|---|---|---|---|
| 1. Intake Bay | The Flooded Dock (40 x 23 cells) | 65 -> 987 | water channel, stepping stones, raised bridge, 2 terraces + Foreground lookout | patrol drones x2, crumbling lookout steps | 25 / 0 |
| 2. Cable Run | The Live Cable Gallery (46 x 21 cells) | 53 -> 1021 | 4 electric cable lanes that switch on and off, overhead catwalk, Foreground booth | switching lanes, crumbling planks x2 groups, shock vents x2, drone | 28 / 1 |
| 3. Pillar Hall | The Furnace Gallery (49 x 28 cells) | 189 -> 1497 | lava lake, Middleground ring, Foreground gantry, real pit (void) with a plank bridge | flame vents x4, crumbling chasm planks, drone | 28 / 1 |
| 4. Live Wire Junction | The Junction Walkways (47 x 26 cells) | 229 -> 683 | plus-shaped walkway over a bottomless pit, hub, east dock, north platform | rail drones x4, switching hub floor, shock vents x3 | 34 / 1 |
| 5. Reactor Core | The Reactor Vault (49 x 31 cells) | 193 -> 1714 | water moat, deck with lava corners, Foreground core, 4 bridges | switching plates x2, flame vents x2, crumbling east bridge, drones x2 | 38 / 1 |

Each room also has 4 to 6 `TopDownLightRay` lights (see the `Lights` object under each stage), and every gimmick object sits under `Gimmicks`.

### The three scripts
- **PsDrone** - a drone that patrols a path and hurts on touch (difficulty scaled, jumping clears it).
- **PsCellToggler** - tiles that change. *Crumble*: a tile cracks while you stand on it, falls, and returns. *Cycle*: ON, then OFF, then a harmless warning tile, then ON (the electric lanes).
- **PsPulseVent** - a `TrapBase` trap: wait, warning glow, burst. Orange = flame vent, cyan = shock node.

## Can Hard be beaten with the battery tick?
Numbers use what your scene has now: 100 HP, battery tick 1 HP per 1 s at Easy speed, so **Hard ticks 2.5x faster = 2.5 HP/s, 100 HP lasts 40 s**. Walking speed is 3 cells/s. A heal pad gives +10 HP/s and holds the tick off for 5 s after each heal, so 4 seconds on a pad is about +40 HP plus the saved drain.

| Room | Spawn to far end of old room | Worst spot in old room to a heal pad | Hard battery drain for that walk |
|---|---|---|---|
| Intake Bay | 14 cells, about 5 s | 17 cells, about 6 s | about 12 HP out, 14 HP to the nearest pad |
| Cable Run | 11 cells, about 4 s | 14 cells, about 5 s | about 9 HP out, 12 HP to the nearest pad |
| Pillar Hall | 24 cells, about 8 s | 23 cells, about 8 s | about 20 HP out, 19 HP to the nearest pad |
| Live Wire Junction | 27 cells, about 9 s | 26 cells, about 9 s | about 22 HP out, 22 HP to the nearest pad |
| Reactor Core | 24 cells, about 8 s | 32 cells, about 11 s | about 20 HP out, 27 HP to the nearest pad |

Every old room now has pads in its corners (one pad in the two short rooms, two in the three long rooms), and the side hall has more. If PolarityRoom sets its own drain (HealthDrain.Configure) these numbers change, so check that first.

## Renamed tiles (old name  ->  new path)
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_0.asset`  ->  `02_Tiles_Ready_To_Paint/Levels_3D/L0_Background_Ground/L0 Ground Gray Block.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_3.asset`  ->  `02_Tiles_Ready_To_Paint/Levels_3D/L0_Background_Ground/L0 Ground Dark Block.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_12.asset`  ->  `02_Tiles_Ready_To_Paint/Levels_3D/L0_Background_Ground/L0 Ground Hazard Stripe.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_2.asset`  ->  `02_Tiles_Ready_To_Paint/Levels_3D/L1_Middleground/L1 Middle Navy Block.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_1.asset`  ->  `02_Tiles_Ready_To_Paint/Levels_3D/L1_Middleground/L1 Middle Navy Block Alt.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_8.asset`  ->  `02_Tiles_Ready_To_Paint/Levels_3D/L2_Foreground/L2 Foreground Light Block.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_9.asset`  ->  `02_Tiles_Ready_To_Paint/Levels_3D/L2_Foreground/L2 Foreground Light Block Alt.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_4.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Blue Block A.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_5.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Blue Block B.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_6.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Green Block A.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_7.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Green Block B.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_10.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Rust Block A.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_11.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Rust Block B.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_14.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Vent Gray.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_20.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Gray Plate.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_24.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Panel Dark Plate.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_29.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Floor Blue Plate A.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_30.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Floor Blue Plate B.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_31.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Floor Blue Plate C.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_33.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Floor White Plate A.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_34.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Floor White Plate B.asset`
- `Pixel_Sci-Fi_Tileset_v1.0/spritesheet_35.asset`  ->  `02_Tiles_Ready_To_Paint/Floors_And_Panels/Floor White Plate C.asset`
- `DeadlyEssence01/Background Builder.asset`  ->  `02_Tiles_Ready_To_Paint/Walls/Wall Brick Dark (Background Builder).asset`
- `Project D/Polarity Shift/PS_Floor_A.asset`  ->  `02_Tiles_Ready_To_Paint/Polarity_Shift_Core_Room/PS_Floor_A.asset`
- `Project D/Polarity Shift/PS_Floor_B.asset`  ->  `02_Tiles_Ready_To_Paint/Polarity_Shift_Core_Room/PS_Floor_B.asset`
- `Project D/Polarity Shift/PS_Floor_C.asset`  ->  `02_Tiles_Ready_To_Paint/Polarity_Shift_Core_Room/PS_Floor_C.asset`
- `Project D/Polarity Shift/PS_Wall_A.asset`  ->  `02_Tiles_Ready_To_Paint/Polarity_Shift_Core_Room/PS_Wall_A.asset`
- `Project D/Polarity Shift/PS_Wall_B.asset`  ->  `02_Tiles_Ready_To_Paint/Polarity_Shift_Core_Room/PS_Wall_B.asset`
- `Project D/Polarity Shift/PS_Wall_Edge.asset`  ->  `02_Tiles_Ready_To_Paint/Polarity_Shift_Core_Room/PS_Wall_Edge.asset`
- `SpritePilot.com/Animations/Water.asset`  ->  `02_Tiles_Ready_To_Paint/Hazards_Water/Water Hazard.asset`
- `SpritePilot.com/Animations/Lava Effect.asset`  ->  `02_Tiles_Ready_To_Paint/Hazards_Fire_Lava/Lava Fire Hazard.asset`
- `SpritePilot.com/Animations/Traps.asset`  ->  `02_Tiles_Ready_To_Paint/Hazards_Spikes/Spike Trap Hazard.asset`
- `SpritePilot.com/Animations/Gem.asset`  ->  `02_Tiles_Ready_To_Paint/Pickups/Gem Pickup.asset`

## Scene changes outside the rooms
- FloorManager `Water Hurts` is now Player 1 and 2 (it was Player 2 only), otherwise water does nothing to a one-player room.
- FloorController `Used Fountain Sprite` points at the dry basin.
- FakeDepthShadows: `Floor` and `Traps` count as height 0, and electric / heal / fountain / torch / decor tiles are skipped, so pads and hazards do not cast raised-block shadows.
- Each stage's description got one extra sentence about its side hall.
- Not touched: StageDefinition, PolarityRoom, the player, the main Grid, TopDownLevelWorld.

## Not checked (be aware)
- I could not open Unity. The scene was written by script and checked by parsing every document, resolving every reference, comparing the hierarchy and tile arrays, and drawing each room back from the saved file (see `Puzzle_Room_Previews.png`). The three scripts were compiled against your real `TrapBase.cs` and `TrapCommon.cs` with stand-in Unity types, not inside Unity.
- `PolarityRoom.cs` was not in the files. The old core is untouched so it should still line up, but if the crate, plate or door land in the wrong place, send it.
- `TopDownLevelWorld`, `PlayerFallCheck` and `FloorController` source were not in the files either, so how a crumbled bridge and the void pits behave (drop one level vs. fall off the stage) needs a play test.
- The uploaded `FloorManager.cs` has no electric code, but your scene's FloorManager has the `electricName` field, so I assumed your project's version handles it.
- The scene already had two FloorManager / FloorController pairs before I started: one on root objects named `FloorManager` and `FloorController`, and one added to the `Player 1` object. I only changed `Water Hurts` on the root FloorManager. If both pairs really run, hazards and heal pads apply twice, which changes the Hard numbers above, so check whether you meant to keep both.
- Stage thumbnails still show the old room shapes.
