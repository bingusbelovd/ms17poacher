using System;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The chute of a load seen from below: four slings go from the lugs of the roof to a point above it, and there the lines of the game's chute begin. A drawing and nothing else. The chute still pulls where LoadFactory.Frame has
    /// put it, at the height of the centre of mass; the game would also draw its lines from there, out of the bare roof.
    /// Sits on the chute itself, so it goes with it, and runs on every machine only while the chute is out: LoadChutePatch starts it, and nothing but the places of load, canopy and water is asked.
    /// So whoever sees the chute sees the slings; somebody who joins while it hangs gets neither, that is how the game does it.
    /// All places are the load's own, upwards from its roof.
    /// </summary>
    public sealed class ChuteSlings : MonoBehaviour
    {
        /// <summary>The height of the roof over the middle of a load, and its four lugs: the same on all three.</summary>
        internal const float Roof = 0.5f;
        internal static readonly Vector3 Lug = new Vector3(0.515f, 0.025f, 1.29f);
        // Height: from the roof to where the slings meet the lines, along the way to the canopy. Not lower than Lowest (the sine of 25 degrees) against the roof: then the slings stay clear of it and that point is outside the load
        // when the canopy trails behind. Nothing is drawn before the canopy is Near away: it comes out right behind the load,
        // and the load is still close under the aircraft
        private const float Height = 2f, Lowest = 0.4226f, Near = 5f, Over = 0.08f, Beside = 0.05f, FallSeconds = 0.7f, LooseSeconds = 0.4f, GoneSeconds = 1.2f;
        // Still: a load that sinks slower than this, m/s, has something under it: under a chute it sinks ten times as fast. Beneath: the canopy sinks beside it and draws the slings over the edge, sine of the angle
        private const float Still = 1f, Beneath = 0.35f;
        // the lower ends of the four straps in the mesh of the game's lines, across them, before it is made as wide as the canopy; and where its strap is in the texture
        private const float EndX = 0.1675f, EndY = 0.0397f, Half = 0.0235f, Hem = 0.12f, HemHalf = 0.022f, StrapFrom = 0.17f, StrapTo = 0.45f, StrapLow = 0.936f, StrapHigh = 0.989f;
        // two of the four straps end in an open buckle: there the sling runs on through it to the webbing, so far along the strap
        private const float Buckle = 0.14f;
        private static readonly Vector3 StrapWay = new Vector3(0.0547f, 0.0202f, 0.0404f);
        private const int Rows = 5;

        private readonly Vector3[] places = new Vector3[4 * Rows * 2], normals = new Vector3[4 * Rows * 2];
        private readonly Vector4[] tangents = new Vector4[4 * Rows * 2];
        private Parachute chute;
        private LoadGear gear;
        private Transform load, lines;
        private Renderer linesLook, look;
        private Mesh mesh;
        private Vector3 half;
        private Quaternion turn = Upright;
        private float slack, lying, loose, height, sink = 9f;
        private bool shown, taut, free;
        private Action step;

        /// <summary>From the patch on Parachute.DeployChute.</summary>
        internal void Out(Transform of, Vector3 size)
        {
            if (GameManager.IsHeadless || !TryGetComponent(out chute)) return;
            load = of;
            gear = of.GetComponent<LoadGear>();
            height = of.position.y;
            half = size / 2f;
            var stock = (GameObject)LoadNames.ChuteLines.GetValue(chute);
            lines = stock.transform;
            linesLook = stock.GetComponentInChildren<Renderer>(true);
            slack = (float)LoadNames.ChuteSlack.GetValue(chute);
            var straps = new GameObject("slings") { layer = stock.layer };
            straps.transform.SetParent(transform, false);
            straps.AddComponent<MeshFilter>().sharedMesh = mesh = Strap();
            look = straps.AddComponent<MeshRenderer>();
            look.sharedMaterial = linesLook.sharedMaterial;
            look.enabled = linesLook.enabled = false;
            step = Step;
            enabled = true;
        }

        /// <summary>The load opens its roof, or the canopy sinks beside it: the slings slip off the lugs, and the canopy takes them and the lines away.</summary>
        internal void LetGo() => free = true;

        private static Mesh Strap()
        {
            var uv = new Vector2[4 * Rows * 2];
            var corners = new int[4 * (Rows - 1) * 6];
            for (int i = 0, c = 0; i < 4 * Rows; i++)
            {
                uv[2 * i] = new Vector2(i % Rows % 2 == 1 ? StrapFrom : StrapTo, StrapLow);
                uv[2 * i + 1] = new Vector2(uv[2 * i].x, StrapHigh);
                if (i % Rows == 0) uv[2 * i].x = uv[2 * i + 1].x = Mathf.Lerp(StrapFrom, StrapTo, 0.1f);
                if (i % Rows == Rows - 1) { uv[2 * i].x = uv[2 * i + 1].x = Mathf.Lerp(StrapFrom, StrapTo, 0.9f); continue; }
                foreach (int k in new[] { 0, 1, 3, 0, 3, 2 }) corners[c++] = 2 * i + k;
            }
            var m = new Mesh { name = "slings", vertices = new Vector3[4 * Rows * 2], uv = uv, triangles = corners, bounds = new Bounds(new Vector3(0f, 1.5f, 0f), Vector3.one * 8f) };
            m.MarkDynamic();
            return m;
        }

        // after Parachute.Update, which has turned and stretched the lines for its own point
        private void LateUpdate() => Guard.Run("load_slings", step);

        private void Step()
        {
            if (chute == null || lines == null || load == null || loose >= GoneSeconds) { End(); return; }     // the chute goes by itself, or the canopy has it all
            float dt = Time.deltaTime;
            Vector3 canopy = load.InverseTransformPoint(chute.GetCanopyPosition()) - Vector3.up * Roof;
            float way = canopy.magnitude, wide = chute.GetCurrentRadius();
            shown |= way > Near;
            // it floats, or something is under it: seen by every machine, contact is known to the server only. In the game's slow motion a frame lasts far less than a thousandth of a second, when it stands still none at all
            if (dt > 0f) sink = Mathf.Lerp(sink, Mathf.Min(Mathf.Abs(load.position.y - height) / dt, 20f), 4f * dt);
            height = load.position.y;
            bool rests = sink < Still || gear.InWater();
            look.enabled = shown;
            if (!shown) { linesLook.enabled = false; return; }

            // when nothing pulls any more, what was up in the air comes down to the edge of the roof: the lines go slack, or the canopy sinks under the roof of a load that is down. They rise again only if the load falls once more
            taut |= way > slack;
            bool sags = canopy.y < 0f ? rests || lying > 0f : rests && lying > 0f;
            lying = Mathf.MoveTowards(lying, free || sags || taut && way < slack ? 1f : 0f, dt / FallSeconds);
            Vector3 at = Vector3.Lerp(Taut(canopy, way), new Vector3(Mathf.Clamp(canopy.x, -half.x - Beside, half.x + Beside), 0f, Mathf.Clamp(canopy.z, -half.z - Beside, half.z + Beside)), Mathf.SmoothStep(0f, 1f, lying));

            // no end of a strap in the roof. The game lets the canopy sink into a load that stands under it, and into the ground: no lines through the load then, and the slings stay as they are
            bool above = Mathf.Abs(canopy.x) < half.x + Beside && Mathf.Abs(canopy.z) < half.z + Beside;
            if (!above || canopy.y > at.y) turn = Aim(canopy - at);
            at.y = Mathf.Max(at.y, Over + (Mathf.Abs((turn * Vector3.right).y) * (EndX + Half) + Mathf.Abs((turn * Vector3.up).y) * EndY) * wide);
            free |= lying >= 1f && -canopy.y > Beneath * (canopy - at).magnitude;
            if (free)
            {
                loose += dt;
                at = Vector3.Lerp(at, canopy, 0.9f * Mathf.SmoothStep(0f, 1f, (loose - LooseSeconds) / (GoneSeconds - LooseSeconds)));
            }
            linesLook.enabled = !above || canopy.y > at.y;
            if (linesLook.enabled) turn = Aim(canopy - at);
            Vector3 across = turn * Vector3.right * wide, along = turn * Vector3.up * wide;
            Vector3 roof = Vector3.up * Roof;
            lines.SetPositionAndRotation(load.TransformPoint(at + roof), load.rotation * turn);
            lines.localScale = new Vector3(wide, wide, (canopy - at).magnitude);

            float slip = Mathf.Clamp01(loose / LooseSeconds);
            if (slip >= 1f) { look.enabled = false; return; }
            look.transform.SetPositionAndRotation(load.position, load.rotation);
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? 1f : -1f, y = i < 2 ? 1f : -1f;
                Vector3 top = roof + at + across * (x * EndX) + along * (y * EndY);
                // seen from the lines the load's right is on the left; so no sling crosses another one
                Vector3 end = Vector3.Lerp(roof + new Vector3(-x * Lug.x, Lug.y, y * Lug.z), top, slip), down = end - top;
                float length = Mathf.Max(down.magnitude, 0.001f);
                down /= length;
                // broad across the load where it meets the strap, and along it at the lug: a quarter of a turn, else it would be a thread for somebody beside the load. The turn goes out of it as it comes down
                Vector3 broad = Vector3.ProjectOnPlane(across, down).normalized, low = Vector3.ProjectOnPlane(Vector3.forward * (-x * y), down).normalized;
                float full = Half * wide, hem = Mathf.Clamp01(1f - Hem / length);
                Vector3 inner = x * y > 0f ? Vector3.zero : Buckle * (across * (x * StrapWay.x) + along * (y * StrapWay.y) + (canopy - at) * StrapWay.z);
                for (int r = 0; r < Rows; r++)
                {
                    float t = r <= 1 ? 0f : r == 2 ? hem / 2f : r == 3 ? hem : 1f;
                    Vector3 side = Vector3.Slerp(broad, low, t * (1f - lying)).normalized, face = Vector3.Cross(side, down);
                    if (Vector3.Dot(face, along) * y < 0f) face = -face;
                    Vector3 middle = Vector3.Lerp(top, end, t) + (r == 0 ? inner : Vector3.zero), edge = r <= 1 ? across * Half : side * (r == Rows - 1 ? Mathf.Min(full, HemHalf) : full);
                    // no edge in the roof
                    float room = Mathf.Max(middle.y - Roof - 0.01f, 0f), deep = Mathf.Abs(edge.y);
                    if (r > 1 && deep > room) edge *= room / deep;
                    int v = (i * Rows + r) * 2;
                    places[v] = middle - edge;
                    places[v + 1] = middle + edge;
                    normals[v] = normals[v + 1] = face;
                    tangents[v] = tangents[v + 1] = new Vector4(down.x, down.y, down.z, 1f);
                }
            }
            mesh.SetVertices(places);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
        }

        /// <summary>Where the slings meet when they carry the load.</summary>
        internal static Vector3 Taut(Vector3 canopy, float way)
        {
            Vector3 to = canopy / way;
            if (to.y < Lowest)
            {
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                to = (flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.back) * Mathf.Sqrt(1f - Lowest * Lowest) + Vector3.up * Lowest;
            }
            return to * Mathf.Min(Height, 0.45f * way);
        }

        /// <summary>Along the lines is up, their upper side to the bow.</summary>
        private static readonly Quaternion Upright = new Quaternion(0f, 0.70710678f, 0.70710678f, 0f);

        /// <summary>
        /// The lines as they hang straight over the load, tilted to the canopy by the shortest way: tent and lines lean over together, without a twist, so no sling crosses another one wherever the canopy goes.
        /// The game turns them with their upper side to the bow. That is the same over the load, but behind it they tip over by half a turn as soon as the canopy is lower than their begin, and the slings are tied to their lugs.
        /// </summary>
        internal static Quaternion Aim(Vector3 to) => to.sqrMagnitude < 1e-6f ? Upright : Quaternion.LookRotation(to, Quaternion.FromToRotation(Vector3.up, to) * Vector3.forward);

        private void End()
        {
            enabled = false;
            if (linesLook != null) linesLook.enabled = false;
            if (look != null) Destroy(look.gameObject);
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
