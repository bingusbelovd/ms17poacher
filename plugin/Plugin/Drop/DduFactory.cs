using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The DDU out of copies of the game's own objects. Body, network parts and the turret that only trains: RAM45 launcher (SAMTurret1). Gun turret, passive sensor, 12.7 mm rotary gun and IRM-S1 launcher: LCV25 AA.
    /// Data of the AGM-48: AFV6 AT.
    /// </summary>
    internal static class DduFactory
    {
        private const string BodyKey = "SAMTurret1", GunKey = "LightTruck1_AA", AgmKey = "6x6_1_AT";
        private const int OwnSensor = 1;                                                // Turret.TargetAcquisitionMode.assignedTargetDetectors

        public static AudioClip[] Clips { get; private set; } = new AudioClip[DduLayout.Sounds.Length];

        /// <summary>From LoadFactory, once.</summary>
        public static void Build(Encyclopedia e, GameObject frame)
        {
            VehicleDefinition body = LoadFactory.Find(e.vehicles, BodyKey), aa = LoadFactory.Find(e.vehicles, GunKey), at = LoadFactory.Find(e.vehicles, AgmKey);
            VehicleDefinition d = LoadFactory.Copy(body, LoadType.Ddu.UnitKey);
            LoadFactory.Name(d, LoadType.Ddu);
            d.roleIdentity = DduSettings.Role;
            d.radarSize = 0f;
            d.CanSlingLoad = false;                                                     // it opens once and stays where it is
            d.unitPrefab = Unit(body, aa, at, d, frame);
            AudioClip[] loaded = Resources.FindObjectsOfTypeAll<AudioClip>();
            Clips = Array.ConvertAll(DduLayout.Sounds, n => loaded.FirstOrDefault(c => c.name == n));
        }

        private static GameObject Unit(VehicleDefinition body, VehicleDefinition aa, VehicleDefinition at, VehicleDefinition d, GameObject frame)
        {
            GameObject go = LoadFactory.Unit(LoadType.Ddu, body.unitPrefab);
            LoadFactory.Remove(go.GetComponent<MeshRenderer>());
            LoadFactory.Remove(go.GetComponent<MeshCollider>());
            LoadFactory.Remove(go.GetComponent<ImpactDetector>());
            GroundVehicle v = go.GetComponent<GroundVehicle>();
            v.definition = d;
            LoadNames.Mobile.SetValue(v, false);
            LoadNames.Navigates.SetValue(v, false);
            LoadNames.Wreckage.SetValue(v, null);                                       // a stock wreck never goes away; it burns for 5 s and is gone
            LoadNames.VehicleFrame.SetValue(v, frame);
            LoadNames.Travel.SetValue(v, DduSettings.Suspension);
            LoadNames.Spring.SetValue(v, DduSettings.Spring);
            LoadNames.Damper.SetValue(v, DduSettings.Damper);
            LoadNames.Friction.SetValue(v, DduSettings.Friction);
            LoadNames.Deployables.SetValue(v, LoadNames.None(LoadNames.Deployables));       // DduDeploy moves everything

            BoxCollider ramp = go.GetComponent<BoxCollider>();                          // must stay the first one: a drop over the ramp switches it on and takes it away later
            ramp.enabled = false;
            ramp.center = new Vector3(0f, 0.1f - LoadType.Ddu.Size.y / 2f, 0f);
            ramp.size = new Vector3(LoadType.Ddu.Size.x, 0.2f, LoadType.Ddu.Size.z);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.sharedMaterial = ramp.sharedMaterial;
            box.center = Vector3.zero;
            box.size = LoadType.Ddu.Size;

            Transform packTurn = Child(go.transform, "turret");
            packTurn.SetParent(LoadFactory.Holder, false);
            Clear(go.transform, null);
            GameObject donor = UnityEngine.Object.Instantiate(aa.unitPrefab, LoadFactory.Holder, false);
            try { Arm(go, v, packTurn, donor.transform, at); }
            finally { UnityEngine.Object.DestroyImmediate(donor); }

            AudioSource voice = go.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            voice.minDistance = 10f;
            voice.maxDistance = 400f;
            go.AddComponent<LoadGear>();
            go.AddComponent<DduDeploy>();
            go.AddComponent<DduArms>().enabled = false;
            return go;
        }

        private static Transform Child(Transform t, string path) => t.Find(path) ?? throw new InvalidOperationException($"{t.name} has no object {path} any more");

        private static void Clear(Transform t, Transform but)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                if (t.GetChild(i) != but) UnityEngine.Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        private static void Arm(GameObject go, GroundVehicle v, Transform packTurn, Transform donor, VehicleDefinition at)
        {
            // stock objects that become nodes of ours and keep their components: only a collider on the object of a UnitPart takes damage
            Transform gunTurn = Child(donor, "AATurret"), gunTip = Child(gunTurn, "elevationTransform"), gunNode = Child(gunTip, "weapons_a2a/gun"), irmNode = Child(gunTip, "weapons_a2a/launcher"), eye = Child(gunTip, "scanner");
            Transform packTip = Child(packTurn, "missileLauncher"), spare = LoadFactory.Node("spare", donor, Vector3.zero);
            MissileLauncher stockAgm = at.unitPrefab.GetComponentInChildren<MissileLauncher>(true), stockIrm = irmNode.GetComponent<MissileLauncher>();
            LoadFactory.Remove(packTip.GetComponent<MissileLauncher>());
            LoadFactory.Remove(packTip.GetComponent<AudioSource>());
            Clear(packTip, null);
            foreach (Transform t in new[] { gunTip, gunNode, irmNode, eye, packTip }) t.SetParent(spare, false);
            Clear(gunTurn, null);
            Clear(gunTip, null);
            Clear(packTurn, null);

            var made = new Dictionary<string, Transform>();
            var ready = new Dictionary<string, Transform> { ["gun_turn"] = gunTurn, ["gun_tip"] = gunTip, ["muzzle"] = gunNode, ["eye"] = eye, ["pack_turn"] = packTurn, ["pack_tip"] = packTip };
            foreach (DduNode n in DduLayout.Nodes)
            {
                Transform parent = n.Parent == null ? go.transform : made[n.Parent];
                Transform t = ready.TryGetValue(n.Name, out Transform stock) ? stock : new GameObject(n.Name).transform;
                Hold(t, parent, n.Name, n.Closed, n.Turned0);
                made[n.Name] = t;
            }

            MissileLauncher agm = Launcher(UnityEngine.Object.Instantiate(irmNode, packTip, false), packTip, "launcher_agm", v, stockAgm, DduLayout.AgmTubes, "tube_agm_", DduSettings.Agm);
            MissileLauncher irm = Launcher(irmNode, packTip, "launcher_irm", v, stockIrm, DduLayout.IrmTubes, "tube_irm_", DduSettings.Irm);
            agm.info = Info(stockAgm.info, "agm", DduSettings.AgmMin, DduSettings.AgmMax, DduSettings.AgmMass, DduSettings.AgmCost);
            agm.info.effectiveness.antiAir = 0f;                                        // the stock value would spend the four AGM-48 on slow helicopters
            irm.info = Info(stockIrm.info, "irm", DduSettings.IrmMin, DduSettings.IrmMax, DduSettings.IrmMass, DduSettings.IrmCost);

            Gun gun = gunNode.GetComponent<Gun>();
            gun.attachedUnit = v;
            gun.velocityInherit = go.GetComponent<Rigidbody>();
            gun.info = Info(gun.info, "gun", gun.info.targetRequirements.minRange, DduSettings.GunMax, gun.info.massPerRound, gun.info.costPerRound);
            LoadNames.GunBelt.SetValue(gun, DduSettings.GunBelt);
            LoadNames.GunBelts.SetValue(gun, DduSettings.GunSpareBelts);
            LoadNames.GunSpin.SetValue(gun, made["barrels"]);
            LoadNames.GunSpinRate.SetValue(gun, DduSettings.BarrelSpin);

            TargetDetector sensor = gunTurn.GetComponent<TargetDetector>();
            LoadNames.SensorUnit.SetValue(sensor, v);
            LoadNames.SensorEye.SetValue(sensor, null);                                 // without a scan point it does not scan: DduDeploy gives it the eye when the unit is open
            LoadNames.SensorRange.SetValue(sensor, DduSettings.SensorRange);
            LoadNames.SensorZoom.SetValue(sensor, DduSettings.SensorMagnification);
            LoadNames.SensorSpeed.SetValue(sensor, DduSettings.SensorMaxSpeed);
            LoadNames.SensorCheck.SetValue(sensor, DduSettings.SensorInterval);
            LoadNames.SensorAlert.SetValue(sensor, DduSettings.SensorAlertInterval);

            // two turrets, three stations, one sensor: gun and missiles may work on different targets at the same time
            Turret gunTurret = gunTurn.GetComponent<Turret>(), packTurret = packTurn.GetComponent<Turret>();
            var aaStations = (WeaponStation[])LoadNames.TurretStations.GetValue(gunTurret);
            WeaponStation gunStation = aaStations.First(s => s.Weapons.Contains(gun)), irmStation = aaStations.First(s => s != gunStation), agmStation = ((WeaponStation[])LoadNames.TurretStations.GetValue(packTurret))[0];
            irmStation.Weapons = new List<Weapon> { irm };
            agmStation.Weapons = new List<Weapon> { agm };
            Control(gunTurret, v, sensor, gunTurn, gunTip, ArmRules.GunLow, ArmRules.GunHigh, gunStation);
            Control(packTurret, v, sensor, packTip, made["pack_aim"], 0f, 0f, agmStation, irmStation);      // lowest = highest: the turret never touches the elevation, DduArms tips the pack

            Part(gunTurn, v, DduLayout.GunBoxCentre, DduLayout.GunBoxSize);
            Part(packTurn, v, Vector3.zero, Vector3.zero);
            Part(packTip, v, DduLayout.PackBoxCentre, DduLayout.PackBoxSize);
        }

        private static void Hold(Transform t, Transform parent, string name, Vector3 at, Vector3 turned)
        {
            t.name = name;
            t.SetParent(parent, false);
            t.localPosition = at;
            t.localEulerAngles = turned;
            t.localScale = Vector3.one;
            t.gameObject.layer = PhysicsLayers.Default;
            LoadFactory.Remove(t.GetComponent<MeshRenderer>());
            LoadFactory.Remove(t.GetComponent<MeshFilter>());
        }

        private static WeaponInfo Info(WeaponInfo stock, string tag, float min, float max, float mass, float cost)
        {
            WeaponInfo i = LoadFactory.Copy(stock, LoadType.Ddu.UnitKey + "_" + tag);
            i.targetRequirements.minRange = min;
            i.targetRequirements.maxRange = max;
            i.massPerRound = mass;
            i.costPerRound = cost;
            return i;
        }

        private static MissileLauncher Launcher(Transform node, Transform parent, string name, GroundVehicle v, MissileLauncher data, Vector3[] tubes, string tube, int rounds)
        {
            MissileLauncher m = node.GetComponent<MissileLauncher>();
            (object push, object interval, object reload) = (LoadNames.LaunchPush.GetValue(data), LoadNames.LaunchInterval.GetValue(data), LoadNames.LaunchReload.GetValue(data));
            Hold(node, parent, name, Vector3.zero, Vector3.zero);
            var smoke = (ParticleSystem)LoadNames.LaunchSmoke.GetValue(m);
            Clear(node, smoke != null ? smoke.transform : null);
            m.attachedUnit = v;
            m.missile = data.missile;
            m.ammo = rounds;
            LoadNames.LaunchPush.SetValue(m, push);
            LoadNames.LaunchInterval.SetValue(m, interval);
            LoadNames.LaunchReload.SetValue(m, reload);
            LoadNames.LaunchCells.SetValue(m, tubes.Select((p, i) => LoadFactory.Node(tube + i, node, p)).ToArray());
            return m;
        }

        private static void Control(Turret t, GroundVehicle v, TargetDetector sensor, Transform turn, Transform tip, float low, float high, params WeaponStation[] stations)
        {
            LoadNames.TurretUnit.SetValue(t, v);
            LoadNames.TurretMode.SetValue(t, Enum.ToObject(LoadNames.TurretMode.FieldType, OwnSensor));
            LoadNames.TurretDetectors.SetValue(t, new List<TargetDetector> { sensor });
            LoadNames.TurretStations.SetValue(t, stations);
            LoadNames.TurretTip.SetValue(t, tip);
            LoadNames.TurretLow(t) = low;
            LoadNames.TurretHigh.SetValue(t, high);
            LoadNames.TurretRate(t) = DduSettings.TraverseRate;
            LoadNames.TurretRange.SetValue(t, 1000f);                                   // no end stop
            LoadNames.TurretTipRate.SetValue(t, ArmRules.GunTipRate);
            LoadNames.TurretLock(t) = DduSettings.LockTime;
            LoadNames.TurretInterval.SetValue(t, DduSettings.ChooseInterval);           // a little less than the scan, or it would choose at every second one only
            LoadNames.TurretAgain.SetValue(t, true);
            LoadNames.TurretParts.SetValue(t, new[] { turn.GetComponent<UnitPart>() });
            LoadNames.TurretStowed.SetValue(t, true);
        }

        /// <summary>Its collider stays off until the unit is open.</summary>
        private static void Part(Transform t, GroundVehicle v, Vector3 centre, Vector3 size)
        {
            UnitPart p = t.GetComponent<UnitPart>();
            p.parentUnit = v;
            p.rb = v.GetComponent<Rigidbody>();
            p.mass = 0f;
            LoadNames.Critical.SetValue(p, false);
            LoadNames.Debris.SetValue(p, new GameObject[0]);
            foreach (Collider c in t.GetComponents<Collider>()) if (!(c is BoxCollider) || size == Vector3.zero) LoadFactory.Remove(c);
            if (size == Vector3.zero) return;
            BoxCollider box = t.TryGetComponent(out BoxCollider b) ? b : t.gameObject.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
            box.enabled = false;
        }
    }
}
