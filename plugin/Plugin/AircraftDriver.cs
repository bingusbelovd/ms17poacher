using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using MS17Poacher.Runtime;

namespace MS17Poacher
{
    /// <summary>
    /// One per aircraft of this mod. Plugin.OnBundleReady adds it to the prefab in the loaded bundle, so Unity also keeps a copy on
    /// that asset: the scene check in Awake skips it. Put per-aircraft behaviour here or in components it creates.
    /// At spawn the game un-parents every jointed part (AeroPart.CreateRB), so after Initialize use <see cref="All{T}"/>, not
    /// GetComponentsInChildren.
    /// </summary>
    public sealed class AircraftDriver : MonoBehaviour
    {
        private static readonly List<AircraftDriver> LiveList = new List<AircraftDriver>();
        public static IReadOnlyList<AircraftDriver> Live => LiveList;

        public Aircraft Aircraft { get; private set; }
        public AirframeSettings Settings { get; private set; }
        /// <summary>Hangar preview or encyclopedia: show it, but no sound, weapons or game logic.</summary>
        public bool IsDisplayCopy => Aircraft == null || !Aircraft.networked || GameManager.gameState == GameState.Encyclopedia;
        public bool IsLocalPlayer => GameManager.GetLocalAircraft(out Aircraft local) && local == Aircraft;

        /// <summary>The yellow clamps in the gap; null on an aircraft without them.</summary>
        public LaneClamps Clamps { get; private set; }

        private Dictionary<string, Transform> sockets;

        private void Awake()
        {
            if (!gameObject.scene.IsValid()) return;
            Aircraft = GetComponent<Aircraft>();
            Settings = GetComponent<AirframeSettings>();
            if (Settings == null) Settings = gameObject.AddComponent<AirframeSettings>();
            // found while the parts are still children of the aircraft
            sockets = GetComponentsInChildren<Socket>(true).GroupBy(s => string.IsNullOrEmpty(s.id) ? s.name : s.id).ToDictionary(g => g.Key, g => g.First().transform);
            Guard.Run("clamps", () => Clamps = LaneClamps.Create(GetComponent<Runtime.LaneClamps>()));
            LiveList.Add(this);
            if (Aircraft != null) Aircraft.onInitialize += OnInitialize;
            // Aircraft.OnStartClient returns before onInitialize in the encyclopedia
            if (GameManager.gameState == GameState.Encyclopedia) StartCoroutine(Airframe.DisplayCopy(this));
        }

        private void OnInitialize() => Guard.Run("initialize", () =>
        {
            if (IsDisplayCopy) return;
            Unmanned.WatchRoot(this);
            Log.Event("spawn", "unit", Aircraft.persistentID.Id, "key", Aircraft.definition.jsonKey, "player", Aircraft.Player != null);
        });

        private const float RunAfterRelease = 1.5f;
        private bool held, everHeld;
        private float forwardAt = -1f;

        private void Update()
        {
            if (Clamps == null) return;
            Guard.Run("clamps_follow", FollowLoad);
            if (Clamps.Moving) Guard.Run("clamps_move", () => Clamps.Tick(Time.deltaTime));
        }

        /// <summary>
        /// The clamps hold the Spring Gun, let go when it leaves and then run to the bow. Without a gun they stand there with their arms up from the start: only there do they clear the boxes, their hangers and
        /// the way of the missiles. Every machine sees for itself whether the gun still hangs.
        /// </summary>
        private void FollowLoad()
        {
            bool hangs = SpringGun.HangsOn(Aircraft);
            if (hangs != held)
            {
                held = hangs;
                forwardAt = -1f;
                // no show at the spawn and in the hangar's preview; a new load at a rearming point is taken in front of the player's eyes
                if (hangs) Clamps.Set(ClampState.Closed, !everHeld || IsDisplayCopy);
                else if (IsDisplayCopy || CargoBay.AnyHangs(Aircraft) || Loads.HangsOn(Aircraft)) Clamps.Set(ClampState.Forward, true);       // boxes in place of the gun: a run to the bow would go through them
                else
                {
                    Clamps.Set(ClampState.Open);
                    forwardAt = Time.time + RunAfterRelease;
                }
                everHeld |= hangs;
            }
            if (forwardAt < 0f || Time.time < forwardAt) return;
            forwardAt = -1f;
            Clamps.Set(ClampState.Forward);
        }

        private void OnDestroy()
        {
            LiveList.Remove(this);
            if (Aircraft != null) Aircraft.onInitialize -= OnInitialize;
        }

        /// <summary>A Socket's transform by id, or null.</summary>
        public Transform Socket(string id) => sockets != null && sockets.TryGetValue(id, out Transform t) ? t : null;

        /// <summary>Components on the aircraft and on all its parts, attached or not.</summary>
        public List<T> All<T>()
        {
            var found = new HashSet<T>(GetComponentsInChildren<T>(true));
            if (Aircraft != null && Aircraft.partLookup != null)
                foreach (UnitPart p in Aircraft.partLookup)
                    if (p != null) found.UnionWith(p.GetComponentsInChildren<T>(true));
            return found.ToList();
        }
    }
}
