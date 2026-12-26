using System;
using System.Collections.Generic;
using System.Linq;
using Mirage;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Makes the gun out of copies of the game's own objects, once, while the game fills its encyclopedia: body and network parts from the RAM45 launcher, turret and gun from the HLT mobile
    /// artillery. The mount is ours (GunOnRail): 0.35 has no mounts with a ready vehicle on them any more. The stock objects are not changed and nothing of them is in the mod's files. The copies
    /// live below an inactive object, so nothing in them wakes up; the game then makes units of them as of any prefab. Side effect: GetComponentsInChildren without inactive ones finds nothing in
    /// them (GunPatches.cs, GunPrefabMassPatch).
    /// </summary>
    internal static class GunFactory
    {
        private const string BodyKey = "SAMTurret1", HowitzerKey = "HLT-MART";        // jsonKeys, not asset names
        private const int Datalink = 3;

        public static GunData Data { get; private set; }
        public static VehicleDefinition Definition { get; private set; }
        public static WeaponMount Mount { get; private set; }
        public static GameObject Prefab => Definition != null ? Definition.unitPrefab : null;
        public static bool Ready { get; private set; }

        private static Transform holder;

        /// <summary>Before the game builds its lookups: our unit and mount then get key, network index and spawn handler like stock ones. All or nothing.</summary>
        public static void Register(Encyclopedia e)
        {
            if (!Ready) Build(e);
            if (!e.vehicles.Contains(Definition)) e.vehicles.Add(Definition);
            if (!e.weaponMounts.Contains(Mount)) e.weaponMounts.Add(Mount);
        }

        /// <summary>
        /// Off for the length of one call of the game, then on again: the list of new vehicles in the mission editor, and the units of a saved mission (GunPatches.cs). Everybody else who asks finds the gun hidden:
        /// encyclopedia, holds of transports, supplies of factories and ships. Without its model it stays hidden there too: a mission maker would place grey boxes.
        /// </summary>
        public static void Hide(bool on)
        {
            if (Ready && GunNames.Hidden != null && (on || GunModel.Real != null || GameManager.IsHeadless)) GunNames.Hidden.SetValue(Definition, on);
        }

        private static T Find<T>(List<T> list, string key) where T : ScriptableObject, IHasJsonKey =>
            list.FirstOrDefault(x => x != null && x.JsonKey == key) ?? throw new InvalidOperationException($"the game has no {typeof(T).Name} {key} any more");

        private static Transform Child(Transform t, string name)
        {
            Transform c = t.Find(name);
            return c != null ? c : throw new InvalidOperationException($"{t.name} has no object {name} any more");
        }

        private static void Build(Encyclopedia e)
        {
            Data = GunData.Embedded();
            VehicleDefinition body = Find(e.vehicles, BodyKey), howitzer = Find(e.vehicles, HowitzerKey);
            if (e.vehicles.Any(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<NetworkIdentity>().PrefabHash == GunSettings.PrefabHash))
                throw new InvalidOperationException("another unit uses the network number of the gun");

            var root = new GameObject("MS17Poacher spring gun") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(root);
            holder = root.transform;
            try
            {
                MeshRenderer drawn = body.unitPrefab.GetComponent<MeshRenderer>();
                if (!GameManager.IsHeadless && drawn != null) GunModel.Paint(drawn.sharedMaterial);
                VehicleDefinition d = Define(body, howitzer);
                d.unitPrefab = Unit(howitzer, body, d);
                Mount = Hang(e);
                Definition = d;
                Ready = true;
            }
            catch
            {
                UnityEngine.Object.Destroy(root);
                throw;
            }
        }

        private static T Copy<T>(T asset, string name) where T : ScriptableObject
        {
            T c = UnityEngine.Object.Instantiate(asset);
            c.name = name;
            c.hideFlags = HideFlags.HideAndDontSave;
            return c;
        }

        private static void Remove(UnityEngine.Object x)
        {
            if (x != null) UnityEngine.Object.DestroyImmediate(x);
        }

        private static void RemoveChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        /// <summary>Takes the stock mesh off an object.</summary>
        private static void Bare(Transform t)
        {
            Remove(t.GetComponent<MeshRenderer>());
            Remove(t.GetComponent<MeshFilter>());
        }

        /// <summary>Frame of our model below an object whose origin is the unit's pivot.</summary>
        private static Transform Frame(Transform pivot)
        {
            Transform f = new GameObject("model").transform;
            f.SetParent(pivot, false);
            f.localPosition = new Vector3(0f, -Data.pivotHeight, 0f);
            return f;
        }

        private static VehicleDefinition Define(VehicleDefinition body, VehicleDefinition howitzer)
        {
            VehicleDefinition d = Copy(body, GunSettings.UnitKey);
            Vector3 size = GunData.V(Data.size);
            d.jsonKey = GunSettings.UnitKey;
            d.unitName = GunTexts.Name;
            d.code = GunTexts.ShortName;
            d.description = GunTexts.UnitText;
            d.roleIdentity = howitzer.roleIdentity;
            d.value = GunSettings.UnitValue;
            d.mass = GunSettings.Mass;
            d.captureStrength = 0f;         // never takes or holds a base; the launcher it is copied from has zeros too
            d.captureDefense = 0f;
            d.captureCapacity = 0;
            d.width = size.x;
            d.height = size.y;
            d.length = size.z;
            d.spawnOffset = new Vector3(0f, Data.pivotHeight, 0f);
            d.visibleRange = GunSettings.VisibleRange;
            d.CanSlingLoad = false;         // the hook does not ask for the owner
            // The launcher is hidden from encyclopedia, transports and supplies (its private field "disabled"), and so is the gun: only a Poacher carries it. Hide lets the mission editor have it.
            return d;
        }

        private static GameObject Unit(VehicleDefinition howitzer, VehicleDefinition body, VehicleDefinition d)
        {
            GameObject go = UnityEngine.Object.Instantiate(body.unitPrefab, holder, false);
            go.name = GunSettings.UnitKey;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.GetComponent<NetworkIdentity>().PrefabHash = GunSettings.PrefabHash;
            go.GetComponent<Rigidbody>().mass = GunSettings.Mass;
            GroundVehicle vehicle = go.GetComponent<GroundVehicle>();
            vehicle.definition = d;
            GunNames.Mobile.SetValue(vehicle, false);
            GunNames.Wreckage.SetValue(vehicle, null);        // stock wrecks never go away and would block a runway
            var chuteSystem = (GameObject)GunNames.ChuteSystem.GetValue(vehicle);
            GunNames.ChuteSystem.SetValue(vehicle, null);     // the stock cargo chute would make every height safe
            GunNames.Travel.SetValue(vehicle, GunSettings.SuspensionTravel);
            GunNames.Spring.SetValue(vehicle, GunSettings.Spring);
            GunNames.Damper.SetValue(vehicle, GunSettings.Damper);
            GunNames.Friction.SetValue(vehicle, GunSettings.Friction);

            // Hull. The first BoxCollider of the root is the one with which a vehicle slides out of a cargo hold; it stays, switched off. Everything solid during the fall must sit on the root
            // itself: GroundVehicle.ClientCollisionDelay changes only the root's layer.
            UnitPart hull = go.GetComponent<UnitPart>();
            hull.mass = GunSettings.Mass;
            BoxCollider first = go.GetComponent<BoxCollider>();
            PhysicsMaterial metal = first.sharedMaterial;
            first.enabled = false;
            first.size = new Vector3(Data.hullWidth, 0.2f, 4.5f);
            first.center = new Vector3(0f, 0.1f - Data.pivotHeight, 0f);
            Remove(go.GetComponent<MeshCollider>());
            MeshCollider skin = go.AddComponent<MeshCollider>();
            skin.convex = true;
            skin.sharedMesh = GunModel.Hull(Data);
            skin.sharedMaterial = metal;

            // The hull also gets the launcher's cook-off effects, so that a hard landing and the end are seen and heard from a distance.
            var effects = new List<DamageEffect>();
            foreach (UnitPart p in go.GetComponentsInChildren<UnitPart>(true))
                foreach (DamageEffect x in (List<DamageEffect>)GunNames.Effects.GetValue(p))
                    if (x.prefab != null && effects.All(y => y.prefab != x.prefab)) effects.Add(new DamageEffect { prefab = x.prefab, threshold = x.threshold });
            GunNames.Effects.SetValue(hull, effects);

            // Nothing of the launcher stays visible.
            Remove(go.GetComponent<ImpactDetector>());        // GunServer judges the landing
            Remove(go.GetComponent<LODGroup>());
            Bare(go.transform);
            RemoveChildren(go.transform);

            Dictionary<string, Transform> made = Arm(vehicle, howitzer, Frame(go.transform), out Turret turret, out Collider upright);
            var parts = new List<object>();
            GunData.Piece slowest = Data.pieces.Where(p => p.Moves).OrderBy(p => p.rate).First();
            foreach (GunData.Piece p in Data.pieces.Where(p => p.Moves))
            {
                object o = GunNames.NewPart();
                GunNames.PartTransform.SetValue(o, made[p.name]);
                GunNames.PartRate.SetValue(o, p.rate);
                GunNames.PartAngle0.SetValue(o, GunData.V(p.stowed));
                GunNames.PartAngle1.SetValue(o, GunData.V(p.deployed));
                GunNames.PartPos0.SetValue(o, GunData.V(p.position));
                GunNames.PartPos1.SetValue(o, GunData.V(p.position));
                GunNames.PartStays.SetValue(o, true);         // once up it never folds again, not even when it burns
                if (p == slowest)                             // the stock code frees the turret when all pieces have arrived
                {
                    GunNames.PartTurret.SetValue(o, turret);
                    GunNames.PartCollider.SetValue(o, upright);
                }
                parts.Add(o);
            }
            if (GunSettings.UseChute)
            {
                try { GunChute.Add(vehicle, chuteSystem, Data); }
                catch (Exception x) { Log.Source.LogWarning($"[MS17Poacher] spring_gun_without_chute reason=\"{x.Message}\""); }
            }
            GunNames.Deployables.SetValue(vehicle, GunNames.Parts(parts));

            go.AddComponent<GunView>();
            go.AddComponent<GunLook>();
            go.AddComponent<GunServer>();
            return go;
        }

        /// <summary>
        /// The howitzer's turret object becomes our turntable, its elevating object our cradle, its barrel our tube: the stock components sit on them and keep their sounds and muzzle effects.
        /// All its meshes and colliders go.
        /// </summary>
        private static Dictionary<string, Transform> Arm(GroundVehicle vehicle, VehicleDefinition howitzer, Transform frame, out Turret turret, out Collider upright)
        {
            GameObject donor = UnityEngine.Object.Instantiate(howitzer.unitPrefab, holder, false);
            try
            {
                Transform table = Child(donor.transform, "ArtilleryTurret"), cradle = Child(table, "GunElevation"), tube = Child(cradle, "Barrel");
                foreach (Transform extra in new[] { table.Find("cylinder"), cradle.Find("Piston") })
                    if (extra != null) UnityEngine.Object.DestroyImmediate(extra.gameObject);
                foreach (Collider c in table.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
                foreach (Transform t in new[] { table, cradle, tube }) Bare(t);
                Dictionary<string, Transform> made = GunModel.Build(frame, Data, new Dictionary<string, Transform> { [Data.turntable] = table, [Data.cradle] = cradle, [Data.tube] = tube });

                // muzzle flash, smoke and the point the shell leaves from; cradle and tube share their origin
                foreach (ParticleSystem s in cradle.GetComponentsInChildren<ParticleSystem>(true)) s.transform.localPosition = GunData.V(Data.muzzle);

                UnitPart part = table.GetComponent<UnitPart>();
                part.parentUnit = vehicle;
                part.mass = 0f;
                GunNames.Critical.SetValue(part, true);                              // as on the launcher: one burst into the gun is enough
                GunNames.FragmentObjects.SetValue(part, new GameObject[0]);          // they were the howitzer's meshes
                BoxCollider box = table.gameObject.AddComponent<BoxCollider>();      // on the object of the part, or a hit would do nothing
                box.center = GunData.V(Data.uprightCentre);
                box.size = GunData.V(Data.uprightSize);
                box.enabled = false;
                upright = box;

                Gun gun = cradle.GetComponent<Gun>();
                WeaponInfo info = Copy(gun.info, GunSettings.UnitKey + "_gun");
                info.weaponName = GunTexts.Name;
                info.shortName = GunTexts.ShortName;
                info.description = GunTexts.UnitText;
                info.fireInterval = GunSettings.SecondsBetweenShots;
                info.muzzleVelocity = info.maxSpeed = GunSettings.MuzzleVelocity;
                info.targetRequirements.minRange = GunSettings.MinRange;
                info.targetRequirements.maxRange = GunSettings.MaxRange;
                info.targetRequirements.maxSpeed = GunSettings.MaxTargetSpeed;
                info.visibilityWhenFired = GunSettings.VisibilityWhenFired;
                info.massPerRound = 0f;                                              // a rearmer skips it
                gun.info = info;
                gun.attachedUnit = vehicle;
                gun.velocityInherit = vehicle.GetComponent<Rigidbody>();
                gun.Rearmable = false;
                gun.RequestRearmLevel = 0f;
                GunNames.GunMagazine.SetValue(gun, GunSettings.Rounds);
                GunNames.GunMagazines.SetValue(gun, 0);
                GunNames.GunRate.SetValue(gun, 60f / (0.95f * GunSettings.SecondsBetweenShots));      // a little faster than the station, which then sets the pace
                GunNames.GunKick.SetValue(gun, 0f);
                GunNames.GunTravel.SetValue(gun, Data.recoil);

                turret = table.GetComponent<Turret>();
                GunNames.TurretUnit.SetValue(turret, vehicle);
                GunNames.TurretMode.SetValue(turret, Enum.ToObject(GunNames.TurretMode.FieldType, Datalink));      // the mode that needs no sensor of its own
                GunNames.TurretInterval.SetValue(turret, 1e6f);                      // so the stock search never runs: GunServer chooses
                GunNames.TurretLow.SetValue(turret, 0f);
                GunNames.TurretHigh.SetValue(turret, Data.elevationMax);
                GunNames.TurretStowed.SetValue(turret, true);
                return made;
            }
            finally { UnityEngine.Object.DestroyImmediate(donor); }
        }

        private static T Make<T>(string name) where T : ScriptableObject
        {
            T made = ScriptableObject.CreateInstance<T>();
            made.name = name;
            made.hideFlags = HideFlags.HideAndDontSave;
            return made;
        }

        /// <summary>
        /// The gun on the rail: our folded model below an empty object with <see cref="GunOnRail"/>. It leaves straight down, without a push, and has no collider: it hangs inside the carrier's hull
        /// and would push against it.
        /// </summary>
        private static WeaponMount Hang(Encyclopedia e)
        {
            Transform hook = new GameObject(GunSettings.MountKey).transform, load = new GameObject("load").transform;
            hook.SetParent(holder, false);
            hook.localPosition = GunData.V(Data.hang);
            load.SetParent(hook, false);
            GunModel.Build(Frame(load), Data, null);

            // Values that are not named here are 0 or false, as they were on the launcher's cargo mount of 0.34.6. effectiveness 0: no AI pilot counts it as a weapon.
            WeaponInfo info = Make<WeaponInfo>(GunSettings.MountKey + "_info");
            info.weaponName = GunTexts.Name;
            info.shortName = GunTexts.ShortName;
            info.description = GunTexts.MountText;
            info.costPerRound = GunSettings.Price;
            info.massPerRound = GunSettings.Mass;
            info.cargo = true;          // HUD page, hangar page and prices of a cargo load; no rearm truck brings a new one
            info.fireInterval = 3f;
            info.maxSpeed = -1f;
            info.pK = 0.01f;
            info.dragCoef = 0.1f;
            info.gravMult = 1f;
            info.useWeaponDoors = true;
            info.targetRequirements.maxAltitude = 200f;
            info.targetRequirements.maxRange = 4500f;
            info.targetRequirements.maxSpeed = 30f;
            info.targetRequirements.minAlignment = 30f;
            // until GunDress has the gun's own picture
            info.weaponIcon = e.weaponMounts.Where(x => x != null && x.Cargo && x.info != null).Select(x => x.info.weaponIcon).FirstOrDefault(x => x != null);

            var weapon = load.gameObject.AddComponent<GunOnRail>();
            weapon.info = info;
            weapon.ammo = 1;
            weapon.Rearmable = false;
            load.gameObject.AddComponent<LoadLeaves>();
            Sound(e);

            WeaponMount m = Make<WeaponMount>(GunSettings.MountKey);
            m.prefab = hook.gameObject;
            m.jsonKey = GunSettings.MountKey;
            m.info = info;
            m.mountName = GunTexts.Name;
            m.description = GunTexts.MountText;
            m.ammo = 1;
            m.mass = GunSettings.Mass;
            m.Cargo = false;            // in 0.35 this means the freely loaded cargo hold (UnitCargo), of which a station can have one
            m.sortWeapons = false;
            m.GearSafety = false;       // it is set down with the gear out
            m.GroundSafety = true;      // not while taxiing at home
            return m;
        }

        /// <summary>The sound with which the game lets a drone off its rail. The clip of the old cargo mounts is gone.</summary>
        private static void Sound(Encyclopedia e)
        {
            if (GameManager.IsHeadless || GunNames.ReleaseSound == null || GunNames.ReleaseVolume == null) return;
            foreach (WeaponMount m in e.weaponMounts)
            {
                MountedUnit u = m != null && m.prefab != null ? m.prefab.GetComponentInChildren<MountedUnit>(true) : null;
                if (u == null || !(GunNames.ReleaseSound.GetValue(u) is AudioClip clip) || clip == null) continue;
                GunOnRail.Sound = clip;
                GunOnRail.Loudness = (float)GunNames.ReleaseVolume.GetValue(u);
                return;
            }
        }

        /// <summary>The bundle is loaded: real meshes instead of boxes, in the unit and on the mount. Returns the pieces that the bundle's prefab lacks.</summary>
        public static List<string> Dress(GameObject prefab)
        {
            GunModel.Real = prefab;
            var missing = new List<string>();
            foreach (Transform pivot in new[] { Prefab.transform, Mount.prefab.GetComponentInChildren<GunOnRail>(true).transform })
                missing.AddRange(GunModel.Dress(pivot.Find("model"), Data.pieces));
            return missing.Distinct().ToList();
        }
    }
}
