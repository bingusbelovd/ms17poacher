using System;
using System.Collections.Generic;
using System.Linq;
using Mirage;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// Makes the three loads once, out of copies of the game's own objects, while the game fills its encyclopedia (the way of GunFactory). The containers are copies of the small munitions pallet and the naval supply
    /// pallet, the DDU is in DduFactory. The stock objects are not changed and nothing of them is in the mod's files. The copies live below an inactive object, so nothing in them wakes up. Looks: LoadLook.
    /// </summary>
    internal static class LoadFactory
    {
        private const string MunitionsKey = "MunitionsPallet2", NavalKey = "NavalPallet1";

        public static bool Ready { get; private set; }
        internal static Transform Holder { get; private set; }

        /// <summary>Before the game builds its lookups: units and mounts then get key, network index and spawn handler like stock ones. All or nothing.</summary>
        public static void Register(Encyclopedia e)
        {
            if (!Ready) Build(e);
            foreach (LoadType t in LoadType.All)
            {
                if (t.Definition is VehicleDefinition v) { if (!e.vehicles.Contains(v)) e.vehicles.Add(v); }
                else if (!e.otherUnits.Contains(t.Definition)) e.otherUnits.Add(t.Definition);
                if (!e.weaponMounts.Contains(t.Mount)) e.weaponMounts.Add(t.Mount);
            }
        }

        internal static T Find<T>(IEnumerable<T> list, string key) where T : UnitDefinition =>
            list.FirstOrDefault(x => x != null && string.Equals(x.jsonKey, key, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException($"the game has no unit {key} any more");

        private static void Build(Encyclopedia e)
        {
            foreach (LoadType t in LoadType.All)
                if (e.vehicles.Concat(e.otherUnits).Any(u => u != null && u.unitPrefab != null && u.unitPrefab.TryGetComponent(out NetworkIdentity n) && n.PrefabHash == t.PrefabHash))
                    throw new InvalidOperationException("another unit uses the network number of " + t.UnitKey);
            var root = new GameObject("MS17Poacher drop loads") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(root);
            Holder = root.transform;
            try
            {
                UnitDefinition munitions = Find(e.otherUnits, MunitionsKey), naval = Find(e.otherUnits, NavalKey);
                GameObject frame = Frame((GameObject)LoadNames.BoxFrame.GetValue(munitions.unitPrefab.GetComponent<Container>()));
                Sprite icon = e.weaponMounts.Where(x => x != null && x.Cargo && x.info != null).Select(x => x.info.weaponIcon).FirstOrDefault(x => x != null);
                Box(LoadType.Munitions, munitions, frame, BoxSettings.MunitionsRange);
                Box(LoadType.Naval, naval, frame, BoxSettings.NavalRange);
                DduFactory.Build(e, frame);
                foreach (LoadType t in LoadType.All) t.Mount = Hang(t, icon);
                Ready = true;
            }
            catch
            {
                foreach (LoadType t in LoadType.All) { t.Definition = null; t.Mount = null; }
                UnityEngine.Object.Destroy(root);
                throw;
            }
        }

        internal static T Copy<T>(T asset, string name) where T : ScriptableObject
        {
            T c = UnityEngine.Object.Instantiate(asset);
            c.name = name;
            c.hideFlags = HideFlags.HideAndDontSave;
            return c;
        }

        private static T Make<T>(string name) where T : ScriptableObject
        {
            T made = ScriptableObject.CreateInstance<T>();
            made.name = name;
            made.hideFlags = HideFlags.HideAndDontSave;
            return made;
        }

        internal static void Remove(UnityEngine.Object x)
        {
            if (x != null) UnityEngine.Object.DestroyImmediate(x);
        }

        internal static Transform Node(string name, Transform parent, Vector3 at, Vector3 turned = default)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            t.localEulerAngles = turned;
            return t;
        }

        /// <summary>Our copy of the game's airdrop frame with one chute. The frame itself is not seen and not solid: the loads bring their own lugs, and its rails are made for wheels.</summary>
        private static GameObject Frame(GameObject stock)
        {
            GameObject f = UnityEngine.Object.Instantiate(stock, Holder, false);
            f.name = "MS17Poacher chute";
            CargoDeploymentSystem system = f.GetComponent<CargoDeploymentSystem>();
            LoadNames.FrameDelay.SetValue(system, BoxSettings.ChuteDelay);
            foreach (Collider c in f.GetComponentsInChildren<Collider>(true)) Remove(c);
            var lift = (GameObject)LoadNames.FrameLift.GetValue(system);
            Remove(lift.GetComponent<MeshRenderer>());
            float rise = LoadType.Ddu.Size.y / 2f * PullScale(((Vector3)LoadNames.FrameSize.GetValue(system)).y, LoadType.Ddu.Size.y);
            foreach (Parachute p in (List<Parachute>)LoadNames.FrameChutes.GetValue(system))
            {
                p.transform.localPosition = new Vector3(0f, rise, 0f);
                p.transform.localRotation = Quaternion.identity;        // turned by 45 degrees in the stock frame: stretched to a long load, that pulls the lines out of shape
                LoadNames.ChuteTurn.SetValue(p, BoxSettings.ChuteTurn);
                LoadNames.ChuteRate.SetValue(p, BoxSettings.ChuteOpenRate);
                LoadNames.ChuteDrag.SetValue(p, AnimationCurve.Linear(0f, BoxSettings.ChuteFirstDrag, 1f, 1f));
                p.gameObject.AddComponent<ChuteSlings>().enabled = false;
            }
            return f;
        }

        /// <summary>The game stretches the frame to 1.1 x the height of the load; this turns metres over the ground into its measure.</summary>
        internal static float PullScale(float frameHeight, float loadHeight) => frameHeight / (1.1f * loadHeight);

        /// <summary>What all three definitions have in common.</summary>
        internal static void Name(UnitDefinition d, LoadType t)
        {
            d.jsonKey = t.UnitKey;
            d.unitName = t.Name;
            d.code = t.Code;
            d.description = t.Text;
            d.value = t.Value;
            d.mass = t.Mass;
            d.visibleRange = t.VisibleRange;
            d.width = t.Size.x;
            d.height = t.Size.y;
            d.length = t.Size.z;
            d.spawnOffset = new Vector3(0f, t.Size.y / 2f, 0f);
            d.impactTolerance = LoadType.ImpactTolerance;
            d.captureStrength = d.captureDefense = 0f;
            d.captureCapacity = 0;
            LoadNames.Hidden.SetValue(d, true);                     // nobody can buy or carry it (UnitDefinition.IsAllowed) before Loads.OnBundleReady has given it its meshes
            d.dontAutomaticallyAddToEncyclopedia = false;
            t.Definition = d;
        }

        /// <summary>Copy of a stock prefab with our number, at the origin: a transport takes the places in the prefab as offsets.</summary>
        internal static GameObject Unit(LoadType t, GameObject stock)
        {
            GameObject go = UnityEngine.Object.Instantiate(stock, Holder, false);
            go.name = t.UnitKey;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.GetComponent<NetworkIdentity>().PrefabHash = t.PrefabHash;
            Rigidbody rb = go.GetComponent<Rigidbody>();
            rb.mass = t.Mass;
            rb.centerOfMass = Vector3.zero;
            go.GetComponent<UnitPart>().mass = t.Mass;
            Remove(go.GetComponent<LODGroup>());
            Remove(go.GetComponent<MeshFilter>());
            return go;
        }

        private static void Box(LoadType t, UnitDefinition stock, GameObject frame, float range)
        {
            UnitDefinition d = Copy(stock, t.UnitKey);
            Name(d, t);
            d.CanSlingLoad = true;
            GameObject go = Unit(t, stock.unitPrefab);
            for (int i = go.transform.childCount - 1; i >= 0; i--)
                if (go.transform.GetChild(i).GetComponent<CollisionTriggerZone>() == null) Remove(go.transform.GetChild(i).gameObject);
            go.GetComponent<MeshRenderer>().enabled = false;        // must stay: Container.UnitDisabled asks the root for a renderer
            BoxCollider solid = go.GetComponent<BoxCollider>();     // the game takes size and buoyancy from it
            solid.center = Vector3.zero;
            solid.size = t.Size;

            bool floats = t == LoadType.Naval;
            Container c = go.GetComponent<Container>();
            c.definition = d;
            LoadNames.BoxFrame.SetValue(c, frame);
            LoadNames.BoxStability.SetValue(c, floats ? BoxSettings.NavalStability : 0f);
            LoadNames.BoxDamping.SetValue(c, floats ? BoxSettings.NavalStabilityDamping : 0f);
            LoadNames.BoxWaterDrag.SetValue(c, floats ? BoxSettings.NavalWaterDrag : BoxSettings.MunitionsWaterDrag);
            LoadNames.BoxFloats.SetValue(c, LoadNames.None(LoadNames.BoxFloats));       // the game fills its buoys on the server only; ours are in LoadGear
            Rearmer r = go.GetComponent<Rearmer>();
            r.Capacity = BoxSettings.Capacity;
            r.Range = range;
            go.AddComponent<LoadGear>();
            d.unitPrefab = go;
        }

        /// <summary>
        /// The load on the rail. "rack" and "load" hang below the hook; the load goes with the release, the rack stays with the aircraft. No collider: it hangs inside the carrier's hull and would push against it.
        /// Values that are not named here are 0 or false, as on the Spring Gun's mount.
        /// </summary>
        private static WeaponMount Hang(LoadType t, Sprite icon)
        {
            Transform hook = Node(t.MountKey, Holder, t.HookPlace), load = Node("load", hook, Vector3.zero);
            Node("rack", hook, Vector3.zero);

            WeaponInfo info = Make<WeaponInfo>(t.MountKey + "_info");
            info.weaponName = t.Name;
            info.shortName = t.Code;
            info.description = t.Text;
            info.weaponIcon = icon;                                 // until LoadLook has our own
            info.costPerRound = t.Value;
            info.massPerRound = t.Mass;
            info.cargo = true;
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

            var weapon = load.gameObject.AddComponent<BoxOnRail>();
            weapon.info = info;
            weapon.ammo = 1;
            weapon.Rearmable = false;

            WeaponMount m = Make<WeaponMount>(t.MountKey);
            m.prefab = hook.gameObject;
            m.jsonKey = t.MountKey;
            m.info = info;
            m.mountName = t.Name;
            m.description = t.Text;
            m.ammo = 1;
            m.mass = t.Mass;
            m.drag = LoadType.RackDrag;
            m.emptyDrag = 0f;
            m.Cargo = false;                                        // true means the freely loaded hold of a transport
            m.sortWeapons = false;
            m.GearSafety = false;
            m.GroundSafety = true;
            return m;
        }
    }
}
