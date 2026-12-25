using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The load starts inside the collision hull of the aircraft that carries it. Collisions between the two are ignored from the spawn call on, until the two are clear of each other, not for a
    /// fixed time. Without this: 13 g on the aircraft (run overlap_01).
    /// </summary>
    internal sealed class CarrierClear
    {
        private readonly List<Collider> load, carrier;

        public CarrierClear(Unit load, Unit carrier)
        {
            this.load = load.GetComponentsInChildren<Collider>(true).Where(Live).ToList();
            // the game takes the parts of an aircraft out of its hierarchy (AeroPart.CreateRB), so its children alone are not all of it
            this.carrier = carrier.partLookup.Where(p => p != null).Select(p => p.transform).Concat(new[] { carrier.transform })
                .SelectMany(t => t.GetComponentsInChildren<Collider>(true)).Where(Live).Distinct().ToList();
            Ignore(true);
        }

        public bool Done { get; private set; }

        private static bool Live(Collider c) => c != null && c.enabled && c.gameObject.activeInHierarchy && !c.isTrigger;

        private void Ignore(bool ignore)
        {
            foreach (Collider a in load)
                foreach (Collider b in carrier)
                    if (Live(a) && Live(b)) Physics.IgnoreCollision(a, b, ignore);
        }

        /// <summary>One physics step. Switches the collisions on again as soon as there is air between load and carrier.</summary>
        public void Step()
        {
            if (Done) return;
            foreach (Collider a in load)
            {
                if (!Live(a)) continue;
                Bounds box = a.bounds;
                box.Expand(2f * GunSettings.ClearGap);
                foreach (Collider b in carrier)
                    if (Live(b) && box.Intersects(b.bounds)) return;
            }
            End();
        }

        /// <summary>Collisions on again, whatever the distance.</summary>
        public void End()
        {
            if (Done) return;
            Done = true;
            Ignore(false);
        }
    }
}
