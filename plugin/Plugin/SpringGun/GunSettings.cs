namespace MS17Poacher
{
    /// <summary>
    /// Every number of the Spring Gun that is a decision. Shapes, pivots, poses and times of the model are in springgun_data.json. All players need the same values:
    /// never make them a config option. Tune with <see cref="BreakLimit"/> and <see cref="Rounds"/> only.
    /// <see cref="HardpointSet"/> must be the name in the aircraft's data file, or the gun finds no place on the aircraft.
    /// </summary>
    internal static class GunSettings
    {
        // identity; never change the keys after a release, missions and loadouts store them
        public const string UnitKey = "ms17poacher_springgun", MountKey = "ms17poacher_springgun_x1";
        public const int PrefabHash = 0x53473135;
        /// <summary>Hardpoint set of the Poacher that offers the gun: the name in the aircraft's data file.</summary>
        public const string HardpointSet = "Cargo Bay";

        // price, M$: what the owner pays, and what a hunter's pay is calculated from
        public const float Price = 13.44f, UnitValue = 13.44f;

        // load
        public const float Mass = 1800f;
        public const float VisibleRange = 3000f, VisibilityWhenFired = 6000f;
        public const float SuspensionTravel = 1.07f, Spring = 30000f, Damper = 14000f, Friction = 0.5f;
        public const float RailSpeed = 2.5f;

        // impact: breaks when the velocity changes by more than BreakLimit within BreakWindow; the first moments after the release do not count
        public const float BreakLimit = 14.5f, BreakWindow = 0.1f, JudgeDelay = 0.15f;
        /// <summary>The load is clear of its carrier when their collider boxes are this far apart.</summary>
        public const float ClearGap = 0.3f;

        // chute, a stage of its own: false = the gun works without it, but slides about three times as far
        public static readonly bool UseChute = true;
        public const float ChuteDrag = 300f, ChuteDelay = 0.3f, ChuteRadius = 1.5f, ChuteMass = 30f, ChuteSpring = 4000f, ChuteSlack = 7f, ChuteSensorHeight = 3.5f;

        // gun
        public const int Rounds = 8;
        public const float SecondsBetweenShots = 30f, MuzzleVelocity = 450f;
        public const float MinRange = 4000f, MaxRange = 15000f;
        /// <summary>Height difference to distance. Steeper than this the stock aiming shoots flat, into the slope.</summary>
        public const float MaxSlope = 0.1f;
        public const float MaxTargetSpeed = 30f;

        // target rule
        public const float SeenWithin = 10f;
        public const int ShellsPerTarget = 1;
        /// <summary>0 = the gun looks for targets by itself from the first moment, like the Hexhound GMG. Lit and marked vehicles still come first.</summary>
        public const float WaitForPilot = 0f, PilotRange = 15000f;
        public const int RevealWithShell = 3;
        /// <summary>The ray against a rise: this much flatter than the shell comes down, from this height over the target, for this length.</summary>
        public const float RiseMargin = 4f, RiseHeight = 3f, RiseLength = 1500f;

        // own airfields
        public const float SilentRadius = 6000f, EndAtHomeAfter = 30f;

        // life
        public const float Life = 480f, SetDownLimit = 120f, EndAfterLastShell = 3f;

        // signs of a shot on every screen
        public const int DustPuffs = 36;
        public const float DustSeconds = 2f, DustLife = 18f, DustRise = 4f, DustSize = 7f;

        // message line
        public const float LineSeconds = 7f, HoldLineEvery = 6f;
    }
}
