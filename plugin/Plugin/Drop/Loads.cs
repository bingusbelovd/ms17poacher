using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The way into the drop loads for the rest of the plugin: <see cref="OnBundleReady"/>, at the end of Plugin.OnBundleReady. Any problem switches all three off and leaves the game, the aircraft and the Spring Gun alone.
    /// </summary>
    internal static class Loads
    {
        private static bool? on;

        /// <summary>Asked first by the patches, in Plugin.Awake: the private members are looked up then, once.</summary>
        public static bool On
        {
            get
            {
                if (on == null)
                {
                    on = LoadNames.Ok;
                    if (!LoadNames.Ok) Off("these parts of the game are gone, probably after an update: " + string.Join(", ", LoadNames.Missing));
                }
                return on.Value;
            }
        }

        private static void Off(string reason)
        {
            on = false;
            Log.Source.LogError($"[MS17Poacher] drop_loads_off reason=\"{reason}\". The game and the aircraft are not affected.");
        }

        /// <summary>
        /// Did every patch of ours go on? Plugin.Awake goes on without one whose method is gone after an update, and the loads would be half of what they are: a DDU that never opens, a container without a price.
        /// </summary>
        private static bool Whole()
        {
            var applied = new HashSet<Type>(HarmonyLib.Harmony.GetAllPatchedMethods().Select(HarmonyLib.Harmony.GetPatchInfo).Where(i => i != null).SelectMany(i => i.Prefixes.Concat(i.Postfixes)).Select(p => p.PatchMethod.DeclaringType));
            string[] lost = typeof(Loads).Assembly.GetTypes().Where(t => t.DeclaringType == null && (t.Name.StartsWith("Load", StringComparison.Ordinal) || t.Name.StartsWith("Ddu", StringComparison.Ordinal))
                && t.IsDefined(typeof(HarmonyLib.HarmonyPatch), false) && !applied.Contains(t)).Select(t => t.Name).ToArray();
            if (lost.Length > 0) Off("these patches could not be applied, probably after an update: " + string.Join(", ", lost));
            return lost.Length == 0;
        }

        /// <summary>From Encyclopedia.AfterLoad.</summary>
        public static void Register(Encyclopedia e)
        {
            if (!On || !Whole()) return;
            try { LoadFactory.Register(e); }
            catch (Exception x) { Off(x.Message); Log.Source.LogError(x); }
        }

        /// <summary>Does one of them still hang under this aircraft? Every machine knows it by itself.</summary>
        public static bool HangsOn(Aircraft a)
        {
            if (a == null || !LoadFactory.Ready) return false;
            foreach (WeaponStation s in a.weaponStations)
                foreach (Weapon w in s.Weapons)
                    if (w is BoxOnRail b && b != null && b.GetAmmoTotal() > 0) return true;
            return false;
        }

        /// <summary>
        /// Puts the bundle's meshes on and offers the loads for the Poacher's cargo bay. Until then each is hidden (LoadFactory.Name), and one without its model stays so, also in the hold of a transport: nobody could see it.
        /// Without a bundle, or when Blueprinter fails, this is never called.
        /// </summary>
        public static void OnBundleReady()
        {
            if (!On) return;
            if (!LoadFactory.Ready)
            {
                if (Whole()) Off("the encyclopedia was loaded before the plugin");
                return;
            }
            foreach (LoadType t in LoadType.All)
                if (!t.Dressed) Guard.Run("load_ready_" + t.Tag, () => MakeReady(t));
        }

        private static void MakeReady(LoadType t)
        {
            GameObject model = ModAssets.Load<GameObject>(t.Model);
            if (model == null)
            {
                Log.Source.LogError($"[MS17Poacher] load_without_model unit={t.UnitKey} file={t.Model}");
                return;
            }
            t.Dressed = true;                                                               // before it is done: half of it twice would be worse than a load that stays hidden
            List<string> odd = LoadLook.Dress(t, model, ModAssets.Load<Sprite>(t.Icon));
            if (odd.Count > 0) Log.Source.LogWarning($"[MS17Poacher] load_model_names unit={t.UnitKey} names=\"{string.Join(" ", odd)}\" (- missing, + unknown)");
            LoadNames.Hidden.SetValue(t.Definition, false);
            int stations = ModAssets.Aircraft.Sum(a => Offer(a, t.Mount));
            bool listed = Encyclopedia.Lookup != null && Encyclopedia.Lookup.ContainsKey(t.UnitKey) && Encyclopedia.WeaponLookup.ContainsKey(t.MountKey);
            if (!listed) Log.Source.LogError($"[MS17Poacher] load_not_listed unit={t.UnitKey}: the game's encyclopedia does not know it");
            Log.Event("load_ready", "unit", t.UnitKey, "stations", stations, "odd_names", odd.Count, "listed", listed);
        }

        private static int Offer(AircraftDefinition a, WeaponMount mount)
        {
            Aircraft prefab = a.unitPrefab != null ? a.unitPrefab.GetComponent<Aircraft>() : null;
            if (prefab == null || prefab.weaponManager == null) return 0;
            int n = 0;
            foreach (HardpointSet s in prefab.weaponManager.hardpointSets.Where(s => s != null && s.name == LoadType.HardpointSet))
            {
                if (!s.weaponOptions.Contains(mount)) s.weaponOptions.Add(mount);
                n++;
            }
            return n;
        }
    }
}
