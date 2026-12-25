namespace MS17Poacher
{
    /// <summary>Every text a player reads. Short, plain English.</summary>
    internal static class GunTexts
    {
        public const string Name = "SG-155 Spring Gun", ShortName = "SG-155", RoundName = "155 mm guided shell";
        /// <summary>Starts every line to the owner. Our client code knows its lines by it and shows them in the HUD instead of the chat.</summary>
        public const string Prefix = "Spring Gun: ";

        // as long as the game's own: one to three sentences, units without a space. Everything else the owner is told when it happens
        public const string MountText =
            "A 155mm gun on a sled, released in level flight at 4m and 60m/s over an open field. It unfolds and fires eight guided shells at vehicles 4 to 15km away. Laser designation is needed for reliable hits.";

        public const string UnitText =
            "An uncrewed 155mm gun on a sled, set down in the field by the MS-17 Poacher. It engages vehicles at ranges of 4 to 15km with eight guided shells and destroys itself once they are spent.";

        // events
        public const string Down = "down in one piece, unfolding";
        public static string Broke(float change) => $"broken, hit the ground too hard ({change:0} m/s, limit {GunSettings.BreakLimit:0}). Let go lower, at about 4 m";
        public static string Ready(int rounds) => $"ready, {rounds} rounds. Vehicles only, {GunSettings.MinRange / 1000f:0} to {GunSettings.MaxRange / 1000f:0} km";
        public static string Shot(string target, int left, float splash, bool lit) =>
            $"shot at {target}, splash in {splash:0} s, {(left == 0 ? "no rounds" : left == 1 ? "1 round" : left + " rounds")} left{(lit ? ". Keep the laser on it" : "")}";
        public const string Revealed = "the enemy now knows where it stands";

        public static string Holds(HoldReason why)
        {
            switch (why)
            {
                case HoldReason.NotVehicle: return "holds fire, vehicles only";
                case HoldReason.TooFar: return "holds fire, your target is out of range (15 km)";
                case HoldReason.TooClose: return "holds fire, your target is too close (under 4 km)";
                case HoldReason.TooSteep: return "holds fire, your target is too far above or below the gun";
                case HoldReason.TooFast: return "holds fire, your target moves too fast";
                case HoldReason.BehindRise: return "holds fire, the target is behind a rise";
                case HoldReason.NotSeen: return "holds fire, nobody sees your target";
                case HoldReason.UnderFire: return "holds fire, a shell is already on its way to your target";
                case HoldReason.WaitsForPilot: return "waiting for your target. Select a vehicle";
                case HoldReason.NearAirfield: return "silent, too close to your own airfield (6 km)";
                default: return "holds fire, no enemy vehicle in sight";
            }
        }

        public static string Ends(GunEnd why)
        {
            switch (why)
            {
                case GunEnd.Empty: return "empty, destroys itself";
                case GunEnd.Old: return "its time is up, destroys itself";
                case GunEnd.NeverStood: return "found no firm ground, destroys itself";
                case GunEnd.AtHome: return "removed, it stood on your own airfield";
                case GunEnd.Replaced: return "the older gun destroys itself, one per pilot";
                case GunEnd.Destroyed: return "destroyed";
                case GunEnd.Sunk: return "lost in the water";
                default: return "";
            }
        }
    }
}
