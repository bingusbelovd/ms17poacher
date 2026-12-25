using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The way into the SG-155 Spring Gun for the rest of the plugin. The only call needed is <see cref="OnBundleReady"/>, at the end of Plugin.OnBundleReady after ModAssets.Find.
    /// Any problem switches the gun off and leaves the game and the aircraft alone: the Poacher is complete without it.
    /// </summary>
    internal static class SpringGun
    {
        private static bool? on;

        /// <summary>Asked first by the patches, in Plugin.Awake: the private members are looked up then, once.</summary>
        public static bool On
        {
            get
            {
                if (on == null)
                {
                    on = GunNames.Ok;
                    if (!GunNames.Ok) Off("these parts of the game are gone, probably after an update: " + string.Join(", ", GunNames.Missing));
                    else if (GunNames.MissingOptional.Count > 0) Log.Source.LogWarning($"[MS17Poacher] spring_gun_optional_missing names=\"{string.Join(", ", GunNames.MissingOptional)}\" (works without)");
                }
                return on.Value;
            }
        }

        private static void Off(string reason)
        {
            on = false;
            Log.Source.LogError($"[MS17Poacher] spring_gun_off reason=\"{reason}\". The game and the aircraft are not affected.");
        }

        public static bool IsGun(Unit u) => u != null && GunFactory.Ready && u.definition == GunFactory.Definition;

        /// <summary>Does the gun still hang under this aircraft? Every machine knows it by itself. For the aircraft's own looks, such as clamps on the rail.</summary>
        public static bool HangsOn(Aircraft a)
        {
            if (a == null || !GunFactory.Ready) return false;
            foreach (WeaponStation s in a.weaponStations)
                foreach (Weapon w in s.Weapons)
                    if (w is GunOnRail g && g != null && g.GetAmmoTotal() > 0) return true;
            return false;
        }

        /// <summary>From Encyclopedia.AfterLoad.</summary>
        public static void Register(Encyclopedia e)
        {
            if (!On) return;
            try { GunFactory.Register(e); }
            catch (Exception x) { Off(x.Message); Log.Source.LogError(x); }
        }

        /// <summary>Offers the gun for the Poacher's cargo bay and, if the bundle has the model, replaces the stand-in boxes.</summary>
        public static void OnBundleReady() => Guard.Run("gun_ready", () =>
        {
            if (!On) return;
            if (!GunFactory.Ready) { Off("the encyclopedia was loaded before the plugin"); return; }
            int stations = 0;
            foreach (AircraftDefinition a in ModAssets.Aircraft) stations += Offer(a);
            if (stations == 0) Log.Source.LogWarning($"[MS17Poacher] spring_gun_no_station name=\"{GunSettings.HardpointSet}\": no aircraft of the mod offers the gun");

            GameObject model = ModAssets.Load<GameObject>(GunFactory.Data.model);
            List<string> boxes = model != null ? GunFactory.Dress(model) : GunFactory.Data.pieces.Select(p => p.name).ToList();
            bool listed = Encyclopedia.Lookup != null && Encyclopedia.Lookup.ContainsKey(GunSettings.UnitKey) && Encyclopedia.WeaponLookup.ContainsKey(GunSettings.MountKey);
            if (!listed) Log.Source.LogError("[MS17Poacher] spring_gun_not_listed: the game's encyclopedia does not know the gun");
            Log.Event("gun_ready", "stations", stations, "model", model != null ? "bundle" : "boxes", "boxes", boxes.Count, "listed", listed);
        });

        /// <summary>One more option for players. The default load and the standard loadouts, from which AI pilots choose, are not touched; GunAiLoadoutPatch covers the random ones.</summary>
        private static int Offer(AircraftDefinition a)
        {
            Aircraft prefab = a.unitPrefab != null ? a.unitPrefab.GetComponent<Aircraft>() : null;
            if (prefab == null || prefab.weaponManager == null) return 0;
            int n = 0;
            foreach (HardpointSet s in prefab.weaponManager.hardpointSets.Where(s => s != null && s.name == GunSettings.HardpointSet))
            {
                if (!s.weaponOptions.Contains(GunFactory.Mount)) s.weaponOptions.Add(GunFactory.Mount);
                n++;
            }
            return n;
        }

        /// <summary>One line in the HUD of the own aircraft; without an aircraft in the message list. false = nowhere to show it.</summary>
        public static bool Show(string line)
        {
            AircraftActionsReport hud = SceneSingleton<AircraftActionsReport>.i;
            if (hud != null && hud.isActiveAndEnabled) { hud.ReportText(line, GunSettings.LineSeconds); return true; }
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            if (ui == null) return false;
            ui.GameMessage(line);
            return true;
        }
    }
}
