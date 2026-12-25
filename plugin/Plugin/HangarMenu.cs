using System;
using System.Collections.Generic;
using HarmonyLib;

namespace MS17Poacher
{
    /// <summary>
    /// Which skin the loadout page shows when it opens for a Poacher: the one the player picked in this mission, else the first of his side, the standard skin. The game alone picks one at random until it has
    /// saved something, and then remembers a place in the list instead of a skin: after a change of sides that place is another skin, and behind the end of a shorter list it is the last one.
    /// So a prize skin, which stands last, could come up without anybody having picked it. AI aircraft never draw one either: that is in the data (aircraft's JSON, "onlyByChoice").
    /// </summary>
    internal static class HangarMenu
    {
        private static LiveryKey? picked;

        /// <summary>Place in the list for what the player picked last; 0 when he picked nothing or the list does not have it.</summary>
        internal static int Place(List<(LiveryKey key, string label)> list, LiveryKey? pick) => pick.HasValue ? Math.Max(0, list.FindIndex(o => o.key.Equals(pick.Value))) : 0;

        [HarmonyPatch(typeof(LoadoutSelector), nameof(LoadoutSelector.LoadDefaults))]
        private static class FirstChoice
        {
            private static void Prefix(Aircraft ___aircraft, List<(LiveryKey key, string label)> ___liveryOptions) => Guard.Run("first_skin", () =>
            {
                if (Airframe.DriverOf(___aircraft) == null) return;
                AircraftDefinition definition = ___aircraft.definition;
                if (!GameManager.aircraftCustomization.TryGetValue(definition, out AircraftCustomization saved))
                {
                    picked = null;                          // the game forgets its own list with every mission
                    AircraftParameters p = definition.aircraftParameters;
                    GameManager.aircraftCustomization[definition] = saved = new AircraftCustomization(p.DefaultPlayerLoadout, p.DefaultFuelLevel, 0);
                }
                saved.livery = Place(___liveryOptions, picked);
            });
        }

        /// <summary>The list on the page calls this when the player picks an entry; nothing else in the game does.</summary>
        [HarmonyPatch(typeof(LoadoutSelector), nameof(LoadoutSelector.SelectLivery))]
        private static class Picked
        {
            private static void Postfix(LoadoutSelector __instance, Aircraft ___aircraft) => Guard.Run("skin_picked", () =>
            {
                if (Airframe.DriverOf(___aircraft) != null) picked = __instance.CurrentLivery;
            });
        }
    }
}
