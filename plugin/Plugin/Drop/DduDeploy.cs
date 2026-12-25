using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// On every DDU, on every machine. Closed until the unit stands on solid ground; then the sequence of DduLayout, once; then it stays open. What starts it is the game's own synchronised value
    /// GroundVehicle.networkStationary, so there is no message of ours, and somebody who joins later finds it open at once. Nothing fires before the end: the sensor has no scan point until then, and both turrets are
    /// stowed again in every frame, because the game's airdrop frame frees them when it goes. Runs only while it opens.
    /// </summary>
    public sealed class DduDeploy : MonoBehaviour
    {
        private enum Phase { Closed, Opening, Open }

        private GroundVehicle vehicle;
        private TargetDetector sensor;
        private Transform[] nodes;
        private Transform tip, lift, eye;
        private float stopRight = DduLayout.ShellOpen, stopLeft = DduLayout.ShellOpen, t;
        private Phase phase;
        private bool chuteUsed, shellsAsked;
        private bool? stood;
        private int cue;
        private Unit under;
        private Action tick;
        private readonly List<Parachute> canopies = new List<Parachute>();

        public bool IsOpen => phase == Phase.Open;

        private void Awake()
        {
            enabled = false;
            vehicle = GetComponent<GroundVehicle>();
            sensor = GetComponentInChildren<TargetDetector>(true);
            nodes = Array.ConvertAll(DduLayout.Nodes, n => Find(transform, n.Name));
            tip = Find(transform, "pack_tip");
            lift = Find(transform, "pack_lift");
            eye = Find(transform, "eye");
            tick = Tick;
        }

        internal static Transform Find(Transform root, string name)
        {
            foreach (Transform x in root.GetComponentsInChildren<Transform>(true)) if (x.name == name) return x;
            throw new InvalidOperationException("the DDU has no node " + name);
        }

        /// <summary>From the patch on GroundVehicle.OnStationaryChanged. The game's first call comes when the unit appears: one that stands already was there before this player.</summary>
        internal void Stationary(bool now)
        {
            stood ??= now;
            if (now && vehicle.IsServer) WatchGround();
            if (!now || phase != Phase.Closed || vehicle.disabled || vehicle.weaponStations.Count == 0 || GameManager.gameState == GameState.Editor) return;     // no stations yet: the game asks again
            phase = Phase.Opening;
            Frames();
            Sleep();
            ShowParts();
            if (stood.Value)
            {
                AskShells();
                Finish();
                if (!vehicle.IsServer) AskRounds().Forget();
                return;
            }
            enabled = true;
            Log.Event("ddu_opens", "unit", vehicle.persistentID.Id);
        }

        private void Update() => Guard.Run("ddu_deploy", tick);

        private void Tick()
        {
            if (vehicle.disabled) { enabled = false; return; }                              // a burning unit keeps its pose; the game hides it
            t += Time.deltaTime;
            if (!shellsAsked && t >= DduLayout.ShellFrom) AskShells();
            Pose(t);
            Speak();
            Sleep();
            if (t >= DduLayout.Length) Finish();
        }

        /// <summary>The airdrop frame would free the turrets five seconds later. It goes now; its canopy may lie down first.</summary>
        private void Frames()
        {
            foreach (CargoDeploymentSystem frame in GetComponentsInChildren<CargoDeploymentSystem>(true))
            {
                foreach (Parachute p in frame.GetComponentsInChildren<Parachute>())
                {
                    p.transform.SetParent(null, true);
                    if (p.TryGetComponent(out ChuteSlings slings)) slings.LetGo();
                    canopies.Add(p);
                    Destroy(p.gameObject, 4f);
                }
                Destroy(frame.gameObject);
            }
        }

        private void Sleep()
        {
            vehicle.StowTurrets(true);
            vehicle.enabled = false;
        }

        private void Finish()
        {
            t = DduLayout.Length;
            Pose(t);
            phase = Phase.Open;
            enabled = false;
            foreach (UnitPart p in GetComponentsInChildren<UnitPart>(true)) if (p.gameObject != gameObject && p.TryGetComponent(out Collider c)) c.enabled = true;
            BoxCollider hull = GetComponents<BoxCollider>().Last();
            hull.center = DduLayout.HullOpenCentre;
            hull.size = DduLayout.HullOpenSize;
            foreach (WeaponStation s in vehicle.weaponStations) Follow(s);
            if (sensor != null) LoadNames.SensorEye.SetValue(sensor, eye);
            vehicle.StowTurrets(false);
            vehicle.enabled = false;                                                        // nothing in there is needed any more: no suspension, no engine, no wheels
            vehicle.speed = 0f;
            vehicle.radarAlt = 0f;
            if (TryGetComponent(out DduArms arms)) arms.Wake();
            Log.Event("ddu_open", "unit", vehicle.persistentID.Id);
        }

        /// <summary>For somebody who joins later: else he sees rounds in tubes that are empty.</summary>
        private async UniTaskVoid AskRounds()
        {
            try
            {
                await RoundsQueue.Turn(destroyCancellationToken);
                await vehicle.CmdAskAmmo();
                foreach (WeaponStation s in vehicle.weaponStations) s.Updated();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Log.Warn("ddu_rounds_unknown", "reason", e.Message); }
        }

        /// <summary>One ray per side, down from beside the hinge: how far the shell can go down.</summary>
        private void AskShells()
        {
            shellsAsked = true;
            stopRight = Stop(1f);
            stopLeft = Stop(-1f);
        }

        private float Stop(float side) => Physics.Raycast(transform.TransformPoint(side, 0.5f, -0.387f), -transform.up, out RaycastHit hit, 2f, PhysicsLayers.StaticsMask)
            ? DduLayout.ShellStop(0.5f - hit.distance) : DduLayout.ShellMost;

        private void Pose(float time)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                DduNode n = DduLayout.Nodes[i];
                if (!n.Moves) continue;
                float k = DduLayout.Share(time, n.From, n.To);
                Vector3 end = n.Name == "shell_R" ? new Vector3(0f, 0f, -stopRight) : n.Name == "shell_L" ? new Vector3(0f, 0f, stopLeft) : n.Turned1;
                nodes[i].localPosition = Vector3.Lerp(n.Closed, n.Open, k);
                nodes[i].localEulerAngles = Vector3.Lerp(n.Turned0, end, k);
            }
            float up = ArmRules.PackLow * DduLayout.Share(time, DduLayout.TipFrom, DduLayout.TipTo);
            tip.localEulerAngles = DduLayout.Tipped(up);
            lift.localEulerAngles = DduLayout.Tipped(DduLayout.LiftFor(up));
        }

        private void Speak()
        {
            if (GameManager.IsHeadless || !TryGetComponent(out AudioSource voice)) return;
            while (cue < DduLayout.Cues.Length && t >= DduLayout.Cues[cue].at)
            {
                AudioClip c = DduFactory.Clips[DduLayout.Cues[cue++].clip];
                if (c != null) voice.PlayOneShot(c);
            }
        }

        /// <summary>From the patch on Parachute.DeployChute: the pack is out, its pocket is empty.</summary>
        internal void ChuteOut()
        {
            chuteUsed = true;
            if (phase != Phase.Closed) return;
            Switch("look_closed", false);
            Switch("look_empty", true);
        }

        private void Switch(string name, bool on)
        {
            Transform x = transform.Find(name);
            if (x != null) x.gameObject.SetActive(on);
        }

        private void ShowParts()
        {
            Switch("look_closed", false);
            Switch("look_empty", false);
            Switch("look_open", true);
            Transform group = transform.Find("look_open");
            if (group == null) return;
            foreach (LOD l in group.GetComponent<LODGroup>().GetLODs())
                foreach (Renderer r in l.renderers) if (r != null && !(chuteUsed && r.transform.parent.name == "chute_pack")) r.enabled = true;
        }

        /// <summary>
        /// A round that is gone no longer looks out of its tube. The game tells every machine after each shot and each refill. The tubes are emptied from the first one on and filled from the last one on; after a refill the
        /// game's launcher would go on with the tube after the one that fired last, so it is told each time which is the first full one.
        /// </summary>
        private void Follow(WeaponStation station)
        {
            if (!(station.Weapons[0] is MissileLauncher launcher)) return;
            string row = launcher.name == "launcher_agm" ? "nose_agm_" : "nose_irm_";
            GameObject[] noses = nodes.Where(n => n.name.StartsWith(row, StringComparison.Ordinal)).Select(n => n.gameObject).ToArray();
            Turret turret = launcher.GetComponentInParent<Turret>(true);
            int left = station.Ammo;
            void Show()
            {
                int empty = noses.Length - station.Ammo;
                for (int i = 0; i < noses.Length; i++) if (noses[i] != null) noses[i].SetActive(i >= empty);
                if (launcher != null) LoadNames.LaunchNext(launcher) = Mathf.Clamp(empty, 0, noses.Length) % noses.Length;
            }
            station.OnUpdated += () =>
            {
                if (vehicle.IsServer && station.Ammo < left && station.LastFiredTime == Time.timeSinceLevelLoad) Fired(station, turret.GetTarget());
                left = station.Ammo;
                Show();
            };
            Show();
        }

        private void Fired(WeaponStation station, Unit target) =>
            Log.Event("ddu_fires", "unit", vehicle.persistentID.Id, "weapon", station.WeaponInfo.shortName, "target", target != null ? target.persistentID.Id.ToString() : "none",
                "range", target != null ? Mathf.RoundToInt(Vector3.Distance(target.transform.position, transform.position)) : 0, "tip", Mathf.Round(-Mathf.DeltaAngle(0f, tip.localEulerAngles.x) * 10f) / 10f);

        /// <summary>Server. The game keeps an anchored vehicle in the air when the building under it goes. This one falls, stays open and is anchored again where it lands.</summary>
        private void WatchGround()
        {
            if (under != null) under.onDisableUnit -= GroundGone;
            under = LoadNames.StandsOn(vehicle);
            if (under != null) under.onDisableUnit += GroundGone;
        }

        private void GroundGone(Unit building)
        {
            building.onDisableUnit -= GroundGone;
            under = null;
            Invoke(nameof(Fall), 5f);
        }

        private void Fall()
        {
            if (!vehicle.disabled) vehicle.NetworknetworkStationary = false;
        }

        private void OnDestroy()
        {
            if (under != null) under.onDisableUnit -= GroundGone;
            foreach (Parachute p in canopies)
                if (p != null) { p.enabled = false; Destroy(p.gameObject); }                // it asks for the body of the unit in every frame
        }
    }
}
