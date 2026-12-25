using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Where gun and launcher of the DDU may stand at the same time. Degrees; bearings from ahead of the unit, clockwise seen from above; elevation and tip upwards. The numbers come from the finished model
    /// (parts.json, "limits"): every position of the gun was tried against every position of the pack. Nothing of the game in here, so that the tests can try them all as well.
    /// </summary>
    internal static class ArmRules
    {
        public const float GunLow = -5f, GunHigh = 60f, GunTipRate = 30f;
        /// <summary>The pack at rest and raised over the gun: PackHigh for the AGM-48 in the lower row, from PackHighAir on for the IRM-S1 above them.</summary>
        public const float PackLow = 15f, PackHigh = 33f, PackHighAir = 27f, PackTipRate = 40f;
        /// <summary>Raised only for a target within Front of ahead; clear of everything up to FrontEnd.</summary>
        public const float Front = 50f, FrontEnd = 60f, PackSlowRate = 20f;
        /// <summary>From RearFrom on to either side, behind it, the gun has the pack under its barrels: never lower than RearLow there, and not there at all while the pack is raised.</summary>
        public const float RearFrom = 140f, RearLow = 0f, RearRamp = 12f;
        // the model's limits less a degree: between this decision and the shot the gun moves on by a step
        /// <summary>A round over the gun: the gun within so much of ahead, and not higher than this.</summary>
        public const float PassYaw = 94f, PassHigh = 24f;
        /// <summary>The gun so far to a side and so high fires close under the lowest way of an IRM-S1, and its bullets would hit it. From PackHighAcross on there is room again.</summary>
        public const float AcrossYaw = 82f, AcrossHigh = 20.5f, PackHighAcross = 29f;
        /// <summary>A round past the gun: launcher up to SideTo, gun on the same side between these bearings: not lower than this.</summary>
        public const float SideTo = 66f, SideGunFrom = 84f, SideGunTo = 151f, SideGunLow = 8.5f;

        /// <summary>
        /// Nearer than this a missile flies past its target: it leaves the pack at the pack's elevation and has to turn first. So many metres for every degree between the two, never less than the least range in DduSettings.
        /// From 456 flights with the game's own missiles, at targets that stand, cross and approach. up: elevation of the target.
        /// </summary>
        public static float Nearest(bool air, float bearing, float up)
        {
            float turn = Mathf.Abs(up - (Mathf.Abs(Signed(bearing)) < Front ? Raised(air, up) : PackLow));
            return air ? Mathf.Max(DduSettings.IrmMin, 270f + 60f * turn) : Mathf.Max(DduSettings.AgmMin, 24f * turn);
        }

        /// <summary>Elevation of the pack for a round over the gun. The IRM-S1 follow the target as far as they can: launched over a helicopter they turn down to it and arrive when more flares are out. up: elevation of the target.</summary>
        public static float Raised(bool air, float up, float gunYaw = 0f, float gunUp = 0f) =>
            air ? Mathf.Clamp(up, Mathf.Abs(Signed(gunYaw)) > AcrossYaw && gunUp > AcrossHigh ? PackHighAcross : PackHighAir, PackHigh) : PackHigh;

        /// <summary>-180 to 180.</summary>
        public static float Signed(float bearing)
        {
            bearing %= 360f;
            return bearing > 180f ? bearing - 360f : bearing <= -180f ? bearing + 360f : bearing;
        }

        /// <summary>How far the gun is outside the rear sector; below 0 inside.</summary>
        public static float FromRear(float gunYaw) => RearFrom - Mathf.Abs(Signed(gunYaw));

        /// <summary>Lowest elevation of the gun. The way down to -5 is a slope, so it never jumps. "wider": how far it may turn before anybody asks again.</summary>
        public static float LowestGun(float gunYaw, float wider = 0f) => Mathf.Lerp(RearLow, GunLow, (FromRear(gunYaw) - wider) / RearRamp);

        /// <summary>Do gun and pack leave each other free in this position?</summary>
        public static bool Fits(float gunYaw, float gunUp, float tip) => FromRear(gunYaw) >= 0f || tip <= PackLow + 0.01f && gunUp >= RearLow - 0.01f;

        /// <summary>May a round leave now? air: an IRM-S1.</summary>
        public static bool RoundPasses(float gunYaw, float gunUp, float packBearing, float tip, bool air = false)
        {
            float b = Signed(packBearing), yaw = Signed(gunYaw);
            if (tip > PackLow + 0.01f) return tip >= Raised(air, 0f, yaw, gunUp) - 0.01f && Mathf.Abs(b) <= Front + 2f && Mathf.Abs(yaw) <= PassYaw && gunUp <= PassHigh;
            if (Mathf.Abs(b) < Front) return false;                                     // at rest the rounds would leave into the gun
            if (Mathf.Abs(b) > SideTo) return true;
            float same = b > 0f ? yaw : -yaw;
            return same < SideGunFrom || same > SideGunTo || gunUp >= SideGunLow;
        }
    }

    /// <summary>What <see cref="ArmControl.Step"/> has to know.</summary>
    internal struct ArmState
    {
        /// <summary>Where they stand now, and how fast the gun can turn.</summary>
        public float GunYaw, GunUp, PackBearing, GunRate;
        /// <summary>The gun has a target and rounds. It can be moved: not shot to pieces.</summary>
        public bool GunBusy, GunMoves;
        /// <summary>The pack has a target, wherever it is. And it can fire at it: in range, and it has rounds; whether these are IRM-S1, how many, and the bearing and elevation of that target.</summary>
        public bool PackAims, PackBusy, PackAir;
        public int PackRounds;
        public float PackTarget, PackUp;
    }

    /// <summary>
    /// Lets the two turrets of a DDU work side by side. The gun comes first: the pack is raised only while the gun is far enough from the rear sector, and is down again before the gun can get there. If the gun keeps
    /// the pack from firing for too long, or has nothing to do itself, it goes aside until a round is away, or until the pack aims where the gun may stay as it was. So neither can stop the other for good.
    /// </summary>
    internal sealed class ArmControl
    {
        // Patience: less than the two seconds between two scans, for the next one may draw the pack to another target. While the gun is aside the pack keeps the one it has (DduArms.Keeps).
        // Aside: the most, and besides that the time for half a turn of the pack; 6 s in all for a unit of full skill. Turn: so much longer the gun may stay after it has been aside, or it would never get to fire itself
        private const float Margin = 3f, Again = 5f, Patience = 1.8f, Turn = 5.2f, Aside = 2f, AsideYaw = 80f, AsideUp = 20f;
        private float waited, aside, fromYaw, fromUp;
        private int rounds;
        private bool raise;

        /// <summary>Elevation of the pack.</summary>
        public float Tip { get; private set; } = ArmRules.PackLow;
        /// <summary>The launcher must not fire now.</summary>
        public bool Hold { get; private set; } = true;
        /// <summary>The pack turns slowly, so that it is down before it leaves the front sector.</summary>
        public bool Slow { get; private set; }
        /// <summary>The gun is led out of the way and does not aim.</summary>
        public bool GunAside => aside > 0f;
        /// <summary>Nothing left to do: at rest, and nothing is busy.</summary>
        public bool Idle { get; private set; }

        public void Step(in ArmState s, float dt)
        {
            // the way the gun can turn while the pack comes down from a tip
            float rate = s.GunRate;
            float Way(float tip) => rate * Mathf.Max(tip - ArmRules.PackLow, 0f) / ArmRules.PackTipRate + Margin;
            float free = ArmRules.FromRear(s.GunYaw);
            bool front = Mathf.Abs(ArmRules.Signed(s.PackBearing)) < ArmRules.Front;
            bool wants = s.PackBusy && Mathf.Abs(ArmRules.Signed(s.PackTarget)) < ArmRules.Front && front;
            raise = wants && free > Way(ArmRules.PackHigh) + (raise ? 0f : Again);
            float to = raise ? ArmRules.Raised(s.PackAir, s.PackUp, s.GunYaw, s.GunUp) : ArmRules.PackLow;     // nothing in reach climbs or sinks as fast as the pack tips: it stays on the target, and no shot waits for that
            Tip = Mathf.MoveTowards(Tip, to, ArmRules.PackTipRate * dt);
            Hold = !s.PackBusy || Tip != to || !ArmRules.RoundPasses(s.GunYaw, s.GunUp, s.PackBearing, Tip, s.PackAir);
            Slow = Tip > ArmRules.PackLow && !front;

            // does the gun stand in the way of what the pack wants to do? One that is aside: would it, from where it was led away?
            float target = s.PackTarget;
            bool over = Mathf.Abs(ArmRules.Signed(target)) < ArmRules.Front;
            bool InWay(float yaw, float up) => over && ArmRules.FromRear(yaw) <= Way(ArmRules.PackHigh) + Again || !ArmRules.RoundPasses(yaw, up, target, over ? ArmRules.PackHigh : ArmRules.PackLow);
            bool can = s.PackBusy && s.GunMoves;
            if (aside > 0f)
            {
                bool needed = can && InWay(fromYaw, fromUp);
                aside = needed && s.PackRounds >= rounds ? aside - dt : 0f;
                waited = needed ? -Turn : 0f;
            }
            else
            {
                bool blocked = can && InWay(s.GunYaw, s.GunUp);
                waited = blocked ? waited + dt : Mathf.MoveTowards(waited, 0f, dt);
                if (blocked && (!s.GunBusy || waited > Patience)) (aside, fromYaw, fromUp) = (Aside + 180f / Mathf.Max(rate, 1f), s.GunYaw, s.GunUp);
            }
            rounds = s.PackRounds;
            Idle = !s.PackAims && !s.PackBusy && !s.GunBusy && aside <= 0f && Tip == ArmRules.PackLow;
        }

        /// <summary>One step of the gun on its way aside: only as far as it has to, so that it is back soon. yaw may be any number of full turns away from 0 (the game never resets it).</summary>
        public static void Lead(ref float yaw, ref float up, float yawRate, float dt)
        {
            float now = ArmRules.Signed(yaw);
            yaw = Mathf.MoveTowards(yaw, yaw - now + Mathf.Clamp(now, -AsideYaw, AsideYaw), yawRate * dt);
            up = Mathf.MoveTowards(up, Mathf.Min(up, AsideUp), ArmRules.GunTipRate * dt);
        }
    }
}
