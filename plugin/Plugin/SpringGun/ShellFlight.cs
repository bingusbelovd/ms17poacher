using UnityEngine;

namespace MS17Poacher
{
    /// <summary>How the game's guided 155 mm shell flies from this gun's shorter barrel. Elevation as in AimSolver.GetAimVector, times measured in the game.</summary>
    internal static class ShellFlight
    {
        private static readonly float[] Ranges = { 4000f, 6000f, 8000f, 10000f, 12000f, 14000f, 15000f }, Times = { 9.7f, 15.9f, 24.3f, 38f, 45.5f, 54.6f, 60f };

        /// <summary>Radians over the horizon.</summary>
        public static float Elevation(float range)
        {
            float stretched = range * (1.5f + Mathf.Clamp01(range / GunSettings.MaxRange));
            return 0.5f * Mathf.Asin(Mathf.Min(stretched * 9.81f / (GunSettings.MuzzleVelocity * GunSettings.MuzzleVelocity), 1f));
        }

        public static float Seconds(float range)
        {
            if (range <= Ranges[0]) return Times[0] * range / Ranges[0];
            for (int i = 1; i < Ranges.Length; i++)
                if (range <= Ranges[i]) return Mathf.Lerp(Times[i - 1], Times[i], (range - Ranges[i - 1]) / (Ranges[i] - Ranges[i - 1]));
            return Times[Times.Length - 1];
        }

        /// <summary>Direction from the target back along the shell's last kilometre, a little flatter. In tests a 45 m rise there took three of four shells.</summary>
        public static Vector3 BackAlongFall(Vector3 gun, Vector3 target)
        {
            Vector3 back = gun - target;
            back.y = 0f;
            float range = back.magnitude;
            if (range < 1f) return Vector3.up;
            float up = Elevation(range) - GunSettings.RiseMargin * Mathf.Deg2Rad;
            return back / range * Mathf.Cos(up) + Vector3.up * Mathf.Sin(up);
        }
    }
}
