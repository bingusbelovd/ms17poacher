using System;
using System.Collections.Generic;
using System.Linq;

namespace MS17Poacher
{
    /// <summary>One box of the cargo bay as the firing order sees it. Places count from the bow.</summary>
    internal struct BayPlace
    {
        public int Loaded;
        /// <summary>Number of the weapon station its missiles belong to; all boxes with the same missile share one.</summary>
        public int Station;
        /// <summary>This missile is meant for the target the pilot has marked.</summary>
        public bool Suits;
    }

    internal enum BayStep { Stay, Move, Hint }

    /// <summary>
    /// Front first: when a box has fired its last round, which one is next. Only rules, nothing of the game, so the offline tests can run them. The rules only ever lead further back: a pilot who picks a rear
    /// box by hand is not thrown forward again.
    /// </summary>
    internal static class BayOrder
    {
        /// <summary>After the last round of box <paramref name="emptied"/>. Move: select <paramref name="next"/>. Hint: none behind suits the target, <paramref name="next"/> is the first one that is still loaded.</summary>
        public static BayStep AfterEmpty(IReadOnlyList<BayPlace> places, int emptied, out int next)
        {
            int loaded = -1;
            bool goesOn = false;
            for (next = emptied + 1; next < places.Count; next++)
            {
                if (places[next].Loaded <= 0) continue;
                if (loaded < 0) loaded = next;
                goesOn |= places[next].Station == places[emptied].Station;
                if (!places[next].Suits) continue;
                return places[next].Station == places[emptied].Station ? BayStep.Stay : BayStep.Move;     // the same missile simply goes on
            }
            next = loaded;
            return loaded < 0 || goesOn ? BayStep.Stay : BayStep.Hint;       // the next press fires the same missile from further back: nothing to say
        }

        /// <summary>The targets for the next salvo: first those the last one owed a missile when its box ran empty, then the others. Targets that are no longer marked are owed nothing.</summary>
        public static List<T> OwedFirst<T>(IReadOnlyList<T> targets, ICollection<T> owed)
        {
            var list = new List<T>(targets.Count);
            foreach (T t in targets) if (owed.Contains(t)) list.Add(t);
            foreach (T t in targets) if (!owed.Contains(t)) list.Add(t);
            return list;
        }

        /// <summary>Inside a station the game fires the lowest number first; distance counts for less than 1. Box 0 is the one at the bow.</summary>
        public static int Priority(int place, int inBox) => Step * (place + 1) + inBox;
        public static int PlaceOf(int priority) => priority / Step - 1;
        public static int InBoxOf(int priority) => priority % Step;
        public const int Step = 100;

        /// <summary>
        /// The turn of every round in its box: by the number the data file gives it, then the foremost, then the order in the model. No two rounds get the same turn, even if the file gives them the same number:
        /// the game's sort settles a tie by chance, and then the server would fire another round than the one that vanishes on the pilot's screen.
        /// </summary>
        public static int[] Turns(IReadOnlyList<int> numbers, IReadOnlyList<float> forward)
        {
            var turns = new int[numbers.Count];
            int turn = 0;
            foreach (int round in Enumerable.Range(0, numbers.Count).OrderBy(i => numbers[i]).ThenByDescending(i => forward[i])) turns[round] = turn++;
            return turns;
        }

        /// <summary>
        /// Length of a round's rail in its place, m. A mount gives it as if the box hung at the bow; from further back the round has to travel the distance between the two places as well before it is past the bow.
        /// Always worked out from the mount's own value, never from the round's, so it cannot grow when a load is hung again. <paramref name="places"/> = how far forward each place is.
        /// </summary>
        public static float Rail(float atTheBow, IReadOnlyList<float> places, int place) => (float)Math.Round(atTheBow + places.Max() - places[place], 3);

        /// <summary>A load saved when the aircraft had no bay: one entry for every set that is not a place of the bay. Returns it with empty places put in; null when it is anything else.</summary>
        public static List<T> WithPlaces<T>(IReadOnlyList<T> load, IReadOnlyList<bool> isPlace, T empty)
        {
            int places = isPlace.Count(p => p), next = 0;
            return places == 0 || load.Count != isPlace.Count - places ? null : isPlace.Select(p => p ? empty : load[next++]).ToList();
        }
    }

    /// <summary>
    /// The salvos at several targets that are under way. The game walks through the list of targets it is given, one launch each, and goes on with the station it began with; with the same missile in front of and
    /// behind another box it would jump over the one between. It gets a list of ours, so that a salvo ends where a box ends and the next one can begin with the targets that got nothing.
    /// </summary>
    internal sealed class BaySalvos<TStation, TTarget> where TTarget : class
    {
        private readonly Dictionary<TStation, List<TTarget>> running = new Dictionary<TStation, List<TTarget>>();
        private readonly List<TTarget> owed = new List<TTarget>();

        public bool Running => running.Count > 0;

        /// <summary>The targets in the order the next salvo takes them.</summary>
        public List<TTarget> Order(IReadOnlyList<TTarget> targets) => BayOrder.OwedFirst(targets, owed);

        public List<TTarget> Begin(TStation station, IReadOnlyList<TTarget> targets)
        {
            List<TTarget> list = Order(targets);
            owed.Clear();
            owed.AddRange(list);
            return running[station] = list;
        }

        public void Launched(TTarget target) => owed.Remove(target);

        /// <summary>The game finds an empty list at its next step and ends the salvo.</summary>
        public void Stop(TStation station)
        {
            if (running.TryGetValue(station, out List<TTarget> list)) list.Clear();
        }

        /// <summary>Every frame. The game's own list is the one the pilot changes, so there a target he unmarks gets no missile any more; the same has to be true here.</summary>
        public void Follow(ICollection<TTarget> marked, Func<TStation, bool> underWay)
        {
            foreach (TStation done in running.Keys.Where(s => !underWay(s)).ToList()) running.Remove(done);
            foreach (List<TTarget> list in running.Values)
            {
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null && !marked.Contains(list[i])) list[i] = null;       // not taken out: the game counts through the list
                if (list.All(t => t == null)) list.Clear();
            }
        }

        /// <summary>The bay has been loaded anew: what was under way ends.</summary>
        public void Forget()
        {
            foreach (List<TTarget> list in running.Values) list.Clear();
            running.Clear();
            owed.Clear();
        }
    }
}
