using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// What everybody sees of a gun, on host and clients, from values the game already sends: rounds that disappear one by one, the lid that flies off with the chute, the dust of a shot, and the broken
    /// sled after a hard landing. Off on a server without graphics.
    /// </summary>
    public sealed class GunLook : MonoBehaviour
    {
        private const float LidSeconds = 3f, WreckSeconds = 60f;
        private static int dust = -1;

        private GroundVehicle vehicle;
        private GunChute chute;
        private Transform lid;
        private Renderer[] rounds;
        private Action step;
        private int shown = -1;
        private bool stood, over, lidGone;
        private float diedAt = -1f, lidUntil, dustUntil, nextPuff;
        private Vector3 lidVelocity;

        private void Start()
        {
            if (GameManager.IsHeadless) { enabled = false; return; }
            Guard.Run("gun_look_start", Begin);
            if (step == null) enabled = false;
        }

        private void Begin()
        {
            vehicle = GetComponent<GroundVehicle>();
            chute = GetComponentInChildren<GunChute>(true);
            Dictionary<string, Transform> names = GunModel.ByName(transform);
            rounds = Array.ConvertAll(GunFactory.Data.rounds, r => GunModel.Look(names, r));
            Renderer lidLook = GunModel.Look(names, GunFactory.Data.lid);
            lid = lidLook != null ? lidLook.transform : null;
            stood = vehicle.NetworknetworkStationary;
            over = vehicle.disabled || GameManager.gameState == GameState.Editor;      // joined while it burns, or deleted in the mission editor: nothing to show
            if (stood && lid != null) lid.gameObject.SetActive(false);
            lidGone = stood || lid == null;

            // the same frame for flash and smoke as on the howitzer (SetGlobalParticles): they stay in place when the world's origin moves
            foreach (ParticleSystem s in GunModel.ByName(transform)[GunFactory.Data.cradle].GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = s.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
                main.customSimulationSpace = Datum.origin;
            }
            // The number of rounds is sent with every shot. Somebody who joins later has to ask.
            if (stood && !NetworkManagerNuclearOption.i.Server.Active && GameManager.gameState != GameState.Encyclopedia) Ask().Forget();
            step = Step;
        }

        private async UniTaskVoid Ask()
        {
            try
            {
                await RoundsQueue.Turn(destroyCancellationToken);
                if (vehicle.weaponStations.Count > 0) await vehicle.CmdAskAmmo();
                shown = -1;
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Log.Warn("gun_rounds_unknown", "reason", e.Message); }
        }

        private void Update() => Guard.Run("gun_look", step);

        private void Step()
        {
            stood |= vehicle.NetworknetworkStationary;
            Lid();
            Rounds();
            Dust();
            if (vehicle.disabled && !over) Broken();
        }

        private void Rounds()
        {
            if (vehicle.weaponStations.Count == 0) return;
            int left = vehicle.weaponStations[0].Ammo;
            if (left == shown) return;
            if (shown >= 0 && left == shown - 1) dustUntil = Time.time + GunSettings.DustSeconds;
            shown = left;
            int gone = GunSettings.Rounds - left;
            for (int i = 0; i < rounds.Length; i++)
                if (rounds[i] != null) rounds[i].gameObject.SetActive(i >= gone);
        }

        /// <summary>The lid is thrown up and back when the chute opens, or when the sled stands without one.</summary>
        private void Lid()
        {
            if (lidGone) return;
            if (lidUntil == 0f)
            {
                if (!(chute != null && chute.Open) && !stood) return;
                lidUntil = Time.time + LidSeconds;
                lidVelocity = (vehicle.rb != null ? vehicle.rb.linearVelocity * 0.6f : Vector3.zero) + transform.up * 4f;
                lid.SetParent(Datum.origin, true);
            }
            lidVelocity += Physics.gravity * Time.deltaTime;
            lid.position += lidVelocity * Time.deltaTime;
            lid.Rotate(400f * Time.deltaTime, 90f * Time.deltaTime, 0f, Space.Self);
            if (Time.time < lidUntil && lid.position.y - Datum.originPosition.y > GunView.GroundUnder(lid.position - Datum.originPosition)) return;
            lidGone = true;
            Destroy(lid.gameObject);
            lid = null;
        }

        /// <summary>A column for about 20 s: the sign that lets the other side find the gun.</summary>
        private void Dust()
        {
            if (Time.time >= dustUntil || Time.time < nextPuff) return;
            nextPuff = Time.time + GunSettings.DustSeconds / GunSettings.DustPuffs;
            ParticleEffectManager effects = SceneSingleton<ParticleEffectManager>.i;
            if (effects == null) return;
            if (dust < 0) dust = effects.GetSystemID("ContactDust");
            effects.EmitParticles(dust, 1, transform.GlobalPosition(), Vector3.up * GunSettings.DustRise, 3f, GunSettings.DustLife, 0.2f, GunSettings.DustSize, 0.5f, 1.5f, 0.5f, 0.3f);
        }

        /// <summary>
        /// A load that died before it ever stood tumbles on as the server moves it. When it lies still, or just before the game takes it away, the broken pieces take its place for a minute:
        /// a picture on this machine only, without colliders, so it blocks no runway.
        /// </summary>
        private void Broken()
        {
            if (diedAt < 0f) diedAt = Time.time;
            bool still = vehicle.rb == null || vehicle.rb.linearVelocity.sqrMagnitude < 4f;
            if (stood || transform.position.y < Datum.LocalSeaY) { over = true; return; }
            if (!(still && Time.time - diedAt > 0.5f) && Time.time - diedAt < 4.8f) return;
            over = true;
            if (GunFactory.Data.broken.Length == 0) return;
            Vector3 at = transform.position, ahead = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (!Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 20f, (int)PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore) || ahead.sqrMagnitude < 0.01f) return;
            var wreck = new GameObject("springgun broken");
            wreck.transform.SetParent(Datum.origin, false);
            wreck.transform.SetPositionAndRotation(hit.point, Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.LookRotation(ahead));
            GunModel.BuildBroken(wreck.transform, GunFactory.Data);
            Destroy(wreck, WreckSeconds);
            foreach (MeshRenderer r in transform.Find("model").GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
        }

        private void OnDestroy()
        {
            if (lid != null) Destroy(lid.gameObject);
        }
    }
}
