using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MS17Poacher
{
    public enum ClampState
    {
        /// <summary>At the load, arms down on its sled.</summary>
        Closed,
        /// <summary>At the load, arms up: it is free.</summary>
        Open,
        /// <summary>At the bow, arms up: nothing of our own in the gap. The pose of the prefab.</summary>
        Forward
    }

    /// <summary>
    /// The four yellow clamps on the rails of the gap. Looks only: no physics, no network, no game state, so every machine, the hangar preview
    /// and the encyclopedia can run it. Whoever knows what hangs in the gap calls <see cref="Set"/> on each machine.
    /// The arms always rise before the carriages run, and come down only after they have arrived.
    /// A carriage belongs to the part whose rail it stands on: it leaves with that part, and never runs onto one that is gone.
    /// </summary>
    public sealed class LaneClamps
    {
        private const float ArmTime = 0.45f, RunSpeed = 3f, RunAcceleration = 4f;

        private sealed class Segment
        {
            public Transform host;
            public UnitPart part;
            public Vector3 from, to;                    // in the host
            public Quaternion rotation;
            public float start, length;                 // m along the rail, from the stern
            public bool Gone => host == null || part != null && part.IsDetached();
        }

        private sealed class Clamp
        {
            public Transform carriage, arm, strut;
            public Quaternion armUp, strutUp;
            public List<Segment> rail;
            public Segment on;
            public float at, bow, load;                 // m along the rail: now, at the bow, at the load
        }

        private readonly List<Clamp> clamps = new List<Clamp>();
        private float raised = 1f, speed;

        public ClampState State { get; private set; } = ClampState.Forward;
        public bool Moving { get; private set; }

        /// <summary>Call while the parts still hang in the prefab's tree, that is in Awake of the aircraft.</summary>
        public static LaneClamps Create(Runtime.LaneClamps data)
        {
            if (data == null) return null;
            var made = new LaneClamps();
            Transform aircraft = data.transform;
            List<Segment> right = Rail(data.railRight, aircraft), left = Rail(data.railLeft, aircraft);
            for (int i = 0; i < data.carriages.Length; i++)
            {
                Transform carriage = data.carriages[i];
                var c = new Clamp { carriage = carriage, arm = data.arms[i], strut = data.struts[i], rail = aircraft.InverseTransformPoint(carriage.position).x > 0f ? right : left };
                c.armUp = c.arm.localRotation;
                c.strutUp = c.strut.localRotation;
                c.on = c.rail.OrderBy(s => Vector3.Distance(carriage.position, s.host.TransformPoint(Vector3.Lerp(s.from, s.to, Along(s, carriage.position) / s.length)))).First();
                c.at = c.bow = c.on.start + Along(c.on, carriage.position);
                c.load = c.bow - data.closedBack[i];
                made.clamps.Add(c);
            }
            return made;
        }

        private static List<Segment> Rail(Transform[] points, Transform aircraft)
        {
            var rail = new List<Segment>();
            float start = 0f;
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Transform host = points[i].parent;
                var s = new Segment { host = host, part = host.GetComponent<UnitPart>(), from = points[i].localPosition, to = host.InverseTransformPoint(points[i + 1].position), rotation = Quaternion.Inverse(host.rotation) * aircraft.rotation, start = start };
                s.length = Vector3.Distance(s.from, s.to);
                start += s.length;
                rail.Add(s);
            }
            return rail;
        }

        private static float Along(Segment s, Vector3 world) => Mathf.Clamp(Vector3.Dot(s.host.InverseTransformPoint(world) - s.from, (s.to - s.from) / s.length), 0f, s.length);

        /// <param name="atOnce">No movement: for a spawn, the hangar preview, or a player who joins later.</param>
        public void Set(ClampState state, bool atOnce = false)
        {
            if (state != State) speed = 0f;
            State = state;
            Moving = true;
            if (!atOnce) return;
            raised = state == ClampState.Closed ? 0f : 1f;
            foreach (Clamp c in clamps) Place(c, state == ClampState.Forward ? c.bow : c.load);
            Arms();
            Moving = false;
        }

        /// <summary>Once per frame; costs nothing while nothing moves.</summary>
        public void Tick(float dt)
        {
            if (!Moving) return;
            bool away = clamps.Any(c => c.at != Goal(c));
            float wanted = State == ClampState.Closed && !away ? 0f : 1f;
            if (raised != wanted)
            {
                raised = Mathf.MoveTowards(raised, wanted, dt / ArmTime);
                Arms();
                return;
            }
            if (!away)
            {
                Moving = false;
                return;
            }
            speed = Mathf.Min(RunSpeed, speed + RunAcceleration * dt);
            foreach (Clamp c in clamps)
            {
                float goal = Goal(c), braking = Mathf.Sqrt(2f * RunAcceleration * Mathf.Abs(goal - c.at)) + 0.02f;
                Place(c, Mathf.MoveTowards(c.at, goal, Mathf.Min(speed, braking) * dt));
            }
        }

        private float Goal(Clamp c) => c.carriage == null || c.on.Gone ? c.at : State == ClampState.Forward ? c.bow : c.load;

        private static void Place(Clamp c, float at)
        {
            if (c.carriage == null || c.on.Gone) return;
            Segment next = c.rail.LastOrDefault(s => s.start <= at) ?? c.rail[0];
            int a = c.rail.IndexOf(c.on), b = c.rail.IndexOf(next);
            if (c.rail.Skip(Mathf.Min(a, b)).Take(Mathf.Abs(a - b) + 1).Any(s => s.Gone))
            {
                // the rail ends here now: this is the place it keeps
                c.bow = c.load = c.at;
                return;
            }
            if (next.host != c.on.host) c.carriage.SetParent(next.host, true);
            c.on = next;
            c.at = at;
            c.carriage.localPosition = Vector3.LerpUnclamped(next.from, next.to, (at - next.start) / next.length);
            c.carriage.localRotation = next.rotation;
        }

        private void Arms()
        {
            float t = Mathf.SmoothStep(0f, 1f, raised);
            foreach (Clamp c in clamps)
            {
                if (c.arm != null) c.arm.localRotation = Quaternion.Slerp(Quaternion.identity, c.armUp, t);
                if (c.strut != null) c.strut.localRotation = Quaternion.Slerp(Quaternion.identity, c.strutUp, t);
            }
        }
    }
}
