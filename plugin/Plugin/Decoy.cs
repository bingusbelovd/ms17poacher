using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MS17Poacher
{
    /// <summary>
    /// The ADM-15: a missile without a warhead that every machine shows as an aircraft or a cruise missile. Only the definition and the name of the one flying object change; it stays a Missile, so flight,
    /// damage, network and price are the game's own. Only its own side is told that it is a decoy, also in the kill message. The server draws the disguise when the round starts and writes its number into a synchronised field of the unit that missiles leave empty.
    /// The spawn message is made after that and is the same one a late joiner gets, so everybody reads the same number.
    /// </summary>
    internal static class Decoy
    {
        internal const string Key = "ms17poacher_adm15", Box = Key + "_box";
        /// <summary>Upper half of the number in Unit.unitGroupId. The game counts its real groups from 1, and looks one up without an error when there is none.</summary>
        internal const uint Sign = 0xDEC0;
        private static WeaponInfo info;
        private static UnitDefinition[] cast;
        private static string[] nuclear;
        private static readonly System.Random Dice = new System.Random();
        private static readonly Dictionary<UnitDefinition, UnitDefinition> Masks = new Dictionary<UnitDefinition, UnitDefinition>();

        internal static bool Is(WeaponInfo weapon) => info != null && weapon == info;
        private static bool Is(Missile round) => Is(round.GetWeaponInfo());
        private static bool PosesAsAircraft(Unit unit) => unit is Missile && unit.definition is AircraftDefinition;
        /// <summary>Does the player here belong to the side that fired it? Nobody else is told. Who joins late has no side yet.</summary>
        private static bool Ours(Unit round) => GameManager.GetLocalHQ(out FactionHQ us) && us == round.NetworkHQ;

        /// <summary>Before CargoBay.OnBundleReady, which offers the box only when its rounds carry our seeker. They get it here as the last step, so whatever fails before takes the decoys out of the bay.</summary>
        public static void OnBundleReady(IEnumerable<WeaponMount> ours)
        {
            // without the first it would fly undisguised, without the second nobody would ever shoot at it
            string[] missing = new[] { "StartMissile", nameof(Missile.InterceptPriority) }.Where(m => !Plugin.Patched(typeof(Missile), m)).ToArray();
            if (missing.Length > 0)
            {
                Log.Error("decoy_off", "missing", string.Join(";", missing), "note", "another version of the game: the decoys are not offered");
                return;
            }
            WeaponInfo weapon = ours.First(m => m.jsonKey == Box).info;
            GameObject round = weapon.weaponPrefab;
            cast = Encyclopedia.i.aircraft.Concat<UnitDefinition>(Encyclopedia.i.missiles)
                .Where(d => d.jsonKey != Key && DecoyDraw.Fits(d, d.unitPrefab.TryGetComponent(out Missile body) ? body.GetTotalBurnTime() : 0f)).ToArray();
            nuclear = cast.Where(d => d.unitPrefab.TryGetComponent(out Missile m) && m.GetWeaponInfo() != null && m.GetWeaponInfo().nuclear).Select(d => d.jsonKey).ToArray();
            Object.DestroyImmediate(round.GetComponent<MissileSeeker>(), true);
            round.AddComponent<DecoySeeker>();
            info = weapon;
            Log.Event("decoy_ready", "poses", string.Join(";", cast.Select(d => d.jsonKey)));
        }

        internal static PersistentID NumberOf(UnitDefinition posed) => new PersistentID { Id = Sign << 16 | (uint)((INetworkDefinition)posed).LookupIndex.Value };

        /// <summary>By the game's own list, with which it sends definitions as well. Null: no disguise, the round stays an ADM-15.</summary>
        internal static UnitDefinition PosedBy(PersistentID number, IEnumerable<INetworkDefinition> list) =>
            number.Id >> 16 == Sign ? list.ElementAtOrDefault((int)(number.Id & 0xFFFF)) as UnitDefinition : null;

        /// <summary>The start of a missile, once on every machine. The round has a mark but attacks nobody: with a target the own AI would hold its fire at the mark, and every client could read it.</summary>
        [HarmonyPatch(typeof(Missile), "StartMissile")]
        private static class Launched
        {
            /// <summary>The server, before the game reads the target. Only in a mission: the mission editor is a server too, and would save the round as the unit it poses as.
            /// Straight into the field: the property would tell a host's faction that an attack has ended which was never counted.</summary>
            private static void Prefix(Missile __instance, MissileSeeker ___seeker, ref PersistentID ____targetID)
            {
                if (!Is(__instance) || !__instance.IsServer || !GameManager.gameState.IsSingleOrMultiplayer()) return;
                Unit mark = UnitRegistry.TryGetUnit(____targetID, out Unit marked) ? marked : null;
                ____targetID = PersistentID.None;
                Guard.Run("decoy_draw", () =>
                {
                    IEnumerable<string> barred = __instance.NetworkHQ != null ? __instance.NetworkHQ.restrictedAircraft : new List<string>();
                    if (!MissionManager.AllowTactical()) barred = barred.Concat(nuclear);
                    __instance.NetworkunitGroupId = NumberOf(DecoyDraw.For(DecoyDraw.Possible(cast, barred), mark != null ? mark.definition : null, (float)Dice.NextDouble()));
                    ((DecoySeeker)___seeker).Mark = mark;
                });
            }

            /// <summary>All machines. The game has also armed the round if nobody launched it (placed by a mission): it would end with the explosion of the missile it was made from.</summary>
            private static void Postfix(Missile __instance, Missile.Warhead ___warhead)
            {
                if (!Is(__instance)) return;
                ___warhead.Armed = false;
                Guard.Run("decoy_dress", () => Dress(__instance));
            }
        }

        private static void Dress(Missile round)
        {
            PersistentID number = round.unitGroupId;
            UnitDefinition real = round.definition, posed = PosedBy(number, Encyclopedia.i.IndexLookup);
            if (posed == null) return;
            round.definition = MaskOf(posed, real);
            string shown = null, booked = posed.unitName;
            round.unitName = posed.unitName;
            round.StartSlowUpdate(1f, () =>
            {
                if (round.disabled) return;
                bool ours = Ours(round);
                round.unitName = posed.unitName + (ours ? " (decoy)" : "");
                booked = ours ? real.unitName : posed.unitName;
                if (UnitRegistry.TryGetPersistentUnit(round.persistentID, out PersistentUnit record)) record.unitName = booked;       // this machine's own copy: kill message and credit read it
                if (shown != round.unitName) Log.Event("decoy_name", "id", round.persistentID.Id, "marked", round.unitName.EndsWith(" (decoy)", StringComparison.Ordinal), "shown", shown = round.unitName);
                if (round.IsServer) round.NetworkunitGroupId = number;       // a mission may put the round into a group, and writes the group's number over ours
            });
            round.onDisableUnit += _ => { round.definition = real; round.unitName = booked; };      // before the game books the loss
            // our own side's icons are older than the mask: draw them again
            if (SceneSingleton<DynamicMap>.i != null && DynamicMap.TryGetMapIcon(round, out UnitMapIcon icon)) icon.ClearMissileWarning();
            if (SceneSingleton<CombatHUD>.i != null && SceneSingleton<CombatHUD>.i.TryGetMarker(round, out HUDUnitMarker marker))
            {
                marker.alwaysMaximized = PosesAsAircraft(round);
                marker.SetNew();
            }
            Log.Event("decoy_as", "id", round.persistentID.Id, "unit", posed.jsonKey);
        }

        /// <summary>One copy per unit for the whole session: every weapon station remembers its score by definition object.</summary>
        private static UnitDefinition MaskOf(UnitDefinition posed, UnitDefinition real)
        {
            if (Masks.TryGetValue(posed, out UnitDefinition mask) && mask != null) return mask;
            return Masks[posed] = KeepOwn(Object.Instantiate(posed), real);
        }

        /// <summary>What stays the decoy's own: rewards, how far the eye sees it, bases, pilots on the ground, slings, network, and what it is saved and made from again. Not its size: the enemy's target camera
        /// zooms by it and shows the number.</summary>
        internal static UnitDefinition KeepOwn(UnitDefinition mask, UnitDefinition real)
        {
            (mask.value, mask.visibleRange) = (real.value, real.visibleRange);
            (mask.jsonKey, mask.unitPrefab) = (real.jsonKey, real.unitPrefab);
            (mask.captureCapacity, mask.captureStrength, mask.captureDefense, mask.CanSlingLoad) = (0, 0f, 0f, false);
            ((INetworkDefinition)mask).LookupIndex = ((INetworkDefinition)real).LookupIndex;
            return mask;
        }

        /// <summary>The game draws a random load for AI aircraft when a mission forbids all standard ones. AI pilots never fire a decoy, so such a place stays empty; loads chosen in the mission editor stay.</summary>
        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SelectAIAircraftWeapons))]
        private static class NotForAi
        {
            private static void Postfix(Loadout __result)
            {
                for (int i = 0; __result != null && i < __result.mounts.Count; i++)
                    if (__result.mounts[i].WeaponMount != null && Is(__result.mounts[i].WeaponMount.info)) __result.mounts[i] = Loadout.Mount.Empty;
            }
        }

        /// <summary>The game: 0 for a missile that attacks nothing. Nobody would ever shoot at a decoy.</summary>
        [HarmonyPatch(typeof(Missile), nameof(Missile.InterceptPriority))]
        private static class WorthAShot
        {
            private static bool Prefix(Missile __instance, ref float __result)
            {
                if (!Is(__instance)) return true;
                __result = 1f;
                return false;
            }
        }

        /// <summary>"Shot down", not "intercepted", when an aircraft goes down: for all but the decoy's own side. The mask is already off here. The weaver puts the message into UserCode_name_hash,
        /// and the hash changes with the signature.</summary>
        [HarmonyPatch]
        private static class KillMessage
        {
            private static MethodBase TargetMethod() => AccessTools.GetDeclaredMethods(typeof(MessageManager)).First(m => m.Name.StartsWith("UserCode_RpcKillMessage", StringComparison.Ordinal));

            private static void Prefix(PersistentID killedID, ref KillType killedType)
            {
                if (UnitRegistry.TryGetPersistentUnit(killedID, out PersistentUnit record) && record.unit is Missile round && Is(round) && !Ours(round)
                    && PosedBy(round.unitGroupId, Encyclopedia.i.IndexLookup) is AircraftDefinition) killedType = KillType.Aircraft;
            }
        }

        /// <summary>The map's box of a missile has speed, height and heading at every setting, that of an enemy aircraft only at Info.</summary>
        [HarmonyPatch(typeof(MapToolTip), nameof(MapToolTip.RefreshMissileUnitTooltip))]
        private static class MapBox
        {
            private static void Postfix(Unit unit, List<TooltipItem> ___listToolTips)
            {
                if (!PosesAsAircraft(unit) || Ours(unit) || SceneSingleton<DynamicMap>.i.HQ == null || SceneSingleton<MapOptions>.i.tooltipType == MapOptions.TooltipType.Info) return;
                foreach (TooltipItem line in ___listToolTips) line.gameObject.SetActive(false);
            }
        }

        /// <summary>The 3D HUD never shrinks an aircraft to a dot, and draws it smaller far away.</summary>
        [HarmonyPatch(typeof(PhysicalHUDMarkerManager), "SetupMarkerForUnit")]
        private static class HudMarker
        {
            private static void Postfix(Unit unit, FactionMode mode, ref PhysicalHUDMarkerManager.MarkerInput __result)
            {
                if (!PosesAsAircraft(unit)) return;
                __result.distanceFalloff = 1;
                if (__result.isMinimized == 0) return;
                __result.isMinimized = 0;
                __result.baseIconSize = unit.definition.iconSize;
                __result.iconIndex = PhysicalHUDMarkerAtlas.GetSliceIndex(mode == FactionMode.Enemy ? unit.definition.hostileIcon : unit.definition.friendlyIcon);
            }
        }

        /// <summary>The same for the older flat HUD, which a player can switch to.</summary>
        [HarmonyPatch(typeof(HUDUnitMarker), MethodType.Constructor, typeof(Unit), typeof(Image))]
        private static class FlatHudMarker
        {
            private static void Postfix(Unit unit, ref bool ___alwaysMaximized, ref bool ___hidden)
            {
                if (PosesAsAircraft(unit)) (___alwaysMaximized, ___hidden) = (true, false);       // with the gear down the game has already hidden it as a missile
            }
        }

        /// <summary>The target list shows aircraft by their outline, and missiles darker than the rest.</summary>
        [HarmonyPatch(typeof(TargetListSelector_UnitItem), nameof(TargetListSelector_UnitItem.SetUnit))]
        private static class ListItem
        {
            private static void Postfix(Unit u, Image ___unitIcon)
            {
                if (!PosesAsAircraft(u)) return;
                ___unitIcon.color /= 0.75f;
                ___unitIcon.sprite = u.definition.mapIcon;
            }
        }
    }

    /// <summary>Which unit a round poses as: by chance, but among those that would really come at the mark.</summary>
    internal static class DecoyDraw
    {
        private const float Speed = 240f;                   // the decoy's own, m/s
        private static readonly List<UnitDefinition> Last = new List<UnitDefinition>();         // the last three picks, the newest at the end

        /// <summary>Who can be believed: jets that fly that fast and carry no troops, no helicopter, propeller or transport; and missiles that burn for minutes, no rocket. Units of other mods join by themselves.</summary>
        internal static bool Fits(UnitDefinition d, float burnTime) => d.IsAllowed(false) && d.ShowInEncyclopedia
            && (d is AircraftDefinition a ? a.aircraftInfo != null && a.aircraftInfo.maxSpeed >= Speed * 3.6f && a.captureCapacity == 0 : d is MissileDefinition && burnTime >= 100f);

        /// <summary>Without those the mission does not let this side have: the enemy reads the same limits in his own hangar.</summary>
        /// <param name="barred">keys of the aircraft barred for the side, and of the nuclear missiles before their release</param>
        internal static UnitDefinition[] Possible(UnitDefinition[] cast, IEnumerable<string> barred)
        {
            UnitDefinition[] left = cast.Where(c => !barred.Contains(c.jsonKey)).ToArray();
            return left.Length > 0 ? left : cast;
        }

        /// <param name="mark">null: nothing is marked, all are equal</param><param name="dice">0 to 1</param>
        internal static UnitDefinition For(UnitDefinition[] cast, UnitDefinition mark, float dice)
        {
            float[] all = cast.Select(c => Weight(c, mark)).ToArray(), weight = all;
            // not one of the last three, so the four of a box differ; of fewer if only units are left that would hardly come at this mark
            for (int recent = Last.Count; recent > 0; recent--)
            {
                weight = all.Select((w, i) => Last.LastIndexOf(cast[i]) >= Last.Count - recent ? 0f : w).ToArray();
                if (weight.Sum() > 0.1f * all.Sum()) break;
                weight = all;
            }
            float at = dice * weight.Sum();
            UnitDefinition posed = cast[0];
            for (int i = 0; i < cast.Length; i++)
            {
                if (weight[i] <= 0f) continue;
                posed = cast[i];
                if ((at -= weight[i]) < 0f) break;
            }
            Last.Add(posed);
            if (Last.Count > 3) Last.RemoveAt(0);
            return posed;
        }

        internal static float Weight(UnitDefinition c, UnitDefinition mark)
        {
            if (mark == null || mark is MissileDefinition) return 1f;
            RoleIdentity guard = mark.roleIdentity;
            TypeIdentity prey = mark.typeIdentity;
            prey.radar = Mathf.Max(prey.radar, prey.surface * guard.antiAir);           // whatever shoots at aircraft is hunted like a radar
            float comes = Mathf.Min(prey.ThreatPosedBy(c.roleIdentity), 1.2f);          // would this one attack the mark? the game's own sum
            float suits = c is MissileDefinition ? 0.5f : 0.5f + guard.antiAir;         // the more the mark shoots at aircraft, the more often an aircraft: a real cruise missile is faster and stays low
            float w = (0.1f + comes) * suits;
            bool antiShip = c is MissileDefinition && c.jsonKey.IndexOf("AShM", StringComparison.OrdinalIgnoreCase) >= 0;           // only the name tells: the ratings of all cruise missiles are the same
            return w * w * (!antiShip ? 1f : mark is ShipDefinition ? 6f : 0f);
        }
    }

    /// <summary>
    /// The flight, on the server only. To the mark at 600 m, there a circle until the fuel is gone, just inside the 3 km of a 20 mm gun at the mark; then down, and away where it hits. A mark that moves is
    /// followed as far as our side knows where it is. Without a mark straight ahead. A right click on the map gives it a new place for good: the game sends that order already, its own seekers ignore it.
    /// </summary>
    public sealed class DecoySeeker : MissileSeeker
    {
        private const float Height = 600f, Circle = 2800f, Ahead = 1500f, Every = 0.25f, LongestGlide = 20f;
        internal Unit Mark;
        private GlobalPosition place;
        private bool ordered, open;
        private float glided;

        private void Awake() => missile = GetComponent<Missile>();

        public override string GetSeekerType() => "INS";
        public override float GetMinSpeed() => 80f;

        /// <summary>The game's target is always empty here, see Decoy.Launched.</summary>
        public override void Initialize(Unit target, GlobalPosition aimpoint)
        {
            place = aimpoint;
            Follow();
            if (missile.UnitCommand != null) missile.UnitCommand.ProcessSetDestination += Order;
            this.StartSlowUpdateDelayed(Every, () => Guard.Run("decoy_flight", Step));
        }

        /// <summary>From its owner only, as the game's cruise missile has it: whoever orders a group about on the map would take other players' decoys along.</summary>
        private void Order(ref UnitCommand.Command order)
        {
            if (!order.FromPlayer || (order.player.Aircraft != null && order.player.Aircraft == missile.owner)) (place, ordered) = (order.position, true);
        }

        /// <summary>A mark that is lost from sight or dead: the place stays where it was last.</summary>
        private void Follow()
        {
            if (!ordered && Mark != null && missile.NetworkHQ != null && missile.NetworkHQ.TryGetKnownPosition(Mark, out GlobalPosition known)) place = known;
        }

        private void Step()
        {
            if (missile.disabled) return;
            if (!open) missile.DeployFins();
            open = true;
            if (!missile.IsTangible() && missile.timeSinceSpawn > 0.5f) missile.SetTangible(true);
            missile.UpdateRadarAlt();               // the game leaves this to the seeker; else the height reads 1000 m for ever

            bool burns = missile.timeSinceSpawn < 5f || missile.EngineOn();
            if (!burns) glided += Every;
            if (glided > LongestGlide || (missile.timeSinceSpawn > 5f && missile.speed < 20f))      // the game stops an unarmed missile where it hits
            {
                Log.Event("decoy_gone", "id", missile.persistentID.Id, "after", missile.timeSinceSpawn, "glided", glided);
                missile.Detonate(Vector3.up, hitArmor: false, hitTerrain: false);
                return;
            }

            Follow();
            GlobalPosition here = missile.GlobalPosition();
            Vector3 way = burns ? place - here : missile.rb.linearVelocity;
            way.y = 0f;
            float far = Mathf.Max(way.magnitude, 1f);
            if (burns) way = Quaternion.AngleAxis(Mathf.Asin(Mathf.Min(Circle / far, 1f)) * Mathf.Rad2Deg, Vector3.up) * way;       // always along the tangent: straight from afar, a circle once there
            GlobalPosition next = here + way / far * Ahead;
            next.y = GroundAt(next) + (burns ? Height : -Height);       // without fuel at a point below the ground, or it would only creep towards it
            if (burns && Physics.Linecast(transform.position, next.ToLocalPosition(), PhysicsLayers.AutopilotAvoid)) next.y = here.y + Ahead;       // a hill in the way
            missile.SetAimpoint(next, Vector3.zero);
        }

        private static float GroundAt(GlobalPosition p)
        {
            Vector3 at = p.ToLocalPosition();
            at.y = Datum.LocalSeaY;
            return Physics.Linecast(at + Vector3.up * 5000f, at, out RaycastHit hit, PhysicsLayers.AutopilotAvoid) ? hit.point.y - Datum.LocalSeaY : 0f;
        }
    }
}
