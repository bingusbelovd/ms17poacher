using System;
using System.Reflection;
using HarmonyLib;
using NuclearOption.MissionEditorScripts.Buttons;
using NuclearOption.NetworkTransforms;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MS17Poacher
{
    // Applied one by one by Plugin.Awake. Prepare: without the private members of GunNames none of them touches the game.

    /// <summary>Registers the gun before the game builds its lookups. If that fails there is no gun, and everything else goes on.</summary>
    [HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new Type[0])]
    internal static class GunRegisterPatch
    {
        private static bool Prepare() => SpringGun.On;
        private static void Prefix(Encyclopedia __instance) => SpringGun.Register(__instance);
    }

    /// <summary>The mission editor offers the gun under vehicles. The game makes that list once, when its tab for new units opens for the first time, and leaves hidden units out.</summary>
    [HarmonyPatch(typeof(NewUnitPanel), "Awake")]
    internal static class GunEditorPatch
    {
        private static bool Prepare() => SpringGun.On && GunNames.Hidden != null;
        private static void Prefix() => GunFactory.Hide(false);
        private static void Finalizer() => GunFactory.Hide(true);        // also after an error in the game's own code
    }

    /// <summary>A saved mission with the gun in it: the game does not make hidden units out of a mission.</summary>
    [HarmonyPatch(typeof(Spawner), "TrySpawnSavedUnitInternal")]
    internal static class GunMissionPatch
    {
        private static bool Prepare() => SpringGun.On && GunNames.Hidden != null;
        private static void Prefix() => GunFactory.Hide(false);
        private static void Finalizer() => GunFactory.Hide(true);
    }

    /// <summary>The prefab hangs below an inactive object, where the stock sum over the parts is 0.</summary>
    [HarmonyPatch(typeof(Unit), nameof(Unit.GetPrefabMass))]
    internal static class GunPrefabMassPatch
    {
        private static bool Prepare() => SpringGun.On;

        private static void Postfix(Unit __instance, ref float __result)
        {
            // also asked while the encyclopedia loads, when GunFactory.Definition is set and the unit is the prefab itself
            if (SpringGun.IsGun(__instance) && __instance.gameObject == GunFactory.Prefab) __result = GunSettings.Mass;
        }
    }

    /// <summary>The call with which GunOnRail puts the load into the world (server only): same call, before any physics step.</summary>
    [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnUnit))]
    internal static class GunSpawnPatch
    {
        private static bool Prepare() => SpringGun.On;

        private static void Postfix(Unit __result, Unit owner)
        {
            if (owner != null && SpringGun.IsGun(__result) && __result.TryGetComponent(out GunServer g)) Guard.Run("gun_spawn", () => g.Released(owner));
        }
    }

    /// <summary>A shell leaves a gun (server only).</summary>
    [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnMissile), new[] { typeof(MissileDefinition), typeof(Vector3), typeof(Quaternion), typeof(Vector3), typeof(Unit), typeof(Unit) })]
    internal static class GunShotPatch
    {
        private static bool Prepare() => SpringGun.On;

        private static void Postfix(Missile __result, Unit target, Unit owner)
        {
            if (__result != null && SpringGun.IsGun(owner) && owner.TryGetComponent(out GunServer g)) Guard.Run("gun_shot", () => g.Fired(__result, target));
        }
    }

    /// <summary>Clients: a falling gun is placed by GunView, every other vehicle by the game.</summary>
    [HarmonyPatch(typeof(GroundVehicleNetworkTransform), nameof(GroundVehicleNetworkTransform.VisualUpdate))]
    internal static class GunViewPatch
    {
        private static bool Prepare() => SpringGun.On;
        private static bool Prefix(GroundVehicleNetworkTransform __instance) => !GunView.Drive(__instance);
    }

    /// <summary>An AI aircraft without a standard loadout gets a random option on every station. AI pilots cannot use the gun, so that station stays empty.</summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SelectAIAircraftWeapons))]
    internal static class GunAiLoadoutPatch
    {
        private static bool Prepare() => SpringGun.On;

        private static void Postfix(Loadout __result)
        {
            if (__result == null || !GunFactory.Ready) return;
            for (int i = 0; i < __result.mounts.Count; i++)
                if (__result.mounts[i].WeaponMount == GunFactory.Mount) __result.mounts[i] = Loadout.Mount.Empty;
        }
    }

    /// <summary>The gun cannot move: move orders of team mates do nothing.</summary>
    [HarmonyPatch]
    internal static class GunMoveOrderPatch
    {
        private static bool Prepare() => SpringGun.On && GunNames.MoveOrder != null;
        private static MethodBase TargetMethod() => GunNames.MoveOrder;
        private static bool Prefix(GroundVehicle __instance) => !SpringGun.IsGun(__instance);
    }

    /// <summary>Owner's machine: the gun's lines go to the HUD, also when the chat is off.</summary>
    [HarmonyPatch]
    internal static class GunOwnerLinePatch
    {
        private static bool Prepare() => SpringGun.On && GunNames.OwnerLine != null;
        private static MethodBase TargetMethod() => GunNames.OwnerLine;

        private static bool Prefix(string message)
        {
            if (message == null || !message.StartsWith(GunTexts.Prefix, StringComparison.Ordinal)) return true;
            bool shown = false;
            Guard.Run("gun_line", () => shown = SpringGun.Show(message));
            return !shown;
        }
    }
}
