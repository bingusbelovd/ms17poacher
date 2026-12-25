using System;
using System.Collections.Generic;

namespace MS17Poacher
{
    /// <summary>Why the gun does not fire, or why it does not take a certain target.</summary>
    internal enum HoldReason { None, NoneInSight, NotVehicle, TooFar, TooClose, TooSteep, TooFast, NotSeen, UnderFire, BehindRise, WaitsForPilot, NearAirfield, NotEnemy }

    /// <summary>One unit as the rule sees it.</summary>
    internal struct Candidate
    {
        /// <summary>The caller's number for this unit.</summary>
        public int Id;
        public bool Vehicle, Enemy, Lit;
        /// <summary>m; Height = target minus gun.</summary>
        public float Range, Height, Speed;
        /// <summary>Seconds since anybody of the own side last saw it.</summary>
        public float SeenAge;
        /// <summary>Place in the owner's target list, 0 = newest; -1 = not in it.</summary>
        public int Mark;
        public float Value;
        /// <summary>Shells of all guns of the own side that are on their way to it.</summary>
        public int Shells;
    }

    internal struct Choice
    {
        /// <summary>Candidate.Id, or -1 = hold fire.</summary>
        public int Id;
        public bool Lit, Marked;
        /// <summary>Set when Id is -1.</summary>
        public HoldReason Why;
    }

    /// <summary>
    /// Enemy ground vehicles only. First one that is lit by a laser, the owner's marks before others, newest mark first. Then one that somebody of the own side saw within the last 10 s:
    /// the owner's marks first, then the dearest, then the nearest. A target that is only known from earlier is never taken, nor one with a shell on its way or behind a rise. The gun stays with
    /// its target until that changes, so that it does not swing to and fro.
    /// </summary>
    internal static class TargetRule
    {
        /// <summary>None = the gun may fire at it. The check for a rise costs a ray and comes last, in <see cref="Choose"/>.</summary>
        public static HoldReason Check(in Candidate c)
        {
            if (!c.Vehicle) return HoldReason.NotVehicle;
            if (!c.Enemy) return HoldReason.NotEnemy;
            if (c.Range < GunSettings.MinRange) return HoldReason.TooClose;
            if (c.Range > GunSettings.MaxRange) return HoldReason.TooFar;
            if (Math.Abs(c.Height) > GunSettings.MaxSlope * c.Range) return HoldReason.TooSteep;
            if (c.Speed > GunSettings.MaxTargetSpeed) return HoldReason.TooFast;
            if (c.Shells >= GunSettings.ShellsPerTarget) return HoldReason.UnderFire;
            if (!c.Lit && c.SeenAge > GunSettings.SeenWithin) return HoldReason.NotSeen;
            return HoldReason.None;
        }

        /// <param name="current">Id of the present target, -1 = none</param>
        /// <param name="waitForPilot">only lit and marked targets</param>
        /// <param name="behindRise">by Id; asked as rarely as possible</param>
        public static Choice Choose(List<Candidate> all, int current, bool waitForPilot, Func<int, bool> behindRise)
        {
            var fit = new List<Candidate>();
            Candidate? now = null, newest = null;
            foreach (Candidate c in all)
            {
                if (c.Mark >= 0 && (newest == null || c.Mark < newest.Value.Mark)) newest = c;
                if (Check(c) != HoldReason.None) continue;
                fit.Add(c);
                if (c.Id == current) now = c;
            }

            if (now is Candidate n && n.Lit && !behindRise(n.Id)) return Take(n);
            fit.Sort(Order);
            bool rise = false, unmarked = false;
            int markBehindRise = -1;
            foreach (Candidate c in fit)
            {
                // sorted: lit ones come first, so here nothing lit is left and the present target may stay
                if (!c.Lit && now is Candidate stay && (!waitForPilot || stay.Mark >= 0) && !behindRise(stay.Id)) return Take(stay);
                if (!c.Lit) now = null;
                if (!c.Lit && c.Mark < 0 && waitForPilot) { unmarked = true; continue; }
                if (!behindRise(c.Id)) return Take(c);
                rise = true;
                if (c.Mark >= 0 && markBehindRise < 0) markBehindRise = c.Id;
            }

            HoldReason why = HoldReason.NoneInSight;
            if (newest is Candidate m)
            {
                why = m.Id == markBehindRise ? HoldReason.BehindRise : Check(m);
                if (why == HoldReason.NotEnemy) why = HoldReason.NoneInSight;
                if (why == HoldReason.None) why = HoldReason.BehindRise;
            }
            else if (waitForPilot && (unmarked || fit.Count == 0)) why = HoldReason.WaitsForPilot;
            else if (rise) why = HoldReason.BehindRise;
            return new Choice { Id = -1, Why = why };
        }

        private static Choice Take(in Candidate c) => new Choice { Id = c.Id, Lit = c.Lit, Marked = c.Mark >= 0 };

        private static int Order(Candidate a, Candidate b)
        {
            if (a.Lit != b.Lit) return a.Lit ? -1 : 1;
            bool x = a.Mark >= 0, y = b.Mark >= 0;
            if (x != y) return x ? -1 : 1;
            if (x && a.Mark != b.Mark) return a.Mark.CompareTo(b.Mark);
            int byValue = b.Value.CompareTo(a.Value);
            if (byValue != 0) return byValue;
            int byRange = a.Range.CompareTo(b.Range);
            return byRange != 0 ? byRange : a.Id.CompareTo(b.Id);
        }
    }

    /// <summary>
    /// Switched off (GunSettings.WaitForPilot = 0): the gun never waits. With a time set, it gives its owner that long to choose, as long as they are alive and within 15 km. The clock starts when the gun is ready, and again after every shot at a lit or marked target and
    /// with every new mark. Once it had to choose by itself it goes on without waiting, until the owner marks something.
    /// </summary>
    internal sealed class PilotWait
    {
        private float since;
        private bool alone;

        public void Ready(float now) { since = now; alone = false; }
        public void NewMark(float now) { since = now; alone = false; }

        public void Fired(float now, bool chosenByPilot)
        {
            alone = !chosenByPilot;
            since = now;
        }

        public bool Waits(float now, bool pilotNear) => pilotNear && !alone && now - since < GunSettings.WaitForPilot;
    }
}
