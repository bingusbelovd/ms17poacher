using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MS17Poacher.Runtime;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The aircraft's side of the Spring Gun: which coat it wears, its far models and the beam that gives way to it. Rules and behaviour of the gun are in the folder SpringGun. The gun is in no prepared load:
    /// the aircraft's data file, which cannot name it, says what a player or an AI aircraft starts with, and the patches that take the gun out of the game's random loads are in SpringGun\GunPatches.cs.
    /// </summary>
    internal static class GunDress
    {
        private const string Vis = "__vis";                     // GunModel puts every mesh on "<piece>__vis"
        private const float Near = 0.08f, Middle = 0.022f, Cull = 0.0005f;

        /// <summary>m2 on the root while it hangs. The game takes it off again at the release.</summary>
        private const float LoadDrag = 0.45f;

        private static SpringGunPaint paint;
        private static Dictionary<string, Transform> real;

        public static bool Ready => paint != null;

        /// <summary>After SpringGun.OnBundleReady. Without the gun, or without its model in the bundle, nothing happens.</summary>
        public static void OnBundleReady()
        {
            if (!SpringGun.On || !GunFactory.Ready) return;
            // before anything can be spawned: the game adds and removes the value it reads from the mount at that moment
            WeaponMount mount = Encyclopedia.WeaponLookup != null && Encyclopedia.WeaponLookup.TryGetValue(GunSettings.MountKey, out WeaponMount found) ? found : GunFactory.Mount;
            mount.drag = LoadDrag;
            mount.emptyDrag = 0f;
            if (GunModel.Real != null && !GameManager.IsHeadless)
            {
                real = GunModel.ByName(GunModel.Real.transform);
                paint = GunModel.Real.GetComponent<SpringGunPaint>();
                if (paint != null && paint.icon != null) GunFactory.Mount.info.weaponIcon = paint.icon;
                GunFactory.Prefab.AddComponent<GunCoat>();
                GunFactory.Mount.prefab.GetComponentInChildren<GunOnRail>(true).gameObject.AddComponent<GunCoat>();
            }
            Log.Event("gun_dressed", "coats", paint != null, "drag", mount.drag);
        }

        public static Material Coat(FactionHQ side, bool soiled)
        {
            bool primeva = side != null && side.faction != null && side.faction.factionName == "Primeva";
            return primeva ? soiled ? paint.primevaSoiled : paint.primevaClean : soiled ? paint.boscaliSoiled : paint.boscaliClean;
        }

        public static bool IsCoat(Material m) => m != null && (m == paint.boscaliClean || m == paint.boscaliSoiled || m == paint.primevaClean || m == paint.primevaSoiled);

        /// <summary>Far models for a gun or a wreck that stands in the scene. They hang on the near meshes, so they move and vanish with them. Not on the prefabs: LoadPicture copies every mesh it finds there.</summary>
        public static void AddFar(Transform frame)
        {
            MeshRenderer[] near = frame.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.EndsWith(Vis, StringComparison.Ordinal)).ToArray();
            if (near.Length == 0 || frame.GetComponent<LODGroup>() != null) return;
            Renderer[] Level(string suffix) => near.Select(r => Far(r, suffix)).Where(r => r != null).ToArray();
            Renderer[] far = Level("__lod1"), farthest = Level("__lod2");
            if (far.Length == 0) return;
            LODGroup group = frame.gameObject.AddComponent<LODGroup>();
            group.SetLODs(farthest.Length > 0 ? new[] { new LOD(Near, near), new LOD(Middle, far), new LOD(Cull, farthest) } : new[] { new LOD(Near, near), new LOD(Cull, far) });
            group.RecalculateBounds();
        }

        private static Renderer Far(MeshRenderer near, string suffix)
        {
            if (!real.TryGetValue(near.name.Substring(0, near.name.Length - Vis.Length) + suffix, out Transform source)) return null;
            Transform t = new GameObject(source.name).transform;
            t.SetParent(near.transform, false);
            t.gameObject.layer = near.gameObject.layer;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            MeshRenderer r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials = near.sharedMaterials;
            return r;
        }

        /// <summary>The beam in the gap carries the game's stores. Our load hangs in the clamps.</summary>
        [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.ShowPylon))]
        private static class NoBeam
        {
            private static void Postfix(Hardpoint __instance, bool weaponLoaded)
            {
                if (weaponLoaded && __instance.Pylon != null && GunFactory.Ready && __instance.GetMount().WeaponMount == GunFactory.Mount) __instance.Pylon.enabled = false;
            }
        }
    }

    /// <summary>
    /// On the hanging and on the released gun: coat of the owner's side, clean until the sled has touched the ground, where the dust hides the change. Looks only, every machine for itself.
    /// </summary>
    public sealed class GunCoat : MonoBehaviour
    {
        private const float TouchGap = 0.3f;

        private GroundVehicle vehicle;
        private GunOnRail cargo;
        private MeshRenderer[] coats;
        private Material worn;
        private bool soiled, wreckDone;
        private Action step;

        private void Start() => Guard.Run("gun_coat_start", () =>
        {
            vehicle = GetComponent<GroundVehicle>();
            cargo = GetComponent<GunOnRail>();
            Transform model = transform.Find("model");
            if (!GunDress.Ready || model == null) { enabled = false; return; }
            GunDress.AddFar(model);
            coats = model.GetComponentsInChildren<MeshRenderer>(true).Where(r => GunDress.IsCoat(r.sharedMaterial)).ToArray();
            step = Step;
            Step();
        });

        private void Update()
        {
            if (step != null) Guard.Run("gun_coat", step);
        }

        private void Step()
        {
            if (vehicle != null && !soiled) soiled = vehicle.NetworknetworkStationary || Touches();
            Unit owner = vehicle != null ? vehicle : cargo != null ? cargo.attachedUnit : null;
            Material m = GunDress.Coat(owner != null ? owner.NetworkHQ : null, soiled);
            if (m != worn)
            {
                worn = m;
                foreach (MeshRenderer r in coats)
                    if (r != null) r.sharedMaterial = m;
            }
            if (vehicle == null || !vehicle.disabled || wreckDone) return;
            Transform wreck = Datum.origin.Find("springgun broken");        // GunLook.Broken
            if (wreck == null) return;
            wreckDone = true;
            GunDress.AddFar(wreck);
        }

        private bool Touches()
        {
            Vector3 at = transform.position - Datum.originPosition;
            return at.y - GunFactory.Data.pivotHeight - GunView.GroundUnder(at) < TouchGap;
        }

        /// <summary>Release on a client: LoadLeaves has just made a picture of the falling load from the prefab, in the prefab's coat.</summary>
        private void OnDisable()
        {
            if (cargo == null || worn == null) return;
            foreach (LoadPicture p in FindObjectsByType<LoadPicture>(FindObjectsSortMode.None))
                if ((p.transform.position - transform.position).sqrMagnitude < 9f)
                    foreach (MeshRenderer r in p.GetComponentsInChildren<MeshRenderer>())
                        if (GunDress.IsCoat(r.sharedMaterial)) r.sharedMaterial = worn;
        }
    }
}
