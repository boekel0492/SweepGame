using Sweep.Combat;
using Sweep.Core;
using Sweep.Items;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>Iets dat je in Blackwater met E bedient: de generatorkast, een oproepknop of een verdiepingsknop in de lift.</summary>
    public sealed class BlackwaterDevice : NetworkBehaviour, IInteractable
    {
        public enum Kind : byte
        {
            Generator = 0,
            Call = 1,
            Floor = 2
        }

        private static readonly string[] FloorNames = { "kelder", "begane grond", "verdieping 1", "verdieping 2", "controlecentrum", "bovenste verdieping" };

        private readonly NetworkVariable<byte> kind = new NetworkVariable<byte>();
        private readonly NetworkVariable<byte> index = new NetworkVariable<byte>();
        private Kind pendingKind;
        private int pendingIndex;
        private bool built;

        public void ServerSetup(Kind deviceKind, int deviceIndex)
        {
            pendingKind = deviceKind;
            pendingIndex = deviceIndex;
        }

        public bool CanInteract => IsSpawned && BlackwaterSite.Instance != null;

        public string Prompt
        {
            get
            {
                BlackwaterSite site = BlackwaterSite.Instance;
                if (site == null)
                {
                    return "";
                }

                if ((Kind)kind.Value == Kind.Generator)
                {
                    return site.Starting ? Loc.T("Generator slaat aan...")
                        : site.Powered ? Loc.F("Generator draait nog {0}", BlackwaterSite.Clock(site.SecondsLeft))
                        : site.Cooling ? Loc.F("Generator moet afkoelen: {0}", BlackwaterSite.Clock(site.SecondsLeft))
                        : "[E] " + Loc.T("Generator starten");
                }

                if (!site.Powered)
                {
                    return Loc.T("Geen stroom");
                }

                if (site.LiftMoving)
                {
                    return Loc.T("Lift is onderweg");
                }

                bool here = site.CabinFloor == index.Value;
                if ((Kind)kind.Value == Kind.Call)
                {
                    return here ? Loc.T("Lift is hier") : "[E] " + Loc.T("Lift roepen");
                }

                string name = Loc.T(FloorNames[Mathf.Clamp(index.Value, 0, FloorNames.Length - 1)]);
                return here ? Loc.F("Je bent hier: {0}", name) : "[E] " + Loc.F("Naar {0}", name);
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                kind.Value = (byte)pendingKind;
                index.Value = (byte)pendingIndex;
            }

            if (built)
            {
                return;
            }

            built = true;
            string piece = (Kind)kind.Value == Kind.Generator ? "bw_schakelkast" : (Kind)kind.Value == Kind.Call ? "bw_liftpaneel" : "bw_liftknop_" + index.Value;
            GameObject prefab = BlackwaterSite.KitPiece(piece);
            if (prefab != null)
            {
                Instantiate(prefab, transform, false).name = "Model";
            }
        }

        // De knoppen in de lift rijden met de kooi mee.
        private void LateUpdate()
        {
            BlackwaterSite site = BlackwaterSite.Instance;
            if (IsSpawned && site != null && (Kind)kind.Value == Kind.Floor)
            {
                transform.SetPositionAndRotation(site.transform.TransformPoint(BlackwaterSite.CabinLocal(site.CabinFloor) + BlackwaterSite.ButtonOffset(index.Value)), site.transform.rotation);
            }
        }

        public void ServerInteract(PlayerInventory user)
        {
            BlackwaterSite site = BlackwaterSite.Instance;
            if (!IsServer || site == null)
            {
                return;
            }

            if ((Kind)kind.Value == Kind.Generator)
            {
                site.ServerStartGenerator(user);
            }
            else
            {
                site.ServerCallLift(user, index.Value);
            }
        }
    }
}
