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

        public LoadingRequest(string targetScene)
        {
            TargetScene = targetScene;
        }
    }
}
