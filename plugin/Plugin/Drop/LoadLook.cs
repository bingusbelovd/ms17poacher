using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Hangs the bundle's meshes on units and mounts, once, on the prefabs. A mesh is found by the name of its object: "gun_tip" is the near model of the node gun_tip, "gun_tip__lod1" and "gun_tip__lod2" its far ones.
    /// <see cref="Wanted"/> is the full list of names; what is missing in the bundle, or in there without a use, is named in the log.
    /// </summary>
    internal static class LoadLook
    {
        public const string Vis = "__vis", Far = "__lod1", Farthest = "__lod2";
        /// <summary>Parts of the screen's height at which the next model takes over; the last one: not drawn any more.</summary>
        private static readonly float[] BoxSteps = { 0.02f, 0.0022f }, DduSteps = { 0.1f, 0.02f, 0.0022f }, RackSteps = { 0.004f };
        private static readonly string[] Buoys = { "buoy_L", "buoy_R" };

        /// <summary>Drawn as parts of the open DDU, each on the node of its name; "body" on the root.</summary>
        public static readonly string[] DduParts = new[] { "body", "leaf_R", "leaf_L", "shell_R", "shell_L", "mast_mid", "mast_top", "gun_turn", "gun_tip", "barrels", "pack_turn", "pack_tip", "pack_lift", "chute_pack", "lug_FR", "lug_FL", "lug_RR", "lug_RL" }
            .Concat(DduLayout.NoseNames()).ToArray();
        private static readonly string[] WithoutFarthest = new[] { "pack_lift", "lug_FR", "lug_FL", "lug_RR", "lug_RL" }.Concat(DduLayout.NoseNames()).ToArray();

        /// <summary>Every object the bundle's prefab of a load must have.</summary>
        public static IEnumerable<string> Wanted(LoadType t)
        {
            yield return "rack";
            yield return "lugs_up";                                                 // hanging in the rack
            yield return "lugs_flat";                                               // on the ground and in a hold
            if (t != LoadType.Ddu)
            {
                foreach (string n in new[] { "box", "box" + Far, "chute_pack" }) yield return n;
                if (t == LoadType.Naval) foreach (string b in Buoys) { yield return b; yield return b + Far; }
                yield break;
            }
            foreach (string s in new[] { "", Far, Farthest }) foreach (string whole in new[] { "closed", "closed_empty" }) yield return whole + s;
            foreach (string s in new[] { Far, Farthest }) foreach (string lugs in new[] { "lugs_up", "lugs_flat" }) yield return lugs + s;
            foreach (string part in DduParts)
            {
                yield return part;
                yield return part + Far;
                if (!WithoutFarthest.Contains(part)) yield return part + Farthest;
            }
        }

        /// <summary>Returns the names that do not fit: "-name" is missing in the bundle, "+name" has no use.</summary>
        public static List<string> Dress(LoadType t, GameObject model, Sprite icon)
        {
            Dictionary<string, Transform> have = model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.gameObject != model).GroupBy(f => f.name).ToDictionary(g => g.Key, g => g.First().transform);
            string[] wanted = Wanted(t).ToArray();
            // the rack has a material of its own and keeps it: it belongs to the aircraft and wears its livery (BoxOnRail)
            foreach (Material m in have.Where(x => x.Key != "rack").SelectMany(x => x.Value.GetComponent<MeshRenderer>().sharedMaterials).Where(m => m != null).Distinct()) m.SetColor("_Color", t.Paint);
            if (icon != null) t.Mount.info.weaponIcon = icon;

            Transform unit = t.Definition.unitPrefab.transform, hook = t.Mount.prefab.transform, load = hook.Find("load");
            var source = new Source(have);
            Levels(hook.Find("rack").gameObject, 1f, RackSteps, source.At(hook.Find("rack"), true, "rack"));
            if (t == LoadType.Ddu)
            {
                Closed(source, load, "closed", "lugs_up", true);
                Transform full = LoadFactory.Node("look_closed", unit, Vector3.zero), empty = LoadFactory.Node("look_empty", unit, Vector3.zero);
                Closed(source, full, "closed", "lugs_flat", true);
                Closed(source, empty, "closed_empty", "lugs_flat", false);
                Open(source, unit);
            }
            else
            {
                Box(source, load, t, "lugs_up");
                Box(source, unit, t, "lugs_flat");
            }
            return wanted.Where(n => !have.ContainsKey(n)).Select(n => "-" + n).Concat(have.Keys.Where(n => !wanted.Contains(n)).Select(n => "+" + n)).ToList();
        }

        private static void Box(Source source, Transform root, LoadType t, string lugs)
        {
            var near = source.At(root, true, "box", "chute_pack", lugs);
            var far = source.At(root, true, "box" + Far);
            if (t == LoadType.Naval)
                foreach (string b in Buoys)
                {
                    Transform at = source.Place(b);
                    if (at == null) continue;
                    Transform buoy = LoadFactory.Node(b, root, at.localPosition);
                    buoy.localScale = BoxSettings.BuoyPacked;
                    near = near.Concat(source.At(buoy, false, b)).ToArray();
                    far = far.Concat(source.At(buoy, false, b + Far)).ToArray();
                }
            Levels(root.gameObject, t.Size.z, BoxSteps, near, far);
        }

        private static void Closed(Source source, Transform root, string whole, string lugs, bool shown)
        {
            Levels(root.gameObject, LoadType.Ddu.Size.z, DduSteps, source.At(root, true, whole, lugs), source.At(root, true, whole + Far, lugs + Far), source.At(root, true, whole + Farthest, lugs + Farthest));
            root.gameObject.SetActive(shown);
        }

        /// <summary>The parts are switched off until the unit opens; a closed one is a single mesh.</summary>
        private static void Open(Source source, Transform unit)
        {
            Dictionary<string, Transform> nodes = unit.GetComponentsInChildren<Transform>(true).GroupBy(x => x.name).ToDictionary(g => g.Key, g => g.First());
            Renderer[] Level(string suffix) => DduParts.SelectMany(p => source.At(p == "body" ? unit : nodes[p], false, p + suffix)).ToArray();
            var levels = new[] { Level(""), Level(Far), Level(Farthest) };
            foreach (Renderer r in levels.SelectMany(x => x)) r.enabled = false;
            Transform group = LoadFactory.Node("look_open", unit, new Vector3(0f, 0.3f, 0f));
            Levels(group.gameObject, 3.3f, DduSteps, levels);
            group.gameObject.SetActive(false);
        }

        private static void Levels(GameObject on, float size, float[] steps, params Renderer[][] levels)
        {
            LODGroup g = on.AddComponent<LODGroup>();
            g.SetLODs(levels.Select((r, i) => new LOD(steps[i], r)).ToArray());
            g.localReferencePoint = Vector3.zero;                                   // by hand: below an inactive object the game's engine has no bounds to measure
            g.size = size;
        }

        /// <summary>For the copy in a transport's hold: the near models that are switched on, whatever is above them.</summary>
        public static IEnumerable<MeshRenderer> Shown(GameObject prefab) => prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled && r.name.EndsWith(Vis, StringComparison.Ordinal) && On(r.transform, prefab.transform));

        private static bool On(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent) if (!t.gameObject.activeSelf) return false;
            return true;
        }

        private sealed class Source
        {
            private readonly Dictionary<string, Transform> have;
            public Source(Dictionary<string, Transform> have) => this.have = have;
            public Transform Place(string name) => have.TryGetValue(name, out Transform t) ? t : null;

            /// <param name="keep">at the place it has in the bundle's prefab; else on the parent's own origin</param>
            public Renderer[] At(Transform parent, bool keep, params string[] names)
            {
                var made = new List<Renderer>();
                foreach (string name in names)
                {
                    Transform from = Place(name);
                    if (from == null) continue;
                    Transform t = LoadFactory.Node(name.Contains("__") ? name : name + Vis, parent, keep ? from.localPosition : Vector3.zero);
                    if (keep) t.localRotation = from.localRotation;
                    t.gameObject.AddComponent<MeshFilter>().sharedMesh = from.GetComponent<MeshFilter>().sharedMesh;
                    MeshRenderer r = t.gameObject.AddComponent<MeshRenderer>();
                    r.sharedMaterials = from.GetComponent<MeshRenderer>().sharedMaterials;
                    made.Add(r);
                }
                return made.ToArray();
            }
        }
    }
}
