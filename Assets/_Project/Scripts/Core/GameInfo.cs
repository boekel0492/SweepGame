using UnityEngine;

namespace Sweep.Core
{
    /// <summary>Game identity used in UI text. Change the studio name here only.</summary>
    public static class GameInfo
    {
        public const string GameName = "Sweep";
        public const string Studio = "Reusila Entertainment";
        public const string Stage = "pre-alpha";

        public static string VersionLabel => $"v{Application.version} · {Stage}";
        public static string DevelopedBy => $"Developed by {Studio}";
    }
}
