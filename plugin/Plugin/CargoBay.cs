using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.SavedMission;
using Rewired;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The boxes in the gap. Every machine: numbers the rounds from the bow, so all fire the same one, since the game sends only the station's number, and gives them the rail their place needs. The pilot's
    /// machine: leads from an empty box to the next one behind it (<see cref="BayOrder"/>). A box place is a hardpoint set that excludes the big store of set 0; their order in the data file is front to back.
    /// </summary>
    internal static class CargoBay
    {
        public static bool IsBox(HardpointSet set) => set.precludingHardpointSets != null && set.precludingHardpointSets.Contains(0);

        public static HardpointSet[] Boxes(Aircraft a) => a.weaponManager.hardpointSets.Where(IsBox).ToArray();

        /// <summary>For the clamps, which have to be out of the way at the bow then.</summary>
        public static bool AnyHangs(Aircraft a) => a != null && a.weaponManager != null && a.weaponManager.hardpointSets.Any(s => IsBox(s) && s.mount.MountType != MountType.Empty);

        /// <summary>
        /// A box without its missile, after a game update that took away what it is made from or with a damaged file, would leave the aircraft with half of its weapons and errors at every shot. Such a box is not
        /// offered and leaves the prepared loads; the rest of the bay works.
        /// </summary>
        public static void OnBundleReady()
        {
            foreach (AircraftDefinition a in ModAssets.Aircraft)
            {
                HardpointSet[] boxes = Boxes(a.unitPrefab.GetComponent<Aircraft>());
                WeaponMount[] offered = boxes.SelectMany(b => b.weaponOptions).Where(m => m != null).Distinct().ToArray(), broken = offered.Where(m => !Works(m)).ToArray();
                foreach (WeaponMount m in broken) Log.Source.LogError($"[MS17Poacher] bay_box_broken key={m.jsonKey}: the box has no missile and is not offered");
                foreach (HardpointSet b in boxes) b.weaponOptions.RemoveAll(m => broken.Contains(m));
                foreach (Loadout load in a.aircraftParameters.StandardLoadouts.Select(s => s.loadout).Append(a.aircraftParameters.DefaultPlayerLoadout).Where(l => l != null))
                    for (int i = 0; i < load.mounts.Count; i++)
                        if (broken.Contains(load.mounts[i].WeaponMount)) load.mounts[i] = Loadout.Mount.Empty;
                Log.Event("bay_ready", "places", boxes.Length, "boxes", offered.Length - broken.Length, "broken", broken.Length);
            }
        }

        private static bool Works(WeaponMount m)
        {
            MountedMissile[] rounds = m.prefab != null ? m.prefab.GetComponentsInChildren<MountedMissile>(true) : new MountedMissile[0];
            return m.info != null && rounds.Length > 0 && rounds.All(r => r.info != null && r.info.weaponPrefab != null && Guided(r.info.weaponPrefab, m.jsonKey == Decoy.Box));
        }

        /// <summary>A decoy needs our own seeker: with that of the missile it was made from it would fly as a missile without a warhead.</summary>
        private static bool Guided(GameObject round, bool decoy) => (decoy ? round.GetComponent<DecoySeeker>() : round.GetComponent<MissileSeeker>()) != null;

        private static readonly FieldInfo RailLength = AccessTools.Field(typeof(MountedMissile), "railLength"), RailDirection = AccessTools.Field(typeof(MountedMissile), "railDirection");

        /// <summary>How far forward each place is, m. From the prefab, which stands at the origin: the same numbers on every machine, wherever the aircraft flies.</summary>
        private static float[] Forward(Aircraft a)
        {
            Aircraft prefab = a.definition.unitPrefab.GetComponent<Aircraft>();
            return Boxes(prefab).Select(b => prefab.transform.InverseTransformPoint(b.hardpoints[0].transform.position).z).ToArray();
        }

        /// <summary>
        /// Number and rail of every round, each time a box is hung: at the spawn, for a new load on the ground, in the menu's preview. Both are worked out from the mount's prefab and written only to the copy that
        /// hangs, so doing it again gives the same. Refilling a box does not come here and changes neither.
        /// </summary>
        [HarmonyPatch(typeof(HardpointSet), nameof(HardpointSet.SpawnMounts))]
        private static class NumberRounds
        {
            private static void Postfix(HardpointSet __instance, Aircraft aircraft, Loadout.Mount mount) => Guard.Run("bay_numbers", () =>
            {
                if (mount.MountType == MountType.Empty || Airframe.DriverOf(aircraft) == null || !IsBox(__instance)) return;
                int place = Array.IndexOf(Boxes(aircraft), __instance);
                Transform root = mount.WeaponMount.prefab.transform;
                MountedMissile[] source = root.GetComponentsInChildren<MountedMissile>(true);
                int[] turns = BayOrder.Turns(source.Select(r => r.priority).ToArray(), source.Select(r => root.InverseTransformPoint(r.transform.position).z).ToArray());
                // a store of the game that a mission hangs here keeps its own rail: it was not made for a place at the bow
                bool ours = ModAssets.Mounts.Contains(mount.WeaponMount), known = RailLength != null && RailDirection != null;
                if (ours && !known) Log.Error("bay_rail_unknown", "note", "the game has changed, missiles from the rear boxes leave the rail too early");
                float[] places = ours && known ? Forward(aircraft) : null;
                foreach (GameObject box in __instance.hardpoints.Select(h => h.GetSpawnedPrefab()).Where(p => p != null))
                {
                    MountedMissile[] rounds = box.GetComponentsInChildren<MountedMissile>(true);
                    for (int i = 0; i < rounds.Length; i++)
                    {
                        rounds[i].priority = BayOrder.Priority(place, turns[i]);
                        if (places != null && (MountedMissile.RailDirection)RailDirection.GetValue(source[i]) == MountedMissile.RailDirection.Forward)
                            RailLength.SetValue(rounds[i], BayOrder.Rail((float)RailLength.GetValue(source[i]), places, place));
                    }
                }
            });
        }

        /// <summary>
        /// The mission or an AI's random load may fill boxes and the big store together; the menu does not allow it. The big store stays, unless the mission forbids it to this side. The aircraft gets a load of
        /// its own for that: the one it has may be the default or a standard load of the type, which every other Poacher uses too.
        /// </summary>
        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SpawnWeapons))]
        private static class OneOrTheOther
        {
            private static void Prefix(WeaponManager __instance, Aircraft ___aircraft) => Guard.Run("bay_either", () =>
            {
                Loadout load = ___aircraft != null ? ___aircraft.loadout : null;
                if (load == null || Airframe.DriverOf(___aircraft) == null || load.mounts.Count == 0 || load.mounts[0].MountType == MountType.Empty) return;
                if (!WeaponChecker.MountAllowedHQ(load.mounts[0].WeaponMount, ___aircraft.NetworkHQ)) return;
                HardpointSet[] sets = __instance.hardpointSets;
                int[] both = Enumerable.Range(0, Math.Min(load.mounts.Count, sets.Length)).Where(i => IsBox(sets[i]) && load.mounts[i].MountType != MountType.Empty).ToArray();
                if (both.Length == 0) return;
                load = load.Clone();
                foreach (int i in both) load.mounts[i] = Loadout.Mount.Empty;
                ___aircraft.loadout = load;             // not the synchronised property: every machine does the same here, and setting that would hang the weapons once more
            });

            private static void Postfix(Aircraft ___aircraft) => Guard.Run("bay_pilot", () =>
            {
                AircraftDriver driver = Airframe.DriverOf(___aircraft);
                if (driver == null || driver.IsDisplayCopy) return;
                BayPilot pilot = ___aircraft.GetComponent<BayPilot>();
                if (pilot == null) pilot = ___aircraft.gameObject.AddComponent<BayPilot>();
                pilot.Loaded(___aircraft);
            });
        }

        /// <summary>
        /// A mission saved before the aircraft had a bay has no entries for its places. The game gives an aircraft with too few entries the default load, and its mission editor takes the tail hook, the last one,
        /// for the first box. With empty places put in, the old load stays what it was.
        /// </summary>
        [HarmonyPatch(typeof(SavedLoadout), nameof(SavedLoadout.CreateLoadout), typeof(WeaponManager))]
        private static class OldLoads
        {
            private static void Prefix(SavedLoadout __instance, WeaponManager weaponManager) => Guard.Run("bay_old_load", () =>
            {
                if (weaponManager.GetComponentInParent<AircraftDriver>(true) == null) return;
                __instance.Selected = BayOrder.WithPlaces(__instance.Selected, weaponManager.hardpointSets.Select(IsBox).ToArray(), SavedMount.Empty) ?? __instance.Selected;
            });
        }

        private static BayPilot PilotOf(Component c) => c != null && c.TryGetComponent(out BayPilot p) && p.Active ? p : null;

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.Fire))]
        private static class Trigger
        {
            private static bool Prefix(Aircraft ___aircraft)
            {
                bool go = true;
                Guard.Run("bay_trigger", () => { BayPilot p = PilotOf(___aircraft); go = p == null || p.MayFire(); });
                return go;
            }
        }

        [HarmonyPatch(typeof(WeaponManager), "SalvoFire")]
        private static class Salvo
        {
            private static void Prefix(Aircraft ___aircraft, ref List<Unit> targets)
            {
                List<Unit> list = targets;
                Guard.Run("bay_salvo", () => list = PilotOf(___aircraft)?.BeginSalvo(list) ?? list);
                targets = list;
            }
        }

        [HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.LaunchMount))]
        private static class Launch
        {
            /// <summary>The round whose turn it is. The game also comes here with an empty station, and then nothing leaves.</summary>
            private static void Prefix(WeaponStation __instance, int ___weaponIndex, out MountedMissile __state) =>
                __state = ___weaponIndex >= 0 && ___weaponIndex < __instance.Weapons.Count && __instance.Weapons[___weaponIndex] is MountedMissile round && round != null && round.GetAmmoLoaded() > 0 ? round : null;

            private static void Postfix(WeaponStation __instance, Unit owner, Unit target, MountedMissile __state)
            {
                if (__state == null || __state.priority < BayOrder.Step || __state.GetAmmoLoaded() > 0) return;
                Guard.Run("bay_launched", () =>
                {
                    if (Airframe.DriverOf(owner) == null) return;
                    int place = BayOrder.PlaceOf(__state.priority);
                    Log.Event("bay_launch", "unit", owner.persistentID.Id, "place", place + 1, "round", BayOrder.InBoxOf(__state.priority) + 1, "weapon", __state.info.weaponName,
                        "rail", RailLength != null ? RailLength.GetValue(__state) : "unknown", "target", target != null ? target.name : "none");
                    PilotOf(owner)?.Launched(__instance, place, target);
                });
            }
        }
    }

    /// <summary>On every Poacher that flies, but it acts only on the one of the pilot at this machine, which the game names later than it hangs the weapons. AI pilots and other players' aircraft fire as the game does.</summary>
    public sealed class BayPilot : MonoBehaviour
    {
        private static readonly FieldInfo StationChanged = AccessTools.Field(typeof(WeaponManager), nameof(WeaponManager.OnStationChanged));
        private const float HintTime = 5f;

        private Aircraft aircraft;
        private Rewired.Player input;
        private HardpointSet[] boxes = new HardpointSet[0];         // every place, loaded or not, front to back
        private bool loaded, waitForRelease;
        private int emptied = -1;                       // the place that ran empty last
        private readonly BaySalvos<WeaponStation, Unit> salvos = new BaySalvos<WeaponStation, Unit>();

        internal bool Active => aircraft != null && loaded && GameManager.GetLocalAircraft(out Aircraft local) && local == aircraft;

        internal void Loaded(Aircraft own)
        {
            if (aircraft == null) own.OnRearmUnit += FromTheFront;
            aircraft = own;
            boxes = CargoBay.Boxes(own);
            loaded = boxes.Any(b => Count(b) > 0);
            Forget();
        }

        private void OnDestroy()
        {
            if (aircraft != null) aircraft.OnRearmUnit -= FromTheFront;
        }

        private void Forget()
        {
            waitForRelease = false;
            emptied = -1;
            salvos.Forget();
        }

        /// <summary>Read from the button, not from "Fire was not called": the game also stops calling it when a map opens or the pilot blacks out.</summary>
        private bool Held()
        {
            if (input == null && ReInput.isReady) input = ReInput.players.GetPlayer(0);
            return input != null && input.GetButton("Fire");
        }

        private void Update()
        {
            if (waitForRelease && !Held()) waitForRelease = false;
            if (salvos.Running) Guard.Run("bay_salvos", () => salvos.Follow(aircraft.weaponManager.GetTargetList(), s => s.SalvoInProgress));
        }

        private static IEnumerable<MountedMissile> Rounds(Hardpoint h)
        {
            GameObject box = h.GetSpawnedPrefab();
            return box != null ? box.GetComponentsInChildren<MountedMissile>(true) : Enumerable.Empty<MountedMissile>();
        }

        private static int Count(HardpointSet box) => box.hardpoints.SelectMany(Rounds).Count(r => r.GetAmmoLoaded() > 0);

        private WeaponStation StationOf(HardpointSet box)
        {
            WeaponInfo info = box.hardpoints.SelectMany(Rounds).Select(r => r.info).FirstOrDefault();
            return aircraft.weaponStations.FirstOrDefault(s => s.WeaponInfo == info && s.Weapons.Any(w => w is MountedMissile));
        }

        /// <summary>Where the next round will go; null when nothing is marked.</summary>
        private Unit Target() => salvos.Order(aircraft.weaponManager.GetTargetList()).FirstOrDefault(t => t != null && !t.disabled);

        /// <summary>The game's own requirements of the weapon. It never reads minValue itself; the stock anti-ship missiles carry it, and it is what keeps an expensive missile off a truck.</summary>
        private bool Suits(WeaponStation station, Unit target)
        {
            if (station == null || target == null || target.definition == null) return false;
            if (Decoy.Is(station.WeaponInfo)) return true;
            TargetRequirements need = station.WeaponInfo.targetRequirements;
            return target.definition.GetOpportunity(station.WeaponInfo.effectiveness) > 0f && target.definition.value >= need.minValue && target.speed <= need.maxSpeed
                && target.radarAlt >= need.minAltitude && target.radarAlt <= need.maxAltitude && station.WeaponInfo.armorTierEffectiveness >= target.definition.armorTier;
        }

        private BayPlace[] Places(Unit target) => boxes.Select(b =>
        {
            WeaponStation station = StationOf(b);
            return new BayPlace { Loaded = Count(b), Station = station != null ? station.Number : -1, Suits = Suits(station, target) };
        }).ToArray();

        private bool IsBoxes(WeaponStation station) => station != null && boxes.Any(b => StationOf(b) == station);

        internal bool MayFire()
        {
            if (waitForRelease) return false;
            WeaponStation now = aircraft.weaponManager.currentWeaponStation;
            if (now == null || now.Ammo > 0 || emptied < 0 || !IsBoxes(now)) return true;
            Advance(Target());                          // the box behind did not suit the last target; perhaps it suits this one
            return !waitForRelease;
        }

        internal List<Unit> BeginSalvo(List<Unit> targets)
        {
            if (!IsBoxes(aircraft.weaponManager.currentWeaponStation)) return targets;
            return salvos.Begin(aircraft.weaponManager.currentWeaponStation, targets);
        }

        internal void Launched(WeaponStation station, int place, Unit target)
        {
            salvos.Launched(target);
            if (place >= boxes.Length || Count(boxes[place]) > 0) return;
            emptied = place;
            Unit next = Target();
            if (Advance(next != null || target == null || target.disabled ? next : target)) salvos.Stop(station);
        }

        /// <summary>From the place that ran empty last to the next. False: nothing changes, the same missile goes on or there is nothing left.</summary>
        private bool Advance(Unit target)
        {
            BayStep step = BayOrder.AfterEmpty(Places(target), emptied, out int to);
            WeaponStation station = step != BayStep.Stay ? StationOf(boxes[to]) : null;
            if (station == null) return false;
            waitForRelease = Held();                    // the first of the next box is always a press of its own
            if (step == BayStep.Hint)
            {
                Tell($"{boxes[emptied].name} empty. Next loaded: {station.WeaponInfo.weaponName}, {(target != null ? "not meant for this target" : "no target marked")}");
                return true;
            }
            Select(station);
            Tell($"{boxes[emptied].name} empty. Now {station.WeaponInfo.weaponName}");
            Log.Event("bay_next", "from", emptied + 1, "to", to + 1, "weapon", station.WeaponInfo.weaponName, "hold", waitForRelease);
            return true;
        }

        private static void Tell(string text)
        {
            if (SceneSingleton<AircraftActionsReport>.i != null) SceneSingleton<AircraftActionsReport>.i.ReportText(text, HintTime);
        }

        /// <summary>As the game's key for the next weapon does it.</summary>
        private void Select(WeaponStation station)
        {
            WeaponManager manager = aircraft.weaponManager;
            if (manager.currentWeaponStation == station) return;
            aircraft.SetActiveStation(station.Number);
            if (SceneSingleton<CombatHUD>.i != null) SceneSingleton<CombatHUD>.i.ShowWeaponStation(station);
            (StationChanged.GetValue(manager) as Action)?.Invoke();
        }

        /// <summary>After rearming the bay begins at the bow again, if one of its missiles is selected.</summary>
        private void FromTheFront() => Guard.Run("bay_rearmed", () =>
        {
            if (!Active) return;
            Forget();
            WeaponStation now = aircraft.weaponManager.currentWeaponStation;
            if (!IsBoxes(now)) return;
            HardpointSet first = boxes.FirstOrDefault(b => Count(b) > 0);
            if (first != null && StationOf(first) is WeaponStation front) Select(front);
        });
    }
}
