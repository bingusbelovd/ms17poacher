using System.Threading;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The gun, or another big load (BoxOnRail), under its carrier, as a weapon of its own. Up to game 0.34.6 the stock class MountedCargo did this. 0.35 has no such class any more: UnitCargo lets vehicles roll out of a cargo ramp to the
    /// rear, with an airdrop frame and three chutes, and MountedUnit puts nothing but aircraft into the world. This is what MountedCargo did for the gun, on the calls of 0.35: the key is pressed, the load
    /// leaves with the next physics step, straight down at RailSpeed, and the server makes the unit. The game's own launch messages carry the release to all players.
    /// Clients need nothing new from the game: every machine has this class, because every player needs the mod.
    /// </summary>
    public abstract class LoadOnRail : Weapon
    {
        /// <summary>From GunFactory. Static: the copies the game makes of the mount need no fields of ours that way.</summary>
        internal static AudioClip Sound;
        internal static float Loudness;

        private UnitPart part;
        private Vector3 place;
        private bool fired, lost;

        protected abstract float LoadMass { get; }
        protected abstract UnitDefinition Load { get; }
        /// <summary>null: the one the mount's prefab brings.</summary>
        protected virtual WeaponInfo Info => null;
        /// <summary>Does the load come down, broken, when the part it hangs on breaks off?</summary>
        protected virtual bool FallsBroken => true;
        /// <summary>Server, right after the unit has been made.</summary>
        protected virtual void Released(Unit unit, Unit carrier) { }

        private void Awake()
        {
            enabled = false;
            ammo = 1;
            Rearmable = false;                                          // like the game's own cargo: a rearm truck cannot bring a gun
            if (Info != null) info = Info;
        }

        public override void AttachToHardpoint(Aircraft aircraft, Hardpoint hardpoint, WeaponMount mount)
        {
            base.AttachToHardpoint(aircraft, hardpoint, mount);
            part = hardpoint.part;
            part.OnDetach += PartLost;
            attachedUnit = part.parentUnit;
            place = transform.localPosition;
            Weigh(1f);
        }

        /// <summary>Mass, drag and radar echo of the load on the carrier: 1 = on, -1 = off.</summary>
        private void Weigh(float sign)
        {
            if (hardpoint == null) return;
            hardpoint.ModifyMass(sign * LoadMass);
            hardpoint.ModifyDrag(sign * mount.GetDragPerRound());
            hardpoint.ModifyRCS(sign * mount.GetRCSPerRound());
        }

        /// <summary>WeaponStation.LaunchMount calls it on every machine: at the owner when the key is pressed, at the server when his message arrives, at the others when the server's does.</summary>
        public override void Fire(Unit owner, Unit target, Vector3 inheritedVelocity, WeaponStation weaponStation, GlobalPosition aimpoint)
        {
            if (fired || !(owner is Aircraft aircraft)) return;
            if (hardpoint != null) hardpoint.SpringOpenBayDoors();
            fired = true;
            attachedUnit = owner;
            ammo = 0;
            weaponStation.AccountAmmo();                                // LaunchMount of 0.35 counts nothing for cargo and leaves that to the weapon; without this clients would keep one round
            if (aircraft.IsServer) aircraft.RpcLaunchMissile(weaponStation.Number, target, aimpoint);
            else if (aircraft.HasAuthority) aircraft.CmdLaunchMissile(weaponStation.Number, target, aimpoint);
            if (hardpoint != null && !hardpoint.part.IsDetached()) LetGo(owner).Forget();
        }

        private async UniTaskVoid LetGo(Unit owner)
        {
            CancellationToken cancel = destroyCancellationToken;
            Clunk();
            await UniTask.WaitForFixedUpdate();
            if (cancel.IsCancellationRequested || lost) return;         // the aircraft is gone, or PartLost was faster
            part.OnDetach -= PartLost;
            gameObject.SetActive(false);                                // LoadLeaves takes over on clients
            Weigh(-1f);
            if (owner == null || !owner.IsServer) return;
            Vector3 velocity = owner.rb.GetPointVelocity(transform.position) - transform.up * GunSettings.RailSpeed;
            Unit unit = NetworkSceneSingleton<Spawner>.i.SpawnUnit(Load, transform.position, transform.rotation, velocity, owner, owner.GetPlayer());
            unit.displayDetail = 2f;
            Released(unit, owner);
            if (unit is GroundVehicle vehicle) vehicle.SetHoldPosition(owner.GetPlayer() != null);
        }

        /// <summary>The part it hangs on breaks off: the load comes down broken.</summary>
        private void PartLost(UnitPart lostPart)
        {
            if (this == null || !gameObject.activeSelf) return;
            lostPart.OnDetach -= PartLost;
            gameObject.SetActive(false);
            Weigh(-1f);
            lost = true;
            if (!FallsBroken || attachedUnit == null || !attachedUnit.IsServer) return;
            Vector3 velocity = lostPart.rb != null ? lostPart.rb.GetPointVelocity(transform.position) : Vector3.zero;
            NetworkSceneSingleton<Spawner>.i.SpawnUnit(Load, transform.position, transform.rotation, velocity, attachedUnit, attachedUnit.GetPlayer()).DisableUnit();
        }

        public override void Rearm(int ammoToRearm, WeaponStation weaponStation)
        {
            if (!fired) return;
            this.weaponStation = weaponStation;
            transform.localPosition = place;
            fired = false;
            ammo = 1;
            gameObject.SetActive(true);
            part.OnDetach += PartLost;
            Weigh(1f);
            ReportReloading(false);
        }

        /// <summary>A mission may take a load away or give it back; the game does it for MountedMissile and MountedUnit and leaves other weapons to SetAmmoLevel.</summary>
        public override void ForceRemoval()
        {
            if (fired || lost) return;
            part.OnDetach -= PartLost;
            gameObject.SetActive(false);
            Weigh(-1f);
            fired = true;
            ammo = 0;
        }

        public override void SetAmmoLevel(float ratio)
        {
            if (ratio >= 0.5f) Rearm(1, weaponStation);
            else ForceRemoval();
        }

        public override int GetAmmoLoaded() => fired ? 0 : 1;
        public override int GetAmmoTotal() => fired ? 0 : 1;
        public override float GetMass() => fired ? 0f : LoadMass;

        private void OnDestroy()
        {
            if (part != null) part.OnDetach -= PartLost;
            if (!fired && !lost && part != null) Weigh(-1f);
        }

        /// <summary>The game's own sound of a store that lets go, on the hardpoint, because this object is switched off a moment later.</summary>
        private void Clunk()
        {
            if (Sound == null || GameManager.IsHeadless || transform.parent == null || SoundManager.i == null) return;
            AudioSource s = transform.parent.gameObject.AddComponent<AudioSource>();
            s.outputAudioMixerGroup = SoundManager.i.EffectsMixer;
            s.bypassListenerEffects = true;
            s.clip = Sound;
            s.volume = Loudness;
            s.pitch = Random.Range(0.9f, 1.1f);
            s.spatialBlend = 1f;
            s.dopplerLevel = 0f;
            s.spread = 5f;
            s.minDistance = 15f;
            s.maxDistance = 100f;
            s.Play();
            Destroy(s, 5f);
        }
    }

    /// <summary>The Spring Gun on the rail.</summary>
    public sealed class GunOnRail : LoadOnRail
    {
        protected override float LoadMass => GunSettings.Mass;
        protected override UnitDefinition Load => GunFactory.Definition;
        protected override WeaponInfo Info => GunFactory.Mount != null ? GunFactory.Mount.info : null;
    }
}
