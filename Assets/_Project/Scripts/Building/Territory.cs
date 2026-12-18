using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Building
{
    /// <summary>
    /// Building rights. A claim is a circle around a territory core; inside it only authorised players may build.
    /// Claims are registered by the territory core deployable (phase 6). Without any claim everyone may build.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class Territory
    {
        public interface IClaim
        {
            Vector3 Center { get; }
            float Radius { get; }
            bool IsAuthorized(ulong steamId);
        }

        private static readonly List<IClaim> claims = new List<IClaim>();

        public static IReadOnlyList<IClaim> Claims => claims;

        public static void Register(IClaim claim)
        {
            if (claim != null && !claims.Contains(claim))
            {
                claims.Add(claim);
            }
        }

        public static void Unregister(IClaim claim)
        {
            claims.Remove(claim);
        }

        public static IClaim ClaimAt(Vector3 position)
        {
            foreach (IClaim claim in claims)
            {
                Vector3 offset = position - claim.Center;
                offset.y = 0f;
                if (offset.sqrMagnitude <= claim.Radius * claim.Radius)
                {
                    return claim;
                }
            }

            return null;
        }

        /// <summary>Server and preview: may this player build here? Reason is Dutch source text for Loc.</summary>
        public static bool CanBuild(Vector3 position, ulong steamId, out string reason)
        {
            IClaim claim = ClaimAt(position);
            if (claim != null && !claim.IsAuthorized(steamId))
            {
                reason = "Dit gebied is van iemand anders.";
                return false;
            }

            reason = null;
            return true;
        }
    }
}
