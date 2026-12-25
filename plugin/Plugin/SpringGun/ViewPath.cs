using System;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Where a client shows a load that was just released. Pure maths on global positions, tested offline on the host's recordings.
    /// First the load's own fall from the aircraft as this client sees it (release point and velocity, gravity, chute, ground, slide); from 0.5 to 1.5 s after the release this
    /// passes over into the server's snapshots. Those are continued with the full velocity of the last two from the moment they arrived, not with the game's network clock: the stock
    /// view halves that velocity, stands still until it has enough snapshots, and follows a clock that runs up to 2 s ahead when the host loses game time.
    /// </summary>
    internal sealed class ViewPath
    {
        public const float BlendFrom = 0.5f, BlendFor = 1f, RestHeight = 0.48f;

        public float ChuteDrag = GunSettings.UseChute ? GunSettings.ChuteDrag : 0f;

        private bool released, down, hasNet;
        private Vector3 p, v, net, netV;
        private float age, broken, arrived;
        private int snapshots;
        private double time1, time2;
        private Vector3 snap1, snap2;

        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }
        /// <summary>0 = only the local fall, 1 = only the server.</summary>
        public float Weight { get; private set; }
        public float Age => age;
        public bool Released => released;
        public bool Down => down;
        public bool Usable => released || snapshots > 1;

        public void Release(Vector3 position, Vector3 velocity)
        {
            released = true;
            Position = p = position;
            Velocity = v = velocity;
        }

        public void Snapshot(double serverTime, Vector3 position, float now)
        {
            if (snapshots > 0 && serverTime <= time2) return;
            time1 = time2;
            snap1 = snap2;
            time2 = serverTime;
            snap2 = position;
            arrived = now;
            snapshots++;
        }

        /// <param name="ground">height of the ground under a global position; float.NegativeInfinity = none</param>
        /// <param name="halfTrip">half the round trip time: so old is a snapshot when it arrives</param>
        public void Step(float dt, float now, float halfTrip, Func<Vector3, float> ground, bool isBroken)
        {
            age += dt;
            if (released) Fall(dt, ground);
            if (snapshots > 1) Server(dt, now, halfTrip, ground);
            // Broken on the server: the server's body at once (0.1 s), whatever the local fall would like to show.
            if (isBroken) broken = Mathf.Min(1f, broken + dt / 0.1f);
            float w = Mathf.Clamp01((age - BlendFrom) / BlendFor);
            w = Mathf.Max(w * w * (3f - 2f * w), broken);
            Weight = !released ? 1f : snapshots > 1 ? w : 0f;
            Position = p + (net - p) * Weight;
            Velocity = v + (netV - v) * Weight;
        }

        private void Fall(float dt, Func<Vector3, float> ground)
        {
            float open = age > GunSettings.ChuteDelay ? Mathf.Clamp(0.1f + 0.9f * (age - GunSettings.ChuteDelay), 0.1f, 1f) : 0f, speed = v.magnitude;
            float brake = ChuteDrag * open * speed / GunSettings.Mass + (down ? GunSettings.Friction * 9.81f : 0f);
            if (speed > 0.01f) v *= Mathf.Max(0f, 1f - brake * dt / speed);
            if (!down) v.y -= 9.81f * dt;
            p += v * dt;
            float floor = ground(p) + RestHeight;
            if (!down && p.y > floor) return;
            if (float.IsNegativeInfinity(floor)) return;
            down = true;
            v.y = 0f;
            p.y = floor;
        }

        private void Server(float dt, float now, float halfTrip, Func<Vector3, float> ground)
        {
            float between = (float)(time2 - time1), since = Mathf.Min(now - arrived, 0.4f) + Mathf.Min(halfTrip, 0.2f);
            netV = (snap2 - snap1) / Mathf.Max(between, 0.01f);
            float floor = ground(snap2) + RestHeight;
            bool falling = snap2.y > floor + 0.3f;
            if (falling) netV.y -= 9.81f * (0.5f * between + since);        // the difference of two snapshots is the velocity half way between them
            else netV.y = 0f;
            Vector3 target = snap2 + netV * since;
            if (falling) target.y += 4.905f * since * since;
            float under = ground(target) + RestHeight;
            if (target.y < under) target.y = under;
            if (!hasNet) { hasNet = true; net = target; return; }
            net += netV * dt;
            net += (target - net) * (1f - Mathf.Exp(-8f * dt));
            if (net.y < under) net.y = under;
        }
    }
}
