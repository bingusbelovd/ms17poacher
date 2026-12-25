using UnityEngine;

// Component classes used on prefabs. Once a bundle was built with one, its class name, namespace and field names are part of the
// bundle: renaming them loses the values. One file per component is not needed, unlike in a Unity project's own scripts.
// Fields: numbers, strings, enums, vectors, colours, curves, references to Unity objects, and arrays or lists of these. A field of a
// [Serializable] class or struct defined here works in the editor and stays empty in game (build_plugin.ps1 refuses it): use parallel
// arrays or a JSON TextAsset.
namespace MS17Poacher.Runtime
{
    /// <summary>On the kit's probe prefab: shows that scripts of this DLL bind in game.</summary>
    public class ProbeMarker : MonoBehaviour
    {
        public int magic;
        public string note;
    }

    /// <summary>A named place on the model (muzzle, light, nozzle exit). It is a child of a part, so it leaves with that part.</summary>
    public class Socket : MonoBehaviour
    {
        public string id;
    }

    /// <summary>The clamps on the rails of the gap, as they stand in the prefab: at the bow, arms up. Plugin\LaneClamps.cs moves them.</summary>
    public class LaneClamps : MonoBehaviour
    {
        public Transform[] carriages, arms, struts;
        [Tooltip("m along the rail from the prefab's place back to the load, one per carriage.")]
        public float[] closedBack;
        [Tooltip("Points of the rail from stern to bow. Each is a child of the part that carries the rail ahead of it.")]
        public Transform[] railRight, railLeft;
    }

    /// <summary>On the Spring Gun's model prefab: its coats. Clean while it hangs and falls, soiled once it has touched the ground. Plugin\GunDress.cs changes them.</summary>
    public class SpringGunPaint : MonoBehaviour
    {
        public Material boscaliClean, boscaliSoiled, primevaClean, primevaSoiled;
        [Tooltip("For the HUD and the hangar's list; without it the gun shows the picture of the game's cargo hold.")]
        public Sprite icon;
    }

    /// <summary>
    /// On the aircraft prefab's root: liveries that bring their own metal and smoothness map or their own normal map (visuals.liveries, "metallic" and "normal"). One entry per such livery. Names and not
    /// references, because a referenced texture would be loaded with the prefab, whether anybody wears the livery or not. Plugin\SkinMemory.cs loads them.
    /// </summary>
    public class LiverySurfaces : MonoBehaviour
    {
        [Tooltip("Asset name of the LiveryData.")]
        public string[] livery;
        [Tooltip("File names without extension in the bundle; empty = the aircraft's own map.")]
        public string[] metallic, normal;
    }

    /// <summary>
    /// On the aircraft prefab's root: fixes for problems that many-part aircraft have in this game (Plugin\Airframe.cs explains
    /// each). An aircraft of the mod without this component gets the defaults below.
    /// </summary>
    public class AirframeSettings : MonoBehaviour
    {
        [Tooltip("Physics solver iterations of every part body. The game's 6 let long joint chains stretch; a part more than 0.5 m from its place is torn off whatever its joint strength.")]
        public int solverIterations = 32;
        public int solverVelocityIterations = 8;
        [Tooltip("Removes the one-step g spike when the floating origin shifts.")]
        public bool smoothOriginShift = true;
        [Tooltip("Parts of this aircraft never collide with each other. Needed when neighbouring convex colliders overlap.")]
        public bool ignoreOwnCollisions = true;
        [Tooltip("Holds the encyclopedia's display copy still and undamaged.")]
        public bool protectDisplayCopy = true;
        [Tooltip("Nobody on board: no g damage, no blackout, no hurt flash, and 'eject' recovers or destroys the aircraft (Unmanned.cs).")]
        public bool unmanned;
        [Tooltip("Unmanned only: a root part at 0 hit points ends the aircraft like a hit on its flight computer, and whoever shot it down gets the kill. The game alone lets such a root leak and fly on: it has no joint that could break.")]
        public bool endWithRoot = true;
        [Tooltip("Prefab of the game with a Shockwave, used when an unmanned aircraft destroys itself.")]
        public string selfDestructEffect = "explosion_1000kg";
        public float selfDestructYield = 0.0008f;
    }

    /// <summary>Beside the game's Gun in the RG-155's prefab: says "this is our gun" and holds what the server does to its shells. Plugin\Airburst.cs reads it.</summary>
    public class AirburstGun : MonoBehaviour
    {
        [Tooltip("s; the server lets another player's gun fire this often on average. The gun itself needs 5 s.")]
        public float minInterval = 4.5f;
        [Tooltip("s that a shot may come too soon: commands arrive unevenly, and after a stall of the server two come at once.")]
        public float slack = 5f;
        [Tooltip("Aiming error against ground targets (aircraft: the stock shell's 80 m), g limit and turn rate of the guided shell.")]
        public float cep = 20f, gLimit = 4f, turnRate = 90f;
        [Tooltip("m above the ground from which an aircraft counts as an air target.")]
        public float airTargetHeight = 5f;
        [Tooltip("m the shell must still have to its closest approach, or the airburst stays off: the game's fuze also fires on a target behind the shell.")]
        public float fuzeArmDistance = 100f;
        [System.NonSerialized] public float nextServerShot = -100f;
    }
}
