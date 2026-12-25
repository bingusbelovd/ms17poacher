using System;
using System.Collections.Generic;

namespace MS17Poacher
{
    /// <summary>
    /// Shells in flight of all Spring Guns on the server, so that two guns of one side do not spend two shells on one truck. An entry goes when its shell is down, also after the
    /// gun that fired it is gone.
    /// </summary>
    internal sealed class ShellBook
    {
        private struct Entry { public object Side, Gun, Target; public Func<bool> Down; }

        public static readonly ShellBook Server = new ShellBook();

        private readonly List<Entry> entries = new List<Entry>();

        public void Add(object side, object gun, object target, Func<bool> down) => entries.Add(new Entry { Side = side, Gun = gun, Target = target, Down = down });
        public void Sweep() => entries.RemoveAll(e => e.Down());
        public void Clear() => entries.Clear();

        public int At(object side, object target)
        {
            int n = 0;
            foreach (Entry e in entries) if (ReferenceEquals(e.Side, side) && ReferenceEquals(e.Target, target)) n++;
            return n;
        }

        public int From(object gun)
        {
            int n = 0;
            foreach (Entry e in entries) if (ReferenceEquals(e.Gun, gun)) n++;
            return n;
        }
    }
}
