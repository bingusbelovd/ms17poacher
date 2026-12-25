using UnityEngine;

namespace MS17Poacher
{
    /// <summary>The gun is for fields near the enemy, not for the own runway. Own airfields on land only; a carrier deck does not count.</summary>
    internal struct HomeZone
    {
        /// <summary>Within 6 km of the middle of an own airfield: no shots.</summary>
        public bool Silent;
        /// <summary>Inside the airfield's own radius: ends itself after 30 s.</summary>
        public bool Inside;

        /// <summary>Distances are level: a hill beside the runway is no way round the rule.</summary>
        public void Add(Vector3 gun, Vector3 airfield, float radius)
        {
            float x = gun.x - airfield.x, z = gun.z - airfield.z, d = x * x + z * z;
            if (d < GunSettings.SilentRadius * GunSettings.SilentRadius) Silent = true;
            if (radius > 0f && d < radius * radius) { Silent = true; Inside = true; }
        }
    }
}
