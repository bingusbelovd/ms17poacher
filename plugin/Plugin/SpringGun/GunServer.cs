using System;
using System.Collections.Generic;
using NuclearOption.Chat;
using NuclearOption.Networking;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// On every gun; works only where the server runs. Judges the landing, keeps it apart from its carrier, chooses the target, tells the owner, shows the gun to the enemy with the third shell
    /// and ends it. The decisions themselves are in ImpactJudge, TargetRule, HomeZone and GunState, which know nothing of the game and are tested offline. Clients get the stock messages only.
    /// </summary>
    public sealed class GunServer : MonoBehaviour
    {
        private const float Tick = 0.5f;
        private static readonly List<GunServer> Live = new List<GunServer>();

        private GroundVehicle vehicle;
        private Rigidbody body;
        private UnitPart hull;
        private Turret turret;
        private Player owner;
        private bool dropped, hadOwner, replaced, saidDown;

        private ImpactJudge judge = new ImpactJudge();
        private CarrierClear clear;
        private GunState state;
        private readonly PilotWait wait = new PilotWait();
        private Action step;
        private float age, nextTick;

        private readonly List<Unit> units = new List<Unit>();
        private readonly List<Candidate> candidates = new List<Candidate>();
        private readonly HashSet<Unit> seen = new HashSet<Unit>();
        private Func<int, bool> behindRise;
        private Unit target, newestMark;
        private Choice choice;
        private HomeZone home;
        private int shots;
        private HoldReason saidHold;
        private float nextHoldLine;

        private FactionHQ Side => vehicle.NetworkHQ;
        private int Rounds => vehicle.weaponStations.Count > 0 ? vehicle.weaponStations[0].Ammo : GunSettings.Rounds;

        private void Start()
        {
            NetworkManagerNuclearOption n = NetworkManagerNuclearOption.i;
            if (n == null || !n.Server.Active || GameManager.gameState == GameState.Encyclopedia || GameManager.gameState == GameState.Editor) { enabled = false; return; }
            Guard.Run("gun_start", Prepare);
        }

        /// <summary>Called by Start or, earlier, by <see cref="Released"/>.</summary>
        private void Prepare()
        {
            if (state != null) return;
            vehicle = GetComponent<GroundVehicle>();
            body = GetComponent<Rigidbody>();
            hull = GetComponent<UnitPart>();
            turret = GetComponentInChildren<Turret>(true);
            owner = vehicle.Networkowner;
            hadOwner = owner != null;
            state = new GunState(Time.fixedTime, !dropped);
            if (!dropped)
            {
                // A mission maker put it there. It holds its place like one that a pilot has dropped, or the game would go on sending it to the enemy.
                vehicle.SetHoldPosition(true);
                Log.Event("gun_placed", "unit", vehicle.persistentID.Id, "name", vehicle.UniqueName, "side", Side != null ? Side.faction.factionName : "none");
            }
            behindRise = BehindRise;
            step = Step;
            if (Live.Count == 0) ShellBook.Server.Sweep();
            Live.Add(this);
        }

        private void OnDestroy()
        {
            Live.Remove(this);
            if (Live.Count == 0 && !MissionManager.IsRunning) ShellBook.Server.Clear();
        }

        /// <summary>Inside the game's own spawn call, before any physics step (GunPatches, SpawnPatch).</summary>
        internal void Released(Unit carrier)
        {
            dropped = true;
            Prepare();
            clear = new CarrierClear(vehicle, carrier);
            Log.Event("gun_released", "unit", vehicle.persistentID.Id, "owner", hadOwner);
        }

        private void FixedUpdate()
        {
            if (state != null && state.Phase != GunPhase.Ended) Guard.Run("gun_server", step);
        }

        private void Step()
        {
            age += Time.fixedDeltaTime;
            if (clear != null && age > 0.05f) clear.Step();
            if (judge != null && age >= GunSettings.JudgeDelay) Judge();
            if (Time.fixedTime < nextTick || !MissionManager.IsRunning) return;
            nextTick = Time.fixedTime + Tick;
            ShellBook.Server.Sweep();
            Look();
        }

        /// <summary>Every landing once: the judge leaves when the game freezes the standing load.</summary>
        private void Judge()
        {
            if (vehicle.disabled || body.isKinematic) { judge = null; return; }
            if (!judge.Step(Time.fixedTime, Time.fixedDeltaTime, body.linearVelocity)) return;
            float change = judge.Worst;
            judge = null;
            state.Broke();
            Log.Event("gun_broke", "unit", vehicle.persistentID.Id, "change", change);
            Say(GunTexts.Broke(change));
            hull.TakeDamage(0f, 0f, 1f, 0f, 1000f, PersistentID.None);      // the stock damage call: fire, cook-off and kill feed on every machine
        }

        private void Look()
        {
            home = default;
            foreach (Airbase a in Side != null ? Side.GetAirbases() : Array.Empty<Airbase>())
                if (!a.AttachedAirbase && a.center != null) home.Add(transform.position, a.center.position, a.GetRadius());

            GunEnd end = state.Step(new GunFacts
            {
                Now = Time.fixedTime, Dead = vehicle.disabled, Underwater = transform.position.y < Datum.LocalSeaY, Standing = vehicle.NetworknetworkStationary,
                Unfolded = turret != null && !(bool)GunNames.TurretStowed.GetValue(turret), Rounds = Rounds, Shells = ShellBook.Server.From(this), AtHome = home.Inside,
                OwnerLeft = hadOwner && owner == null, Replaced = replaced,
            });
            if (state.Changed) Enter();
            if (end != GunEnd.None) Finish(end);
            else if (state.Phase == GunPhase.Working) Choose();
        }

        private void Enter()
        {
            Log.Event("gun_state", "unit", vehicle.persistentID.Id, "state", state.Phase, "end", state.End, "rounds", Rounds);
            if (state.Phase == GunPhase.Unfolding && !saidDown)
            {
                saidDown = true;
                Say(GunTexts.Down);
                // One live gun per owner. The older one goes when the new one stands, so a load that breaks does not cost both.
                if (hadOwner) foreach (GunServer g in Live) if (g != this && g.owner == owner && g.state.Phase != GunPhase.Ended && g.state.Phase != GunPhase.Dropped) g.replaced = true;
            }
            else if (state.Phase == GunPhase.Working)
            {
                wait.Ready(Time.fixedTime);
                saidHold = HoldReason.None;
                nextHoldLine = Time.fixedTime + GunSettings.HoldLineEvery;
                Say(GunTexts.Ready(Rounds));
            }
            else if (state.Phase == GunPhase.Ended && (state.End == GunEnd.Destroyed || state.End == GunEnd.Sunk)) Say(GunTexts.Ends(state.End));
        }

        private void Finish(GunEnd why)
        {
            Say(GunTexts.Ends(why));
            // At home, or without an owner, it simply goes: no fire beside parked friends, no line in the kill feed.
            if (why == GunEnd.AtHome || why == GunEnd.OwnerLeft) vehicle.Networkdisabled = true;
            else hull.TakeDamage(0f, 0f, 1f, 0f, 1000f, PersistentID.None);      // an enemy who had damaged it still gets the kill
        }

        // ---------------------------------------------------------------------------------------------- target

        private void Choose()
        {
            if (Side == null || turret == null) return;
            bool silent = dropped && home.Silent;               // near an own airfield only a dropped gun keeps still; where a mission maker wants one is his decision
            if (!state.MayFire || silent)
            {
                Aim(null);
                if (silent) Hold(HoldReason.NearAirfield);
                return;
            }
            Aircraft plane = owner != null ? owner.Aircraft : null;
            if (plane != null && plane.disabled) plane = null;
            bool near = plane != null && (plane.transform.position - transform.position).sqrMagnitude < GunSettings.PilotRange * GunSettings.PilotRange;
            Collect(plane);
            int current = target != null ? units.IndexOf(target) : -1;
            choice = TargetRule.Choose(candidates, current, wait.Waits(Time.fixedTime, near), behindRise);
            Aim(choice.Id >= 0 ? units[choice.Id] : null);
            if (choice.Id < 0) Hold(choice.Why);
        }

        /// <summary>The owner's marks, newest first as the game keeps them, and every ground vehicle in reach that the own side knows. The owner's list is only read.</summary>
        private void Collect(Aircraft plane)
        {
            units.Clear();
            candidates.Clear();
            seen.Clear();
            Unit first = null;
            if (plane != null && plane.weaponManager != null)
            {
                int mark = 0;
                foreach (Unit u in plane.weaponManager.GetTargetList())
                {
                    if (u == null || u.disabled || !seen.Add(u)) continue;
                    if (first == null) first = u;
                    Add(u, mark++);
                }
            }
            if (first != null && first != newestMark) wait.NewMark(Time.fixedTime);
            newestMark = first;

            Vector3 here = transform.position;
            foreach (TrackingInfo t in Side.trackingDatabase.Values)
                if (t.TryGetUnit(out Unit u) && u is GroundVehicle && !u.disabled && (u.transform.position - here).sqrMagnitude <= GunSettings.MaxRange * GunSettings.MaxRange && seen.Add(u)) Add(u, -1);
        }

        private void Add(Unit u, int mark)
        {
            Vector3 d = u.transform.position - transform.position;
            TrackingInfo known = Side.GetTrackingData(u.persistentID);
            candidates.Add(new Candidate
            {
                Id = units.Count, Mark = mark, Vehicle = u is GroundVehicle, Enemy = u.NetworkHQ != null && u.NetworkHQ != Side, Range = d.magnitude, Height = d.y, Speed = Mathf.Abs(u.speed),
                Lit = Side.IsTargetLased(u), SeenAge = known != null ? Time.timeSinceLevelLoad - known.lastSpottedTime : float.MaxValue, Value = u.definition.value, Shells = ShellBook.Server.At(Side, u),
            });
            units.Add(u);
        }

        private bool BehindRise(int id)
        {
            Vector3 at = units[id].transform.position;
            return Physics.Raycast(at + Vector3.up * GunSettings.RiseHeight, ShellFlight.BackAlongFall(transform.position, at), GunSettings.RiseLength, (int)PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore);
        }

        private void Aim(Unit u)
        {
            target = u;
            if (turret.GetTarget() != u) turret.SetTargetFromController(u);      // the stock message; every client turns its turret
        }

        /// <summary>A shell of this gun has left (GunPatches, ShotPatch).</summary>
        internal void Fired(Missile shell, Unit at)
        {
            if (state == null) return;
            shots++;
            ShellBook.Server.Add(Side, this, at, () => shell == null || shell.disabled);
            wait.Fired(Time.fixedTime, choice.Lit || choice.Marked);
            saidHold = HoldReason.None;
            nextHoldLine = Time.fixedTime + GunSettings.HoldLineEvery;
            float range = at != null ? (at.transform.position - transform.position).magnitude : 0f;
            Log.Event("gun_fired", "unit", vehicle.persistentID.Id, "shot", shots, "target", at != null ? at.persistentID.Id : 0u, "range", range, "lit", choice.Lit, "marked", choice.Marked);
            Say(GunTexts.Shot(at != null ? at.unitName : "?", Mathf.Max(GunSettings.Rounds - shots, 0), ShellFlight.Seconds(range), choice.Lit));
            if (shots == GunSettings.RevealWithShell) Reveal();
        }

        /// <summary>The message every sensor of the other side would send: icon on map and HUD, for good, because the gun never moves.</summary>
        private void Reveal()
        {
            foreach (FactionHQ hq in FactionRegistry.GetAllHQs())
                if (hq != null && hq != Side) hq.RpcUpdateTrackingInfo(vehicle.persistentID);
            Log.Event("gun_revealed", "unit", vehicle.persistentID.Id);
            Say(GunTexts.Revealed);
        }

        // ---------------------------------------------------------------------------------------------- lines to the owner

        /// <summary>Once per reason, and not in a hurry: a reason must last for some seconds.</summary>
        private void Hold(HoldReason why)
        {
            if (why == saidHold || Time.fixedTime < nextHoldLine) return;
            saidHold = why;
            nextHoldLine = Time.fixedTime + GunSettings.HoldLineEvery;
            Log.Event("gun_holds", "unit", vehicle.persistentID.Id, "why", why);
            Say(GunTexts.Holds(why));
        }

        private void Say(string text)
        {
            ChatManager chat = NetworkSceneSingleton<ChatManager>.i;
            if (text.Length == 0 || chat == null || owner == null || owner.Owner == null) return;
            try { chat.RpcTargetServerMessage(owner.Owner, GunTexts.Prefix + text, false); }
            catch (Exception e) { Log.Warn("gun_line_not_sent", "reason", e.Message); }      // a line must never stop the gun's own work
        }
    }
}
