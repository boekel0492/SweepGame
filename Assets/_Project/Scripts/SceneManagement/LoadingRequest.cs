using System;
using System.Collections.Generic;

namespace Sweep.SceneManagement
{
    /// <summary>
    /// Describes a load that goes through the reusable loading screen
    /// (joining a server, loading a map, returning to the menu).
    /// </summary>
    public sealed class LoadingRequest
    {
        public string TargetScene;
        /// <summary>Small orange caption, e.g. "JOINING SERVER".</summary>
        public string Caption = "LOADING";
        /// <summary>Big title, e.g. the server or map name.</summary>
        public string Title = "";
        /// <summary>Line under the title, e.g. "Map_01".</summary>
        public string Subtitle = "";
        /// <summary>Optional tips shown while loading. Empty = default tips.</summary>
        public IReadOnlyList<string> Tips;
        /// <summary>
        /// Optional: keeps the loading screen up after the scene is active until this returns true
        /// (world built, player spawned), then fades into gameplay.
        /// </summary>
        public Func<bool> ReadyCheck;
        /// <summary>Longest time to wait for <see cref="ReadyCheck"/>, in seconds.</summary>
        public float ReadyTimeout = 60f;

        public LoadingRequest(string targetScene)
        {
            TargetScene = targetScene;
        }
    }
}
