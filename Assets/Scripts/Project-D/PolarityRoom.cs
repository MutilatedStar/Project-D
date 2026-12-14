using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Ilumisoft.HealthSystem;

/// <summary>
/// ONE POLARITY SHIFT ROOM. Put it on the same object as that room's StageDefinition (the Polarity Shift > Build Rooms tool does this for all five).
/// The stage system stays in charge of the room list, the stage-select cards, the spawn point and the saved ranks; this adds what a room needs to PLAY:
///
///   BUILD     When the scene opens, ONLY the room that was picked (StageSelection) builds itself: from its map (PolarityRoomLibrary) the crates and arrow traps
///             (a room with no painted Grid also gets the map's charger, electric floor and bevelled wall corners), and from its Stage Definition the exit hatch, the pressure plate doors (with their plates) and the energy cores,
///             all drawn with the Tile Palette sprites (PolarityTileSet).
///             The FLOOR AND WALLS are painted Tilemaps in the scene (a "Grid" child of the room object, with "Floor" and "Walls" tilemaps, made from the Tile Palette).
///             A painted room also paints its own electric floor and healing tiles, so the map's E, e, S and bevels are NOT built on top of it.
///             At start the walls are merged into one smooth composite collider so crates never snag on tile seams.
///             If a room has no painted Grid, it draws its own floor and walls from the same map instead, so it still works.
///             The other rooms stay empty.
///   WIRE      It gives the robot the magnetic pulse and the battery drain (HealthDrain), opens the HUD, and switches the old chasing-foe spawner OFF
///             (Polarity Shift has no chasing enemies; hazards are fixed).
///   RESTART   Backspace, or Retry on the Lights Out screen: the whole room is destroyed and rebuilt from the map and the Stage Definition, so crates are home, the plate and door
///             are reset, every core is back, arrows in flight are gone and nothing can be left over. Health and position reset; this attempt's score and cores are taken back.
///   FINISH    The exit hatch calls CompleteRoom: completion points, then the EXISTING LevelResults screen (rank + saved best), then the next room (a scene reload
///             with the next stage picked, so every room starts from a clean scene) or, after Reactor Core, the run summary.
///   HARD      After three minutes in a room on Hard, danger mode switches on (DifficultyRules.SetDanger): hazard damage goes to 4x and the robot turns red.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Stages/Polarity Room")]
public class PolarityRoom : MonoBehaviour
{
    public static readonly List<PolarityRoom> All = new List<PolarityRoom>();

    /// <summary>The room being played right now (null if none built).</summary>
    public static PolarityRoom Current { get; private set; }

    [SerializeField, Range(1, 5)] private int roomNumber = 1;

    public int RoomNumber { get { return roomNumber; } }
    public string RoomName { get { return layout != null ? layout.Name : name; } }
    public string Objective { get { return layout != null ? layout.Objective : ""; } }
    public StageDefinition Stage { get { return stage; } }

    /// <summary>Energy cores in this room.</summary>
    public int CoreCount { get; private set; }

    /// <summary>Cores the hatch needs: all of them on Normal and Hard, none on Easy.</summary>
    public int RequiredCores { get { return DifficultyRules.CoresRequired ? CoreCount : 0; } }

    public bool Completing { get; private set; }

    /// <summary>Where the robot starts, in world space.</summary>
    public Vector2 StartWorld { get; private set; }

    private StageDefinition stage;
    private PolarityRoomLayout layout;
    private GameObject contents;
    private HealthDrain drain;
    private string[] rows;
    private int gridW, gridH;
    private Transform paintedGrid;   // the room's painted Tilemaps ("Grid" child), if the scene has them
    private static bool warnedNoMaterial;
    private bool wasLightsOut;
    private bool dangerShown;
    private int scoreAtStart;

    // ------------------------------------------------------------ lifecycle

    private void Awake()
    {
        stage = GetComponent<StageDefinition>();
        layout = PolarityRoomLibrary.Get(roomNumber);
        if (!All.Contains(this)) All.Add(this);
    }

    private void OnDestroy()
    {
        All.Remove(this);
        if (Current == this) Current = null;
    }

