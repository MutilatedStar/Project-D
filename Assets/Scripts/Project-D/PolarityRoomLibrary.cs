using System;

/// <summary>One room's map and text. The map is plain text, one character per tile (top row first); PolarityRoom turns it into walls, floor and objects.</summary>
public sealed class PolarityRoomLayout
{
    public int Number;
    public string Name;
    public string Objective;
    public string[] Rows;
    /// <summary>Health the robot loses per second (battery drain), as a fraction of max health.</summary>
    public float DrainFractionPerSecond;
    /// <summary>Points for leaving the room, before the difficulty score multiplier.</summary>
    public int CompletionPoints;
}

/// <summary>
/// The five rooms. THE MAP LEGEND (one character per tile):
///   #  wall              .  floor             C  magnetic crate      K  energy core       S  charging station
/// The robot start, exit hatch, barrier doors and pressure plates are NOT on the map: set them on the room's Stage Definition in the Puzzle scene.
///   E  electric floor (always on)             e  electric floor (pulses off / on)
///   > < ^ v   arrow trap in the wall, firing that way (fixed, never aims)
///   1 2 3 4  bevelled wall corner: a solid triangle in the top-left / top-right / bottom-left / bottom-right of the tile
/// A tile outside the map is solid wall. Edit a map here and the room changes; nothing else needs touching.
/// (The maps and the pulse numbers in MagneticPulse were checked together by a headless simulation, see the testing report: change one and re-check the other.)
/// </summary>
public static class PolarityRoomLibrary
{
    private static readonly PolarityRoomLayout[] rooms = new PolarityRoomLayout[]
    {
        new PolarityRoomLayout
        {
            Number = 1,
            Name = "Intake Bay",
            Objective = "Switch polarity, fire the pulse, and move the crate onto the plate. That opens the door. Take the core, then reach the hatch.",
            DrainFractionPerSecond = 0.003f,
            CompletionPoints = 400,
            Rows = new string[]
            {
                "################",
                "#..............#",
                "#..............#",
                "#......C.......#",
                "#..............#",
                "####.###########",
                "#....###########",
                "#.K..###########",
                "################",
            }
        },
        new PolarityRoomLayout
        {
            Number = 2,
            Name = "Cable Run",
            Objective = "The electric floor hurts the robot, not the crate. Pulse the crate across it onto the plate - the robot never has to cross.",
            DrainFractionPerSecond = 0.0035f,
            CompletionPoints = 500,
            Rows = new string[]
            {
                "##############",
                "#K.###########",
                "#..###########",
                "##.###########",
                "#......#######",
                "#......EEE...#",
                "#...C..EEE...#",
                "#......EEE...#",
                "#......#######",
                "##############",
            }
        },
        new PolarityRoomLayout
        {
            Number = 3,
            Name = "Pillar Hall",
            Objective = "The pillar blocks a straight push. Send the crate along the upper lane, walk around, then pull it into the alcove onto the plate.",
            DrainFractionPerSecond = 0.004f,
            CompletionPoints = 600,
            Rows = new string[]
            {
                "########################",
                "#....................###",
                "#.C..................###",
                "#....................2##",
                "#.........##...........#",
                "#.........##...........#",
                "#.........##...........#",
                "#.........##.........4##",
                "#....................###",
                "#....................###",
                "###############.########",
                "##############....######",
                "##############..K.######",
                "########################",
            }
        },
        new PolarityRoomLayout
        {
            Number = 4,
            Name = "Live Wire Junction",
            Objective = "Send the crate down the live lane. Mind the arrows and the pulsing strip in front of the core, and recharge when you are low.",
            DrainFractionPerSecond = 0.005f,
            CompletionPoints = 700,
            Rows = new string[]
            {
                "###################v######",
                "#......EEEEEEEEEE......###",
                "#.C....EEEEEEEEEE......###",
                "#......EEEEEEEEEE......2##",
                "#...........##...........#",
                "#....S......##...........#",
                "#...........##...........#",
                "#...........##.........4##",
                "#......................###",
                "#......................###",
                "#......................###",
                "#################.########",
                "################..eeK...##",
                "##########################",
            }
        },
        new PolarityRoomLayout
        {
            Number = 5,
            Name = "Reactor Core",
            Objective = "Both plates must be held down at once. Stand where you move one crate without sending the other off course.",
            DrainFractionPerSecond = 0.0045f,
            CompletionPoints = 800,
            Rows = new string[]
            {
                "##########################",
                "#........#################",
                "#.......................##",
                "#.....C.................##",
                "#.......................##",
                "#........#################",
                "#.......................##",
                "#........#################",
                "#.......................##",
                "#.....C.................##",
                "#.K.....................##",
                "#........#################",
                "##########################",
            }
        }
    };

    public static int Count { get { return rooms.Length; } }

    /// <summary>True if this stage id is one of the five rooms (the id StageDefinition.MakeId gives the room's name).</summary>
    public static bool IsRoomStageId(string stageId)
    {
        if (string.IsNullOrEmpty(stageId)) return false;
        for (int i = 0; i < rooms.Length; i++)
        {
            if (StageDefinition.MakeId(rooms[i].Name) == stageId) return true;
        }
        return false;
    }

    /// <summary>The stage id a room gets (what the Build Rooms tool puts on its Stage Definition).</summary>
    public static string StageIdFor(int number)
    {
        return StageDefinition.MakeId(Get(number).Name);
    }

    /// <summary>Room 1 to 5 (anything else is clamped into that range).</summary>
    public static PolarityRoomLayout Get(int number)
    {
        int i = Math.Max(1, Math.Min(rooms.Length, number)) - 1;
        return rooms[i];
    }
}
