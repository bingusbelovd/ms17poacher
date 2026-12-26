using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Start-up order: Awake (config, component DLL, patches) -> Blueprinter loads the bundle during the main menu's preload ->
    /// <see cref="OnBundleReady"/> one frame after Blueprinter reports Ready. Identity constants are generated from mod.json.
    /// </summary>
    [BepInPlugin(ModInfo.Guid, ModInfo.Name, ModInfo.Version)]
    [BepInDependency("com.nikkorap.blueprinter", BepInDependency.DependencyFlags.HardDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public static Plugin Instance { get; private set; }
        internal static Harmony Harmony { get; private set; }

        private void Awake()
        {
            Instance = this;
            Log.Source = Logger;
            try { Log.Info("loaded", "components", ComponentAssembly().GetName().Name); }
            catch (Exception e) { Logger.LogError($"MS17Poacher.Runtime.dll could not be loaded, so components on the bundle's prefabs will be missing: {e.Message}"); }

            Guard.Run("version_text", ReadableVersion);
            Harmony = new Harmony(ModInfo.Guid);
            foreach (Type type in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0))
            {
                // One by one: after a game update a single renamed method must not switch off every other patch.
                try { Harmony.CreateClassProcessor(type).Patch(); }
                catch (Exception e) { Logger.LogError($"patch {type.Name} failed (game update?): {e.Message}"); }
            }
            StartCoroutine(WaitForBlueprinter());
        }

        /// <summary>
        /// Blueprinter keeps the game's version text from its start and later compares it with the version each mod was made for. A mod that loads earlier may have added its own name to that text
        /// ("0.35.4_some.mod-v1.0", the usual way to keep modded lobbies apart). That is no number any more, and Blueprinter then calls every mod outdated. Here the number alone goes back in;
        /// mods that were really made for another version of the game are still listed.
        /// </summary>
        private static void ReadableVersion()
        {
            if (!Chainloader.PluginInfos.TryGetValue("com.nikkorap.blueprinter", out PluginInfo blueprinter) || blueprinter.Instance == null) return;
            FieldInfo field = blueprinter.Instance.GetType().GetField("GameVersion", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field?.GetValue(blueprinter.Instance) is not string text) return;
            string number = Regex.Match(text, @"^\d+(\.\d+){1,3}").Value;
            if (number.Length == 0 || number == text) return;
            field.SetValue(blueprinter.Instance, number);
            Log.Info("version_text", "was", text, "now", number);
        }

        /// <summary>Has this mod's patch of a method been put on? A game update that renames one leaves only an error line in the log, and what needs the patch has to switch itself off.</summary>
        internal static bool Patched(Type type, string method) => AccessTools.Method(type, method) is MethodInfo m && HarmonyLib.Harmony.GetPatchInfo(m)?.Owners.Contains(ModInfo.Guid) == true;

        /// <summary>
        /// Unity binds a bundle's components to classes among the assemblies loaded at that moment, and Blueprinter loads the bundle
        /// later. Naming a Runtime type here makes Mono load the DLL now. In its own method, so that a missing DLL throws
        /// where it is caught instead of stopping Awake from being compiled.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Assembly ComponentAssembly() => typeof(Runtime.ProbeMarker).Assembly;

        private IEnumerator WaitForBlueprinter()
        {
            // Blueprinter.Api.CurrentState: NotStarted .. ApplyingOps, then Ready or Failed (one bad bundle fails all mods)
            PropertyInfo state = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Blueprinter.Api", false)).FirstOrDefault(t => t != null)?.GetProperty("CurrentState");
            if (state == null) { Logger.LogError("Blueprinter.Api.CurrentState not found (unsupported Blueprinter version)"); yield break; }
            string now;
            while ((now = state.GetValue(null).ToString()) != "Ready" && now != "Failed") yield return null;
            yield return null;
            if (now == "Failed") { Logger.LogError("Blueprinter failed; the mod's content is not available (see the Blueprinter lines above)"); yield break; }
            Guard.Run("ready", OnBundleReady);
        }

        /// <summary>
        /// For the scripted test runs (step mod_call), nothing in the game calls it. "clamps" with "Closed", "Open" or "Forward" moves the clamps
        /// of every Poacher on this machine; any other text only asks where they are. "airbase" with a name tells who owns it and how far a capture has come.
        /// "livery" with a name picks it in the open loadout menu or, without a menu, puts it on the player's Poacher, on this machine only.
        /// "screens" tells what the cockpit screen shows: start-up video and each hardpoint box as loaded, empty or none.
        /// "ai_skins" with a number, on the host: what the game's own draw for AI aircraft gives in that many tries for each side. "ai_fleet" with a number, on the host: gives both sides that many Poachers, and
        /// leaves it to the game to send them out with AI pilots.
        /// "rounds" with a unit's key tells what every living unit of that kind has in each weapon, and whether it asks for more. "spend" with a key and a number, on the host: leaves them so many percent and lets them ask.
        /// </summary>
        public static string TestCall(string name, string argsJson)
        {
            if (name == "airbase")
            {
                string wanted = (argsJson ?? "").Trim('"', ' ');
                Airbase a = FactionRegistry.airbaseLookup.TryGetValue(wanted, out Airbase found) ? found : null;
                if (a == null) return "no airbase " + wanted;
                Capture c = ((ICapturable)a).Capture;
                string Side(FactionHQ hq) => hq != null ? hq.faction.factionName : "none";
                return $"owner={Side(a.CurrentHQ)} capturing={Side(c.capturingHQ)} balance={c.controlBalance.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)}";
            }
            if (name == "rounds" || name == "spend") return RoundsForTest(name == "spend", (argsJson ?? "").Trim('"', ' ').Split(' '));
            if (name == "ai_skins" || name == "ai_fleet") return AiForTest(name == "ai_fleet", int.Parse((argsJson ?? "").Trim('"', ' ')));
            if (name == "livery") return WearForTest((argsJson ?? "").Trim('"', ' '));
            if (name == "screens") return Screens.Report();
            if (name != "clamps") return "unknown call";
            foreach (AircraftDriver driver in AircraftDriver.Live)
                if (driver.Clamps != null && Enum.TryParse((argsJson ?? "").Trim('"', ' '), true, out ClampState state)) driver.Clamps.Set(state);
            return string.Join("; ", AircraftDriver.Live.Where(d => d.Clamps != null).Select(d => $"{d.Clamps.State}{(d.Clamps.Moving ? " moving" : "")}"));
        }

        private static string RoundsForTest(bool spend, string[] args)
        {
            Unit[] units = UnitRegistry.allUnits.Where(u => u != null && !u.disabled && u.definition != null && string.Equals(u.definition.jsonKey, args[0], StringComparison.OrdinalIgnoreCase)).ToArray();
            if (units.Length == 0) return "no " + args[0];
            foreach (Unit u in spend ? units : new Unit[0])
            {
                foreach (WeaponStation s in u.weaponStations) s.SetAmmoLevel(int.Parse(args[1]) / 100f);
                u.RequestRearm();
            }
            return string.Join("; ", units.Select(u => $"{u.persistentID.Id} at ({u.GlobalPosition().x:0}, {u.GlobalPosition().z:0}): {string.Join(" ", u.weaponStations.Select(s => $"{s.WeaponInfo.shortName}={s.GetAmmoTotal()}/{s.FullAmmo}"))} {(u.HasRequestedRearm ? "asks" : "content")}"));
        }

        private static string AiForTest(bool fleet, int count)
        {
            AircraftDefinition poacher = ModAssets.Aircraft[0];
            var said = new List<string>();
            foreach (FactionHQ hq in FactionRegistry.GetAllHQs())
            {
                if (fleet)
                {
                    hq.AIAircraftLimit = count;
                    hq.reserveAirframes = 0;
                    hq.AddSupplyUnit(poacher, count + hq.extraReservesPerPlayer * hq.GetPlayers(false).Count);
                    said.Add($"{hq.faction.factionName} has {hq.AircraftSupply[poacher].Count}");
                    continue;
                }
                var drawn = new SortedDictionary<int, int>();
                for (int i = 0; i < count; i++)
                {
                    int livery = poacher.aircraftParameters.GetRandomLiveryForFaction(hq.faction);
                    drawn[livery] = drawn.TryGetValue(livery, out int n) ? n + 1 : 1;
                }
                said.Add($"{hq.faction.factionName} numbers {string.Join(",", drawn.Keys)} ({string.Join(", ", drawn.Values)} times), first {poacher.aircraftParameters.GetFirstLiveryForFaction(hq.faction)}");
            }
            return string.Join("; ", said) + $"; without a side first {poacher.aircraftParameters.GetFirstLiveryForFaction(null)}";
        }

        private static string WearForTest(string wanted)
        {
            LoadoutSelector menu = FindObjectsByType<LoadoutSelector>(FindObjectsSortMode.None).FirstOrDefault(m => m.isActiveAndEnabled);
            if (menu != null)
            {
                var options = Traverse.Create(menu).Field("liveryOptions").GetValue<List<(LiveryKey key, string label)>>();
                int at = options.FindIndex(o => o.label == wanted);
                string all = string.Join(", ", options.Select(o => o.label));
                if (at < 0) return $"no {wanted} in the menu: {all}";
                Traverse.Create(menu).Field("liveryDropdown").Method("SetValueWithoutNotify", at).GetValue();
                menu.SelectLivery();                    // what the list calls when a player picks an entry
                return $"now {wanted}, of {all}";
            }
            if (!GameManager.GetLocalAircraft(out Aircraft own) || Airframe.DriverOf(own) == null) return "no menu and no Poacher of the player";
            int index = own.definition.aircraftParameters.liveries.FindIndex(l => l.name == wanted && l.faction.factionName == own.NetworkHQ.faction.factionName);
            if (index < 0) return $"no {wanted} for this side";
            own.SetLiveryKey(new LiveryKey(index));
            return $"now {wanted}";
        }

        private static void OnBundleReady()
        {
            string game = typeof(Aircraft).Module.ModuleVersionId.ToString();
            if (ModInfo.GameMvid.Length > 0 && ModInfo.GameMvid != game) Log.Info("other_game_build", "id", game);          // for reading logs only: every patch and every platform has its own, and the mod runs on them
            if (!ModAssets.Find()) { Log.Error("bundle_missing", "bundle", ModInfo.Bundle); return; }
            int problems = ModAssets.CheckRegistry();

            // Run-time behaviour goes onto the prefabs in the loaded bundle: every later spawn, preview and encyclopedia copy has it.
            foreach (AircraftDefinition aircraft in ModAssets.Aircraft)
                aircraft.unitPrefab.AddComponent<AircraftDriver>();

            Guard.Run("decoy_ready", () => Decoy.OnBundleReady(ModAssets.Mounts));          // first: the bay looks whether the decoys have their seeker
            Guard.Run("bay_ready", CargoBay.OnBundleReady);
            SpringGun.OnBundleReady();
            Guard.Run("loads_ready", Loads.OnBundleReady);
            Guard.Run("gun_dress_ready", GunDress.OnBundleReady);
            Guard.Run("rg155_ready", Airburst.OnBundleReady);
            Guard.Run("skins_ready", SkinMemory.OnBundleReady);
            Guard.Run("screens_ready", Screens.OnBundleReady);

            Log.Event("ready", "version", ModInfo.Version, "aircraft", string.Join(";", ModAssets.Aircraft.Select(a => a.jsonKey)), "mounts", ModAssets.Mounts.Count, "problems", problems);
        }
    }
}
