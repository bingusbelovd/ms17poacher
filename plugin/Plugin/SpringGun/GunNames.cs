using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Chat;

namespace MS17Poacher
{
    /// <summary>
    /// Every private game member the gun uses, looked up once at start. One missing after a game update: the gun is switched off with a plain line in the log, the game and the aircraft go on.
    /// The optional ones only cost a comfort. tests\ opens this table offline against the installed game.
    /// </summary>
    internal static class GunNames
    {
        public static readonly List<string> Missing = new List<string>(), MissingOptional = new List<string>();

        private static FieldInfo F(Type type, string name)
        {
            FieldInfo f = type == null ? null : AccessTools.Field(type, name);
            if (f == null) Missing.Add($"{type?.Name ?? "?"}.{name}");
            return f;
        }

        private static FieldInfo OptionalField(Type type, string name)
        {
            FieldInfo f = AccessTools.Field(type, name);
            if (f == null) MissingOptional.Add($"{type.Name}.{name}");
            return f;
        }

        private static MethodInfo Optional(Type type, string start)
        {
            MethodInfo m = AccessTools.GetDeclaredMethods(type).FirstOrDefault(x => x.Name.StartsWith(start, StringComparison.Ordinal));
            if (m == null) MissingOptional.Add($"{type.Name}.{start}");
            return m;
        }

        // GroundVehicle and its private class DeployablePart
        private static readonly Type Part = AccessTools.Inner(typeof(GroundVehicle), "DeployablePart");
        public static readonly FieldInfo Mobile = F(typeof(GroundVehicle), "mobile"), Travel = F(typeof(GroundVehicle), "suspensionTravel"), Spring = F(typeof(GroundVehicle), "springRate"),
            Damper = F(typeof(GroundVehicle), "dampingRate"), Friction = F(typeof(GroundVehicle), "frictionCoef"), Wreckage = F(typeof(GroundVehicle), "wreckage"),
            ChuteSystem = F(typeof(GroundVehicle), "parachuteSystem"), Deployables = F(typeof(GroundVehicle), "deployableParts");
        public static readonly FieldInfo PartTransform = F(Part, "transform"), PartRate = F(Part, "deployRate"), PartAngle0 = F(Part, "angleStowed"), PartAngle1 = F(Part, "angleDeployed"),
            PartPos0 = F(Part, "positionStowed"), PartPos1 = F(Part, "positionDeployed"), PartStays = F(Part, "staysDeployed"), PartTurret = F(Part, "turret"), PartCollider = F(Part, "collider");

        // UnitPart
        public static readonly FieldInfo Critical = F(typeof(UnitPart), "criticalPart"), Effects = F(typeof(UnitPart), "damageEffects"), FragmentObjects = F(typeof(UnitPart), "disintegrateObjects");

        // Turret
        public static readonly FieldInfo TurretUnit = F(typeof(Turret), "attachedUnit"), TurretMode = F(typeof(Turret), "targetAcquisitionMode"), TurretInterval = F(typeof(Turret), "targetAssessmentInterval"),
            TurretLow = F(typeof(Turret), "minElevation"), TurretHigh = F(typeof(Turret), "maxElevation"), TurretStowed = F(typeof(Turret), "stowed");

        // Gun
        public static readonly FieldInfo GunRate = F(typeof(Gun), "fireRate"), GunMagazine = F(typeof(Gun), "magazineCapacity"), GunMagazines = F(typeof(Gun), "magazines"), GunKick = F(typeof(Gun), "recoilImpulse"),
            GunTravel = F(typeof(Gun), "recoilTravel");

        // Parachute: the look only, GunChute flies by itself
        public static readonly FieldInfo ChuteCanopy = F(typeof(Parachute), "canopy"), ChuteLines = F(typeof(Parachute), "lines"), ChuteVertical = F(typeof(Parachute), "chuteScaleVertical"),
            ChuteHorizontal = F(typeof(Parachute), "chuteScaleHorizontal"), ChuteWrinkles = F(typeof(Parachute), "wrinkleStrength");

        /// <summary>Optional. The sound of a load that leaves its rail; without it the release is silent.</summary>
        public static readonly FieldInfo ReleaseSound = OptionalField(typeof(MountedUnit), "deploySound"), ReleaseVolume = OptionalField(typeof(MountedUnit), "deployVolume");

        /// <summary>Optional. Without it the gun cannot be placed in the mission editor.</summary>
        public static readonly FieldInfo Hidden = OptionalField(typeof(UnitDefinition), "disabled");

        /// <summary>Optional. Without it a team mate's move order makes the gun pause for some seconds.</summary>
        public static readonly MethodInfo MoveOrder = Optional(typeof(GroundVehicle), "UnitCommand_ProcessSetDestination");
        /// <summary>Optional; its name ends in a number that changes with the game. Without it the gun's lines to its owner appear in the chat, and not at all for somebody who switched the chat off.</summary>
        public static readonly MethodInfo OwnerLine = Optional(typeof(ChatManager), "UserCode_RpcTargetServerMessage");

        public static bool Ok => Missing.Count == 0;

        public static Array Parts(List<object> parts)
        {
            Array a = Array.CreateInstance(Part, parts.Count);
            for (int i = 0; i < parts.Count; i++) a.SetValue(parts[i], i);
            return a;
        }

        public static object NewPart() => Activator.CreateInstance(Part, true);
    }
}
