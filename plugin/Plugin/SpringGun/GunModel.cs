using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The visible gun: one transform per piece of springgun_data.json, each with a child "&lt;piece&gt;__vis" that carries the mesh. Stand-in boxes first; <see cref="Dress"/> puts in the
    /// meshes of the bundle's prefab as soon as it is loaded. That prefab needs the piece names, the folded pose and its origin on the ground under the middle. Only meshes and materials are
    /// taken: scripts, colliders and far models (__lod1, __lod2) in it are not used.
    /// </summary>
    internal static class GunModel
    {
        private const string Vis = "__vis";
        private static Mesh cube;
        private static Material paint;

        /// <summary>The bundle's prefab, null until it is there.</summary>
        public static GameObject Real { get; set; }

        /// <summary>Own copy of a stock material for the stand-in boxes; none on a server without graphics.</summary>
        public static void Paint(Material stock)
        {
            if (paint == null && stock != null) paint = new Material(stock) { name = "springgun_standin", hideFlags = HideFlags.HideAndDontSave };
        }

        /// <summary>Builds the folded gun below a frame whose origin is the ground under the middle. given = game objects that must carry a piece, because stock components sit on them.</summary>
        public static Dictionary<string, Transform> Build(Transform frame, GunData data, Dictionary<string, Transform> given)
        {
            var made = new Dictionary<string, Transform>();
            foreach (GunData.Piece p in data.pieces)
            {
                if (given == null || !given.TryGetValue(p.name, out Transform t)) t = new GameObject().transform;
                t.name = p.name;
                t.SetParent(string.IsNullOrEmpty(p.parent) ? frame : made[p.parent], false);
                t.localPosition = GunData.V(p.position);
                t.localEulerAngles = GunData.V(p.stowed);
                t.localScale = Vector3.one;
                made[p.name] = t;
            }
            foreach (GunData.Piece p in data.pieces) Box(made[p.name], p, frame);
            return made;
        }

        /// <summary>The pieces of the broken gun below a frame on the ground, with the bundle's meshes or as boxes.</summary>
        public static void BuildBroken(Transform frame, GunData data)
        {
            foreach (GunData.Piece p in data.broken)
            {
                Transform t = new GameObject(p.name).transform;
                t.SetParent(frame, false);
                Box(t, p, frame);
            }
            if (Real != null) Dress(frame, data.broken);
        }

        private static void Box(Transform piece, GunData.Piece p, Transform frame)
        {
            Transform v = new GameObject(p.name + Vis).transform;
            v.SetParent(piece, false);
            v.SetPositionAndRotation(frame.TransformPoint(GunData.V(p.boxCentre)), frame.rotation);
            v.localScale = GunData.V(p.boxSize);
            v.gameObject.AddComponent<MeshFilter>().sharedMesh = Cube();
            MeshRenderer r = v.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = paint;
            r.enabled = paint != null;
        }

        /// <summary>Replaces boxes by the meshes of <see cref="Real"/>. The gun below frame must be folded. Returns the names that the prefab does not have; their boxes stay.</summary>
        public static List<string> Dress(Transform frame, IEnumerable<GunData.Piece> pieces)
        {
            var missing = new List<string>();
            Transform real = Real.transform;
            Dictionary<string, Transform> have = ByName(real), own = ByName(frame);
            foreach (GunData.Piece p in pieces)
            {
                if (!own.TryGetValue(p.name + Vis, out Transform v)) continue;
                have.TryGetValue(p.name, out Transform source);
                MeshFilter mesh = source != null ? source.GetComponent<MeshFilter>() : null;
                MeshRenderer look = source != null ? source.GetComponent<MeshRenderer>() : null;
                if (mesh == null || mesh.sharedMesh == null || look == null) { missing.Add(p.name); continue; }
                v.SetPositionAndRotation(frame.TransformPoint(real.InverseTransformPoint(source.position)), frame.rotation * Quaternion.Inverse(real.rotation) * source.rotation);
                v.localScale = source.lossyScale;
                v.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                MeshRenderer r = v.GetComponent<MeshRenderer>();
                r.sharedMaterials = look.sharedMaterials;
                r.enabled = true;
            }
            return missing;
        }

        /// <summary>First object of every name at or below root, inactive ones too.</summary>
        public static Dictionary<string, Transform> ByName(Transform root) =>
            root.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());

        public static Renderer Look(Dictionary<string, Transform> byName, string piece) =>
            piece != null && byName.TryGetValue(piece + Vis, out Transform t) ? t.GetComponent<Renderer>() : null;

        private static Mesh Cube()
        {
            if (cube != null) return cube;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            foreach (Vector3 up in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                Vector3 a = new Vector3(up.y, up.z, up.x), b = Vector3.Cross(up, a);
                int i = v.Count;
                v.AddRange(new[] { 0.5f * (up - a - b), 0.5f * (up + a - b), 0.5f * (up + a + b), 0.5f * (up - a + b) });
                for (int k = 0; k < 4; k++) n.Add(up);
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            cube = new Mesh { name = "springgun_box", hideFlags = HideFlags.HideAndDontSave };
            cube.SetVertices(v);
            cube.SetNormals(n);
            cube.SetUVs(0, v.Select(p => new Vector2(p.x + p.y, p.z + p.y)).ToList());
            cube.SetTriangles(t, 0);
            cube.RecalculateTangents();
            cube.RecalculateBounds();
            return cube;
        }

        /// <summary>The solid shape of the sled: the outline of the data file, full width, convex, round the unit's pivot. One shape on purpose: the game counts a blast once per collider.</summary>
        public static Mesh Hull(GunData data)
        {
            int n = data.hullSide.Length;
            float w = 0.5f * data.hullWidth;
            var v = new Vector3[2 * n];
            for (int i = 0; i < n; i++)
            {
                v[i] = new Vector3(-w, data.hullSide[i][1], data.hullSide[i][0]);
                v[n + i] = new Vector3(w, data.hullSide[i][1], data.hullSide[i][0]);
            }
            var t = new List<int>();
            for (int i = 1; i < n - 1; i++) { t.AddRange(new[] { 0, i + 1, i }); t.AddRange(new[] { n, n + i, n + i + 1 }); }
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; t.AddRange(new[] { i, j, n + i }); t.AddRange(new[] { j, n + j, n + i }); }
            var m = new Mesh { name = "springgun_hull", hideFlags = HideFlags.HideAndDontSave, vertices = v, triangles = t.ToArray() };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
