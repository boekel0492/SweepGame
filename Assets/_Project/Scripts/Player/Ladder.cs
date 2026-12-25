using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Player
{
    /// <summary>
    /// Een beklimbare ladder. Het object staat onderaan op de vloer, midden in het klimgat; +z wijst naar de sporten.
    /// PlayerMotor vraagt hier op of een speler op een ladder staat. Dat gebeurt bij eigenaar en server met dezelfde
    /// vaste ladders, dus de bewegingsvoorspelling blijft gelijk.
    /// </summary>
    public sealed class Ladder : MonoBehaviour
    {
        public float Height = 4.5f;

        private static readonly List<Ladder> All = new List<Ladder>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            All.Clear();
        }

        private void OnEnable()
        {
            All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
        }

        /// <summary>De ladder waar deze voeten bij staan, met de plek ten opzichte van de ladder.</summary>
        public static Ladder Find(Vector3 feet, out Vector3 local)
        {
            foreach (Ladder ladder in All)
            {
                Vector3 offset = feet - ladder.transform.position;
                if (offset.y < -0.3f || offset.y > ladder.Height + 0.12f || offset.sqrMagnitude > (ladder.Height + 2f) * (ladder.Height + 2f))
                {
                    continue;
                }

                local = Quaternion.Inverse(ladder.transform.rotation) * offset;
                if (Mathf.Abs(local.x) < 0.45f && local.z > -0.6f && local.z < 0.5f)
                {
                    return ladder;
                }
            }

            local = Vector3.zero;
            return null;
        }
    }
}
