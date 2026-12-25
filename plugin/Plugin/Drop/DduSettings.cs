using System;
using System.Collections.Generic;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>Every number of the Mk. 21 DDU that is a decision. Names, mass, price and size are in LoadType, the skeleton is in DduLayout.</summary>
    internal static class DduSettings
    {
        public const float Suspension = 0.6f, Spring = 70000f, Damper = 9000f, Friction = 1f;

        // passive sensor. A target is seen at SensorRange or at 1.5 x its own visible range, whichever is less (the LCV25 AA's value). One scan every 2 s whatever happens: many of them must stay cheap
        public const float SensorRange = 5000f, SensorMagnification = 1.5f, SensorMaxSpeed = 350f, SensorInterval = 2f, SensorAlertInterval = 0f, ChooseInterval = 1.5f;

        // weapons
        // the least ranges are those for a target the pack looks at; ArmRules.Nearest has the rest
        public const float AgmMin = 350f, AgmMax = 4000f, IrmMin = 600f, IrmMax = 3500f, GunMax = 1500f;
        public const float AgmMass = 50f, IrmMass = 10f, AgmCost = 0.09f, IrmCost = 0.04f;      // a rearmer skips rounds without mass (Rearmer.ProcessRearmRequest)
        public const int Agm = 4, Irm = 4, GunBelt = 200, GunSpareBelts = 2;
        public const float LockTime = 0.5f, TraverseRate = 45f, BarrelSpin = 1500f;

        /// <summary>Both above 0, or a station never finds a target (WeaponStation.CalcOpportunityThreat).</summary>
        public static readonly RoleIdentity Role = new RoleIdentity { antiSurface = 0.6f, antiAir = 0.6f, antiMissile = 0.1f, antiRadar = 0f };
    }

    /// <summary>One node of the skeleton: place when closed and when open, and when it moves in between.</summary>
    internal readonly struct DduNode
    {
        public readonly string Name, Parent;
        public readonly Vector3 Closed, Open, Turned0, Turned1;
        public readonly float From, To;
        public bool Moves => To > From;

        public DduNode(string name, string parent, Vector3 closed, Vector3 open, Vector3 turned0, Vector3 turned1, float from, float to)
        {
            Name = name; Parent = parent; Closed = closed; Open = open; Turned0 = turned0; Turned1 = turned1; From = from; To = to;
        }
    }

    /// <summary>
    /// Skeleton and sequence, in the frame of the unit: x right, y up, z nose, origin = pivot. The numbers are those of the model's parts.json, and a test holds the two together. The bundle's meshes have the same names.
    /// Closed, the gun lies under the front roof and looks back; it rises, and turns to the front. The launcher looks back for good and is never turned while it is closed.
    /// </summary>
    internal static class DduLayout
    {
        public const float Length = 5f;
        public const float ShellFrom = 0.3f, TipFrom = 3.6f, TipTo = 4.6f;
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        private static DduNode Still(string name, string parent, Vector3 at, float yaw = 0f) => new DduNode(name, parent, at, at, V(0f, yaw, 0f), V(0f, yaw, 0f), 0f, 0f);
        private static DduNode Hinge(string name, float x, float y, float z, float open, float to) => new DduNode(name, null, V(x, y, z), V(x, y, z), Vector3.zero, V(0f, 0f, x > 0f ? -open : open), ShellFrom, to);
        private static DduNode Lift(string name, float by) => new DduNode(name, null, V(0f, 0.14f, 0.93f), V(0f, 0.14f + by, 0.93f), Vector3.zero, Vector3.zero, 2.4f, 4f);
        private static DduNode Lug(string name, string parent, Vector3 at, float yaw) => new DduNode(name, parent, at, at, V(0f, yaw, LugFold), V(0f, yaw, LugFold), 0f, 0f);        // folded: the closed meshes show them so from the release on

        public const float LugFold = 98f, ShellOpen = 178f;

        /// <summary>Parents before children.</summary>
        public static readonly DduNode[] Nodes =
        {
            Hinge("leaf_R", 0.573f, 0.493f, 0.9465f, 266f, 1.9f), Hinge("leaf_L", -0.573f, 0.493f, 0.9465f, 266f, 1.9f),                    // roof over the gun
            Hinge("shell_R", 0.57f, 0f, -0.387f, ShellOpen, 2.5f), Hinge("shell_L", -0.57f, 0f, -0.387f, ShellOpen, 2.5f),                  // sides, half roofs and rear end
            Lug("lug_FR", null, V(0.525f, 0.488f, 1.29f), 0f), Lug("lug_FL", null, V(-0.525f, 0.488f, 1.29f), 180f),
            Lug("lug_RR", "shell_R", V(-0.045f, 0.488f, -0.903f), 0f), Lug("lug_RL", "shell_L", V(0.045f, 0.488f, -0.903f), 180f),
            Still("chute_pack", null, V(0f, -0.2f, -1.35f)),

            Lift("mast_mid", 0.3125f), Lift("gun_lift", 0.625f),
            Still("mast_top", "gun_lift", Vector3.zero),
            new DduNode("gun_swing", "gun_lift", Vector3.zero, Vector3.zero, V(0f, 180f, 0f), V(0f, 360f, 0f), 3.8f, 5f),
            Still("gun_turn", "gun_swing", Vector3.zero),
            Still("gun_tip", "gun_turn", V(0f, 0.235f, 0f)),
            Still("barrels", "gun_tip", Vector3.zero),
            Still("muzzle", "gun_tip", V(0f, 0f, 0.955f)), Still("eye", "gun_tip", V(-0.246f, -0.002f, 0.12f)),

            Still("pack_base", null, V(0f, 0.045f, -0.45f), 180f),
            Still("pack_turn", "pack_base", Vector3.zero),
            Still("pack_tip", "pack_turn", V(0f, 0.11f, -0.74f)),                                                                               // DduDeploy and DduArms tip it, and the lift with it
            Still("pack_lift", "pack_turn", V(0f, -0.014f, -0.36f)),
            Still("pack_aim", "pack_tip", V(0f, 0.218f, 0f)),                                                                                  // in the upper row. The turret looks along it before it fires: from the pivot it would see the gun at 27 degrees
            Still("nose_agm_0", "pack_tip", V(-0.372f, 0.021f, 1.558f)), Still("nose_agm_1", "pack_tip", V(-0.124f, 0.021f, 1.558f)),
            Still("nose_agm_2", "pack_tip", V(0.124f, 0.021f, 1.558f)), Still("nose_agm_3", "pack_tip", V(0.372f, 0.021f, 1.558f)),
            Still("nose_irm_0", "pack_tip", V(-0.307f, 0.218f, 1.558f)), Still("nose_irm_1", "pack_tip", V(-0.155f, 0.218f, 1.558f)),
            Still("nose_irm_2", "pack_tip", V(0.155f, 0.218f, 1.558f)), Still("nose_irm_3", "pack_tip", V(0.307f, 0.218f, 1.558f)),
        };

        /// <summary>Middles of the rounds in the frame of pack_tip, number i behind nose i. Empty nodes: the game switches them off.</summary>
        public static readonly Vector3[] AgmTubes = { V(-0.372f, 0.021f, 0.748f), V(-0.124f, 0.021f, 0.748f), V(0.124f, 0.021f, 0.748f), V(0.372f, 0.021f, 0.748f) };
        public static readonly Vector3[] IrmTubes = { V(-0.307f, 0.218f, 0.8275f), V(-0.155f, 0.218f, 0.8275f), V(0.155f, 0.218f, 0.8275f), V(0.307f, 0.218f, 0.8275f) };

        // colliders of the open unit: what a hit on gun or tubes needs. Closed they are off, the box of the root stands for all
        public static readonly Vector3 PackBoxCentre = V(0f, 0.096f, 0.74f), PackBoxSize = V(1.016f, 0.402f, 1.68f);
        public static readonly Vector3 GunBoxCentre = V(0f, 0f, 0f), GunBoxSize = V(0.6f, 0.9f, 0.6f);
        public static readonly Vector3 HullOpenCentre = V(0f, -0.25f, 0f), HullOpenSize = V(1.16f, 0.5f, 2.7f);

        public static readonly string[] Sounds = { "latch1", "weaponbayOpen020s", "gearfold", "RampSmallOpenStop" };
        /// <summary>When which of the sounds starts, in order.</summary>
        public static readonly (float at, int clip)[] Cues = { (0f, 0), (ShellFrom, 1), (2.4f, 2), (TipTo, 3), (Length, 0) };

        public static int IndexOf(string name) => Array.FindIndex(Nodes, n => n.Name == name);
        public static DduNode Node(string name) => Nodes[IndexOf(name)];

        /// <summary>0 to 1 with a soft start and end.</summary>
        public static float Share(float time, float from, float to)
        {
            float k = to > from ? Mathf.Clamp01((time - from) / (to - from)) : 0f;
            return k * k * (3f - 2f * k);
        }

        /// <summary>Local turn of the pack's tip and of its lift for an elevation in degrees.</summary>
        public static Vector3 Tipped(float elevation) => V(-elevation, 0f, 0f);

        /// <summary>The levers push from below, so their turn follows from the pack's (formula from the model, in parts.json): 0 at 0, 36 at 15, 79 at 33.</summary>
        public static float LiftFor(float tip) => Lever(tip) - Lever(0f);

        private static float Lever(float tip)
        {
            float a = tip * Mathf.Deg2Rad;
            return tip + Mathf.Asin((0.38f * Mathf.Sin(a) + 0.124f * Mathf.Cos(a) - 0.1176f) / 0.262f) * Mathf.Rad2Deg;
        }

        // A shell lies down on the ground beside the unit. Reach and Edge: its lowest corner seen from the hinge, from the model
        private const float Reach = 0.6595f, Edge = 40.7f, Skin = 0.0153f;
        public const float ShellLeast = 160f, ShellMost = 181f;

        /// <summary>Where a shell stops, for ground so far above (+) or below (-) the pivot. 178 on level ground, which is half a metre down. In this whole range the launcher turns free of it.</summary>
        public static float ShellStop(float ground)
        {
            float c = (ground + Skin) / Reach;
            return c <= -1f ? ShellMost : Mathf.Clamp(Edge + Mathf.Acos(Mathf.Min(c, 1f)) * Mathf.Rad2Deg, ShellLeast, ShellMost);
        }

        public static IEnumerable<string> NoseNames()
        {
            for (int i = 0; i < DduSettings.Agm; i++) yield return "nose_agm_" + i;
            for (int i = 0; i < DduSettings.Irm; i++) yield return "nose_irm_" + i;
        }
    }
}
