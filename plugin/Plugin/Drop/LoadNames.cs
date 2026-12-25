using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace MS17Poacher
{
    /// <summary>
    /// Every private game member the drop loads use by name, looked up once at start. One missing after a game update: all three loads are switched off with one line in the log, the rest of the mod goes on. The methods
    /// that are patched are not in here: Loads.Whole looks after them.
    /// </summary>
    internal static class LoadNames
    {
        public static readonly List<string> Missing = new List<string>();

        private static FieldInfo F(Type type, string name)
        {
            FieldInfo f = type == null ? null : AccessTools.Field(type, name);
            if (f == null) Missing.Add($"{type?.Name ?? "?"}.{name}");
            return f;
        }

        /// <summary>Fast access for what is read in physics steps.</summary>
        private static AccessTools.FieldRef<T, V> R<T, V>(string name) where T : class
        {
            FieldInfo f = F(typeof(T), name);
            if (f == null) return null;
            try { return AccessTools.FieldRefAccess<T, V>(f); }
            catch (Exception) { Missing.Add($"{typeof(T).Name}.{name} as {typeof(V).Name}"); return null; }
        }

        public static readonly FieldInfo Hidden = F(typeof(UnitDefinition), "disabled");

        // Container, Rearmer
        public static readonly FieldInfo BoxStability = F(typeof(Container), "stability"), BoxDamping = F(typeof(Container), "stabilityDamping"), BoxWaterDrag = F(typeof(Container), "waterDragCoef"),
            BoxFloats = F(typeof(Container), "flotationDevices"), BoxFrame = F(typeof(Container), "parachuteSystem");
        public static readonly AccessTools.FieldRef<Container, float> BoxVolume = R<Container, float>("volume"), BoxStill = R<Container, float>("timeStationary");
        public static readonly FieldInfo RearmerOwner = F(typeof(Rearmer), "ownerPlayer");

        // airdrop frame
        public static readonly FieldInfo FrameChutes = F(typeof(CargoDeploymentSystem), "listParachutes"), FrameLift = F(typeof(CargoDeploymentSystem), "liftingFrame"),
            FrameSize = F(typeof(CargoDeploymentSystem), "baseFrameDimensions"), FrameDelay = F(typeof(CargoDeploymentSystem), "chuteDelay");
        public static readonly FieldInfo ChuteRate = F(typeof(Parachute), "openRate"), ChuteTurn = F(typeof(Parachute), "damping"), ChuteDrag = F(typeof(Parachute), "chuteDrag"),
            ChuteLines = F(typeof(Parachute), "lines"), ChuteSlack = F(typeof(Parachute), "lineSlackLength");

        // GroundVehicle, UnitPart
        public static readonly FieldInfo Mobile = F(typeof(GroundVehicle), "mobile"), Navigates = F(typeof(GroundVehicle), "navigateToObjectives"), Travel = F(typeof(GroundVehicle), "suspensionTravel"),
            Spring = F(typeof(GroundVehicle), "springRate"), Damper = F(typeof(GroundVehicle), "dampingRate"), Friction = F(typeof(GroundVehicle), "frictionCoef"), Wreckage = F(typeof(GroundVehicle), "wreckage"),
            VehicleFrame = F(typeof(GroundVehicle), "parachuteSystem"), Deployables = F(typeof(GroundVehicle), "deployableParts");
        public static readonly AccessTools.FieldRef<GroundVehicle, Unit> StandsOn = R<GroundVehicle, Unit>("unitBelow");
        public static readonly FieldInfo Critical = F(typeof(UnitPart), "criticalPart"), Debris = F(typeof(UnitPart), "disintegrateObjects");

        // Turret: the first ones for the prefab, the others for DduArms in physics steps
        public static readonly FieldInfo TurretUnit = F(typeof(Turret), "attachedUnit"), TurretMode = F(typeof(Turret), "targetAcquisitionMode"), TurretDetectors = F(typeof(Turret), "targetDetectors"),
            TurretStations = F(typeof(Turret), "weaponStations"), TurretHigh = F(typeof(Turret), "maxElevation"), TurretTip = F(typeof(Turret), "elevationTransform"), TurretStowed = F(typeof(Turret), "stowed"),
            TurretAgain = F(typeof(Turret), "newTargetSearchAfterFire"), TurretParts = F(typeof(Turret), "criticalParts"), TurretInterval = F(typeof(Turret), "targetAssessmentInterval"),
            TurretRange = F(typeof(Turret), "traverseRange"), TurretTipRate = F(typeof(Turret), "elevationRate");
        public static readonly AccessTools.FieldRef<Turret, float> TurretLow = R<Turret, float>("minElevation"), TurretRate = R<Turret, float>("traverseRate"), TurretLock = R<Turret, float>("lockTime"),
            TurretTurn = R<Turret, float>("traverseAngle"), TurretRise = R<Turret, float>("elevationAngle");
        public static readonly AccessTools.FieldRef<Turret, bool> TurretBroken = R<Turret, bool>("disabled");

        // sensor, launchers, gun
        public static readonly FieldInfo SensorUnit = F(typeof(TargetDetector), "attachedUnit"), SensorEye = F(typeof(TargetDetector), "scanner"), SensorRange = F(typeof(TargetDetector), "visualRange"),
            SensorZoom = F(typeof(TargetDetector), "magnification"), SensorSpeed = F(typeof(TargetDetector), "maxSpeed"), SensorCheck = F(typeof(TargetDetector), "checkInterval"), SensorAlert = F(typeof(TargetDetector), "alertCheckInterval");
        public static readonly FieldInfo LaunchCells = F(typeof(MissileLauncher), "launchTransforms"), LaunchSmoke = F(typeof(MissileLauncher), "launchParticles"), LaunchPush = F(typeof(MissileLauncher), "ejectionVelocity"),
            LaunchInterval = F(typeof(MissileLauncher), "fireInterval"), LaunchReload = F(typeof(MissileLauncher), "reloadTime");
        public static readonly AccessTools.FieldRef<MissileLauncher, int> LaunchNext = R<MissileLauncher, int>("currentCell");
        public static readonly FieldInfo GunBelt = F(typeof(Gun), "magazineCapacity"), GunBelts = F(typeof(Gun), "magazines"), GunSpin = F(typeof(Gun), "spinTransform"), GunSpinRate = F(typeof(Gun), "spinRate");

        // cargo hold
        public static readonly AccessTools.FieldRef<UnitCargo, List<CarriedUnit>> Carried = R<UnitCargo, List<CarriedUnit>>("carriedUnits");

        public static bool Ok => Missing.Count == 0;

        /// <summary>An empty array for a field whose class is private in the game.</summary>
        public static Array None(FieldInfo array) => Array.CreateInstance(array.FieldType.GetElementType(), 0);
    }
}
