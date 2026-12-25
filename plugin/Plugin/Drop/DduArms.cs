using System;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Leads gun and launcher of an open DDU by the rules of ArmControl. On every machine: all of them see both turrets turn, so all of them tip the pack in the same way without a message. Only the server fires.
    /// Runs from the moment a turret gets a target until both have none; an idle DDU costs nothing here.
    /// </summary>
    public sealed class DduArms : MonoBehaviour
    {
        private Unit unit;
        private Turret gun, pack;
        private WeaponStation gunStation;
        private Transform tip, lift, gunTip;
        private readonly ArmControl control = new ArmControl();
        private float packLock, packRate, gunRate, shown = -1f;
        private bool measured, wasAside;
        private Unit kept;
        private WeaponStation keptStation;
        private int keptRounds;
        private Action step;

        private void Awake()
        {
            unit = GetComponent<Unit>();
            gun = DduDeploy.Find(transform, "gun_turn").GetComponent<Turret>();
            pack = DduDeploy.Find(transform, "pack_turn").GetComponent<Turret>();
            gunTip = DduDeploy.Find(transform, "gun_tip");
            tip = DduDeploy.Find(transform, "pack_tip");
            lift = DduDeploy.Find(transform, "pack_lift");
            step = Step;
        }

        /// <summary>From the patch on Turret.SetTarget, which runs on every machine, and once when the unit is open: a target may have come before that.</summary>
        internal void Wake()
        {
            if (!TryGetComponent(out DduDeploy deploy) || !deploy.IsOpen) return;
            if (!measured)
            {
                // the game has adapted these to the unit's skill when it appeared
                measured = true;
                packLock = LoadNames.TurretLock(pack);
                packRate = LoadNames.TurretRate(pack);
                gunRate = LoadNames.TurretRate(gun);
                gunStation = gun.GetWeaponStations()[0];
                shown = ArmRules.PackLow;
            }
            if (pack != null) LoadNames.TurretLock(pack) = float.MaxValue;                  // the turret stays locked on when the next target has the same bearing: an AGM-48 would leave at the angle of an IRM-S1. Step decides
            enabled = true;
        }

        /// <summary>Server, from the patch on Turret.AssessTargetPriority: the gun is aside for this target of the launcher and no round is away yet, so the launcher has to stay on it.</summary>
        internal bool Keeps(Turret turret, Unit target) => kept != null && target == kept && turret == pack && keptStation.Ammo >= keptRounds;

        private void FixedUpdate() => Guard.Run("ddu_arms", step);

        private void Step()
        {
            if (gun == null || pack == null || unit.disabled) { enabled = false; return; }   // destroyed: the wreck keeps its pose
            float dt = Time.fixedDeltaTime;
            ref float yaw = ref LoadNames.TurretTurn(gun);
            ref float down = ref LoadNames.TurretRise(gun);
            Unit packTarget = pack.GetTarget();
            WeaponStation packStation = pack.GetWeaponStation();
            var s = new ArmState
            {
                GunYaw = yaw, GunUp = -down, PackBearing = LoadNames.TurretTurn(pack) + 180f, GunRate = gunRate,
                GunMoves = !LoadNames.TurretBroken(gun),
                GunBusy = gun.GetTarget() != null && gunStation.Ammo > 0,
                PackAims = packTarget != null, PackAir = packStation.WeaponInfo.effectiveness.antiAir > 0f,
                PackBusy = packTarget != null && packStation.Ammo > 0 && !LoadNames.TurretBroken(pack), PackRounds = packStation.Ammo,
            };
            if (packTarget != null)
                s.PackBusy &= DduTargets.Reaches(packStation, unit, packTarget, out s.PackTarget, out s.PackUp) & (packTarget.transform.position - transform.position).sqrMagnitude < Sqr(packStation.WeaponInfo.targetRequirements.maxRange);
            control.Step(s, dt);

            LoadNames.TurretLock(pack) = control.Hold ? float.MaxValue : packLock;          // a launcher knows no safety; the turret waits for its lock time
            LoadNames.TurretRate(pack) = control.Slow ? Mathf.Min(ArmRules.PackSlowRate, packRate) : packRate;
            if (!control.GunAside) kept = null;
            else if (!wasAside) (kept, keptStation, keptRounds) = (packTarget, packStation, packStation.Ammo);
            if (control.GunAside)
            {
                gun.enabled = false;                                                        // the turret does not aim or fire meanwhile
                float up = -down;
                ArmControl.Lead(ref yaw, ref up, gunRate, dt);
                down = -up;
            }
            else if (wasAside) gun.enabled = gun.GetTarget() != null;
            wasAside = control.GunAside;

            float lowest = ArmRules.LowestGun(yaw, 2f * gunRate * dt);
            LoadNames.TurretLow(gun) = lowest;
            if (-down < lowest) down = -lowest;                                             // the turret itself leaves the elevation alone on long turns
            gun.transform.localEulerAngles = new Vector3(0f, yaw, 0f);
            gunTip.localEulerAngles = new Vector3(down, 0f, 0f);

            if (control.Tip != shown)
            {
                shown = control.Tip;
                tip.localEulerAngles = DduLayout.Tipped(shown);
                lift.localEulerAngles = DduLayout.Tipped(DduLayout.LiftFor(shown));
            }
            if (control.Idle) enabled = false;
        }

        private static float Sqr(float x) => x * x;
    }
}
