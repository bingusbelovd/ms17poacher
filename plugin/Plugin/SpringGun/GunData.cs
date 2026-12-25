using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Names, pivots, poses and times of the model: springgun_data.json, embedded in the plugin and made from the pivot table. Unity frame. A changed model needs a new
    /// file, not new code.
    /// </summary>
    internal sealed class GunData
    {
#pragma warning disable CS0649      // the JSON reader fills these fields
        public sealed class Piece
        {
            public string name, parent;
            public float[] position;
            /// <summary>Local Euler angles, folded and at work; rate = 1 / seconds. A piece without a rate does not unfold.</summary>
            public float[] stowed, deployed;
            public float rate;
            /// <summary>Stand-in box in the frame of the whole folded gun.</summary>
            public float[] boxCentre, boxSize;

            public bool Moves => rate > 0f;
        }

        public string model;
        public float pivotHeight, hullWidth, elevationMax, recoil;
        public float[] hang, size, muzzle, uprightCentre, uprightSize, chute;
        public float[][] hullSide;
        public string root, turntable, cradle, tube, lid;
        public string[] rounds;
        public Piece[] pieces, broken;
#pragma warning restore CS0649

        public static Vector3 V(float[] a) => a == null ? Vector3.zero : new Vector3(a[0], a[1], a[2]);

        public Piece Get(string name) => pieces.FirstOrDefault(p => p.name == name);
        /// <summary>Seconds until the last piece has arrived.</summary>
        public float UnfoldSeconds => pieces.Where(p => p.Moves).Max(p => 1f / p.rate);

        public static GunData Embedded()
        {
            System.Reflection.Assembly own = typeof(GunData).Assembly;
            string name = own.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("springgun_data.json", StringComparison.Ordinal));
            if (name == null) throw new InvalidOperationException("springgun_data.json is not embedded in the plugin (EmbeddedResource in Plugin.csproj)");
            using (var reader = new StreamReader(own.GetManifestResourceStream(name))) return Parse(reader.ReadToEnd());
        }

        /// <summary>Throws with a readable reason if the file does not describe a working gun.</summary>
        public static GunData Parse(string json)
        {
            GunData d = JsonConvert.DeserializeObject<GunData>(json) ?? throw new InvalidDataException("springgun_data.json is empty");
            void Need(bool ok, string what) { if (!ok) throw new InvalidDataException("springgun_data.json: " + what); }
            bool Triple(float[] a) => a != null && a.Length == 3;

            Need(d.pieces != null && d.pieces.Length > 0, "no pieces");
            Need(Triple(d.hang) && Triple(d.size) && Triple(d.muzzle) && Triple(d.uprightCentre) && Triple(d.uprightSize) && Triple(d.chute), "a position or size has not three numbers");
            Need(d.hullWidth > 0f && d.hullSide != null && d.hullSide.Length >= 3 && d.hullSide.All(p => p != null && p.Length == 2), "hull outline");
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (Piece p in d.pieces)
            {
                Need(!string.IsNullOrEmpty(p.name) && !known.Contains(p.name), $"piece name '{p.name}' is empty or used twice");
                Need(p.name == d.root ? string.IsNullOrEmpty(p.parent) : known.Contains(p.parent ?? ""), $"{p.name}: its parent '{p.parent}' must be listed before it");
                Need(Triple(p.position) && Triple(p.boxCentre) && Triple(p.boxSize), $"{p.name}: position or box");
                Need(!p.Moves || Triple(p.stowed) && Triple(p.deployed), $"{p.name}: angles");
                known.Add(p.name);
            }
            foreach (string role in new[] { d.root, d.turntable, d.cradle, d.tube }) Need(role != null && known.Contains(role), $"piece '{role}' is missing");
            Need(d.Get(d.tube).parent == d.cradle && V(d.Get(d.tube).position) == Vector3.zero, "the tube must hang on the cradle with the same origin (Gun.recoilTransform)");
            Need(!d.Get(d.turntable).Moves && !d.Get(d.cradle).Moves, "turntable and cradle belong to the turret and must not unfold by themselves");
            Need(d.pieces.Any(p => p.Moves), "no piece unfolds");
            Need(d.rounds != null && d.rounds.All(known.Contains), "a round is not among the pieces");
            Need(d.elevationMax > 45f, "the gun needs at least 45 degrees of elevation to reach 15 km");
            foreach (Piece p in d.broken ?? (d.broken = new Piece[0])) Need(!string.IsNullOrEmpty(p.name) && Triple(p.boxCentre) && Triple(p.boxSize), $"broken piece '{p.name}'");
            return d;
        }
    }
}
