using UnityEngine;

namespace MS17Poacher
{
    /// <summary>A container or a DDU on the Poacher's rail. Which one follows from the mount, so the copies the game makes of it need no fields of ours.</summary>
    public sealed class BoxOnRail : LoadOnRail
    {
        private LoadType type;

        protected override float LoadMass => type != null ? type.Mass : 0f;
        protected override UnitDefinition Load => type.Definition;
        /// <summary>It is lost with the part: a container goes up with all its ammunition the moment it is destroyed, right under the aircraft.</summary>
        protected override bool FallsBroken => false;

        public override void AttachToHardpoint(Aircraft aircraft, Hardpoint hardpoint, WeaponMount mount)
        {
            type = LoadType.Of(mount);
            base.AttachToHardpoint(aircraft, hardpoint, mount);
            // the rack belongs to the aircraft and wears its livery; the load keeps its own paint
            Transform rack = transform.parent != null ? transform.parent.Find("rack") : null;
            if (rack == null || aircraft.weaponManager == null) return;
            foreach (Renderer r in rack.GetComponentsInChildren<Renderer>(true)) aircraft.weaponManager.RegisterColorable(r);
        }

        /// <summary>Like a load out of a transport's hold: the game's judge of the landing, and a chute if there is no ground within 10 m. The containers put their chute on by themselves.</summary>
        protected override void Released(Unit unit, Unit carrier)
        {
            if (unit.TryGetComponent(out LoadGear gear)) gear.KeepClear(carrier);
            unit.gameObject.AddComponent<ImpactDetector>().Initialize(unit.definition.impactTolerance, true);
            bool chute = !LoadGear.GroundWithin(unit.transform.position, BoxSettings.ChuteHeight);
            if (chute && unit is GroundVehicle vehicle) vehicle.RpcAirdrop(carrier);
            Log.Event("load_released", "unit", unit.persistentID.Id, "type", type.UnitKey, "chute", chute);
        }
    }
}