    private IEnumerator Start()
    {
        if (!IsSelected()) yield break;

        PolarityOptions.Apply();
        Current = this;

        // Single player: only Player 1 takes damage, earns score and counts towards winning or losing (a leftover Player 2 object, if the scene has one, is ignored).
        CoopRules.SinglePlayerMode = true;
        CoopRules.SinglePlayerTarget = 1;
        if (!PolarityRun.ContinuingRun) PolarityRun.ResetRun();
        PolarityRun.ContinuingRun = false;

        SilenceChasingFoes();
        Build();

        // The robot appears a moment after the scene opens (StageLauncher also waits for it).
        float waited = 0f;
        while (PolarityPlayer.Current == null && waited < 3f)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        AttachPlayerSystems();
        PolarityRun.BeginRoom();
        scoreAtStart = CoopScore.Earned(1);
        PolarityHud.EnsureExists();

        // StageLauncher puts the robot on the stage's spawn point when a stage was picked. With nothing picked (Play pressed in the scene) it does not, so do it here.
        if (!StageSelection.HasSelection) MovePlayerToStart(PolarityPlayer.Current);
    }

    private bool IsSelected()
    {
        if (StageSelection.HasSelection) return stage != null && stage.Id == StageSelection.StageId;

        PolarityRoom first = null;
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] != null && (first == null || All[i].roomNumber < first.roomNumber)) first = All[i];
        }
        return first == this;
    }

    private void Update()
    {
        if (Current != this) return;

        // Retry on the Lights Out screen puts the robot back by itself; the room has to be put back too.
        bool lightsOut = LightsOutScreen.IsActive;
        if (wasLightsOut && !lightsOut && !Completing) RestartRoom();
        wasLightsOut = lightsOut;

        if (Completing) return;

        CoopHealth player = PolarityPlayer.Current;
        if (player != null && player.IsAlive && !PolarityInput.Blocked && PolarityInput.RestartPressed()) RestartRoom();

        // Hard: danger mode after three minutes in the room.
        if (DifficultyRules.Active == FoeController.Difficulty.Hard && !DifficultyRules.DangerMode && PolarityRun.RoomSeconds >= DifficultyRules.DangerDelaySeconds)
        {
            DifficultyRules.SetDanger(true);
            PolarityHud.Toast("DANGER MODE - 4x DAMAGE");
        }

        bool danger = DifficultyRules.DangerMode;
        if (danger != dangerShown)
        {
            dangerShown = danger;
            PolarityDangerTint.Apply(player, danger);
        }
    }

    // ------------------------------------------------------------ robot and foes

    private void SilenceChasingFoes()
    {
        FoeSpawner spawner = PolarityFind.First<FoeSpawner>();
        if (spawner == null) return;
        spawner.ClearFoes();
        spawner.enabled = false;
    }

    private void AttachPlayerSystems()
    {
        CoopHealth player = PolarityPlayer.Current;
        if (player == null)
        {
            Debug.LogWarning("PolarityRoom: no player was found in the scene, so the magnetic pulse and the battery drain were not added.", this);
            return;
        }

        if (player.GetComponent<MagneticPulse>() == null) player.gameObject.AddComponent<MagneticPulse>();

        drain = player.GetComponent<HealthDrain>();
        if (drain == null) drain = player.gameObject.AddComponent<HealthDrain>();
        drain.Configure(Mathf.Max(player.MaxHealth, 1f) * layout.DrainFractionPerSecond, 1f, 3f);
        drain.DrainEnabled = true;
    }

    private void MovePlayerToStart(CoopHealth player)
    {
        if (player == null) return;

        Vector3 spot = new Vector3(StartWorld.x, StartWorld.y, player.transform.position.z);
        Rigidbody2D body = player.GetComponent<Rigidbody2D>();
        if (body == null) body = player.GetComponentInParent<Rigidbody2D>();
        if (body != null)
        {
            body.position = spot;
            PolarityPhysics.SetVelocity(body, Vector2.zero);
        }
        player.transform.position = spot;

        Physics2D.SyncTransforms();
        if (SplitScreenCamera.Current != null) SplitScreenCamera.Current.SnapToPlayers();
    }

    // ------------------------------------------------------------ restart / finish

    /// <summary>Puts the whole room back to how it started (see the class comment).</summary>
    public void RestartRoom()
    {
        if (Completing || Current != this) return;

        PolarityRun.AbandonAttempt();
        int earned = CoopScore.Earned(1) - scoreAtStart;
        if (earned != 0) CoopScore.Add(-earned, 1);

        Build();
        LevelResults.NotifyCollectablesReset();   // every core is back: nothing is collected and the room's cores are counted again

        GameReset.RestorePlayerHealth();
        MovePlayerToStart(PolarityPlayer.Current);
        PolarityRun.BeginRoom();
        dangerShown = false;
        PolarityDangerTint.Apply(null, false);
        if (drain != null) StartCoroutine(RestartDrain());
    }

    private IEnumerator RestartDrain()
    {
        drain.DrainEnabled = false;
        yield return null;
        if (drain != null) drain.DrainEnabled = true;
    }

    /// <summary>Called by the exit hatch.</summary>
    public void CompleteRoom()
    {
        if (Completing || Current != this) return;
        Completing = true;

        CoopHealth player = PolarityPlayer.Current;
        int number = player != null ? player.PlayerNumber : 1;
        CoopScore.Add(Mathf.RoundToInt(layout.CompletionPoints * DifficultyRules.ScoreScale), number);
        PolarityRun.CompleteRoom(CoopScore.Earned(number));
        if (drain != null) drain.DrainEnabled = false;

        // The existing results screen (rank, best score, saved record) takes over; it calls Advance when the player carries on.
        Action proceed = Advance;
        if (!LevelResults.Complete(proceed)) proceed();
    }

    private void Advance()
    {
        PolarityRoom next = FindRoom(roomNumber + 1);
        if (next != null && next.stage != null)
        {
            StageSelection.Select(next.stage.Id, StageMode.Puzzle);
            PolarityRun.ContinuingRun = true;
            Time.timeScale = 1f;
            StageUi.FadeAndLoad(this, SceneManager.GetActiveScene().name);
            return;
        }

        PolarityRunSummary.Show(this);
    }

    private static PolarityRoom FindRoom(int number)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] != null && All[i].roomNumber == number) return All[i];
        }
        return null;
    }

    // ------------------------------------------------------------ building the room from its map

    private static bool IsSolidChar(char c)
    {
        return c == '#' || c == '>' || c == '<' || c == '^' || c == 'v' || (c >= '1' && c <= '4');
    }

    private char At(int x, int y)
    {
        if (y < 0 || y >= gridH || x < 0) return '#';
        string r = rows[y];
        return x < r.Length ? r[x] : '#';
    }

    private Vector2 Cell(int x, int y)
    {
        Vector2 origin = transform.position;
        return origin + new Vector2(x + 0.5f, -(y + 0.5f));
    }

    private bool Exposed(int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                if (!IsSolidChar(At(x + dx, y + dy))) return true;
            }
        }
        return false;
    }

    private void Teardown()
    {
        if (contents == null) return;
        contents.SetActive(false);   // switches every crate off NOW (they leave MagneticCrate.All), the destroy follows at the end of the frame
        Destroy(contents);
        contents = null;
    }

    private void Build()
    {
        Teardown();

        layout = PolarityRoomLibrary.Get(roomNumber);
        rows = layout.Rows;
        gridH = rows.Length;
        gridW = 0;
        for (int i = 0; i < rows.Length; i++) gridW = Mathf.Max(gridW, rows[i].Length);

        paintedGrid = transform.Find("Grid");
        PreparePaintedGrid();
        bool painted = paintedGrid != null;

        contents = new GameObject("Room Contents");
        contents.transform.SetParent(transform, false);
        Transform root = contents.transform;
        CoreCount = 0;

        Vector2 centre = Cell(0, 0) + new Vector2(gridW * 0.5f - 0.5f, -(gridH * 0.5f - 0.5f));
        PolarityArt.Make(root, "Backdrop", PolarityArt.Square, PolarityColors.Backdrop, PolarityArt.OrderBackdrop, centre, new Vector2(gridW + 60f, gridH + 60f));

        // Walls: one static body with a composite collider that merges every wall tile.
        GameObject wallRoot = new GameObject("Walls");
        wallRoot.transform.SetParent(root, false);
        Rigidbody2D wallBody = wallRoot.AddComponent<Rigidbody2D>();
        wallBody.bodyType = RigidbodyType2D.Static;
        CompositeCollider2D composite = wallRoot.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;

        // Where the robot starts (a restart puts it back here): the stage's Player 1 spawn marker.
        if (stage != null) StartWorld = (Vector2)stage.SpawnFor(1);
        else StartWorld = Cell(1, 1);

        for (int y = 0; y < gridH; y++)
        {
            for (int x = 0; x < gridW; x++)
            {
                char c = At(x, y);
                Vector2 pos = Cell(x, y);

                if (c == ' ') continue;

                bool bevel = c >= '1' && c <= '4';

                if (IsSolidChar(c))
                {
                    if (!Exposed(x, y)) continue;
                    // painted rooms: the Walls tilemap already draws and collides every wall tile. The map's bevelled corners belong to the old outline, so they are left out too.
                    if (!painted) BuildWall(wallRoot.transform, c, x, y, pos);
                    if (bevel && !painted) BuildFloor(root, x, y, pos);
                    if (c == '>' || c == '<' || c == '^' || c == 'v') BuildArrowTrap(root, c, pos);
                    continue;
                }

                if (c != 'E' && c != 'e' && !painted) BuildFloor(root, x, y, pos);

                switch (c)
                {
                    case 'C': BuildCrate(root, pos); break;
                    // Never on a painted room: these draw below the painted ground, so they would be invisible and still work (damage from nothing).
                    case 'S': if (!painted) Spawn<ChargingStation>(root, "Charging Station", pos); break;
                    case 'E': if (!painted) Spawn<ElectricFloor>(root, "Electric Floor", pos).Setup(false); break;
                    case 'e': if (!painted) Spawn<ElectricFloor>(root, "Electric Floor (timed)", pos).Setup(true); break;
                }
            }
        }

        BuildFromStage(root);
        composite.GenerateGeometry();
    }

    // The exit hatch, the pressure plate doors and the energy cores all come from this room's Stage Definition. Their markers are children of the stage object
    // (not of the room contents), so a restart just reads the same markers again and builds everything fresh.
    private void BuildFromStage(Transform root)
    {
        if (stage == null)
        {
            Debug.LogWarning("PolarityRoom: '" + name + "' has no Stage Definition, so its exit hatch, doors and energy cores were not built.", this);
            return;
        }

        if (stage.exitHatch != null)
        {
            Spawn<ExitHatch>(root, "Exit Hatch", stage.exitHatch.position).Setup(this, stage.exitHatchRadius);
        }
        else
        {
            Debug.LogWarning("PolarityRoom: '" + name + "' has no exit hatch, so the room can't be finished. Press 'Add Exit Hatch' on its Stage Definition.", this);
        }

        // A plate marker listed by two doors still makes just one plate.
        Dictionary<Transform, PressurePlate> madePlates = new Dictionary<Transform, PressurePlate>();
        for (int d = 0; d < stage.doors.Count; d++)
        {
            StageDoor def = stage.doors[d];
            if (def == null) continue;

            BarrierDoor door = null;
            for (int b = 0; b < def.doorBlocks.Count; b++)
            {
                Transform block = def.doorBlocks[b];
                if (block == null) continue;
                if (door == null) door = Spawn<BarrierDoor>(root, "Barrier Door", block.position);
                door.AddCell(block.position);
            }

            List<PressurePlate> doorPlates = new List<PressurePlate>();
            for (int p = 0; p < def.plates.Count; p++)
            {
                Transform marker = def.plates[p];
                if (marker == null) continue;

                PressurePlate plate;
                if (!madePlates.TryGetValue(marker, out plate))
                {
                    plate = BuildPlate(root, marker.position);
                    madePlates.Add(marker, plate);
                }
                doorPlates.Add(plate);
            }

            if (door == null)
            {
                if (doorPlates.Count > 0) Debug.LogWarning("PolarityRoom: '" + def.label + "' in '" + name + "' has plates but no door block, so it was left out.", this);
                continue;
            }
            if (doorPlates.Count == 0) Debug.LogWarning("PolarityRoom: '" + def.label + "' in '" + name + "' has no plate, so it can never open.", this);

            door.Setup(doorPlates, def.latchOpen);
        }

        for (int c = 0; c < stage.cores.Count; c++)
        {
            Transform marker = stage.cores[c];
            if (marker == null) continue;
            Spawn<EnergyCore>(root, "Energy Core", marker.position);
            CoreCount++;
        }
    }

    private static T Spawn<T>(Transform parent, string objectName, Vector2 pos) where T : Component
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(pos.x, pos.y, 0f);
        return go.AddComponent<T>();
    }

    private PressurePlate BuildPlate(Transform root, Vector2 pos)
    {
        return Spawn<PressurePlate>(root, "Pressure Plate", pos);
    }

    // Palette floor: mostly the plain dark panel, with the two shaded panels now and then (the same pick the painted Floor tilemap uses).
    private static Sprite FloorSprite(PolarityTileSet t, int x, int y)
    {
        int h = (x * 7 + y * 13) & 7;
        if (h == 0 && t.floorB != null) return t.floorB;
        if (h == 1 && t.floorC != null) return t.floorC;
        return t.floorA;
    }

    private void BuildFloor(Transform root, int x, int y, Vector2 pos)
    {
        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.floorA != null)
        {
            PolarityArt.Make(root, "Floor", FloorSprite(t, x, y), Color.white, PolarityArt.OrderFloor, pos, Vector2.one);
            return;
        }
        Color c = ((x + y) & 1) == 0 ? PolarityColors.FloorA : PolarityColors.FloorB;
        PolarityArt.Make(root, "Floor", PolarityArt.Square, c, PolarityArt.OrderFloor, pos, new Vector2(0.98f, 0.98f));
    }

    // The room's painted Tilemaps: take the sprite material from the Floor tilemap (so room objects are lit like it), and merge the Walls tilemap's
    // colliders into one composite so a crate sliding along a wall never catches on a seam between two tiles.
    private void PreparePaintedGrid()
    {
        if (paintedGrid == null) return;

        // The painted tilemaps are drawn with the material named on PolarityTileSet (MT Tileset). The scene file already says so; this makes sure of it at start,
        // so a room can never fall back to the URP lit sprite material (pink in this project).
        Material forced = PolarityArt.Tiles != null ? PolarityArt.Tiles.spriteMaterial : null;
        if (forced == null && !warnedNoMaterial)
        {
            warnedNoMaterial = true;
            Debug.LogWarning("PolarityTileSet has no Sprite Material assigned. If the rooms look pink, assign Material/MT Tileset to Assets/Resources/PolarityTileSet.asset.", this);
        }

        Transform floor = paintedGrid.Find("Floor");
        if (floor != null)
        {
            TilemapRenderer fr = floor.GetComponent<TilemapRenderer>();
            if (fr != null)
            {
                if (forced != null) fr.sharedMaterial = forced;
                else if (fr.sharedMaterial != null) PolarityArt.SharedMaterial = fr.sharedMaterial;
            }
        }

        Transform walls = paintedGrid.Find("Walls");
        if (walls == null) return;
        TilemapRenderer wr = walls.GetComponent<TilemapRenderer>();
        if (wr != null && forced != null) wr.sharedMaterial = forced;
        TilemapCollider2D tc = walls.GetComponent<TilemapCollider2D>();
        if (tc == null || walls.GetComponent<CompositeCollider2D>() != null) return;

        Rigidbody2D body = walls.GetComponent<Rigidbody2D>();
        if (body == null) body = walls.gameObject.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Static;
        PolarityPhysics.UseInComposite(tc);
        CompositeCollider2D composite = walls.gameObject.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;
    }

    private void BuildWall(Transform wallRoot, char c, int x, int y, Vector2 pos)
    {
        GameObject tile = new GameObject("Wall");
        tile.transform.SetParent(wallRoot, false);
        tile.transform.position = new Vector3(pos.x, pos.y, 0f);

        PolarityTileSet t = PolarityArt.Tiles;
        bool palette = t != null && t.wallA != null;

        if (c >= '1' && c <= '4')
        {
            int corner = c - '1';   // 0 = top-left solid ... 3 = bottom-right solid
            PolygonCollider2D poly = tile.AddComponent<PolygonCollider2D>();
            poly.points = PolarityArt.TrianglePoints(corner);
            PolarityPhysics.UseInComposite(poly);

            // A triangle in the wall tile's colour (a sprite mask can't be used: the project's sprite shader sets its own stencil and would ignore the mask).
            Color bevelColor = palette ? t.bevelColor : PolarityColors.Wall;
            PolarityArt.Make(tile.transform, "Bevel", PolarityArt.Triangle(corner), bevelColor, PolarityArt.OrderWall + 1, pos, Vector2.one);
            return;
        }

        BoxCollider2D box = tile.AddComponent<BoxCollider2D>();
        box.size = Vector2.one;
        PolarityPhysics.UseInComposite(box);

        if (palette)
        {
            bool lit = !IsSolidChar(At(x, y - 1)) && t.wallEdge != null;   // the wall whose top edge faces the room gets the lit-edge tile
            Sprite face = lit ? t.wallEdge : (((x * 5 + y * 3) & 3) == 0 && t.wallB != null ? t.wallB : t.wallA);
            PolarityArt.Make(tile.transform, "Wall", face, Color.white, PolarityArt.OrderWall, pos, Vector2.one);
            return;
        }

        PolarityArt.Make(tile.transform, "Wall Face", PolarityArt.Square, PolarityColors.Wall, PolarityArt.OrderWall, pos, Vector2.one);
        if (!IsSolidChar(At(x, y - 1)))
        {
            PolarityArt.Make(tile.transform, "Wall Edge", PolarityArt.Square, PolarityColors.WallEdge, PolarityArt.OrderWall + 1, pos + new Vector2(0f, 0.43f), new Vector2(1f, 0.14f));
        }
    }

    private void BuildArrowTrap(Transform root, char c, Vector2 pos)
    {
        Vector2 dir = c == '>' ? Vector2.right : c == '<' ? Vector2.left : c == '^' ? Vector2.up : Vector2.down;
        Spawn<PolarityArrowTrap>(root, "Arrow Trap", pos).Setup(dir);
    }

    private void BuildCrate(Transform root, Vector2 pos)
    {
        GameObject crate = new GameObject("Magnetic Crate");
        crate.transform.SetParent(root, false);
        crate.transform.position = new Vector3(pos.x, pos.y, 0f);

        BoxCollider2D box = crate.AddComponent<BoxCollider2D>();
        box.size = new Vector2(0.9f, 0.9f);

        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.crate != null)
        {
            // the palette's metal crate (the glow overlay below shows cyan / orange while the pulse is moving it)
            PolarityArt.Make(crate.transform, "Crate", t.crate, Color.white, PolarityArt.OrderCrate, pos, new Vector2(0.96f, 0.96f));
        }
        else
        {
            PolarityArt.Make(crate.transform, "Crate Body", PolarityArt.Square, PolarityColors.CrateDark, PolarityArt.OrderCrate, pos, new Vector2(0.9f, 0.9f));
            PolarityArt.Make(crate.transform, "Crate Plate", PolarityArt.Square, PolarityColors.Crate, PolarityArt.OrderCrate + 1, pos, new Vector2(0.7f, 0.7f));
            PolarityArt.Make(crate.transform, "Pole A", PolarityArt.Square, PolarityColors.Attract, PolarityArt.OrderCrate + 2, pos + new Vector2(-0.24f, 0f), new Vector2(0.1f, 0.4f));
            PolarityArt.Make(crate.transform, "Pole B", PolarityArt.Square, PolarityColors.Repel, PolarityArt.OrderCrate + 2, pos + new Vector2(0.24f, 0f), new Vector2(0.1f, 0.4f));
        }
        PolarityArt.Make(crate.transform, "Glow", PolarityArt.Square, new Color(1f, 1f, 1f, 0f), PolarityArt.OrderCrate + 3, pos, new Vector2(0.96f, 0.96f));

        crate.AddComponent<MagneticCrate>();   // adds the Rigidbody2D and sets the physics up
    }
}
