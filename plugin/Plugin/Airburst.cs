using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MS17Poacher.Runtime;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The RG-155: a forward fixed gun of the game (Gun, WeaponInfo and WeaponMount are in the bundle, unity\Assets\Mod\Editor\Rg155Model.cs) that fires the game's own guided 155 mm shell. The server
    /// flies the shell and decides all damage. Here is only what the stock parts do not do: airburst against aircraft and missiles, a lead for fast targets, a shot without a target, the count of rounds
    /// of players who are not the host, the hidden beam and the muzzle flash. One private member or patch missing after a game update: the gun is not offered, everything else goes on.
    /// </summary>
    internal static class Airburst
    {
        private static readonly List<string> Missing = new List<string>();

        private static AccessTools.FieldRef<T, F> Ref<T, F>(string name) where T : class
        {
            if (AccessTools.Field(typeof(T), name)?.FieldType == typeof(F)) return AccessTools.FieldRefAccess<T, F>(name);
            Missing.Add($"{typeof(T).Name}.{name}");
            return null;
        }

        public static readonly AccessTools.FieldRef<Missile, float> GLimit = Ref<Missile, float>("gLimit"), TurnRate = Ref<Missile, float>("maxTurnRate");
        public static readonly AccessTools.FieldRef<MissileSeeker, Missile> Shell = Ref<MissileSeeker, Missile>("missile");
        public static readonly AccessTools.FieldRef<MissileSeeker, Unit> Target = Ref<MissileSeeker, Unit>("targetUnit");
        public static readonly AccessTools.FieldRef<InertialSeekerShell, float> TimeToTarget = Ref<InertialSeekerShell, float>("timeToTarget"), MaxTargetSpeed = Ref<InertialSeekerShell, float>("maxTargetSpeed"),
            Cep = Ref<InertialSeekerShell, float>("CEP");
        public static readonly AccessTools.FieldRef<InertialSeekerShell, Vector3> Error = Ref<InertialSeekerShell, Vector3>("error");
        public static readonly AccessTools.FieldRef<InertialSeekerShell, bool> UseDatalink = Ref<InertialSeekerShell, bool>("useDatalink");
        public static readonly AccessTools.FieldRef<Gun, int> BulletsLoaded = Ref<Gun, int>("bulletsLoaded"), TriggerTicks = Ref<Gun, int>("ticksSinceTriggerPull");
        public static readonly AccessTools.FieldRef<Gun, ParticleSystem[]> MuzzleParticles = Ref<Gun, ParticleSystem[]>("muzzleParticles");
        public static readonly AccessTools.FieldRef<Gun, Transform[]> Muzzles = Ref<Gun, Transform[]>("muzzles");
        private static readonly AccessTools.FieldRef<WeaponMount, bool> Disabled = Ref<WeaponMount, bool>("disabled");

        public static bool Ok => Missing.Count == 0;
        public static WeaponMount Mount { get; private set; }
        /// <summary>Our shells on the server, by seeker; true = fired without a target.</summary>
        public static readonly Dictionary<InertialSeekerShell, bool> Shells = new Dictionary<InertialSeekerShell, bool>();

        public static void OnBundleReady()
        {
            WeaponMount mount = ModAssets.Mounts.FirstOrDefault(m => m.prefab != null && m.prefab.GetComponentInChildren<AirburstGun>(true) != null);
            if (mount == null) { Log.Warn("rg155_missing"); return; }
            Mount = mount;
            foreach ((Type type, string method) in new[] { (typeof(InertialSeekerShell), nameof(InertialSeekerShell.Initialize)), (typeof(InertialSeekerShell), nameof(InertialSeekerShell.Seek)), (typeof(Gun), nameof(Gun.RemoteSingleFire)) })
                if (Ok && !Plugin.Patched(type, method)) Missing.Add($"patch {type.Name}.{method}");
            if (!Ok)
            {
                if (Disabled != null) Disabled(mount) = true;
                foreach (HardpointSet set in ModAssets.Aircraft.SelectMany(a => a.unitPrefab.GetComponentsInChildren<WeaponManager>(true)).SelectMany(w => w.hardpointSets)) set.weaponOptions.Remove(mount);      // the server's check refuses what is not in the list
                Log.Error("rg155_off", "missing", string.Join(";", Missing), "note", "another version of the game: the gun is not offered");
                return;
            }
            if (!GameManager.IsHeadless) mount.prefab.GetComponentInChildren<AirburstGun>(true).gameObject.AddComponent<AirburstFlash>();
            Log.Event("rg155_ready", "rounds", mount.ammo, "mass", mount.emptyMass + mount.ammo * mount.info.massPerRound, "cost", mount.emptyCost + mount.ammo * mount.info.costPerRound);
        }

        /// <summary>Server: fuze and guidance of one shell at the moment it leaves the muzzle. Returns the fuze, for the log.</summary>
        public static string Aim(AirburstGun gun, InertialSeekerShell seeker, Missile shell, Unit target)
        {
            GLimit(shell) = gun.gLimit;
            TurnRate(shell) = gun.turnRate;
            Vector3 v = shell.rb.linearVelocity, to = Vector3.zero;
            if (target != null) to = target.transform.position - shell.transform.position;
            bool air = (target is Aircraft || target is Missile) && target.radarAlt > gun.airTargetHeight;
            if (air && Vector3.Dot(to, (v - Speed(target)).normalized) <= gun.fuzeArmDistance)
            {
                // The game's fuze also fires on a target the shell is moving away from and puts the burst back at the closest point: a target behind us would be hit by a shot forward, one abeam would set
                // the shell off at our own nose. So a closest approach that is not well ahead makes this a shot without a target.
                shell.SetTarget(null);
                target = null;
                air = false;
            }
            if (!air)                                   // aircraft get the stock shell's own 80 m, else every shot at one that flies straight would hit out to 10 km; the error grows with the flight time
            {
                Error(seeker) *= gun.cep / Mathf.Max(Cep(seeker), 1f);
                Cep(seeker) = gun.cep;
            }
            foreach (InertialSeekerShell gone in Shells.Keys.Where(k => k == null).ToList()) Shells.Remove(gone);
            Shells[seeker] = target == null;
            if (target == null)
            {
                UseDatalink(seeker) = false;            // FactionHQ.IsTargetBeingTracked(null) would throw in every physics step and stop steering, drag and the contact fuze
                TimeToTarget(seeker) = Mathf.Max(Kinematics.FallTime(shell.GlobalPosition().y, v.y), 0f);
                return "contact";
            }
            if (air)
            {
                MaxTargetSpeed(seeker) = 2000f;         // the stock shell leads every target as if it flew 30 m/s at most
                shell.SetProxyFuse(target.transform, target.rb);
                // A shell that has passed its target would climb for minutes, up to 20 km, and count as an attack on it all the while.
                seeker.StartSlowUpdateDelayed(0.5f, () => Guard.Run("rg155_miss", () =>
                {
                    if (!shell.disabled && (target == null || Passed(target.transform.position - shell.transform.position, shell.rb.linearVelocity - Speed(target))))
                        shell.Detonate(shell.rb.linearVelocity, hitArmor: false, hitTerrain: false);
                }));
            }
            to.y = 0f;
            v.y = 0f;
            TimeToTarget(seeker) = Mathf.Max(to.magnitude, 10f) / Mathf.Max(Vector3.Dot(to.normalized, v), 10f);     // the game starts with 10 s and aims 490 m too high until its first check
            return air ? "airburst" : "contact";
        }

        /// <summary>Getting farther away, over the ground too: a shell on a high arc climbs away from a slow target and still comes down on it.</summary>
        private static bool Passed(Vector3 to, Vector3 closing) => Vector3.Dot(to, closing) < 0f && to.x * closing.x + to.z * closing.z < 0f;

        private static Vector3 Speed(Unit u) => u.rb != null ? u.rb.linearVelocity : Vector3.zero;
    }

    /// <summary>The game starts seekers on the server only, after the shell has its owner and its speed.</summary>
    [HarmonyPatch(typeof(InertialSeekerShell), nameof(InertialSeekerShell.Initialize))]
    internal static class AirburstShellPatch
    {
        private static bool Prepare() => Airburst.Ok;

        private static void Postfix(InertialSeekerShell __instance, Unit target)
        {
            Missile shell = Airburst.Shell(__instance);
            AirburstGun gun = shell != null && shell.owner is Aircraft ? shell.owner.GetComponentInChildren<AirburstGun>() : null;
            if (gun == null) return;
            Guard.Run("rg155_shell", () =>
            {
                string fuze = Airburst.Aim(gun, __instance, shell, target);
                if (shell.owner.NetworkHQ != null) shell.owner.NetworkHQ.missionStatsTracker.MunitionCost(shell.owner, gun.GetComponent<Gun>().info.costPerRound);      // the game counts only bullets
                Log.Event("rg155_shot", "fuze", fuze, "target", target != null ? target.name : "none", "distance", target != null ? Vector3.Distance(target.transform.position, shell.transform.position) : 0f);
                if (fuze == "airburst") shell.onDisableUnit += _ => Guard.Run("rg155_burst", () => Log.Event("rg155_burst", "target", target != null ? target.name : "gone", "miss", target != null ? Vector3.Distance(target.transform.position, shell.transform.position) : -1f));
            });
        }
    }

    /// <summary>Server, every physics step of a shell: a target that no longer exists, and the free flight of a shot without one.</summary>
    [HarmonyPatch(typeof(InertialSeekerShell), nameof(InertialSeekerShell.Seek))]
    internal static class AirburstFlightPatch
    {
        private static bool Prepare() => Airburst.Ok;

        private static void Prefix(InertialSeekerShell __instance)
        {
            if (Airburst.Shells.ContainsKey(__instance) && Airburst.Target(__instance) == null) Airburst.UseDatalink(__instance) = false;       // the game asks a unit that is gone for its place; the shell keeps the last one it knew
        }

        private static void Postfix(InertialSeekerShell __instance)
        {
            if (!Airburst.Shells.TryGetValue(__instance, out bool free) || !free) return;
            Missile shell = Airburst.Shell(__instance);
            shell.SetAimpoint(shell.GlobalPosition() + shell.rb.linearVelocity, Vector3.zero);      // nose along the path = plain ballistic; the game would steer to a computed impact point and, from high up, fall up to 100 m short
        }
    }

    /// <summary>A shot of another machine's player. Server: rounds and rate, which the game does not check. Everywhere: the count goes down and the barrel moves.</summary>
    [HarmonyPatch(typeof(Gun), nameof(Gun.RemoteSingleFire))]
    internal static class AirburstRemoteShotPatch
    {
        private static bool Prepare() => Airburst.Ok;

        private static bool Prefix(Gun __instance)
        {
            if (!__instance.TryGetComponent(out AirburstGun gun)) return true;
            if (!__instance.IsAttached()) return true;              // torn off: the game refuses the shot by itself, and the component must not wake up
            if (NetworkManagerNuclearOption.i.Server.Active)
            {
                float now = Time.timeSinceLevelLoad;
                if (__instance.ammo <= 0 || now < gun.nextServerShot - gun.slack) return false;
                gun.nextServerShot = Mathf.Max(gun.nextServerShot, now) + gun.minInterval;
            }
            __instance.ammo = Mathf.Max(__instance.ammo - 1, 0);    // the game leaves it full on every other machine, so rearming would give nothing
            ref int loaded = ref Airburst.BulletsLoaded(__instance);
            loaded = Mathf.Max(loaded - 1, 0);
            Airburst.TriggerTicks(__instance) = 1000;               // 0 on a gun that never woke up, which FixedUpdate would take for a pulled trigger
            __instance.enabled = true;                              // before the shot: recoil and sound run only while the component is on
            return true;
        }
    }

    /// <summary>Server: the game's other way to fire from another machine, the held trigger of automatic guns. An honest client never uses it for this gun; it would pass the count and the rate above.</summary>
    [HarmonyPatch(typeof(Gun), nameof(Gun.Fire))]
    internal static class AirburstHeldTriggerPatch
    {
        private static bool Prepare() => Airburst.Ok;

        private static bool Prefix(Gun __instance) =>
            __instance.attachedUnit == null || __instance.attachedUnit.LocalSim || !NetworkManagerNuclearOption.i.Server.Active || !__instance.TryGetComponent(out AirburstGun _);
    }

    /// <summary>The beam in the gap carries the game's stores. The gun has its own two hangers under the spars.</summary>
    [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.ShowPylon))]
    internal static class AirburstBeamPatch
    {
        private static void Postfix(Hardpoint __instance, bool weaponLoaded)
        {
            if (weaponLoaded && Airburst.Mount != null && __instance.Pylon != null && __instance.GetMount().WeaponMount == Airburst.Mount) __instance.Pylon.enabled = false;
        }
    }

    /// <summary>The game draws a random load for AI aircraft when a mission forbids all standard ones. A guided airburst gives no warning, so AI pilots do not get the gun; loads chosen in the mission editor stay.</summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SelectAIAircraftWeapons))]
    internal static class AirburstAiPatch
    {
        private static void Postfix(Loadout __result)
        {
            if (__result == null || Airburst.Mount == null) return;
            for (int i = 0; i < __result.mounts.Count; i++)
                if (__result.mounts[i].WeaponMount == Airburst.Mount) __result.mounts[i] = Loadout.Mount.Empty;
        }
    }

    /// <summary>
    /// On the hanging gun: fire and smoke of the game's own 155 mm howitzer, copied when the gun appears, so nothing of the game is in the mod's files. Two of its jets blow sideways; they sit at the slots
    /// of our brake. Without the howitzer the gun fires without a flash.
    /// </summary>
    public sealed class AirburstFlash : MonoBehaviour
    {
        private const string HowitzerKey = "HLT-MART";      // jsonKey, not the asset's name
        private const float SlotsBehindMuzzle = 0.33f;

        private void Start() => Guard.Run("rg155_flash", () =>
        {
            Gun own = GetComponent<Gun>();
            VehicleDefinition howitzer = Encyclopedia.i.vehicles.FirstOrDefault(v => v != null && v.jsonKey == HowitzerKey);
            Gun stock = howitzer != null && howitzer.unitPrefab != null ? howitzer.unitPrefab.GetComponentsInChildren<Gun>(true).FirstOrDefault(g => Airburst.MuzzleParticles(g)?.Length > 0) : null;
            if (stock == null || Airburst.Muzzles(own).Length == 0 || Airburst.Muzzles(stock).Length == 0) { Log.Warn("rg155_no_flash"); return; }
            Transform muzzle = Airburst.Muzzles(own)[0], from = Airburst.Muzzles(stock)[0];
            var made = new List<ParticleSystem>();
            foreach (ParticleSystem p in Airburst.MuzzleParticles(stock))
            {
                if (p == null) continue;
                Vector3 at = from.InverseTransformPoint(p.transform.position);
                Quaternion turn = Quaternion.Inverse(from.rotation) * p.transform.rotation;
                if (Mathf.Abs((turn * Vector3.forward).x) > 0.7f) at.z -= SlotsBehindMuzzle;
                ParticleSystem copy = Instantiate(p.gameObject, p.transform == from ? muzzle : transform, false).GetComponent<ParticleSystem>();
                copy.transform.SetPositionAndRotation(muzzle.TransformPoint(at), muzzle.rotation * turn);
                ParticleSystem.MainModule main = copy.main;
                main.playOnAwake = false;
                // The howitzer stands still, we do not. As on the game's aircraft guns: the short fire moves with the muzzle (left in the world, it hung back over the nose at 150 m/s); the smoke stays in
                // the world, starts with the speed of the aircraft and is braked by its own drag.
                bool fire = main.startLifetime.constantMax <= 0.2f;
                main.simulationSpace = fire ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.Custom;
                if (!fire)
                {
                    main.customSimulationSpace = Datum.origin;
                    ParticleSystem.InheritVelocityModule inherit = copy.inheritVelocity;
                    inherit.enabled = true;
                    inherit.mode = ParticleSystemInheritVelocityMode.Initial;
                    inherit.curve = 1f;
                }
                copy.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                made.Add(copy);
            }
            Airburst.MuzzleParticles(own) = made.ToArray();
        });
    }
}
