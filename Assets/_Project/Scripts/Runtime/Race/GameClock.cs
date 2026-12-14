using System;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>
    /// The race clock: game time that stands still while a replay of the race in progress is
    /// being watched. Watching a replay keeps Unity's clock running (so rain and spray move), so
    /// race and session timing read this instead of <see cref="Time.time"/>.
    /// </summary>
    public static class GameClock
    {
        private static float _stoppedTotal;
        private static float _stoppedAt = -1f;

        /// <summary>Time source; tests set their own. Defaults to <see cref="Time.time"/>.</summary>
        public static Func<float> Source { get; set; }

        private static float Raw => Source != null ? Source() : Time.time;

        /// <summary>Seconds of game time, not counting time spent stopped.</summary>
        public static float Now => (_stoppedAt >= 0f ? _stoppedAt : Raw) - _stoppedTotal;

        public static bool Stopped => _stoppedAt >= 0f;

        /// <summary>Stops the clock (watching a replay mid-race). Calling it again while stopped does nothing.</summary>
        public static void Stop()
        {
            if (_stoppedAt < 0f) _stoppedAt = Raw;
        }

        /// <summary>Starts the clock again from where it stopped.</summary>
        public static void Resume()
        {
            if (_stoppedAt < 0f) return;
            _stoppedTotal += Raw - _stoppedAt;
            _stoppedAt = -1f;
        }

        /// <summary>Back to plain game time (tests; a fresh start).</summary>
        public static void Reset()
        {
            _stoppedTotal = 0f;
            _stoppedAt = -1f;
            Source = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad() => Reset();
    }
}
