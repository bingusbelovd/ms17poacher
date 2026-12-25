using System;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// On the root of all three loads, on every machine, whatever they fall out of. Everywhere: keeps load and carrier apart, fills the buoys, hides a dead container. Server only: brake on the ground, water, and the
    /// moment at which a DDU has come to rest. It runs while the load moves and is switched off when it stands. Needs no message of its own: the game sends place, rest and end of every unit.
    /// </summary>
    public sealed class LoadGear : MonoBehaviour
    {
        private Unit unit;
        private LoadType type;
        private Rigidbody body;
        private Buoys buoys;
        private CarrierClear clear;
        private DduDeploy ddu;
        private LoadWater water;
        private bool started, server, off, touches;
        private float still, touched, wet, slide;
        private Vector3 aside;
        private Action step;

        private void Awake()
        {
            unit = GetComponent<Unit>();
            body = GetComponent<Rigidbody>();
            ddu = GetComponent<DduDeploy>();
            step = Step;
        }

        private void Start()
        {
            started = true;
            type = LoadType.Of(unit);
            NetworkManagerNuclearOption n = NetworkManagerNuclearOption.i;
            off = type == null || n == null || !(n.Server.Active || n.Client.Active) || GameManager.gameState == GameState.Encyclopedia || GameManager.gameState == GameState.Editor;
            if (off) { enabled = false; return; }
            server = n.Server.Active;
            body.centerOfMass = Vector3.zero;
            if (type == LoadType.Naval)
            {
                buoys = new Buoys(transform);
                if (body.isKinematic && InWater()) buoys.Fill();                         // it floated already when this player joined
            }
            if (unit is Container box)
            {
                unit.onDisableUnit += Gone;
                if (server)
                {
                    water = new LoadWater(type, LoadNames.BoxVolume(box));
                    // the game looks for the owner before the spawner has written it (Rearmer.Awake), so nobody would be paid for what his container gives
                    if (UnitRegistry.TryGetUnit(box.NetworkownerID, out Unit dropper) && dropper is Aircraft a)
                        foreach (Rearmer r in GetComponentsInChildren<Rearmer>(true)) LoadNames.RearmerOwner.SetValue(r, a.Player);
                }
            }
            Moves(!body.isKinematic);
        }

        /// <summary>From the patches on the game's own signals: it stands now, or was set free.</summary>
        internal void Moves(bool moves)
        {
            if (off || !started) return;
            enabled = moves && !unit.disabled;
            still = touched = 0f;
            CancelInvoke(nameof(Look));
        }

        /// <summary>From the release on, until there is air between the two; the load stays solid for everything else.</summary>
        internal void KeepClear(Unit carrier)
        {
            if (carrier == null || clear != null && !clear.Done) return;
            clear = new CarrierClear(unit, carrier);
            if (!off && !unit.disabled) enabled = true;
        }

        internal static bool GroundWithin(Vector3 at, float down) => Physics.Linecast(at, at + Vector3.down * down, PhysicsLayers.StaticsMask);

        internal bool InWater() => Depth() > 0f;

        /// <summary>From the patch on Parachute.DeployChute.</summary>
        internal void ChuteOut()
        {
            if (ddu != null) { ddu.ChuteOut(); return; }
            Transform pack = transform.Find("chute_pack" + LoadLook.Vis);
            if (pack != null) pack.gameObject.SetActive(false);
        }

        /// <summary>How far the lower side is under water.</summary>
        private float Depth()
        {
            Vector3 under = transform.position - Vector3.up * unit.definition.spawnOffset.y;
            return WaterManager.GetPositionOnWater(under).y - under.y;
        }

        /// <summary>Server: with another load or vehicle under it a DDU would stay shut for good. It slides off, and far enough to open beside it.</summary>
        private void OnCollisionStay(Collision c)
        {
            touches = true;
            if (!server || ddu == null || c.rigidbody == null || c.rigidbody.position.y > body.position.y - type.Size.y * 0.4f || !c.rigidbody.TryGetComponent(out Unit below) || !(below is GroundVehicle || below is Container)) return;
            if (slide <= 0f)
            {
                Vector3 side = Vector3.ProjectOnPlane(below.transform.right, Vector3.up).normalized;
                aside = Vector3.Dot(transform.position - below.transform.position, side) < 0f ? -side : side;
            }
            slide = BoxSettings.SlideSeconds;
        }

        private void FixedUpdate() => Guard.Run("load_gear", step);

        private void Step()
        {
            float dt = Time.fixedDeltaTime;
            if (unit.disabled) { enabled = false; return; }
            if (clear != null) { clear.Step(); if (clear.Done) clear = null; }
            float depth = Depth();
            buoys?.Step(depth > 0f, dt);
            if (!server)
            {
                if (clear == null && buoys == null) enabled = false;                        // nothing left to do on this machine
                return;
            }
            bool rights = touches && ddu != null;
            if (touches)
            {
                touches = false;
                touched += dt;
                body.AddForce(body.linearVelocity * (-BoxSettings.Brake * body.mass));
            }
            if ((depth <= 0f || ddu != null) && !unit.IsSlung())
                body.AddTorque(Vector3.Cross(transform.up, Vector3.up) * (rights ? BoxSettings.Righting : BoxSettings.Upright) - body.angularVelocity * BoxSettings.UprightDamping, ForceMode.Acceleration);
            if (water != null) Swim(depth, dt);
            if (ddu != null) Settle(depth, dt);
        }

        private void Swim(float depth, float dt)
        {
            var box = (Container)unit;
            if (type == LoadType.Naval) body.linearDamping = depth > 0f ? BoxSettings.NavalDamping : 0f;        // the game's water brakes with the square of the speed only: a box would bob for half a minute
            else
            {
                LoadNames.BoxVolume(box) = water.Step(depth, box.IsSlung(), dt);
                if (water.Lost) Sunk();
                // the game freezes what lies still for five seconds, also half full on calm water: it would never sink. Only one that stands with its top out of the water may come to rest
                else if (LoadWater.Under(depth, type.Size.y) || depth > 0f && !GroundWithin(transform.position, type.Size.y / 2f + 0.3f)) LoadNames.BoxStill(box) = 0f;
            }
        }

        private void Sunk()
        {
            Log.Event("load_sunk", "unit", unit.persistentID.Id);
            unit.DisableUnit();
        }

        /// <summary>
        /// Server, DDU. One second of rest instead of the game's five. Terrain and buildings only: a ship's deck is not in this mask. A load that rolled out of a transport waits until the game lets it go
        /// (vehicle.enabled), which is when the transport has left.
        /// </summary>
        private void Settle(float depth, float dt)
        {
            wet = depth > BoxSettings.Wading ? wet + dt : 0f;
            if (wet > BoxSettings.WetSeconds) { Sunk(); return; }
            if (slide > 0f)
            {
                slide -= dt;
                body.AddForce(Vector3.ClampMagnitude(aside * BoxSettings.SlideSpeed - Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up), BoxSettings.SlidePush * dt), ForceMode.VelocityChange);
            }
            still = wet <= 0f && slide <= 0f && Rests() ? still + dt : 0f;
            if (still >= BoxSettings.RestSeconds) Stand();
            else if (touched > BoxSettings.StrangeGround)                                     // a deck, or it lies on its side: from now on one look a second
            {
                enabled = false;
                InvokeRepeating(nameof(Look), 1f + UnityEngine.Random.value, 1f);
            }
        }

        private bool Rests()
        {
            var vehicle = (GroundVehicle)unit;
            return !body.isKinematic && body.linearVelocity.sqrMagnitude < BoxSettings.RestSpeed * BoxSettings.RestSpeed && transform.up.y > BoxSettings.RestUpright
                && Physics.Raycast(transform.position, -transform.up, type.Size.y / 2f + DduSettings.Suspension, PhysicsLayers.StaticsMask)
                && (vehicle.enabled || ddu.IsOpen || GetComponentInChildren<CargoDeploymentSystem>() != null);
        }

        private void Look() => Guard.Run("load_look", () =>
        {
            if (unit.disabled) { CancelInvoke(nameof(Look)); return; }
            still = Rests() ? still + 1f : 0f;
            if (still > BoxSettings.RestSeconds) Stand();
        });

        private void Stand()
        {
            var vehicle = (GroundVehicle)unit;
            still = 0f;
            vehicle.SetHoldPosition(true);                                                  // else the game takes the next line back
            vehicle.NetworknetworkStationary = true;                                        // the game anchors it and tells everybody: DduDeploy opens it on every machine
        }

        /// <summary>The game hides the renderer of the root only.</summary>
        private void Gone(Unit u)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) r.enabled = false;
        }

        private void OnDestroy()
        {
            if (unit != null) unit.onDisableUnit -= Gone;
        }
    }

    /// <summary>What water does to a munitions container: it fills up while it is in there, and runs empty in a sling or on land. No game types, so that the tests can sink one.</summary>
    internal sealed class LoadWater
    {
        private readonly float volume, height;
        private float full, under;

        public LoadWater(LoadType type, float volume) { this.volume = volume; height = type.Size.y; }

        /// <summary>It lies too deep, or too long, to come up again.</summary>
        public bool Lost { get; private set; }

        /// <summary>Its top is under water. Not when it is level with the surface: that would change from step to step.</summary>
        public static bool Under(float depth, float height) => depth > height + 0.05f;

        /// <summary>One physics step. Returns the volume with which the game calculates the lift.</summary>
        public float Step(float depth, bool slung, float dt)
        {
            full = Mathf.Clamp01(full + (depth > BoxSettings.FloodDraught && !slung ? dt : -dt) / BoxSettings.FloodSeconds);
            under = Under(depth, height) && !slung ? under + dt : 0f;
            Lost |= under > BoxSettings.UnderSeconds || depth - height > BoxSettings.LostDepth && !slung;
            return volume * Mathf.Lerp(1f, BoxSettings.FloodedBuoyancy, full);
        }
    }

    /// <summary>The naval container's buoys, on every machine: the game's own grow on the server only. Once wet they fill to the end and stay full.</summary>
    internal sealed class Buoys
    {
        private readonly Transform[] tubes;
        private float amount;

        public Buoys(Transform root) => tubes = root.GetComponentsInChildren<Transform>(true).Where(t => t.name == "buoy_L" || t.name == "buoy_R").ToArray();

        public void Fill() => Set(1f);

        public void Step(bool wet, float dt)
        {
            if (amount >= 1f || amount == 0f && !wet) return;
            Set(Mathf.Min(1f, amount + dt / BoxSettings.BuoySeconds));
        }

        private void Set(float to)
        {
            amount = to;
            foreach (Transform t in tubes) t.localScale = Vector3.Lerp(BoxSettings.BuoyPacked, Vector3.one, amount);
        }
    }
}
