using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.UI.Credits
{
    /// <summary>Editable credits. Select the asset in ScriptableObjects/ and fill in the names.</summary>
    [CreateAssetMenu(menuName = "Sweep/Credits Data", fileName = "CreditsData")]
    public sealed class CreditsData : ScriptableObject
    {
        [Serializable]
        public sealed class Role
        {
            public string Title;
            public List<string> Names = new List<string>();
        }

        public List<Role> Roles = new List<Role>();

        public static List<Role> Defaults() => new List<Role>
        {
            new Role { Title = "GAME DEVELOPMENT", Names = { "[NAME]", "[NAME]", "[NAME]" } },
            new Role { Title = "PROGRAMMING", Names = { "[NAME]", "[NAME]" } },
            new Role { Title = "GAME DESIGN", Names = { "[NAME]", "[NAME]" } },
            new Role { Title = "UI / UX DESIGN", Names = { "[NAME]" } },
            new Role { Title = "WORLD DESIGN", Names = { "[NAME]", "[NAME]" } },
            new Role { Title = "AUDIO", Names = { "[NAME]" } },
            new Role { Title = "SPECIAL THANKS", Names = { "[NAME]", "[NAME]", "[NAME]" } },
        };

        void Reset() => Roles = Defaults();
    }
}
