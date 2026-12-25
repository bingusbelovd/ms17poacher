using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.NetworkTransforms;
using NuclearOption.Networking;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>One release as this client saw it: the mount under the aircraft went away. Lives until the server's unit arrives, at most 2 s.</summary>
    internal sealed class Release
    {
        public const float Longest = 2f;
        private static readonly List<Release> Open = new List<Release>();

        public readonly ViewPath Path = new ViewPath();
        public readonly Aircraft Aircraft;
        public readonly float Born;
        public Quaternion Rotation;
        public GameObject Ghost;
        private readonly float late;
        private float clock;

        public Release(Aircraft aircraft, Transform load)
        {
            Aircraft = aircraft;
            Rotation = load.rotation;
            Born = clock = Time.time;
            // an interpolated aircraft is drawn one physics step late, and the load with it: at 60 m/s that is 1 m
            late = aircraft.rb.interpolation == RigidbodyInterpolation.None ? 0f : Time.fixedDeltaTime;
            Path.Release(load.position - Datum.originPosition, aircraft.rb.GetPointVelocity(load.position) - load.up * GunSettings.RailSpeed);
        }

        /// <summary>Seconds since the last call, counted from the release itself, which lies inside a physics step and not at a frame.</summary>
        public float Elapsed()
        {
            float to = Mathf.Max(clock, Time.time - late), dt = to - clock;
            clock = to;
            return dt;
        }

        /// <summary>start: where the server made the unit, global.</summary>
        public bool Fits(GroundVehicle unit, Vector3 start)
        {
            Aircraft owner = unit.Networkowner != null ? unit.Networkowner.Aircraft : null;
            return owner != null ? Aircraft == owner : (Path.Position - start).sqrMagnitude < 80f * 80f;
        }

        public static void Wait(Release r)
        {
            Open.RemoveAll(x => Time.time - x.Born > Longest || x.Born > Time.time);
            Open.Add(r);
        }

        /// <summary>The release that belongs to a unit which has just arrived; null for a late joiner and for anybody who did not see the release.</summary>
        public static Release Take(GroundVehicle unit, Vector3 start)
        {
            Release r = Open.Where(x => Time.time - x.Born < Longest && x.Fits(unit, start)).OrderBy(x => x.Born).FirstOrDefault();      // units arrive in the order of their releases
            if (r != null) Open.Remove(r);
            return r;
        }
    }

    /// <summary>
    /// On the hanging load. The game switches this object off in the moment of the release, on every machine: on the owner's when the key is pressed, on a third player's when the server says so.
    /// On clients a picture of the load takes over at once, because the real unit needs a round trip.
    /// </summary>
    public sealed class LoadLeaves : MonoBehaviour
    {
        private void OnDisable() => Guard.Run("gun_release", Left);

        private void Left()
        {
            GunOnRail cargo = GetComponent<GunOnRail>();
            Aircraft a = cargo != null ? cargo.attachedUnit as Aircraft : null;
            NetworkManagerNuclearOption n = NetworkManagerNuclearOption.i;
            if (a == null || a.disabled || a.rb == null || cargo.GetAmmoTotal() > 0 || n == null || n.Server.Active || !n.Client.Active || !MissionManager.IsRunning) return;
            var r = new Release(a, transform);
            if (GunView.CameEarly(r)) return;
            Release.Wait(r);
            r.Ghost = LoadPicture.Make(r);
        }
    }

    /// <summary>What a client sees between the release and the arrival of the unit: meshes only, no collider, no network.</summary>
    public sealed class LoadPicture : MonoBehaviour
    {
        private Release release;

        internal static GameObject Make(Release r)
        {
            var go = new GameObject("springgun picture");
            Transform root = GunFactory.Prefab.transform;
            foreach (MeshRenderer m in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter f = m.GetComponent<MeshFilter>();
                bool shown = m.enabled && f != null && f.sharedMesh != null;
                for (Transform t = m.transform; shown && t != root; t = t.parent) shown = t.gameObject.activeSelf && !GunChute.Owns(t);
                if (!shown) continue;
                Transform part = new GameObject(m.name).transform;
                part.SetParent(go.transform, false);
                part.localPosition = root.InverseTransformPoint(m.transform.position);
                part.localRotation = Quaternion.Inverse(root.rotation) * m.transform.rotation;
                part.localScale = m.transform.lossyScale;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = m.sharedMaterials;
            }
            go.transform.SetPositionAndRotation(r.Path.Position + Datum.originPosition, r.Rotation);
            go.AddComponent<LoadPicture>().release = r;
            return go;
        }

        private void LateUpdate() => Guard.Run("gun_picture", Move);

        private void Move()
        {
            if (release == null || Time.time - release.Born > Release.Longest) { Destroy(gameObject); return; }      // the server never sent the unit
            release.Path.Step(release.Elapsed(), Time.time, 0f, GunView.GroundUnder, false);
            release.Rotation = GunView.Level(release.Rotation, release.Path);
            transform.SetPositionAndRotation(release.Path.Position + Datum.originPosition, release.Rotation);
        }
    }

    /// <summary>
    /// On every gun, works on clients only: puts the falling and sliding unit where <see cref="ViewPath"/> says, in the place where the game would apply its own snapshot (GunPatches, ViewPatch).
    /// The whole unit moves, not only a picture, so fire, chute and map icon stay with it. The server's physics and its verdict are untouched. A standing gun is left to the game.
    /// The stock view is up to 46 m off in the first second, this one up to 3.6 m (runs drop_client2_01, drop_client2_lag_01).
    /// </summary>
    public sealed class GunView : MonoBehaviour
    {
        private const float PassSeconds = 5f;
        private static readonly Dictionary<NetworkTransformBase, GunView> Views = new Dictionary<NetworkTransformBase, GunView>();
        internal static readonly Func<Vector3, float> GroundUnder = Ground;

        private GroundVehicle vehicle;
        private NetworkTransformBase net;
        private Release release;
        private ViewPath path;
        private Quaternion rotation;
        private Vector3 start;
        private CarrierClear clear;
        private float since;
        private int frame = -1;
        private double newest = -1;
        private bool placed;
        private Action place, pass;

        private static float Ground(Vector3 global)
        {
            Vector3 at = global + Datum.originPosition;
            return Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 60f, (int)PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore) ? hit.point.y - Datum.originPosition.y : float.NegativeInfinity;
        }

        /// <summary>On the ground the load turns level; the server's attitude comes in with its snapshots.</summary>
        internal static Quaternion Level(Quaternion q, ViewPath p)
        {
            if (!p.Down) return q;
            Vector3 ahead = q * Vector3.forward;
            ahead.y = 0f;
            return ahead.sqrMagnitude < 0.01f ? q : Quaternion.Slerp(q, Quaternion.LookRotation(ahead), 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        private void Start() => Guard.Run("gun_view_start", Begin);

        private void Begin()
        {
            vehicle = GetComponent<GroundVehicle>();
            net = GetComponent<NetworkTransformBase>();
            NetworkManagerNuclearOption n = NetworkManagerNuclearOption.i;
            enabled = false;
            if (n == null || n.Server.Active || !n.Client.Active || net == null || GameManager.gameState == GameState.Encyclopedia) return;
            place = Place;
            pass = Pass;
            Views[net] = this;
            since = Time.time;
            rotation = transform.rotation;
            start = transform.position - Datum.originPosition;      // the game has just put the unit where the server's spawn message says; 0.35 keeps that place nowhere else
            path = new ViewPath();
            Release r = Release.Take(vehicle, start);
            if (r != null) Adopt(r);
        }

        private void OnDestroy()
        {
            if (!(net is null)) Views.Remove(net);
        }

        /// <summary>The unit can be here before this machine has let the load go: the release waits for a physics step, a message does not. Without this a second load would be shown.</summary>
        internal static bool CameEarly(Release r)
        {
            GunView v = Views.Values.Where(x => x != null && x.release == null && x.vehicle.rb != null && !x.vehicle.rb.isKinematic && Time.time - x.since < 1f && r.Fits(x.vehicle, x.start)).OrderBy(x => x.since).FirstOrDefault();
            if (v == null) return false;
            v.Adopt(r);
            return true;
        }

        private void Adopt(Release r)
        {
            release = r;
            path = r.Path;
            rotation = r.Rotation;
            newest = -1;                    // this path has not heard the snapshots yet
            if (r.Ghost != null)
            {
                r.Ghost.SetActive(false);   // at once, not at the end of the frame
                Destroy(r.Ghost);
            }
            if (r.Aircraft == null) return;
            // The load now starts inside the aircraft on this machine too. The game covers only the owner's client, for 5 s; this covers everybody, as long: the passage to the server's
            // place can bring the load near the aircraft again.
            clear = new CarrierClear(vehicle, r.Aircraft);
            enabled = true;
        }

        private void FixedUpdate() => Guard.Run("gun_view_pass", pass);

        private void Pass()
        {
            if (Time.time - since < PassSeconds) return;
            clear.End();
            enabled = false;
        }

        /// <summary>true = this unit is a gun and has been placed; the stock view is skipped.</summary>
        internal static bool Drive(NetworkTransformBase transform)
        {
            if (Views.Count == 0 || !Views.TryGetValue(transform, out GunView view) || view == null) return false;
            view.placed = false;
            Guard.Run("gun_view", view.place);
            return view.placed;
        }

        private void Place()
        {
            int n = net.SnapshotBuffer.Count;
            for (int i = Mathf.Max(0, n - 4); i < n; i++)
            {
                var s = net.SnapshotBuffer.Get(i);
                if (s.Timestamp <= newest) continue;
                newest = s.Timestamp;
                path.Snapshot(s.Timestamp, s.Snapshot.globalPos.AsVector3(), Time.time);
            }
            Rigidbody body = vehicle.rb;
            if (body == null || body.isKinematic || vehicle.LocalSim || !path.Usable) return;
            placed = true;
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            path.Step(release != null ? release.Elapsed() : Time.deltaTime, Time.time, (float)NetworkManagerNuclearOption.i.Client.World.Time.Rtt * 0.5f, GroundUnder, vehicle.disabled);
            rotation = Level(rotation, path);
            if (n > 0 && net.SnapshotBuffer.Get(n - 1).Snapshot.rotation is Quaternion q) rotation = Quaternion.Slerp(rotation, q, path.Weight * (1f - Mathf.Exp(-10f * Time.deltaTime)));
            Vector3 at = path.Position + Datum.originPosition;
            transform.SetPositionAndRotation(at, rotation);
            body.linearVelocity = path.Velocity;
            body.angularVelocity = Vector3.zero;
            body.Move(at, rotation);
        }
    }
}
