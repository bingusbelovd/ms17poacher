using System.Collections.Generic;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Did the load hit too hard? Change of velocity over the last 0.1 s of physics time: the same result for a stop in one physics step and in two, which the stock
    /// ImpactDetector judges differently (run first_02: 2 of 7 broke from the same height). Only velocities are read, so a shift of the world's origin cannot trigger it.
    /// </summary>
    internal sealed class ImpactJudge
    {
        private readonly Queue<KeyValuePair<float, Vector3>> recent = new Queue<KeyValuePair<float, Vector3>>(16);
        private readonly float limit, window;

        public ImpactJudge(float limit = GunSettings.BreakLimit, float window = GunSettings.BreakWindow)
        {
            this.limit = limit;
            this.window = window;
        }

        /// <summary>Largest change so far, m/s.</summary>
        public float Worst { get; private set; }

        /// <summary>One physics step. true = broken.</summary>
        public bool Step(float now, float stepLength, Vector3 velocity)
        {
            recent.Enqueue(new KeyValuePair<float, Vector3>(now, velocity));
            while (recent.Count > 1 && now - recent.Peek().Key > window + 0.5f * stepLength) recent.Dequeue();
            float change = (velocity - recent.Peek().Value).magnitude;
            if (change > Worst) Worst = change;
            return change > limit;
        }
    }
}
