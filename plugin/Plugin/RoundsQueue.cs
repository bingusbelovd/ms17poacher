using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace MS17Poacher
{
    /// <summary>
    /// The number of rounds is sent with every shot. Somebody who joins later has to ask, or he sees rounds that are gone. The server answers five such questions a second and player, for all units together, and punishes more:
    /// all Spring Guns and DDUs of one machine take turns.
    /// </summary>
    internal static class RoundsQueue
    {
        private static float next;

        /// <summary>Waits for the next free turn, a second from now at the earliest.</summary>
        public static UniTask Turn(CancellationToken cancel)
        {
            next = Mathf.Max(next + 0.3f, Time.unscaledTime + 1f);
            return UniTask.Delay(TimeSpan.FromSeconds(next - Time.unscaledTime), ignoreTimeScale: true, cancellationToken: cancel);
        }
    }
}
