using System;
using System.Linq;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The small brake chute. Canopy, lines and the way they unfold come from a chute of the game, copied at run time; the flight is ours, with the formulas of the Parachute class of 0.34.6. The class of 0.35
    /// is made for airdrop frames: it does not open by itself, and it stops pulling as soon as the load sinks by less than 1 m/s, which a sled sliding over a runway does from the first metre. This one
    /// pulls until the sled stands: its altimeter is a point 3.5 m over the sled, which goes down when the gun unfolds, and below 2 m the canopy is laid down.
    /// It sits on a child object because it destroys its own object. Runs on every machine; it pulls where the body is free, and that is the server's.
    /// </summary>
    public sealed class GunChute : MonoBehaviour
    {
        private const string ChuteName = "chute", CanopyName = "canopy", LinesName = "lines";
        private const float Lowest = 2f, LongestWait = 10f, SlowestOpening = 10f, FastestOpening = 340f, LiesFor = 5f;
        private static readonly int Displacement = Shader.PropertyToID("_wrinkleDisplacement"), Wrinkles = Shader.PropertyToID("_wrinkleStrength");

        // over how far the canopy is open: its look, from the game's chute, and its drag; the same for all guns, so it is not kept in the copies
        private static AnimationCurve scaleVertical, scaleHorizontal, wrinkles, dragShare;

        private GroundVehicle vehicle;
        private Rigidbody body;
        private Transform canopy, lines;
        private Material cloth;
        private Vector3 velocity, groundNormal = Vector3.up;
        private float age, lowered, landed, open, flutter, length, drag = GunSettings.ChuteDrag;
        private bool standing, groundKnown;
        private Action fly, show;

        private static int Solid => (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.ShipsMask;

        /// <summary>Canopy out, or lying behind the sled.</summary>
        public bool Open { get; private set; }

        /// <summary>Throws before anything is added if the game's chute is not as expected.</summary>
        internal static void Add(GroundVehicle vehicle, GameObject stockSystem, GunData data)
        {
            Parachute stock = stockSystem.GetComponentsInChildren<Parachute>(true).First();
            scaleVertical = (AnimationCurve)GunNames.ChuteVertical.GetValue(stock);
            scaleHorizontal = (AnimationCurve)GunNames.ChuteHorizontal.GetValue(stock);
            wrinkles = (AnimationCurve)GunNames.ChuteWrinkles.GetValue(stock);
            dragShare = AnimationCurve.Linear(0f, 0.1f, 1f, 1f);
            if (scaleVertical == null || scaleHorizontal == null || wrinkles == null) throw new InvalidOperationException("the game's chute has no curves");
            var stockCanopy = (GameObject)GunNames.ChuteCanopy.GetValue(stock);
            var stockLines = (GameObject)GunNames.ChuteLines.GetValue(stock);
            if (stockCanopy.transform.parent != stock.transform || stockLines.transform.parent != stock.transform || stockCanopy.GetComponent<Renderer>() == null)
                throw new InvalidOperationException("the game's chute is built in another way");

            GameObject go = Instantiate(stock.gameObject, vehicle.transform, false);
            go.name = ChuteName;
            go.transform.localPosition = GunData.V(data.chute);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            Parachute old = go.GetComponent<Parachute>();
            ((GameObject)GunNames.ChuteCanopy.GetValue(old)).name = CanopyName;
            ((GameObject)GunNames.ChuteLines.GetValue(old)).name = LinesName;
            DestroyImmediate(old);
            go.AddComponent<GunChute>();
            go.SetActive(true);
        }

        /// <summary>Canopy and lines are not part of the folded picture that is shown between the release and the arrival of the real unit.</summary>
        public static bool Owns(Transform t) => t.name == ChuteName;

        private void Awake()
        {
            vehicle = GetComponentInParent<GroundVehicle>(true);
            canopy = transform.Find(CanopyName);
            lines = transform.Find(LinesName);
            fly = Fly;
            show = Show;
            if (vehicle != null && canopy != null && lines != null) return;
            enabled = false;                        // no chute, and nothing in the log every step
            Log.Warn("gun_chute_incomplete", "canopy", canopy != null, "lines", lines != null);
        }

        private void FixedUpdate() => Guard.Run("gun_chute", fly);

        private void Update()
        {
            if (Open) Guard.Run("gun_chute_look", show);
        }

        private void Fly()
        {
            float dt = Time.fixedDeltaTime;
            age += dt;
            if (body == null) body = vehicle.rb;
            if (body == null || (!Open && body.isKinematic)) { Destroy(gameObject); return; }        // a gun that stood already when this player joined
            standing |= vehicle.NetworknetworkStationary;
            if (standing) lowered = Mathf.Min(1f, lowered + dt);
            if (!Open)
            {
                float speed = body.linearVelocity.magnitude;
                if (age > GunSettings.ChuteDelay && age < LongestWait && speed > SlowestOpening && speed < FastestOpening) Deploy();
                return;
            }

            Vector3 at = transform.position, line = canopy.position - at;
            length = line.magnitude;
            float tension = Mathf.Max(length - GunSettings.ChuteSlack, 0f) * GunSettings.ChuteSpring;
            Vector3 air = velocity - NetworkSceneSingleton<LevelInfo>.i.GetWind(transform.GlobalPosition());
            float wind = air.magnitude;
            flutter += wind * dt;
            float pull = drag * dragShare.Evaluate(open) * GameAssets.i.airDensityAltitude.Evaluate(at.GlobalY() * 0.001f);
            float folds = -wrinkles.Evaluate(open) / Mathf.Clamp(tension * 0.0005f, 0.5f, 2f);
            Vector3 force = Vector3.down * (GunSettings.ChuteMass * 9.81f) - line.normalized * tension - air * pull;
            if (landed == 0f)
            {
                open = Mathf.Clamp01(open + Mathf.Min(wind * 0.03f, 1f) * dt);
                body.AddForceAtPosition(line.normalized * Mathf.Min(tension, body.mass * 200f), at);
                body.angularDamping = 2f;
                canopy.LookAt(at, body.transform.forward);
            }
            velocity += force / GunSettings.ChuteMass * dt;
            canopy.position += velocity * dt;
            if (cloth == null) return;
            cloth.SetFloat(Displacement, flutter);
            cloth.SetFloat(Wrinkles, folds);
        }

        private void Deploy()
        {
            Open = true;
            velocity = body.linearVelocity;
            canopy.gameObject.SetActive(true);
            lines.gameObject.SetActive(true);
            canopy.SetParent(null);
            canopy.position = transform.position - velocity.normalized * 2f;
            if (!GameManager.IsHeadless) cloth = canopy.GetComponent<Renderer>().material;
        }

        /// <summary>The altimeter: over the sled while it falls and slides, at the sled when the gun has unfolded for half a second.</summary>
        private bool Low()
        {
            Vector3 eye = vehicle.transform.TransformPoint(0f, GunSettings.ChuteSensorHeight * (1f - lowered), 0f);
            return eye.GlobalY() < Lowest || Physics.Raycast(eye, Vector3.down, Lowest, Solid);
        }

        private void Show()
        {
            if (body == null) { Destroy(gameObject); return; }
            if (Low()) LayDown();
            float across = GunSettings.ChuteRadius * scaleHorizontal.Evaluate(open);
            canopy.localScale = new Vector3(across, across, GunSettings.ChuteRadius * scaleVertical.Evaluate(open));
            lines.localScale = new Vector3(across, across, length);
            lines.LookAt(canopy.position, body.transform.forward);
        }

        private void LayDown()
        {
            float dt = Time.deltaTime;
            landed += dt;
            if (landed > LiesFor) { Destroy(gameObject); return; }
            if (!groundKnown)
            {
                groundKnown = true;
                if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, 100f, Solid)) groundNormal = hit.normal;
            }
            open = Mathf.Lerp(open, 0f, 0.5f * dt);
            drag = Mathf.Lerp(drag, 0f, dt);
            Vector3 away = canopy.position - body.transform.position + NetworkSceneSingleton<LevelInfo>.i.GetWind(transform.GlobalPosition()).normalized;
            away.y = 0f;
            Vector3 flat = Vector3.Cross(groundNormal, away.normalized);
            if (flat != Vector3.zero) canopy.rotation = Quaternion.Slerp(canopy.rotation, Quaternion.LookRotation(flat), 0.5f * dt);
            canopy.position += (away.normalized - Vector3.up) * dt / (1f + landed);
        }

        private void OnDestroy()
        {
            if (canopy != null) Destroy(canopy.gameObject);
            if (cloth != null) Destroy(cloth);
        }
    }
}
