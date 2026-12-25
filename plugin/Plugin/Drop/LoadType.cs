using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The three drop loads, one row each: every number and text that is a decision. All players need the same values, so none of them is a config option. The Spring Gun has its own files.
    /// </summary>
    internal sealed class LoadType
    {
        public const string HardpointSet = GunSettings.HardpointSet;
        public const float RackDrag = 0.45f;
        /// <summary>For the game's ImpactDetector, in its unit: 27.3 m/s within one physics step.</summary>
        public const float ImpactTolerance = 180f;
        private const string Folder = "Assets/Mod/Generated/ms17poacher_drop_";

        // identity: never change a key or a number after a release, missions and loadouts store them
        public static readonly LoadType Munitions = new LoadType
        {
            UnitKey = "ms17poacher_munitions_box", MountKey = "ms17poacher_munitions_rail", PrefabHash = 0x44525031, Tag = "mun",
            Name = "Light Munitions Container", Code = "CTNR", Mass = 1800f, Value = 0.4f, VisibleRange = 750f, Size = new Vector3(1.16f, 1f, 3.4f), Hang = new Vector3(0f, 0.22f, 1.8f), Paint = new Color32(91, 93, 75, 255),
            Text = "Rearms ground vehicles, and aircraft on the ground, within 100 m until its 1,200 kg of ammunition are gone: about four DDUs, or one tank. A parachute opens when it is dropped from more than 10 m, and always over deep water. " +
                "Can be carried in a sling. It is lost in water deeper than itself. Avoid hard impacts, as it may detonate.",
        };
        public static readonly LoadType Naval = new LoadType
        {
            UnitKey = "ms17poacher_naval_box", MountKey = "ms17poacher_naval_rail", PrefabHash = 0x44525032, Tag = "nav",
            Name = "Light Naval Container", Code = "CTNR", Mass = 1600f, Value = 0.5f, VisibleRange = 1000f, Size = new Vector3(1.16f, 1f, 3.4f), Hang = new Vector3(0f, 0.22f, 1.8f), Paint = new Color32(99, 105, 106, 255),
            Text = "Rearms a warship until its 1,200 kg of ammunition are gone: enough for most of a patrol boat's load, while larger ships need many. Floats on two buoys that fill when it touches water. It cannot move by itself: drop it within 200 m of the " +
                "middle of the ship, or carry it there in a sling. " +
                "A parachute opens when it is dropped from more than 10 m, and always over deep water. Avoid hard impacts, as it may detonate.",
        };
        public static readonly LoadType Ddu = new LoadType
        {
            UnitKey = "ms17poacher_ddu", MountKey = "ms17poacher_ddu_rail", PrefabHash = 0x44445531, Tag = "ddu",
            Name = "Mk. 21 DDU", Code = "DDU", Mass = 1500f, Value = 0.9f, VisibleRange = 1000f, Size = new Vector3(1.16f, 1f, 2.7f), Hang = new Vector3(0f, 0.22f, 1.45f), Paint = new Color32(91, 93, 75, 255),
            Text = "Deployable Defense Unit. A container that opens by itself once it rests on solid ground and its aircraft is clear. A 12.7 mm rotary gun (1.5 km), four AGM-48 against vehicles and boats (4 km), " +
                "four IRM-S1 against low aircraft (3.5 km). Its passive sensor sees up to 5 km, small helicopters about 3 km, only in direct sight from the ground: set it down overlooking the road. It never moves or closes. On a ship it stays shut. Keep moving while you drop several.",
        };
        public static readonly LoadType[] All = { Munitions, Naval, Ddu };

        public string UnitKey, MountKey, Tag, Name, Code, Text;
        public int PrefabHash;
        /// <summary>kg, M$, m.</summary>
        public float Mass, Value, VisibleRange;
        /// <summary>Width, height, length. The pivot is in the middle.</summary>
        public Vector3 Size;
        /// <summary>From the hardpoint to the front upper edge of the hanging load: x right, y up, z nose. It hangs in the gap, between the girders.</summary>
        public Vector3 Hang;
        public Color32 Paint;

        // files in the bundle
        public string Model => Folder + Tag + ".prefab";
        public string Icon => Folder + Tag + "_icon.png";

        // made at run time by LoadFactory
        public UnitDefinition Definition;
        public WeaponMount Mount;
        /// <summary>The bundle's meshes have been put on. Never twice.</summary>
        public bool Dressed;

        public Vector3 HookPlace => new Vector3(Hang.x, Hang.y - Size.y / 2f, Hang.z - Size.z / 2f);

        public static LoadType Of(Unit u) => u != null ? Of(u.definition) : null;

        public static LoadType Of(UnitDefinition d)
        {
            if (d == null) return null;
            foreach (LoadType t in All) if (t.Definition == d) return t;
            return null;
        }

        public static LoadType Of(WeaponMount m)
        {
            if (m == null) return null;
            foreach (LoadType t in All) if (t.Mount == m) return t;
            return null;
        }

        public static bool IsDdu(UnitDefinition d) => d != null && Ddu.Definition == d;
    }

    /// <summary>What both containers do.</summary>
    internal static class BoxSettings
    {
        public const float Capacity = 1200f, MunitionsRange = 100f, NavalRange = 200f;

        // the airdrop frame: chute after Delay s, open after 1 s, at half of its drag from the start. The lines pull at the height of the centre of mass and do not turn the load: only so it lies upright afterwards
        public const float ChuteDelay = 0.3f, ChuteOpenRate = 1f, ChuteFirstDrag = 0.5f, ChuteTurn = 0f;
        /// <summary>The game's containers put their chute on when no ground is this near below them; so does the DDU.</summary>
        public const float ChuteHeight = 10f;

        // water. Damping x 12 / (width2 + height2) / 60 must stay under 1, or the game's own formula lets the roll grow from step to step
        public const float NavalStability = 25f, NavalStabilityDamping = 9f, NavalWaterDrag = 100f, NavalDamping = 1.5f, MunitionsWaterDrag = 400f;
        public static readonly Vector3 BuoyPacked = new Vector3(0.16f, 0.24f, 0.98f);
        public const float BuoySeconds = 2f;

        /// <summary>The munitions container fills up: from this draught on, in so many seconds, down to this part of its buoyancy. Lost when it was under for UnderSeconds or is LostDepth deep.</summary>
        public const float FloodDraught = 0.3f, FloodSeconds = 8f, FloodedBuoyancy = 0.3f, UnderSeconds = 10f, LostDepth = 4f;

        // everywhere but in water: nothing in the game's formulas turns a load level again that left a rolling or climbing aircraft, and one in ten then came to lie on its side. Per tilt in 1/s2, against turning in 1/s
        public const float Upright = 20f, UprightDamping = 8f;
        /// <summary>The same for a DDU that touches something: others would hold it on its side, where it stays shut. It still stands on a hill of 30 degrees as it is.</summary>
        public const float Righting = 45f;

        // on the ground
        public const float Brake = 1f;                          // of its speed per second, while it touches
        public const float RestSpeed = 0.3f, RestSeconds = 1f, RestUpright = 0.8f, StrangeGround = 20f;
        /// <summary>A DDU stands and opens in water up to this depth; in deeper water it is lost after WetSeconds.</summary>
        public const float Wading = 0.75f, WetSeconds = 1f;
        /// <summary>A DDU that comes down on another load or vehicle slides off to the side: m/s, m/s2, and for how long after the last touch.</summary>
        public const float SlideSpeed = 2f, SlidePush = 20f, SlideSeconds = 1.2f;
    }
}
