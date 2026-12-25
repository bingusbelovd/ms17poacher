using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MS17Poacher
{
    // Applied one by one by Plugin.Awake. Prepare: without the private members of LoadNames none of them touches the game. Each acts on our three loads only.

    /// <summary>Registers the loads before the game builds its lookups.</summary>
    [HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new Type[0])]
    internal static class LoadRegisterPatch
    {
        private static bool Prepare() => Loads.On;
        private static void Prefix(Encyclopedia __instance) => Loads.Register(__instance);
    }

    /// <summary>The prefabs hang below an inactive object, and the game adds up active parts only. Whether these count as active is up to the engine; a hold refuses cargo of mass 0.</summary>
    [HarmonyPatch(typeof(Unit), nameof(Unit.GetPrefabMass))]
    internal static class LoadMassPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(Unit __instance, ref float __result)
        {
            LoadType t = LoadType.Of(__instance);
            if (t != null && __instance.gameObject == t.Definition.unitPrefab) __result = t.Mass;
        }
    }

    /// <summary>The load as one sees it in a transport's hold. The game copies every active mesh, near and far ones on top of each other; it knows its own far ones by their material.</summary>
    [HarmonyPatch(typeof(CarriedUnit), nameof(CarriedUnit.Initialize))]
    internal static class LoadHeldPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(CarriedUnit __instance, UnitDefinition definition)
        {
            if (LoadType.Of(definition) == null) return;
            Guard.Run("load_held", () =>
            {
                for (int i = __instance.transform.childCount - 1; i >= 0; i--)
                {
                    GameObject copy = __instance.transform.GetChild(i).gameObject;
                    if (copy.name.Contains("__")) LoadFactory.Remove(copy);             // only our meshes have such names
                }
                foreach (MeshRenderer r in LoadLook.Shown(definition.unitPrefab))
                {
                    Transform t = LoadFactory.Node(r.name, __instance.transform, r.transform.position);
                    t.localRotation = r.transform.rotation;
                    t.localScale = r.transform.lossyScale;
                    t.gameObject.AddComponent<MeshFilter>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
                    t.gameObject.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
                }
            });
        }
    }

    /// <summary>One frame per load. A container from a hold would get two (InitializeUnit and RpcAirdrop), and a player who joins late would see one on a box that stands or floats.</summary>
    [HarmonyPatch(typeof(CargoDeploymentSystem), nameof(CargoDeploymentSystem.Initialize))]
    internal static class LoadFramePatch
    {
        private static bool Prepare() => Loads.On;

        private static bool Prefix(CargoDeploymentSystem __instance, Unit attachedUnit)
        {
            if (LoadType.Of(attachedUnit) == null || !attachedUnit.TryGetComponent(out LoadGear gear)) return true;
            bool second = attachedUnit.GetComponentsInChildren<CargoDeploymentSystem>().Length > 1;
            if (!second && !(attachedUnit is Container && (attachedUnit.rb.isKinematic || gear.InWater()))) return true;
            Object.DestroyImmediate(__instance.gameObject);             // at once, or the next one would count it. It has not been set up: its OnDestroy does nothing
            return false;
        }
    }

    /// <summary>The chute comes out: its pack is gone from the load, and slings go to the lugs.</summary>
    [HarmonyPatch(typeof(Parachute), nameof(Parachute.DeployChute))]
    internal static class LoadChutePatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(Parachute __instance, Rigidbody rb)
        {
            if (rb == null || !rb.TryGetComponent(out LoadGear gear)) return;
            Guard.Run("load_chute", gear.ChuteOut);
            if (__instance.TryGetComponent(out ChuteSlings slings)) Guard.Run("load_slings", () => slings.Out(rb.transform, LoadType.Of(rb.GetComponent<Unit>()).Size));
        }
    }

    /// <summary>A unit with a frame on is lost as soon as its middle is under water. A container dips that far when it comes down, and comes up again. How ours are lost in water is in LoadGear, with a frame on or without.</summary>
    [HarmonyPatch(typeof(CargoDeploymentSystem), "CheckSpeedRadarAlt")]
    internal static class LoadSplashPatch
    {
        private static bool Prepare() => Loads.On;

        private static bool Prefix(Unit ___attachedUnit)
        {
            if (LoadType.Of(___attachedUnit) == null) return true;
            ___attachedUnit.CheckRadarAlt();
            ___attachedUnit.speed = ___attachedUnit.rb.linearVelocity.magnitude;
            return false;
        }
    }

    /// <summary>Every machine: a container comes to rest, or is set free by a push or a sling.</summary>
    [HarmonyPatch(typeof(Container), "KinematicChanged")]
    internal static class LoadRestPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(Container __instance, bool newValue)
        {
            if (__instance.TryGetComponent(out LoadGear gear)) gear.Moves(!newValue);
        }
    }

    // ---- DDU

    /// <summary>Every machine: the DDU stands, or loses the ground under it.</summary>
    [HarmonyPatch(typeof(GroundVehicle), nameof(GroundVehicle.OnStationaryChanged))]
    internal static class DduRestPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(GroundVehicle __instance, bool nowStationary)
        {
            if (!__instance.TryGetComponent(out DduDeploy ddu)) return;
            __instance.GetComponent<LoadGear>().Moves(!nowStationary);
            Guard.Run("ddu_stands", () => ddu.Stationary(nowStationary));
        }
    }

    /// <summary>The game makes a dropped vehicle a ghost for a second and more; from low down it would sink into the ground. The DDU ignores the aircraft it falls out of, and nothing else.</summary>
    [HarmonyPatch(typeof(GroundVehicle), "AirdropSequence")]
    internal static class DduAirdropPatch
    {
        private static bool Prepare() => Loads.On;

        private static bool Prefix(GroundVehicle __instance, Unit ownerUnit, ref UniTask __result)
        {
            if (!LoadType.IsDdu(__instance.definition)) return true;
            if (__instance.TryGetComponent(out LoadGear gear)) Guard.Run("ddu_airdrop", () => gear.KeepClear(ownerUnit));
            __result = UniTask.CompletedTask;
            return false;
        }
    }

    /// <summary>It always holds its position: only then does the game anchor it.</summary>
    [HarmonyPatch(typeof(GroundVehicle), nameof(GroundVehicle.SetHoldPosition))]
    internal static class DduHoldPatch
    {
        private static bool Prepare() => Loads.On;
        private static void Prefix(GroundVehicle __instance, ref bool hold) => hold |= LoadType.IsDdu(__instance.definition);
    }

    /// <summary>It cannot move: move orders do nothing.</summary>
    [HarmonyPatch(typeof(GroundVehicle), "UnitCommand_ProcessSetDestination")]
    internal static class DduOrderPatch
    {
        private static bool Prepare() => Loads.On;
        private static bool Prefix(GroundVehicle __instance) => !LoadType.IsDdu(__instance.definition);
    }

    /// <summary>
    /// Server: no missile at a building or at a target too near for it, and no target at all for an empty turret. The game only likes a target below the minimum range less: a lone one it takes, and the round flies past.
    /// And the target for which the gun has gone aside comes before all others, if the game takes it at all.
    /// </summary>
    [HarmonyPatch(typeof(Turret), "AssessTargetPriority")]
    internal static class DduTargetPatch
    {
        private static bool Prepare() => Loads.On;

        private static bool Prefix(Turret __instance, Unit ___attachedUnit, WeaponStation[] ___weaponStations, Unit targetCandidate, ref float priorityThreshold, out float __state)
        {
            __state = -1f;
            if (!LoadType.IsDdu(___attachedUnit.definition)) return true;
            if (!DduTargets.Fits(___weaponStations, ___attachedUnit, targetCandidate)) return false;
            if (DduTargets.Kept(__instance, ___attachedUnit, targetCandidate)) (__state, priorityThreshold) = (priorityThreshold, 0f);
            return true;
        }

        private static void Postfix(Unit ___target, Unit targetCandidate, ref float priorityThreshold, float __state)
        {
            if (__state >= 0f) priorityThreshold = ReferenceEquals(___target, targetCandidate) ? float.MaxValue : __state;
        }
    }

    internal static class DduTargets
    {
        public static bool Fits(WeaponStation[] stations, Unit ddu, Unit target)
        {
            foreach (WeaponStation s in stations)
            {
                if (s.Ammo <= 0) continue;
                if (s.WeaponInfo.gun || target == null) return true;
                if (!(target.definition is BuildingDefinition) && s.CalcOpportunityThreat(target.definition, ddu).opportunity > 0f && Reaches(s, ddu, target, out _, out _)) return true;
            }
            return false;
        }

        /// <summary>Has the gun gone aside for this target of the launcher?</summary>
        public static bool Kept(Turret turret, Unit ddu, Unit target) => ddu.TryGetComponent(out DduArms arms) && arms.Keeps(turret, target);

        /// <summary>Is the target far enough away for a missile of this station to turn to it? And its bearing and elevation.</summary>
        public static bool Reaches(WeaponStation s, Unit ddu, Unit target, out float bearing, out float up)
        {
            Vector3 to = ddu.transform.InverseTransformDirection(target.transform.position - ddu.transform.position);
            float range = to.magnitude;
            bearing = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            up = Mathf.Asin(to.y / Mathf.Max(range, 1f)) * Mathf.Rad2Deg;
            return range > ArmRules.Nearest(s.WeaponInfo.effectiveness.antiAir > 0f, bearing, up);
        }
    }

    /// <summary>Every machine: a turret has a new target, or none.</summary>
    [HarmonyPatch(typeof(Turret), nameof(Turret.SetTarget))]
    internal static class DduAimPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(Unit ___attachedUnit)
        {
            if (___attachedUnit != null && LoadType.IsDdu(___attachedUnit.definition) && ___attachedUnit.TryGetComponent(out DduArms arms)) Guard.Run("ddu_wake", arms.Wake);
        }
    }

    // ---- Price and supply. The game takes the price of the empty hold for every unit in it, whatever it is. Ours count with their own price, in the check and in what is paid and given back.

    internal static class LoadPrice
    {
        public static float Of(string unitKey, float stock)
        {
            foreach (LoadType t in LoadType.All) if (t.UnitKey == unitKey) return t.Value;
            return stock;
        }

        /// <summary>How much more than the hold's flat price the units of ours in it are worth.</summary>
        public static float Extra(LoadType carried, float flat) => carried != null ? carried.Value - flat : 0f;
    }

    /// <summary>What is paid at the start, given back after the flight, lost with the aircraft, and shown in the menu.</summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.GetCurrentValue))]
    internal static class LoadPricePatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(bool includeCargo, Aircraft ___aircraft, ref float __result)
        {
            if (!includeCargo || ___aircraft == null) return;
            foreach (WeaponStation s in ___aircraft.weaponStations)
            {
                if (!s.Cargo) continue;
                foreach (Weapon w in s.Weapons)
                    if (w is UnitCargo hold && LoadNames.Carried(hold) != null)
                        foreach (CarriedUnit u in LoadNames.Carried(hold))
                            if (u != null) __result += LoadPrice.Extra(LoadType.Of(u.GetDefinition()), s.WeaponInfo.costPerRound);
            }
        }
    }

    /// <summary>Server: the check of a loadout. A DDU is bought like a container: no vehicle depot is asked.</summary>
    [HarmonyPatch(typeof(WeaponChecker), nameof(WeaponChecker.VetCargo))]
    internal static class LoadVetPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Prefix(ref float costPerUnit, string carriedUnit, ref bool canLoadVehicles)
        {
            costPerUnit = LoadPrice.Of(carriedUnit, costPerUnit);
            canLoadVehicles |= carriedUnit == LoadType.Ddu.UnitKey;
        }
    }

    // The DDU is a vehicle for the game, and vehicles in a hold come out of the side's stock. No mission knows ours, and it must not get into that stock: depots drive out every vehicle of which there is more than the reserve.

    /// <summary>The list in the cargo menu.</summary>
    [HarmonyPatch(typeof(CargoManagerUI), "NeedAirbaseSupplyCheck")]
    internal static class DduMenuPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(UnitDefinition item, ref VehicleDefinition outVehicle, ref bool __result)
        {
            if (!LoadType.IsDdu(item)) return;
            outVehicle = null;
            __result = false;
        }
    }

    [HarmonyPatch(typeof(FactionHQ), nameof(FactionHQ.CanReserveVehicles))]
    internal static class DduReservePatch
    {
        private static bool Prepare() => Loads.On;

        private static bool Prefix(VehicleDefinition def, ref FactionHQ.RuntimeSupply newPending, ref bool __result)
        {
            if (!LoadType.IsDdu(def)) return true;
            newPending = default;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(FactionHQ), nameof(FactionHQ.CanWithdrawVehicles))]
    internal static class DduWithdrawPatch
    {
        private static bool Prepare() => Loads.On;
        private static void Postfix(VehicleDefinition def, ref bool __result) => __result |= LoadType.IsDdu(def);
    }

    /// <summary>What a factory can make, in the mission editor. A DDU from there would be nothing: it never gets into the stock.</summary>
    [HarmonyPatch(typeof(Encyclopedia), nameof(Encyclopedia.GetAircraftAndVehicles))]
    internal static class DduListPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(IReadOnlyList<UnitDefinition> __result)
        {
            if (LoadType.Ddu.Definition != null) (__result as List<UnitDefinition>)?.Remove(LoadType.Ddu.Definition);      // the game's own list, made once
        }
    }

    [HarmonyPatch(typeof(FactionHQ), nameof(FactionHQ.ModifyUnitSupply))]
    internal static class DduStockPatch
    {
        private static bool Prepare() => Loads.On;
        private static bool Prefix(UnitDefinition unitDefinition) => !LoadType.IsDdu(unitDefinition);
    }

    // ---- Aircraft

    /// <summary>An AI aircraft without a standard loadout gets a random option on every station. AI pilots cannot use these loads.</summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SelectAIAircraftWeapons))]
    internal static class LoadAiPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(Loadout __result)
        {
            for (int i = 0; __result != null && i < __result.mounts.Count; i++)
                if (LoadType.Of(__result.mounts[i].WeaponMount) != null) __result.mounts[i] = Loadout.Mount.Empty;
        }
    }

    /// <summary>The beam in the gap carries the game's stores. These loads hang in their rack.</summary>
    [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.ShowPylon))]
    internal static class LoadBeamPatch
    {
        private static bool Prepare() => Loads.On;

        private static void Postfix(Hardpoint __instance, bool weaponLoaded)
        {
            if (weaponLoaded && __instance.Pylon != null && LoadType.Of(__instance.GetMount().WeaponMount) != null) __instance.Pylon.enabled = false;
        }
    }
}
