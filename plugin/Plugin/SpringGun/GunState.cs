namespace MS17Poacher
{
    internal enum GunPhase { Dropped, Unfolding, Working, Empty, Ended }

    internal enum GunEnd { None, Broken, Destroyed, Sunk, Empty, Old, NeverStood, AtHome, OwnerLeft, Replaced }

    /// <summary>What the server sees of the gun at one moment.</summary>
    internal struct GunFacts
    {
        public float Now;
        /// <summary>Dead: the unit is disabled, whatever did it.</summary>
        public bool Dead, Underwater;
        /// <summary>Standing: the game froze it on firm ground. Unfolded: all pieces arrived, the turret is free.</summary>
        public bool Standing, Unfolded;
        public int Rounds;
        /// <summary>Own shells in the air.</summary>
        public int Shells;
        public bool AtHome, OwnerLeft, Replaced;
    }

    /// <summary>
    /// Dropped, Unfolding, Working, Empty, Ended. Step says once, and only once, why the gun has to be ended; a gun that is already dead goes to Ended without a request.
    /// A gun whose time is up stops firing and waits for its own shells.
    /// Placed: part of the mission, not dropped by a pilot. It has no time limit, may stand on an airfield, and goes only when it is shot or empty.
    /// </summary>
    internal sealed class GunState
    {
        private readonly float born;
        private readonly bool placed;
        private float readyAt = -1f, quietSince = -1f, homeSince = -1f;

        public GunState(float now, bool placed = false) { born = now; this.placed = placed; }

        public GunPhase Phase { get; private set; } = GunPhase.Dropped;
        public GunEnd End { get; private set; }
        /// <summary>The phase is new since the last step.</summary>
        public bool Changed { get; private set; }
        public bool Old { get; private set; }
        public bool MayFire => Phase == GunPhase.Working && !Old;

        /// <summary>Told by the judge, before the damage is done: the next step knows why the gun is dead.</summary>
        public void Broke() { if (Phase != GunPhase.Ended) End = GunEnd.Broken; }

        public GunEnd Step(in GunFacts f)
        {
            GunPhase before = Phase;
            GunEnd request = Phase == GunPhase.Ended ? GunEnd.None : Next(f);
            if (request != GunEnd.None) { End = request; Phase = GunPhase.Ended; }
            Changed = Phase != before;
            return request;
        }

        private GunEnd Next(in GunFacts f)
        {
            if (f.Dead)
            {
                if (End == GunEnd.None) End = f.Underwater ? GunEnd.Sunk : GunEnd.Destroyed;
                Phase = GunPhase.Ended;
                return GunEnd.None;
            }
            if (f.OwnerLeft) return GunEnd.OwnerLeft;
            if (f.Replaced) return GunEnd.Replaced;

            homeSince = f.Standing && f.AtHome && !placed ? homeSince < 0f ? f.Now : homeSince : -1f;
            if (homeSince >= 0f && f.Now - homeSince >= GunSettings.EndAtHomeAfter) return GunEnd.AtHome;

            if (!f.Standing) { if (Phase != GunPhase.Empty) Phase = GunPhase.Dropped; }
            else if (!f.Unfolded) { if (Phase != GunPhase.Empty) Phase = GunPhase.Unfolding; }
            else if (Phase != GunPhase.Empty)
            {
                Phase = GunPhase.Working;
                if (readyAt < 0f) readyAt = f.Now;
            }
            if (readyAt < 0f) return !placed && f.Now - born > GunSettings.SetDownLimit ? GunEnd.NeverStood : GunEnd.None;

            if (f.Rounds <= 0) Phase = GunPhase.Empty;
            Old = !placed && f.Now - readyAt > GunSettings.Life;
            quietSince = f.Shells > 0 ? -1f : quietSince < 0f ? f.Now : quietSince;
            bool quiet = quietSince >= 0f && f.Now - quietSince >= GunSettings.EndAfterLastShell;
            if (Phase == GunPhase.Empty && quiet) return GunEnd.Empty;
            return Old && quiet ? GunEnd.Old : GunEnd.None;
        }
    }
}
